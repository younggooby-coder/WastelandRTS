using System.Collections.Generic;

namespace Wasteland.Sim
{
    /// <summary>A shot, for the view to draw (not part of the game state).</summary>
    public struct ShotEvent
    {
        public int Tick;
        public int Owner;
        public int UnitType;   // the shooter's type id, so the view can draw its kind of shot (0 for a building)
        public bool FromBuilding;
        public int ShooterId;  // the unit or building that fired (looks only: lets the view start the shot at its gun)
        public int TargetOwner; // whose unit or building was shot at (-1: a pipe, wall or the ground) - for "you're under attack"
        public FixVec2 From, To;
    }

    /// <summary>Something destroyed, for the view to draw (not part of the game state).</summary>
    public struct DeathEvent
    {
        public int Tick;
        public FixVec2 Position;
        public bool WasBuilding;
        public int Size;   // tiles across, for buildings
    }

    /// <summary>
    /// Phase 3 combat.
    ///  - Vision: every unit and building reveals a circle around it; ruined buildings block sight. A player can
    ///    only target what they currently see. (Refreshed every few ticks; explored ground stays explored.)
    ///  - Targeting: idle units and units on attack-move pick the best visible enemy within acquire range
    ///    (armed units first, then workers, then buildings; nearest first). Units on a plain move hold fire.
    ///    Attack orders target one thing, including a single tile of pipe.
    ///  - Range and line of fire: a unit fires when its target is within weapon range and no ruin is in the way;
    ///    otherwise it chases. Idle units chase only idle_leash from where they stood, then walk back.
    ///    Units holding position never move: they only shoot what's already in weapon range and line of fire.
    ///  - Damage types: every weapon has one (kinetic by default); a target can resist a fraction of a type.
    ///  - Damage per shot: weapon damage x bonus vs the target's armor class, minus armor, at least min_damage of
    ///    it; a unit next to a ruin or wreck is in cover and takes cover_reduction less.
    ///  - Destroyed units and buildings leave a salvage pile: salvage_fraction of their scrap cost.
    ///  - A player whose last depository is destroyed loses (sandbox only).
    ///  - Upgrade buildings (on sulfur sites) add to every one of their owner's units: weapon damage (a fraction)
    ///    or weapon range, scaled by the building's power and stacking across buildings - but only while piped
    ///    into a network with a Command HQ, which is what passes the upgrades on to the units.
    ///  - Flying units see and shoot over ruins, and are never in cover.
    ///  - Armed buildings (a Gatling tower) shoot the best enemy in range; repair buildings heal the most damaged
    ///    unit standing still near them. Both need power, and work slower when short of it.
    /// </summary>
    public sealed partial class SimWorld
    {
        public const int VisionRefreshTicks = 4;
        const int EventHistoryTicks = TicksPerSecond * 3;

        /// <summary>-1 while the match is on; otherwise the winning player.</summary>
        /// <summary>The winning team once the match is over, else -1.</summary>
        public int Winner { get; private set; } = -1;

        /// <summary>Whether this player's team won.</summary>
        public bool HasWon(int player) => Winner >= 0 && TeamOf(player) == Winner;
        public readonly bool[] Defeated;

        /// <summary>Players who resigned (or dropped out of an online match): out for good, commands ignored.</summary>
        public readonly bool[] Resigned;

        /// <summary>
        /// A player gives up: every unit of theirs dies (each leaves its wreck, as in battle), their buildings stay
        /// standing but stop working for them - training and research are dropped - and they're out of the match.
        /// If that leaves one team, it has won.
        /// </summary>
        void Resign(int player)
        {
            if (player < 0 || player >= PlayerCount || Resigned[player]) return;
            Resigned[player] = true;
            Defeated[player] = true;
            foreach (var u in units)
                if (u.Owner == player && u.IsAlive)
                {
                    u.Hp = Fix.Zero;
                    if (!pendingDeadUnits.Contains(u)) pendingDeadUnits.Add(u);
                }
            foreach (var b in buildings)
            {
                if (b.Owner != player) continue;
                b.Queue.Clear();
                b.TrainProgress = Fix.Zero;
                b.HeadPaid = false;
                b.Researching = null;
                b.ResearchProgress = Fix.Zero;
            }
            RecentResignations.Add(new ResignEvent { Tick = Tick, Player = player });
            CheckDefeat();
        }

        public struct ResignEvent { public int Tick, Player; }

        /// <summary>Players who resigned lately (for the HUD's note).</summary>
        public readonly List<ResignEvent> RecentResignations = new List<ResignEvent>();

        public readonly List<ShotEvent> RecentShots = new List<ShotEvent>();
        public readonly List<DeathEvent> RecentDeaths = new List<DeathEvent>();

        int[][] seen;          // per player, per tile: the vision stamp it was last seen at
        bool[][] explored;     // per player, per tile
        int visionStamp;
        Fix[] pipeHp;          // per tile: hit points of a finished pipe
        readonly List<SimUnit> pendingDeadUnits = new List<SimUnit>();
        readonly List<SimBuilding> pendingDeadBuildings = new List<SimBuilding>();

        // ---------- Vision ----------

        void InitVision()
        {
            seen = new int[PlayerCount][];
            explored = new bool[PlayerCount][];
            for (int p = 0; p < PlayerCount; p++)
            {
                seen[p] = new int[Map.Width * Map.Height];
                explored[p] = new bool[Map.Width * Map.Height];
                for (int i = 0; i < seen[p].Length; i++) seen[p][i] = -1;
            }
            pipeHp = new Fix[Map.Width * Map.Height];
            for (int i = 0; i < pipeHp.Length; i++) if (pipeOwner[i] >= 0) pipeHp[i] = Fix.FromInt(Data.Combat.PipeHp);
            RefreshVision();
        }

        /// <summary>Whose eyes a player sees through: their team's shared vision, or just their own.</summary>
        int Eye(int player) => Setup.SharedVision ? TeamOf(player) % PlayerCount : player;

        public bool IsVisible(int player, int tx, int ty) =>
            Map.InBounds(tx, ty) && seen[Eye(player)][ty * Map.Width + tx] == visionStamp;

        public bool IsVisible(int player, FixVec2 p)
        {
            Map.WorldToTile(p, out int tx, out int ty);
            return IsVisible(player, tx, ty);
        }

        public bool IsExplored(int player, int tx, int ty) => Map.InBounds(tx, ty) && explored[Eye(player)][ty * Map.Width + tx];

        /// <summary>Goes up each time vision is recalculated (views redraw the fog when it changes).</summary>
        public int VisionStamp => visionStamp;

        void RefreshVision()
        {
            visionStamp++;
            foreach (var u in units)
                if (u.IsAlive) Reveal(Eye(u.Owner), u.Position, u.Type.Vision, u.Type.Flying);
            foreach (var b in buildings)
                if (b.IsAlive) Reveal(Eye(b.Owner), b.Center, b.IsComplete ? b.Type.Vision : b.Type.Vision / 2, false);
        }

        void Reveal(int player, FixVec2 center, Fix radius, bool overRuins)
        {
            Map.WorldToTile(center, out int cx, out int cy);
            int r = (radius / MapGrid.TileSize).FloorToInt();
            int w = Map.Width;
            var s = seen[player];
            var e = explored[player];
            for (int dy = -r; dy <= r; dy++)
            {
                int ty = cy + dy;
                if (ty < 0 || ty >= Map.Height) continue;
                for (int dx = -r; dx <= r; dx++)
                {
                    int tx = cx + dx;
                    if (tx < 0 || tx >= w || dx * dx + dy * dy > r * r) continue;
                    int t = ty * w + tx;
                    if (s[t] == visionStamp) continue;
                    if (!overRuins && !TileRayClear(cx, cy, tx, ty)) continue;
                    s[t] = visionStamp;
                    e[t] = true;
                }
            }
        }

        /// <summary>Walks the tiles between two tiles (Bresenham); false if a ruin stands between them.</summary>
        bool TileRayClear(int x0, int y0, int x1, int y1)
        {
            int dx = x1 > x0 ? x1 - x0 : x0 - x1, sx = x0 < x1 ? 1 : -1;
            int dy = y1 > y0 ? y0 - y1 : y1 - y0, sy = y0 < y1 ? 1 : -1;
            int err = dx + dy;
            int x = x0, y = y0;
            while (true)
            {
                if (x == x1 && y == y1) return true;
                if ((x != x0 || y != y0) && Map.IsOpaque(x, y)) return false;
                int e2 = 2 * err;
                if (e2 >= dy) { err += dy; x += sx; }
                if (e2 <= dx) { err += dx; y += sy; }
            }
        }

        // ---------- Targets ----------

        /// <summary>
        /// Where a target is, how big it is, and whose it is. Ids: units and buildings by id; a pipe tile as
        /// -(tile index + 1). False if it doesn't exist (any more).
        /// </summary>
        bool TryGetTarget(int id, out int owner, out int x, out int y, out int w, out int h, out FixVec2 center)
        {
            owner = -1; x = y = 0; w = h = 1; center = FixVec2.Zero;
            if (id < 0)
            {
                if (!DecodeTileTarget(id, out var kind, out int t)) return false;
                if (kind == LineKind.Road) { if (!RoadFinished(t)) return false; }
                else if (kind == LineKind.Wall) { if (!WallFinished(t)) return false; }
                else if (pipeOwner[t] < 0 || pipeProgress[t] < Data.Pipes.BuildTimePerTile || buildingAt[t] != 0) return false;
                owner = NeutralPipe;
                x = t % Map.Width;
                y = t / Map.Width;
                center = Map.TileCenter(x, y);
                return true;
            }
            if (unitsById.TryGetValue(id, out var u))
            {
                if (!u.IsAlive) return false;
                owner = u.Owner;
                Map.WorldToTile(u.Position, out x, out y);
                center = u.Position;
                return true;
            }
            if (buildingsById.TryGetValue(id, out var b))
            {
                if (!b.IsAlive) return false;
                owner = b.Owner;
                x = b.X; y = b.Y; w = b.Width; h = b.Height;
                center = b.Center;
                return true;
            }
            return false;
        }

        /// <summary>Distance from the unit to the target's edge, and the point to aim at.</summary>
        Fix DistanceToTarget(SimUnit unit, int id, int x, int y, int w, int h, FixVec2 center, out FixVec2 aim) =>
            DistanceFrom(unit.Position, id, x, y, w, h, out aim);

        Fix DistanceFrom(FixVec2 from, int id, int x, int y, int w, int h, out FixVec2 aim)
        {
            if (id > 0 && unitsById.TryGetValue(id, out var target))
            {
                aim = target.Position;
                Fix d = FixVec2.Distance(from, target.Position) - target.Type.Radius;
                return d > Fix.Zero ? d : Fix.Zero;
            }
            aim = ClosestPointOnArea(from, x, y, w, h);
            return FixVec2.Distance(from, aim);
        }

        /// <summary>
        /// The best visible enemy within range: armed units first, then workers, then buildings; nearest first;
        /// ties to the lower id.
        /// </summary>
        int BestTarget(SimUnit unit, Fix range) => BestTarget(unit.Owner, unit.Position, range);

        int BestTarget(int owner, FixVec2 position, Fix range)
        {
            int bestId = 0, bestPriority = int.MaxValue;
            Fix bestDistance = Fix.MaxValue;
            Fix range2 = (range + Fix.One) * (range + Fix.One);

            int reach = (range / SpatialGrid.CellSize).FloorToInt() + 1;
            grid.CellOf(position, out int cx, out int cy);
            for (int gy = cy - reach; gy <= cy + reach; gy++)
            {
                for (int gx = cx - reach; gx <= cx + reach; gx++)
                {
                    for (int j = grid.First(gx, gy); j >= 0; j = grid.Next(j))
                    {
                        var other = units[j];
                        if (AreAllies(other.Owner, owner) || !other.IsAlive) continue;
                        Fix d2 = FixVec2.SqrDistance(other.Position, position);
                        if (d2 > range2 || !IsVisible(owner, other.Position)) continue;
                        int priority = other.Type.HasWeapon ? 0 : 1;
                        if (Better(priority, d2, other.Id, bestPriority, bestDistance, bestId))
                        {
                            bestPriority = priority; bestDistance = d2; bestId = other.Id;
                        }
                    }
                }
            }
            if (bestPriority == 0) return bestId;

            foreach (var b in buildings)
            {
                if (AreAllies(b.Owner, owner) || !b.IsAlive) continue;
                FixVec2 c = ClosestPointOnArea(position, b.X, b.Y, b.Width, b.Height);
                Fix d2 = FixVec2.SqrDistance(c, position);
                if (d2 > range2 || !IsVisible(owner, c)) continue;
                int bp = b.Type.HasWeapon && b.IsComplete ? 0 : 2; // a defensive tower is as urgent as an armed unit
                if (Better(bp, d2, b.Id, bestPriority, bestDistance, bestId))
                {
                    bestPriority = bp; bestDistance = d2; bestId = b.Id;
                }
            }
            return bestId;
        }

        static bool Better(int priority, Fix d2, int id, int bestPriority, Fix bestD2, int bestId)
        {
            if (priority != bestPriority) return priority < bestPriority;
            if (d2 != bestD2) return d2 < bestD2;
            return id < bestId;
        }

        // ---------- Combat tick ----------

        // ---------- Upgrades ----------

        // Upgrades are per unit now (Ballistics, Incendiary, Resistances, Nitrous...): see SimWorld.Economy's
        // Upgrades section. Defensive buildings don't get any.

        Fix WeaponRange(SimUnit unit) => unit.Type.WeaponRange + RangeBonusOf(unit);

        /// <summary>Line of fire: ruins block it, unless the shooter or the target is flying.</summary>
        bool ShotClear(SimUnit unit, int targetId, FixVec2 aim)
        {
            if (unit.Type.Flying) return true;
            if (targetId > 0 && unitsById.TryGetValue(targetId, out var t) && t.Type.Flying) return true;
            return Map.SightClear(unit.Position, aim);
        }

        void UpdateCombat()
        {
            if (Tick % VisionRefreshTicks == 0) RefreshVision();
            TrimEvents();
            HandOutUpgrades();

            foreach (var unit in units)
            {
                unit.Chasing = false;
                unit.Engaged = false;
                if (!unit.IsAlive) continue;
                if (unit.Cooldown > Fix.Zero) unit.Cooldown -= TickDuration;
                // Aiming: standing still counts up; any movement starts it over.
                if (FixVec2.SqrDistance(unit.Position, unit.AimFrom) > Fix.Ratio(1, 400)) { unit.AimFrom = unit.Position; unit.AimTime = Fix.Zero; }
                else if (unit.AimTime < Data.Combat.AimTime) unit.AimTime += TickDuration;
                if (!unit.Type.HasWeapon) { unit.TargetId = 0; unit.AimId = 0; continue; }

                var order = unit.CurrentOrder;
                bool explicitAttack = order != null && order.Type == OrderType.Attack;
                bool attackMove = order != null && order.Type == OrderType.AttackMove;
                bool idle = order == null;
                if (!idle) unit.Holding = false; // any new order (even a queued one) ends hold position
                bool holding = idle && unit.Holding;
                if (order != null && order.Type == OrderType.Move && FiresWhileMoving(unit))
                {
                    // Run-and-gun: keep driving, but shoot whatever's in weapon range on the way (never chases).
                    Fix reach = WeaponRange(unit);
                    int shoot = unit.TargetId;
                    FixVec2 shotAim = default;
                    bool ok = false;
                    for (int attempt = 0; attempt < 2 && !ok; attempt++)
                    {
                        if (shoot != 0 && TryGetTarget(shoot, out int sowner, out int sx, out int sy, out int sw, out int sh, out FixVec2 sc) &&
                            !AreAllies(sowner, unit.Owner) && IsVisible(unit.Owner, sc) &&
                            DistanceToTarget(unit, shoot, sx, sy, sw, sh, sc, out shotAim) <= reach && ShotClear(unit, shoot, shotAim))
                            ok = true;
                        else shoot = attempt == 0 ? BestTarget(unit, reach) : 0;
                    }
                    unit.TargetId = ok ? shoot : 0;
                    unit.AimId = unit.TargetId;
                    if (ok)
                    {
                        unit.Engaged = true;
                        if (unit.Cooldown <= Fix.Zero)
                        {
                            Fire(unit, shoot, shotAim);
                            unit.Cooldown = unit.Type.WeaponCooldown;
                        }
                    }
                    continue;
                }
                if (!explicitAttack && !attackMove && !idle)
                {
                    // Moving or working: hold fire. A turret still tracks what it would shoot if it stopped
                    // (re-picked a few times a second, staggered per unit; it doesn't change what happens in the game).
                    unit.TargetId = 0;
                    if (!unit.Type.Turret) unit.AimId = 0;
                    else if ((Tick + unit.Id) % 4 == 0 || (unit.AimId != 0 && !TryGetTarget(unit.AimId, out _, out _, out _, out _, out _, out _)))
                        unit.AimId = BestTarget(unit, WeaponRange(unit));
                    continue;
                }

                if (idle && !unit.HasGuard)
                {
                    unit.HasGuard = true;
                    unit.GuardPosition = unit.Position;
                }

                // Pick (or keep) a target.
                int targetId;
                if (explicitAttack)
                {
                    targetId = order.TargetId;
                    if (!TryGetTarget(targetId, out int towner, out _, out _, out _, out _, out _) || (AreAllies(towner, unit.Owner) && !order.Force) || targetId == unit.Id)
                    {
                        CompleteOrder(unit, false);
                        unit.TargetId = 0;
                        continue;
                    }
                }
                else
                {
                    targetId = unit.TargetId;
                    bool keep = targetId != 0 && TryGetTarget(targetId, out int kowner, out int kx, out int ky, out int kw, out int kh, out FixVec2 kc) &&
                                !AreAllies(kowner, unit.Owner) && IsVisible(unit.Owner, kc) &&
                                DistanceToTarget(unit, targetId, kx, ky, kw, kh, kc, out _) <= unit.Type.AcquireRange + Fix.FromInt(4);
                    if (keep && holding)
                    {
                        TryGetTarget(targetId, out _, out int hx, out int hy, out int hw, out int hh, out FixVec2 hc);
                        keep = DistanceToTarget(unit, targetId, hx, hy, hw, hh, hc, out FixVec2 haim) <= WeaponRange(unit) && ShotClear(unit, targetId, haim);
                    }
                    Fix range = WeaponRange(unit);
                    if (!keep) targetId = BestTarget(unit, holding || unit.Type.AcquireRange < range ? range : unit.Type.AcquireRange);
                    // Nothing in reach, but friends right beside it are fighting: join in on their target (StarCraft-
                    // style), so the back rows of a blob close in and work round the front line instead of standing idle.
                    if (targetId == 0 && !holding && (attackMove || idle)) targetId = AssistTarget(unit);
                }
                unit.TargetId = targetId;
                unit.AimId = targetId;

                if (targetId == 0)
                {
                    // Nothing to fight: an idle unit that chased something walks back to where it stood.
                    if (idle && !holding && unit.HasGuard && FixVec2.SqrDistance(unit.Position, unit.GuardPosition) > Fix.FromInt(4))
                        ReturnToGuard(unit);
                    continue;
                }

                TryGetTarget(targetId, out _, out int x, out int y, out int w, out int h, out FixVec2 center);
                Fix distance = DistanceToTarget(unit, targetId, x, y, w, h, center, out FixVec2 aim);
                unit.Engaged = true;

                if (distance <= WeaponRange(unit) && ShotClear(unit, targetId, aim))
                {
                    if (!unit.Type.Turret) FaceToward(unit, aim); // turreted units just swing the turret (the view does that)
                    bool runAndGun = FiresWhileMoving(unit);
                    // Without Run and gun a unit has to stop and aim first (aim_time), so a same-speed target can get away.
                    if (unit.Cooldown <= Fix.Zero && (runAndGun || unit.AimTime >= Data.Combat.AimTime))
                    {
                        Fire(unit, targetId, aim);
                        unit.Cooldown = unit.Type.WeaponCooldown;
                    }
                    // Run and gun: keep driving at a target that's pulling away while shooting, instead of stopping.
                    if (runAndGun && !holding && distance > WeaponRange(unit) * Fix.Ratio(3, 4) && unitsById.TryGetValue(targetId, out var fleeing) && fleeing.IsMoving)
                    {
                        unit.Chasing = true;
                        StepToward(unit, x, y, w, h);
                    }
                    continue;
                }

                // Out of range (or a ruin in the way): holding units let it go; others close in - unless an idle unit has strayed too far.
                if (holding)
                {
                    unit.TargetId = 0;
                    unit.Engaged = false;
                    continue;
                }
                if (idle && FixVec2.Distance(unit.Position, unit.GuardPosition) > Data.Combat.IdleLeash)
                {
                    unit.TargetId = 0;
                    unit.Engaged = false;
                    ReturnToGuard(unit);
                    continue;
                }
                unit.Chasing = true;
                if (!StepToward(unit, x, y, w, h) && explicitAttack) CompleteOrder(unit, true);
            }

            foreach (var b in buildings)
            {
                if (!b.IsComplete || !b.IsAlive || Resigned[b.Owner]) { b.TargetId = 0; continue; } // a resigned player's towers stand idle
                if (b.Type.HasWeapon) UpdateTower(b);
                else if (b.Type.HealRate > Fix.Zero) UpdateRepair(b);
            }

            UpdateMechanics();

            foreach (var dead in pendingDeadUnits) dead.Hp = Fix.Zero;
        }

        /// <summary>
        /// Mechanics: each one mends the most damaged (lowest share of health) other friendly unit within its
        /// heal_range, at heal_rate per second - moving or not, and whether or not that unit is moving. Free, and
        /// never interrupts what the mechanic is doing. Ties go to the lower id.
        /// </summary>
        void UpdateMechanics()
        {
            foreach (var m in units)
            {
                m.HealTargetId = 0;
                if (m.Type.HealRate <= Fix.Zero || !m.IsAlive) continue;
                Fix range2 = m.Type.HealRange * m.Type.HealRange;
                SimUnit best = null;
                Fix bestShare = Fix.One;
                foreach (var u in units)
                {
                    if (u == m || u.Owner != m.Owner || !u.IsAlive || u.Hp >= u.Type.Hp) continue;
                    if (FixVec2.SqrDistance(m.Position, u.Position) > range2) continue;
                    Fix share = u.Hp / u.Type.Hp;
                    if (best == null || share < bestShare) { best = u; bestShare = share; }
                }
                if (best == null) continue;
                m.HealTargetId = best.Id;
                m.AimId = best.Id; // its welding arm swings toward the unit it's mending (looks only)
                best.Hp = Fix.Min(best.Type.Hp, best.Hp + m.Type.HealRate * TickDuration);
            }
        }

        // ---------- Defensive and repair buildings ----------

        /// <summary>
        /// An armed building: keeps shooting its target while it stays visible, in range and in line of fire, otherwise
        /// picks the best enemy in range. Fires slower when short of power, not at all with none. Never moves, never chases.
        /// </summary>
        void UpdateTower(SimBuilding b)
        {
            Fix power = PowerFraction(b);
            if (power == Fix.Zero) { b.TargetId = 0; return; }
            if (b.Cooldown > Fix.Zero) b.Cooldown -= TickDuration * power;

            FixVec2 from = b.Center;
            Fix range = b.Type.WeaponRange + TowerRangeBonus(b); // the upgrades on its network (Ballistics...)
            int target = b.TargetId;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (target != 0 && TryGetTarget(target, out int owner, out int x, out int y, out int w, out int h, out FixVec2 c) &&
                    !AreAllies(owner, b.Owner) && IsVisible(b.Owner, c) && DistanceFrom(from, target, x, y, w, h, out FixVec2 aim) <= range &&
                    (TargetFlying(target) || Map.SightClear(from, aim)))
                {
                    b.TargetId = target;
                    if (b.Cooldown <= Fix.Zero)
                    {
                        var t = b.Type;
                        Shoot(b.Owner, 0, true, from, t.WeaponDamage * (Fix.One + TowerDamageBonus(b)), t.WeaponType, t.BonusVs, target, aim, b.Id);
                        b.Cooldown = t.WeaponCooldown;
                    }
                    return;
                }
                target = attempt == 0 ? BestTarget(b.Owner, from, range) : 0;
                if (target == 0) break;
            }
            b.TargetId = 0;
        }

        static readonly Fix AssistRadius = Fix.FromInt(8);   // friends this close who are fighting pull a unit in
        static readonly Fix AssistReach = Fix.FromInt(10);   // ...onto targets no further than this past its own acquire range

        /// <summary>
        /// The target of a nearby friendly unit that's fighting, if it's one this unit could reasonably go after (an
        /// enemy it can see, not far beyond its own acquire range). 0 if none. Deterministic: grid order.
        /// </summary>
        int AssistTarget(SimUnit unit)
        {
            Fix r2 = AssistRadius * AssistRadius;
            Fix reach = unit.Type.AcquireRange + AssistReach;
            grid.CellOf(unit.Position, out int cx, out int cy);
            for (int y = cy - 2; y <= cy + 2; y++)
                for (int x = cx - 2; x <= cx + 2; x++)
                    for (int j = grid.First(x, y); j >= 0; j = grid.Next(j))
                    {
                        var other = units[j];
                        if (other == unit || !other.IsAlive || other.TargetId == 0 || !other.Engaged || !AreAllies(other.Owner, unit.Owner)) continue;
                        if (FixVec2.SqrDistance(other.Position, unit.Position) > r2) continue;
                        int t = other.TargetId;
                        if (!TryGetTarget(t, out int towner, out int tx, out int ty, out int tw, out int th, out FixVec2 tc)) continue;
                        if (AreAllies(towner, unit.Owner) || !IsVisible(unit.Owner, tc)) continue;
                        if (DistanceToTarget(unit, t, tx, ty, tw, th, tc, out _) > reach) continue;
                        return t;
                    }
            return 0;
        }

        bool TargetFlying(int id) => id > 0 && unitsById.TryGetValue(id, out var u) && u.Type.Flying;

        /// <summary>
        /// A repair building: picks the most damaged (lowest share of health) of its owner's units standing still within
        /// heal_range (ties go to the lower id) and heals it at heal_rate per second (less when short of power) until
        /// it's at full health, before choosing the next one. It only picks again early if that unit moves, leaves
        /// range or dies. Without power it pauses, but keeps its patient.
        /// </summary>
        void UpdateRepair(SimBuilding b)
        {
            FixVec2 c = b.Center;
            Fix range2 = b.Type.HealRange * b.Type.HealRange;
            SimUnit best = null;
            // Stay with the current patient until it's fully repaired.
            if (b.TargetId != 0 && unitsById.TryGetValue(b.TargetId, out var current) && CanRepair(b, current, c, range2)) best = current;
            if (best == null)
            {
                foreach (var u in units)
                {
                    if (!CanRepair(b, u, c, range2)) continue;
                    // Lower share of health first: u.Hp / u.max < best.Hp / best.max, cross-multiplied to stay exact.
                    if (best == null || u.Hp * best.Type.Hp < best.Hp * u.Type.Hp) best = u;
                }
            }
            b.TargetId = best != null ? best.Id : 0;
            if (best == null) return;
            Fix power = PowerFraction(b);
            if (power == Fix.Zero) return;
            best.Hp = Fix.Min(best.Type.Hp, best.Hp + b.Type.HealRate * TickDuration * power);
        }

        /// <summary>A unit this repair building can work on: its owner's, alive, damaged, standing still and in range.</summary>
        bool CanRepair(SimBuilding b, SimUnit u, FixVec2 c, Fix range2) =>
            u.Owner == b.Owner && u.IsAlive && u.Hp < u.Type.Hp && !u.IsMoving && FixVec2.SqrDistance(u.Position, c) <= range2;

        void ReturnToGuard(SimUnit unit)
        {
            Map.WorldToTile(unit.GuardPosition, out int gx, out int gy);
            unit.Chasing = true;
            if (!StepToward(unit, gx, gy, 1, 1)) unit.HasGuard = false;
        }

        void Fire(SimUnit shooter, int targetId, FixVec2 aim)
        {
            var t = shooter.Type;
            // On the move (Run and gun: it hasn't stood still for the aim time) shots are less accurate: a miss still
            // flies - the view draws it landing beside the target - but does no damage.
            if (shooter.AimTime < Data.Combat.AimTime && Random.Range(0, 1000) >= (Data.Combat.MovingAccuracy * 1000).FloorToInt())
            {
                var off = new FixVec2(Fix.FromInt(Random.Range(-100, 101)), Fix.FromInt(Random.Range(-100, 101))) * Fix.Ratio(3, 200);
                if (off.X == Fix.Zero && off.Y == Fix.Zero) off = new FixVec2(Fix.One, Fix.Zero);
                int targetOwner = unitsById.TryGetValue(targetId, out var tu) ? tu.Owner : buildingsById.TryGetValue(targetId, out var tb) ? tb.Owner : -1;
                RecentShots.Add(new ShotEvent { Tick = Tick, Owner = shooter.Owner, UnitType = t.TypeId, FromBuilding = false, From = shooter.Position,
                                                To = aim + off, ShooterId = shooter.Id, TargetOwner = targetOwner });
                return;
            }
            Shoot(shooter.Owner, t.TypeId, false, shooter.Position, t.WeaponDamage * (Fix.One + DamageBonusOf(shooter)), t.WeaponType, t.BonusVs, targetId, aim, shooter.Id);
        }

        /// <summary>One shot from a unit or an armed building: records it for the view and deals the damage.</summary>
        void Shoot(int owner, int unitType, bool fromBuilding, FixVec2 from, Fix weaponDamage, string weaponType,
                   Dictionary<string, Fix> bonusVs, int targetId, FixVec2 aim, int shooterId)
        {
            int targetOwner = unitsById.TryGetValue(targetId, out var hitUnit) ? hitUnit.Owner
                            : buildingsById.TryGetValue(targetId, out var hitBuilding) ? hitBuilding.Owner : -1;
            RecentShots.Add(new ShotEvent { Tick = Tick, Owner = owner, UnitType = unitType, FromBuilding = fromBuilding, From = from, To = aim,
                                            ShooterId = shooterId, TargetOwner = targetOwner });
            var w = new Weapon { Owner = owner, Damage = weaponDamage, Type = weaponType, BonusVs = bonusVs };

            if (targetId < 0)
            {
                if (!DecodeTileTarget(targetId, out var kind, out int t)) return;
                if (kind == LineKind.Road)
                {
                    roadHp[t] -= Damage(w, "building", Fix.Zero, null, false);
                    if (roadHp[t] <= Fix.Zero) DestroyRoad(t);
                }
                else if (kind == LineKind.Wall)
                {
                    wallHp[t] -= Damage(w, "building", Data.Walls.Armor, null, false);
                    if (wallHp[t] <= Fix.Zero) DestroyWall(t);
                }
                else
                {
                    pipeHp[t] -= Damage(w, "building", Fix.Zero, null, false);
                    if (pipeHp[t] <= Fix.Zero) DestroyPipe(t);
                }
                return;
            }
            if (unitsById.TryGetValue(targetId, out var u))
            {
                u.Hp -= Damage(w, u.Type.ArmorClass, u.Type.Armor, u.Type.Resist, InCover(u)) * (Fix.One - ResistOf(u)); // Resistances upgrade
                if (u.Hp <= Fix.Zero && !pendingDeadUnits.Contains(u)) pendingDeadUnits.Add(u);
                return;
            }
            if (buildingsById.TryGetValue(targetId, out var b))
            {
                b.Hp -= Damage(w, "building", b.Type.Armor, b.Type.Resist, false) * (Fix.One - TowerResist(b)); // armed buildings: Resistances
                if (b.Hp <= Fix.Zero && !pendingDeadBuildings.Contains(b)) pendingDeadBuildings.Add(b);
            }
        }

        /// <summary>
        /// One shot: weapon damage, plus the owner's damage upgrade, times the bonus against the armor class, less
        /// the target's resistance to this damage type (kinetic, explosive...), then minus armor (but at least
        /// min_damage of it gets through), then less again in cover.
        /// </summary>
        struct Weapon { public int Owner; public Fix Damage; public string Type; public Dictionary<string, Fix> BonusVs; }

        Fix Damage(Weapon w, string armorClass, Fix armor, Dictionary<string, Fix> resist, bool cover)
        {
            Fix bonus = w.BonusVs != null && w.BonusVs.TryGetValue(armorClass, out Fix m) ? m : Fix.One;
            Fix raw = w.Damage * bonus;
            if (resist != null && resist.TryGetValue(w.Type, out Fix blocked)) raw = raw * (Fix.One - blocked);
            Fix dealt = Fix.Max(raw - armor, raw * Data.Combat.MinDamage);
            if (cover) dealt = dealt * (Fix.One - Data.Combat.CoverReduction);
            return dealt;
        }

        /// <summary>In cover: standing next to a ruin or a wreck.</summary>
        bool InCover(SimUnit u)
        {
            if (u.Type.Flying) return false;
            Map.WorldToTile(u.Position, out int tx, out int ty);
            for (int d = 0; d < 8; d++)
            {
                int nx = tx + FlowField.DX[d], ny = ty + FlowField.DY[d];
                if (!Map.InBounds(nx, ny)) continue;
                if (Map.IsOpaque(nx, ny)) return true;
                var node = NodeAt(nx, ny);
                if (node != null && node.Type.Blocks) return true;
            }
            return false;
        }

        // ---------- Deaths ----------

        /// <summary>Removes everything destroyed this tick. Runs at the end of the tick, so lists stay stable while systems run.</summary>
        void RemoveDead()
        {
            foreach (var u in units) if (!u.IsAlive && !pendingDeadUnits.Contains(u)) pendingDeadUnits.Add(u);
            if (pendingDeadUnits.Count == 0 && pendingDeadBuildings.Count == 0) return;

            pendingDeadUnits.Sort((p, q) => p.Id.CompareTo(q.Id));
            foreach (var u in pendingDeadUnits)
            {
                units.Remove(u);
                unitsById.Remove(u.Id);
                DropSalvage(u.Position, u.Type.Cost);
                RecentDeaths.Add(new DeathEvent { Tick = Tick, Position = u.Position, WasBuilding = false, Size = 1 });
            }
            pendingDeadUnits.Clear();

            pendingDeadBuildings.Sort((p, q) => p.Id.CompareTo(q.Id));
            foreach (var b in pendingDeadBuildings) RemoveBuilding(b);
            pendingDeadBuildings.Clear();

            CheckDefeat();
        }

        void RemoveBuilding(SimBuilding b, bool cancelled = false)
        {
            buildings.Remove(b);
            buildingsById.Remove(b.Id);
            if (b.Type.Gate) for (int i = b.X; i < b.X + b.Width; i++) for (int j = b.Y; j < b.Y + b.Height; j++) Map.SetGate(i, j, -1);
            else Map.SetBlocked(b.X, b.Y, b.Width, b.Height, false);
            for (int i = b.X; i < b.X + b.Width; i++)
                for (int j = b.Y; j < b.Y + b.Height; j++)
                    buildingAt[j * Map.Width + i] = 0;
            foreach (var n in nodes) if (n.OccupiedBy == b.Id) n.OccupiedBy = 0;
            networksDirty = true;
            PipeVersion++;
            if (cancelled) return; // packed up, not blown up: no wreck, no explosion (CancelBuild handles the scrap)
            if (b.IsComplete) { if (b.Paid) DropSalvage(b.Center, b.Type.Cost); }
            else
            {
                // A site destroyed while going up: scrap scavengers dumped in goes back to its network if it's
                // connected, otherwise it's left on the ground; the network-paid part leaves the usual wreck salvage.
                ReturnSiteResources(b, false);
                if (b.Paid) DropSalvage(b.Center, StillOwed(b));
            }
            RecentDeaths.Add(new DeathEvent { Tick = Tick, Position = b.Center, WasBuilding = true, Size = b.Width > b.Height ? b.Width : b.Height });
        }

        void DestroyPipe(int t)
        {
            UnlinkDiagonals(LineKind.Pipe, t);
            pipeOwner[t] = -1;
            pipeProgress[t] = Fix.Zero;
            pipeHp[t] = Fix.Zero;
            networksDirty = true;
            PipeVersion++;
            RecentDeaths.Add(new DeathEvent { Tick = Tick, Position = Map.TileCenter(t % Map.Width, t / Map.Width), WasBuilding = false, Size = 0 });
        }

        /// <summary>Leaves salvage_fraction of the scrap cost as a pile on (or near) the spot. Piles on one tile merge.</summary>
        void DropSalvage(FixVec2 at, ResourceCost cost)
        {
            int scrap = Data.Resource("scrap").Index;
            DropScrap(at, (Data.Combat.SalvageFraction * cost[scrap]).FloorToInt());
        }

        /// <summary>Puts a pile of this much scrap on (or near) the spot. Piles on one tile merge.</summary>
        void DropScrap(FixVec2 at, int amount)
        {
            if (amount <= 0) return;
            var salvage = Data.Source("salvage");

            Map.WorldToTile(at, out int tx, out int ty);
            for (int ring = 0; ring <= 3; ring++)
            {
                for (int dy = -ring; dy <= ring; dy++)
                {
                    for (int dx = -ring; dx <= ring; dx++)
                    {
                        if (dx != -ring && dx != ring && dy != -ring && dy != ring) continue;
                        int x = tx + dx, y = ty + dy;
                        if (!Map.InBounds(x, y) || Map.IsBlocked(x, y)) continue;
                        var existing = NodeAt(x, y);
                        if (existing != null && existing.Type != salvage) continue;
                        if (existing != null)
                        {
                            existing.Amount += amount;
                            existing.Max += amount;
                        }
                        else AddNode(salvage, x, y, 1, 1, amount, -1);
                        return;
                    }
                }
            }
        }

        void CheckDefeat()
        {
            if (Setup.Scenario != Scenario.Sandbox || Winner >= 0) return;
            for (int p = 0; p < PlayerCount; p++)
            {
                if (Defeated[p]) continue;
                // Out only when every building is gone (finished or not): a lone windmill keeps you in the game, and
                // scavengers can still bring scrap to a new Command HQ site and make a comeback.
                bool hasBuilding = false;
                foreach (var b in buildings) if (b.Owner == p) { hasBuilding = true; break; }
                if (!hasBuilding) Defeated[p] = true;
            }
            // The match ends when every player still in it is on one team; Winner is that team.
            int team = -1;
            for (int p = 0; p < PlayerCount; p++)
            {
                if (Defeated[p]) continue;
                if (team < 0) team = TeamOf(p);
                else if (TeamOf(p) != team) return;
            }
            Winner = team >= 0 ? team : TeamOf(0);
        }

        void TrimEvents()
        {
            RecentShots.RemoveAll(e => e.Tick < Tick - EventHistoryTicks);
            RecentDeaths.RemoveAll(e => e.Tick < Tick - EventHistoryTicks);
            RecentUpgrades.RemoveAll(e => e.Tick < Tick - EventHistoryTicks);
            RecentTransfers.RemoveAll(e => e.Tick < Tick - EventHistoryTicks * 4);
            RecentResearch.RemoveAll(e => e.Tick < Tick - EventHistoryTicks * 4);
        }

        // ---------- Orders ----------

        void OrderAttack(SimCommand c)
        {
            bool force = c.Param == 1;
            if (!TryGetTarget(c.TargetId, out int owner, out _, out _, out _, out _, out _) || (AreAllies(owner, c.Player) && !force)) return;
            foreach (var u in OwnedUnits(c))
                if (u.Type.HasWeapon && u.Id != c.TargetId)
                    GiveOrder(u, new UnitOrder { Type = OrderType.Attack, TargetId = c.TargetId, Force = force }, c.Queued);
        }

        /// <summary>Hit points of a finished pipe tile (for the view).</summary>
        public Fix PipeHpAt(int tx, int ty) => Map.InBounds(tx, ty) ? pipeHp[ty * Map.Width + tx] : Fix.Zero;

        /// <summary>Called when a pipe tile is finished, so it has hit points.</summary>
        void PipeFinished(int t) => LayFinishedPipe(t);
    }
}

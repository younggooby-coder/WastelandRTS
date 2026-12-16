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
    ///  - Upgrade buildings (on iron sites) add to every one of their owner's units: weapon damage (a fraction)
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
        public int Winner { get; private set; } = -1;
        public readonly bool[] Defeated = new bool[PlayerCount];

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

        public bool IsVisible(int player, int tx, int ty) =>
            Map.InBounds(tx, ty) && seen[player][ty * Map.Width + tx] == visionStamp;

        public bool IsVisible(int player, FixVec2 p)
        {
            Map.WorldToTile(p, out int tx, out int ty);
            return IsVisible(player, tx, ty);
        }

        public bool IsExplored(int player, int tx, int ty) => Map.InBounds(tx, ty) && explored[player][ty * Map.Width + tx];

        /// <summary>Goes up each time vision is recalculated (views redraw the fog when it changes).</summary>
        public int VisionStamp => visionStamp;

        void RefreshVision()
        {
            visionStamp++;
            foreach (var u in units)
                if (u.IsAlive) Reveal(u.Owner, u.Position, u.Type.Vision, u.Type.Flying);
            foreach (var b in buildings)
                if (b.IsAlive) Reveal(b.Owner, b.Center, b.IsComplete ? b.Type.Vision : b.Type.Vision / 2, false);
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
                        if (other.Owner == owner || !other.IsAlive) continue;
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
                if (b.Owner == owner || !b.IsAlive) continue;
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

        readonly Fix[] damageBonus = new Fix[PlayerCount];
        readonly Fix[] rangeBonus = new Fix[PlayerCount];

        /// <summary>Extra weapon damage for this player's units, as a fraction (0.15 = +15%).</summary>
        public Fix DamageBonus(int player) => damageBonus[player];

        /// <summary>Extra weapon range for this player's units, in world units.</summary>
        public Fix RangeBonus(int player) => rangeBonus[player];

        /// <summary>Recomputed every tick from the upgrade buildings (derived state, so not hashed separately).</summary>
        void UpdateUpgrades()
        {
            for (int p = 0; p < PlayerCount; p++) { damageBonus[p] = Fix.Zero; rangeBonus[p] = Fix.Zero; }
            foreach (var b in buildings)
            {
                if (!b.IsComplete || !b.IsAlive) continue;
                if (b.Type.UpgradeDamage == Fix.Zero && b.Type.UpgradeRange == Fix.Zero) continue;
                // The Command HQ is what hands upgrades to your units: only upgrade buildings on a network with one count.
                var net = NetworkOf(b);
                if (net == null || !HasHeadquarters(net)) continue;
                Fix power = PowerFraction(b);
                damageBonus[b.Owner] += b.Type.UpgradeDamage * power;
                rangeBonus[b.Owner] += b.Type.UpgradeRange * power;
            }
        }

        /// <summary>A Command HQ (a depository that trains workers) is on this network - a scrap depot isn't enough.</summary>
        static bool HasHeadquarters(PowerNetwork net)
        {
            foreach (var d in net.Depositories)
                foreach (var t in d.Type.Trains) if (t.IsWorker) return true;
            return false;
        }

        Fix WeaponRange(SimUnit unit) => unit.Type.WeaponRange + rangeBonus[unit.Owner];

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
            UpdateUpgrades();
            HandOutUpgrades();

            foreach (var unit in units)
            {
                unit.Chasing = false;
                unit.Engaged = false;
                if (!unit.IsAlive) continue;
                if (unit.Cooldown > Fix.Zero) unit.Cooldown -= TickDuration;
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
                            sowner != unit.Owner && IsVisible(unit.Owner, sc) &&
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
                    if (!TryGetTarget(targetId, out int towner, out _, out _, out _, out _, out _) || (towner == unit.Owner && !order.Force) || targetId == unit.Id)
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
                                kowner != unit.Owner && IsVisible(unit.Owner, kc) &&
                                DistanceToTarget(unit, targetId, kx, ky, kw, kh, kc, out _) <= unit.Type.AcquireRange + Fix.FromInt(4);
                    if (keep && holding)
                    {
                        TryGetTarget(targetId, out _, out int hx, out int hy, out int hw, out int hh, out FixVec2 hc);
                        keep = DistanceToTarget(unit, targetId, hx, hy, hw, hh, hc, out FixVec2 haim) <= WeaponRange(unit) && ShotClear(unit, targetId, haim);
                    }
                    Fix range = WeaponRange(unit);
                    if (!keep) targetId = BestTarget(unit, holding || unit.Type.AcquireRange < range ? range : unit.Type.AcquireRange);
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
                    if (unit.Cooldown <= Fix.Zero)
                    {
                        Fire(unit, targetId, aim);
                        unit.Cooldown = unit.Type.WeaponCooldown;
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
                if (!b.IsComplete || !b.IsAlive) { b.TargetId = 0; continue; }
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
            Fix range = b.Type.WeaponRange + rangeBonus[b.Owner];
            int target = b.TargetId;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (target != 0 && TryGetTarget(target, out int owner, out int x, out int y, out int w, out int h, out FixVec2 c) &&
                    owner != b.Owner && IsVisible(b.Owner, c) && DistanceFrom(from, target, x, y, w, h, out FixVec2 aim) <= range &&
                    (TargetFlying(target) || Map.SightClear(from, aim)))
                {
                    b.TargetId = target;
                    if (b.Cooldown <= Fix.Zero)
                    {
                        var t = b.Type;
                        Shoot(b.Owner, 0, true, from, t.WeaponDamage, t.WeaponType, t.BonusVs, target, aim, b.Id);
                        b.Cooldown = t.WeaponCooldown;
                    }
                    return;
                }
                target = attempt == 0 ? BestTarget(b.Owner, from, range) : 0;
                if (target == 0) break;
            }
            b.TargetId = 0;
        }

        bool TargetFlying(int id) => id > 0 && unitsById.TryGetValue(id, out var u) && u.Type.Flying;

        /// <summary>
        /// A repair building: heals the most damaged (lowest share of health) of its owner's units that is standing
        /// still within heal_range of it, at heal_rate per second (less when short of power). Ties go to the lower id.
        /// </summary>
        void UpdateRepair(SimBuilding b)
        {
            b.TargetId = 0;
            Fix power = PowerFraction(b);
            if (power == Fix.Zero) return;
            FixVec2 c = b.Center;
            Fix range2 = b.Type.HealRange * b.Type.HealRange;
            SimUnit best = null;
            foreach (var u in units)
            {
                if (u.Owner != b.Owner || !u.IsAlive || u.Hp >= u.Type.Hp || u.IsMoving) continue;
                if (FixVec2.SqrDistance(u.Position, c) > range2) continue;
                // Lower share of health first: u.Hp / u.max < best.Hp / best.max, cross-multiplied to stay exact.
                if (best == null || u.Hp * best.Type.Hp < best.Hp * u.Type.Hp) best = u;
            }
            if (best == null) return;
            best.Hp = Fix.Min(best.Type.Hp, best.Hp + b.Type.HealRate * TickDuration * power);
            b.TargetId = best.Id;
        }

        void ReturnToGuard(SimUnit unit)
        {
            Map.WorldToTile(unit.GuardPosition, out int gx, out int gy);
            unit.Chasing = true;
            if (!StepToward(unit, gx, gy, 1, 1)) unit.HasGuard = false;
        }

        void Fire(SimUnit shooter, int targetId, FixVec2 aim)
        {
            var t = shooter.Type;
            Shoot(shooter.Owner, t.TypeId, false, shooter.Position, t.WeaponDamage, t.WeaponType, t.BonusVs, targetId, aim, shooter.Id);
        }

        /// <summary>One shot from a unit or an armed building: records it for the view and deals the damage.</summary>
        void Shoot(int owner, int unitType, bool fromBuilding, FixVec2 from, Fix weaponDamage, string weaponType,
                   Dictionary<string, Fix> bonusVs, int targetId, FixVec2 aim, int shooterId)
        {
            RecentShots.Add(new ShotEvent { Tick = Tick, Owner = owner, UnitType = unitType, FromBuilding = fromBuilding, From = from, To = aim, ShooterId = shooterId });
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
                u.Hp -= Damage(w, u.Type.ArmorClass, u.Type.Armor, u.Type.Resist, InCover(u));
                if (u.Hp <= Fix.Zero && !pendingDeadUnits.Contains(u)) pendingDeadUnits.Add(u);
                return;
            }
            if (buildingsById.TryGetValue(targetId, out var b))
            {
                b.Hp -= Damage(w, "building", b.Type.Armor, b.Type.Resist, false);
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
            Fix raw = w.Damage * (Fix.One + damageBonus[w.Owner]) * bonus;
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
            int alive = 0, last = -1;
            for (int p = 0; p < PlayerCount; p++) if (!Defeated[p]) { alive++; last = p; }
            if (alive <= 1) Winner = last >= 0 ? last : 0;
        }

        void TrimEvents()
        {
            RecentShots.RemoveAll(e => e.Tick < Tick - EventHistoryTicks);
            RecentDeaths.RemoveAll(e => e.Tick < Tick - EventHistoryTicks);
            RecentUpgrades.RemoveAll(e => e.Tick < Tick - EventHistoryTicks);
        }

        // ---------- Orders ----------

        void OrderAttack(SimCommand c)
        {
            bool force = c.Param == 1;
            if (!TryGetTarget(c.TargetId, out int owner, out _, out _, out _, out _, out _) || (owner == c.Player && !force)) return;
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

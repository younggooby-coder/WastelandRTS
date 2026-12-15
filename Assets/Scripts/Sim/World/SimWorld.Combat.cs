using System.Collections.Generic;

namespace Wasteland.Sim
{
    /// <summary>A shot, for the view to draw (not part of the game state).</summary>
    public struct ShotEvent
    {
        public int Tick;
        public int Owner;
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
    ///  - Damage per shot: weapon damage x bonus vs the target's armor class, minus armor, at least min_damage of
    ///    it; a unit next to a ruin or wreck is in cover and takes cover_reduction less.
    ///  - Destroyed units and buildings leave a salvage pile: salvage_fraction of their scrap cost.
    ///  - A player whose last depository is destroyed loses (sandbox only).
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
                if (u.IsAlive) Reveal(u.Owner, u.Position, u.Type.Vision);
            foreach (var b in buildings)
                if (b.IsAlive) Reveal(b.Owner, b.Center, b.IsComplete ? b.Type.Vision : b.Type.Vision / 2);
        }

        void Reveal(int player, FixVec2 center, Fix radius)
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
                    if (!TileRayClear(cx, cy, tx, ty)) continue;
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
                int t = -id - 1;
                if (t >= pipeOwner.Length || pipeOwner[t] < 0 || pipeProgress[t] < Data.Pipes.BuildTimePerTile) return false;
                owner = pipeOwner[t];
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
        Fix DistanceToTarget(SimUnit unit, int id, int x, int y, int w, int h, FixVec2 center, out FixVec2 aim)
        {
            if (id > 0 && unitsById.TryGetValue(id, out var target))
            {
                aim = target.Position;
                Fix d = FixVec2.Distance(unit.Position, target.Position) - target.Type.Radius;
                return d > Fix.Zero ? d : Fix.Zero;
            }
            aim = ClosestPointOnArea(unit.Position, x, y, w, h);
            return FixVec2.Distance(unit.Position, aim);
        }

        /// <summary>
        /// The best visible enemy within range: armed units first, then workers, then buildings; nearest first;
        /// ties to the lower id.
        /// </summary>
        int BestTarget(SimUnit unit, Fix range)
        {
            int bestId = 0, bestPriority = int.MaxValue;
            Fix bestDistance = Fix.MaxValue;
            Fix range2 = (range + Fix.One) * (range + Fix.One);

            int reach = (range / SpatialGrid.CellSize).FloorToInt() + 1;
            grid.CellOf(unit.Position, out int cx, out int cy);
            for (int gy = cy - reach; gy <= cy + reach; gy++)
            {
                for (int gx = cx - reach; gx <= cx + reach; gx++)
                {
                    for (int j = grid.First(gx, gy); j >= 0; j = grid.Next(j))
                    {
                        var other = units[j];
                        if (other.Owner == unit.Owner || !other.IsAlive) continue;
                        Fix d2 = FixVec2.SqrDistance(other.Position, unit.Position);
                        if (d2 > range2 || !IsVisible(unit.Owner, other.Position)) continue;
                        int priority = other.Type.HasWeapon ? 0 : 1;
                        if (Better(priority, d2, other.Id, bestPriority, bestDistance, bestId))
                        {
                            bestPriority = priority; bestDistance = d2; bestId = other.Id;
                        }
                    }
                }
            }
            if (bestPriority <= 1) return bestId;

            foreach (var b in buildings)
            {
                if (b.Owner == unit.Owner || !b.IsAlive) continue;
                FixVec2 c = ClosestPointOnArea(unit.Position, b.X, b.Y, b.Width, b.Height);
                Fix d2 = FixVec2.SqrDistance(c, unit.Position);
                if (d2 > range2 || !IsVisible(unit.Owner, c)) continue;
                if (Better(2, d2, b.Id, bestPriority, bestDistance, bestId))
                {
                    bestPriority = 2; bestDistance = d2; bestId = b.Id;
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

        void UpdateCombat()
        {
            if (Tick % VisionRefreshTicks == 0) RefreshVision();
            TrimEvents();

            foreach (var unit in units)
            {
                unit.Chasing = false;
                unit.Engaged = false;
                if (!unit.IsAlive) continue;
                if (unit.Cooldown > Fix.Zero) unit.Cooldown -= TickDuration;
                if (!unit.Type.HasWeapon) { unit.TargetId = 0; continue; }

                var order = unit.CurrentOrder;
                bool explicitAttack = order != null && order.Type == OrderType.Attack;
                bool attackMove = order != null && order.Type == OrderType.AttackMove;
                bool idle = order == null;
                if (!explicitAttack && !attackMove && !idle) { unit.TargetId = 0; continue; } // moving or working: hold fire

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
                    if (!TryGetTarget(targetId, out int towner, out _, out _, out _, out _, out _) || towner == unit.Owner)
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
                    if (!keep) targetId = BestTarget(unit, unit.Type.AcquireRange > unit.Type.WeaponRange ? unit.Type.AcquireRange : unit.Type.WeaponRange);
                }
                unit.TargetId = targetId;

                if (targetId == 0)
                {
                    // Nothing to fight: an idle unit that chased something walks back to where it stood.
                    if (idle && unit.HasGuard && FixVec2.SqrDistance(unit.Position, unit.GuardPosition) > Fix.FromInt(4))
                        ReturnToGuard(unit);
                    continue;
                }

                TryGetTarget(targetId, out _, out int x, out int y, out int w, out int h, out FixVec2 center);
                Fix distance = DistanceToTarget(unit, targetId, x, y, w, h, center, out FixVec2 aim);
                unit.Engaged = true;

                if (distance <= unit.Type.WeaponRange && Map.SightClear(unit.Position, aim))
                {
                    FaceToward(unit, aim);
                    if (unit.Cooldown <= Fix.Zero)
                    {
                        Fire(unit, targetId, aim);
                        unit.Cooldown = unit.Type.WeaponCooldown;
                    }
                    continue;
                }

                // Out of range (or a ruin in the way): close in - unless an idle unit has strayed too far.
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

            foreach (var dead in pendingDeadUnits) dead.Hp = Fix.Zero;
        }

        void ReturnToGuard(SimUnit unit)
        {
            Map.WorldToTile(unit.GuardPosition, out int gx, out int gy);
            unit.Chasing = true;
            if (!StepToward(unit, gx, gy, 1, 1)) unit.HasGuard = false;
        }

        void Fire(SimUnit shooter, int targetId, FixVec2 aim)
        {
            RecentShots.Add(new ShotEvent { Tick = Tick, Owner = shooter.Owner, From = shooter.Position, To = aim });

            if (targetId < 0)
            {
                int t = -targetId - 1;
                pipeHp[t] -= Damage(shooter, "building", Fix.Zero, false);
                if (pipeHp[t] <= Fix.Zero) DestroyPipe(t);
                return;
            }
            if (unitsById.TryGetValue(targetId, out var u))
            {
                u.Hp -= Damage(shooter, u.Type.ArmorClass, u.Type.Armor, InCover(u));
                if (u.Hp <= Fix.Zero && !pendingDeadUnits.Contains(u)) pendingDeadUnits.Add(u);
                return;
            }
            if (buildingsById.TryGetValue(targetId, out var b))
            {
                b.Hp -= Damage(shooter, "building", b.Type.Armor, false);
                if (b.Hp <= Fix.Zero && !pendingDeadBuildings.Contains(b)) pendingDeadBuildings.Add(b);
            }
        }

        Fix Damage(SimUnit shooter, string armorClass, Fix armor, bool cover)
        {
            Fix raw = shooter.Type.WeaponDamage * shooter.Type.Bonus(armorClass);
            Fix dealt = Fix.Max(raw - armor, raw * Data.Combat.MinDamage);
            if (cover) dealt = dealt * (Fix.One - Data.Combat.CoverReduction);
            return dealt;
        }

        /// <summary>In cover: standing next to a ruin or a wreck.</summary>
        bool InCover(SimUnit u)
        {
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

        void RemoveBuilding(SimBuilding b)
        {
            buildings.Remove(b);
            buildingsById.Remove(b.Id);
            Map.SetBlocked(b.X, b.Y, b.Width, b.Height, false);
            for (int i = b.X; i < b.X + b.Width; i++)
                for (int j = b.Y; j < b.Y + b.Height; j++)
                    buildingAt[j * Map.Width + i] = 0;
            foreach (var n in nodes) if (n.OccupiedBy == b.Id) n.OccupiedBy = 0;
            networksDirty = true;
            PipeVersion++;
            DropSalvage(b.Center, b.Type.Cost);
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
            int amount = (Data.Combat.SalvageFraction * cost[scrap]).FloorToInt();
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
                bool hasDepository = false;
                foreach (var b in buildings) if (b.Owner == p && b.Store != null) { hasDepository = true; break; }
                if (!hasDepository) Defeated[p] = true;
            }
            int alive = 0, last = -1;
            for (int p = 0; p < PlayerCount; p++) if (!Defeated[p]) { alive++; last = p; }
            if (alive <= 1) Winner = last >= 0 ? last : 0;
        }

        void TrimEvents()
        {
            RecentShots.RemoveAll(e => e.Tick < Tick - EventHistoryTicks);
            RecentDeaths.RemoveAll(e => e.Tick < Tick - EventHistoryTicks);
        }

        // ---------- Orders ----------

        void OrderAttack(SimCommand c)
        {
            if (!TryGetTarget(c.TargetId, out int owner, out _, out _, out _, out _, out _) || owner == c.Player) return;
            foreach (var u in OwnedUnits(c))
                if (u.Type.HasWeapon) GiveOrder(u, new UnitOrder { Type = OrderType.Attack, TargetId = c.TargetId }, c.Queued);
        }

        /// <summary>Hit points of a finished pipe tile (for the view).</summary>
        public Fix PipeHpAt(int tx, int ty) => Map.InBounds(tx, ty) ? pipeHp[ty * Map.Width + tx] : Fix.Zero;

        /// <summary>Called when a pipe tile is finished, so it has hit points.</summary>
        void PipeFinished(int t) => pipeHp[t] = Fix.FromInt(Data.Combat.PipeHp);
    }
}

namespace Wasteland.Sim
{
    /// <summary>
    /// Phase 1 movement. Each tick:
    ///  1. Attack-move units with an enemy in range hold (Engaged); Phase 3 makes them shoot.
    ///  2. Every moving unit steps toward an aim point: straight at its formation spot when the line is clear,
    ///     otherwise as far along the group's flow field as it can see.
    ///  3. Overlapping units push apart. Idle units give way to moving ones, and units meeting head-on both
    ///     sidestep to their right, so crowds and crossing columns flow instead of locking up.
    ///  4. Nobody ends up inside a ruin: units are pushed back out of walls and corners.
    /// A group finishes when each unit reaches its spot, or is held up by groupmates that already have (so a
    /// crowd settles around the goal instead of fighting over it), or has been stuck near the goal for a moment.
    /// Tested offline with a port of this code: 200 units cross the city on three maps, squeeze single-file
    /// through a one-tile gap, and two 100-unit armies swap corners head-on, all with no unit giving up.
    /// </summary>
    public sealed partial class SimWorld
    {
        static readonly Fix DirectRange = Fix.FromInt(24);   // within this, try walking straight at the spot
        const int LookAheadTiles = 4;
        const int StuckNearGoalTicks = 30;                   // 1.5 s
        const int StuckGiveUpTicks = 200;                    // 10 s
        static readonly Fix ContactArriveDistance = Fix.FromInt(4);
        const int ContactArriveStuckTicks = 10;              // 0.5 s

        static readonly Fix Quarter = Fix.Ratio(1, 4);
        static readonly Fix ThreeQuarters = Fix.Ratio(3, 4);

        // ---------- 1. Attack-move engagement ----------

        void UpdateEngagement()
        {
            for (int i = 0; i < units.Count; i++)
            {
                var unit = units[i];
                var order = unit.CurrentOrder;
                if (order == null || order.Type != OrderType.AttackMove) { unit.Engaged = false; continue; }

                int enemy = NearestEnemy(i, unit.Type.AcquireRange);
                unit.Engaged = enemy >= 0;
                if (unit.Engaged)
                {
                    var toEnemy = units[enemy].Position - unit.Position;
                    Fix d = toEnemy.Magnitude;
                    if (d > Fix.Zero) unit.Facing = toEnemy / d;
                }
            }
        }

        /// <summary>Index of the closest enemy within range, or -1. Ties go to the lower unit id.</summary>
        int NearestEnemy(int index, Fix range)
        {
            var unit = units[index];
            int reach = (range / SpatialGrid.CellSize).FloorToInt() + 1;
            grid.CellOf(unit.Position, out int cx, out int cy);
            Fix best = range * range;
            int found = -1;

            for (int y = cy - reach; y <= cy + reach; y++)
            {
                for (int x = cx - reach; x <= cx + reach; x++)
                {
                    for (int j = grid.First(x, y); j >= 0; j = grid.Next(j))
                    {
                        var other = units[j];
                        if (other.Owner == unit.Owner) continue;
                        Fix d2 = FixVec2.SqrDistance(other.Position, unit.Position);
                        if (d2 < best || (d2 == best && found >= 0 && j < found))
                        {
                            best = d2;
                            found = j;
                        }
                    }
                }
            }
            return found;
        }

        // ---------- 2. Steering ----------

        void MoveUnits()
        {
            foreach (var unit in units)
            {
                var order = unit.CurrentOrder;
                if (order == null || unit.Engaged) continue;

                Fix step = unit.Type.Speed * TickDuration;
                FixVec2 toSpot = order.Target - unit.Position;
                Fix distance = toSpot.Magnitude;

                if (distance <= step)
                {
                    if (!Map.IsBlocked(order.Target)) unit.Position = order.Target;
                    CompleteOrder(unit, false);
                    continue;
                }
                // Bumped into a groupmate that has already arrived: stop if this unit is practically at its own spot,
                // or has been held up for a moment (its spot is taken or crowded). Stopping on any bump made late
                // arrivals pile up at the near edge of the formation instead of filling it.
                if (unit.TouchedArrivedGroupmate &&
                    (distance <= ContactArriveDistance || (unit.StuckTicks >= ContactArriveStuckTicks && distance <= order.GroupRadius)))
                {
                    CompleteOrder(unit, false);
                    continue;
                }
                if (unit.StuckTicks >= StuckNearGoalTicks && distance <= order.GroupRadius * 2) { CompleteOrder(unit, false); continue; }
                if (unit.StuckTicks >= StuckGiveUpTicks) { CompleteOrder(unit, true); continue; }

                if (!ChooseAim(unit, order, distance, out FixVec2 aim)) { CompleteOrder(unit, true); continue; }

                FixVec2 toAim = aim - unit.Position;
                Fix aimDistance = toAim.Magnitude;
                if (aimDistance == Fix.Zero) continue;

                FixVec2 direction = toAim / aimDistance;
                unit.Facing = direction;
                unit.Position += direction * Fix.Min(step, aimDistance);
            }
        }

        /// <summary>Picks where to head this tick. False if the goal can't be reached from here at all.</summary>
        bool ChooseAim(SimUnit unit, UnitOrder order, Fix distance, out FixVec2 aim)
        {
            aim = order.Target;
            if (distance <= DirectRange && Pathfinder.LineIsClear(unit.Position, order.Target)) return true;

            FlowField field = Pathfinder.GetField(order.GoalX, order.GoalY);
            Map.WorldToTile(unit.Position, out int tx, out int ty);
            if (!field.Reaches(tx, ty)) return Map.IsBlocked(tx, ty); // inside a wall: let the wall push sort it out

            // Look a few tiles down the field and aim at the farthest one in plain view. This smooths the
            // 8-direction grid into natural-looking lines and lets units cut across open ground.
            int x = tx, y = ty;
            for (int k = 0; k < LookAheadTiles; k++)
            {
                if (!field.TryGetNext(x, y, out int nx, out int ny)) break;
                x = nx;
                y = ny;
                FixVec2 center = Map.TileCenter(x, y);
                if (k > 0 && !Pathfinder.LineIsClear(unit.Position, center)) break;
                aim = center;
            }
            return true;
        }

        void CompleteOrder(SimUnit unit, bool abandoned)
        {
            var order = unit.Orders[0];
            unit.Orders.RemoveAt(0);
            unit.LastGroupId = order.GroupId;
            unit.StuckTicks = 0;
            unit.Engaged = false;
            if (abandoned) Stats.OrdersAbandoned++;
            else Stats.OrdersCompleted++;
        }

        // ---------- 3. Separation ----------

        void Separate()
        {
            foreach (var unit in units) unit.TouchedArrivedGroupmate = false;

            for (int i = 0; i < units.Count; i++)
            {
                var a = units[i];
                grid.CellOf(a.Position, out int cx, out int cy);
                for (int y = cy - 1; y <= cy + 1; y++)
                    for (int x = cx - 1; x <= cx + 1; x++)
                        for (int j = grid.First(x, y); j >= 0; j = grid.Next(j))
                            if (j > i) Resolve(a, units[j]);
            }
        }

        void Resolve(SimUnit a, SimUnit b)
        {
            Fix minDistance = a.Type.Radius + b.Type.Radius;
            FixVec2 delta = b.Position - a.Position;
            Fix d2 = delta.SqrMagnitude;
            if (d2 >= minDistance * minDistance) return;

            Fix d = Fix.Sqrt(d2);
            Fix overlap = minDistance - d;
            FixVec2 normal = d > Fix.Zero
                ? delta / d
                : ((a.Id + b.Id) % 2 == 0 ? new FixVec2(Fix.One, Fix.Zero) : new FixVec2(Fix.Zero, Fix.One));

            bool aMoving = a.IsMoving, bMoving = b.IsMoving;
            Fix aShare = Fix.Half, bShare = Fix.Half;
            if (aMoving && !bMoving) { aShare = Quarter; bShare = ThreeQuarters; }
            else if (!aMoving && bMoving) { aShare = ThreeQuarters; bShare = Quarter; }

            a.Position -= normal * (overlap * aShare);
            b.Position += normal * (overlap * bShare);

            // Meeting head-on: both step to their own right, like people in a corridor.
            if (aMoving && bMoving && a.Facing.X * b.Facing.X + a.Facing.Y * b.Facing.Y < Fix.Zero)
            {
                Fix side = overlap * Quarter;
                a.Position += new FixVec2(a.Facing.Y, -a.Facing.X) * side;
                b.Position += new FixVec2(b.Facing.Y, -b.Facing.X) * side;
            }

            if (a.Owner == b.Owner)
            {
                if (a.HasOrders && !b.HasOrders && b.LastGroupId == a.CurrentOrder.GroupId) a.TouchedArrivedGroupmate = true;
                if (b.HasOrders && !a.HasOrders && a.LastGroupId == b.CurrentOrder.GroupId) b.TouchedArrivedGroupmate = true;
            }
        }

        // ---------- 4. Walls and progress ----------

        void ResolveWallsAndProgress()
        {
            foreach (var unit in units)
            {
                ResolveWalls(unit);

                if (unit.IsMoving)
                {
                    Fix step = unit.Type.Speed * TickDuration;
                    Fix moved = FixVec2.Distance(unit.Position, unit.PreviousPosition);
                    if (moved * 4 < step) unit.StuckTicks++;
                    else if (unit.StuckTicks > 0) unit.StuckTicks = unit.StuckTicks > 2 ? unit.StuckTicks - 2 : 0;
                }
                else unit.StuckTicks = 0;
            }
        }

        void ResolveWalls(SimUnit unit)
        {
            FixVec2 p = unit.Position;

            // Pushed into a ruin: undo the move, one axis at a time if that's enough.
            if (Map.IsBlocked(p))
            {
                var keepX = new FixVec2(p.X, unit.PreviousPosition.Y);
                var keepY = new FixVec2(unit.PreviousPosition.X, p.Y);
                if (!Map.IsBlocked(keepX)) p = keepX;
                else if (!Map.IsBlocked(keepY)) p = keepY;
                else p = unit.PreviousPosition;
            }

            Map.WorldToTile(p, out int tx, out int ty);
            if (Map.IsBlocked(tx, ty)) { unit.Position = p; return; }

            Fix r = unit.Type.Radius;
            Fix size = MapGrid.TileSize;
            Fix minX = size * tx, maxX = size * (tx + 1);
            Fix minY = size * ty, maxY = size * (ty + 1);
            Fix x = p.X, y = p.Y;

            // Keep the unit's body out of the blocked tiles beside it.
            bool west = Map.IsBlocked(tx - 1, ty), east = Map.IsBlocked(tx + 1, ty);
            bool south = Map.IsBlocked(tx, ty - 1), north = Map.IsBlocked(tx, ty + 1);
            if (west && x < minX + r) x = minX + r;
            if (east && x > maxX - r) x = maxX - r;
            if (south && y < minY + r) y = minY + r;
            if (north && y > maxY - r) y = maxY - r;

            // And off the corners of blocked tiles diagonally next to it.
            if (!west && !south && Map.IsBlocked(tx - 1, ty - 1)) PushFromCorner(ref x, ref y, minX, minY, r);
            if (!east && !south && Map.IsBlocked(tx + 1, ty - 1)) PushFromCorner(ref x, ref y, maxX, minY, r);
            if (!west && !north && Map.IsBlocked(tx - 1, ty + 1)) PushFromCorner(ref x, ref y, minX, maxY, r);
            if (!east && !north && Map.IsBlocked(tx + 1, ty + 1)) PushFromCorner(ref x, ref y, maxX, maxY, r);

            unit.Position = new FixVec2(x, y);
        }

        static void PushFromCorner(ref Fix x, ref Fix y, Fix cornerX, Fix cornerY, Fix r)
        {
            Fix dx = x - cornerX, dy = y - cornerY;
            Fix d2 = dx * dx + dy * dy;
            if (d2 >= r * r || d2 == Fix.Zero) return;
            Fix d = Fix.Sqrt(d2);
            x = cornerX + dx * r / d;
            y = cornerY + dy * r / d;
        }
    }
}

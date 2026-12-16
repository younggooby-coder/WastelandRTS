using System.Collections.Generic;

namespace Wasteland.Sim
{
    /// <summary>
    /// Hands out flow fields (cached by goal tile) and answers the two other questions movement asks:
    /// "where is the nearest walkable tile to this point?" and "is the straight line between two points clear?".
    /// The cache only saves time: a field is a pure function of the map and the goal, so whether it was cached
    /// or rebuilt never changes the game. That's why none of this is in the state hash.
    /// </summary>
    public sealed class Pathfinder
    {
        const int Capacity = 48;

        readonly MapGrid map;
        readonly Dictionary<long, FlowField> cache = new Dictionary<long, FlowField>();
        int clock;
        int mapVersion;

        /// <summary>How many fields have been built (for the debug panel).</summary>
        public int FieldsBuilt { get; private set; }
        public int CachedFields => cache.Count;

        public Pathfinder(MapGrid map) { this.map = map; }

        /// <summary>Field toward one goal tile (move orders).</summary>
        public FlowField GetField(int goalX, int goalY, int player = MapGrid.AnyPlayer)
        {
            player = Who(player);
            long key = (goalY * map.Width + goalX) | PlayerBits(player);
            var field = Lookup(key);
            if (field != null) return field;
            return Store(key, new FlowField(map, goalX, goalY, player));
        }

        /// <summary>With no gates on the map everyone's fields are the same, so they're shared.</summary>
        int Who(int player) => map.GateCount > 0 ? player : MapGrid.AnyPlayer;

        static long PlayerBits(int player) => (long)(player + 2) << 56;

        /// <summary>
        /// Field toward any open tile touching (or inside) a rectangle: how workers reach a wreck, a building
        /// or a pipe tile from whichever side is closest.
        /// </summary>
        public FlowField GetFieldToArea(int x, int y, int w, int h, int player = MapGrid.AnyPlayer)
        {
            player = Who(player);
            long key = (1L << 62) | ((long)x << 42) | ((long)y << 28) | ((long)w << 14) | (long)h | PlayerBits(player);
            var field = Lookup(key);
            if (field != null) return field;

            var goals = new List<int>();
            for (int ty = y - 1; ty <= y + h; ty++)
                for (int tx = x - 1; tx <= x + w; tx++)
                    if (!map.IsBlockedFor(player, tx, ty)) goals.Add(ty * map.Width + tx);
            return Store(key, new FlowField(map, goals, player));
        }

        FlowField Lookup(long key)
        {
            clock++;
            if (mapVersion != map.Version)
            {
                cache.Clear(); // a building went up or a wreck was emptied: every field may be out of date
                mapVersion = map.Version;
            }
            if (!cache.TryGetValue(key, out var field)) return null;
            field.LastUsed = clock;
            return field;
        }

        FlowField Store(long key, FlowField field)
        {
            if (cache.Count >= Capacity) EvictOldest();
            field.LastUsed = clock;
            cache.Add(key, field);
            FieldsBuilt++;
            return field;
        }

        void EvictOldest()
        {
            long oldestKey = -1;
            int oldest = int.MaxValue;
            foreach (var kv in cache)
                if (kv.Value.LastUsed < oldest) { oldest = kv.Value.LastUsed; oldestKey = kv.Key; }
            if (oldestKey >= 0) cache.Remove(oldestKey);
        }

        /// <summary>
        /// The walkable tile nearest to (tx, ty), searching outward in square rings. Clicking on a ruin
        /// sends units to the closest open ground beside it.
        /// </summary>
        public bool NearestWalkable(int tx, int ty, out int rx, out int ry, int player = MapGrid.AnyPlayer)
        {
            rx = tx;
            ry = ty;
            if (!map.IsBlockedFor(player, tx, ty)) return true;

            for (int ring = 1; ring < 48; ring++)
            {
                int best = int.MaxValue;
                for (int dy = -ring; dy <= ring; dy++)
                {
                    for (int dx = -ring; dx <= ring; dx++)
                    {
                        if (dx != -ring && dx != ring && dy != -ring && dy != ring) continue; // ring edge only
                        int x = tx + dx, y = ty + dy;
                        if (map.IsBlockedFor(player, x, y)) continue;
                        int d2 = dx * dx + dy * dy;
                        if (d2 < best) { best = d2; rx = x; ry = y; }
                    }
                }
                if (best != int.MaxValue) return true;
            }
            return false;
        }

        /// <summary>
        /// True when a unit of this radius can drive straight from a to b without its body touching anything
        /// blocked: checks the centre line and both edges of the unit's path every quarter tile. (The centre line
        /// alone let units clip building corners and get stuck against them.)
        /// </summary>
        public bool PathIsClear(FixVec2 a, FixVec2 b, Fix radius, int player = MapGrid.AnyPlayer)
        {
            FixVec2 delta = b - a;
            Fix length = delta.Magnitude;
            if (length == Fix.Zero) return !map.IsBlockedFor(player, b);
            // Slightly under the full radius: wall pushing parks units exactly one radius off a wall, and that
            // shouldn't count as touching it.
            FixVec2 side = new FixVec2(Fix.Zero - delta.Y, delta.X) / length * (radius * Fix.Ratio(9, 10));
            int steps = (length * 4 / MapGrid.TileSize).FloorToInt() + 1;
            for (int i = 1; i <= steps; i++)
            {
                FixVec2 p = a + delta * Fix.Ratio(i, steps);
                if (map.IsBlockedFor(player, p) || map.IsBlockedFor(player, p + side) || map.IsBlockedFor(player, p - side)) return false;
            }
            return true;
        }

        /// <summary>True when nothing blocks the straight line from a to b (checked every half tile).</summary>
        public bool LineIsClear(FixVec2 a, FixVec2 b)
        {
            FixVec2 delta = b - a;
            Fix length = delta.Magnitude;
            int steps = (length * 2 / MapGrid.TileSize).FloorToInt() + 1;
            for (int i = 1; i <= steps; i++)
            {
                FixVec2 p = a + delta * Fix.Ratio(i, steps);
                if (map.IsBlocked(p)) return false;
            }
            return true;
        }
    }
}

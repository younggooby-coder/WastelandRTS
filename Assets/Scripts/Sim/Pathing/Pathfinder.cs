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
        readonly Dictionary<int, FlowField> cache = new Dictionary<int, FlowField>();
        int clock;

        /// <summary>How many fields have been built (for the debug panel).</summary>
        public int FieldsBuilt { get; private set; }
        public int CachedFields => cache.Count;

        public Pathfinder(MapGrid map) { this.map = map; }

        public FlowField GetField(int goalX, int goalY)
        {
            clock++;
            int key = goalY * map.Width + goalX;
            if (cache.TryGetValue(key, out var field))
            {
                field.LastUsed = clock;
                return field;
            }

            if (cache.Count >= Capacity) EvictOldest();
            field = new FlowField(map, goalX, goalY) { LastUsed = clock };
            cache.Add(key, field);
            FieldsBuilt++;
            return field;
        }

        void EvictOldest()
        {
            int oldestKey = -1, oldest = int.MaxValue;
            foreach (var kv in cache)
                if (kv.Value.LastUsed < oldest) { oldest = kv.Value.LastUsed; oldestKey = kv.Key; }
            if (oldestKey >= 0) cache.Remove(oldestKey);
        }

        /// <summary>
        /// The walkable tile nearest to (tx, ty), searching outward in square rings. Clicking on a ruin
        /// sends units to the closest open ground beside it.
        /// </summary>
        public bool NearestWalkable(int tx, int ty, out int rx, out int ry)
        {
            rx = tx;
            ry = ty;
            if (!map.IsBlocked(tx, ty)) return true;

            for (int ring = 1; ring < 48; ring++)
            {
                int best = int.MaxValue;
                for (int dy = -ring; dy <= ring; dy++)
                {
                    for (int dx = -ring; dx <= ring; dx++)
                    {
                        if (dx != -ring && dx != ring && dy != -ring && dy != ring) continue; // ring edge only
                        int x = tx + dx, y = ty + dy;
                        if (map.IsBlocked(x, y)) continue;
                        int d2 = dx * dx + dy * dy;
                        if (d2 < best) { best = d2; rx = x; ry = y; }
                    }
                }
                if (best != int.MaxValue) return true;
            }
            return false;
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

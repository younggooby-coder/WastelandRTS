using UnityEngine;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// The visual shape of the ground, worked out from the map's tile elevations: one height per tile corner.
    /// The valley floor stays at exactly y = 0 (everything that walks or is built sits there), and a corner only
    /// rises when every tile around it is hill, so hills start at their own edge and never lift the ground a unit
    /// stands on. Heights climb with each elevation level, with a little seeded noise and a smoothing pass so the
    /// hills roll instead of stepping. Flat maps have no shape (HeightAt is 0 everywhere).
    /// Shared by the terrain mesh, the fog sheet draped over it and aircraft, which climb over the hills.
    /// Visual only; the simulation uses the tile elevations themselves.
    /// </summary>
    public static class TerrainShape
    {
        public const float LevelHeight = 3f;

        static float[] heights;     // (Width + 1) x (Height + 1) corner heights, or null when flat
        static int columns, rows;
        static float tile;

        public static bool IsFlat => heights == null;
        public static int Columns => columns;
        public static int Rows => rows;

        static MapGrid built;

        /// <summary>Works out the shape for this map, once (any view can call it; the first one does the work).</summary>
        public static void Ensure(MapGrid map)
        {
            if (map == built) return;
            built = map;
            Build(map);
        }

        static void Build(MapGrid map)
        {
            tile = MapGrid.TileSize.ToFloat();
            if (map.Type == MapType.Ruins) { heights = null; return; }

            columns = map.Width + 1;
            rows = map.Height + 1;
            var raw = new float[columns * rows];
            var floor = new bool[columns * rows];
            var rng = new System.Random(map.Seed ^ 0x7E44A1);
            for (int vy = 0; vy < rows; vy++)
                for (int vx = 0; vx < columns; vx++)
                {
                    int lowest = int.MaxValue;
                    bool open = false;
                    for (int ty = vy - 1; ty <= vy; ty++)
                        for (int tx = vx - 1; tx <= vx; tx++)
                        {
                            if (!map.InBounds(tx, ty)) continue;
                            int e = map.ElevationAt(tx, ty);
                            if (e == 0) open = true;
                            if (e < lowest) lowest = e;
                        }
                    bool edge = vx == 0 || vy == 0 || vx == columns - 1 || vy == rows - 1;
                    int i = vy * columns + vx;
                    floor[i] = open || edge || lowest == int.MaxValue;
                    raw[i] = floor[i] ? 0f : lowest * LevelHeight + (float)rng.NextDouble() * 1.4f;
                }

            // Smooth the hills (twice), keeping the valley floor exactly flat.
            for (int pass = 0; pass < 2; pass++)
            {
                var next = (float[])raw.Clone();
                for (int vy = 1; vy < rows - 1; vy++)
                    for (int vx = 1; vx < columns - 1; vx++)
                    {
                        int i = vy * columns + vx;
                        if (floor[i]) continue;
                        float sum = raw[i] * 4f + raw[i - 1] + raw[i + 1] + raw[i - columns] + raw[i + columns];
                        next[i] = sum / 8f;
                    }
                raw = next;
            }
            heights = raw;
        }

        /// <summary>Height of a tile corner (vertex), 0 on flat maps.</summary>
        public static float CornerHeight(int vx, int vy)
        {
            if (heights == null) return 0f;
            vx = Mathf.Clamp(vx, 0, columns - 1);
            vy = Mathf.Clamp(vy, 0, rows - 1);
            return heights[vy * columns + vx];
        }

        /// <summary>Ground height under a world point (smoothly between corners).</summary>
        public static float HeightAt(float x, float z)
        {
            if (heights == null) return 0f;
            float fx = x / tile, fz = z / tile;
            int x0 = Mathf.FloorToInt(fx), z0 = Mathf.FloorToInt(fz);
            float tx = fx - x0, tz = fz - z0;
            float a = CornerHeight(x0, z0), b = CornerHeight(x0 + 1, z0), c = CornerHeight(x0, z0 + 1), d = CornerHeight(x0 + 1, z0 + 1);
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), tz);
        }

        /// <summary>The highest ground within a radius (aircraft keep clear of all of it, not just the point below).</summary>
        public static float MaxHeightNear(float x, float z, float radius)
        {
            if (heights == null) return 0f;
            float best = 0f;
            for (float dz = -radius; dz <= radius; dz += tile)
                for (float dx = -radius; dx <= radius; dx += tile)
                    best = Mathf.Max(best, HeightAt(x + dx, z + dz));
            return best;
        }

        /// <summary>How far an aircraft drawn at its usual height must rise to stay well above the hills here.</summary>
        public static float FlyerLift(float x, float z) =>
            heights == null ? 0f : Mathf.Max(0f, MaxHeightNear(x, z, 2f) + 2.4f - UnitView.FlyHeight);
    }
}

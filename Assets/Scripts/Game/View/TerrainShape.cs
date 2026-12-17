using UnityEngine;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// The visual shape of the ground, worked out from the map: one height per tile corner. Walkable ground sits at
    /// its floor height (0 on the plains and valley floors; mesa tops and ramps higher - MapGrid.FloorAt), and a
    /// corner touching walkable ground takes the average floor of the walkable tiles round it, so ramps slope
    /// smoothly and hills start at their own edge. Corners with only hill round them climb with the hill's level,
    /// with a little seeded noise and a smoothing pass so hills roll instead of stepping. A steep road's cut through
    /// a hill gets floor heights that blend from the ground at one end to the ground at the other (relaxed over the
    /// cut tiles), so the road climbs. Flat maps have no shape (HeightAt is 0 everywhere).
    /// Shared by the terrain mesh, the fog sheet, units, buildings, pipes and aircraft. Visual only; the
    /// simulation's rules are flat.
    /// </summary>
    public static class TerrainShape
    {
        public const float LevelHeight = 3f;
        public static float FloorStep => LevelHeight / MapGrid.FloorStepsPerLevel;

        static float[] heights;     // (Width + 1) x (Height + 1) corner heights, or null when flat
        static int columns, rows;
        static float tile;

        public static bool IsFlat => heights == null;
        public static int Columns => columns;
        public static int Rows => rows;

        /// <summary>Goes up every time the shape is rebuilt (the terrain mesh and fog sheet rebuild to match).</summary>
        public static int Version { get; private set; }

        static MapGrid built;
        static int builtShape = -1;

        /// <summary>Works out the shape for this map, and again whenever a steep road changes it (any view can call
        /// it; the first one does the work).</summary>
        public static void Ensure(MapGrid map)
        {
            if (map == built && map.ShapeVersion == builtShape) return;
            built = map;
            builtShape = map.ShapeVersion;
            Build(map);
            Version++;
        }

        static void Build(MapGrid map)
        {
            tile = MapGrid.TileSize.ToFloat();
            if (map.Type == MapType.Ruins) { heights = null; return; }

            int w = map.Width, h = map.Height;
            // Floor height of every walkable tile (NaN on solid hill). Cut tiles start at the hill's height and are
            // relaxed towards their walkable neighbours, so a road through a cliff ramps from bottom to top.
            var floorH = new float[w * h];
            var isCut = new bool[w * h];
            bool anyCut = false;
            for (int ty = 0; ty < h; ty++)
                for (int tx = 0; tx < w; tx++)
                {
                    int i = ty * w + tx;
                    if (map.IsCut(tx, ty)) { isCut[i] = true; anyCut = true; floorH[i] = map.ElevationAt(tx, ty) * LevelHeight; }
                    else if (map.IsHill(tx, ty)) floorH[i] = float.NaN;
                    else floorH[i] = map.FloorAt(tx, ty) * FloorStep;
                }
            if (anyCut)
                for (int pass = 0; pass < 120; pass++)
                    for (int ty = 0; ty < h; ty++)
                        for (int tx = 0; tx < w; tx++)
                        {
                            int i = ty * w + tx;
                            if (!isCut[i]) continue;
                            float sum = 0f; int n = 0;
                            if (tx > 0 && !float.IsNaN(floorH[i - 1])) { sum += floorH[i - 1]; n++; }
                            if (tx < w - 1 && !float.IsNaN(floorH[i + 1])) { sum += floorH[i + 1]; n++; }
                            if (ty > 0 && !float.IsNaN(floorH[i - w])) { sum += floorH[i - w]; n++; }
                            if (ty < h - 1 && !float.IsNaN(floorH[i + w])) { sum += floorH[i + w]; n++; }
                            if (n > 0) floorH[i] = sum / n;
                        }

            columns = w + 1;
            rows = h + 1;
            var raw = new float[columns * rows];
            var fixedCorner = new bool[columns * rows];
            var rng = new System.Random(map.Seed ^ 0x7E44A1);
            for (int vy = 0; vy < rows; vy++)
                for (int vx = 0; vx < columns; vx++)
                {
                    int lowest = int.MaxValue, walk = 0;
                    float floorSum = 0f;
                    for (int ty = vy - 1; ty <= vy; ty++)
                        for (int tx = vx - 1; tx <= vx; tx++)
                        {
                            if (!map.InBounds(tx, ty)) continue;
                            float f = floorH[ty * w + tx];
                            if (!float.IsNaN(f)) { floorSum += f; walk++; }
                            else { int e = map.ElevationAt(tx, ty); if (e < lowest) lowest = e; }
                        }
                    bool edge = vx == 0 || vy == 0 || vx == columns - 1 || vy == rows - 1;
                    int i = vy * columns + vx;
                    float noise = (float)rng.NextDouble() * 1.4f; // drawn for every corner, so the hills keep their look
                    if (walk > 0) { fixedCorner[i] = true; raw[i] = floorSum / walk; }
                    else if (edge || lowest == int.MaxValue) { fixedCorner[i] = true; raw[i] = 0f; }
                    else raw[i] = lowest * LevelHeight + noise;
                }

            // Smooth the hills (twice), keeping walkable ground exactly where it is.
            for (int pass = 0; pass < 2; pass++)
            {
                var next = (float[])raw.Clone();
                for (int vy = 1; vy < rows - 1; vy++)
                    for (int vx = 1; vx < columns - 1; vx++)
                    {
                        int i = vy * columns + vx;
                        if (fixedCorner[i]) continue;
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

        /// <summary>How far an aircraft drawn at its usual height above the ground under it (Visuals.ToWorld adds that)
        /// must rise more to stay well above the hills nearby.</summary>
        public static float FlyerLift(float x, float z) =>
            heights == null ? 0f : Mathf.Max(0f, MaxHeightNear(x, z, 2f) + 2.4f - UnitView.FlyHeight - HeightAt(x, z));

        /// <summary>The ground's surface normal at a world point (roads and pipes on slopes tilt to match).</summary>
        public static Vector3 NormalAt(float x, float z)
        {
            if (heights == null) return Vector3.up;
            float e = tile * 0.5f;
            float dx = HeightAt(x + e, z) - HeightAt(x - e, z), dz = HeightAt(x, z + e) - HeightAt(x, z - e);
            return new Vector3(-dx, 2f * e, -dz).normalized;
        }
    }
}

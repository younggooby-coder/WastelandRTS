using System.Collections.Generic;

namespace Wasteland.Sim
{
    public enum RuinKind
    {
        Building = 0, // collapsed building: blocks movement (and later, sight)
        Wreck = 1     // destroyed car or truck: blocks movement, later a scrap source
    }

    /// <summary>A rectangle of blocked tiles on the map, plus how tall it should look.</summary>
    public struct Ruin
    {
        public int X, Y, W, H;  // in tiles
        public RuinKind Kind;
        public int Floors;      // visual only: how many storeys are still standing
        public int Variant;     // visual only: picks a colour / shape
    }

    /// <summary>
    /// The walkable grid. Each tile is TileSize world units across; world (0,0) is the map's south-west corner.
    /// Generated from a seed so every machine builds exactly the same map.
    /// </summary>
    public sealed class MapGrid
    {
        public static readonly Fix TileSize = Fix.FromInt(2);

        public readonly int Width;
        public readonly int Height;
        public readonly int Seed;
        public readonly List<Ruin> Ruins = new List<Ruin>();
        public readonly List<FixVec2> StartPositions = new List<FixVec2>();

        readonly bool[] blocked;

        MapGrid(int width, int height, int seed)
        {
            Width = width;
            Height = height;
            Seed = seed;
            blocked = new bool[width * height];
        }

        public Fix WorldWidth => TileSize * Width;
        public Fix WorldHeight => TileSize * Height;

        public bool InBounds(int tx, int ty) => tx >= 0 && ty >= 0 && tx < Width && ty < Height;

        /// <summary>Outside the map counts as blocked.</summary>
        public bool IsBlocked(int tx, int ty) => !InBounds(tx, ty) || blocked[ty * Width + tx];

        public bool IsBlocked(FixVec2 world)
        {
            WorldToTile(world, out int tx, out int ty);
            return IsBlocked(tx, ty);
        }

        /// <summary>
        /// Whether a unit may step from tile (x, y) in neighbour direction d (FlowField.DX/DY order).
        /// Diagonal steps need both side tiles open, so nobody slips between two corners.
        /// </summary>
        public bool CanStep(int x, int y, int d)
        {
            int dx = FlowField.DX[d], dy = FlowField.DY[d];
            if (IsBlocked(x + dx, y + dy)) return false;
            if (d >= 4 && (IsBlocked(x + dx, y) || IsBlocked(x, y + dy))) return false;
            return true;
        }

        public void WorldToTile(FixVec2 world, out int tx, out int ty)
        {
            tx = (world.X / TileSize).FloorToInt();
            ty = (world.Y / TileSize).FloorToInt();
            if (world.X < Fix.Zero) tx = -1;
            if (world.Y < Fix.Zero) ty = -1;
        }

        public FixVec2 TileCenter(int tx, int ty) =>
            new FixVec2(TileSize * tx + TileSize / 2, TileSize * ty + TileSize / 2);

        // ---------- Generation ----------

        public const int LotSize = 12;  // city block size in tiles (streets run between lots)
        const int StartClearRadius = 14;

        /// <summary>
        /// Builds a wasteland map: a ruined city in the middle, scattered ruins further out,
        /// wrecked vehicles along the old streets, and two clear start areas in opposite corners.
        /// </summary>
        public static MapGrid Generate(int seed, int width, int height)
        {
            var map = new MapGrid(width, height, seed);
            var rng = new DeterministicRandom(seed);

            map.StartPositions.Add(map.TileCenter(16, 16));
            map.StartPositions.Add(map.TileCenter(width - 17, height - 17));

            int cx = width / 2, cy = height / 2;
            int cityHalf = width * 3 / 10;

            // Buildings: one candidate per city lot. Lots near the centre are much more likely to have a ruin.
            for (int lx = 0; lx + LotSize <= width; lx += LotSize)
            {
                for (int ly = 0; ly + LotSize <= height; ly += LotSize)
                {
                    int lotCx = lx + LotSize / 2, lotCy = ly + LotSize / 2;
                    bool inCity = Abs(lotCx - cx) < cityHalf && Abs(lotCy - cy) < cityHalf;
                    if (!rng.Chance(inCity ? 70 : 15, 100)) continue;

                    int w = rng.Range(3, 9), h = rng.Range(3, 9);
                    int x = lx + 2 + rng.Range(0, LotSize - 2 - w);
                    int y = ly + 2 + rng.Range(0, LotSize - 2 - h);
                    int floors = inCity ? rng.Range(1, 6) : rng.Range(1, 3);
                    map.TryPlace(new Ruin { X = x, Y = y, W = w, H = h, Kind = RuinKind.Building, Floors = floors, Variant = rng.Range(0, 4) });
                }
            }

            // Wrecks: mostly on the old streets (the lines between lots), some scattered in the open.
            int wreckCount = width * height / 140;
            for (int i = 0; i < wreckCount; i++)
            {
                int x, y;
                if (rng.Chance(3, 4))
                {
                    bool alongX = rng.Chance(1, 2);
                    int street = rng.Range(1, width / LotSize) * LotSize + rng.Range(-1, 1);
                    x = alongX ? rng.Range(2, width - 2) : street;
                    y = alongX ? street : rng.Range(2, height - 2);
                }
                else
                {
                    x = rng.Range(2, width - 2);
                    y = rng.Range(2, height - 2);
                }
                map.TryPlace(new Ruin { X = x, Y = y, W = 1, H = 1, Kind = RuinKind.Wreck, Floors = 0, Variant = rng.Range(0, 4) });
            }

            return map;
        }

        bool TryPlace(Ruin r)
        {
            if (r.X < 2 || r.Y < 2 || r.X + r.W > Width - 2 || r.Y + r.H > Height - 2) return false;

            for (int x = r.X; x < r.X + r.W; x++)
                for (int y = r.Y; y < r.Y + r.H; y++)
                    if (blocked[y * Width + x] || NearStart(x, y)) return false;

            for (int x = r.X; x < r.X + r.W; x++)
                for (int y = r.Y; y < r.Y + r.H; y++)
                    blocked[y * Width + x] = true;

            Ruins.Add(r);
            return true;
        }

        bool NearStart(int tx, int ty)
        {
            foreach (var start in StartPositions)
            {
                WorldToTile(start, out int sx, out int sy);
                if (Abs(tx - sx) <= StartClearRadius && Abs(ty - sy) <= StartClearRadius) return true;
            }
            return false;
        }

        static int Abs(int v) => v < 0 ? -v : v;
    }
}

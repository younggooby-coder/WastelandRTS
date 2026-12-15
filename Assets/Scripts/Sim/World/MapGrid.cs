using System.Collections.Generic;

namespace Wasteland.Sim
{
    public enum RuinKind
    {
        Building = 0,   // collapsed building: blocks movement (and later, sight)
        Wreck = 1,      // destroyed car or truck: a scrap source
        GasDeposit = 2  // strategic gas deposit: doesn't block; a refinery is built on top
    }

    /// <summary>A rectangle of blocked tiles on the map, plus how tall it should look.</summary>
    public struct Ruin
    {
        public int X, Y, W, H;  // in tiles
        public RuinKind Kind;
        public int Floors;      // visual only: how many storeys are still standing
        public int Variant;     // visual only: picks a colour / shape
        public bool StartField; // part of a player's starting resources (gets the source's start_amount)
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
        readonly bool[] reserved;   // taken by something at generation (stops ruins overlapping deposits)
        readonly bool[] opaque;     // ruined buildings: block sight and shots

        /// <summary>Goes up whenever a tile becomes blocked or open (a building placed, a wreck emptied).</summary>
        public int Version { get; private set; }

        MapGrid(int width, int height, int seed)
        {
            Width = width;
            Height = height;
            Seed = seed;
            blocked = new bool[width * height];
            reserved = new bool[width * height];
            opaque = new bool[width * height];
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

        /// <summary>Ruined buildings block sight and shots. Outside the map counts as opaque.</summary>
        public bool IsOpaque(int tx, int ty) => !InBounds(tx, ty) || opaque[ty * Width + tx];

        /// <summary>
        /// True when no ruined building stands between two points (checked every half tile, not counting the
        /// tiles the two ends stand on). Used for shooting and, tile to tile, for vision.
        /// </summary>
        public bool SightClear(FixVec2 a, FixVec2 b)
        {
            WorldToTile(a, out int ax, out int ay);
            WorldToTile(b, out int bx, out int by);
            FixVec2 delta = b - a;
            int steps = (delta.Magnitude * 2 / TileSize).FloorToInt() + 1;
            for (int i = 1; i < steps; i++)
            {
                WorldToTile(a + delta * Fix.Ratio(i, steps), out int tx, out int ty);
                if ((tx == ax && ty == ay) || (tx == bx && ty == by)) continue;
                if (IsOpaque(tx, ty)) return false;
            }
            return true;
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

        // ---------- Base layout (player 0; player 1 gets the point-mirror) ----------
        // Start tile (16,16). Depository 4x4 at (14,14); windmill 2x2 at (19,14); gas deposit A at (14,20),
        // deposit B (the "natural" second one) at (21,21); scrap fields east (24,15) and north (15,24).
        // Starting units stand south of the depository. SimWorld places the buildings and pipes.
        public const int StartTile = 16;
        public static readonly int[] HeadquartersXY = { 14, 14 };
        public static readonly int[] WindmillXY = { 19, 14 };
        public static readonly int[] BaseDepositAXY = { 14, 20 };
        public static readonly int[] BaseDepositBXY = { 21, 21 };

        /// <summary>
        /// Builds a wasteland map: a ruined city in the middle, scattered ruins and wrecks, two clear start
        /// areas in opposite corners each with two scrap fields and two gas deposits, and more gas deposits
        /// beside ruins for expansions. Everything placed for a player is mirrored for the other, so both
        /// start equally well off.
        /// </summary>
        public static MapGrid Generate(int seed, int width, int height, int fieldWrecks = 0, int expansionDeposits = 0, int depositSize = 3)
        {
            var map = new MapGrid(width, height, seed);
            var rng = new DeterministicRandom(seed);

            map.StartPositions.Add(map.TileCenter(StartTile, StartTile));
            map.StartPositions.Add(map.TileCenter(width - 1 - StartTile, height - 1 - StartTile));

            if (fieldWrecks > 0)
            {
                int[] fx = { 0, 2, 0, 2, 1, 3, 1, 3 };
                int[] fy = { 0, 1, 2, 3, 4, 0, 5, 5 };
                int n = fieldWrecks < fx.Length ? fieldWrecks : fx.Length;
                for (int i = 0; i < n; i++)
                {
                    map.PlaceMirrored(new Ruin { X = 24 + fx[i], Y = 15 + fy[i], W = 1, H = 1, Kind = RuinKind.Wreck, Variant = i % 4, StartField = true }, true);
                    map.PlaceMirrored(new Ruin { X = 15 + fy[i], Y = 24 + fx[i], W = 1, H = 1, Kind = RuinKind.Wreck, Variant = (i + 2) % 4, StartField = true }, true);
                }
                map.PlaceMirrored(new Ruin { X = BaseDepositAXY[0], Y = BaseDepositAXY[1], W = depositSize, H = depositSize, Kind = RuinKind.GasDeposit, StartField = true }, true);
                map.PlaceMirrored(new Ruin { X = BaseDepositBXY[0], Y = BaseDepositBXY[1], W = depositSize, H = depositSize, Kind = RuinKind.GasDeposit, StartField = true }, true);
            }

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

            // Expansion gas deposits: beside ruined buildings, away from both bases, in mirrored pairs.
            int buildingCount = map.Ruins.Count;
            int pairs = (expansionDeposits + 1) / 2;
            for (int placed = 0, tries = 0; placed < pairs && tries < 400 && buildingCount > 0; tries++)
            {
                var ruin = map.Ruins[rng.Range(0, buildingCount)];
                if (ruin.Kind != RuinKind.Building) continue;
                int side = rng.Range(0, 4);
                int dx = side == 0 ? ruin.X - depositSize - 1 : side == 1 ? ruin.X + ruin.W + 1 : ruin.X + rng.Range(0, ruin.W);
                int dy = side == 2 ? ruin.Y - depositSize - 1 : side == 3 ? ruin.Y + ruin.H + 1 : ruin.Y + rng.Range(0, ruin.H);
                var d = new Ruin { X = dx, Y = dy, W = depositSize, H = depositSize, Kind = RuinKind.GasDeposit, Variant = placed % 4 };
                if (!map.FarFromStarts(d, width * 22 / 100) || !map.FarFromDeposits(d, width / 8)) continue;
                if (map.PlaceMirrored(d, false)) placed++;
            }

            // Wrecks: mostly on the old streets (the lines between lots), some scattered in the open.
            // Placed in mirrored pairs, like everything else that's worth resources, so neither side is richer.
            int wreckCount = width * height / 140;
            for (int i = 0; i < wreckCount / 2; i++)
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
                map.PlaceMirrored(new Ruin { X = x, Y = y, W = 1, H = 1, Kind = RuinKind.Wreck, Floors = 0, Variant = rng.Range(0, 4) }, false);
            }

            return map;
        }

        bool FarFromStarts(Ruin r, int tiles)
        {
            foreach (var start in StartPositions)
            {
                WorldToTile(start, out int sx, out int sy);
                if (Abs(r.X + r.W / 2 - sx) < tiles && Abs(r.Y + r.H / 2 - sy) < tiles) return false;
            }
            return true;
        }

        bool FarFromDeposits(Ruin r, int tiles)
        {
            foreach (var other in Ruins)
                if (other.Kind == RuinKind.GasDeposit && Abs(other.X - r.X) < tiles && Abs(other.Y - r.Y) < tiles) return false;
            return true;
        }

        /// <summary>Point-mirror through the map centre (player 0's corner to player 1's).</summary>
        public Ruin Mirror(Ruin r)
        {
            var m = r;
            m.X = Width - r.X - r.W;
            m.Y = Height - r.Y - r.H;
            return m;
        }

        bool PlaceMirrored(Ruin r, bool allowNearStart)
        {
            var m = Mirror(r);
            if (!CanPlace(r, allowNearStart) || !CanPlace(m, allowNearStart)) return false;
            if (Overlaps(r, m)) return false;
            Place(r);
            Place(m);
            return true;
        }

        static bool Overlaps(Ruin a, Ruin b) =>
            a.X < b.X + b.W && b.X < a.X + a.W && a.Y < b.Y + b.H && b.Y < a.Y + a.H;

        /// <summary>Blocks or opens a rectangle of tiles (a building placed or destroyed, a wreck emptied).</summary>
        public void SetBlocked(int x, int y, int w, int h, bool value)
        {
            for (int i = x; i < x + w; i++)
                for (int j = y; j < y + h; j++)
                    if (InBounds(i, j)) blocked[j * Width + i] = value;
            Version++;
        }

        /// <summary>True when every tile of the rectangle is inside the map and open.</summary>
        public bool IsAreaOpen(int x, int y, int w, int h)
        {
            for (int i = x; i < x + w; i++)
                for (int j = y; j < y + h; j++)
                    if (IsBlocked(i, j)) return false;
            return true;
        }

        bool TryPlace(Ruin r)
        {
            if (!CanPlace(r, false)) return false;
            Place(r);
            return true;
        }

        bool CanPlace(Ruin r, bool allowNearStart)
        {
            if (r.X < 2 || r.Y < 2 || r.X + r.W > Width - 2 || r.Y + r.H > Height - 2) return false;
            for (int x = r.X; x < r.X + r.W; x++)
                for (int y = r.Y; y < r.Y + r.H; y++)
                    if (blocked[y * Width + x] || reserved[y * Width + x] || (!allowNearStart && NearStart(x, y))) return false;
            return true;
        }

        void Place(Ruin r)
        {
            bool blocks = r.Kind != RuinKind.GasDeposit; // units drive over deposits until a refinery is built
            for (int x = r.X; x < r.X + r.W; x++)
                for (int y = r.Y; y < r.Y + r.H; y++)
                {
                    reserved[y * Width + x] = true;
                    if (blocks) blocked[y * Width + x] = true;
                    if (r.Kind == RuinKind.Building) opaque[y * Width + x] = true;
                }
            Ruins.Add(r);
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

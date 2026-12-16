using System.Collections.Generic;

namespace Wasteland.Sim
{
    public enum RuinKind
    {
        Building = 0,   // collapsed building: blocks movement (and later, sight)
        Wreck = 1,      // destroyed car or truck: a scrap source
        GasDeposit = 2, // strategic gas deposit: doesn't block; a refinery is built on top
        IronSite = 3,   // strategic iron site: doesn't block; an upgrade building is built on top
        RadioactiveSite = 4 // strategic radioactive site: doesn't block; buildings are placed on top (none yet)
    }

    /// <summary>The kinds of map a match can be played on. Each has its own generator, driven by the seed.</summary>
    public enum MapType
    {
        Ruins = 0,   // flat: a ruined city in the middle, open wasteland around it
        Valleys = 1  // winding valleys between huge hills that ground units can't cross (aircraft fly over)
    }

    public static class MapTypes
    {
        public static readonly MapType[] All = { MapType.Ruins, MapType.Valleys };

        public static string Name(MapType t) => t == MapType.Valleys ? "Valleys" : "Ruins";

        public static string Blurb(MapType t) => t == MapType.Valleys
            ? "Winding valleys between huge hills. Ground units keep to the valley floor; aircraft fly over."
            : "Flat wasteland around a ruined city.";

        /// <summary>Parses a saved or sent value; anything unknown is Ruins (older builds and replays).</summary>
        public static MapType Parse(int value) => value == (int)MapType.Valleys ? MapType.Valleys : MapType.Ruins;
    }

    /// <summary>A rectangle of blocked tiles on the map, plus how tall it should look.</summary>
    public struct Ruin
    {
        public int X, Y, W, H;  // in tiles
        public RuinKind Kind;
        public int Floors;      // visual only: how many storeys are still standing
        public int Variant;     // visual only: picks a colour / shape
        public bool StartField; // part of a player's starting resources (gets the source's start_amount)
        public int Roll;        // wrecks: how much scrap it holds - a 0-999 roll for scattered ones, the slot in a base field
                                // for start-field ones (SourceType.AmountFor / StartAmountFor). Copied by Mirror, so pairs match.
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
        public MapType Type { get; private set; }

        readonly bool[] blocked;
        readonly byte[] elevation;  // 0 = ground level; 1..MaxElevation = hill (blocked and opaque, aircraft fly over)
        readonly int[] gateOwner;   // a gate: its owner's units pass, everyone else's are blocked; -1 = no gate

        /// <summary>For pathing questions that aren't about one player's units: gates count as open.</summary>
        public const int AnyPlayer = -2;

        /// <summary>How many gates there are (with none, every player can share the same flow fields).</summary>
        public int GateCount { get; private set; }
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
            elevation = new byte[width * height];
            gateOwner = new int[width * height];
            for (int i = 0; i < gateOwner.Length; i++) gateOwner[i] = -1;
        }

        /// <summary>Puts a gate (owner's units only) on a tile, or takes it away (owner -1).</summary>
        public void SetGate(int tx, int ty, int owner)
        {
            if (!InBounds(tx, ty)) return;
            int i = ty * Width + tx;
            if (gateOwner[i] < 0 && owner >= 0) GateCount++;
            else if (gateOwner[i] >= 0 && owner < 0) GateCount--;
            gateOwner[i] = owner;
            Version++;
        }

        public int GateOwnerAt(int tx, int ty) => InBounds(tx, ty) ? gateOwner[ty * Width + tx] : -1;

        /// <summary>Blocked for this player's ground units: blocked for everyone, or someone else's gate.</summary>
        public bool IsBlockedFor(int player, int tx, int ty)
        {
            if (IsBlocked(tx, ty)) return true;
            if (player == AnyPlayer) return false;
            int g = gateOwner[ty * Width + tx];
            return g >= 0 && g != player;
        }

        public bool IsBlockedFor(int player, FixVec2 world)
        {
            WorldToTile(world, out int tx, out int ty);
            return IsBlockedFor(player, tx, ty);
        }

        /// <summary>CanStep for one player's units (other players' gates block them).</summary>
        public bool CanStepFor(int player, int x, int y, int d)
        {
            int dx = FlowField.DX[d], dy = FlowField.DY[d];
            if (IsBlockedFor(player, x + dx, y + dy)) return false;
            if (d >= 4 && (IsBlockedFor(player, x + dx, y) || IsBlockedFor(player, x, y + dy))) return false;
            return true;
        }

        public const int MaxElevation = 4;

        /// <summary>How high a tile is: 0 for the ground everything walks and builds on, higher for hills.</summary>
        public int ElevationAt(int tx, int ty) => InBounds(tx, ty) ? elevation[ty * Width + tx] : 0;

        /// <summary>True on hill tiles (impassable to ground units, which also can't see or shoot through them).</summary>
        public bool IsHill(int tx, int ty) => InBounds(tx, ty) && elevation[ty * Width + tx] > 0;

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
        public static readonly int[] BaseIronSiteXY = { 8, 19 };    // west of the refinery deposit
        public static readonly int[] BaseRadioactiveXY = { 7, 8 };  // the open south-west corner of the base (clear of the second windmill)

        /// <summary>
        /// Builds a wasteland map: a ruined city in the middle, scattered ruins and wrecks, two clear start
        /// areas in opposite corners each with two scrap fields and two gas deposits, and more gas deposits
        /// beside ruins for expansions. Everything placed for a player is mirrored for the other, so both
        /// start equally well off.
        /// </summary>
        public static MapGrid Generate(int seed, int width, int height, int fieldWrecks = 0, int expansionDeposits = 0, int depositSize = 3,
                                       int baseIronSites = 0, int expansionIronSites = 0, int ironSize = 3, MapType type = MapType.Ruins,
                                       int baseRadioactiveSites = 0, int expansionRadioactiveSites = 0, int radioactiveSize = 3)
        {
            var map = new MapGrid(width, height, seed) { Type = type };
            var rng = new DeterministicRandom(seed);

            map.StartPositions.Add(map.TileCenter(StartTile, StartTile));
            map.StartPositions.Add(map.TileCenter(width - 1 - StartTile, height - 1 - StartTile));

            if (type == MapType.Valleys) map.CarveValleys(rng);

            if (fieldWrecks > 0)
            {
                int[] fx = { 0, 2, 0, 2, 1, 3, 1, 3 };
                int[] fy = { 0, 1, 2, 3, 4, 0, 5, 5 };
                int n = fieldWrecks < fx.Length ? fieldWrecks : fx.Length;
                for (int i = 0; i < n; i++)
                {
                    map.PlaceMirrored(new Ruin { X = 24 + fx[i], Y = 15 + fy[i], W = 1, H = 1, Kind = RuinKind.Wreck, Variant = i % 4, StartField = true, Roll = i }, true);
                    map.PlaceMirrored(new Ruin { X = 15 + fy[i], Y = 24 + fx[i], W = 1, H = 1, Kind = RuinKind.Wreck, Variant = (i + 2) % 4, StartField = true, Roll = i + 4 }, true);
                }
                map.PlaceMirrored(new Ruin { X = BaseDepositAXY[0], Y = BaseDepositAXY[1], W = depositSize, H = depositSize, Kind = RuinKind.GasDeposit, StartField = true }, true);
                map.PlaceMirrored(new Ruin { X = BaseDepositBXY[0], Y = BaseDepositBXY[1], W = depositSize, H = depositSize, Kind = RuinKind.GasDeposit, StartField = true }, true);
                if (baseIronSites > 0)
                    map.PlaceMirrored(new Ruin { X = BaseIronSiteXY[0], Y = BaseIronSiteXY[1], W = ironSize, H = ironSize, Kind = RuinKind.IronSite, StartField = true }, true);
                if (baseRadioactiveSites > 0)
                    map.PlaceMirrored(new Ruin { X = BaseRadioactiveXY[0], Y = BaseRadioactiveXY[1], W = radioactiveSize, H = radioactiveSize,
                                                 Kind = RuinKind.RadioactiveSite, StartField = true }, true);
            }

            if (type == MapType.Valleys)
            {
                map.PopulateValleys(rng, expansionDeposits, depositSize, expansionIronSites, ironSize);
                map.PlaceOpenSites(rng, RuinKind.RadioactiveSite, (expansionRadioactiveSites + 1) / 2, radioactiveSize);
                return map;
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

            // Expansion iron sites: the same way, beside ruins, away from the bases and from other strategic sites.
            int ironPairs = (expansionIronSites + 1) / 2;
            for (int placed = 0, tries = 0; placed < ironPairs && tries < 400 && buildingCount > 0; tries++)
            {
                var ruin = map.Ruins[rng.Range(0, buildingCount)];
                if (ruin.Kind != RuinKind.Building) continue;
                int side = rng.Range(0, 4);
                int dx = side == 0 ? ruin.X - ironSize - 1 : side == 1 ? ruin.X + ruin.W + 1 : ruin.X + rng.Range(0, ruin.W);
                int dy = side == 2 ? ruin.Y - ironSize - 1 : side == 3 ? ruin.Y + ruin.H + 1 : ruin.Y + rng.Range(0, ruin.H);
                var site = new Ruin { X = dx, Y = dy, W = ironSize, H = ironSize, Kind = RuinKind.IronSite, Variant = placed % 4 };
                if (!map.FarFromStarts(site, width * 22 / 100) || !map.FarFromDeposits(site, width / 8)) continue;
                if (map.PlaceMirrored(site, false)) placed++;
            }

            // Expansion radioactive sites: beside ruins too, away from the bases and other strategic sites.
            int radPairs = (expansionRadioactiveSites + 1) / 2;
            for (int placed = 0, tries = 0; placed < radPairs && tries < 400 && buildingCount > 0; tries++)
            {
                var ruin = map.Ruins[rng.Range(0, buildingCount)];
                if (ruin.Kind != RuinKind.Building) continue;
                int side = rng.Range(0, 4);
                int dx = side == 0 ? ruin.X - radioactiveSize - 1 : side == 1 ? ruin.X + ruin.W + 1 : ruin.X + rng.Range(0, ruin.W);
                int dy = side == 2 ? ruin.Y - radioactiveSize - 1 : side == 3 ? ruin.Y + ruin.H + 1 : ruin.Y + rng.Range(0, ruin.H);
                var site = new Ruin { X = dx, Y = dy, W = radioactiveSize, H = radioactiveSize, Kind = RuinKind.RadioactiveSite, Variant = placed % 4 };
                if (!map.FarFromStarts(site, width * 22 / 100) || !map.FarFromDeposits(site, width / 8)) continue;
                if (map.PlaceMirrored(site, false)) placed++;
            }

            // Scrap: in clusters (junkyards worth sending scavengers to, and worth a depot beside), mirrored.
            map.PlaceWreckClusters(rng, width * height / 280, 1);

            return map;
        }

        // ---------- Valleys ----------

        /// <summary>
        /// Starts from solid hill and carves one long snaking valley out of it, every cut mirrored through the
        /// centre so both sides get the same ground. The valley runs in lanes across the map, joined by turns at
        /// alternate ends, so ground armies switchback round the long ridges between the lanes instead of heading
        /// straight for each other (aircraft still fly straight over): three lanes, wider on bigger maps, each ridge
        /// with one narrow pass through it off to one side (a shorter chokepoint route), and on the smallest a loop
        /// round a central block of hill. Each bend opens into a wider pocket,
        /// where expansions tend to end up. Then: a hill rim round the edge, small specks smoothed away, any
        /// enclosed pocket the bases can't reach filled in, and each hill tile given a height by how far it is from
        /// the valley floor.
        /// </summary>
        void CarveValleys(DeterministicRandom rng)
        {
            var hill = new bool[Width * Height];
            for (int i = 0; i < hill.Length; i++) hill[i] = true;
            int s = StartTile;
            int left = s, right = Width - 1 - s, bottom = s, top = Height - 1 - s;

            // Lanes are as wide as the room between them allows while keeping the ridges between them solid
            // (and clear of the base plateau): small maps get a loop, the rest three lanes.
            int lanes = Height >= 76 ? 3 : 2;
            int laneRadius = Height >= 120 ? 8 : Height >= 90 ? 6 : 4;
            int jitter = Height >= 120 ? 4 : Height >= 90 ? 3 : 1;

            CarveDisc(hill, s, s, 14); // base plateau (the mirror makes the other)

            // Waypoints: along the bottom to the right, up, back to the left, up, ... ending at the other base.
            var xs = new List<int> { left };
            var ys = new List<int> { bottom };
            for (int k = 0; k < lanes; k++)
            {
                int y = lanes == 2 ? (k == 0 ? bottom : top) : bottom + (top - bottom) * k / (lanes - 1);
                int x = k % 2 == 0 ? right : left;
                if (k > 0) { xs.Add(xs[xs.Count - 1]); ys.Add(y); } // the turn up to this lane
                if (lanes == 2 && k == 1) break;                 // small maps: along, up, and that's the other base
                xs.Add(x); ys.Add(y);                              // along the lane
            }

            // The route is its own mirror image (except the small-map loop, whose mirror is the other half of the
            // loop), so only the first half is cut - up to the middle of the middle lane - and every cut is mirrored.
            int points = xs.Count;
            bool selfMirrored = points % 2 == 0;
            int last = selfMirrored ? points / 2 - 1 : points - 1;
            for (int i = 0; i < last; i++)
                CarvePath(hill, rng, xs[i], ys[i], xs[i + 1], ys[i + 1], laneRadius - 1, laneRadius + 1, jitter);
            if (selfMirrored)
                CarvePath(hill, rng, xs[last], ys[last], (xs[last] + xs[last + 1]) / 2, ys[last], laneRadius - 1, laneRadius + 1, jitter);
            // Wider pockets at the bends.
            for (int i = 1; i <= last && i < points - 1; i++)
                CarveDisc(hill, xs[i], ys[i], laneRadius + 3 + rng.Range(0, 2));

            // A narrow pass through each ridge, off to one side (the mirror puts the other ridge's pass on the
            // other side): a shorter way through that's a chokepoint, with the full snake as the wide way round.
            if (lanes == 3)
            {
                int passX = Width * 62 / 100 + rng.Range(-3, 4);
                CarvePath(hill, null, passX, ys[0], passX, ys[2], 2, 2);
            }

            // A rim of hill all round the edge.
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                    if (x < 2 || y < 2 || x >= Width - 2 || y >= Height - 2) hill[y * Width + x] = true;

            // Smooth: lone hill specks open up, single-tile dents fill in. (The rule is symmetric, so the map stays mirrored.)
            for (int pass = 0; pass < 2; pass++)
            {
                var next = (bool[])hill.Clone();
                for (int y = 2; y < Height - 2; y++)
                    for (int x = 2; x < Width - 2; x++)
                    {
                        int n = 0;
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                                if ((dx != 0 || dy != 0) && hill[(y + dy) * Width + x + dx]) n++;
                        int i = y * Width + x;
                        if (hill[i] && n <= 2) next[i] = false;
                        else if (!hill[i] && n >= 7) next[i] = true;
                    }
                hill = next;
            }

            // Only ground the bases can reach stays open; if somehow the two bases aren't joined, cut a straight valley.
            var reach = Reachable(hill, s, s);
            int s2 = Width - 1 - s, t2 = Height - 1 - s;
            if (!reach[t2 * Width + s2])
            {
                for (int i = 0; i + 1 < xs.Count; i++) CarvePath(hill, null, xs[i], ys[i], xs[i + 1], ys[i + 1], laneRadius, laneRadius);
                reach = Reachable(hill, s, s);
            }
            for (int i = 0; i < hill.Length; i++) if (!reach[i]) hill[i] = true;

            // Heights: one level up for every three tiles in from the valley floor.
            var distance = new int[Width * Height];
            var queue = new Queue<int>();
            for (int i = 0; i < hill.Length; i++)
            {
                distance[i] = hill[i] ? -1 : 0;
                if (!hill[i]) queue.Enqueue(i);
            }
            while (queue.Count > 0)
            {
                int i = queue.Dequeue(), x = i % Width, y = i / Width;
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    if (!InBounds(nx, ny)) continue;
                    int j = ny * Width + nx;
                    if (distance[j] >= 0) continue;
                    distance[j] = distance[i] + 1;
                    queue.Enqueue(j);
                }
            }
            for (int i = 0; i < hill.Length; i++)
            {
                if (!hill[i]) continue;
                int level = distance[i] < 0 ? MaxElevation : 1 + (distance[i] - 1) / 3;
                elevation[i] = (byte)(level > MaxElevation ? MaxElevation : level);
                blocked[i] = true;
                opaque[i] = true;
                reserved[i] = true;
            }
            Version++;
        }

        /// <summary>Opens a disc of tiles (and its mirror image).</summary>
        void CarveDisc(bool[] hill, int x0, int y0, int r)
        {
            for (int y = y0 - r; y <= y0 + r; y++)
                for (int x = x0 - r; x <= x0 + r; x++)
                {
                    int dx = x - x0, dy = y - y0;
                    if (dx * dx + dy * dy > r * r || !InBounds(x, y)) continue;
                    hill[y * Width + x] = false;
                    hill[(Height - 1 - y) * Width + (Width - 1 - x)] = false;
                }
        }

        /// <summary>
        /// Opens a winding valley from one point to another (and its mirror image): the straight line is broken
        /// into legs about ten tiles long, each bend pushed sideways a little at random, and a brush of varying width is
        /// dragged along it. With no rng the valley is straight and even.
        /// </summary>
        void CarvePath(bool[] hill, DeterministicRandom rng, int x0, int y0, int x1, int y1, int minRadius, int maxRadius, int jitter = 6)
        {
            int dx = x1 - x0, dy = y1 - y0;
            int length = Abs(dx) > Abs(dy) ? Abs(dx) : Abs(dy);
            int legs = length / 10 + 1;
            var px = new int[legs + 1];
            var py = new int[legs + 1];
            var pr = new int[legs + 1];
            for (int k = 0; k <= legs; k++)
            {
                px[k] = x0 + dx * k / legs;
                py[k] = y0 + dy * k / legs;
                pr[k] = rng == null ? minRadius : rng.Range(minRadius, maxRadius + 1);
                if (rng != null && k > 0 && k < legs)
                {
                    // Push the bend sideways (perpendicular to the overall direction) by up to 'jitter' tiles.
                    int side = rng.Range(-jitter, jitter + 1);
                    int lx = -dy, ly = dx, ll = Abs(lx) > Abs(ly) ? Abs(lx) : Abs(ly);
                    if (ll > 0) { px[k] += lx * side / ll; py[k] += ly * side / ll; }
                }
            }
            for (int k = 0; k < legs; k++)
            {
                int sx = px[k + 1] - px[k], sy = py[k + 1] - py[k];
                int steps = Abs(sx) > Abs(sy) ? Abs(sx) : Abs(sy);
                if (steps == 0) steps = 1;
                for (int i = 0; i <= steps; i++)
                {
                    int r = pr[k] + (pr[k + 1] - pr[k]) * i / steps;
                    CarveDisc(hill, px[k] + sx * i / steps, py[k] + sy * i / steps, r);
                }
            }
        }

        /// <summary>Open tiles a ground unit could walk to from (x, y), moving between neighbouring tiles.</summary>
        bool[] Reachable(bool[] hill, int x, int y)
        {
            var seen = new bool[Width * Height];
            var queue = new Queue<int>();
            int start = y * Width + x;
            if (hill[start]) return seen;
            seen[start] = true;
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                int i = queue.Dequeue(), cx = i % Width, cy = i / Width;
                for (int d = 0; d < 4; d++)
                {
                    int nx = cx + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = cy + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    if (!InBounds(nx, ny)) continue;
                    int j = ny * Width + nx;
                    if (seen[j] || hill[j]) continue;
                    seen[j] = true;
                    queue.Enqueue(j);
                }
            }
            return seen;
        }

        /// <summary>
        /// Fills the valleys (base resources are already placed): a few ruins in the wider spots, expansion gas
        /// deposits and iron sites out in the pockets and valleys, and wrecks scattered along the valley floor.
        /// Ruins and wrecks keep clear ground around them, so they can never close a valley off.
        /// </summary>
        /// <summary>Valleys: 'pairs' mirrored pairs of a strategic site anywhere open, away from the bases and other sites.</summary>
        void PlaceOpenSites(DeterministicRandom rng, RuinKind kind, int pairs, int size)
        {
            for (int placed = 0, tries = 0; placed < pairs && tries < 800; tries++)
            {
                var site = new Ruin { X = rng.Range(3, Width - 3 - size), Y = rng.Range(3, Height - 3 - size), W = size, H = size, Kind = kind, Variant = placed % 4 };
                if (!ClearAround(site, 2) || !FarFromStarts(site, Width * 22 / 100) || !FarFromDeposits(site, Width / 8)) continue;
                if (PlaceMirrored(site, false)) placed++;
            }
        }

        void PopulateValleys(DeterministicRandom rng, int expansionDeposits, int depositSize, int expansionIronSites, int ironSize)
        {
            int ruinTarget = Width * Height / 1400;
            for (int placed = 0, tries = 0; placed < ruinTarget && tries < 500; tries++)
            {
                int w = rng.Range(2, 6), h = rng.Range(2, 6);
                var r = new Ruin { X = rng.Range(3, Width - 3 - w), Y = rng.Range(3, Height - 3 - h), W = w, H = h, Kind = RuinKind.Building,
                                   Floors = rng.Range(1, 4), Variant = rng.Range(0, 4) };
                if (!ClearAround(r, 3) || !ClearAround(Mirror(r), 3)) continue;
                if (PlaceMirrored(r, false)) placed += 2;
            }

            int pairs = (expansionDeposits + 1) / 2;
            for (int placed = 0, tries = 0; placed < pairs && tries < 800; tries++)
            {
                var d = new Ruin { X = rng.Range(3, Width - 3 - depositSize), Y = rng.Range(3, Height - 3 - depositSize), W = depositSize, H = depositSize,
                                   Kind = RuinKind.GasDeposit, Variant = placed % 4 };
                if (!ClearAround(d, 2) || !FarFromStarts(d, Width * 22 / 100) || !FarFromDeposits(d, Width / 8)) continue;
                if (PlaceMirrored(d, false)) placed++;
            }

            int ironPairs = (expansionIronSites + 1) / 2;
            for (int placed = 0, tries = 0; placed < ironPairs && tries < 800; tries++)
            {
                var site = new Ruin { X = rng.Range(3, Width - 3 - ironSize), Y = rng.Range(3, Height - 3 - ironSize), W = ironSize, H = ironSize,
                                      Kind = RuinKind.IronSite, Variant = placed % 4 };
                if (!ClearAround(site, 2) || !FarFromStarts(site, Width * 22 / 100) || !FarFromDeposits(site, Width / 8)) continue;
                if (PlaceMirrored(site, false)) placed++;
            }

            // Wrecks a couple of tiles apart, so a cluster never closes a valley off.
            PlaceWreckClusters(rng, Width * Height / 340, 2);
        }

        /// <summary>
        /// Scrap in clusters: pick an open spot away from both bases, drop four to seven wrecks around it (each one
        /// mirrored for the other player), repeat until there are 'pairs' pairs. margin: open tiles each wreck needs
        /// round it (2 keeps a way through between any two wrecks).
        /// </summary>
        void PlaceWreckClusters(DeterministicRandom rng, int pairs, int margin)
        {
            int placed = 0;
            for (int tries = 0; placed < pairs && tries < pairs * 20; tries++)
            {
                int cx = rng.Range(4, Width - 4), cy = rng.Range(4, Height - 4);
                var centre = new Ruin { X = cx, Y = cy, W = 1, H = 1 };
                if (blocked[cy * Width + cx] || !FarFromStarts(centre, StartClearRadius + 4)) continue;
                int want = rng.Range(4, 8);
                for (int k = 0, attempt = 0; k < want && attempt < 40 && placed < pairs; attempt++)
                {
                    var w = new Ruin { X = cx + rng.Range(-4, 5), Y = cy + rng.Range(-4, 5), W = 1, H = 1, Kind = RuinKind.Wreck, Variant = rng.Range(0, 4), Roll = rng.Range(0, 1000) };
                    if (!ClearAround(w, margin) || !ClearAround(Mirror(w), margin)) continue;
                    if (PlaceMirrored(w, false)) { k++; placed++; }
                }
            }
        }

        /// <summary>The rectangle and a margin round it are all inside the map, open, and not taken by anything.</summary>
        bool ClearAround(Ruin r, int margin)
        {
            for (int y = r.Y - margin; y < r.Y + r.H + margin; y++)
                for (int x = r.X - margin; x < r.X + r.W + margin; x++)
                {
                    if (!InBounds(x, y)) return false;
                    int i = y * Width + x;
                    if (blocked[i] || reserved[i]) return false;
                }
            return true;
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
                if ((other.Kind == RuinKind.GasDeposit || other.Kind == RuinKind.IronSite || other.Kind == RuinKind.RadioactiveSite) &&
                    Abs(other.X - r.X) < tiles && Abs(other.Y - r.Y) < tiles) return false;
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

        /// <summary>A ruin picked clean: its tiles no longer block sight (SetBlocked opens them for movement).</summary>
        public void ClearOpaque(int x, int y, int w, int h)
        {
            for (int i = x; i < x + w; i++)
                for (int j = y; j < y + h; j++)
                    if (InBounds(i, j)) opaque[j * Width + i] = false;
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
            bool blocks = r.Kind != RuinKind.GasDeposit && r.Kind != RuinKind.IronSite && r.Kind != RuinKind.RadioactiveSite; // units drive over strategic sites until something is built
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

using System;
using System.Collections.Generic;

namespace Wasteland.Sim
{
    public enum RuinKind
    {
        Building = 0,   // collapsed building: blocks movement (and later, sight)
        Wreck = 1,      // destroyed car or truck: a scrap source
        GasDeposit = 2, // strategic gas deposit: doesn't block; a refinery is built on top
        SulfurSite = 3,   // strategic sulfur site: doesn't block; an upgrade building is built on top
        RadioactiveSite = 4 // strategic radioactive site: doesn't block; buildings are placed on top (none yet)
    }

    /// <summary>The kinds of map a match can be played on. Each has its own generator, driven by the seed.</summary>
    public enum MapType
    {
        Ruins = 0,   // flat: a ruined city in the middle, open wasteland around it
        Valleys = 1, // winding valleys between huge hills that ground units can't cross (aircraft fly over)
        Mesas = 2    // every base on a raised mesa with a ramp down to open flats; more mesas with no ramp at all
    }

    public static class MapTypes
    {
        public static readonly MapType[] All = { MapType.Ruins, MapType.Valleys, MapType.Mesas };

        public static string Name(MapType t) => t == MapType.Valleys ? "Valleys" : t == MapType.Mesas ? "Mesas" : "Ruins";

        public static string Blurb(MapType t) => t == MapType.Valleys
            ? "Winding valleys between huge hills. Ground units keep to the valley floor; aircraft fly over."
            : t == MapType.Mesas
            ? "Every base sits on a raised mesa with one ramp down to open flats. Other mesas hold rich expansions but have no way up - research Steep roads and build one."
            : "Flat wasteland around a ruined city.";

        /// <summary>Parses a saved or sent value; anything unknown is Ruins (older builds and replays).</summary>
        public static MapType Parse(int value) => value == (int)MapType.Valleys ? MapType.Valleys : value == (int)MapType.Mesas ? MapType.Mesas : MapType.Ruins;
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

        /// <summary>
        /// One per player: where its base sits and which way it faces. A base is laid out once in "corner frame"
        /// tile coordinates (player 0's corner, start tile StartTile,StartTile, the base reaching up and to the right),
        /// and each player's frame turns that into map tiles: its start tile, and +1/-1 per axis (-1 = mirrored).
        /// </summary>
        public struct BaseFrame { public int X, Y, SX, SY; }
        public readonly List<BaseFrame> Bases = new List<BaseFrame>();
        public int PlayerCount => Bases.Count;

        /// <summary>Corner-frame rectangle -> this player's base, in map tiles.</summary>
        public void ToBase(int player, ref int x, ref int y, int w, int h)
        {
            var f = Bases[player];
            int dx = x - StartTile, dy = y - StartTile;
            x = f.SX > 0 ? f.X + dx : f.X - dx - w + 1;
            y = f.SY > 0 ? f.Y + dy : f.Y - dy - h + 1;
        }

        /// <summary>Most players a map can be generated for (bases around the edge). The lobbies offer fewer for now.</summary>
        public const int MaxPlayers = 24;

        /// <summary>
        /// The smallest map side that fits this many bases around the edge with room between them (each base's
        /// layout reaches about 20 tiles along the edge; neighbours are kept at least ~30 tiles apart, more on hill maps).
        /// </summary>
        public static int MinSizeFor(int players, MapType type = MapType.Ruins)
        {
            // Room each base needs along the edge path (4 x (side - 2 x StartTile) long): 30 tiles on the flat ruins;
            // valleys need room for ridges between the plateaus, mesas for cliffs and open flats between them.
            int spacing = type == MapType.Mesas ? 52 : type == MapType.Valleys ? 44 : 48;
            if (players <= 2) spacing = 30;                       // two players sit in opposite corners
            int need = 2 * StartTile + (players * spacing + 3) / 4;
            int size = 64;
            while (size < need) size += 16;
            return size;
        }

        /// <summary>
        /// Where the bases go: spaced evenly round a square path StartTile in from the map's edges, starting at
        /// the bottom-left corner (so 2 players get opposite corners, 4 get every corner, 8 corners and edge
        /// middles...). Each base faces the middle of the map (its frame flips toward the centre). With an even
        /// number of players every base has an exact point-mirror twin, so the starts are as fair as a square
        /// allows. Other layouts (bases in the centre, say) can add their own frames to Bases the same way.
        /// </summary>
        void PlaceEdgeSlots(int n)
        {
            int s = StartTile, r = Width - 1 - s, t = Height - 1 - s;
            int lenX = r - s, lenY = t - s;
            long perimeter = 2L * (lenX + lenY);
            var frames = new BaseFrame[n];
            int first = n % 2 == 0 ? n / 2 : n;
            for (int k = 0; k < first; k++)
            {
                long d = (perimeter * k + n / 2) / n;   // rounded, so slots never drift with integer division
                int x, y;
                if (d < lenX) { x = s + (int)d; y = s; }
                else if (d < lenX + lenY) { x = r; y = s + (int)(d - lenX); }
                else if (d < 2L * lenX + lenY) { x = r - (int)(d - lenX - lenY); y = t; }
                else { x = s; y = t - (int)(d - 2L * lenX - lenY); }
                frames[k] = new BaseFrame { X = x, Y = y, SX = 2 * x <= Width - 1 ? 1 : -1, SY = 2 * y <= Height - 1 ? 1 : -1 };
            }
            if (n % 2 == 0)
                for (int k = 0; k < n / 2; k++)
                {
                    var f = frames[k];
                    frames[k + n / 2] = new BaseFrame { X = Width - 1 - f.X, Y = Height - 1 - f.Y, SX = -f.SX, SY = -f.SY };
                }
            foreach (var f in frames)
            {
                Bases.Add(f);
                StartPositions.Add(TileCenter(f.X, f.Y));
            }
        }

        /// <summary>4-way symmetry (mirror in x and in y) when the base slots allow it; otherwise a point mirror.</summary>
        int[] teamOf;   // team of each player (null: everyone on their own) - for placing contested expansions between teams
        int TeamOf(int p) => teamOf != null && p < teamOf.Length ? teamOf[p] : p;
        bool FourWay => PlayerCount % 4 == 0; // edge slots spaced evenly from a corner are mirror-symmetric then

        /// <summary>All the symmetric copies of a rectangle (itself first), for placing neutral things fairly.</summary>
        List<Ruin> Images(Ruin r)
        {
            images.Clear();
            images.Add(r);
            images.Add(Mirror(r));
            if (FourWay)
            {
                var fx = r; fx.X = Width - r.X - r.W; images.Add(fx);
                var fy = r; fy.Y = Height - r.Y - r.H; images.Add(fy);
            }
            return images;
        }
        readonly List<Ruin> images = new List<Ruin>();

        /// <summary>How many copies one symmetric placement makes.</summary>
        int GroupSize => FourWay ? 4 : 2;

        readonly bool[] blocked;
        readonly byte[] elevation;  // 0 = ground level; 1..MaxElevation = hill (blocked and opaque, aircraft fly over)
        readonly int[] gateOwner;   // a gate: its owner's units pass, everyone else's are blocked; -1 = no gate

        /// <summary>For pathing questions that aren't about one player's units: gates count as open.</summary>
        public const int AnyPlayer = -2;

        /// <summary>How many gates there are (with none, every player can share the same flow fields).</summary>
        public int GateCount { get; private set; }
        readonly byte[] floor;      // walkable ground's height in FloorSteps (mesa tops, ramps); 0 = the plain. Looks only:
                                    // the rules are flat, so cliffs (hill tiles) are what keep the levels apart.
        readonly bool[] cut;        // a hill tile a steep road has opened up (no longer blocked or opaque)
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
            floor = new byte[width * height];
            cut = new bool[width * height];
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

        /// <summary>True on hill tiles (impassable to ground units, which also can't see or shoot through them,
        /// unless a steep road has cut through: see IsCut).</summary>
        public bool IsHill(int tx, int ty) => InBounds(tx, ty) && elevation[ty * Width + tx] > 0;

        /// <summary>A hill tile a steep road has cut through: ground units drive over it and can see along it.</summary>
        public bool IsCut(int tx, int ty) => InBounds(tx, ty) && cut[ty * Width + tx];

        /// <summary>Raised walkable ground (mesa tops, ramps) is drawn this many steps up; 4 steps make one hill level.</summary>
        public const int FloorStepsPerLevel = 4;

        /// <summary>How high walkable ground is drawn, in floor steps (0 = the plain). Looks only.</summary>
        public int FloorAt(int tx, int ty) => InBounds(tx, ty) ? floor[ty * Width + tx] : 0;

        /// <summary>Goes up when the ground's shape changes during a match (a steep road cuts through a hill).</summary>
        public int ShapeVersion { get; private set; }

        /// <summary>A steep road finished on a hill tile: it becomes passable and see-through for good (the cut stays
        /// even if the road on it is destroyed).</summary>
        public void OpenCut(int tx, int ty)
        {
            if (!IsHill(tx, ty)) return;
            int i = ty * Width + tx;
            if (cut[i]) return;
            cut[i] = true;
            blocked[i] = false;
            opaque[i] = false;
            Version++;
            ShapeVersion++;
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
        public static readonly int[] BaseSulfurSiteXY = { 8, 19 };    // west of the refinery deposit
        public static readonly int[] BaseSulfurSite2XY = { 21, 26 };  // the second one: north of the refineries (the front of the base, south
                                                                      // of the depository, stays open for building)
        public static readonly int[] BaseRadioactiveXY = { 4, 11 };   // out to the west, beside the first windmill

        /// <summary>
        /// Builds a wasteland map: a ruined city in the middle, scattered ruins and wrecks, two clear start
        /// areas in opposite corners each with two scrap fields and two gas deposits, and more gas deposits
        /// beside ruins for expansions. Everything placed for a player is mirrored for the other, so both
        /// start equally well off.
        /// </summary>
        public static MapGrid Generate(int seed, int width, int height, int fieldWrecks = 0, int expansionDeposits = 0, int depositSize = 3,
                                       int baseSulfurSites = 0, int expansionSulfurSites = 0, int sulfurSize = 3, MapType type = MapType.Ruins,
                                       int baseRadioactiveSites = 0, int expansionRadioactiveSites = 0, int radioactiveSize = 3,
                                       int players = 2, int[] teams = null)
        {
            if (players < 2) players = 2;
            if (players > MaxPlayers) players = MaxPlayers;
            var map = new MapGrid(width, height, seed) { Type = type, teamOf = teams };
            var rng = new DeterministicRandom(seed);

            map.PlaceEdgeSlots(players);
            // More players, more to fight over out on the map (expansion counts are per pair of players).
            int scale = players / 2;
            expansionDeposits *= scale; expansionSulfurSites *= scale; expansionRadioactiveSites *= scale;

            if (type == MapType.Valleys) map.CarveValleys(rng);
            else if (type == MapType.Mesas) map.CarveMesas(rng);

            if (fieldWrecks > 0)
            {
                int[] fx = { 0, 2, 0, 2, 1, 3, 1, 3 };
                int[] fy = { 0, 1, 2, 3, 4, 0, 5, 5 };
                int n = fieldWrecks < fx.Length ? fieldWrecks : fx.Length;
                for (int i = 0; i < n; i++)
                {
                    map.PlaceAtBases(new Ruin { X = 24 + fx[i], Y = 15 + fy[i], W = 1, H = 1, Kind = RuinKind.Wreck, Variant = i % 4, StartField = true, Roll = i }, true);
                    map.PlaceAtBases(new Ruin { X = 15 + fy[i], Y = 24 + fx[i], W = 1, H = 1, Kind = RuinKind.Wreck, Variant = (i + 2) % 4, StartField = true, Roll = i + 4 }, true);
                }
                map.PlaceAtBases(new Ruin { X = BaseDepositAXY[0] + Math.Max(0, 3 - depositSize) / 2, Y = BaseDepositAXY[1] + Math.Max(0, 3 - depositSize) / 2, W = depositSize, H = depositSize, Kind = RuinKind.GasDeposit, StartField = true }, true);
                map.PlaceAtBases(new Ruin { X = BaseDepositBXY[0] + Math.Max(0, 3 - depositSize) / 2, Y = BaseDepositBXY[1] + Math.Max(0, 3 - depositSize) / 2, W = depositSize, H = depositSize, Kind = RuinKind.GasDeposit, StartField = true }, true);
                if (baseSulfurSites > 0)
                    map.PlaceAtBases(new Ruin { X = BaseSulfurSiteXY[0] + Math.Max(0, 3 - sulfurSize) / 2, Y = BaseSulfurSiteXY[1] + Math.Max(0, 3 - sulfurSize) / 2, W = sulfurSize, H = sulfurSize, Kind = RuinKind.SulfurSite, StartField = true }, true);
                if (baseSulfurSites > 1)
                    map.PlaceAtBases(new Ruin { X = BaseSulfurSite2XY[0] + Math.Max(0, 3 - sulfurSize) / 2, Y = BaseSulfurSite2XY[1] + Math.Max(0, 3 - sulfurSize) / 2, W = sulfurSize, H = sulfurSize, Kind = RuinKind.SulfurSite, StartField = true }, true);
                if (baseRadioactiveSites > 0)
                    map.PlaceAtBases(new Ruin { X = BaseRadioactiveXY[0] + Math.Max(0, 3 - radioactiveSize) / 2, Y = BaseRadioactiveXY[1] + Math.Max(0, 3 - radioactiveSize) / 2, W = radioactiveSize, H = radioactiveSize,
                                                 Kind = RuinKind.RadioactiveSite, StartField = true }, true);
            }

            if (type == MapType.Mesas)
            {
                map.PopulateMesas(rng, expansionDeposits, depositSize, expansionSulfurSites, sulfurSize, expansionRadioactiveSites, radioactiveSize);
                return map;
            }
            if (type == MapType.Valleys)
            {
                map.PopulateValleys(rng, expansionDeposits, depositSize, expansionSulfurSites, sulfurSize, expansionRadioactiveSites, radioactiveSize);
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

            // Expansions: gas deposits, sulfur and radioactive sites, beside ruins where possible, in turns.
            map.PlaceExpansions(rng, expansionDeposits, depositSize, expansionSulfurSites, sulfurSize, expansionRadioactiveSites, radioactiveSize, true);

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
            int laneRadius = Height >= 120 ? 8 : Height >= 90 ? 6 : 4;
            if (PlayerCount == 2) CarveSnake(hill, rng, laneRadius);
            else CarveRingAndSpokes(hill, rng);
            FinishHills(hill, laneRadius);
        }

        /// <summary>Two players: the original snake - lanes back and forth across the map between opposite corners.</summary>
        void CarveSnake(bool[] hill, DeterministicRandom rng, int laneRadius)
        {
            int s = StartTile;
            int left = s, right = Width - 1 - s, bottom = s, top = Height - 1 - s;

            // Lanes are as wide as the room between them allows while keeping the ridges between them solid
            // (and clear of the base plateau): small maps get a loop, the rest three lanes.
            int lanes = Height >= 76 ? 3 : 2;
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
        }

        /// <summary>
        /// Three or more players (any number - it only follows the base slots): a plateau at every base, a winding
        /// ring valley that runs round the map past every base (through the corners), a spoke valley from each base
        /// in to a wide basin in the middle, and a wider pocket halfway between each pair of neighbours where
        /// expansions tend to end up. Ridges are left between the ring and the spokes, so armies choose between
        /// the outer ring and the centre. Every cut is mirrored (4 ways when the player count allows), so the
        /// ground is as fair as the base slots.
        /// </summary>
        void CarveRingAndSpokes(bool[] hill, DeterministicRandom rng)
        {
            // Narrow lanes: with many bases (and every cut mirrored) wide ones would leave almost no hill at all.
            int ring = 3, spoke = 3, jitter = 3;
            int cx = Width / 2, cy = Height / 2;
            foreach (var b in Bases) CarveDisc(hill, b.X, b.Y, 13);

            // The ring: through every base and every corner of the square the bases sit on, in order round it.
            int s = StartTile, r = Width - 1 - s, t = Height - 1 - s;
            var stops = new List<long>();
            long lenX = r - s, lenY = t - s, perimeter = 2 * (lenX + lenY);
            stops.Add(0); stops.Add(lenX); stops.Add(lenX + lenY); stops.Add(2 * lenX + lenY);
            foreach (var b in Bases) stops.Add(PerimeterOf(b.X, b.Y));
            stops.Sort();
            for (int i = 0; i < stops.Count; i++)
            {
                long a = stops[i], z = i + 1 < stops.Count ? stops[i + 1] : stops[0] + perimeter;
                if (z - a < 2) continue;
                PointOnPerimeter(a, out int x0, out int y0);
                PointOnPerimeter(z % perimeter, out int x1, out int y1);
                CarvePath(hill, rng, x0, y0, x1, y1, ring - 1, ring + 1, jitter);
            }

            // Spokes in to the middle, and the basin they meet in.
            foreach (var b in Bases) CarvePath(hill, rng, b.X, b.Y, cx, cy, spoke - 1, spoke + 1, jitter);
            CarveDisc(hill, cx, cy, Math.Max(6, Width / 14));

            // A pocket halfway between each pair of neighbouring bases (along the ring).
            var order = new List<long>();
            foreach (var b in Bases) order.Add(PerimeterOf(b.X, b.Y));
            order.Sort();
            for (int i = 0; i < order.Count; i++)
            {
                long a = order[i], z = i + 1 < order.Count ? order[i + 1] : order[0] + perimeter;
                PointOnPerimeter(((a + z) / 2) % perimeter, out int px, out int py);
                // Nudge it inward a little so it opens off the ring towards the middle.
                px += Math.Sign(cx - px) * ring; py += Math.Sign(cy - py) * ring;
                CarveDisc(hill, px, py, ring + 2 + rng.Range(0, 2));
            }
        }

        /// <summary>How far round the base square (StartTile in from the edges, from the bottom-left corner) a point is.</summary>
        long PerimeterOf(int x, int y)
        {
            int s = StartTile, r = Width - 1 - s, t = Height - 1 - s;
            long lenX = r - s, lenY = t - s;
            if (y <= s) return x - s;
            if (x >= r) return lenX + (y - s);
            if (y >= t) return lenX + lenY + (r - x);
            return 2 * lenX + lenY + (t - y);
        }

        void PointOnPerimeter(long d, out int x, out int y)
        {
            int s = StartTile, r = Width - 1 - s, t = Height - 1 - s;
            long lenX = r - s, lenY = t - s;
            if (d < lenX) { x = s + (int)d; y = s; }
            else if (d < lenX + lenY) { x = r; y = s + (int)(d - lenX); }
            else if (d < 2 * lenX + lenY) { x = r - (int)(d - lenX - lenY); y = t; }
            else { x = s; y = t - (int)(d - 2 * lenX - lenY); }
        }

        /// <summary>
        /// The common end of hill maps: a rim of hill round the edge, specks smoothed away, every base checked to be
        /// reachable from the first (a straight valley is cut to any that isn't), ground nobody can reach filled in,
        /// and each hill tile given a height by how far it is from open ground.
        /// </summary>
        void FinishHills(bool[] hill, int laneRadius)
        {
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

            // Only ground the bases can reach stays open; any base not joined to the first gets a straight valley.
            var home = Bases[0];
            var reach = Reachable(hill, home.X, home.Y);
            bool recheck = false;
            for (int k = 1; k < Bases.Count; k++)
                if (!reach[Bases[k].Y * Width + Bases[k].X]) { CarvePath(hill, null, home.X, home.Y, Bases[k].X, Bases[k].Y, laneRadius, laneRadius); recheck = true; }
            if (recheck) reach = Reachable(hill, home.X, home.Y);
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

        /// <summary>Opens a disc of tiles (and its mirror images: see Images).</summary>
        void CarveDisc(bool[] hill, int x0, int y0, int r)
        {
            for (int y = y0 - r; y <= y0 + r; y++)
                for (int x = x0 - r; x <= x0 + r; x++)
                {
                    int dx = x - x0, dy = y - y0;
                    if (dx * dx + dy * dy > r * r || !InBounds(x, y)) continue;
                    hill[y * Width + x] = false;
                    hill[(Height - 1 - y) * Width + (Width - 1 - x)] = false;
                    if (FourWay)
                    {
                        hill[y * Width + (Width - 1 - x)] = false;
                        hill[(Height - 1 - y) * Width + x] = false;
                    }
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

        // ---------- Mesas ----------

        const int MesaTop = 14;                         // base mesa: top radius in tiles (the whole base layout fits)
        const int MesaCliff = 3;                        // thickness of the cliff ring round a mesa
        const int MesaHeight = 2;                       // hill levels: the cliffs' height, and the tops' floor
        int MesaFloor => MesaHeight * FloorStepsPerLevel;
        readonly List<int> plateauCentres = new List<int>(); // the no-ramp mesas (tile index of the centre), for PopulateMesas
        readonly List<int> plateauRadii = new List<int>();     // (mirror copies are consecutive, but each is filled on its own)

        /// <summary>
        /// Mesas: open, flat ground with every base up on its own circular mesa - a raised top ringed by cliffs, with one
        /// ramp down, pointing at the middle of the map. More mesas stand out on the flats with no ramp at all: their
        /// tops hold rich expansions, but the only way up for ground units is a steep road (research at the Command
        /// HQ). Any number of players: it only follows the base slots; the extra mesas are placed with mirror symmetry.
        /// </summary>
        void CarveMesas(DeterministicRandom rng)
        {
            int n = Width * Height;
            var top = new bool[n];
            var cliff = new bool[n];
            int cx = Width / 2, cy = Height / 2;

            // Base mesas: tops first (so a neighbour's cliff never eats into a top), then the cliff rings.
            foreach (var b in Bases) MarkDisc(top, b.X, b.Y, MesaTop);
            foreach (var b in Bases) MarkDisc(cliff, b.X, b.Y, MesaTop + MesaCliff);

            // Extra mesas with no ramp, out on the flats, placed in symmetric sets.
            int wanted = Math.Max(2, (PlayerCount + 1) / 2) * 2;
            int reach = MesaTop + MesaCliff;
            for (int placed = 0, tries = 0; placed < wanted && tries < 600; tries++)
            {
                int r = rng.Range(5, 8);
                int x = rng.Range(r + MesaCliff + 3, Width - r - MesaCliff - 3), y = rng.Range(r + MesaCliff + 3, Height - r - MesaCliff - 3);
                // Its symmetric copies; copies that land on (nearly) the same spot - a mesa on a mirror line - are one mesa.
                var all = Images(new Ruin { X = x, Y = y, W = 1, H = 1 }).ToArray();
                var kept = new List<Ruin>();
                foreach (var img in all)
                {
                    bool dup = false;
                    foreach (var k in kept) if (Sq(img.X - k.X) + Sq(img.Y - k.Y) <= 4) { dup = true; break; }
                    if (!dup) kept.Add(img);
                }
                var images = kept.ToArray();
                bool ok = true;
                for (int a = 0; a < images.Length && ok; a++)
                {
                    int ix = images[a].X, iy = images[a].Y;
                    foreach (var b in Bases)
                        if (Sq(ix - b.X) + Sq(iy - b.Y) < Sq(reach + r + MesaCliff + 4)) { ok = false; break; }
                    for (int k = 0; k < plateauCentres.Count && ok; k++)
                    {
                        int px = plateauCentres[k] % Width, py = plateauCentres[k] / Width, pr = plateauRadii[k];
                        if (Sq(ix - px) + Sq(iy - py) < Sq(r + pr + 2 * MesaCliff + 6)) ok = false;
                    }
                    for (int c = 0; c < a && ok; c++)
                        if (Sq(ix - images[c].X) + Sq(iy - images[c].Y) < Sq(2 * (r + MesaCliff) + 6)) ok = false;
                    // Keep the middle open (the main battleground).
                    if (Sq(ix - cx) + Sq(iy - cy) < Sq(Width / 12 + r + MesaCliff)) ok = false;
                }
                if (!ok) continue;
                foreach (var img in images)
                {
                    MarkDisc(top, img.X, img.Y, r);
                    MarkDisc(cliff, img.X, img.Y, r + MesaCliff);
                    plateauCentres.Add(img.Y * Width + img.X);
                    plateauRadii.Add(r);
                }
                placed += images.Length;
            }

            // Ramps: from each base mesa's top, down through its cliff, pointing at the middle of the map. Integer
            // maths only (the map must come out the same on every machine).
            var ramp = new int[n];
            for (int i = 0; i < n; i++) ramp[i] = -1;
            foreach (var b in Bases)
            {
                int dx = cx - b.X, dy = cy - b.Y;
                long len2 = (long)dx * dx + (long)dy * dy;
                int len = ISqrt(len2);
                if (len == 0) continue;
                int start = MesaTop, end = MesaTop + MesaCliff + 3;        // the slope runs along these distances
                for (int y = b.Y - end - 3; y <= b.Y + end + 3; y++)
                    for (int x = b.X - end - 3; x <= b.X + end + 3; x++)
                    {
                        if (!InBounds(x, y)) continue;
                        long ox = x - b.X, oy = y - b.Y;
                        long along = ox * dx + oy * dy;                         // x len
                        long perp = ox * dy - oy * dx;                          // x len
                        if (along < 0 || 4 * perp * perp > 25 * len2) continue; // a corridor 5 tiles wide
                        int t = (int)(along / len);
                        if (t < start || t > end) continue;                     // from the top's edge to past the cliff's foot
                        int i = y * Width + x;
                        int f = MesaFloor * (end - t) / (end - start);
                        if (f > ramp[i]) ramp[i] = f;
                    }
            }

            for (int i = 0; i < n; i++)
            {
                if (top[i]) { floor[i] = (byte)MesaFloor; continue; }
                if (ramp[i] >= 0) { floor[i] = (byte)ramp[i]; continue; }
                if (!cliff[i]) continue;
                elevation[i] = MesaHeight;
                blocked[i] = true;
                opaque[i] = true;
                reserved[i] = true;
            }
            Version++;
        }

        void MarkDisc(bool[] mark, int x0, int y0, int r)
        {
            for (int y = y0 - r; y <= y0 + r; y++)
                for (int x = x0 - r; x <= x0 + r; x++)
                    if (InBounds(x, y) && Sq(x - x0) + Sq(y - y0) <= r * r) mark[y * Width + x] = true;
        }

        static int Sq(int v) => v * v;

        static int ISqrt(long v)
        {
            if (v <= 0) return 0;
            long r = (long)Math.Sqrt(v);                                  // a guess, then corrected exactly
            while (r * r > v) r--;
            while ((r + 1) * (r + 1) <= v) r++;
            return (int)r;
        }

        /// <summary>
        /// Fills a mesa map: first the no-ramp mesas' tops - a sulfur or radioactive site in the middle of each, a gas
        /// deposit beside it on the bigger ones and a little scrap (the prize for getting up there) - then the flats, like
        /// the valleys: scattered ruins, expansion deposits and sites, and scrap in clusters.
        /// </summary>
        void PopulateMesas(DeterministicRandom rng, int expansionDeposits, int depositSize, int expansionSulfurSites, int sulfurSize,
                           int expansionRadioactiveSites, int radioactiveSize)
        {
            // Each plateau gets the same things, laid out towards the middle of the map (so mirror-image plateaus
            // get mirror-image layouts).
            int[] wx = { -3, 2, 3 }, wy = { 2, -3, 3 };
            for (int k = 0; k < plateauCentres.Count; k++)
            {
                int px = plateauCentres[k] % Width, py = plateauCentres[k] / Width, pr = plateauRadii[k];
                int sx = 2 * px < Width ? 1 : -1, sy = 2 * py < Height ? 1 : -1;
                // Mirror-image plateaus are the same distance from the centre and the same size, so these choices
                // (worked out from those) come out the same for every copy.
                long spread = (long)Sq(2 * px - Width + 1) + Sq(2 * py - Height + 1);
                bool sulfur = (spread / 64) % 2 == 0;
                int size = sulfur ? sulfurSize : radioactiveSize;
                var site = new Ruin { X = px - size / 2, Y = py - size / 2, W = size, H = size,
                                      Kind = sulfur ? RuinKind.SulfurSite : RuinKind.RadioactiveSite, Variant = k % 4 };
                if (CanPlace(site, true)) Place(site);
                int off = Math.Max(size / 2 + 2 + depositSize / 2, 5); // room for the building on the site beside the refinery
                if (pr >= 7 && pr >= off + depositSize / 2 + 1)
                {
                    var gas = new Ruin { X = px + sx * off - depositSize / 2, Y = py - depositSize / 2, W = depositSize, H = depositSize,
                                         Kind = RuinKind.GasDeposit, Variant = k % 4 };
                    if (CanPlace(gas, true)) Place(gas);
                }
                if (pr >= 9)
                {
                    // Big plateaus: the other kind of site too, on the far side from the gas (a small cluster up top).
                    int size2 = sulfur ? radioactiveSize : sulfurSize;
                    var second = new Ruin { X = px - sx * 5 - size2 / 2, Y = py - size2 / 2, W = size2, H = size2,
                                            Kind = sulfur ? RuinKind.RadioactiveSite : RuinKind.SulfurSite, Variant = (k + 1) % 4 };
                    if (CanPlace(second, true)) Place(second);
                }
                for (int i = 0; i < wx.Length; i++)
                {
                    var wreck = new Ruin { X = px + sx * wx[i], Y = py + sy * wy[i], W = 1, H = 1, Kind = RuinKind.Wreck, Variant = (k + i) % 4, Roll = 600 + 150 * i };
                    if (Sq(wreck.X - px) + Sq(wreck.Y - py) <= Sq(pr - 1) && CanPlace(wreck, true)) Place(wreck);
                }
            }
            // Nothing else goes on the plateaus.
            for (int k = 0; k < plateauCentres.Count; k++)
            {
                int px = plateauCentres[k] % Width, py = plateauCentres[k] / Width, pr = plateauRadii[k];
                for (int y = py - pr; y <= py + pr; y++)
                    for (int x = px - pr; x <= px + pr; x++)
                        if (InBounds(x, y)) reserved[y * Width + x] = true;
            }

            // The flats: like the valleys (they keep clear of the base mesas, whose cliffs are reserved).
            PopulateValleys(rng, expansionDeposits, depositSize, expansionSulfurSites, sulfurSize, expansionRadioactiveSites, radioactiveSize);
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
        /// deposits and sulfur sites out in the pockets and valleys, and wrecks scattered along the valley floor.
        /// Ruins and wrecks keep clear ground around them, so they can never close a valley off.
        /// </summary>
        // Hill maps: how far expansions keep from bases and from each other (capped, so big many-player maps
        // still find room for them in the valleys and flats).
        int OpenSiteBaseGap => Math.Min(Width * 22 / 100, 20);
        int OpenSiteSpacing => Math.Min(Width / 8, 12);

        /// <summary>
        /// Expansion sites for every map type: the three kinds take turns - sulfur, radioactive, gas - so each gets
        /// its share of the good ground (placing all the gas first used to crowd the others out). Each placement is a
        /// symmetric set (see Images), away from the bases and from other strategic sites. besideRuins (the ruined
        /// city): spots beside a ruined building are tried first, then anywhere open.
        /// </summary>
        /// <summary>
        /// Expansions in clusters: each gas deposit usually has a sulfur site or two and/or a radioactive site or
        /// two a few tiles from it (how many of each is rolled per cluster), so taking an expansion is worth it for
        /// more than gas. Whatever the clusters don't use up is placed on its own afterwards. Fair for every player:
        /// mirrored copies for even player counts, one copy per base (same spot in its base frame) for odd ones.
        /// </summary>
        void PlaceExpansions(DeterministicRandom rng, int gas, int gasSize, int sulfur, int sulfurSize, int radioactive, int radioactiveSize, bool besideRuins)
        {
            // First the ones with a purpose: every player's natural expansion just outside their base, and contested
            // clusters between the sides (the middle; with two teams, two more on the line halfway between them). They
            // come out of the expansion budget; whatever's left is spread over the map as before.
            int gasUsed = 0, sUsed = 0, rUsed = 0;
            PlaceNaturals(rng, gasSize, sulfurSize, radioactiveSize, ref gasUsed, ref sUsed, ref rUsed);
            PlaceContested(rng, gasSize, sulfurSize, radioactiveSize, ref gasUsed, ref sUsed, ref rUsed);
            gas = Math.Max(0, gas - gasUsed); sulfur = Math.Max(0, sulfur - sUsed); radioactive = Math.Max(0, radioactive - rUsed);
            PlaceSpreadExpansions(rng, gas, gasSize, sulfur, sulfurSize, radioactive, radioactiveSize, besideRuins);
        }

        /// <summary>
        /// Each player's natural expansion: a gas deposit with one or two strategic sites beside it, 16-22 tiles out from
        /// their start (to one side or the other, rolled once), at the same spot in every base's frame - so it's the same
        /// walk for everyone. Nearest fit where hills or ruins are in the way.
        /// </summary>
        void PlaceNaturals(DeterministicRandom rng, int gasSize, int sulfurSize, int radioactiveSize, ref int gasUsed, ref int sUsed, ref int rUsed)
        {
            int n = PlayerCount;
            List<Ruin> copies = null;
            for (int tries = 0; tries < 400 && copies == null; tries++)
            {
                int along = rng.Range(16, 23), side = rng.Range(-6, 7);
                bool swap = rng.Chance(1, 2);
                int fx = StartTile + (swap ? side : along), fy = StartTile + (swap ? along : side);
                var found = new List<Ruin>();
                for (int p = 0; p < n; p++)
                {
                    int x0 = fx, y0 = fy;
                    ToBase(p, ref x0, ref y0, gasSize, gasSize);
                    bool ok = false;
                    for (int r = 0; r <= 3 && !ok; r++)
                        for (int oy = -r; oy <= r && !ok; oy++)
                            for (int ox = -r; ox <= r && !ok; ox++)
                            {
                                if (Math.Max(Math.Abs(ox), Math.Abs(oy)) != r) continue;
                                var c = new Ruin { X = x0 + ox, Y = y0 + oy, W = gasSize, H = gasSize, Kind = RuinKind.GasDeposit, Variant = p % 4 };
                                if (!ClearAround(c, 2) || !CanPlace(c, false) || !ClearOfSites(c, 4)) continue;
                                bool apart = true;
                                foreach (var o in found) if (GapBetween(o, c) < 6) apart = false;
                                if (!apart) continue;
                                found.Add(c);
                                ok = true;
                            }
                    if (!ok) break;
                }
                if (found.Count == n) copies = found;
            }
            if (copies == null) return;
            foreach (var c in copies) Place(c);
            gasUsed += n;
            // One or two sites beside it: a sulfur or a radioactive one, sometimes both.
            int roll = rng.Range(0, 3);
            var kinds = roll == 0 ? new[] { RuinKind.SulfurSite } : roll == 1 ? new[] { RuinKind.RadioactiveSite } : new[] { RuinKind.SulfurSite, RuinKind.RadioactiveSite };
            foreach (var kind in kinds)
                if (PlaceSatellite(rng, kind, kind == RuinKind.SulfurSite ? sulfurSize : radioactiveSize, copies, true))
                {
                    if (kind == RuinKind.SulfurSite) sUsed += n; else rUsed += n;
                }
        }

        /// <summary>
        /// Contested expansions, the same distance from every side: a cluster in the middle of the map (gas with a ring of
        /// sites round it), and with exactly two teams, a cluster each side of the middle on the line halfway between the
        /// teams - so there's something worth fighting over between them.
        /// </summary>
        void PlaceContested(DeterministicRandom rng, int gasSize, int sulfurSize, int radioactiveSize, ref int gasUsed, ref int sUsed, ref int rUsed)
        {
            // The middle.
            if (PlaceContestedCluster(rng, Width / 2.0, Height / 2.0, 0.0, 0.0, PlayerCount >= 4 ? 3 : 2, gasSize, sulfurSize, radioactiveSize, ref sUsed, ref rUsed))
                gasUsed++;

            // Two teams: where they are (the average of each team's starts), and the line halfway between them.
            var teams = new List<int>();
            for (int p = 0; p < PlayerCount; p++) if (!teams.Contains(TeamOf(p))) teams.Add(TeamOf(p));
            if (teams.Count != 2) return;
            double ax = 0, ay = 0, bx = 0, by = 0; int na = 0, nb = 0;
            for (int p = 0; p < PlayerCount; p++)
            {
                WorldToTile(StartPositions[p], out int sx, out int sy);
                if (TeamOf(p) == teams[0]) { ax += sx; ay += sy; na++; } else { bx += sx; by += sy; nb++; }
            }
            ax /= na; ay /= na; bx /= nb; by /= nb;
            double mx = (ax + bx) / 2.0, my = (ay + by) / 2.0, dx = bx - ax, dy = by - ay;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1.0) return;
            double px = -dy / len, py = dx / len;   // along the halfway line
            for (int side = -1; side <= 1; side += 2)
            {
                // Out along the halfway line, a bit over half way to the map's edge.
                double reach = 0;
                for (double t = 0; t < Width + Height; t += 1.0)
                {
                    double x = mx + side * px * t, y = my + side * py * t;
                    if (x < 6 || y < 6 || x > Width - 7 || y > Height - 7) break;
                    reach = t;
                }
                if (reach < 10) continue;
                if (PlaceContestedCluster(rng, mx + side * px * reach * 0.6, my + side * py * reach * 0.6, px, py, 1, gasSize, sulfurSize, radioactiveSize, ref sUsed, ref rUsed))
                    gasUsed++;
            }
        }

        /// <summary>
        /// One contested cluster near (cx, cy): gas as close to that point as it fits, and 'sites' strategic sites round
        /// it. With a direction (ax, ay) the sites sit along it (along the halfway line, so neither side is nearer);
        /// without, they're spaced evenly round the gas. Sulfur and radioactive take turns.
        /// </summary>
        bool PlaceContestedCluster(DeterministicRandom rng, double cx, double cy, double ax, double ay, int sites, int gasSize, int sulfurSize, int radioactiveSize,
                                   ref int sUsed, ref int rUsed)
        {
            int gx0 = (int)Math.Round(cx) - gasSize / 2, gy0 = (int)Math.Round(cy) - gasSize / 2;
            Ruin gas = default(Ruin);
            bool placed = false;
            for (int r = 0; r <= 8 && !placed; r++)
                for (int oy = -r; oy <= r && !placed; oy++)
                    for (int ox = -r; ox <= r && !placed; ox++)
                    {
                        if (Math.Max(Math.Abs(ox), Math.Abs(oy)) != r) continue;
                        var c = new Ruin { X = gx0 + ox, Y = gy0 + oy, W = gasSize, H = gasSize, Kind = RuinKind.GasDeposit, Variant = rng.Range(0, 4) };
                        if (!ClearAround(c, 2) || !CanPlace(c, false) || !ClearOfSites(c, 5)) continue;
                        gas = c; placed = true;
                    }
            if (!placed) return false;
            Place(gas);
            double start = rng.Range(0, 360) * Math.PI / 180.0;
            bool sulfurNext = rng.Chance(1, 2);
            for (int i = 0; i < sites; i++)
            {
                double ang = start + i * 2.0 * Math.PI / sites;
                double dirx = Math.Cos(ang), diry = Math.Sin(ang);
                if (ax != 0 || ay != 0) { double sgn = i % 2 == 0 ? 1 : -1; dirx = ax * sgn; diry = ay * sgn; }
                var kind = sulfurNext ? RuinKind.SulfurSite : RuinKind.RadioactiveSite;
                sulfurNext = !sulfurNext;
                int size = kind == RuinKind.SulfurSite ? sulfurSize : radioactiveSize;
                int tx = (int)Math.Round(gas.X + gasSize / 2.0 + dirx * 5.0) - size / 2, ty = (int)Math.Round(gas.Y + gasSize / 2.0 + diry * 5.0) - size / 2;
                bool ok = false;
                for (int r = 0; r <= 2 && !ok; r++)
                    for (int oy = -r; oy <= r && !ok; oy++)
                        for (int ox = -r; ox <= r && !ok; ox++)
                        {
                            if (Math.Max(Math.Abs(ox), Math.Abs(oy)) != r) continue;
                            var c = new Ruin { X = tx + ox, Y = ty + oy, W = size, H = size, Kind = kind, Variant = i % 4 };
                            if (!ClearAround(c, 2) || !CanPlace(c, false) || !ClearOfSites(c, 3)) continue;
                            Place(c); ok = true;
                        }
                if (ok) { if (kind == RuinKind.SulfurSite) sUsed++; else rUsed++; }
            }
            return true;
        }

        /// <summary>The rest of the expansion budget, spread over the map in clusters (see PlaceExpansions).</summary>
        void PlaceSpreadExpansions(DeterministicRandom rng, int gas, int gasSize, int sulfur, int sulfurSize, int radioactive, int radioactiveSize, bool besideRuins)
        {
            bool odd = PlayerCount % 2 == 1;
            int unit = odd ? PlayerCount : GroupSize;              // sites made by one placement (all players' copies)
            int clusters = (gas + unit - 1) / unit;
            int sLeft = (sulfur + unit - 1) / unit, rLeft = (radioactive + unit - 1) / unit;
            int gasPlaced = 0;
            var placedClusters = new List<List<Ruin>>();
            // The map is split into areas (a 3x3 grid on small maps, finer on big ones); each cluster claims an area
            // - and its mirror-image areas, diagonally across the map - so expansions sit in places (the middle, the
            // flanks, the empty corners) instead of being sprinkled evenly. Areas are tried in a shuffled order.
            var areas = ExpansionAreas(rng);
            var usedAreas = new bool[areas.Count];
            var buildings = new List<Ruin>();
            if (besideRuins) foreach (var r in Ruins) if (r.Kind == RuinKind.Building) buildings.Add(r);

            for (int c = 0; c < clusters; c++)
            {
                // Roll this cluster's satellites: 0-2 of each, at least one in all if any are left, at most three.
                int nS = Math.Min(sLeft, rng.Range(0, 3)), nR = Math.Min(rLeft, rng.Range(0, 3));
                if (nS + nR == 0 && sLeft + rLeft > 0) { if (rLeft > 0 && (sLeft == 0 || rng.Chance(1, 2))) nR = 1; else nS = 1; }
                while (nS + nR > 3) { if (nS >= nR) nS--; else nR--; }

                List<Ruin> gasCopies = odd ? PlaceGasPerBase(rng, gasSize, c) : PlaceGasInArea(rng, gasSize, buildings, c, areas, usedAreas);
                if (gasCopies == null) continue;
                gasPlaced++;
                placedClusters.Add(gasCopies);
                var kindsHere = new List<RuinKind>();
                for (int i = 0; i < nS; i++) kindsHere.Add(RuinKind.SulfurSite);
                for (int i = 0; i < nR; i++) kindsHere.Add(RuinKind.RadioactiveSite);
                foreach (var kind in kindsHere)
                {
                    int size = kind == RuinKind.SulfurSite ? sulfurSize : radioactiveSize;
                    if (!PlaceSatellite(rng, kind, size, gasCopies, odd)) continue;
                    if (kind == RuinKind.SulfurSite) sLeft--; else rLeft--;
                }
            }

            // Sites the rolls didn't hand out join the clusters in turn (up to four round a deposit) before any go out alone.
            for (int pass = 0; pass < 2 && sLeft + rLeft > 0; pass++)
                for (int c = 0; c < placedClusters.Count && sLeft + rLeft > 0; c++)
                {
                    var kind = sLeft > 0 && (rLeft == 0 || (c + pass) % 2 == 0) ? RuinKind.SulfurSite : RuinKind.RadioactiveSite;
                    if (!PlaceSatellite(rng, kind, kind == RuinKind.SulfurSite ? sulfurSize : radioactiveSize, placedClusters[c], odd)) continue;
                    if (kind == RuinKind.SulfurSite) sLeft--; else rLeft--;
                }

            // Leftovers (and any gas that found no room as a cluster) go out on their own, the old way.
            int gasLeft = Math.Max(0, clusters - gasPlaced);
            if (gasLeft + sLeft + rLeft > 0)
                PlaceLooseExpansions(rng, gasLeft * unit, gasSize, sLeft * unit, sulfurSize, rLeft * unit, radioactiveSize, besideRuins);
        }

        /// <summary>Strategic sites (gas, sulfur, radioactive) all keep at least 'gap' clear tiles from each other.</summary>
        bool ClearOfSites(Ruin c, int gap)
        {
            foreach (var o in Ruins)
            {
                if (o.Kind != RuinKind.GasDeposit && o.Kind != RuinKind.SulfurSite && o.Kind != RuinKind.RadioactiveSite) continue;
                int gx = Math.Max(o.X - (c.X + c.W), c.X - (o.X + o.W));
                int gy = Math.Max(o.Y - (c.Y + c.H), c.Y - (o.Y + o.H));
                if (Math.Max(gx, gy) < gap) return false;
            }
            return true;
        }

        /// <summary>Clear tiles between two rectangles (Chebyshev).</summary>
        static int GapBetween(Ruin a, Ruin b) =>
            Math.Max(Math.Max(a.X - (b.X + b.W), b.X - (a.X + a.W)), Math.Max(a.Y - (b.Y + b.H), b.Y - (a.Y + a.H)));

        struct Area { public int X0, Y0, X1, Y1; }   // tiles, X1/Y1 exclusive

        /// <summary>The areas expansions can claim: grid cells whose middle is well away from every base, shuffled.</summary>
        List<Area> ExpansionAreas(DeterministicRandom rng)
        {
            int n = Math.Max(3, Math.Min(6, Width / 30));
            if (FourWay && n % 2 == 1) n++;   // four-way mirroring: an even grid, so no area is its own mirror image
            var list = new List<Area>();
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    var a = new Area { X0 = i * Width / n, Y0 = j * Height / n, X1 = (i + 1) * Width / n, Y1 = (j + 1) * Height / n };
                    var mid = new Ruin { X = (a.X0 + a.X1) / 2, Y = (a.Y0 + a.Y1) / 2, W = 1, H = 1 };
                    if (!FarFromStarts(mid, Math.Max(OpenSiteBaseGap, StartClearRadius + 6))) continue;
                    list.Add(a);
                }
            for (int i = list.Count - 1; i > 0; i--) { int k = rng.Range(0, i + 1); var t = list[i]; list[i] = list[k]; list[k] = t; }
            return list;
        }

        int AreaOf(List<Area> areas, int x, int y)
        {
            for (int i = 0; i < areas.Count; i++)
                if (x >= areas[i].X0 && x < areas[i].X1 && y >= areas[i].Y0 && y < areas[i].Y1) return i;
            return -1;
        }

        /// <summary>
        /// A cluster's gas deposit (even player counts) in the first free area it fits in, somewhere in the area's
        /// middle part (beside a ruin there if there is one), with its mirror images in the matching areas across
        /// the map. Marks those areas taken. Falls back to anywhere on the map. The copies, or null.
        /// </summary>
        List<Ruin> PlaceGasInArea(DeterministicRandom rng, int size, List<Ruin> buildings, int index, List<Area> areas, bool[] used)
        {
            for (int ai = 0; ai < areas.Count; ai++)
            {
                if (used[ai]) continue;
                var a = areas[ai];
                int mx = (a.X1 - a.X0) / 5, my = (a.Y1 - a.Y0) / 5;   // keep to the middle three fifths: reads as 'this area's'
                var near = new List<Ruin>();
                foreach (var r in buildings)
                    if (r.X + r.W > a.X0 + mx && r.X < a.X1 - mx && r.Y + r.H > a.Y0 + my && r.Y < a.Y1 - my) near.Add(r);
                var copies = PlaceGasMirrored(rng, size, near, index, a.X0 + mx, a.Y0 + my, a.X1 - mx, a.Y1 - my, 120, areas);
                if (copies == null) continue;
                foreach (var c in copies) { int k = AreaOf(areas, c.X, c.Y); if (k >= 0) used[k] = true; }
                used[ai] = true;
                return copies;
            }
            return PlaceGasMirrored(rng, size, buildings, index, 3, 3, Width - 3, Height - 3, 300);
        }

        /// <summary>A cluster's gas deposit for an even player count, inside [x0,x1) x [y0,y1): beside a ruin where possible, mirrored. The copies, or null.</summary>
        List<Ruin> PlaceGasMirrored(DeterministicRandom rng, int size, List<Ruin> buildings, int index, int x0, int y0, int x1, int y1, int attempts,
                                    List<Area> areas = null)
        {
            for (int tries = 0; tries < attempts; tries++)
            {
                Ruin site;
                if (buildings.Count > 0 && tries < attempts / 2)
                {
                    var ruin = buildings[rng.Range(0, buildings.Count)];
                    int side = rng.Range(0, 4);
                    int dx = side == 0 ? ruin.X - size - 1 : side == 1 ? ruin.X + ruin.W + 1 : ruin.X + rng.Range(0, ruin.W);
                    int dy = side == 2 ? ruin.Y - size - 1 : side == 3 ? ruin.Y + ruin.H + 1 : ruin.Y + rng.Range(0, ruin.H);
                    site = new Ruin { X = dx, Y = dy, W = size, H = size, Kind = RuinKind.GasDeposit, Variant = index % 4 };
                    if (!ClearAround(site, 1)) continue;
                }
                else
                {
                    site = new Ruin { X = rng.Range(Math.Max(3, x0), Math.Min(Width - 3, x1) - size), Y = rng.Range(Math.Max(3, y0), Math.Min(Height - 3, y1) - size),
                                      W = size, H = size, Kind = RuinKind.GasDeposit, Variant = index % 4 };
                    if (!ClearAround(site, 2)) continue;
                }
                if (!FarFromStarts(site, OpenSiteBaseGap) || !FarFromDeposits(site, OpenSiteSpacing)) continue;
                var all = Images(site);
                bool spread = true;   // an area in the middle is its own mirror image: keep the copies apart there
                for (int i = 0; i < all.Count && spread; i++)
                    for (int k = 0; k < i; k++)
                        if (GapBetween(all[i], all[k]) < 8 || (areas != null && AreaOf(areas, all[i].X, all[i].Y) == AreaOf(areas, all[k].X, all[k].Y)))
                        { spread = false; break; }   // each copy in an area of its own (not all crowded into the middle)
                if (!spread) continue;
                if (PlaceMirrored(site, false)) return all;
            }
            return null;
        }

        /// <summary>A cluster's gas deposit for an odd player count: the same spot in every base's frame (nearest fit). The copies, or null.</summary>
        List<Ruin> PlaceGasPerBase(DeterministicRandom rng, int size, int index)
        {
            int n = PlayerCount;
            for (int tries = 0; tries < 1500; tries++)
            {
                int spacing = tries < 900 ? OpenSiteSpacing : OpenSiteSpacing / 2;
                int fx = StartTile + rng.Range(-6, 42), fy = StartTile + rng.Range(-6, 42);
                if (fx < StartTile + 12 && fy < StartTile + 12) continue;    // that's inside the base
                var copies = new List<Ruin>();
                bool ok = true;
                for (int p = 0; p < n && ok; p++)
                {
                    int x0 = fx, y0 = fy;
                    ToBase(p, ref x0, ref y0, size, size);
                    bool found = false;
                    for (int r = 0; r <= 5 && !found; r++)
                        for (int oy = -r; oy <= r && !found; oy++)
                            for (int ox = -r; ox <= r && !found; ox++)
                            {
                                if (Math.Max(Math.Abs(ox), Math.Abs(oy)) != r) continue;
                                var c = new Ruin { X = x0 + ox, Y = y0 + oy, W = size, H = size, Kind = RuinKind.GasDeposit, Variant = index % 4 };
                                if (!ClearAround(c, 1) || !FarFromStarts(c, Math.Min(OpenSiteBaseGap, StartClearRadius + 2)) || !FarFromDeposits(c, spacing) || !CanPlace(c, false)) continue;
                                bool apart = true;
                                foreach (var o in copies) if (Sq(o.X - c.X) + Sq(o.Y - c.Y) < Sq(spacing / 2 + size)) apart = false;
                                if (!apart) continue;
                                copies.Add(c);
                                found = true;
                            }
                    if (!found) ok = false;
                }
                if (!ok) continue;
                foreach (var c in copies) Place(c);
                return copies;
            }
            return null;
        }

        /// <summary>
        /// One sulfur or radioactive site 3-6 clear tiles from its cluster's gas deposit (every copy of it), with
        /// room round it for the building that goes on top and 3 clear tiles to any other site.
        /// </summary>
        bool PlaceSatellite(DeterministicRandom rng, RuinKind kind, int size, List<Ruin> gasCopies, bool odd)
        {
            var g0 = gasCopies[0];
            for (int tries = 0; tries < 80; tries++)
            {
                int ox = rng.Range(-9, g0.W + 9), oy = rng.Range(-9, g0.H + 9);
                var site = new Ruin { X = g0.X + ox, Y = g0.Y + oy, W = size, H = size, Kind = kind, Variant = tries % 4 };
                int gap = GapBetween(site, g0);
                if (gap < 3 || gap > 6) continue;
                if (!odd)
                {
                    var all = Images(site);
                    bool good = true;
                    foreach (var c in all) if (!ClearAround(c, 2) || !ClearOfSites(c, 3) || !FarFromStarts(c, OpenSiteBaseGap / 2)) { good = false; break; }
                    if (!good) continue;
                    if (PlaceMirrored(site, false)) return true;
                    continue;
                }
                // Odd player counts: each base's copy sits the same way round its own gas copy (rotated into that
                // base's frame, nearest fit), so every player gets the same cluster.
                var copies = new List<Ruin>();
                bool ok = true;
                for (int p = 0; p < gasCopies.Count && ok; p++)
                {
                    var g = gasCopies[p];
                    // The offset turned the way base p is turned relative to base 0.
                    int ax = StartTile + ox, ay = StartTile + oy, bx = StartTile, by = StartTile;
                    ToBase(p, ref ax, ref ay, size, size);
                    ToBase(p, ref bx, ref by, g0.W, g0.H);
                    int tx = g.X + (ax - bx), ty = g.Y + (ay - by);
                    bool found = false;
                    for (int r = 0; r <= 2 && !found; r++)
                        for (int dy = -r; dy <= r && !found; dy++)
                            for (int dx = -r; dx <= r && !found; dx++)
                            {
                                if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                                var c = new Ruin { X = tx + dx, Y = ty + dy, W = size, H = size, Kind = kind, Variant = site.Variant };
                                int cg = GapBetween(c, g);
                                if (cg < 3 || cg > 7 || !ClearAround(c, 2) || !ClearOfSites(c, 3) || !CanPlace(c, false)) continue;
                                bool apart = true;
                                foreach (var o in copies) if (GapBetween(o, c) < 3) apart = false;
                                if (!apart) continue;
                                copies.Add(c);
                                found = true;
                            }
                    if (!found) ok = false;
                }
                if (!ok) continue;
                foreach (var c in copies) Place(c);
                return true;
            }
            return false;
        }

        /// <summary>Expansions placed one at a time (no clustering): what the clusters had no room for.</summary>
        void PlaceLooseExpansions(DeterministicRandom rng, int gas, int gasSize, int sulfur, int sulfurSize, int radioactive, int radioactiveSize, bool besideRuins)
        {
            RuinKind[] kinds = { RuinKind.SulfurSite, RuinKind.RadioactiveSite, RuinKind.GasDeposit };
            int[] sizes = { sulfurSize, radioactiveSize, gasSize };
            if (PlayerCount % 2 == 1)
            {
                // An odd number of bases can't be mirrored onto each other, so each expansion is placed once per base,
                // at the same spot relative to it (in its base frame, out towards the middle): every player gets the same.
                int n = PlayerCount;
                int[] sets = { (sulfur + n - 1) / n, (radioactive + n - 1) / n, (gas + n - 1) / n };
                for (int round = 0; round < 64; round++)
                {
                    bool any = false;
                    for (int k = 0; k < kinds.Length; k++)
                    {
                        if (sets[k] <= 0) continue;
                        any = true;
                        bool done = false;
                        for (int tries = 0; tries < 1500 && !done; tries++)
                        {
                            int size = sizes[k];
                            int spacing = tries < 900 ? OpenSiteSpacing : OpenSiteSpacing / 2;   // closer together if need be
                            int fx = StartTile + rng.Range(-6, 42), fy = StartTile + rng.Range(-6, 42);
                            if (fx < StartTile + 12 && fy < StartTile + 12) continue;    // that's inside the base
                            var copies = new List<Ruin>();
                            bool ok = true;
                            for (int p = 0; p < n && ok; p++)
                            {
                                int x0 = fx, y0 = fy;
                                ToBase(p, ref x0, ref y0, size, size);
                                // The same spot for every base - or, where hills or ruins are in the way (valleys), the
                                // nearest spot that fits within a few tiles of it.
                                bool found = false;
                                for (int r = 0; r <= 5 && !found; r++)
                                    for (int oy = -r; oy <= r && !found; oy++)
                                        for (int ox = -r; ox <= r && !found; ox++)
                                        {
                                            if (Math.Max(Math.Abs(ox), Math.Abs(oy)) != r) continue;
                                            var c = new Ruin { X = x0 + ox, Y = y0 + oy, W = size, H = size, Kind = kinds[k], Variant = round % 4 };
                                            if (!ClearAround(c, 1) || !FarFromStarts(c, Math.Min(OpenSiteBaseGap, StartClearRadius + 2)) || !FarFromDeposits(c, spacing) || !CanPlace(c, false)) continue;
                                            bool apart = true;
                                            foreach (var o in copies) if (Sq(o.X - c.X) + Sq(o.Y - c.Y) < Sq(spacing / 2 + size)) apart = false;
                                            if (!apart) continue;
                                            copies.Add(c);
                                            found = true;
                                        }
                                if (!found) ok = false;
                            }
                            if (!ok) continue;
                            foreach (var c in copies) Place(c);
                            done = true;
                        }
                        sets[k] = done ? sets[k] - 1 : 0;
                    }
                    if (!any) break;
                }
                return;
            }
            int[] left = { (sulfur + GroupSize - 1) / GroupSize, (radioactive + GroupSize - 1) / GroupSize, (gas + GroupSize - 1) / GroupSize };
            var buildings = new List<Ruin>();
            if (besideRuins) foreach (var r in Ruins) if (r.Kind == RuinKind.Building) buildings.Add(r);
            int placedSets = 0;
            for (int round = 0; round < 64; round++)
            {
                bool any = false;
                for (int k = 0; k < kinds.Length; k++)
                {
                    if (left[k] <= 0) continue;
                    any = true;
                    int size = sizes[k];
                    bool done = false;
                    for (int tries = 0; tries < 300 && !done; tries++)
                    {
                        Ruin site;
                        if (buildings.Count > 0 && tries < 150)
                        {
                            var ruin = buildings[rng.Range(0, buildings.Count)];
                            int side = rng.Range(0, 4);
                            int dx = side == 0 ? ruin.X - size - 1 : side == 1 ? ruin.X + ruin.W + 1 : ruin.X + rng.Range(0, ruin.W);
                            int dy = side == 2 ? ruin.Y - size - 1 : side == 3 ? ruin.Y + ruin.H + 1 : ruin.Y + rng.Range(0, ruin.H);
                            site = new Ruin { X = dx, Y = dy, W = size, H = size, Kind = kinds[k], Variant = placedSets % 4 };
                            if (!ClearAround(site, 1)) continue;
                        }
                        else
                        {
                            site = new Ruin { X = rng.Range(3, Width - 3 - size), Y = rng.Range(3, Height - 3 - size), W = size, H = size, Kind = kinds[k], Variant = placedSets % 4 };
                            if (!ClearAround(site, 2)) continue;
                        }
                        if (!FarFromStarts(site, OpenSiteBaseGap) || !FarFromDeposits(site, OpenSiteSpacing)) continue;
                        if (PlaceMirrored(site, false)) { done = true; placedSets++; }
                    }
                    left[k] = done ? left[k] - 1 : 0; // nowhere left for this kind: stop trying it
                }
                if (!any) break;
            }
        }

        /// <summary>Valleys: 'pairs' mirrored pairs of a strategic site anywhere open, away from the bases and other sites.</summary>
        void PlaceOpenSites(DeterministicRandom rng, RuinKind kind, int pairs, int size)
        {
            for (int placed = 0, tries = 0; placed < pairs && tries < 800; tries++)
            {
                var site = new Ruin { X = rng.Range(3, Width - 3 - size), Y = rng.Range(3, Height - 3 - size), W = size, H = size, Kind = kind, Variant = placed % 4 };
                if (!ClearAround(site, 2) || !FarFromStarts(site, OpenSiteBaseGap) || !FarFromDeposits(site, OpenSiteSpacing)) continue;
                if (PlaceMirrored(site, false)) placed++;
            }
        }

        void PopulateValleys(DeterministicRandom rng, int expansionDeposits, int depositSize, int expansionSulfurSites, int sulfurSize,
                             int expansionRadioactiveSites, int radioactiveSize)
        {
            int ruinTarget = Width * Height / 1400;
            for (int placed = 0, tries = 0; placed < ruinTarget && tries < 500; tries++)
            {
                int w = rng.Range(2, 6), h = rng.Range(2, 6);
                var r = new Ruin { X = rng.Range(3, Width - 3 - w), Y = rng.Range(3, Height - 3 - h), W = w, H = h, Kind = RuinKind.Building,
                                   Floors = rng.Range(1, 4), Variant = rng.Range(0, 4) };
                if (!ImagesClear(r, 3)) continue;
                if (PlaceMirrored(r, false)) placed += GroupSize;
            }

            PlaceExpansions(rng, expansionDeposits, depositSize, expansionSulfurSites, sulfurSize, expansionRadioactiveSites, radioactiveSize, false);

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
                    // Now and then the field's big find: a wrecked school bus, 3 tiles long (blocks like any wreck, holds more).
                    if (k == 0 && rng.Chance(1, 3)) { if (rng.Chance(1, 2)) w.W = 3; else w.H = 3; w.Roll = 999; }
                    if (!ImagesClear(w, margin)) continue;
                    if (PlaceMirrored(w, false)) { k++; placed += GroupSize / 2; }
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
                if ((other.Kind == RuinKind.GasDeposit || other.Kind == RuinKind.SulfurSite || other.Kind == RuinKind.RadioactiveSite) &&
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

        /// <summary>Places a rectangle and all its symmetric copies (see Images), or none if any can't go.</summary>
        bool PlaceMirrored(Ruin r, bool allowNearStart)
        {
            var all = Images(r);
            for (int i = 0; i < all.Count; i++)
            {
                if (!CanPlace(all[i], allowNearStart)) return false;
                for (int j = 0; j < i; j++) if (Overlaps(all[i], all[j])) return false;
            }
            var copy = all.ToArray();
            foreach (var c in copy) Place(c);
            return true;
        }

        /// <summary>A rectangle given in corner-frame tiles, placed in every player's base.</summary>
        void PlaceAtBases(Ruin r, bool unused = true)
        {
            for (int p = 0; p < PlayerCount; p++)
            {
                var c = r;
                ToBase(p, ref c.X, ref c.Y, c.W, c.H);
                if (CanPlace(c, true)) Place(c);
            }
        }

        bool ImagesClear(Ruin r, int margin)
        {
            var all = Images(r).ToArray();
            foreach (var c in all) if (!ClearAround(c, margin)) return false;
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
            bool blocks = r.Kind != RuinKind.GasDeposit && r.Kind != RuinKind.SulfurSite && r.Kind != RuinKind.RadioactiveSite; // units drive over strategic sites until something is built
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

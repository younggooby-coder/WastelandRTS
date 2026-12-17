using System.Collections.Generic;

namespace Wasteland.Sim
{
    /// <summary>A stretch of pipe the player ordered; workers build its tiles one by one.</summary>
    public sealed class PipeJob
    {
        public readonly int Id;
        public readonly int Owner;
        public readonly List<int> Tiles = new List<int>(); // unfinished tile indexes, in path order
        public LineKind Kind = LineKind.Pipe;              // pipe, road or wall

        public PipeJob(int id, int owner) { Id = id; Owner = owner; }
    }

    /// <summary>
    /// Phase 2 economy.
    ///  - Workers haul scrap from wrecks to depositories (unloading is slower when the depository lacks power).
    ///  - Refineries stand on gas deposits and pipe gas into their network's depositories.
    ///  - Pipes, laid by workers, join buildings into networks. A network shares power (windmills supply it;
    ///    depositories, refineries and factories use it) and the resources stored in its depositories.
    ///    A factory can only spend what its own network holds; new construction is paid by the nearest of the
    ///    player's networks that can afford it.
    /// </summary>
    public sealed partial class SimWorld
    {
        public const int MaxQueue = 5;
        static readonly Fix ReachMargin = Fix.Ratio(1, 2);
        const int StuckFollowFieldTicks = 10; // 0.5 s pressed against something: stop trying the straight line
        static readonly Fix SalvageSearchRange = Fix.FromInt(40);

        readonly List<SimBuilding> buildings = new List<SimBuilding>();         // id order
        readonly Dictionary<int, SimBuilding> buildingsById = new Dictionary<int, SimBuilding>();
        readonly List<ResourceNode> nodes = new List<ResourceNode>();           // id order
        readonly Dictionary<int, ResourceNode> nodesById = new Dictionary<int, ResourceNode>();
        readonly List<PipeJob> pipeJobs = new List<PipeJob>();
        readonly List<PowerNetwork> networks = new List<PowerNetwork>();

        readonly int[] pipeOwner;       // per tile: owning player, or -1
        readonly Fix[] pipeProgress;    // per tile: construction seconds done
        readonly int[] buildingAt;      // per tile: building id, or 0
        readonly int[][] tileNetwork;   // per player, per tile: that player's network id through it, or 0

        /// <summary>
        /// Finished pipes belong to nobody: whoever lays a pipe owns it only while it's being laid. A finished pipe
        /// carries power and resources between the buildings of whoever's buildings it touches (each player's network
        /// is their own buildings joined by any pipes), so a captured expansion's pipes work for the new owner.
        /// Every building also lays pipe under its own footprint, left behind when the building is destroyed.
        /// </summary>
        public const int NeutralPipe = 99;

        bool PipeFinishedAt(int t) => pipeOwner[t] >= 0 && pipeProgress[t] >= Data.Pipes.BuildTimePerTile;

        /// <summary>Makes a tile a finished, neutral pipe (with full hit points once combat is set up).</summary>
        void LayFinishedPipe(int t)
        {
            pipeOwner[t] = NeutralPipe;
            pipeProgress[t] = Data.Pipes.BuildTimePerTile;
            if (pipeHp != null) pipeHp[t] = Fix.FromInt(Data.Combat.PipeHp);
        }
        int[] nodeAt;                   // per tile: resource node id, or 0
        bool networksDirty = true;

        /// <summary>Go up when pipes or networks change, so views know to redraw (not part of the rules).</summary>
        public int PipeVersion { get; private set; }
        public int NetworkVersion { get; private set; }

        public IReadOnlyList<SimBuilding> Buildings => buildings;
        public IReadOnlyList<ResourceNode> Nodes => nodes;
        public IReadOnlyList<PowerNetwork> Networks => networks;
        public IReadOnlyList<PipeJob> PipeJobs => pipeJobs;

        public bool TryGetBuilding(int id, out SimBuilding b) => buildingsById.TryGetValue(id, out b);
        public bool TryGetNode(int id, out ResourceNode n) => nodesById.TryGetValue(id, out n);

        public int PipeOwnerAt(int tx, int ty) => Map.InBounds(tx, ty) ? pipeOwner[ty * Map.Width + tx] : -1;
        public bool PipeDoneAt(int tx, int ty) => PipeOwnerAt(tx, ty) >= 0 && pipeProgress[ty * Map.Width + tx] >= Data.Pipes.BuildTimePerTile;
        public int NetworkAt(int player, int tx, int ty) => Map.InBounds(tx, ty) ? tileNetwork[player][ty * Map.Width + tx] : 0;
        public int BuildingIdAt(int tx, int ty) => Map.InBounds(tx, ty) ? buildingAt[ty * Map.Width + tx] : 0;

        public PowerNetwork NetworkOf(SimBuilding b)
        {
            if (b == null || b.NetworkId == 0 || b.NetworkId > networks.Count) return null;
            return networks[b.NetworkId - 1];
        }

        /// <summary>The resource node whose footprint covers this tile, or null.</summary>
        /// <summary>
        /// A resource on this tile that stops building or laying lines on it. A salvage heap (scrap dropped where
        /// something died) doesn't: build or lay over it, and it can still be picked up from beside it.
        /// </summary>
        bool NodeBlocksConstruction(int tx, int ty)
        {
            var n = NodeAt(tx, ty);
            return n != null && !(n.Type.HarvestedByWorkers && !n.Type.Blocks);
        }

        public ResourceNode NodeAt(int tx, int ty)
        {
            if (nodeAt == null || !Map.InBounds(tx, ty)) return null;
            int id = nodeAt[ty * Map.Width + tx];
            return id != 0 && nodesById.TryGetValue(id, out var n) ? n : null;
        }

        void MarkNode(ResourceNode n, int id)
        {
            if (nodeAt == null) nodeAt = new int[Map.Width * Map.Height];
            for (int x = n.X; x < n.X + n.Width; x++)
                for (int y = n.Y; y < n.Y + n.Height; y++)
                    if (Map.InBounds(x, y)) nodeAt[y * Map.Width + x] = id;
        }

        /// <summary>Whether any of the player's networks could pay for this construction right now.</summary>
        public bool CanPayForConstruction(int player, ResourceCost cost)
        {
            if (cost.IsFree || Players[player].CheatFree) return true;
            foreach (var net in networks)
                if (net.Owner == player && net.Depositories.Count > 0 && net.CanAfford(cost)) return true;
            return false;
        }

        public ResourceCost PipeCost(int tiles)
        {
            var cost = new ResourceCost(Data.Resources.Count);
            for (int r = 0; r < cost.Amounts.Length; r++) cost.Amounts[r] = Data.Pipes.CostPerTile[r] * tiles;
            return cost;
        }

        /// <summary>The unfinished pipe job that includes this tile, or null.</summary>
        public PipeJob PipeJobAt(int tx, int ty)
        {
            int t = ty * Map.Width + tx;
            foreach (var j in pipeJobs) if (j.Tiles.Contains(t)) return j;
            return null;
        }

        /// <summary>Everything a player has stored, across all their networks (for the HUD).</summary>
        public int TotalStock(int player, int resource)
        {
            int total = 0;
            foreach (var net in networks) if (net.Owner == player) total += net.Stock(resource);
            return total;
        }

        // ---------- Setup ----------

        void CreateResourceNodes()
        {
            var wreck = Data.Source("wreck");
            var ruin = Data.Sources.Find(x => x.Key == "ruin");
            var deposit = Data.Source("gas_deposit");
            var sulfur = Data.Sources.Find(x => x.Key == "sulfur_site");
            var rad = Data.Sources.Find(x => x.Key == "radioactive_site");
            for (int i = 0; i < Map.Ruins.Count; i++)
            {
                var r = Map.Ruins[i];
                if (r.Kind == RuinKind.Wreck)
                    AddNode(wreck, r.X, r.Y, r.W, r.H, (r.StartField ? wreck.StartAmountFor(r.Roll) : wreck.AmountFor(r.Roll)) * (r.W * r.H > 1 ? 2 : 1), i); // a bus holds double
                else if (r.Kind == RuinKind.Building && ruin != null)
                    AddNode(ruin, r.X, r.Y, r.W, r.H, ruin.PerTile ? ruin.BaseAmount + ruin.Amount * r.W * r.H : ruin.Amount, i); // salvageable
                else if (r.Kind == RuinKind.GasDeposit) AddNode(deposit, r.X, r.Y, r.W, r.H, deposit.Amount, i);
                else if (r.Kind == RuinKind.SulfurSite && sulfur != null) AddNode(sulfur, r.X, r.Y, r.W, r.H, sulfur.Amount, i);
                else if (r.Kind == RuinKind.RadioactiveSite && rad != null) AddNode(rad, r.X, r.Y, r.W, r.H, rad.Amount, i);
            }
        }

        /// <summary>Adds a resource node. Phase 3 will call this at runtime for the scrap a destroyed unit leaves.</summary>
        public ResourceNode AddNode(SourceType type, int x, int y, int w, int h, int amount, int ruinIndex)
        {
            var node = new ResourceNode(nextEntityId++, type, x, y, w, h, amount, ruinIndex);
            nodes.Add(node);
            nodesById.Add(node.Id, node);
            MarkNode(node, node.Id);
            if (type.Blocks) Map.SetBlocked(x, y, w, h, true); // (already blocked for wrecks made with the map)
            return node;
        }

        void RemoveNode(ResourceNode node)
        {
            nodes.Remove(node);
            nodesById.Remove(node.Id);
            MarkNode(node, 0);
            if (node.Type.Blocks) Map.SetBlocked(node.X, node.Y, node.Width, node.Height, false);
            // A ruin picked clean: the ground is open (to move, see and build on).
            if (node.RuinIndex >= 0 && node.RuinIndex < Map.Ruins.Count && Map.Ruins[node.RuinIndex].Kind == RuinKind.Building)
                Map.ClearOpaque(node.X, node.Y, node.Width, node.Height);
        }

        /// <summary>A rectangle in player 0's corner layout, moved into this player's base (see MapGrid.Bases).</summary>
        void MirrorRect(int player, ref int x, ref int y, int w, int h) => Map.ToBase(player, ref x, ref y, w, h);

        void SetUpBases()
        {
            var hqType = Data.HeadquartersType;
            var windmill = Data.Building("windmill");
            var deposit = Data.Source("gas_deposit");
            var refinery = Data.Building(deposit.ExtractorKey);

            for (int p = 0; p < PlayerCount; p++)
            {
                int x = MapGrid.HeadquartersXY[0], y = MapGrid.HeadquartersXY[1];
                MirrorRect(p, ref x, ref y, hqType.Width, hqType.Height);
                var hq = CreateBuilding(p, hqType, x, y, true);
                foreach (var r in Data.Resources) hq.Store[r.Index] = r.Start;

                // Windmills: east of the depository, then west. Each joined by a one-tile pipe.
                if (Data.Start.Windmills >= 1) PrebuildPiped(p, windmill, MapGrid.WindmillXY[0], MapGrid.WindmillXY[1], new[] { 18, 14 });
                if (Data.Start.Windmills >= 2) PrebuildPiped(p, windmill, 11, 14, new[] { 13, 14 });

                // Refineries on the base's gas deposits, piped in.
                if (Data.Start.Refineries >= 1)
                    PrebuildPiped(p, refinery, MapGrid.BaseDepositAXY[0], MapGrid.BaseDepositAXY[1], new[] { 15, 18, 15, 19 });
                if (Data.Start.Refineries >= 2)
                    PrebuildPiped(p, refinery, MapGrid.BaseDepositBXY[0], MapGrid.BaseDepositBXY[1], new[] { 17, 21, 18, 21, 19, 21, 20, 21 });

                // Units south of the depository: workers in front, vehicles behind.
                var worker = Data.WorkerType;
                for (int i = 0; i < Data.Start.Scavengers; i++) SpawnAtTile(p, worker, 13 + i, 11);
                int col = 0;
                for (int i = 0; i < Data.Start.ScoutBikes; i++) SpawnAtTile(p, Data.Unit("scout_bike"), 13 + col++, 8);
                for (int i = 0; i < Data.Start.GunTrucks; i++) SpawnAtTile(p, Data.Unit("gun_truck"), 13 + col++, 8);
            }
        }

        void PrebuildPiped(int player, BuildingArchetype type, int x, int y, int[] pipeTiles)
        {
            MirrorRect(player, ref x, ref y, type.Width, type.Height);
            if (!CanPlaceBuilding(player, type, x, y, false)) return; // the starting layout sets its own spacing
            CreateBuilding(player, type, x, y, true);
            for (int i = 0; i < pipeTiles.Length; i += 2)
            {
                int tx = pipeTiles[i], ty = pipeTiles[i + 1];
                MirrorRect(player, ref tx, ref ty, 1, 1);
                LayFinishedPipe(ty * Map.Width + tx);
            }
        }

        void SpawnAtTile(int player, UnitArchetype type, int tx, int ty)
        {
            MirrorRect(player, ref tx, ref ty, 1, 1);
            SpawnUnit(player, type, Map.TileCenter(tx, ty));
        }

        // ---------- Buildings ----------

        /// <summary>Share of full health a freshly placed blueprint has; the rest comes as it's built.</summary>
        static readonly Fix SiteStartHp = Fix.Ratio(1, 10);

        SimBuilding CreateBuilding(int owner, BuildingArchetype type, int x, int y, bool complete)
        {
            var b = new SimBuilding(nextEntityId++, owner, type, x, y);
            if (type.DropOff.Count > 0) b.Store = new int[Data.Resources.Count];
            if (complete)
            {
                b.IsComplete = true;
                b.BuildProgress = type.BuildTime;
                b.Paid = true;
            }
            else if (type.BuildTime > Fix.Zero) b.Hp = type.Hp * SiteStartHp; // a blueprint: girders only, easy to knock down
            buildings.Add(b);
            buildingsById.Add(b.Id, b);
            // A gate doesn't block its owner: it's a gate on the map instead (everyone else is blocked).
            if (type.Gate) for (int i = x; i < x + type.Width; i++) for (int j = y; j < y + type.Height; j++) Map.SetGate(i, j, owner);
            else Map.SetBlocked(x, y, type.Width, type.Height, true);
            for (int i = x; i < x + type.Width; i++)
                for (int j = y; j < y + type.Height; j++)
                {
                    buildingAt[j * Map.Width + i] = b.Id;
                    if (!type.Gate && complete) LayFinishedPipe(j * Map.Width + i); // pipe under the footprint, left behind if it's destroyed
                                                                                    // (a blueprint gets it when work starts: LayFootprintPipe)
                }
            PipeVersion++;

            if (type.BuiltOn != null)
            {
                var node = SiteUnder(type, x, y);
                if (node != null) node.OccupiedBy = b.Id;
            }
            networksDirty = true;
            return b;
        }

        /// <summary>
        /// Whether a building of this type can go at (x, y): inside the map with a tile to spare, on open ground,
        /// not on pipes or resources - except extractors, which must sit exactly on a free source of their kind -
        /// and with at least one tile of gap to every other building (see HasGap).
        /// </summary>
        public bool CanPlaceBuilding(int player, BuildingArchetype type, int x, int y) => CanPlaceBuilding(player, type, x, y, true);

        bool CanPlaceBuilding(int player, BuildingArchetype type, int x, int y, bool needGap)
        {
            if (x < 1 || y < 1 || x + type.Width > Map.Width - 1 || y + type.Height > Map.Height - 1) return false;
            if (type.Requires != null && !HasFinished(player, type.Requires)) return false;

            if (type.BuiltOn != null && SiteUnder(type, x, y) == null) return false;

            for (int i = x; i < x + type.Width; i++)
            {
                for (int j = y; j < y + type.Height; j++)
                {
                    int t = j * Map.Width + i;
                    if (Map.IsBlocked(i, j) || buildingAt[t] != 0) return false;                       // (a gate isn't 'blocked')
                    if (Map.IsCut(i, j)) return false;                                                  // nothing is built on a steep road's slope
                    if (pipeOwner[t] >= 0 && !PipeFinishedAt(t)) return false;                         // finished pipe is fine to build on
                    if (wallOwner[t] >= 0 || (roadOwner[t] >= 0 && !RoadFinished(t))) return false;   // walls, or road being laid
                    if (type.BuiltOn == null && NodeBlocksConstruction(i, j)) return false;
                }
            }
            return !needGap || HasGap(type, x, y);
        }

        /// <summary>
        /// The free source a site building at (x, y) would stand on: exactly one of its kind, wholly inside the
        /// footprint (a 1x1 sulfur site can be under any tile of a lab; a 3x3 gas deposit only exactly under a
        /// refinery), and no other source under the footprint at all. Null if there isn't one.
        /// </summary>
        ResourceNode SiteUnder(BuildingArchetype type, int x, int y)
        {
            ResourceNode site = null;
            for (int i = x; i < x + type.Width; i++)
                for (int j = y; j < y + type.Height; j++)
                {
                    var n = NodeAt(i, j);
                    if (n == null || n == site) continue;
                    if (site != null || n.Type != type.BuiltOn || n.OccupiedBy != 0) return null;
                    if (n.X < x || n.Y < y || n.X + n.Width > x + type.Width || n.Y + n.Height > y + type.Height) return null;
                    site = n;
                }
            return site;
        }

        /// <summary>
        /// The ring of tiles around a footprint (corners included) has no building in it, so there's always at
        /// least a pipe's width between buildings and units can get out of any factory. Ordinary buildings also
        /// keep that tile clear of extraction spots (gas deposits, sulfur sites), so nobody walls off a spot their
        /// own refinery or upgrade needs. Pipes, wrecks and units in the ring are fine.
        /// </summary>
        bool HasGap(BuildingArchetype type, int x, int y)
        {
            if (type.Gate) return true; // gates go in walls and lines, right up against things
            for (int i = x - 1; i <= x + type.Width; i++)
                for (int j = y - 1; j <= y + type.Height; j++)
                {
                    if (i >= x && i < x + type.Width && j >= y && j < y + type.Height) continue; // the footprint itself
                    if (!Map.InBounds(i, j)) continue;
                    int other = buildingAt[j * Map.Width + i];
                    if (other != 0 && !(buildingsById.TryGetValue(other, out var ob) && ob.Type.Gate)) return false;
                    if (type.BuiltOn == null && NodeAt(i, j) is ResourceNode node && IsBuildSite(node.Type)) return false;
                }
            return true;
        }

        /// <summary>A source that some building is built on top of (gas deposit, sulfur site), as opposed to a wreck.</summary>
        bool IsBuildSite(SourceType source)
        {
            foreach (var b in Data.Buildings) if (b.BuiltOn == source) return true;
            return false;
        }

        /// <summary>Whether the player owns a finished building of this type (for requires = ...).</summary>
        public bool HasFinished(int player, BuildingArchetype type)
        {
            foreach (var b in buildings) if (b.Owner == player && b.Type == type && b.IsComplete) return true;
            return false;
        }

        void PlaceBuilding(SimCommand c)
        {
            var type = Data.BuildingById(c.Param);
            if (type == null || !type.Buildable) return;
            if (!CanPlaceBuilding(c.Player, type, c.TileX, c.TileY)) return;

            // Auto-pipe: the shortest pipe from the new building to the player's network. The pipe is paid for
            // now; the building itself only once that pipe is laid and work on it starts (see UpdateConstructor).
            // (Gates aren't part of any network: no pipe to them.)
            List<int> route = c.TileX2 == 1 && !type.Gate ? FindPipeRoute(c.Player, c.TileX, c.TileY, type.Width, type.Height) : null;
            var site = new FixVec2(MapGrid.TileSize * c.TileX, MapGrid.TileSize * c.TileY);
            if (route != null && route.Count > 0 && !PayForConstruction(c.Player, PipeCost(route.Count), site)) return;

            var b = CreateBuilding(c.Player, type, c.TileX, c.TileY, false);
            PipeJob job = route != null && route.Count > 0 ? CreatePipeJob(c.Player, route) : null;
            if (job != null) b.PipeJobId = job.Id;

            // Debug instant build: the pipe and the building are finished on the spot (still paid for, unless free).
            if (Players[c.Player].CheatInstantBuild)
            {
                if (job != null) { FinishJobNow(job); b.PipeJobId = 0; }
                if (Players[c.Player].CheatFree || PayForConstruction(c.Player, b.Type.Cost, b.Center))
                {
                    b.Paid = true;
                    LayFootprintPipe(b);
                    b.BuildProgress = b.Type.BuildTime;
                    b.IsComplete = true;
                    Players[c.Player].BuildingsCompleted++;
                    networksDirty = true;
                    return;
                }
            }

            // Workers lay the pipe first (so the building is connected the moment it's finished), then build it.
            foreach (var u in OwnedUnits(c))
            {
                if (!u.IsWorker) continue;
                bool queued = c.Queued;
                if (job != null)
                {
                    GiveOrder(u, new UnitOrder { Type = OrderType.Construct, TargetId = job.Id }, queued);
                    queued = true;
                }
                GiveOrder(u, new UnitOrder { Type = OrderType.Construct, TargetId = b.Id }, queued);
            }
        }

        /// <summary>
        /// The shortest pipe (fewest tiles, 4-way, around ruins, resources and other players' pipes) from a
        /// building footprint to anything of the player's that is or will be on a network with a depository:
        /// a finished building in such a network, a building under construction, or a pipe (laid or ordered).
        /// Returns an empty list if the footprint already touches one, or null if nothing is in reach.
        /// The route runs from the building outward, in a fixed search order so every machine finds the same one.
        /// </summary>
        public List<int> FindPipeRoute(int player, int x, int y, int w, int h, int maxLength = 60)
        {
            // Read-only: the interface calls this every time the placement ghost moves. (Networks are always
            // up to date between ticks, since UpdateBuildings rebuilds them at the end of each one.)
            int width = Map.Width;
            var parent = new Dictionary<int, int>();
            var depth = new Dictionary<int, int>();
            var queue = new Queue<int>();

            // Start from every tile along the footprint's edges (not corners: pipes connect 4-way).
            var edges = new List<int>();
            for (int i = x; i < x + w; i++)
            {
                if (Map.InBounds(i, y - 1)) edges.Add((y - 1) * width + i);
                if (Map.InBounds(i, y + h)) edges.Add((y + h) * width + i);
            }
            for (int j = y; j < y + h; j++)
            {
                if (Map.InBounds(x - 1, j)) edges.Add(j * width + x - 1);
                if (Map.InBounds(x + w, j)) edges.Add(j * width + x + w);
            }
            foreach (int t in edges)
                if (IsPipeTarget(player, t)) return new List<int>(); // already touching the network
            foreach (int t in edges)
            {
                if (!CanLayPipe(t) || parent.ContainsKey(t)) continue;
                parent[t] = -1;
                depth[t] = 1;
                queue.Enqueue(t);
            }

            while (queue.Count > 0)
            {
                int t = queue.Dequeue();
                if (depth[t] >= maxLength) continue;
                int cx = t % width, cy = t / width;
                for (int d = 0; d < 4; d++)
                {
                    int nx = cx + FlowField.DX[d], ny = cy + FlowField.DY[d];
                    if (!Map.InBounds(nx, ny)) continue;
                    if (nx >= x && nx < x + w && ny >= y && ny < y + h) continue; // the building itself
                    int n = ny * width + nx;
                    if (IsPipeTarget(player, n))
                    {
                        var route = new List<int>();
                        for (int step = t; step != -1; step = parent[step]) route.Add(step);
                        route.Reverse();
                        return route;
                    }
                    if (parent.ContainsKey(n) || !CanLayPipe(n)) continue;
                    parent[n] = t;
                    depth[n] = depth[t] + 1;
                    queue.Enqueue(n);
                }
            }
            return null;
        }

        bool CanLayPipe(int t)
        {
            int tx = t % Map.Width, ty = t / Map.Width;
            return !Map.IsBlocked(tx, ty) && pipeOwner[t] < 0 && wallOwner[t] < 0 && (nodeAt == null || !NodeBlocksConstruction(tx, ty));
        }

        bool IsPipeTarget(int player, int t)
        {
            if (t < 0 || t >= pipeOwner.Length) return false;
            if (pipeOwner[t] == player) return true; // your own pipe still being laid
            int bid = buildingAt[t];
            if (bid == 0 && PipeFinishedAt(t))
            {
                // A finished pipe counts if it's part of one of your networks with a depository.
                int id = tileNetwork[player][t];
                return id > 0 && id <= networks.Count && networks[id - 1].Depositories.Count > 0;
            }
            if (bid == 0 || !buildingsById.TryGetValue(bid, out var b) || b.Owner != player) return false;
            if (!b.IsComplete) return true;
            var net = NetworkOf(b);
            return net != null && net.Depositories.Count > 0;
        }

        PipeJob CreatePipeJob(int player, List<int> tiles)
        {
            var job = new PipeJob(nextEntityId++, player);
            foreach (int t in tiles)
            {
                if (pipeOwner[t] == player || buildingAt[t] != 0 || PipeFinishedAt(t)) continue;
                pipeOwner[t] = player;
                pipeProgress[t] = Fix.Zero;
                job.Tiles.Add(t);
            }
            pipeJobs.Add(job);
            PipeVersion++;
            return job;
        }

        /// <summary>Pays from the player's network whose depository is nearest the site and can afford it.</summary>
        bool PayForConstruction(int player, ResourceCost cost, FixVec2 site)
        {
            if (cost.IsFree) return true; // free things (pipes, by default) need no network to pay from
            if (Players[player].CheatFree) return true; // debug: everything free
            PowerNetwork best = null;
            Fix bestDistance = Fix.MaxValue;
            foreach (var net in networks)
            {
                if (net.Owner != player || net.Depositories.Count == 0 || !net.CanAfford(cost)) continue;
                foreach (var d in net.Depositories)
                {
                    Fix dist = FixVec2.SqrDistance(d.Center, site);
                    if (dist < bestDistance) { bestDistance = dist; best = net; }
                }
            }
            if (best == null) return false;
            best.Pay(cost);
            for (int r = 0; r < cost.Amounts.Length; r++) Players[player].Spent[r] += cost[r];
            return true;
        }

        /// <summary>
        /// Adds a unit to a building's queue. Nothing is paid yet: each unit is paid for when it reaches the
        /// front of the queue and starts production (see StartQueuedUnit), so you can queue more than you can
        /// afford right now and the building waits until the money is there.
        /// </summary>
        void Train(SimCommand c)
        {
            if (!buildingsById.TryGetValue(c.TargetId, out var b) || b.Owner != c.Player || !b.IsComplete) return;
            var type = Data.UnitById(c.Param);
            if (type == null || !b.Type.Trains.Contains(type) || b.Queue.Count >= MaxQueue) return;
            if (type.Requires != null && !HasFinished(c.Player, type.Requires)) return; // e.g. Mechanics need a Mechanic depot
            b.Queue.Add(type);
        }

        /// <summary>Drops the last unit in the queue. Only the one in production was paid for, so only it is refunded.</summary>
        void CancelTrain(SimCommand c)
        {
            if (!buildingsById.TryGetValue(c.TargetId, out var b) || b.Owner != c.Player || b.Queue.Count == 0) return;
            int slot = c.Param > 0 ? c.Param - 1 : b.Queue.Count - 1;
            if (slot >= b.Queue.Count) return;
            var type = b.Queue[slot];
            b.Queue.RemoveAt(slot);
            if (slot > 0 || !b.HeadPaid) return;

            b.HeadPaid = false;
            b.TrainProgress = Fix.Zero;
            var net = NetworkOf(b);
            if (net != null && net.Depositories.Count > 0)
            {
                net.Refund(type.Cost);
                for (int r = 0; r < type.Cost.Amounts.Length; r++) Players[c.Player].Spent[r] -= type.Cost[r];
            }
        }

        /// <summary>Pays for the unit at the front of the queue if its network can afford it. True once it's paid.</summary>
        bool StartQueuedUnit(SimBuilding b)
        {
            if (b.HeadPaid) return true;
            var type = b.Queue[0];
            var net = NetworkOf(b);
            if (Players[b.Owner].CheatFree) { b.HeadPaid = true; return true; } // debug: everything free
            if (net == null || net.Depositories.Count == 0 || !net.CanAfford(type.Cost)) return false;
            net.Pay(type.Cost);
            for (int r = 0; r < type.Cost.Amounts.Length; r++) Players[b.Owner].Spent[r] += type.Cost[r];
            b.HeadPaid = true;
            return true;
        }

        // ---------- Research ----------

        /// <summary>Finished research, by player (HUD, rules).</summary>
        public bool HasResearched(int player, ResearchType r) => r != null && player >= 0 && player < PlayerCount && Players[player].Researched[r.Index];

        /// <summary>Whether any finished research of this player's lets roads climb hills.</summary>
        public bool CanBuildSteepRoads(int player)
        {
            if (player < 0 || player >= PlayerCount) return false;
            foreach (var r in Data.Research) if (r.SteepRoads && Players[player].Researched[r.Index]) return true;
            return false;
        }

        /// <summary>Where this player is researching something right now, or null.</summary>
        public SimBuilding ResearchingAt(int player, ResearchType r)
        {
            foreach (var b in buildings) if (b.Owner == player && b.Researching == r) return b;
            return null;
        }

        public struct ResearchEvent { public int Tick, Player, Research; }

        /// <summary>Research finished lately (for the HUD's note and sound).</summary>
        public readonly List<ResearchEvent> RecentResearch = new List<ResearchEvent>();

        /// <summary>
        /// Starts a research at a building that offers it (paid up front from its network), or cancels the one under
        /// way there (Param 0, refunded). One at a time per building; each research once per player.
        /// </summary>
        void Research(SimCommand c)
        {
            if (!buildingsById.TryGetValue(c.TargetId, out var b) || b.Owner != c.Player || !b.IsComplete) return;
            var net = NetworkOf(b);
            if (c.Param == 0)
            {
                if (b.Researching == null) return;
                if (!Players[c.Player].CheatFree && net != null && net.Depositories.Count > 0)
                {
                    net.Refund(b.Researching.Cost);
                    for (int r = 0; r < b.Researching.Cost.Amounts.Length; r++) Players[c.Player].Spent[r] -= b.Researching.Cost[r];
                }
                b.Researching = null;
                b.ResearchProgress = Fix.Zero;
                return;
            }
            int index = c.Param - 1;
            if (index < 0 || index >= Data.Research.Count || b.Researching != null) return;
            var research = Data.Research[index];
            if (!b.Type.Researches.Contains(research) || Players[c.Player].Researched[index] || ResearchingAt(c.Player, research) != null) return;
            if (!Players[c.Player].CheatFree)
            {
                if (net == null || net.Depositories.Count == 0 || !net.CanAfford(research.Cost)) return;
                net.Pay(research.Cost);
                for (int r = 0; r < research.Cost.Amounts.Length; r++) Players[c.Player].Spent[r] += research.Cost[r];
            }
            b.Researching = research;
            b.ResearchProgress = Fix.Zero;
        }

        /// <summary>
        /// What the player still owes: queued units that haven't started, and building sites that haven't been
        /// paid for yet (for the HUD's "after the queue" preview).
        /// </summary>
        public int QueuedCost(int player, int resource)
        {
            int total = 0;
            foreach (var b in buildings)
            {
                if (b.Owner != player) continue;
                if (!b.Paid) total += b.Type.Cost[resource];
                for (int i = b.HeadPaid ? 1 : 0; i < b.Queue.Count; i++) total += b.Queue[i].Cost[resource];
            }
            return total;
        }

        void SetRally(SimCommand c)
        {
            foreach (int id in c.UnitIds)
            {
                if (!buildingsById.TryGetValue(id, out var b) || b.Owner != c.Player) continue;
                b.HasRally = true;
                b.Rally = c.Target;
                b.RallyNodeId = c.TargetId;
            }
        }

        void UpdateBuildings()
        {
            if (networksDirty) RebuildNetworks();

            foreach (var b in buildings)
            {
                if (!b.IsComplete) continue;
                Fix power = PowerFraction(b);
                bool instant = Players[b.Owner].CheatInstantBuild; // debug: units pop out at once, power or not
                if (power == Fix.Zero && !instant) continue;

                if (b.Queue.Count > 0 && StartQueuedUnit(b))
                {
                    b.TrainProgress += instant ? b.Queue[0].TrainTime : TickDuration * power;
                    if (b.TrainProgress >= b.Queue[0].TrainTime)
                    {
                        var type = b.Queue[0];
                        b.Queue.RemoveAt(0);
                        b.TrainProgress = Fix.Zero;
                        b.HeadPaid = false;
                        SpawnTrained(b, type);
                    }
                }

                if (b.Researching != null)
                {
                    b.ResearchProgress += instant ? b.Researching.Time : TickDuration * power;
                    if (b.ResearchProgress >= b.Researching.Time)
                    {
                        Players[b.Owner].Researched[b.Researching.Index] = true;
                        RecentResearch.Add(new ResearchEvent { Tick = Tick, Player = b.Owner, Research = b.Researching.Index });
                        b.Researching = null;
                        b.ResearchProgress = Fix.Zero;
                    }
                }

                if (b.Type.Produces != null)
                {
                    var net = NetworkOf(b);
                    var depot = net != null ? FirstDepositoryFor(net, b.Type.Produces) : null;
                    if (depot == null) continue; // not piped to a depository: the refinery idles
                    b.ProductionCarry += b.Type.ProductionRate * TickDuration * power;
                    int whole = b.ProductionCarry.FloorToInt();
                    if (whole > 0)
                    {
                        b.ProductionCarry -= Fix.FromInt(whole);
                        depot.Store[b.Type.Produces.Index] += whole;
                        Players[b.Owner].Gathered[b.Type.Produces.Index] += whole;
                    }
                }
            }
        }

        static SimBuilding FirstDepositoryFor(PowerNetwork net, ResourceType r)
        {
            foreach (var d in net.Depositories) if (d.Type.AcceptsDropOff(r)) return d;
            return null;
        }

        /// <summary>How fast this building works: 1 if it needs no power, otherwise its network's power ratio.</summary>
        public Fix PowerFraction(SimBuilding b)
        {
            if (!b.IsComplete) return Fix.Zero;
            if (b.Type.PowerDemand <= 0) return Fix.One;
            var net = NetworkOf(b);
            return net != null ? net.PowerRatio : Fix.Zero;
        }

        void SpawnTrained(SimBuilding b, UnitArchetype type)
        {
            // Out of the side facing the rally point (south by default), on the nearest open tile.
            int tx = b.X + b.Width / 2, ty = b.Y - 1;
            if (b.HasRally)
            {
                Map.WorldToTile(b.Rally, out int rx, out int ry);
                int cx = b.X + b.Width / 2, cy = b.Y + b.Height / 2;
                int dx = rx - cx, dy = ry - cy;
                if ((dx < 0 ? -dx : dx) >= (dy < 0 ? -dy : dy)) { tx = dx >= 0 ? b.X + b.Width : b.X - 1; ty = cy; }
                else { tx = cx; ty = dy >= 0 ? b.Y + b.Height : b.Y - 1; }
            }
            if (!Pathfinder.NearestWalkable(tx, ty, out int sx, out int sy, b.Owner)) return;

            var unit = SpawnUnit(b.Owner, type, Map.TileCenter(sx, sy));
            unit.TrainedAt = b.Id;
            Players[b.Owner].UnitsTrained++;
            var home = NetworkOf(b);
            if (home != null) TakeUpgrades(unit, home); // new units roll out with every upgrade on the network
            if (!b.HasRally) return;

            if (b.RallyNodeId != 0 && unit.IsWorker && nodesById.TryGetValue(b.RallyNodeId, out var node) && unit.Type.CanHarvest(node.Type))
                GiveOrder(unit, new UnitOrder { Type = OrderType.Gather, TargetId = node.Id, Target = node.Center }, false);
            else
                IssueGroupOrder(new List<SimUnit> { unit }, b.Rally, OrderType.Move, false);
        }

        // ---------- Pipes ----------

        /// <summary>
        /// The tiles of an L-shaped pipe from (x1,y1) to (x2,y2): along x first, then y (or the other way round).
        /// </summary>
        public static List<int> PipePath(MapGrid map, int x1, int y1, int x2, int y2, bool verticalFirst)
        {
            var tiles = new List<int>();
            int x = x1, y = y1;
            tiles.Add(y * map.Width + x);
            if (verticalFirst)
            {
                while (y != y2) { y += y2 > y ? 1 : -1; tiles.Add(y * map.Width + x); }
                while (x != x2) { x += x2 > x ? 1 : -1; tiles.Add(y * map.Width + x); }
            }
            else
            {
                while (x != x2) { x += x2 > x ? 1 : -1; tiles.Add(y * map.Width + x); }
                while (y != y2) { y += y2 > y ? 1 : -1; tiles.Add(y * map.Width + x); }
            }
            return tiles;
        }

        /// <summary>
        /// The tiles of a line that may run diagonally: straight along the longer axis first, then diagonally (each
        /// step one tile in x and y) to the end - or, with diagonalFirst, the diagonal leg first. A line drawn at 45
        /// degrees is all diagonal; one along an axis is all straight. Corner-to-corner steps are joined (LinkDiagonals).
        /// </summary>
        public static List<int> DiagonalPath(MapGrid map, int x1, int y1, int x2, int y2, bool diagonalFirst)
        {
            var tiles = new List<int>();
            int x = x1, y = y1;
            tiles.Add(y * map.Width + x);
            int sx = x2 > x1 ? 1 : x2 < x1 ? -1 : 0, sy = y2 > y1 ? 1 : y2 < y1 ? -1 : 0;
            int ax = x2 > x1 ? x2 - x1 : x1 - x2, ay = y2 > y1 ? y2 - y1 : y1 - y2;
            int diag = ax < ay ? ax : ay, straight = (ax > ay ? ax : ay) - diag;
            bool alongX = ax > ay;
            for (int leg = 0; leg < 2; leg++)
            {
                bool diagonalLeg = (leg == 0) == diagonalFirst;
                int n = diagonalLeg ? diag : straight;
                for (int i = 0; i < n; i++)
                {
                    if (diagonalLeg) { x += sx; y += sy; }
                    else if (alongX) x += sx;
                    else y += sy;
                    tiles.Add(y * map.Width + x);
                }
            }
            return tiles;
        }

        /// <summary>Whether a pipe being laid by this player may pass through tile t (same rules as CheckPipe).</summary>
        bool PipeMayPass(int player, int t)
        {
            if (pipeOwner[t] == player || PipeFinishedAt(t)) return true;   // runs along any finished pipe, or our own ordered one
            int bid = buildingAt[t];
            if (bid != 0) return buildingsById.TryGetValue(bid, out var b) && b.Owner == player;
            int tx = t % Map.Width, ty = t / Map.Width;
            return pipeOwner[t] < 0 && wallOwner[t] < 0 && !Map.IsBlocked(tx, ty) && !NodeBlocksConstruction(tx, ty);
        }

        /// <summary>
        /// The pipe from (x1,y1) to (x2,y2) for the pipe tool: the straight-then-45-degree line when nothing's in the way,
        /// otherwise the shortest way round whatever is (8 directions, never squeezing between two blocked corners,
        /// with a small cost per turn so it runs in straight stretches). Integer costs and a fixed tie-break, so every
        /// machine finds the same route. Null if there's no way within 200 tiles.
        /// </summary>
        public List<int> RoutePipe(int player, int x1, int y1, int x2, int y2)
        {
            if (!Map.InBounds(x1, y1) || !Map.InBounds(x2, y2)) return null;
            int w = Map.Width, h = Map.Height, start = y1 * w + x1, goal = y2 * w + x2;
            if (!PipeMayPass(player, start) || !PipeMayPass(player, goal)) return null;
            var straight = DiagonalPath(Map, x1, y1, x2, y2, false);
            bool clear = straight.Count <= 200;
            for (int i = 0; i < straight.Count && clear; i++) if (!PipeMayPass(player, straight[i])) clear = false;
            if (clear) return straight;

            const int Straight = 10, Diagonal = 14, Turn = 3, NoDir = 8, MaxExpanded = 120000;
            int states = w * h * 9;
            var g = new int[states];
            var from = new int[states];
            for (int i = 0; i < states; i++) g[i] = int.MaxValue;
            var heap = new List<long>();
            System.Func<int, int> heuristic = t =>
            {
                int dx = t % w - x2, dy = t / w - y2;
                if (dx < 0) dx = -dx; if (dy < 0) dy = -dy;
                return dx > dy ? Diagonal * dy + Straight * (dx - dy) : Diagonal * dx + Straight * (dy - dx);
            };
            System.Action<long> push = key =>
            {
                heap.Add(key);
                for (int i = heap.Count - 1; i > 0;) { int p = (i - 1) / 2; if (heap[p] <= heap[i]) break; long tmp = heap[p]; heap[p] = heap[i]; heap[i] = tmp; i = p; }
            };
            System.Func<long> pop = () =>
            {
                long top = heap[0]; int last = heap.Count - 1;
                heap[0] = heap[last]; heap.RemoveAt(last);
                for (int i = 0; ;)
                {
                    int l = i * 2 + 1, r = l + 1, m = i;
                    if (l < heap.Count && heap[l] < heap[m]) m = l;
                    if (r < heap.Count && heap[r] < heap[m]) m = r;
                    if (m == i) break;
                    long tmp = heap[m]; heap[m] = heap[i]; heap[i] = tmp; i = m;
                }
                return top;
            };
            int s0 = start * 9 + NoDir;
            g[s0] = 0; from[s0] = -1;
            push(((long)heuristic(start) << 32) | (uint)s0);
            int found = -1, expanded = 0;
            while (heap.Count > 0 && expanded < MaxExpanded)
            {
                long key = pop();
                int state = (int)(key & 0xffffffff), t = state / 9, dir = state % 9;
                int f = (int)(key >> 32);
                if (f - heuristic(t) > g[state]) continue;   // stale entry
                expanded++;
                if (t == goal) { found = state; break; }
                int x = t % w, y = t / w;
                for (int d = 0; d < 8; d++)
                {
                    int nx = x + FlowField.DX[d], ny = y + FlowField.DY[d];
                    if (!Map.InBounds(nx, ny)) continue;
                    int n = ny * w + nx;
                    if (!PipeMayPass(player, n)) continue;
                    if (d >= 4 && (!PipeMayPass(player, y * w + nx) || !PipeMayPass(player, ny * w + x))) continue; // no corner squeezing
                    int cost = g[state] + (d < 4 ? Straight : Diagonal) + (dir != NoDir && dir != d ? Turn : 0);
                    int ns = n * 9 + d;
                    if (cost >= g[ns]) continue;
                    g[ns] = cost; from[ns] = state;
                    push(((long)(cost + heuristic(n)) << 32) | (uint)ns);
                }
            }
            if (found < 0) return null;
            var path = new List<int>();
            for (int st = found; st >= 0; st = from[st]) path.Add(st / 9);
            path.Reverse();
            return path.Count <= 200 ? path : null;
        }

        /// <summary>The line a pipe / road / wall command lays: L-shaped (Param bit 0 = vertical leg first), or with
        /// Param bit 3 set, the diagonal kind (bit 0 = diagonal leg first).</summary>
        public static List<int> LinePath(MapGrid map, int x1, int y1, int x2, int y2, int param) =>
            (param & 8) != 0 ? DiagonalPath(map, x1, y1, x2, y2, (param & 1) == 1) : PipePath(map, x1, y1, x2, y2, (param & 1) == 1);

        /// <summary>
        /// Checks a pipe route: how many new tiles it needs, and whether it's allowed. Tiles that are already
        /// your pipe or your building are skipped (the pipe runs through them); anything else blocked stops it.
        /// </summary>
        public bool CheckPipe(int player, List<int> path, out int newTiles)
        {
            newTiles = 0;
            if (path.Count > 200) return false;
            foreach (int t in path)
            {
                int tx = t % Map.Width, ty = t / Map.Width;
                if (!Map.InBounds(tx, ty)) return false;
                if (pipeOwner[t] == player || PipeFinishedAt(t)) continue; // runs along any finished pipe
                int bid = buildingAt[t];
                if (bid != 0 && buildingsById.TryGetValue(bid, out var b) && b.Owner == player) continue;
                if (pipeOwner[t] >= 0 || wallOwner[t] >= 0 || Map.IsBlocked(tx, ty) || NodeBlocksConstruction(tx, ty)) return false;
                newTiles++;
            }
            return newTiles > 0;
        }

        void PlacePipe(SimCommand c)
        {
            if (!Map.InBounds(c.TileX, c.TileY) || !Map.InBounds(c.TileX2, c.TileY2)) return;
            // Param: bit 0 = vertical leg first; bits 1-2 = what to lay (0 pipe, 1 road, 2 wall).
            var kind = (LineKind)((c.Param >> 1) & 3);
            if (kind > LineKind.Wall) return;
            // Param bit 4: a pipe routed round obstacles (the pipe tool), worked out here the same way on every machine.
            var path = (c.Param & 16) != 0 && kind == LineKind.Pipe ? RoutePipe(c.Player, c.TileX, c.TileY, c.TileX2, c.TileY2)
                                                                     : LinePath(Map, c.TileX, c.TileY, c.TileX2, c.TileY2, c.Param);
            if (path == null) return;
            if (kind == LineKind.Wall && path.Count <= 200) path = TrimWallPath(c.Player, path); // build what can be built
            if (!CheckLine(kind, c.Player, path, out int newTiles)) return;

            var cost = LineCost(kind, newTiles);
            var site = new FixVec2(MapGrid.TileSize * c.TileX, MapGrid.TileSize * c.TileY);
            if (!PayForConstruction(c.Player, cost, site)) return;

            var job = CreateLineJob(kind, c.Player, path);
            LinkDiagonals(kind, path);   // corner-to-corner steps join up (a diagonal line)

            // Debug instant build: every tile done now (walls still take their scrap from the network unless free).
            if (Players[c.Player].CheatInstantBuild)
            {
                var wallScrap = new ResourceCost(Data.Resources.Count);
                if (kind == LineKind.Wall && !Players[c.Player].CheatFree)
                    wallScrap.Amounts[Data.Resource("scrap").Index] = WallTileCost * job.Tiles.Count;
                if (PayForConstruction(c.Player, wallScrap, site)) { FinishJobNow(job); return; }
            }

            foreach (var u in OwnedUnits(c))
                if (u.IsWorker) GiveOrder(u, new UnitOrder { Type = OrderType.Construct, TargetId = job.Id }, c.Queued);
        }

        /// <summary>Debug instant build: finishes every tile of a pipe, road or wall job at once.</summary>
        void FinishJobNow(PipeJob job)
        {
            var progress = ProgressArray(job.Kind);
            foreach (int t in job.Tiles)
            {
                progress[t] = BuildTimeOf(job.Kind);
                FinishLineTile(job.Kind, t);
            }
            job.Tiles.Clear();
            pipeJobs.Remove(job);
            networksDirty = true;
            PipeVersion++;
        }

        /// <summary>The unfinished pipe job with this id, or null (for the HUD).</summary>
        public PipeJob FindPipeJobById(int id) => FindPipeJob(id);

        PipeJob FindPipeJob(int id)
        {
            foreach (var j in pipeJobs) if (j.Id == id) return j;
            return null;
        }

        // ---------- Networks ----------

        /// <summary>A tile carries this player's network: their own finished building, or a finished pipe not under
        /// anyone else's building (a building only carries its owner's network, so nobody routes through yours).</summary>
        bool Conducts(int t, int owner)
        {
            int bid = buildingAt[t];
            if (bid != 0) return buildingsById.TryGetValue(bid, out var b) && b.Owner == owner && b.IsComplete && !b.Type.Gate; // gates aren't on networks
            return PipeFinishedAt(t);
        }

        /// <summary>
        /// Flood-fills finished pipes and finished buildings (4-way, same owner) into networks, in tile order so
        /// network ids come out the same everywhere. Cheap: only runs when something is finished or removed.
        /// </summary>
        void RebuildNetworks()
        {
            networksDirty = false;
            NetworkVersion++;
            networks.Clear();
            for (int p = 0; p < PlayerCount; p++)
                for (int i = 0; i < tileNetwork[p].Length; i++) tileNetwork[p][i] = 0;
            foreach (var b in buildings) b.NetworkId = 0;

            var queue = new Queue<int>();
            int w = Map.Width;
            foreach (var start in buildings)
            {
                if (!start.IsComplete || start.NetworkId != 0 || start.Type.Gate) continue;
                var net = new PowerNetwork(networks.Count + 1, start.Owner);
                networks.Add(net);

                int seed = start.Y * w + start.X;
                var mark = tileNetwork[net.Owner];
                mark[seed] = net.Id;
                queue.Enqueue(seed);
                while (queue.Count > 0)
                {
                    int t = queue.Dequeue();
                    int bid = buildingAt[t];
                    if (bid != 0 && buildingsById.TryGetValue(bid, out var b) && b.NetworkId == 0)
                    {
                        b.NetworkId = net.Id;
                        net.Buildings.Add(b);
                    }
                    int x = t % w, y = t / w;
                    for (int d = 0; d < 8; d++)
                    {
                        // Edges always; corners only along a pipe laid diagonally, between two finished pipe tiles.
                        if (d >= 4 && ((pipeDiag[t] & (1 << (d - 4))) == 0 || !PipeFinishedAt(t))) continue;
                        int nx = x + FlowField.DX[d], ny = y + FlowField.DY[d];
                        if (!Map.InBounds(nx, ny)) continue;
                        int n = ny * w + nx;
                        if (mark[n] != 0 || !Conducts(n, net.Owner)) continue;
                        mark[n] = net.Id;
                        queue.Enqueue(n);
                    }
                }

                net.Buildings.Sort((p, q) => p.Id.CompareTo(q.Id));
                foreach (var b in net.Buildings)
                {
                    net.Supply += b.Type.PowerSupply;
                    net.Demand += b.Type.PowerDemand;
                    if (b.Store != null) net.Depositories.Add(b);
                    if (b.IsComplete)
                        foreach (var up in b.Type.Grants)
                        {
                            if (net.OwnUpgradeLevels == null) net.OwnUpgradeLevels = new int[Data.Upgrades.Count];
                            if (up.Stackable || net.OwnUpgradeLevels[up.Index] == 0) net.OwnUpgradeLevels[up.Index]++;
                        }
                }
            }
            LinkAlliedNetworks();
        }

        // ---------- Allies ----------

        /// <summary>
        /// Teammates' networks link where they share pipe (pipes carry for anyone). Linked networks, directly or
        /// through a chain, share upgrades: each gets the sum of the group's stackable levels and any non-stacking
        /// upgrade anyone in the group has. Resources stay in each player's own stores (see SendResources).
        /// </summary>
        void LinkAlliedNetworks()
        {
            int n = networks.Count;
            var parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;
            System.Func<int, int> find = null;
            find = i => { while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; } return i; };

            bool anyLink = false;
            if (n > 1 && HasAnyTeams())
            {
                // Pipes are neutral: a pipe run touching two players' buildings is part of both their networks. Two
                // teammates' networks that reach the same tile are linked.
                int size = Map.Width * Map.Height;
                var here = new int[PlayerCount];
                for (int t = 0; t < size; t++)
                {
                    int count = 0;
                    for (int p = 0; p < PlayerCount; p++)
                    {
                        int id = tileNetwork[p][t];
                        if (id == 0) continue;
                        for (int k = 0; k < count; k++)
                        {
                            int other = here[k];
                            if (!AreAllies(networks[other - 1].Owner, p)) continue;
                            int ra = find(id - 1), rb = find(other - 1);
                            if (ra != rb) { if (ra < rb) parent[rb] = ra; else parent[ra] = rb; anyLink = true; }
                        }
                        here[count++] = id;
                    }
                }
            }

            foreach (var net in networks)
            {
                net.Allies.Clear();
                net.UpgradeLevels = net.OwnUpgradeLevels == null ? null : (int[])net.OwnUpgradeLevels.Clone();
            }
            if (!anyLink) return;

            for (int i = 0; i < n; i++)
            {
                var net = networks[i];
                int root = find(i);
                for (int j = 0; j < n; j++)
                {
                    if (j == i || find(j) != root) continue;
                    var other = networks[j];
                    net.Allies.Add(other);
                    if (other.OwnUpgradeLevels == null) continue;
                    if (net.UpgradeLevels == null) net.UpgradeLevels = new int[Data.Upgrades.Count];
                    foreach (var up in Data.Upgrades)
                    {
                        int theirs = other.OwnUpgradeLevels[up.Index];
                        if (up.Stackable) net.UpgradeLevels[up.Index] += theirs;
                        else if (theirs > net.UpgradeLevels[up.Index]) net.UpgradeLevels[up.Index] = theirs;
                    }
                }
            }
        }

        bool HasAnyTeams()
        {
            for (int a = 0; a < PlayerCount; a++)
                for (int b = a + 1; b < PlayerCount; b++)
                    if (AreAllies(a, b)) return true;
            return false;
        }

        /// <summary>The networks of a teammate's that this network is piped to (empty if none).</summary>
        public IEnumerable<PowerNetwork> LinkedNetworksOf(PowerNetwork net, int player)
        {
            foreach (var other in net.Allies) if (other.Owner == player) yield return other;
        }

        /// <summary>
        /// Moves resources from the sender's network (the one holding TargetId) into the teammate's first network (by id)
        /// that is piped to it and has a depository. Sends what's there if the sender has less than asked.
        /// </summary>
        void SendResources(SimCommand c)
        {
            if (c.TileX < 0 || c.TileX >= PlayerCount || c.TileX == c.Player || !AreAllies(c.Player, c.TileX)) return;
            if (c.Param < 0 || c.Param >= Data.Resources.Count || c.TileY <= 0) return;
            if (!buildingsById.TryGetValue(c.TargetId, out var b) || b.Owner != c.Player) return;
            if (networksDirty) RebuildNetworks();
            var from = NetworkOf(b);
            if (from == null || from.Depositories.Count == 0) return;
            PowerNetwork to = null;
            foreach (var other in LinkedNetworksOf(from, c.TileX)) if (other.Depositories.Count > 0) { to = other; break; }
            if (to == null) return;

            int left = c.TileY < from.Stock(c.Param) ? c.TileY : from.Stock(c.Param);
            int sent = left;
            foreach (var d in from.Depositories)
            {
                if (left <= 0) break;
                int take = d.Store[c.Param] < left ? d.Store[c.Param] : left;
                d.Store[c.Param] -= take;
                left -= take;
            }
            to.Depositories[0].Store[c.Param] += sent;
            if (sent > 0) RecentTransfers.Add(new TransferEvent { Tick = Tick, From = c.Player, To = c.TileX, Resource = c.Param, Amount = sent });
        }

        /// <summary>Resources sent between teammates lately (for the HUD's "received" notes).</summary>
        public readonly List<TransferEvent> RecentTransfers = new List<TransferEvent>();
        public struct TransferEvent { public int Tick, From, To, Resource, Amount; }

        // ---------- Upgrades ----------

        const int UpgradeHandOutTicks = 10;

        /// <summary>
        /// Units built before an upgrade existed pick it up at a Command HQ (a depository that trains workers) or a
        /// Repair Bay whose network has it: anything of the owner's near one gets every upgrade on that network.
        /// Checked every half second. Once received, an upgrade stays with the unit.
        /// </summary>
        void HandOutUpgrades()
        {
            if (Tick % UpgradeHandOutTicks != 0 || Data.Upgrades.Count == 0) return;
            foreach (var b in buildings)
            {
                if (!b.IsComplete || !b.IsAlive) continue;
                bool repair = b.Type.HealRate > Fix.Zero;
                bool hq = b.Store != null && IsHeadquarters(b.Type);
                if (!repair && !hq) continue;
                var net = NetworkOf(b);
                if (net == null || net.UpgradeLevels == null) continue;
                Fix reach = repair ? b.Type.HealRange : MapGrid.TileSize * Fix.FromInt(b.Width > b.Height ? b.Width : b.Height) / Fix.FromInt(2) + Fix.FromInt(8);
                Fix reach2 = reach * reach;
                foreach (var u in units)
                {
                    if (u.Owner != b.Owner || !u.IsAlive) continue;
                    if (FixVec2.SqrDistance(u.Position, b.Center) > reach2) continue;
                    gainedNames.Clear();
                    if (TakeUpgrades(u, net, gainedNames))
                        RecentUpgrades.Add(new UpgradeEvent { Tick = Tick, UnitId = u.Id, SourceId = b.Id, Gained = string.Join(", ", gainedNames) });
                }
            }
        }

        readonly List<string> gainedNames = new List<string>();

        /// <summary>Raises the unit's upgrade levels to the network's. True if anything went up. names (optional) gets
        /// the names of the gained upgrades that actually do something for this unit (looks only).</summary>
        bool TakeUpgrades(SimUnit u, PowerNetwork net, List<string> names = null)
        {
            if (net.UpgradeLevels == null) return false;
            bool gained = false;
            for (int i = 0; i < net.UpgradeLevels.Length; i++)
            {
                int have = u.UpgradeLevels != null ? u.UpgradeLevels[i] : 0;
                if (net.UpgradeLevels[i] <= have) continue;
                if (u.UpgradeLevels == null) u.UpgradeLevels = new int[Data.Upgrades.Count];
                u.UpgradeLevels[i] = net.UpgradeLevels[i];
                gained = true;
                var up = Data.Upgrades[i];
                bool useful = up.AppliesToWeapon(u.Type) && (u.Type.HasWeapon || (!up.FireWhileMoving && up.DamagePerLevel == Fix.Zero && up.RangePerLevel == Fix.Zero));
                if (names != null && useful)
                    names.Add(up.Stackable && u.UpgradeLevels[i] > 1 ? up.Name + " " + u.UpgradeLevels[i] : up.Name);
            }
            return gained;
        }

        /// <summary>The level of an upgrade this unit has (0 = none).</summary>
        public static int LevelOf(SimUnit u, UpgradeType up) => u.UpgradeLevels != null ? u.UpgradeLevels[up.Index] : 0;

        /// <summary>Extra weapon damage from this unit's upgrades, as a fraction (0.3 = +30%).</summary>
        public Fix DamageBonusOf(SimUnit u)
        {
            Fix bonus = Fix.Zero;
            if (u.UpgradeLevels == null) return bonus;
            foreach (var up in Data.Upgrades)
                if (up.DamagePerLevel > Fix.Zero && up.AppliesToWeapon(u.Type)) bonus += up.DamagePerLevel * Fix.FromInt(u.UpgradeLevels[up.Index]);
            return bonus;
        }

        /// <summary>Extra weapon range from this unit's upgrades, in world units.</summary>
        public Fix RangeBonusOf(SimUnit u)
        {
            Fix bonus = Fix.Zero;
            if (u.UpgradeLevels == null) return bonus;
            foreach (var up in Data.Upgrades)
                if (up.RangePerLevel > Fix.Zero && up.AppliesToWeapon(u.Type)) bonus += up.RangePerLevel * Fix.FromInt(u.UpgradeLevels[up.Index]);
            return bonus;
        }

        /// <summary>For the HUD: a unit's upgrade bonuses (as above).</summary>
        public Fix DamageBonus(SimUnit u) => DamageBonusOf(u);
        public Fix RangeBonus(SimUnit u) => RangeBonusOf(u);

        /// <summary>The share of incoming damage this unit's upgrades block (capped at 60%).</summary>
        public Fix ResistOf(SimUnit u)
        {
            Fix r = Fix.Zero;
            if (u.UpgradeLevels == null) return r;
            foreach (var up in Data.Upgrades)
                if (up.ResistPerLevel > Fix.Zero) r += up.ResistPerLevel * Fix.FromInt(u.UpgradeLevels[up.Index]);
            Fix cap = Fix.Ratio(3, 5);
            return r > cap ? cap : r;
        }

        // Armed buildings (the Gatling tower) use the upgrades on the network they're piped into, live: they gain
        // or lose them as labs on that network are finished or lost. Weapon bonuses go by their weapon type.

        int NetLevel(SimBuilding b, UpgradeType up)
        {
            var net = NetworkOf(b);
            return net != null && net.UpgradeLevels != null ? net.UpgradeLevels[up.Index] : 0;
        }

        bool UpgradeFitsBuilding(UpgradeType up, BuildingArchetype t) => up.AppliesTo == "all" || (t.HasWeapon && t.WeaponType == up.AppliesTo);

        public Fix TowerDamageBonus(SimBuilding b)
        {
            Fix bonus = Fix.Zero;
            if (!b.Type.HasWeapon) return bonus;
            foreach (var up in Data.Upgrades)
                if (up.DamagePerLevel > Fix.Zero && UpgradeFitsBuilding(up, b.Type)) bonus += up.DamagePerLevel * Fix.FromInt(NetLevel(b, up));
            return bonus;
        }

        public Fix TowerRangeBonus(SimBuilding b)
        {
            Fix bonus = Fix.Zero;
            if (!b.Type.HasWeapon) return bonus;
            foreach (var up in Data.Upgrades)
                if (up.RangePerLevel > Fix.Zero && UpgradeFitsBuilding(up, b.Type)) bonus += up.RangePerLevel * Fix.FromInt(NetLevel(b, up));
            return bonus;
        }

        public Fix TowerResist(SimBuilding b)
        {
            Fix r = Fix.Zero;
            if (!b.Type.HasWeapon) return r;
            foreach (var up in Data.Upgrades)
                if (up.ResistPerLevel > Fix.Zero) r += up.ResistPerLevel * Fix.FromInt(NetLevel(b, up));
            Fix cap = Fix.Ratio(3, 5);
            return r > cap ? cap : r;
        }

        static bool IsHeadquarters(BuildingArchetype t)
        {
            foreach (var u in t.Trains) if (u.IsWorker) return true;
            return false;
        }

        /// <summary>A unit just picked up upgrades at a Command HQ or Repair Bay (for the view: a little flash).</summary>
        /// <summary>A unit picked up upgrades: from which building, and which ones (names, for the view).</summary>
        public struct UpgradeEvent { public int Tick, UnitId, SourceId; public string Gained; }
        public readonly List<UpgradeEvent> RecentUpgrades = new List<UpgradeEvent>();

        /// <summary>This unit's speed after its upgrades (e.g. Nitrous).</summary>
        Fix UpgradedSpeed(SimUnit unit)
        {
            Fix speed = unit.Type.Speed;
            if (unit.UpgradeLevels != null)
                foreach (var up in Data.Upgrades) if (unit.UpgradeLevels[up.Index] > 0) speed = speed * up.SpeedMultiplier;
            return speed;
        }

        /// <summary>Whether this unit has an upgrade that lets it shoot on the move.</summary>
        public bool FiresWhileMoving(SimUnit unit)
        {
            if (unit.UpgradeLevels == null) return false;
            foreach (var up in Data.Upgrades) if (up.FireWhileMoving && unit.UpgradeLevels[up.Index] > 0) return true;
            return false;
        }

        // ---------- Workers ----------

        void OrderGather(SimCommand c)
        {
            if (!nodesById.TryGetValue(c.TargetId, out var node)) return;
            foreach (var u in OwnedUnits(c))
                if (u.IsWorker && u.Type.CanHarvest(node.Type))
                    GiveOrder(u, new UnitOrder { Type = OrderType.Gather, TargetId = node.Id, Target = node.Center }, c.Queued);
        }

        /// <summary>
        /// Right-click a depository with workers: those carrying something take it there, then every one of them
        /// goes to gather from the wreck nearest that depository.
        /// </summary>
        void OrderReturnCargo(SimCommand c)
        {
            if (!buildingsById.TryGetValue(c.TargetId, out var depot) || depot.Owner != c.Player || !depot.IsComplete || depot.Store == null) return;
            foreach (var u in OwnedUnits(c))
            {
                if (!u.IsWorker) continue;
                bool queued = c.Queued;
                if (u.Cargo > 0 && depot.Type.AcceptsDropOff(u.CargoType))
                {
                    GiveOrder(u, new UnitOrder { Type = OrderType.ReturnCargo, TargetId = depot.Id }, queued);
                    queued = true;
                }
                GiveOrder(u, new UnitOrder { Type = OrderType.Gather, TargetId = 0, Target = depot.Center }, queued);
            }
        }

        void OrderConstruct(SimCommand c)
        {
            bool valid = (buildingsById.TryGetValue(c.TargetId, out var b) && b.Owner == c.Player && !b.IsComplete) ||
                         (FindPipeJob(c.TargetId) is PipeJob job && job.Owner == c.Player);
            if (!valid) return;
            foreach (var u in OwnedUnits(c))
                if (u.IsWorker) GiveOrder(u, new UnitOrder { Type = OrderType.Construct, TargetId = c.TargetId }, c.Queued);
        }

        void UpdateWorkers()
        {
            foreach (var unit in units)
            {
                unit.Working = false;
                var order = unit.CurrentOrder;
                if (order == null || !order.IsWork || !unit.IsAlive) continue;

                if (unit.StuckTicks >= StuckGiveUpTicks) { CompleteOrder(unit, true); continue; }
                if (order.Type == OrderType.Gather) UpdateGatherer(unit, order);
                else if (order.Type == OrderType.ReturnCargo) UpdateReturner(unit, order);
                else if (order.Type == OrderType.Repair) UpdateRepairer(unit, order);
                else UpdateConstructor(unit, order);
            }
        }

        void UpdateGatherer(SimUnit unit, UnitOrder order)
        {
            nodesById.TryGetValue(order.TargetId, out var node);

            // Full, or the wreck is gone with something still in hand: take it home.
            bool needsDropOff = unit.Cargo > 0 &&
                (node == null || unit.CargoType != node.Resource || unit.Cargo >= node.Type.Carry);
            if (needsDropOff)
            {
                var depot = NearestDropOff(unit, unit.CargoType);
                if (depot == null) { unit.Working = true; return; } // nowhere to take it: wait
                Unload(unit, depot);
                return;
            }

            if (node == null)
            {
                // "The nearest one to this depository" was asked for (right-click a depository): as asked.
                // Otherwise its pile ran out: next, the pile nearest the drop-off it delivers to.
                var next = order.TargetId == 0
                    ? NearestNode(unit, order.Target, unit.Type, Fix.MaxValue)
                    : NextNodeNearDropOff(unit) ?? NearestNode(unit, order.Target, unit.Type, SalvageSearchRange * SalvageSearchRange);
                if (next == null) { CompleteOrder(unit, false); return; }
                order.TargetId = next.Id;
                order.Target = next.Center;
                node = next;
            }

            if (!InReach(unit, node.X, node.Y, node.Width, node.Height))
            {
                if (!StepToward(unit, node.X, node.Y, node.Width, node.Height)) CompleteOrder(unit, true);
                return;
            }

            // Harvest: one unit of resource every gather_time / carry seconds.
            unit.Working = true;
            FaceToward(unit, node.Center);
            if (unit.CargoType != node.Resource) { unit.Cargo = 0; unit.CargoType = node.Resource; }
            Fix perUnit = node.Type.GatherTime / node.Type.Carry;
            unit.GatherProgress += TickDuration;
            while (unit.GatherProgress >= perUnit && unit.Cargo < node.Type.Carry && (node.Endless || node.Amount > 0))
            {
                unit.GatherProgress -= perUnit;
                unit.Cargo++;
                if (!node.Endless) node.Amount--;
            }
            if (!node.Endless && node.Amount <= 0) RemoveNode(node);
        }

        void UpdateReturner(SimUnit unit, UnitOrder order)
        {
            if (unit.Cargo == 0) { CompleteOrder(unit, false); return; }
            if (!buildingsById.TryGetValue(order.TargetId, out var depot) || !depot.IsComplete || !depot.Type.AcceptsDropOff(unit.CargoType))
                depot = NearestDropOff(unit, unit.CargoType);
            if (depot == null) { unit.Working = true; return; }
            if (Unload(unit, depot)) CompleteOrder(unit, false);
        }

        /// <summary>
        /// Walks to the depository and unloads. Unloading takes longer when the depository is short of power
        /// (up to unpowered_unload_time). Returns true on the tick the load is delivered.
        /// </summary>
        bool Unload(SimUnit unit, SimBuilding depot)
        {
            if (!InReach(unit, depot.X, depot.Y, depot.Width, depot.Height))
            {
                if (!StepToward(unit, depot.X, depot.Y, depot.Width, depot.Height)) CompleteOrder(unit, true);
                return false;
            }

            unit.Working = true;
            FaceToward(unit, depot.Center);
            var net = NetworkOf(depot);
            Fix power = net != null ? net.PowerRatio : Fix.Zero;
            Fix unloadTime = depot.Type.UnloadTime + (depot.Type.UnpoweredUnloadTime - depot.Type.UnloadTime) * (Fix.One - power);
            unit.UnloadProgress += TickDuration;
            if (unit.UnloadProgress < unloadTime) return false;

            unit.UnloadProgress = Fix.Zero;
            depot.Store[unit.CargoType.Index] += unit.Cargo;
            Players[unit.Owner].Gathered[unit.CargoType.Index] += unit.Cargo;
            unit.Cargo = 0;
            unit.CargoType = null;
            return true;
        }

        void OrderRepair(SimCommand c)
        {
            if (!buildingsById.TryGetValue(c.TargetId, out var b) || b.Owner != c.Player || !b.IsComplete) return;
            foreach (var u in OwnedUnits(c))
                if (u.IsWorker) GiveOrder(u, new UnitOrder { Type = OrderType.Repair, TargetId = b.Id }, c.Queued);
        }

        /// <summary>
        /// A worker repairing a finished building: walks to it, then restores hit points as fast as it would build
        /// it (each worker adds its build_rate), paying repair_cost x the building's scrap cost for a full repair,
        /// in whole scrap as it adds up, from the nearest network that can afford it. Waits when there's no scrap;
        /// done when the building is back to full health.
        /// </summary>
        void UpdateRepairer(SimUnit unit, UnitOrder order)
        {
            if (!buildingsById.TryGetValue(order.TargetId, out var b) || b.Owner != unit.Owner || !b.IsComplete || !b.IsAlive ||
                b.Hp >= b.Type.Hp)
            {
                CompleteOrder(unit, false);
                return;
            }
            if (!InReach(unit, b.X, b.Y, b.Width, b.Height))
            {
                if (!StepToward(unit, b.X, b.Y, b.Width, b.Height)) CompleteOrder(unit, true);
                return;
            }
            unit.Working = true;
            FaceToward(unit, b.Center);

            Fix heal = b.Type.BuildTime > Fix.Zero ? b.Type.Hp / b.Type.BuildTime * unit.Type.BuildRate * TickDuration : b.Type.Hp;
            if (heal > b.Type.Hp - b.Hp) heal = b.Type.Hp - b.Hp;
            int scrap = Data.Resource("scrap").Index;
            Fix owed = b.RepairOwed + heal * Data.Combat.RepairCost * b.Type.Cost[scrap] / b.Type.Hp;
            int whole = owed.FloorToInt();
            if (whole > 0)
            {
                var cost = new ResourceCost(Data.Resources.Count);
                cost.Amounts[scrap] = whole;
                if (!PayForConstruction(b.Owner, cost, b.Center)) return; // no scrap: wait here
                owed -= Fix.FromInt(whole);
            }
            b.RepairOwed = owed;
            b.Hp += heal;
            if (b.Hp >= b.Type.Hp) { b.Hp = b.Type.Hp; CompleteOrder(unit, false); }
        }

        void UpdateConstructor(SimUnit unit, UnitOrder order)
        {
            if (buildingsById.TryGetValue(order.TargetId, out var b))
            {
                if (b.IsComplete) { CompleteOrder(unit, false); return; }

                // Its pipe comes first: help lay it. The building is only paid for once the pipe is finished.
                if (!b.Paid && b.PipeJobId != 0)
                {
                    var pipe = FindPipeJob(b.PipeJobId);
                    if (pipe != null && pipe.Tiles.Count > 0)
                    {
                        if (WorkOnPipe(unit, pipe) == PipeWork.Unreachable) CompleteOrder(unit, true);
                        return;
                    }
                    b.PipeJobId = 0; // laid (or gone)
                }

                // A gate is paid from the scavenger's own load, like a wall: fill up first if it isn't carrying enough.
                var scrap = Data.Resource("scrap");
                int gateScrap = b.Type.Gate && !Players[b.Owner].CheatFree ? b.Type.Cost[scrap.Index] : 0;
                if (!b.Paid && gateScrap > 0)
                {
                    var fetch = EnsureScrap(unit, gateScrap);
                    if (fetch == PipeWork.Unreachable) { CompleteOrder(unit, true); return; }
                    if (fetch != PipeWork.JobFinished) return;
                }

                if (!InReach(unit, b.X, b.Y, b.Width, b.Height))
                {
                    if (!StepToward(unit, b.X, b.Y, b.Width, b.Height)) CompleteOrder(unit, true);
                    return;
                }
                unit.Working = true;
                FaceToward(unit, b.Center);

                // Pay when work starts, from the nearest network that can afford it; until then the worker waits here.
                if (!b.Paid)
                {
                    if (b.Type.Gate)
                    {
                        if (gateScrap > 0)
                        {
                            if (unit.CargoType != scrap || unit.Cargo < gateScrap) return; // (someone else's load ran short)
                            unit.Cargo -= gateScrap;
                            Players[unit.Owner].Spent[scrap.Index] += gateScrap;
                            if (unit.Cargo <= 0) { unit.Cargo = 0; unit.CargoType = null; }
                            DumpedOf(b)[scrap.Index] += gateScrap;
                        }
                    }
                    else
                    {
                        // Whatever this scavenger is carrying goes in first; the network pays only what's still missing.
                        DumpCargo(unit, b);
                        var rest = StillOwed(b);
                        if (!rest.IsFree && !PayForConstruction(b.Owner, rest, b.Center) && !PayFromOwnStore(b)) return;
                    }
                    b.Paid = true;
                    LayFootprintPipe(b);   // work has started: the pipe goes in under the footprint
                }

                Fix before = b.BuildProgress;
                b.BuildProgress += unit.Type.BuildRate * TickDuration;
                if (b.BuildProgress > b.Type.BuildTime) b.BuildProgress = b.Type.BuildTime;
                // A blueprint starts flimsy and gains the rest of its health as it goes up (damage taken stays taken).
                if (b.Type.BuildTime > Fix.Zero)
                {
                    b.Hp += b.Type.Hp * (Fix.One - SiteStartHp) * (b.BuildProgress - before) / b.Type.BuildTime;
                    if (b.Hp > b.Type.Hp) b.Hp = b.Type.Hp;
                }
                if (b.BuildProgress >= b.Type.BuildTime)
                {
                    b.BuildProgress = b.Type.BuildTime;
                    b.IsComplete = true;
                    Players[b.Owner].BuildingsCompleted++;
                    networksDirty = true;
                    CompleteOrder(unit, false);
                }
                return;
            }

            var job = FindPipeJob(order.TargetId);
            if (job == null || job.Tiles.Count == 0) { CompleteOrder(unit, false); return; }
            var result = WorkOnPipe(unit, job);
            if (result == PipeWork.Unreachable) CompleteOrder(unit, true);
            else if (result == PipeWork.JobFinished) CompleteOrder(unit, false);
        }

        enum PipeWork { Working, JobFinished, Unreachable }

        /// <summary>One tick of work on the unfinished tile of a pipe job nearest this worker (walking there first).</summary>
        PipeWork WorkOnPipe(SimUnit unit, PipeJob job)
        {
            int best = -1;
            Fix bestDistance = Fix.MaxValue;
            for (int i = 0; i < job.Tiles.Count; i++)
            {
                int t = job.Tiles[i];
                Fix d = FixVec2.SqrDistance(unit.Position, Map.TileCenter(t % Map.Width, t / Map.Width));
                if (d < bestDistance) { bestDistance = d; best = i; }
            }
            // Steep roads climb from the open end: a hill tile can only be worked from an open tile beside it, so
            // prefer the nearest tile that has one (the next step up the slope).
            int reachable = -1;
            Fix reachableDistance = Fix.MaxValue;
            for (int i = 0; i < job.Tiles.Count; i++)
            {
                int t = job.Tiles[i], x = t % Map.Width, y = t / Map.Width;
                if (Map.IsBlocked(x, y) && !OpenBeside(x, y)) continue;
                Fix d = FixVec2.SqrDistance(unit.Position, Map.TileCenter(x, y));
                if (d < reachableDistance) { reachableDistance = d; reachable = i; }
            }
            if (reachable >= 0) best = reachable;
            int tile = job.Tiles[best];
            int tx = tile % Map.Width, ty = tile / Map.Width;

            // A wall tile not yet started is paid with scrap from this scavenger's load: fetch some first if need be.
            var progress = ProgressArray(job.Kind);
            bool wallCost = job.Kind == LineKind.Wall && !Players[unit.Owner].CheatFree; // debug free: walls cost nothing
            if (wallCost && progress[tile] == Fix.Zero)
            {
                var fetch = EnsureScrap(unit, WallTileCost);
                if (fetch != PipeWork.JobFinished) return fetch;
            }
            if (!InReach(unit, tx, ty, 1, 1))
                return StepToward(unit, tx, ty, 1, 1) ? PipeWork.Working : PipeWork.Unreachable;

            unit.Working = true;
            FaceToward(unit, Map.TileCenter(tx, ty));
            Fix buildTime = BuildTimeOf(job.Kind);
            if (wallCost && progress[tile] == Fix.Zero && WallTileCost > 0)
            {
                // Hand over the scrap for this tile.
                unit.Cargo -= WallTileCost;
                Players[unit.Owner].Spent[unit.CargoType.Index] += WallTileCost;
                if (unit.Cargo <= 0) { unit.Cargo = 0; unit.CargoType = null; }
            }
            progress[tile] += unit.Type.BuildRate * TickDuration;
            if (progress[tile] < buildTime) return PipeWork.Working;

            progress[tile] = buildTime;
            FinishLineTile(job.Kind, tile);
            job.Tiles.RemoveAt(best);
            networksDirty = true;
            PipeVersion++;
            if (job.Tiles.Count > 0) return PipeWork.Working;
            pipeJobs.Remove(job);
            return PipeWork.JobFinished;
        }

        /// <summary>Whether a ground unit could stand next to this tile (one of its four neighbours is open).</summary>
        bool OpenBeside(int x, int y) =>
            !Map.IsBlocked(x + 1, y) || !Map.IsBlocked(x - 1, y) || !Map.IsBlocked(x, y + 1) || !Map.IsBlocked(x, y - 1);

        /// <summary>
        /// Nearest finished depository of the unit's owner that takes this resource (ties: lower id). With none left
        /// at all, the nearest Command HQ or depot still waiting to be paid for: scavengers bring scrap straight to the
        /// site and it pays for itself (see UpdateConstructor) - the way back for a player who's lost them all.
        /// </summary>
        SimBuilding NearestDropOff(SimUnit unit, ResourceType resource)
        {
            SimBuilding best = null, site = null;
            Fix bestDistance = Fix.MaxValue, siteDistance = Fix.MaxValue;
            foreach (var b in buildings)
            {
                if (b.Owner != unit.Owner || !b.Type.AcceptsDropOff(resource)) continue;
                Fix d = FixVec2.SqrDistance(unit.Position, b.Center);
                if (b.IsComplete) { if (d < bestDistance) { bestDistance = d; best = b; } }
                else if (!b.Paid && b.Store != null && d < siteDistance) { siteDistance = d; site = b; }
            }
            return best ?? site;
        }

        /// <summary>A depository site paying for itself from the scrap delivered to it, if it now holds enough.</summary>
        bool PayFromOwnStore(SimBuilding b)
        {
            if (b.Store == null) return false;
            var owed = StillOwed(b);
            for (int r = 0; r < b.Store.Length; r++) if (b.Store[r] < owed[r]) return false;
            for (int r = 0; r < b.Store.Length; r++)
            {
                b.Store[r] -= owed[r];
                DumpedOf(b)[r] += owed[r]; // delivered by scavengers, so it counts as dumped (a cancel drops it)
                Players[b.Owner].Spent[r] += owed[r];
            }
            return true;
        }

        int[] DumpedOf(SimBuilding b) => b.Dumped ?? (b.Dumped = new int[Data.Resources.Count]);

        /// <summary>A scavenger at an unpaid site empties its load into it, up to what the site still needs.</summary>
        void DumpCargo(SimUnit unit, SimBuilding b)
        {
            if (unit.CargoType == null || unit.Cargo <= 0) return;
            int r = unit.CargoType.Index;
            var dumped = DumpedOf(b);
            int need = b.Type.Cost[r] - dumped[r];
            if (need <= 0) return;
            int give = unit.Cargo < need ? unit.Cargo : need;
            dumped[r] += give;
            unit.Cargo -= give;
            Players[unit.Owner].Spent[r] += give;
            if (unit.Cargo <= 0) { unit.Cargo = 0; unit.CargoType = null; }
        }

        /// <summary>The part of a site's cost not yet dumped in by scavengers.</summary>
        ResourceCost StillOwed(SimBuilding b)
        {
            var owed = new ResourceCost(Data.Resources.Count);
            for (int r = 0; r < owed.Amounts.Length; r++)
            {
                int d = b.Dumped != null ? b.Dumped[r] : 0;
                owed.Amounts[r] = b.Type.Cost[r] > d ? b.Type.Cost[r] - d : 0;
            }
            return owed;
        }

        /// <summary>The owner's network (with a depository) that reaches this site - on its footprint or right up
        /// against its edge (a site doesn't carry the network itself until it's finished) - or null.</summary>
        PowerNetwork SiteNetwork(SimBuilding b)
        {
            for (int y = b.Y - 1; y <= b.Y + b.Height; y++)
                for (int x = b.X - 1; x <= b.X + b.Width; x++)
                {
                    bool corner = (x == b.X - 1 || x == b.X + b.Width) && (y == b.Y - 1 || y == b.Y + b.Height);
                    if (corner) continue; // networks join edge to edge, not diagonally
                    int id = NetworkAt(b.Owner, x, y);
                    if (id > 0 && id <= networks.Count && networks[id - 1].Depositories.Count > 0) return networks[id - 1];
                }
            return null;
        }

        /// <summary>
        /// Gives back what went into an unfinished site: into its network if it's connected to one, otherwise onto
        /// the ground as a heap of scrap, all of it. 'withNetworkShare': also the part the network paid (a cancel).
        /// </summary>
        void ReturnSiteResources(SimBuilding b, bool withNetworkShare)
        {
            var back = new ResourceCost(Data.Resources.Count);
            for (int r = 0; r < back.Amounts.Length; r++)
            {
                if (b.Dumped != null) back.Amounts[r] += b.Dumped[r];
                if (b.Store != null && r < b.Store.Length) back.Amounts[r] += b.Store[r];
            }
            if (withNetworkShare && b.Paid)
            {
                var share = StillOwed(b);
                for (int r = 0; r < back.Amounts.Length; r++) back.Amounts[r] += share[r];
            }
            if (back.IsFree) return;
            for (int r = 0; r < back.Amounts.Length; r++)
                Players[b.Owner].Spent[r] -= (b.Dumped != null ? b.Dumped[r] : 0) + (withNetworkShare && b.Paid ? StillOwed(b)[r] : 0);

            var net = SiteNetwork(b);
            if (net != null) { net.Refund(back); return; }
            int scrap = Data.Resource("scrap").Index;
            DropScrap(b.Center, back[scrap]);
        }

        /// <summary>
        /// Cancels one of your unfinished buildings. Everything that went into it - scrap scavengers dumped in and
        /// whatever the network paid - goes back into its network if it's connected to one, or onto the ground
        /// if it isn't. Builders on it simply stop.
        /// </summary>
        void CancelBuild(SimCommand c)
        {
            if (!buildingsById.TryGetValue(c.TargetId, out var b) || b.Owner != c.Player || b.IsComplete) return;
            bool started = b.Paid;
            RemoveBuilding(b, true);   // first, so its tiles are free for any scrap dropped there
            ReturnSiteResources(b, true);
            // Never started: its pipe to the network that isn't laid yet is called off too (what's already laid stays).
            if (!started && b.PipeJobId != 0) CancelUnlaidPipe(FindPipeJob(b.PipeJobId));
        }

        /// <summary>A blueprint's construction has begun: pipe goes in under its footprint (left behind if it's destroyed).</summary>
        void LayFootprintPipe(SimBuilding b)
        {
            if (b.Type.Gate) return;
            for (int i = b.X; i < b.X + b.Width; i++)
                for (int j = b.Y; j < b.Y + b.Height; j++)
                {
                    int t = j * Map.Width + i;
                    if (!PipeFinishedAt(t)) LayFinishedPipe(t);
                }
            networksDirty = true;
            PipeVersion++;
        }

        /// <summary>Drops the unfinished tiles of a pipe job (ordered, not laid) and the job itself.</summary>
        void CancelUnlaidPipe(PipeJob job)
        {
            if (job == null) return;
            foreach (int t in job.Tiles)
            {
                if (PipeFinishedAt(t)) continue;
                UnlinkDiagonals(LineKind.Pipe, t);
                pipeOwner[t] = -1;
                pipeProgress[t] = Fix.Zero;
            }
            job.Tiles.Clear();
            pipeJobs.Remove(job);
            networksDirty = true;
            PipeVersion++;
        }

        /// <summary>
        /// For a scavenger whose pile ran out: the pile nearest the drop-off it will deliver to (the nearest one
        /// to it that takes scrap), within SalvageSearchRange of that drop-off - so trucks work outward from their
        /// depot instead of wandering off from wherever the last pile was. Piles already crowded past what their
        /// footprint fits count as a few tiles further, so trucks spread over the nearest piles instead of
        /// queueing on one. Null if there's no drop-off or nothing in range.
        /// </summary>
        ResourceNode NextNodeNearDropOff(SimUnit unit)
        {
            var depot = NearestDropOff(unit, Data.Resource("scrap"));
            if (depot == null) return null;
            Fix range = SalvageSearchRange * SalvageSearchRange;
            ResourceNode best = null;
            Fix bestScore = Fix.MaxValue;
            foreach (var n in nodes)
            {
                if (!unit.Type.CanHarvest(n.Type) || (!n.Endless && n.Amount <= 0)) continue;
                Fix d = FixVec2.SqrDistance(depot.Center, n.Center);
                if (d > range) continue;
                int busy = 0;
                foreach (var u in units)
                    if (u != unit && u.Owner == unit.Owner && u.CurrentOrder != null && u.CurrentOrder.Type == OrderType.Gather && u.CurrentOrder.TargetId == n.Id) busy++;
                int over = busy - (n.Width + n.Height - 1); // a 1x1 pile fits one truck, bigger ones (ruins) more
                Fix score = d + (over > 0 ? Fix.FromInt(over * over * 36) : Fix.Zero);
                if (score < bestScore) { bestScore = score; best = n; }
            }
            return best;
        }

        /// <summary>Nearest node this worker can harvest to a point, within a (squared) range.</summary>
        ResourceNode NearestNode(SimUnit unit, FixVec2 near, UnitArchetype worker, Fix maxSqrDistance)
        {
            ResourceNode best = null;
            Fix bestDistance = maxSqrDistance;
            foreach (var n in nodes)
            {
                if (!worker.CanHarvest(n.Type)) continue;
                Fix d = FixVec2.SqrDistance(near, n.Center);
                if (d < bestDistance) { bestDistance = d; best = n; }
            }
            return best;
        }

        /// <summary>Closest point of a tile rectangle to a position (the position itself if it's inside).</summary>
        FixVec2 ClosestPointOnArea(FixVec2 p, int x, int y, int w, int h)
        {
            Fix minX = MapGrid.TileSize * x, maxX = MapGrid.TileSize * (x + w);
            Fix minY = MapGrid.TileSize * y, maxY = MapGrid.TileSize * (y + h);
            return new FixVec2(Fix.Clamp(p.X, minX, maxX), Fix.Clamp(p.Y, minY, maxY));
        }

        bool InReach(SimUnit unit, int x, int y, int w, int h)
        {
            FixVec2 c = ClosestPointOnArea(unit.Position, x, y, w, h);
            Fix reach = unit.Type.Radius + ReachMargin;
            return FixVec2.SqrDistance(unit.Position, c) <= reach * reach;
        }

        static void FaceToward(SimUnit unit, FixVec2 point)
        {
            FixVec2 d = point - unit.Position;
            Fix len = d.Magnitude;
            if (len > Fix.Zero) unit.Facing = d / len;
        }

        /// <summary>
        /// One step toward a tile rectangle: straight at its nearest edge when the way is clear, otherwise along
        /// a flow field toward any open tile beside it. False if it can't be reached from here.
        /// </summary>
        bool StepToward(SimUnit unit, int x, int y, int w, int h)
        {
            FixVec2 pos = unit.Position;
            FixVec2 edge = ClosestPointOnArea(pos, x, y, w, h);
            FixVec2 outward = pos - edge;
            Fix outLen = outward.Magnitude;
            FixVec2 approach = outLen > Fix.Zero ? edge + outward / outLen * (unit.Type.Radius + ReachMargin / 2) : edge;

            FixVec2 aim = approach;
            // Straight there only if the unit's whole body fits past everything on the way, and it isn't already
            // stuck trying (then it follows the field, which goes around buildings).
            bool direct = unit.Type.Flying || (unit.StuckTicks < StuckFollowFieldTicks && outLen <= DirectRange &&
                          Pathfinder.PathIsClear(pos, approach, unit.Type.Radius, unit.Owner));
            if (!direct)
            {
                FlowField field = Pathfinder.GetFieldToArea(x, y, w, h, unit.Owner);
                Map.WorldToTile(pos, out int tx, out int ty);
                if (!field.Reaches(tx, ty)) return Map.IsBlockedFor(unit.Owner, tx, ty); // inside a wall: let the wall push sort it out
                int cx = tx, cy = ty;
                for (int k = 0; k < LookAheadTiles; k++)
                {
                    if (!field.TryGetNext(cx, cy, out int nx, out int ny)) break;
                    cx = nx;
                    cy = ny;
                    FixVec2 center = Map.TileCenter(cx, cy);
                    if (k > 0 && !Pathfinder.PathIsClear(pos, center, unit.Type.Radius, unit.Owner)) break;
                    aim = center;
                }
            }

            FixVec2 toAim = aim - pos;
            Fix dist = toAim.Magnitude;
            if (dist == Fix.Zero) return true;
            FixVec2 dir = toAim / dist;
            unit.Facing = dir;
            unit.Position += dir * Fix.Min(StepOf(unit), dist);
            return true;
        }
    }
}

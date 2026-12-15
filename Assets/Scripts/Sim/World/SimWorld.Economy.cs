using System.Collections.Generic;

namespace Wasteland.Sim
{
    /// <summary>A stretch of pipe the player ordered; workers build its tiles one by one.</summary>
    public sealed class PipeJob
    {
        public readonly int Id;
        public readonly int Owner;
        public readonly List<int> Tiles = new List<int>(); // unfinished tile indexes, in path order

        public PipeJob(int id, int owner) { Id = id; Owner = owner; }
    }

    /// <summary>
    /// Phase 2 economy.
    ///  - Workers haul scrap from wrecks to depositories (unloading is slower when the depository lacks power).
    ///  - Refineries stand on gas deposits and pipe gas into their network's depositories.
    ///  - Pipes, laid by workers, join buildings into networks. A network shares power (windmills supply it;
    ///    depositories, refineries and garages use it) and the resources stored in its depositories.
    ///    A garage can only spend what its own network holds; new construction is paid by the nearest of the
    ///    player's networks that can afford it.
    /// </summary>
    public sealed partial class SimWorld
    {
        public const int MaxQueue = 5;
        static readonly Fix ReachMargin = Fix.Ratio(1, 2);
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
        readonly int[] tileNetwork;     // per tile: network id, or 0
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
        public int NetworkAt(int tx, int ty) => Map.InBounds(tx, ty) ? tileNetwork[ty * Map.Width + tx] : 0;
        public int BuildingIdAt(int tx, int ty) => Map.InBounds(tx, ty) ? buildingAt[ty * Map.Width + tx] : 0;

        public PowerNetwork NetworkOf(SimBuilding b)
        {
            if (b == null || b.NetworkId == 0 || b.NetworkId > networks.Count) return null;
            return networks[b.NetworkId - 1];
        }

        /// <summary>The resource node whose footprint covers this tile, or null.</summary>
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
            var deposit = Data.Source("gas_deposit");
            for (int i = 0; i < Map.Ruins.Count; i++)
            {
                var r = Map.Ruins[i];
                if (r.Kind == RuinKind.Wreck) AddNode(wreck, r.X, r.Y, r.W, r.H, r.StartField ? wreck.StartAmount : wreck.Amount, i);
                else if (r.Kind == RuinKind.GasDeposit) AddNode(deposit, r.X, r.Y, r.W, r.H, deposit.Amount, i);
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
        }

        /// <summary>Point-mirror of a tile rectangle into player 1's corner.</summary>
        void MirrorRect(int player, ref int x, ref int y, int w, int h)
        {
            if (player == 0) return;
            x = Map.Width - x - w;
            y = Map.Height - y - h;
        }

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
            if (!CanPlaceBuilding(player, type, x, y)) return;
            CreateBuilding(player, type, x, y, true);
            for (int i = 0; i < pipeTiles.Length; i += 2)
            {
                int tx = pipeTiles[i], ty = pipeTiles[i + 1];
                MirrorRect(player, ref tx, ref ty, 1, 1);
                int t = ty * Map.Width + tx;
                pipeOwner[t] = player;
                pipeProgress[t] = Data.Pipes.BuildTimePerTile;
            }
        }

        void SpawnAtTile(int player, UnitArchetype type, int tx, int ty)
        {
            MirrorRect(player, ref tx, ref ty, 1, 1);
            SpawnUnit(player, type, Map.TileCenter(tx, ty));
        }

        // ---------- Buildings ----------

        SimBuilding CreateBuilding(int owner, BuildingArchetype type, int x, int y, bool complete)
        {
            var b = new SimBuilding(nextEntityId++, owner, type, x, y);
            if (type.DropOff.Count > 0) b.Store = new int[Data.Resources.Count];
            if (complete)
            {
                b.IsComplete = true;
                b.BuildProgress = type.BuildTime;
            }
            buildings.Add(b);
            buildingsById.Add(b.Id, b);
            Map.SetBlocked(x, y, type.Width, type.Height, true);
            for (int i = x; i < x + type.Width; i++)
                for (int j = y; j < y + type.Height; j++)
                    buildingAt[j * Map.Width + i] = b.Id;

            if (type.BuiltOn != null)
            {
                var node = NodeAt(x, y);
                if (node != null) node.OccupiedBy = b.Id;
            }
            networksDirty = true;
            return b;
        }

        /// <summary>
        /// Whether a building of this type can go at (x, y): inside the map with a tile to spare, on open ground,
        /// not on pipes or resources - except extractors, which must sit exactly on a free source of their kind.
        /// </summary>
        public bool CanPlaceBuilding(int player, BuildingArchetype type, int x, int y)
        {
            if (x < 1 || y < 1 || x + type.Width > Map.Width - 1 || y + type.Height > Map.Height - 1) return false;

            if (type.BuiltOn != null)
            {
                var node = NodeAt(x, y);
                if (node == null || node.Type != type.BuiltOn || node.X != x || node.Y != y || node.OccupiedBy != 0) return false;
            }

            for (int i = x; i < x + type.Width; i++)
            {
                for (int j = y; j < y + type.Height; j++)
                {
                    if (Map.IsBlocked(i, j) || pipeOwner[j * Map.Width + i] >= 0) return false;
                    if (type.BuiltOn == null && NodeAt(i, j) != null) return false;
                }
            }
            return true;
        }

        void PlaceBuilding(SimCommand c)
        {
            var type = Data.BuildingById(c.Param);
            if (type == null || !type.Buildable) return;
            if (!CanPlaceBuilding(c.Player, type, c.TileX, c.TileY)) return;

            // Auto-pipe: the shortest pipe from the new building to the player's network, paid for together.
            List<int> route = c.TileX2 == 1 ? FindPipeRoute(c.Player, c.TileX, c.TileY, type.Width, type.Height) : null;
            var cost = type.Cost;
            if (route != null && route.Count > 0)
            {
                var pipe = PipeCost(route.Count);
                cost = new ResourceCost(Data.Resources.Count);
                for (int r = 0; r < cost.Amounts.Length; r++) cost.Amounts[r] = type.Cost[r] + pipe[r];
            }

            var site = new FixVec2(MapGrid.TileSize * c.TileX, MapGrid.TileSize * c.TileY);
            if (!PayForConstruction(c.Player, cost, site)) return;

            var b = CreateBuilding(c.Player, type, c.TileX, c.TileY, false);
            PipeJob job = route != null && route.Count > 0 ? CreatePipeJob(c.Player, route) : null;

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
            return !Map.IsBlocked(tx, ty) && pipeOwner[t] < 0 && (nodeAt == null || nodeAt[t] == 0);
        }

        bool IsPipeTarget(int player, int t)
        {
            if (t < 0 || t >= pipeOwner.Length) return false;
            if (pipeOwner[t] == player) return true;
            int bid = buildingAt[t];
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
                if (pipeOwner[t] == player || buildingAt[t] != 0) continue;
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

        void Train(SimCommand c)
        {
            if (!buildingsById.TryGetValue(c.TargetId, out var b) || b.Owner != c.Player || !b.IsComplete) return;
            var type = Data.UnitById(c.Param);
            if (type == null || !b.Type.Trains.Contains(type) || b.Queue.Count >= MaxQueue) return;
            var net = NetworkOf(b);
            if (net == null || !net.CanAfford(type.Cost)) return;
            net.Pay(type.Cost);
            for (int r = 0; r < type.Cost.Amounts.Length; r++) Players[c.Player].Spent[r] += type.Cost[r];
            b.Queue.Add(type);
        }

        void CancelTrain(SimCommand c)
        {
            if (!buildingsById.TryGetValue(c.TargetId, out var b) || b.Owner != c.Player || b.Queue.Count == 0) return;
            var type = b.Queue[b.Queue.Count - 1];
            b.Queue.RemoveAt(b.Queue.Count - 1);
            if (b.Queue.Count == 0) b.TrainProgress = Fix.Zero;
            var net = NetworkOf(b);
            if (net != null && net.Depositories.Count > 0)
            {
                net.Refund(type.Cost);
                for (int r = 0; r < type.Cost.Amounts.Length; r++) Players[c.Player].Spent[r] -= type.Cost[r];
            }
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
                if (power == Fix.Zero) continue;

                if (b.Queue.Count > 0)
                {
                    b.TrainProgress += TickDuration * power;
                    if (b.TrainProgress >= b.Queue[0].TrainTime)
                    {
                        var type = b.Queue[0];
                        b.Queue.RemoveAt(0);
                        b.TrainProgress = Fix.Zero;
                        SpawnTrained(b, type);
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
            if (!Pathfinder.NearestWalkable(tx, ty, out int sx, out int sy)) return;

            var unit = SpawnUnit(b.Owner, type, Map.TileCenter(sx, sy));
            Players[b.Owner].UnitsTrained++;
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
                if (pipeOwner[t] == player) continue;
                int bid = buildingAt[t];
                if (bid != 0 && buildingsById.TryGetValue(bid, out var b) && b.Owner == player) continue;
                if (pipeOwner[t] >= 0 || Map.IsBlocked(tx, ty) || NodeAt(tx, ty) != null) return false;
                newTiles++;
            }
            return newTiles > 0;
        }

        void PlacePipe(SimCommand c)
        {
            if (!Map.InBounds(c.TileX, c.TileY) || !Map.InBounds(c.TileX2, c.TileY2)) return;
            var path = PipePath(Map, c.TileX, c.TileY, c.TileX2, c.TileY2, c.Param == 1);
            if (!CheckPipe(c.Player, path, out int newTiles)) return;

            var cost = PipeCost(newTiles);
            var site = new FixVec2(MapGrid.TileSize * c.TileX, MapGrid.TileSize * c.TileY);
            if (!PayForConstruction(c.Player, cost, site)) return;

            var job = CreatePipeJob(c.Player, path);

            foreach (var u in OwnedUnits(c))
                if (u.IsWorker) GiveOrder(u, new UnitOrder { Type = OrderType.Construct, TargetId = job.Id }, c.Queued);
        }

        PipeJob FindPipeJob(int id)
        {
            foreach (var j in pipeJobs) if (j.Id == id) return j;
            return null;
        }

        // ---------- Networks ----------

        bool Conducts(int t, int owner)
        {
            if (pipeOwner[t] == owner && pipeProgress[t] >= Data.Pipes.BuildTimePerTile) return true;
            int bid = buildingAt[t];
            return bid != 0 && buildingsById.TryGetValue(bid, out var b) && b.Owner == owner && b.IsComplete;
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
            for (int i = 0; i < tileNetwork.Length; i++) tileNetwork[i] = 0;
            foreach (var b in buildings) b.NetworkId = 0;

            var queue = new Queue<int>();
            int w = Map.Width;
            foreach (var start in buildings)
            {
                if (!start.IsComplete || start.NetworkId != 0) continue;
                var net = new PowerNetwork(networks.Count + 1, start.Owner);
                networks.Add(net);

                int seed = start.Y * w + start.X;
                tileNetwork[seed] = net.Id;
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
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = x + FlowField.DX[d], ny = y + FlowField.DY[d];
                        if (!Map.InBounds(nx, ny)) continue;
                        int n = ny * w + nx;
                        if (tileNetwork[n] != 0 || !Conducts(n, net.Owner)) continue;
                        tileNetwork[n] = net.Id;
                        queue.Enqueue(n);
                    }
                }

                net.Buildings.Sort((p, q) => p.Id.CompareTo(q.Id));
                foreach (var b in net.Buildings)
                {
                    net.Supply += b.Type.PowerSupply;
                    net.Demand += b.Type.PowerDemand;
                    if (b.Store != null) net.Depositories.Add(b);
                }
            }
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
                // Emptied (or "the nearest one" was asked for): move on to the closest wreck around here.
                var next = NearestNode(unit, order.Target, unit.Type, order.TargetId == 0 ? Fix.MaxValue : SalvageSearchRange * SalvageSearchRange);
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

        void UpdateConstructor(SimUnit unit, UnitOrder order)
        {
            if (buildingsById.TryGetValue(order.TargetId, out var b))
            {
                if (b.IsComplete) { CompleteOrder(unit, false); return; }
                if (!InReach(unit, b.X, b.Y, b.Width, b.Height))
                {
                    if (!StepToward(unit, b.X, b.Y, b.Width, b.Height)) CompleteOrder(unit, true);
                    return;
                }
                unit.Working = true;
                FaceToward(unit, b.Center);
                b.BuildProgress += unit.Type.BuildRate * TickDuration;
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

            // Work on the unfinished tile nearest this worker.
            int best = -1;
            Fix bestDistance = Fix.MaxValue;
            for (int i = 0; i < job.Tiles.Count; i++)
            {
                int t = job.Tiles[i];
                Fix d = FixVec2.SqrDistance(unit.Position, Map.TileCenter(t % Map.Width, t / Map.Width));
                if (d < bestDistance) { bestDistance = d; best = i; }
            }
            int tile = job.Tiles[best];
            int tx = tile % Map.Width, ty = tile / Map.Width;
            if (!InReach(unit, tx, ty, 1, 1))
            {
                if (!StepToward(unit, tx, ty, 1, 1)) CompleteOrder(unit, true);
                return;
            }

            unit.Working = true;
            FaceToward(unit, Map.TileCenter(tx, ty));
            pipeProgress[tile] += unit.Type.BuildRate * TickDuration;
            if (pipeProgress[tile] >= Data.Pipes.BuildTimePerTile)
            {
                pipeProgress[tile] = Data.Pipes.BuildTimePerTile;
                PipeFinished(tile);
                job.Tiles.RemoveAt(best);
                networksDirty = true;
                PipeVersion++;
                if (job.Tiles.Count == 0)
                {
                    pipeJobs.Remove(job);
                    CompleteOrder(unit, false);
                }
            }
        }

        /// <summary>Nearest finished depository of the unit's owner that takes this resource (ties: lower id).</summary>
        SimBuilding NearestDropOff(SimUnit unit, ResourceType resource)
        {
            SimBuilding best = null;
            Fix bestDistance = Fix.MaxValue;
            foreach (var b in buildings)
            {
                if (b.Owner != unit.Owner || !b.IsComplete || !b.Type.AcceptsDropOff(resource)) continue;
                Fix d = FixVec2.SqrDistance(unit.Position, b.Center);
                if (d < bestDistance) { bestDistance = d; best = b; }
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
            if (!(outLen <= DirectRange && Pathfinder.LineIsClear(pos, approach)))
            {
                FlowField field = Pathfinder.GetFieldToArea(x, y, w, h);
                Map.WorldToTile(pos, out int tx, out int ty);
                if (!field.Reaches(tx, ty)) return Map.IsBlocked(tx, ty); // inside a wall: let the wall push sort it out
                int cx = tx, cy = ty;
                for (int k = 0; k < LookAheadTiles; k++)
                {
                    if (!field.TryGetNext(cx, cy, out int nx, out int ny)) break;
                    cx = nx;
                    cy = ny;
                    FixVec2 center = Map.TileCenter(cx, cy);
                    if (k > 0 && !Pathfinder.LineIsClear(pos, center)) break;
                    aim = center;
                }
            }

            FixVec2 toAim = aim - pos;
            Fix dist = toAim.Magnitude;
            if (dist == Fix.Zero) return true;
            FixVec2 dir = toAim / dist;
            unit.Facing = dir;
            unit.Position += dir * Fix.Min(unit.Type.Speed * TickDuration, dist);
            return true;
        }
    }
}

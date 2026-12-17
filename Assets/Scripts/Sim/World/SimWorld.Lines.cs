using System.Collections.Generic;

namespace Wasteland.Sim
{
    /// <summary>The things workers lay tile by tile along a line, like a pipe.</summary>
    public enum LineKind { Pipe = 0, Road = 1, Wall = 2 }

    /// <summary>
    /// Roads and walls. Both are laid by workers exactly like pipes (an L-shaped line, one tile at a time, paid
    /// for up front), belong to whoever is laying them until each tile is finished, and are neutral after that:
    ///  - A finished road tile speeds up ground units on it ([roads] speed). Roads go on open ground, and - once the
    ///    player has researched Steep roads - up hills too: a finished road on a hill tile cuts a way through it
    ///    for every ground unit (the cut stays even if that road tile is later destroyed).
    ///  - A finished wall tile blocks ground units (aircraft fly over; it doesn't block sight).
    /// Like pipes, both have hit points and can only be attacked on purpose (F). Target ids for tiles:
    /// -(tile + 1 + kind * tiles), so pipes keep -(tile + 1).
    /// </summary>
    public sealed partial class SimWorld
    {
        // Diagonal joins: per tile and line kind, which corner-neighbours it's joined to (a line laid diagonally). Bit i
        // is FlowField direction 4 + i: 1 = (+1,+1), 2 = (+1,-1), 4 = (-1,+1), 8 = (-1,-1). Pipes conduct along them.
        byte[] pipeDiag, roadDiag, wallDiag;

        byte[] DiagArray(LineKind kind) => kind == LineKind.Road ? roadDiag : kind == LineKind.Wall ? wallDiag : pipeDiag;

        /// <summary>Which corner-neighbours this tile's line of the given kind is joined to (see the bits above).</summary>
        public int DiagLinksAt(LineKind kind, int tx, int ty) => Map.InBounds(tx, ty) ? DiagArray(kind)[ty * Map.Width + tx] : 0;

        public static int DiagBit(int dx, int dy) => dx > 0 ? (dy > 0 ? 1 : 2) : (dy > 0 ? 4 : 8);

        /// <summary>Joins every pair of corner-neighbouring tiles that follow each other along a laid line.</summary>
        void LinkDiagonals(LineKind kind, List<int> path)
        {
            var diag = DiagArray(kind);
            int w = Map.Width;
            for (int i = 1; i < path.Count; i++)
            {
                int a = path[i - 1], b = path[i];
                int dx = b % w - a % w, dy = b / w - a / w;
                if (dx == 0 || dy == 0 || dx < -1 || dx > 1 || dy < -1 || dy > 1) continue;
                diag[a] |= (byte)DiagBit(dx, dy);
                diag[b] |= (byte)DiagBit(-dx, -dy);
            }
        }

        /// <summary>A tile's line is gone: undo its diagonal joins (and its neighbours' joins to it).</summary>
        void UnlinkDiagonals(LineKind kind, int t)
        {
            var diag = DiagArray(kind);
            int w = Map.Width, x = t % w, y = t / w;
            for (int dx = -1; dx <= 1; dx += 2)
                for (int dy = -1; dy <= 1; dy += 2)
                {
                    if ((diag[t] & DiagBit(dx, dy)) == 0 || !Map.InBounds(x + dx, y + dy)) continue;
                    diag[(y + dy) * w + x + dx] &= (byte)~DiagBit(-dx, -dy);
                }
            diag[t] = 0;
        }

        int[] roadOwner, wallOwner;     // per tile: the player laying it, NeutralPipe once finished, or -1
        Fix[] roadProgress, wallProgress, roadHp, wallHp;

        void InitLines()
        {
            int n = Map.Width * Map.Height;
            roadOwner = new int[n];
            wallOwner = new int[n];
            pipeDiag = new byte[n];
            roadDiag = new byte[n];
            wallDiag = new byte[n];
            for (int i = 0; i < n; i++) { roadOwner[i] = -1; wallOwner[i] = -1; }
            roadProgress = new Fix[n];
            wallProgress = new Fix[n];
            roadHp = new Fix[n];
            wallHp = new Fix[n];
        }

        int TileCount => Map.Width * Map.Height;

        // ---------- Queries (also for the view) ----------

        public int RoadOwnerAt(int tx, int ty) => Map.InBounds(tx, ty) ? roadOwner[ty * Map.Width + tx] : -1;
        public int WallOwnerAt(int tx, int ty) => Map.InBounds(tx, ty) ? wallOwner[ty * Map.Width + tx] : -1;
        public bool RoadDoneAt(int tx, int ty) => Map.InBounds(tx, ty) && RoadFinished(ty * Map.Width + tx);
        public bool WallDoneAt(int tx, int ty) => Map.InBounds(tx, ty) && WallFinished(ty * Map.Width + tx);
        public Fix RoadHpAt(int tx, int ty) => Map.InBounds(tx, ty) ? roadHp[ty * Map.Width + tx] : Fix.Zero;
        public Fix WallHpAt(int tx, int ty) => Map.InBounds(tx, ty) ? wallHp[ty * Map.Width + tx] : Fix.Zero;

        bool RoadFinished(int t) => roadOwner[t] >= 0 && roadProgress[t] >= Data.Roads.BuildTimePerTile;
        bool WallFinished(int t) => wallOwner[t] >= 0 && wallProgress[t] >= Data.Walls.BuildTimePerTile;

        /// <summary>The target id for a pipe, road or wall tile.</summary>
        public int TileTargetId(LineKind kind, int tile) => -(tile + 1 + (int)kind * TileCount);

        /// <summary>Splits a negative target id into the kind of tile thing and the tile.</summary>
        public bool DecodeTileTarget(int id, out LineKind kind, out int tile)
        {
            kind = LineKind.Pipe;
            tile = -1;
            if (id >= 0) return false;
            int v = -id - 1, n = TileCount;
            int k = v / n;
            if (k > (int)LineKind.Wall) return false;
            kind = (LineKind)k;
            tile = v % n;
            return true;
        }

        int[] OwnerArray(LineKind k) => k == LineKind.Road ? roadOwner : k == LineKind.Wall ? wallOwner : pipeOwner;
        Fix[] ProgressArray(LineKind k) => k == LineKind.Road ? roadProgress : k == LineKind.Wall ? wallProgress : pipeProgress;

        public Fix BuildTimeOf(LineKind k) =>
            k == LineKind.Road ? Data.Roads.BuildTimePerTile : k == LineKind.Wall ? Data.Walls.BuildTimePerTile : Data.Pipes.BuildTimePerTile;

        /// <summary>What a line costs up front, from your network. Walls cost nothing up front: each tile is paid with
        /// scrap the building scavenger carries (WallTileCost).</summary>
        public ResourceCost LineCost(LineKind k, int tiles)
        {
            if (k == LineKind.Wall) return new ResourceCost(Data.Resources.Count);
            var per = k == LineKind.Road ? Data.Roads.CostPerTile : Data.Pipes.CostPerTile;
            var cost = new ResourceCost(Data.Resources.Count);
            for (int r = 0; r < cost.Amounts.Length; r++) cost.Amounts[r] = per[r] * tiles;
            return cost;
        }

        // ---------- Laying ----------

        /// <summary>
        /// Checks a line of road or wall (pipes: CheckPipe): how many new tiles it needs and whether it's allowed.
        /// Tiles already finished, or already yours and being laid, are skipped; anything else in the way stops it.
        /// </summary>
        public bool CheckLine(LineKind kind, int player, List<int> path, out int newTiles)
        {
            if (kind == LineKind.Pipe) return CheckPipe(player, path, out newTiles);
            newTiles = 0;
            if (path.Count > 200) return false;
            var owners = OwnerArray(kind);
            foreach (int t in path)
            {
                int tx = t % Map.Width, ty = t / Map.Width;
                if (!Map.InBounds(tx, ty)) return false;
                if (owners[t] == player || (kind == LineKind.Road ? RoadFinished(t) : WallFinished(t))) continue;
                if (owners[t] >= 0) return false;                       // someone else's, being laid
                // Steep roads (research) can go up hills: finishing one cuts a way through (Map.OpenCut).
                bool climb = kind == LineKind.Road && Map.IsHill(tx, ty) && !Map.IsCut(tx, ty) && CanBuildSteepRoads(player);
                if ((Map.IsBlocked(tx, ty) && !climb) || buildingAt[t] != 0 || NodeBlocksConstruction(tx, ty)) return false;
                if (wallOwner[t] >= 0) return false;                    // nothing goes through a wall
                if (kind == LineKind.Wall && (pipeOwner[t] >= 0 || roadOwner[t] >= 0)) return false; // walls don't go on pipes or roads
                newTiles++;
            }
            return newTiles > 0;
        }

        /// <summary>
        /// Walls: whether one tile of a planned wall can be built. 1 = a new tile, 0 = already a wall (yours being
        /// built, or finished) so nothing to do, -1 = something's in the way. A wall line keeps every tile that can be
        /// built and just leaves gaps where it can't (see TrimWallPath).
        /// </summary>
        public int WallTileState(int player, int t)
        {
            int tx = t % Map.Width, ty = t / Map.Width;
            if (!Map.InBounds(tx, ty)) return -1;
            if (wallOwner[t] == player || WallFinished(t)) return 0;
            if (wallOwner[t] >= 0) return -1;                                   // someone else's, being built
            if (Map.IsBlocked(tx, ty) || buildingAt[t] != 0 || NodeBlocksConstruction(tx, ty)) return -1;
            if (pipeOwner[t] >= 0 || roadOwner[t] >= 0) return -1;              // walls don't go on pipes or roads
            return 1;
        }

        /// <summary>The tiles of a planned wall line that can actually be built (in order); the rest are dropped.</summary>
        public List<int> TrimWallPath(int player, List<int> path)
        {
            var kept = new List<int>(path.Count);
            foreach (int t in path) if (WallTileState(player, t) == 1) kept.Add(t);
            return kept;
        }

        PipeJob CreateLineJob(LineKind kind, int player, List<int> tiles)
        {
            if (kind == LineKind.Pipe) return CreatePipeJob(player, tiles);
            var job = new PipeJob(nextEntityId++, player) { Kind = kind };
            var owners = OwnerArray(kind);
            var progress = ProgressArray(kind);
            foreach (int t in tiles)
            {
                if (owners[t] >= 0) continue; // already laid, or already ours and being laid
                owners[t] = player;
                progress[t] = Fix.Zero;
                job.Tiles.Add(t);
            }
            pipeJobs.Add(job);
            PipeVersion++;
            return job;
        }

        /// <summary>A tile of a road or wall is done: it turns neutral and gets its hit points; a wall starts blocking.</summary>
        void FinishLineTile(LineKind kind, int t)
        {
            if (kind == LineKind.Pipe) { PipeFinished(t); return; }
            if (kind == LineKind.Road)
            {
                roadOwner[t] = NeutralPipe;
                roadProgress[t] = Data.Roads.BuildTimePerTile;
                roadHp[t] = Fix.FromInt(Data.Roads.Hp);
                int x = t % Map.Width, y = t / Map.Width;
                if (Map.IsHill(x, y) && !Map.IsCut(x, y)) Map.OpenCut(x, y); // a steep road: the way up is open for good
                return;
            }
            wallOwner[t] = NeutralPipe;
            wallProgress[t] = Data.Walls.BuildTimePerTile;
            wallHp[t] = Fix.FromInt(Data.Walls.Hp);
            Map.SetBlocked(t % Map.Width, t / Map.Width, 1, 1, true);
        }

        void DestroyRoad(int t)
        {
            UnlinkDiagonals(LineKind.Road, t);
            roadOwner[t] = -1;
            roadProgress[t] = Fix.Zero;
            roadHp[t] = Fix.Zero;
            PipeVersion++;
            RecentDeaths.Add(new DeathEvent { Tick = Tick, Position = Map.TileCenter(t % Map.Width, t / Map.Width), WasBuilding = false, Size = 0 });
        }

        void DestroyWall(int t)
        {
            UnlinkDiagonals(LineKind.Wall, t);
            wallOwner[t] = -1;
            wallProgress[t] = Fix.Zero;
            wallHp[t] = Fix.Zero;
            Map.SetBlocked(t % Map.Width, t / Map.Width, 1, 1, false);
            PipeVersion++;
            RecentDeaths.Add(new DeathEvent { Tick = Tick, Position = Map.TileCenter(t % Map.Width, t / Map.Width), WasBuilding = false, Size = 0 });
        }

        /// <summary>Scrap a scavenger hands over to start each wall tile.</summary>
        public int WallTileCost => Data.Walls.CostPerTile[Data.Resource("scrap").Index];

        /// <summary>
        /// Walls and gates are paid from the builder's own load. Returns Working while the scavenger is (or has just
        /// gone) off to fill up with scrap from the nearest scrap it can harvest, Unreachable if there's none to be
        /// had, and JobFinished (meaning: carry on building) when it has at least <paramref name="need"/> in hand.
        /// </summary>
        PipeWork EnsureScrap(SimUnit unit, int need)
        {
            if (need <= 0) return PipeWork.JobFinished;
            var scrap = Data.Resource("scrap");
            bool hasEnough = unit.CargoType == scrap && unit.Cargo >= need;
            if (hasEnough && !unit.FetchingScrap) return PipeWork.JobFinished;

            // Fetch: fill right up (so one trip pays for several tiles), from the nearest scrap.
            ResourceNode node = null;
            Fix best = Fix.MaxValue;
            foreach (var n in nodes)
            {
                if (n.Resource != scrap || !unit.Type.CanHarvest(n.Type)) continue;
                Fix d = FixVec2.SqrDistance(unit.Position, n.Center);
                if (d < best) { best = d; node = n; }
            }
            if (node == null) { unit.FetchingScrap = false; return hasEnough ? PipeWork.JobFinished : PipeWork.Unreachable; }
            unit.FetchingScrap = true;
            if (!InReach(unit, node.X, node.Y, node.Width, node.Height))
                return StepToward(unit, node.X, node.Y, node.Width, node.Height) ? PipeWork.Working : PipeWork.Unreachable;

            unit.Working = true;
            FaceToward(unit, node.Center);
            if (unit.CargoType != scrap) { unit.Cargo = 0; unit.CargoType = scrap; }
            Fix perUnit = node.Type.GatherTime / node.Type.Carry;
            unit.GatherProgress += TickDuration;
            while (unit.GatherProgress >= perUnit && unit.Cargo < node.Type.Carry && (node.Endless || node.Amount > 0))
            {
                unit.GatherProgress -= perUnit;
                unit.Cargo++;
                if (!node.Endless) node.Amount--;
            }
            if (!node.Endless && node.Amount <= 0) RemoveNode(node);
            if (unit.Cargo >= node.Type.Carry) unit.FetchingScrap = false; // full: back to the wall or gate
            return PipeWork.Working;
        }

        // ---------- Movement ----------

        /// <summary>How far a unit moves this tick: faster on a finished road (ground units only).</summary>
        Fix StepOf(SimUnit unit)
        {
            Fix step = UpgradedSpeed(unit) * TickDuration;
            if (unit.Type.Flying) return step;
            Map.WorldToTile(unit.Position, out int tx, out int ty);
            return Map.InBounds(tx, ty) && RoadFinished(ty * Map.Width + tx) ? step * Data.Roads.Speed : step;
        }

        // ---------- Hash ----------

        void MixLines(ref ulong h)
        {
            for (int i = 0; i < roadOwner.Length; i++)
            {
                if (roadOwner[i] >= 0) { Mix(ref h, i); Mix(ref h, roadOwner[i]); Mix(ref h, roadProgress[i].Raw); Mix(ref h, roadHp[i].Raw); }
                if (wallOwner[i] >= 0) { Mix(ref h, -i); Mix(ref h, wallOwner[i]); Mix(ref h, wallProgress[i].Raw); Mix(ref h, wallHp[i].Raw); }
            }
        }
    }
}

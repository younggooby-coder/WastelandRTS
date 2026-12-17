using System.Collections.Generic;

namespace Wasteland.Sim
{
    /// <summary>
    /// A simple build-order bot for one player, used by the economy test (and a starting point for the real AI
    /// in Phase 5). It only looks at the world and issues commands, exactly like a human player, so everything it
    /// does is recorded in replays. Build order:
    ///   1. Every worker gathers; the depository keeps training workers (rallied onto the scrap) up to TargetWorkers.
    ///   2. A factory, placed touching the base so it joins its network.
    ///   3. A refinery on the base's second gas deposit, with a pipe run to it.
    ///   4. Vehicles from the factory; another windmill whenever the network is short of power.
    /// With AttackWaves on (the sandbox's computer opponent), it also fights:
    ///   - when enough idle vehicles have gathered, they attack-move on the enemy depository (each wave bigger);
    ///   - when enemies come near its depository, every idle vehicle goes to meet them.
    /// </summary>
    public sealed class ScriptedPlayer
    {
        public const int TargetWorkers = 12;

        /// <summary>Send attack waves and defend the base (the computer opponent). Off for the economy test.</summary>
        public bool AttackWaves;
        int waveSize = 6;
        public int WavesSent { get; private set; }

        public readonly int Player;
        readonly SimWorld world;
        readonly GameData data;
        readonly BuildingArchetype windmill, factory, refinery;
        int sequence;
        int nextThink;

        /// <summary>What it has decided to do so far, for the report.</summary>
        public readonly List<string> Log = new List<string>();

        /// <param name="sequenceBase">Where its command numbers start, so they never collide with a human
        /// issuing commands for the same player (commands are ordered by player, then sequence).</param>
        public ScriptedPlayer(SimWorld world, int player, int sequenceBase = 0)
        {
            this.world = world;
            Player = player;
            sequence = sequenceBase;
            data = world.Data;
            windmill = data.Building("windmill");
            factory = data.Building("factory");
            refinery = data.Building(data.Source("gas_deposit").ExtractorKey);
        }

        /// <summary>Call once per tick before world.Step(). Thinks twice a second.</summary>
        public void Update()
        {
            if (world.Tick < nextThink) return;
            nextThink = world.Tick + SimWorld.TicksPerSecond / 2;

            var hq = Headquarters();
            if (hq == null) return;
            var net = world.NetworkOf(hq);
            if (net == null) return;

            if (world.Tick == 0) Rally(hq);
            PutIdleWorkersToWork(hq);
            TrainWorkers(hq, net);

            int factories = Count(factory, false), refineries = Count(refinery, false);
            bool sitePending = HasUnfinished();

            if (!sitePending)
            {
                if (factories < 1) { if (Build(factory, net, hq)) Note("placed factory"); }
                else if (refineries < 2) { if (BuildRefinery(net, hq)) Note("placed refinery on the second gas deposit"); }
                else if (net.PowerRatio < Fix.One) { if (Build(windmill, net, hq)) Note("placed another windmill (power short)"); }
            }

            if (!HasUnpaidSite()) TrainVehicles(net); // save up for the building first
            if (AttackWaves) Fight(hq);
        }

        void Fight(SimBuilding hq)
        {
            var idleArmy = new List<int>();
            foreach (var u in world.Units)
                if (u.Owner == Player && u.Type.HasWeapon && !u.HasOrders) idleArmy.Add(u.Id);
            if (idleArmy.Count == 0) return;

            // Defend: an enemy close to the depository brings every idle vehicle.
            foreach (var u in world.Units)
            {
                if (world.AreAllies(u.Owner, Player) || !u.Type.HasWeapon) continue;
                if (FixVec2.SqrDistance(u.Position, hq.Center) > Fix.FromInt(40 * 40) || !world.IsVisible(Player, u.Position)) continue;
                Stamp(SimCommand.AttackMove(Player, idleArmy, u.Position));
                return;
            }

            // Attack: once the wave is big enough, go for the enemy depository.
            if (idleArmy.Count < waveSize) return;
            // The nearest enemy depository (with several enemies, the closest one first).
            SimBuilding target = null;
            Fix best = Fix.MaxValue;
            foreach (var b in world.Buildings)
            {
                if (world.AreAllies(b.Owner, Player) || b.Store == null) continue;
                Fix d = FixVec2.SqrDistance(b.Center, hq.Center);
                if (d < best) { best = d; target = b; }
            }
            if (target == null) return;
            Stamp(SimCommand.AttackMove(Player, idleArmy, target.Center));
            WavesSent++;
            Note("attack wave " + WavesSent + " (" + idleArmy.Count + " vehicles)");
            if (waveSize < 16) waveSize += 2;
        }

        void Note(string what) => Log.Add(Time() + " " + what);
        string Time()
        {
            int s = world.Tick / SimWorld.TicksPerSecond;
            return (s / 60) + ":" + (s % 60).ToString("00");
        }

        SimCommand Stamp(SimCommand c)
        {
            c.Tick = world.Tick + 2;
            c.Sequence = sequence++;
            world.Enqueue(c);
            return c;
        }

        SimBuilding Headquarters()
        {
            foreach (var b in world.Buildings) if (b.Owner == Player && b.IsComplete && b.Store != null) return b;
            return null;
        }

        int Count(BuildingArchetype type, bool completeOnly)
        {
            int n = 0;
            foreach (var b in world.Buildings) if (b.Owner == Player && b.Type == type && (b.IsComplete || !completeOnly)) n++;
            return n;
        }

        bool HasUnpaidSite()
        {
            foreach (var b in world.Buildings) if (b.Owner == Player && !b.Paid) return true;
            return false;
        }

        bool HasUnfinished()
        {
            foreach (var b in world.Buildings) if (b.Owner == Player && !b.IsComplete) return true;
            foreach (var j in world.PipeJobs) if (j.Owner == Player) return true;
            return false;
        }

        List<SimUnit> Workers(bool idleOnly)
        {
            var list = new List<SimUnit>();
            foreach (var u in world.Units) if (u.Owner == Player && u.IsWorker && (!idleOnly || !u.HasOrders)) list.Add(u);
            return list;
        }

        ResourceNode NearestWreck(FixVec2 from, UnitArchetype worker)
        {
            ResourceNode best = null;
            Fix bestDistance = Fix.MaxValue;
            foreach (var n in world.Nodes)
            {
                if (!worker.CanHarvest(n.Type)) continue;
                // Spread workers out: count how many are already on this one.
                int busy = 0;
                foreach (var u in world.Units)
                    if (u.Owner == Player && u.CurrentOrder != null && u.CurrentOrder.Type == OrderType.Gather && u.CurrentOrder.TargetId == n.Id) busy++;
                Fix d = FixVec2.SqrDistance(from, n.Center) + Fix.FromInt(busy * busy * 60);
                if (d < bestDistance) { bestDistance = d; best = n; }
            }
            return best;
        }

        void Rally(SimBuilding hq)
        {
            var node = NearestWreck(hq.Center, data.WorkerType);
            if (node != null) Stamp(SimCommand.SetRally(Player, new[] { hq.Id }, node.Center, node.Id));
        }

        void PutIdleWorkersToWork(SimBuilding hq)
        {
            foreach (var w in Workers(true))
            {
                var node = NearestWreck(w.Position, w.Type);
                if (node != null) Stamp(SimCommand.Gather(Player, new[] { w.Id }, node.Id));
            }
        }

        void TrainWorkers(SimBuilding hq, PowerNetwork net)
        {
            int workers = Workers(false).Count, queued = 0;
            foreach (var t in hq.Queue) if (t.IsWorker) queued++;
            if (workers + queued < TargetWorkers && hq.Queue.Count < 2 && net.CanAfford(data.WorkerType.Cost))
                Stamp(SimCommand.Train(Player, hq.Id, data.WorkerType.TypeId));
        }

        void TrainVehicles(PowerNetwork net)
        {
            foreach (var b in world.Buildings)
            {
                if (b.Owner != Player || b.Type != factory || !b.IsComplete || b.Queue.Count >= 2) continue;
                var bnet = world.NetworkOf(b);
                if (bnet == null) continue;
                // Alternate bikes and trucks every 10 seconds.
                var type = b.Type.Trains[(world.Tick / 200) % b.Type.Trains.Count];
                if (bnet.CanAfford(type.Cost)) Stamp(SimCommand.Train(Player, b.Id, type.TypeId));
            }
        }

        /// <summary>The worker nearest a point (not one carrying cargo, if possible).</summary>
        SimUnit PickBuilder(FixVec2 near)
        {
            SimUnit best = null;
            Fix bestDistance = Fix.MaxValue;
            foreach (var w in Workers(false))
            {
                Fix d = FixVec2.SqrDistance(w.Position, near) + (w.Cargo > 0 ? Fix.FromInt(400) : Fix.Zero);
                if (d < bestDistance) { bestDistance = d; best = w; }
            }
            return best;
        }

        /// <summary>Places a building one tile away from one already in the network (buildings need a tile of gap);
        /// placing it lays the one-tile pipe across the gap automatically.</summary>
        bool Build(BuildingArchetype type, PowerNetwork net, SimBuilding hq)
        {
            if (!net.CanAfford(type.Cost)) return false;
            if (!FindSpotBeside(net, type, hq.Center, out int x, out int y)) return false;

            var spot = new FixVec2(MapGrid.TileSize * x, MapGrid.TileSize * y);
            var builder = PickBuilder(spot);
            if (builder == null) return false;
            Stamp(SimCommand.PlaceBuilding(Player, new[] { builder.Id }, type.TypeId, x, y));
            return true;
        }

        const int Gap = 1;

        bool FindSpotBeside(PowerNetwork net, BuildingArchetype type, FixVec2 center, out int bestX, out int bestY)
        {
            bestX = bestY = 0;
            Fix bestDistance = Fix.MaxValue;
            foreach (var b in net.Buildings)
            {
                // Every position where the new footprint faces an edge of b across exactly one tile of gap.
                for (int x = b.X - type.Width - Gap; x <= b.X + b.Width + Gap; x++)
                {
                    for (int y = b.Y - type.Height - Gap; y <= b.Y + b.Height + Gap; y++)
                    {
                        bool facesX = (x + type.Width + Gap == b.X || x == b.X + b.Width + Gap) && y + type.Height > b.Y && y < b.Y + b.Height;
                        bool facesY = (y + type.Height + Gap == b.Y || y == b.Y + b.Height + Gap) && x + type.Width > b.X && x < b.X + b.Width;
                        if (!facesX && !facesY) continue;
                        if (!world.CanPlaceBuilding(Player, type, x, y) || NearResources(x, y, type)) continue;
                        Fix d = FixVec2.SqrDistance(center, new FixVec2(MapGrid.TileSize * x, MapGrid.TileSize * y));
                        if (d >= bestDistance) continue;
                        if (world.FindPipeRoute(Player, x, y, type.Width, type.Height) == null) continue; // must be able to pipe it in
                        bestDistance = d; bestX = x; bestY = y;
                    }
                }
            }
            return bestDistance != Fix.MaxValue;
        }

        /// <summary>Don't wall in the scrap fields or the free gas deposit.</summary>
        bool NearResources(int x, int y, BuildingArchetype type)
        {
            foreach (var n in world.Nodes)
            {
                if (n.OccupiedBy != 0) continue;
                if (x - 1 < n.X + n.Width && n.X < x + type.Width + 1 && y - 1 < n.Y + n.Height && n.Y < y + type.Height + 1) return true;
            }
            return false;
        }

        bool BuildRefinery(PowerNetwork net, SimBuilding hq)
        {
            // The free deposit nearest the depository.
            ResourceNode deposit = null;
            Fix bestDistance = Fix.MaxValue;
            foreach (var n in world.Nodes)
            {
                if (n.Type != refinery.BuiltOn || n.OccupiedBy != 0) continue;
                Fix d = FixVec2.SqrDistance(hq.Center, n.Center);
                if (d < bestDistance) { bestDistance = d; deposit = n; }
            }
            if (deposit == null) return false;

            // Where the refinery goes: centred on the deposit if it fits, otherwise any spot that still covers it.
            int rx = deposit.X - (refinery.Width - deposit.Width) / 2, ry = deposit.Y - (refinery.Height - deposit.Height) / 2;
            if (!world.CanPlaceBuilding(Player, refinery, rx, ry))
            {
                bool found = false;
                for (int ox = 0; ox <= refinery.Width - deposit.Width && !found; ox++)
                    for (int oy = 0; oy <= refinery.Height - deposit.Height && !found; oy++)
                        if (world.CanPlaceBuilding(Player, refinery, deposit.X - ox, deposit.Y - oy)) { rx = deposit.X - ox; ry = deposit.Y - oy; found = true; }
                if (!found) return false;
            }

            // Placing it lays the shortest pipe back to the network too (auto-pipe), paid for together.
            var route = world.FindPipeRoute(Player, rx, ry, refinery.Width, refinery.Height);
            if (route == null) return false;
            var pipeCost = world.PipeCost(route.Count);
            var total = new ResourceCost(data.Resources.Count);
            for (int r = 0; r < total.Amounts.Length; r++) total.Amounts[r] = refinery.Cost[r] + pipeCost[r];
            if (!net.CanAfford(total)) return false;

            var builder = PickBuilder(deposit.Center);
            if (builder == null) return false;
            Stamp(SimCommand.PlaceBuilding(Player, new[] { builder.Id }, refinery.TypeId, rx, ry));
            return true;
        }
    }
}

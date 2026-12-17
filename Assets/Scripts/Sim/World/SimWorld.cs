using System;
using System.Collections.Generic;

namespace Wasteland.Sim
{
    public enum Scenario
    {
        Sandbox = 0,       // full bases: depository, windmill, refinery, workers, a few vehicles
        CityCrossing = 1   // Phase 1 gate: 200 units on player 0 to send across the ruined city (no bases)
    }

    /// <summary>Everything needed to rebuild the same starting world on another machine or from a replay.</summary>
    [Serializable]
    public struct MatchSetup
    {
        public int Seed;
        public int MapWidth;       // tiles
        public int MapHeight;      // tiles
        public Scenario Scenario;
        public MapType MapType;    // which generator builds the map (0 = Ruins, so older setups and replays read the same)
        public int Players;        // how many players (2-24); 0 = 2, so older setups and replays read the same
        public int[] Teams;        // team of each player (null = everyone on their own: a free-for-all)
        public bool SharedVision;  // teammates see what each other's units and buildings see
        public bool[] Computer;    // which players the computer plays (bots run identically on every machine);
                                   // null = player 1 in a two-player match (the old sandbox opponent)

        /// <summary>Players in the match (at least 2).</summary>
        public int PlayerCount => Players < 2 ? 2 : Players;

        /// <summary>A player's team (its own index when no teams are set).</summary>
        public int TeamOf(int player) => Teams != null && player >= 0 && player < Teams.Length ? Teams[player] : player;

        /// <summary>A sandbox match; size is the map's tiles per side (GameData [map] sandbox_size).</summary>
        public static MatchSetup Sandbox(int seed, int size, MapType mapType = MapType.Ruins) =>
            new MatchSetup { Seed = seed, MapWidth = size, MapHeight = size, Scenario = Scenario.Sandbox, MapType = mapType };

        public static MatchSetup CityCrossing(int seed) =>
            new MatchSetup { Seed = seed, MapWidth = 128, MapHeight = 128, Scenario = Scenario.CityCrossing };
    }

    /// <summary>Counters for testing and the debug panel. Part of the state hash.</summary>
    public struct WorldStats
    {
        public int OrdersCompleted;
        public int OrdersAbandoned;  // gave up: stuck for a long time, or the goal can't be reached
    }

    /// <summary>
    /// The game rules. Advances in fixed ticks (TicksPerSecond), knows nothing about Unity, rendering or input,
    /// and only changes through commands. Given the same MatchSetup, the same GameData and the same commands,
    /// every run produces the same state on every machine - ComputeHash() is how that is checked.
    /// Split across files: Movement (steering, crowds, walls), Economy (workers, buildings, pipes, networks).
    /// </summary>
    public sealed partial class SimWorld
    {
        public const int TicksPerSecond = 20;
        public static readonly Fix TickDuration = Fix.Ratio(1, TicksPerSecond);

        /// <summary>A state hash is stored every this many ticks so a replay can tell where two runs split apart.</summary>
        public const int CheckpointInterval = TicksPerSecond;

        /// <summary>Most players the simulation supports (bases round the edge of a big enough map).</summary>
        public const int MaxPlayers = MapGrid.MaxPlayers;
        public const int CrossingUnitCount = 200;

        /// <summary>Players in this match.</summary>
        public readonly int PlayerCount;

        /// <summary>A player's team. Players on the same team are allies: they don't fight, and may share vision,
        /// upgrades and resources (see the Allies section in Economy).</summary>
        public int TeamOf(int player) => Setup.TeamOf(player);
        public bool AreAllies(int a, int b) => a == b || TeamOf(a) == TeamOf(b);

        public readonly MatchSetup Setup;
        public readonly GameData Data;
        public readonly MapGrid Map;
        public readonly Pathfinder Pathfinder;
        public readonly DeterministicRandom Random;
        public readonly PlayerState[] Players;
        public WorldStats Stats;

        /// <summary>Number of ticks that have run. Tick N's commands run during the (N+1)th Step().</summary>
        public int Tick { get; private set; }

        readonly List<SimUnit> units = new List<SimUnit>();             // always sorted by Id
        readonly Dictionary<int, SimUnit> unitsById = new Dictionary<int, SimUnit>();
        readonly Dictionary<int, List<SimCommand>> pending = new Dictionary<int, List<SimCommand>>();
        readonly List<SimCommand> executed = new List<SimCommand>();
        readonly SortedDictionary<int, ulong> checkpoints = new SortedDictionary<int, ulong>();
        readonly SpatialGrid grid;
        int nextEntityId = 1;   // units, buildings, resource nodes and pipe jobs share one id sequence
        int nextGroupId = 1;

        public IReadOnlyList<SimUnit> Units => units;
        public IReadOnlyList<SimCommand> ExecutedCommands => executed;
        public IReadOnlyDictionary<int, ulong> Checkpoints => checkpoints;

        public SimWorld(MatchSetup setup, GameData data)
        {
            Setup = setup;
            Data = data;
            PlayerCount = setup.PlayerCount > MaxPlayers ? MaxPlayers : setup.PlayerCount;
            Players = new PlayerState[PlayerCount];
            Defeated = new bool[PlayerCount];
            Resigned = new bool[PlayerCount];
            bool bases = setup.Scenario == Scenario.Sandbox;
            var deposit = data.Source("gas_deposit");
            var sulfur = data.Sources.Find(x => x.Key == "sulfur_site");
            var rad = data.Sources.Find(x => x.Key == "radioactive_site");
            // More players need a bigger map to fit every base round the edge.
            int minSide = PlayerCount > 2 ? MapGrid.MinSizeFor(PlayerCount, setup.MapType) : 0;
            int mapW = setup.MapWidth < minSide ? minSide : setup.MapWidth;
            int mapH = setup.MapHeight < minSide ? minSide : setup.MapHeight;
            Map = MapGrid.Generate(setup.Seed, mapW, mapH,
                bases ? data.Start.FieldWrecks : 0, bases ? data.Start.ExpansionDeposits : 0, deposit.Width,
                bases && sulfur != null ? data.Start.BaseSulfurSites : 0, bases && sulfur != null ? data.Start.ExpansionSulfurSites : 0,
                sulfur != null ? sulfur.Width : 3, bases ? setup.MapType : MapType.Ruins,
                bases && rad != null ? data.Start.BaseRadioactiveSites : 0, bases && rad != null ? data.Start.ExpansionRadioactiveSites : 0,
                rad != null ? rad.Width : 3, PlayerCount, setup.Teams);
            Pathfinder = new Pathfinder(Map);
            Random = new DeterministicRandom(setup.Seed ^ 0x5EED);
            grid = new SpatialGrid(Map.WorldWidth, Map.WorldHeight);
            pipeOwner = new int[Map.Width * Map.Height];
            pipeProgress = new Fix[Map.Width * Map.Height];
            buildingAt = new int[Map.Width * Map.Height];
            tileNetwork = new int[PlayerCount][];
            for (int p = 0; p < PlayerCount; p++) tileNetwork[p] = new int[Map.Width * Map.Height];
            InitLines();
            for (int i = 0; i < pipeOwner.Length; i++) pipeOwner[i] = -1;
            for (int p = 0; p < PlayerCount; p++) Players[p] = new PlayerState(p, data.Resources.Count) { Researched = new bool[data.Research.Count] };

            CreateResourceNodes();
            if (bases) SetUpBases();
            else SpawnCrossingArmy();
            RebuildNetworks();
            InitVision();

            checkpoints[0] = ComputeHash();
        }

        // ---------- Units ----------

        public bool TryGetUnit(int id, out SimUnit unit) => unitsById.TryGetValue(id, out unit);

        SimUnit SpawnUnit(int owner, UnitArchetype type, FixVec2 position)
        {
            var unit = new SimUnit(nextEntityId++, owner, type, position);
            units.Add(unit); // ids only grow, so the list stays sorted
            unitsById.Add(unit.Id, unit);
            return unit;
        }

        void SpawnCrossingArmy()
        {
            var bike = Data.Unit("scout_bike");
            var truck = Data.Unit("gun_truck");
            FixVec2 start = Map.StartPositions[0];
            int cols = 1;
            while (cols * cols < CrossingUnitCount) cols++;
            Fix spacing = Fix.FromInt(2);
            Fix half = spacing * (cols - 1) / 2;
            for (int i = 0; i < CrossingUnitCount; i++)
            {
                var offset = new FixVec2(spacing * (i % cols) - half, spacing * (i / cols) - half);
                SpawnUnit(0, i % 3 == 0 ? bike : truck, start + offset);
            }
        }

        // ---------- Commands ----------

        /// <summary>
        /// Schedules a command for command.Tick. Returns false (and ignores it) if that tick has already run:
        /// in a networked game that would be a desync, so the issuer must always schedule ahead.
        /// </summary>
        public bool Enqueue(SimCommand command)
        {
            if (command == null || command.Tick < Tick) return false;
            if (!pending.TryGetValue(command.Tick, out var list))
            {
                list = new List<SimCommand>();
                pending.Add(command.Tick, list);
            }
            list.Add(command);
            return true;
        }

        static int CompareCommands(SimCommand a, SimCommand b)
        {
            int c = a.Player.CompareTo(b.Player);
            return c != 0 ? c : a.Sequence.CompareTo(b.Sequence);
        }

        void ExecutePendingCommands()
        {
            if (!pending.TryGetValue(Tick, out var list)) return;
            pending.Remove(Tick);

            // The order commands arrived in can differ between machines; this order can't.
            list.Sort(CompareCommands);
            foreach (var command in list)
            {
                if (command.Player >= 0 && command.Player < PlayerCount && Resigned[command.Player]) continue; // out of the match
                Execute(command);
                executed.Add(command);
            }
        }

        void Execute(SimCommand command)
        {
            switch (command.Type)
            {
                case CommandType.Move: IssueGroupOrder(OwnedUnits(command), command.Target, OrderType.Move, command.Queued); break;
                case CommandType.AttackMove: IssueGroupOrder(OwnedUnits(command), command.Target, OrderType.AttackMove, command.Queued); break;
                case CommandType.Stop:
                    foreach (var unit in OwnedUnits(command)) ClearOrders(unit);
                    break;
                case CommandType.Gather: OrderGather(command); break;
                case CommandType.PlaceBuilding: PlaceBuilding(command); break;
                case CommandType.BuildPipe: PlacePipe(command); break;
                case CommandType.Construct: OrderConstruct(command); break;
                case CommandType.Train: Train(command); break;
                case CommandType.CancelTrain: CancelTrain(command); break;
                case CommandType.SetRally: SetRally(command); break;
                case CommandType.ReturnCargo: OrderReturnCargo(command); break;
                case CommandType.Attack: OrderAttack(command); break;
                case CommandType.Repair: OrderRepair(command); break;
                case CommandType.CancelBuild: CancelBuild(command); break;
                case CommandType.SendResources:
                    SendResources(command);
                    break;
                case CommandType.Research:
                    Research(command);
                    break;
                case CommandType.Resign:
                    Resign(command.Player);
                    break;
                case CommandType.Cheat:
                    Players[command.Player].CheatInstantBuild = (command.Param & 1) != 0;
                    Players[command.Player].CheatFree = (command.Param & 2) != 0;
                    break;
                case CommandType.HoldPosition:
                    foreach (var unit in OwnedUnits(command)) { ClearOrders(unit); unit.Holding = true; }
                    break;
            }
        }

        List<SimUnit> OwnedUnits(SimCommand command)
        {
            var result = new List<SimUnit>();
            foreach (int id in command.UnitIds)
                if (unitsById.TryGetValue(id, out var unit) && unit.Owner == command.Player)
                    result.Add(unit);
            return result;
        }

        static void ClearOrders(SimUnit unit)
        {
            unit.Orders.Clear();
            unit.Engaged = false;
            unit.Working = false;
            unit.StuckTicks = 0;
            unit.GatherProgress = Fix.Zero;
            unit.UnloadProgress = Fix.Zero;
            unit.TargetId = 0;
            unit.HasGuard = false;
            unit.Holding = false;
        }

        static void GiveOrder(SimUnit unit, UnitOrder order, bool queued)
        {
            if (!queued) ClearOrders(unit);
            unit.Orders.Add(order);
            unit.HasGuard = false; // it'll pick a new spot to guard when it next goes idle
        }

        /// <summary>
        /// Gives every unit in the group an order to the same goal tile (so they share one flow field),
        /// each with its own spot in a loose square formation around the target point.
        /// </summary>
        void IssueGroupOrder(List<SimUnit> group, FixVec2 target, OrderType type, bool queued)
        {
            if (group.Count == 0) return;

            Map.WorldToTile(target, out int clickX, out int clickY);
            int owner = group[0].Owner;
            if (!Pathfinder.NearestWalkable(clickX, clickY, out int goalX, out int goalY, owner)) return;
            FlowField field = Pathfinder.GetField(goalX, goalY, owner);

            // Clicked on a ruin: centre the formation on the open ground next to it instead.
            FixVec2 center = goalX == clickX && goalY == clickY ? target : Map.TileCenter(goalX, goalY);

            int cols = 1;
            while (cols * cols < group.Count) cols++;
            Fix spacing = Fix.FromInt(2);
            Fix half = spacing * (cols - 1) / 2;
            Fix groupRadius = half * 3 / 2 + spacing * 2;
            int groupId = nextGroupId++;

            for (int i = 0; i < group.Count; i++)
            {
                var slot = center + new FixVec2(spacing * (i % cols) - half, spacing * (i / cols) - half);
                Map.WorldToTile(slot, out int sx, out int sy);
                if (!field.Reaches(sx, sy)) slot = Map.TileCenter(goalX, goalY);

                GiveOrder(group[i], new UnitOrder
                {
                    Type = type, Target = slot, GoalX = goalX, GoalY = goalY, GroupId = groupId, GroupRadius = groupRadius
                }, queued);
            }
        }

        // ---------- Tick ----------

        /// <summary>Advances the world by one tick.</summary>
        public void Step()
        {
            ExecutePendingCommands();
            if (networksDirty) RebuildNetworks();

            foreach (var unit in units) unit.PreviousPosition = unit.Position;
            grid.Build(units);

            UpdateCombat();
            UpdateWorkers();
            MoveUnits();
            Separate();
            ResolveWallsAndProgress();
            RemoveDead();
            UpdateBuildings();

            Tick++;
            if (Tick % CheckpointInterval == 0) checkpoints[Tick] = ComputeHash();
        }

        // ---------- Hash ----------

        /// <summary>
        /// A fingerprint of the whole game state. Two machines (or a game and its replay) with the same hash at
        /// the same tick are in sync. Add every new piece of simulation state here as it is created.
        /// </summary>
        public ulong ComputeHash()
        {
            ulong h = 14695981039346656037UL; // FNV-1a 64-bit
            Mix(ref h, Tick);
            Mix(ref h, (long)Random.State);
            Mix(ref h, (long)Data.Hash);
            Mix(ref h, nextEntityId);
            Mix(ref h, nextGroupId);
            Mix(ref h, Map.Version);
            Mix(ref h, Stats.OrdersCompleted);
            Mix(ref h, Stats.OrdersAbandoned);
            for (int p = 0; p < PlayerCount; p++) foreach (bool done in Players[p].Researched) Mix(ref h, done ? 1 : 0);
            Mix(ref h, Winner);
            foreach (bool d in Defeated) Mix(ref h, d ? 1 : 0);
            foreach (bool r in Resigned) Mix(ref h, r ? 1 : 0);

            foreach (var p in Players)
            {
                foreach (int v in p.Gathered) Mix(ref h, v);
                foreach (int v in p.Spent) Mix(ref h, v);
                Mix(ref h, p.UnitsTrained);
                Mix(ref h, (p.CheatInstantBuild ? 1 : 0) | (p.CheatFree ? 2 : 0));
                Mix(ref h, p.BuildingsCompleted);
            }

            Mix(ref h, units.Count);
            foreach (var u in units)
            {
                Mix(ref h, u.Id);
                Mix(ref h, u.Owner);
                Mix(ref h, u.Type.TypeId);
                Mix(ref h, u.Position.X.Raw);
                Mix(ref h, u.Position.Y.Raw);
                Mix(ref h, u.Facing.X.Raw);
                Mix(ref h, u.Facing.Y.Raw);
                Mix(ref h, u.HealTargetId);
                if (u.UpgradeLevels != null) foreach (int lv in u.UpgradeLevels) Mix(ref h, lv);
                Mix(ref h, u.Engaged ? 1 : 0);
                Mix(ref h, u.AimTime.Raw);
                Mix(ref h, u.Working ? 1 : 0);
                Mix(ref h, u.Cargo);
                Mix(ref h, u.CargoType != null ? u.CargoType.Index + 1 : 0);
                Mix(ref h, u.GatherProgress.Raw);
                Mix(ref h, u.UnloadProgress.Raw);
                Mix(ref h, u.TouchedArrivedGroupmate ? 1 : 0);
                Mix(ref h, u.LastGroupId);
                Mix(ref h, u.StuckTicks);
                Mix(ref h, u.Hp.Raw);
                Mix(ref h, u.Cooldown.Raw);
                Mix(ref h, u.TargetId);
                Mix(ref h, u.Chasing ? 1 : 0);
                Mix(ref h, u.HasGuard ? 1 : 0);
                Mix(ref h, u.GuardPosition.X.Raw);
                Mix(ref h, u.GuardPosition.Y.Raw);
                if (u.Holding) Mix(ref h, 0x484F4C44); // only mixed when set, so replays saved before hold existed still match
                Mix(ref h, u.Orders.Count);
                foreach (var o in u.Orders)
                {
                    Mix(ref h, (int)o.Type);
                    Mix(ref h, o.Target.X.Raw);
                    Mix(ref h, o.Target.Y.Raw);
                    Mix(ref h, o.GoalX);
                    Mix(ref h, o.GoalY);
                    Mix(ref h, o.GroupId);
                    Mix(ref h, o.GroupRadius.Raw);
                    Mix(ref h, o.TargetId);
                    if (o.Force) Mix(ref h, 7);
                }
            }

            Mix(ref h, buildings.Count);
            foreach (var b in buildings)
            {
                Mix(ref h, b.Id);
                Mix(ref h, b.Owner);
                Mix(ref h, b.Type.TypeId);
                Mix(ref h, b.X);
                Mix(ref h, b.Y);
                Mix(ref h, b.Researching != null ? b.Researching.Index + 1 : 0);
                Mix(ref h, b.ResearchProgress.Raw);
                Mix(ref h, b.BuildProgress.Raw);
                Mix(ref h, b.IsComplete ? 1 : 0);
                Mix(ref h, b.TrainProgress.Raw);
                Mix(ref h, b.HeadPaid ? 1 : 0);
                Mix(ref h, b.Paid ? 1 : 0);
                if (b.Dumped != null) foreach (int d in b.Dumped) Mix(ref h, d);
                Mix(ref h, b.PipeJobId);
                Mix(ref h, b.ProductionCarry.Raw);
                Mix(ref h, b.HasRally ? 1 : 0);
                Mix(ref h, b.Rally.X.Raw);
                Mix(ref h, b.Rally.Y.Raw);
                Mix(ref h, b.RallyNodeId);
                Mix(ref h, b.NetworkId);
                Mix(ref h, b.Hp.Raw);
                Mix(ref h, b.Cooldown.Raw);
                Mix(ref h, b.TargetId);
                Mix(ref h, b.RepairOwed.Raw);
                Mix(ref h, b.Queue.Count);
                foreach (var q in b.Queue) Mix(ref h, q.TypeId);
                if (b.Store != null) foreach (int v in b.Store) Mix(ref h, v);
            }

            Mix(ref h, nodes.Count);
            foreach (var n in nodes)
            {
                Mix(ref h, n.Id);
                Mix(ref h, n.Amount);
                Mix(ref h, n.Max);
                Mix(ref h, n.OccupiedBy);
            }

            for (int i = 0; i < pipeDiag.Length; i++)
            {
                int links = pipeDiag[i] | (roadDiag[i] << 4) | (wallDiag[i] << 8);
                if (links == 0) continue;
                Mix(ref h, i);
                Mix(ref h, links);
            }

            for (int i = 0; i < pipeOwner.Length; i++)
            {
                if (pipeOwner[i] < 0) continue;
                Mix(ref h, i);
                Mix(ref h, pipeOwner[i]);
                Mix(ref h, pipeProgress[i].Raw);
                Mix(ref h, pipeHp[i].Raw);
            }
            Mix(ref h, pipeJobs.Count);
            foreach (var j in pipeJobs)
            {
                Mix(ref h, j.Id);
                Mix(ref h, j.Tiles.Count);
                Mix(ref h, (int)j.Kind);
            }
            MixLines(ref h);
            return h;
        }

        static void Mix(ref ulong h, long value)
        {
            ulong v = (ulong)value;
            for (int i = 0; i < 8; i++)
            {
                h ^= (v >> (i * 8)) & 0xFF;
                h *= 1099511628211UL;
            }
        }
    }
}

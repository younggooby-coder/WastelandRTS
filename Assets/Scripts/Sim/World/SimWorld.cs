using System;
using System.Collections.Generic;

namespace Wasteland.Sim
{
    public enum Scenario
    {
        Sandbox = 0,       // a dozen units each, free play
        CityCrossing = 1   // Phase 1 gate: 200 units on player 0 to send across the ruined city
    }

    /// <summary>Everything needed to rebuild the same starting world on another machine or from a replay.</summary>
    [Serializable]
    public struct MatchSetup
    {
        public int Seed;
        public int MapWidth;       // tiles
        public int MapHeight;      // tiles
        public int UnitsPerPlayer; // sandbox only
        public Scenario Scenario;

        public static MatchSetup Sandbox(int seed) =>
            new MatchSetup { Seed = seed, MapWidth = 128, MapHeight = 128, UnitsPerPlayer = 12, Scenario = Scenario.Sandbox };

        public static MatchSetup CityCrossing(int seed) =>
            new MatchSetup { Seed = seed, MapWidth = 128, MapHeight = 128, UnitsPerPlayer = 12, Scenario = Scenario.CityCrossing };
    }

    /// <summary>Counters for testing and the debug panel. Part of the state hash.</summary>
    public struct WorldStats
    {
        public int OrdersCompleted;
        public int OrdersAbandoned;  // gave up: stuck for a long time, or the goal can't be reached
    }

    /// <summary>
    /// The game rules. Advances in fixed ticks (TicksPerSecond), knows nothing about Unity, rendering or input,
    /// and only changes through commands. Given the same MatchSetup and the same commands, every run produces
    /// the same state on every machine - ComputeHash() is how that is checked.
    /// Movement lives in SimWorld.Movement.cs.
    /// </summary>
    public sealed partial class SimWorld
    {
        public const int TicksPerSecond = 20;
        public static readonly Fix TickDuration = Fix.Ratio(1, TicksPerSecond);

        /// <summary>A state hash is stored every this many ticks so a replay can tell where two runs split apart.</summary>
        public const int CheckpointInterval = TicksPerSecond;

        public const int PlayerCount = 2;
        public const int CrossingUnitCount = 200;

        public readonly MatchSetup Setup;
        public readonly MapGrid Map;
        public readonly Pathfinder Pathfinder;
        public readonly DeterministicRandom Random;
        public WorldStats Stats;

        /// <summary>Number of ticks that have run. Tick N's commands run during the (N+1)th Step().</summary>
        public int Tick { get; private set; }

        readonly List<SimUnit> units = new List<SimUnit>();         // always sorted by Id
        readonly Dictionary<int, SimUnit> unitsById = new Dictionary<int, SimUnit>();
        readonly Dictionary<int, List<SimCommand>> pending = new Dictionary<int, List<SimCommand>>();
        readonly List<SimCommand> executed = new List<SimCommand>();
        readonly SortedDictionary<int, ulong> checkpoints = new SortedDictionary<int, ulong>();
        readonly SpatialGrid grid;
        int nextUnitId = 1;
        int nextGroupId = 1;

        public IReadOnlyList<SimUnit> Units => units;
        public IReadOnlyList<SimCommand> ExecutedCommands => executed;
        public IReadOnlyDictionary<int, ulong> Checkpoints => checkpoints;

        public SimWorld(MatchSetup setup)
        {
            Setup = setup;
            Map = MapGrid.Generate(setup.Seed, setup.MapWidth, setup.MapHeight);
            Pathfinder = new Pathfinder(Map);
            Random = new DeterministicRandom(setup.Seed ^ 0x5EED);
            grid = new SpatialGrid(Map.WorldWidth, Map.WorldHeight);
            SpawnStartingUnits();
            checkpoints[0] = ComputeHash();
        }

        // ---------- Units ----------

        public bool TryGetUnit(int id, out SimUnit unit) => unitsById.TryGetValue(id, out unit);

        SimUnit Spawn(int owner, UnitArchetype type, FixVec2 position)
        {
            var unit = new SimUnit(nextUnitId++, owner, type, position);
            units.Add(unit); // ids only grow, so the list stays sorted
            unitsById.Add(unit.Id, unit);
            return unit;
        }

        void SpawnStartingUnits()
        {
            for (int player = 0; player < PlayerCount; player++)
            {
                int count = Setup.Scenario != Scenario.CityCrossing ? Setup.UnitsPerPlayer
                          : player == 0 ? CrossingUnitCount : 0; // crossing: nobody waiting at the far corner
                FixVec2 start = Map.StartPositions[player];
                int cols = 1;
                while (cols * cols < count) cols++;
                Fix spacing = Fix.FromInt(2);
                Fix half = spacing * (cols - 1) / 2;

                for (int i = 0; i < count; i++)
                {
                    var offset = new FixVec2(spacing * (i % cols) - half, spacing * (i / cols) - half);
                    var type = i % 3 == 0 ? UnitArchetype.ScoutBike : UnitArchetype.GunTruck;
                    Spawn(player, type, start + offset);
                }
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
                Execute(command);
                executed.Add(command);
            }
        }

        void Execute(SimCommand command)
        {
            switch (command.Type)
            {
                case CommandType.Move: IssueGroupOrder(command, OrderType.Move); break;
                case CommandType.AttackMove: IssueGroupOrder(command, OrderType.AttackMove); break;
                case CommandType.Stop:
                    foreach (var unit in OwnedUnits(command))
                    {
                        unit.Orders.Clear();
                        unit.Engaged = false;
                        unit.StuckTicks = 0;
                    }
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

        /// <summary>
        /// Gives every unit in the command an order to the same goal tile (so they share one flow field),
        /// each with its own spot in a loose square formation around the clicked point.
        /// </summary>
        void IssueGroupOrder(SimCommand command, OrderType type)
        {
            var group = OwnedUnits(command);
            if (group.Count == 0) return;

            Map.WorldToTile(command.Target, out int clickX, out int clickY);
            if (!Pathfinder.NearestWalkable(clickX, clickY, out int goalX, out int goalY)) return;
            FlowField field = Pathfinder.GetField(goalX, goalY);

            // Clicked on a ruin: centre the formation on the open ground next to it instead.
            FixVec2 center = goalX == clickX && goalY == clickY ? command.Target : Map.TileCenter(goalX, goalY);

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

                var order = new UnitOrder
                {
                    Type = type, Target = slot, GoalX = goalX, GoalY = goalY, GroupId = groupId, GroupRadius = groupRadius
                };

                var unit = group[i];
                if (!command.Queued)
                {
                    unit.Orders.Clear();
                    unit.Engaged = false;
                    unit.StuckTicks = 0;
                }
                unit.Orders.Add(order);
            }
        }

        // ---------- Tick ----------

        /// <summary>Advances the world by one tick.</summary>
        public void Step()
        {
            ExecutePendingCommands();

            foreach (var unit in units) unit.PreviousPosition = unit.Position;
            grid.Build(units);

            UpdateEngagement();
            MoveUnits();
            Separate();
            ResolveWallsAndProgress();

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
            Mix(ref h, nextGroupId);
            Mix(ref h, Stats.OrdersCompleted);
            Mix(ref h, Stats.OrdersAbandoned);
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
                Mix(ref h, u.Engaged ? 1 : 0);
                Mix(ref h, u.TouchedArrivedGroupmate ? 1 : 0);
                Mix(ref h, u.LastGroupId);
                Mix(ref h, u.StuckTicks);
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
                }
            }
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

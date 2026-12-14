using System;
using System.Collections.Generic;

namespace Wasteland.Sim
{
    /// <summary>Everything needed to rebuild the same starting world on another machine or from a replay.</summary>
    [Serializable]
    public struct MatchSetup
    {
        public int Seed;
        public int MapWidth;       // tiles
        public int MapHeight;      // tiles
        public int UnitsPerPlayer;

        public static MatchSetup Sandbox(int seed) =>
            new MatchSetup { Seed = seed, MapWidth = 128, MapHeight = 128, UnitsPerPlayer = 12 };
    }

    /// <summary>
    /// The game rules. Advances in fixed ticks (TicksPerSecond), knows nothing about Unity, rendering or input,
    /// and only changes through commands. Given the same MatchSetup and the same commands, every run produces
    /// the same state on every machine - ComputeHash() is how that is checked.
    /// </summary>
    public sealed class SimWorld
    {
        public const int TicksPerSecond = 20;
        public static readonly Fix TickDuration = Fix.Ratio(1, TicksPerSecond);

        /// <summary>A state hash is stored every this many ticks so a replay can tell where two runs split apart.</summary>
        public const int CheckpointInterval = TicksPerSecond;

        public const int PlayerCount = 2;

        public readonly MatchSetup Setup;
        public readonly MapGrid Map;
        public readonly DeterministicRandom Random;

        /// <summary>Number of ticks that have run. Tick N's commands run during the (N+1)th Step().</summary>
        public int Tick { get; private set; }

        readonly List<SimUnit> units = new List<SimUnit>();         // always sorted by Id
        readonly Dictionary<int, SimUnit> unitsById = new Dictionary<int, SimUnit>();
        readonly Dictionary<int, List<SimCommand>> pending = new Dictionary<int, List<SimCommand>>();
        readonly List<SimCommand> executed = new List<SimCommand>();
        readonly SortedDictionary<int, ulong> checkpoints = new SortedDictionary<int, ulong>();
        int nextUnitId = 1;

        public IReadOnlyList<SimUnit> Units => units;
        public IReadOnlyList<SimCommand> ExecutedCommands => executed;
        public IReadOnlyDictionary<int, ulong> Checkpoints => checkpoints;

        public SimWorld(MatchSetup setup)
        {
            Setup = setup;
            Map = MapGrid.Generate(setup.Seed, setup.MapWidth, setup.MapHeight);
            Random = new DeterministicRandom(setup.Seed ^ 0x5EED);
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
                FixVec2 start = Map.StartPositions[player];
                int perRow = 4;
                for (int i = 0; i < Setup.UnitsPerPlayer; i++)
                {
                    var offset = FixVec2.FromInts((i % perRow - perRow / 2) * 3, (i / perRow - 1) * 3);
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
                case CommandType.Move: ExecuteMove(command); break;
                case CommandType.Stop:
                    foreach (var unit in OwnedUnits(command)) unit.HasMoveTarget = false;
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

        /// <summary>Spreads the group into a loose square around the target so they don't all stack on one point.</summary>
        void ExecuteMove(SimCommand command)
        {
            var group = OwnedUnits(command);
            if (group.Count == 0) return;

            int cols = 1;
            while (cols * cols < group.Count) cols++;
            Fix spacing = Fix.FromInt(2);
            Fix half = spacing * (cols - 1) / 2;

            for (int i = 0; i < group.Count; i++)
            {
                var offset = new FixVec2(spacing * (i % cols) - half, spacing * (i / cols) - half);
                FixVec2 target = command.Target + offset;
                if (Map.IsBlocked(target)) target = command.Target;
                group[i].MoveTarget = target;
                group[i].HasMoveTarget = true;
            }
        }

        // ---------- Tick ----------

        /// <summary>Advances the world by one tick.</summary>
        public void Step()
        {
            ExecutePendingCommands();

            foreach (var unit in units)
            {
                unit.PreviousPosition = unit.Position;
                if (unit.HasMoveTarget) MoveUnit(unit);
            }

            Tick++;
            if (Tick % CheckpointInterval == 0) checkpoints[Tick] = ComputeHash();
        }

        /// <summary>
        /// Phase 0 movement: straight line to the target, sliding along walls, stopping when fully blocked.
        /// Phase 1 replaces this with flow-field pathfinding and steering.
        /// </summary>
        void MoveUnit(SimUnit unit)
        {
            FixVec2 delta = unit.MoveTarget - unit.Position;
            Fix distance = delta.Magnitude;
            Fix step = unit.Type.Speed * TickDuration;

            if (distance <= step)
            {
                if (!Map.IsBlocked(unit.MoveTarget)) unit.Position = unit.MoveTarget;
                unit.HasMoveTarget = false;
                return;
            }

            FixVec2 direction = delta / distance;
            FixVec2 next = unit.Position + direction * step;
            unit.Facing = direction;

            if (!Map.IsBlocked(next)) { unit.Position = next; return; }

            // Slide along whichever axis is still open.
            var slideX = new FixVec2(next.X, unit.Position.Y);
            var slideY = new FixVec2(unit.Position.X, next.Y);
            if (direction.X != Fix.Zero && !Map.IsBlocked(slideX)) { unit.Position = slideX; return; }
            if (direction.Y != Fix.Zero && !Map.IsBlocked(slideY)) { unit.Position = slideY; return; }

            unit.HasMoveTarget = false; // stuck: give up until pathfinding exists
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
                Mix(ref h, u.HasMoveTarget ? 1 : 0);
                Mix(ref h, u.MoveTarget.X.Raw);
                Mix(ref h, u.MoveTarget.Y.Raw);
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

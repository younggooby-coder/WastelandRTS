using System.Collections.Generic;
using System.Diagnostics;

namespace Wasteland.Sim
{
    /// <summary>
    /// The Phase 1 gate: 200 units (bikes and trucks mixed) get one move order from their start corner to the
    /// opposite one, straight through the ruined city. Passes when they all get there without jamming,
    /// nobody gives up, the simulation stays well inside its time budget, and the replay reproduces the run.
    /// </summary>
    public static class CityCrossingTest
    {
        public const int MaxSeconds = 150;

        /// <summary>A tick of simulation must take less than this for 60 fps to be realistic (the sim runs 20 ticks/s).</summary>
        public const double TickBudgetMs = 2.0;

        public struct Report
        {
            public bool Passed;
            public int Units, Arrived, Abandoned;
            public double SecondsToAllIdle, SecondsTo95;
            public double AverageTickMs, WorstTickMs;
            public int FieldsBuilt;
            public bool ReplayMatched;
            public string Summary;
        }

        /// <summary>The order the test gives: every player-0 unit to the far start corner.</summary>
        public static SimCommand CreateOrder(SimWorld world)
        {
            var ids = new List<int>();
            foreach (var u in world.Units) if (u.Owner == 0) ids.Add(u.Id);
            return SimCommand.Move(0, ids, world.Map.StartPositions[1]);
        }

        /// <summary>How many player-0 units are standing near the far corner.</summary>
        public static int CountArrived(SimWorld world)
        {
            FixVec2 goal = world.Map.StartPositions[1];
            Fix radius = Fix.FromInt(32);
            int arrived = 0;
            foreach (var u in world.Units)
                if (u.Owner == 0 && !u.HasOrders && FixVec2.SqrDistance(u.Position, goal) <= radius * radius) arrived++;
            return arrived;
        }

        public static Report Run(GameData data, int seed)
        {
            var world = new SimWorld(MatchSetup.CityCrossing(seed), data);
            var order = CreateOrder(world);
            order.Tick = 0;
            order.Sequence = 0;
            world.Enqueue(order);

            int total = order.UnitIds.Length;
            int maxTicks = MaxSeconds * SimWorld.TicksPerSecond;
            int tick95 = -1, tickAll = -1;
            double sumMs = 0, worstMs = 0;
            var watch = new Stopwatch();

            while (world.Tick < maxTicks)
            {
                watch.Restart();
                world.Step();
                double ms = watch.Elapsed.TotalMilliseconds;
                sumMs += ms;
                if (ms > worstMs && world.Tick > 1) worstMs = ms; // tick 1 builds the first flow field

                int idle = 0;
                foreach (var u in world.Units) if (u.Owner == 0 && !u.HasOrders) idle++;
                if (tick95 < 0 && idle * 100 >= total * 95) tick95 = world.Tick;
                if (idle == total) { tickAll = world.Tick; break; }
            }

            var verify = Replay.Parse(Replay.FromWorld(world).ToText()).Verify(data);

            var r = new Report
            {
                Units = total,
                Arrived = CountArrived(world),
                Abandoned = world.Stats.OrdersAbandoned,
                SecondsTo95 = tick95 < 0 ? -1 : tick95 / (double)SimWorld.TicksPerSecond,
                SecondsToAllIdle = tickAll < 0 ? -1 : tickAll / (double)SimWorld.TicksPerSecond,
                AverageTickMs = sumMs / world.Tick,
                WorstTickMs = worstMs,
                FieldsBuilt = world.Pathfinder.FieldsBuilt,
                ReplayMatched = verify.Match
            };

            r.Passed = tickAll >= 0 && r.Arrived * 100 >= total * 98 && r.Abandoned == 0 &&
                       r.AverageTickMs < TickBudgetMs && r.ReplayMatched;

            r.Summary = (r.Passed ? "PASSED" : "FAILED") + " - seed " + seed + ": " + r.Arrived + "/" + total + " arrived, " +
                        r.Abandoned + " gave up. " +
                        (tickAll >= 0 ? "All settled in " + r.SecondsToAllIdle.ToString("0.0") + " s" : "NOT all settled after " + MaxSeconds + " s") +
                        " (95% by " + r.SecondsTo95.ToString("0.0") + " s). Sim " + r.AverageTickMs.ToString("0.00") + " ms/tick avg, " +
                        r.WorstTickMs.ToString("0.00") + " worst (budget " + TickBudgetMs.ToString("0.0") + "). Replay " +
                        (r.ReplayMatched ? "matched." : "DID NOT MATCH: " + verify);
            return r;
        }
    }
}

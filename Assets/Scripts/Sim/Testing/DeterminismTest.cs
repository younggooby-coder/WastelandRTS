using System.Collections.Generic;

namespace Wasteland.Sim
{
    /// <summary>
    /// The Phase 0 gate test: play a long match with random orders from both players, record it,
    /// then re-simulate it from the replay and check every state hash matches. Also round-trips the replay
    /// through its text form, so saving and loading are covered too.
    /// </summary>
    public static class DeterminismTest
    {
        public struct Report
        {
            public bool Passed;
            public string Summary;
            public int Ticks;
            public int Commands;
            public double LiveMilliseconds;
        }

        public static Report Run(GameData data, int seed, int seconds, int ordersPerSecond)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var world = new SimWorld(MatchSetup.Sandbox(seed, data.Map.SandboxSize), data);
            var orders = new DeterministicRandom(seed * 31 + 7);   // separate from the world's own random
            var sequence = new int[SimWorld.PlayerCount];
            int totalTicks = seconds * SimWorld.TicksPerSecond;
            int issued = 0;

            for (int t = 0; t < totalTicks; t++)
            {
                if (orders.Range(0, SimWorld.TicksPerSecond) < ordersPerSecond)
                {
                    int player = orders.Range(0, SimWorld.PlayerCount);
                    var ids = PickUnits(world, player, orders);
                    var target = new FixVec2(
                        Fix.FromRaw(orders.Range(0, (int)world.Map.WorldWidth.Raw)),
                        Fix.FromRaw(orders.Range(0, (int)world.Map.WorldHeight.Raw)));
                    bool queued = orders.Chance(1, 4);
                    int kind = orders.Range(0, 14);
                    SimCommand command;
                    if (kind < 5) command = SimCommand.Move(player, ids, target, queued);
                    else if (kind < 8) command = SimCommand.AttackMove(player, ids, target, queued);
                    else if (kind < 9) command = SimCommand.Stop(player, ids);
                    else if (kind < 11 && world.Nodes.Count > 0)
                        command = SimCommand.Gather(player, ids, world.Nodes[orders.Range(0, world.Nodes.Count)].Id, queued);
                    else if (kind < 13)
                    {
                        // Train something at one of the player's buildings, if it trains anything.
                        SimBuilding trainer = null;
                        foreach (var b in world.Buildings) if (b.Owner == player && b.Type.Trains.Count > 0) { trainer = b; break; }
                        command = trainer == null ? SimCommand.Stop(player, ids)
                            : SimCommand.Train(player, trainer.Id, trainer.Type.Trains[orders.Range(0, trainer.Type.Trains.Count)].TypeId);
                    }
                    else
                    {
                        var windmill = data.Building("windmill");
                        Map(world, target, out int tx, out int ty);
                        command = SimCommand.PlaceBuilding(player, ids, windmill.TypeId, tx, ty, queued);
                    }
                    command.Tick = world.Tick + 2;     // same input delay as live play
                    command.Sequence = sequence[player]++;
                    world.Enqueue(command);
                    issued++;
                }
                world.Step();
            }
            double liveMs = watch.Elapsed.TotalMilliseconds;

            var replay = Replay.Parse(Replay.FromWorld(world).ToText());
            var verify = replay.Verify(data);

            return new Report
            {
                Passed = verify.Match,
                Ticks = totalTicks,
                Commands = issued,
                LiveMilliseconds = liveMs,
                Summary = (verify.Match ? "PASSED" : "FAILED") + " - seed " + seed + ", " + seconds + " s of game (" + totalTicks +
                          " ticks), " + issued + " orders. Live run " + liveMs.ToString("0") + " ms. Replay: " + verify
            };
        }

        static void Map(SimWorld world, FixVec2 p, out int tx, out int ty) => world.Map.WorldToTile(p, out tx, out ty);

        static List<int> PickUnits(SimWorld world, int player, DeterministicRandom rng)
        {
            var ids = new List<int>();
            foreach (var u in world.Units)
                if (u.Owner == player && rng.Chance(1, 2)) ids.Add(u.Id);
            return ids;
        }
    }
}

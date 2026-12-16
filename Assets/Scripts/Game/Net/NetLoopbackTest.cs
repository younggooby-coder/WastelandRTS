using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// Multiplayer self-test, all in one process: a host and a client connect over real TCP on this machine
    /// (localhost), each builds its own world from the handshake, and both players issue random orders at random
    /// moments (moves, attack-moves, stop, hold, gathering, training). Each world only runs a tick once the other
    /// side has finished it, exactly as in a real match. Passes when both reach the end with every checkpoint hash
    /// matching. A second run deliberately corrupts the client's world and checks the desync is caught at the next
    /// checkpoint. Run it from RTS > Run Multiplayer Loopback Test.
    /// </summary>
    public static class NetLoopbackTest
    {
        public sealed class Report
        {
            public bool Passed;
            public string Summary;
        }

        public static Report Run(GameData data, int ticks = 1200, int seed = 7, bool corruptClient = false)
        {
            var report = new Report();
            var watch = Stopwatch.StartNew();
            var host = new LockstepSession(data.Hash);
            var client = new LockstepSession(data.Hash);
            try
            {
                host.Host(0, seed, data.Map.SandboxSize);
                if (host.State == LockstepSession.Phase.Ended) return Fail(report, "host couldn't listen: " + host.Status);
                client.Join("127.0.0.1", host.ListeningPort);

                // Handshake.
                while (host.State != LockstepSession.Phase.Ready || client.State != LockstepSession.Phase.Ready)
                {
                    host.Poll();
                    client.Poll();
                    if (host.State == LockstepSession.Phase.Ended || client.State == LockstepSession.Phase.Ended)
                        return Fail(report, "handshake failed: host '" + host.Status + "', client '" + client.Status + "'");
                    if (watch.ElapsedMilliseconds > 5000) return Fail(report, "handshake timed out");
                    Thread.Sleep(1);
                }
                if (client.Seed != seed) return Fail(report, "client got seed " + client.Seed + ", host chose " + seed);

                var a = new NetMatch(host, new SimWorld(MatchSetup.Sandbox(host.Seed, host.MapSize, host.MapType), data), 2);
                var b = new NetMatch(client, new SimWorld(MatchSetup.Sandbox(client.Seed, client.MapSize, client.MapType), data), 2);
                if (a.World.ComputeHash() != b.World.ComputeHash()) return Fail(report, "the two starting worlds differ");

                var rng = new System.Random(seed);
                int commandsA = 0, commandsB = 0, stalls = 0, corruptedAt = -1;
                long lastProgress = watch.ElapsedMilliseconds;
                while (a.World.Tick < ticks || b.World.Tick < ticks)
                {
                    // Orders at random moments, from both sides, so they land on all sorts of ticks.
                    if (a.World.Tick < ticks - 10 && rng.Next(6) == 0) { RandomOrder(a, rng); commandsA++; }
                    if (b.World.Tick < ticks - 10 && rng.Next(6) == 0) { RandomOrder(b, rng); commandsB++; }

                    // The two sides run unevenly, as two real machines would.
                    bool progressed = false;
                    int stepsA = rng.Next(3), stepsB = rng.Next(3);
                    for (int i = 0; i < stepsA && a.World.Tick < ticks; i++) progressed |= a.TryStep();
                    for (int i = 0; i < stepsB && b.World.Tick < ticks; i++) progressed |= b.TryStep();
                    a.Pump();
                    b.Pump();

                    if (corruptClient && corruptedAt < 0 && b.World.Tick >= 200)
                    {
                        foreach (var u in b.World.Units) { u.Hp -= Fix.One; break; } // a change only the client has
                        corruptedAt = b.World.Tick;
                    }
                    if (a.Desynced || b.Desynced) break;
                    if (a.Problem != null || b.Problem != null) return Fail(report, "protocol problem: " + (a.Problem ?? b.Problem));
                    if (host.State == LockstepSession.Phase.Ended || client.State == LockstepSession.Phase.Ended)
                        return Fail(report, "connection ended: " + host.Status + " / " + client.Status);

                    if (progressed) lastProgress = watch.ElapsedMilliseconds;
                    else
                    {
                        stalls++;
                        Thread.Sleep(0); // let the network threads deliver
                        if (watch.ElapsedMilliseconds - lastProgress > 5000) return Fail(report, "stuck at ticks " + a.World.Tick + " / " + b.World.Tick);
                    }
                }
                // Let the last hashes arrive and be compared.
                for (int i = 0; i < 200 && (a.LastVerifiedTick < ticks || b.LastVerifiedTick < ticks) && !a.Desynced && !b.Desynced; i++)
                {
                    a.Pump();
                    b.Pump();
                    Thread.Sleep(1);
                }

                var sb = new StringBuilder();
                if (corruptClient)
                {
                    int expected = (corruptedAt / SimWorld.CheckpointInterval + 1) * SimWorld.CheckpointInterval;
                    int caught = a.Desynced ? a.DesyncTick : b.DesyncTick;
                    report.Passed = (a.Desynced || b.Desynced) && caught == expected;
                    sb.Append(report.Passed ? "PASSED (desync detection): " : "FAILED (desync detection): ")
                      .Append("client world corrupted at tick ").Append(corruptedAt).Append(", ")
                      .Append(a.Desynced || b.Desynced ? "caught at checkpoint tick " + caught : "never caught")
                      .Append(" (expected ").Append(expected).Append(").");
                }
                else
                {
                    bool sameEnd = a.World.ComputeHash() == b.World.ComputeHash();
                    report.Passed = !a.Desynced && !b.Desynced && sameEnd && a.LastVerifiedTick >= ticks && b.LastVerifiedTick >= ticks;
                    sb.Append(report.Passed ? "PASSED: " : "FAILED: ")
                      .Append(ticks).Append(" ticks (").Append(ticks / SimWorld.TicksPerSecond).Append(" s of game) over localhost TCP, ")
                      .Append(commandsA).Append(" + ").Append(commandsB).Append(" random orders from the two players, ")
                      .Append(a.Desynced || b.Desynced ? "DESYNC at tick " + (a.Desynced ? a.DesyncTick : b.DesyncTick) : "every checkpoint matched")
                      .Append(" (verified to tick ").Append(System.Math.Min(a.LastVerifiedTick, b.LastVerifiedTick)).Append("), final hashes ")
                      .Append(sameEnd ? "identical" : "DIFFERENT").Append(". ")
                      .Append(a.World.Units.Count).Append(" units alive.");
                }
                sb.Append(" ").Append(watch.ElapsedMilliseconds).Append(" ms, ").Append(stalls).Append(" waits for the other side.");
                report.Summary = sb.ToString();
                return report;
            }
            finally
            {
                host.Dispose();
                client.Dispose();
            }
        }

        static Report Fail(Report r, string why)
        {
            r.Passed = false;
            r.Summary = "FAILED: " + why;
            return r;
        }

        /// <summary>A plausible order for this side's own units, as a player might give.</summary>
        static void RandomOrder(NetMatch m, System.Random rng)
        {
            var world = m.World;
            int me = m.LocalPlayer;
            var mine = new List<int>();
            var workers = new List<int>();
            foreach (var u in world.Units)
            {
                if (u.Owner != me) continue;
                if (rng.Next(3) == 0) continue; // a random subset
                mine.Add(u.Id);
                if (u.IsWorker) workers.Add(u.Id);
            }
            var target = new FixVec2(Fix.FromInt(rng.Next(8, world.Map.Width * 2 - 8)), Fix.FromInt(rng.Next(8, world.Map.Height * 2 - 8)));
            bool queued = rng.Next(4) == 0;
            switch (rng.Next(8))
            {
                case 0: case 1: if (mine.Count > 0) m.Issue(SimCommand.Move(me, mine, target, queued)); break;
                case 2: case 3: if (mine.Count > 0) m.Issue(SimCommand.AttackMove(me, mine, target, queued)); break;
                case 4: if (mine.Count > 0) m.Issue(rng.Next(2) == 0 ? SimCommand.Stop(me, mine) : SimCommand.HoldPosition(me, mine)); break;
                case 5:
                    foreach (var n in world.Nodes)
                        if (n.Type.HarvestedByWorkers && rng.Next(4) == 0 && workers.Count > 0) { m.Issue(SimCommand.Gather(me, workers, n.Id, queued)); break; }
                    break;
                default:
                    foreach (var b in world.Buildings)
                        if (b.Owner == me && b.IsComplete && b.Type.Trains.Count > 0)
                        {
                            m.Issue(SimCommand.Train(me, b.Id, b.Type.Trains[rng.Next(b.Type.Trains.Count)].TypeId));
                            break;
                        }
                    break;
            }
        }
    }
}

using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Wasteland.Sim
{
    /// <summary>
    /// The Phase 2 gate: a 10-minute build-up that reads clearly, with every number coming from the data file.
    /// Both players run the same scripted build order on a mirrored start, and every 30 seconds the test writes
    /// down what each has: stored and gathered resources, workers, vehicles, buildings and power.
    /// Passes when both reach the end of the build order, workers never give up on jobs, the two mirrored
    /// players end up within 15% of each other, and the replay reproduces the match.
    /// </summary>
    public static class EconomyTest
    {
        public const int Minutes = 10;

        public struct Report
        {
            public bool Passed;
            public string Summary;     // a few lines for the console
            public string Timeline;    // readable table, every 30 s
            public string Csv;         // the same, for a spreadsheet
        }

        public static Report Run(GameData data, int seed)
        {
            var world = new SimWorld(MatchSetup.Sandbox(seed, data.Map.SandboxSize), data);
            var bots = new[] { new ScriptedPlayer(world, 0), new ScriptedPlayer(world, 1) };
            var inv = CultureInfo.InvariantCulture;

            var csv = new StringBuilder("time_s,player");
            foreach (var r in data.Resources) csv.Append(",").Append(r.Key).Append("_stored,").Append(r.Key).Append("_gathered");
            csv.AppendLine(",workers,idle_workers,vehicles,buildings,power_supply,power_demand");
            var table = new StringBuilder();
            table.Append("time  P ");
            foreach (var r in data.Resources) table.Append(Pad(r.Name + " stored/gathered", 22));
            table.AppendLine("workers(idle) vehicles  buildings  power");

            int total = Minutes * 60 * SimWorld.TicksPerSecond;
            while (world.Tick < total)
            {
                foreach (var bot in bots) bot.Update();
                world.Step();

                if (world.Tick % (30 * SimWorld.TicksPerSecond) != 0) continue;
                for (int p = 0; p < SimWorld.PlayerCount; p++)
                {
                    Snapshot(world, p, out int workers, out int idle, out int vehicles, out int buildingCount, out int supply, out int demand);
                    int seconds = world.Tick / SimWorld.TicksPerSecond;
                    csv.Append(seconds.ToString(inv)).Append(',').Append(p);
                    table.Append((seconds / 60) + ":" + (seconds % 60).ToString("00") + "  " + p + " ");
                    foreach (var r in data.Resources)
                    {
                        int stored = world.TotalStock(p, r.Index), gathered = world.Players[p].Gathered[r.Index];
                        csv.Append(',').Append(stored).Append(',').Append(gathered);
                        table.Append(Pad(stored + " / " + gathered, 22));
                    }
                    csv.Append(',').Append(workers).Append(',').Append(idle).Append(',').Append(vehicles).Append(',')
                       .Append(buildingCount).Append(',').Append(supply).Append(',').Append(demand).AppendLine();
                    table.Append(Pad(workers + " (" + idle + ")", 14)).Append(Pad(vehicles.ToString(), 10))
                         .Append(Pad(buildingCount.ToString(), 11)).Append(supply + "/" + demand).AppendLine();
                }
            }

            // ----- Verdict -----
            var problems = new List<string>();
            var factory = data.Building("factory");
            var refinery = data.Building(data.Source("gas_deposit").ExtractorKey);
            for (int p = 0; p < SimWorld.PlayerCount; p++)
            {
                if (Completed(world, p, factory) < 1) problems.Add("player " + p + " never finished a factory");
                if (Completed(world, p, refinery) < 2) problems.Add("player " + p + " never finished a second refinery");
                Snapshot(world, p, out int w, out _, out int vehicles, out _, out _, out _);
                if (w < ScriptedPlayer.TargetWorkers) problems.Add("player " + p + " only has " + w + " workers");
                int startVehicles = data.Start.ScoutBikes + data.Start.GunTrucks;
                if (vehicles < startVehicles + 4) problems.Add("player " + p + " only trained " + (vehicles - startVehicles) + " vehicles");
            }
            if (world.Stats.OrdersAbandoned > 3) problems.Add(world.Stats.OrdersAbandoned + " worker/unit orders were given up (stuck)");

            int scrap = data.Resource("scrap").Index;
            int a = world.Players[0].Gathered[scrap], b = world.Players[1].Gathered[scrap];
            if (a * 100 < b * 85 || b * 100 < a * 85) problems.Add("mirrored players gathered very different scrap (" + a + " vs " + b + ")");

            var verify = Replay.Parse(Replay.FromWorld(world).ToText()).Verify(data);
            if (!verify.Match) problems.Add("replay did not match: " + verify);

            var summary = new StringBuilder();
            summary.AppendLine((problems.Count == 0 ? "PASSED" : "FAILED") + " - seed " + seed + ", " + Minutes + " minutes, data " + data.Hash.ToString("X16"));
            for (int p = 0; p < SimWorld.PlayerCount; p++)
            {
                summary.Append("  Player " + p + ": gathered");
                foreach (var r in data.Resources) summary.Append(" " + world.Players[p].Gathered[r.Index] + " " + r.Key);
                summary.Append(", trained " + world.Players[p].UnitsTrained + " units, finished " + world.Players[p].BuildingsCompleted + " buildings").AppendLine();
            }
            summary.AppendLine("  Player 0 build order: " + string.Join("; ", bots[0].Log));
            foreach (var problem in problems) summary.AppendLine("  PROBLEM: " + problem);

            return new Report { Passed = problems.Count == 0, Summary = summary.ToString().TrimEnd(), Timeline = table.ToString(), Csv = csv.ToString() };
        }

        static string Pad(string s, int width) => s.Length >= width ? s + " " : s + new string(' ', width - s.Length);

        static int Completed(SimWorld world, int player, BuildingArchetype type)
        {
            int n = 0;
            foreach (var b in world.Buildings) if (b.Owner == player && b.Type == type && b.IsComplete) n++;
            return n;
        }

        static void Snapshot(SimWorld world, int p, out int workers, out int idle, out int vehicles, out int buildings, out int supply, out int demand)
        {
            workers = idle = vehicles = buildings = supply = demand = 0;
            foreach (var u in world.Units)
            {
                if (u.Owner != p) continue;
                if (u.IsWorker) { workers++; if (!u.HasOrders) idle++; }
                else vehicles++;
            }
            foreach (var b in world.Buildings) if (b.Owner == p && b.IsComplete) buildings++;
            foreach (var net in world.Networks)
            {
                if (net.Owner != p || net.Depositories.Count == 0) continue;
                supply += net.Supply;
                demand += net.Demand;
            }
        }
    }
}

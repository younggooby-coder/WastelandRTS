using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Wasteland.Sim
{
    /// <summary>
    /// A whole match as a seed plus the commands that were issued, with state hashes along the way.
    /// Replaying it rebuilds the match exactly; the hashes show whether it did, and where it first went wrong.
    /// The file is plain text so it can be read and diffed.
    /// </summary>
    public sealed class Replay
    {
        public const string Header = "WASTELAND-REPLAY 5";

        public MatchSetup Setup;
        public ulong DataHash;   // fingerprint of the GameData.txt it was recorded with
        public int EndTick;
        public readonly List<SimCommand> Commands = new List<SimCommand>();
        public readonly SortedDictionary<int, ulong> Checkpoints = new SortedDictionary<int, ulong>();

        public ulong EndHash => Checkpoints.TryGetValue(EndTick, out var h) ? h : 0UL;

        /// <summary>Captures everything that has happened in a world so far.</summary>
        public static Replay FromWorld(SimWorld world)
        {
            var replay = new Replay { Setup = world.Setup, DataHash = world.Data.Hash, EndTick = world.Tick };
            foreach (var c in world.ExecutedCommands) replay.Commands.Add(c.Clone());
            foreach (var kv in world.Checkpoints) replay.Checkpoints[kv.Key] = kv.Value;
            replay.Checkpoints[world.Tick] = world.ComputeHash();
            return replay;
        }

        // ---------- Playback / verification ----------

        /// <summary>
        /// Creates a fresh world for this replay with every command already scheduled.
        /// Throws if the game data has changed since it was recorded, since it would play out differently.
        /// </summary>
        public SimWorld CreateWorld(GameData data)
        {
            if (DataHash != 0 && DataHash != data.Hash)
                throw new InvalidOperationException("This replay was recorded with different game numbers (GameData.txt has changed since), so it can't be played back.");
            var world = new SimWorld(Setup, data);
            foreach (var c in Commands) world.Enqueue(c.Clone());
            return world;
        }

        public struct VerifyResult
        {
            public bool Match;
            public int TicksRun;
            public int FirstMismatchTick;   // -1 when everything matched
            public ulong ExpectedHash, ActualHash;
            public double Milliseconds;

            public override string ToString() => Match
                ? "MATCH: " + TicksRun + " ticks re-simulated in " + Milliseconds.ToString("0", CultureInfo.InvariantCulture) +
                  " ms, final hash " + ActualHash.ToString("X16")
                : "DESYNC at tick " + FirstMismatchTick + ": expected " + ExpectedHash.ToString("X16") + ", got " + ActualHash.ToString("X16");
        }

        /// <summary>Runs the replay from scratch and compares every checkpoint hash.</summary>
        public VerifyResult Verify(GameData data)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var world = CreateWorld(data);
            var result = new VerifyResult { Match = true, FirstMismatchTick = -1 };

            if (Checkpoints.TryGetValue(0, out var startHash) && startHash != world.ComputeHash())
                return Mismatch(result, 0, startHash, world.ComputeHash(), watch);

            while (world.Tick < EndTick)
            {
                world.Step();
                if (Checkpoints.TryGetValue(world.Tick, out var expected))
                {
                    ulong actual = world.ComputeHash();
                    if (actual != expected) return Mismatch(result, world.Tick, expected, actual, watch);
                }
            }

            result.TicksRun = world.Tick;
            result.ActualHash = world.ComputeHash();
            result.ExpectedHash = EndHash;
            result.Milliseconds = watch.Elapsed.TotalMilliseconds;
            return result;
        }

        static VerifyResult Mismatch(VerifyResult r, int tick, ulong expected, ulong actual, System.Diagnostics.Stopwatch watch)
        {
            r.Match = false;
            r.TicksRun = tick;
            r.FirstMismatchTick = tick;
            r.ExpectedHash = expected;
            r.ActualHash = actual;
            r.Milliseconds = watch.Elapsed.TotalMilliseconds;
            return r;
        }

        // ---------- Text file ----------

        public string ToText()
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.AppendLine(Header);
            sb.AppendLine("seed " + Setup.Seed.ToString(inv));
            sb.AppendLine("map " + Setup.MapWidth.ToString(inv) + " " + Setup.MapHeight.ToString(inv));
            sb.AppendLine("data " + DataHash.ToString("X16", inv));
            sb.AppendLine("scenario " + ((int)Setup.Scenario).ToString(inv));
            sb.AppendLine("maptype " + ((int)Setup.MapType).ToString(inv));
            if (Setup.Players > 2) sb.AppendLine("players " + Setup.Players.ToString(inv));
            if (Setup.Teams != null)
            {
                var t = new System.Text.StringBuilder("teams");
                foreach (int team in Setup.Teams) t.Append(' ').Append(team.ToString(inv));
                sb.AppendLine(t.ToString());
            }
            if (Setup.SharedVision) sb.AppendLine("sharedvision 1");
            sb.AppendLine("ticks " + EndTick.ToString(inv));
            foreach (var kv in Checkpoints) sb.AppendLine("hash " + kv.Key.ToString(inv) + " " + kv.Value.ToString("X16", inv));
            foreach (var c in Commands) sb.AppendLine("cmd " + c.Serialize());
            return sb.ToString();
        }

        public static Replay Parse(string text)
        {
            var inv = CultureInfo.InvariantCulture;
            var reader = new StringReader(text);
            string line = reader.ReadLine();
            if (line == null || !line.Trim().StartsWith("WASTELAND-REPLAY")) throw new FormatException("Not a Wasteland replay file.");
            if (line.Trim() != Header)
                throw new FormatException("This replay was saved by an older version of the game (" + line.Trim() + "). The game rules have changed since, so it can't be played back.");

            var replay = new Replay();
            while ((line = reader.ReadLine()) != null)
            {
                line = line.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                int space = line.IndexOf(' ');
                string key = space < 0 ? line : line.Substring(0, space);
                string rest = space < 0 ? "" : line.Substring(space + 1);
                var parts = rest.Split(' ');

                switch (key)
                {
                    case "seed": replay.Setup.Seed = int.Parse(parts[0], inv); break;
                    case "map":
                        replay.Setup.MapWidth = int.Parse(parts[0], inv);
                        replay.Setup.MapHeight = int.Parse(parts[1], inv);
                        break;
                    case "data": replay.DataHash = ulong.Parse(parts[0], NumberStyles.HexNumber, inv); break;
                    case "scenario": replay.Setup.Scenario = (Scenario)int.Parse(parts[0], inv); break;
                    case "maptype": replay.Setup.MapType = MapTypes.Parse(int.Parse(parts[0], inv)); break;
                    case "players": replay.Setup.Players = int.Parse(parts[0], inv); break;
                    case "teams":
                        replay.Setup.Teams = new int[parts.Length];
                        for (int i = 0; i < parts.Length; i++) replay.Setup.Teams[i] = int.Parse(parts[i], inv);
                        break;
                    case "sharedvision": replay.Setup.SharedVision = parts[0] == "1"; break;
                    case "ticks": replay.EndTick = int.Parse(parts[0], inv); break;
                    case "hash":
                        replay.Checkpoints[int.Parse(parts[0], inv)] = ulong.Parse(parts[1], NumberStyles.HexNumber, inv);
                        break;
                    case "cmd":
                        if (!SimCommand.TryParse(rest, out var command)) throw new FormatException("Bad command line: " + line);
                        replay.Commands.Add(command);
                        break;
                }
            }
            return replay;
        }
    }
}

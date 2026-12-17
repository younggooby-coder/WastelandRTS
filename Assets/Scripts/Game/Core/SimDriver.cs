using System;
using System.Diagnostics;
using UnityEngine;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// Runs the simulation at its fixed tick rate, however fast Unity is rendering, and is the single door
    /// through which input reaches the simulation (Issue). Rendering reads Alpha to smooth between ticks.
    /// </summary>
    public class SimDriver : MonoBehaviour
    {
        /// <summary>
        /// Commands run this many ticks after they are issued. Online, this hides the network delay;
        /// offline it costs 100 ms of response, which players don't notice at RTS speeds.
        /// </summary>
        public const int InputDelayTicks = 2;
        const int MaxTicksPerFrame = 40;

        public SimWorld World { get; private set; }
        public GameData Data { get; private set; }
        public Replay PlayingReplay { get; private set; }
        public bool IsReplay => PlayingReplay != null;

        public int LocalPlayer = 0;

        /// <summary>A two-player network match in progress (lockstep over TCP), or null when playing locally.</summary>
        public NetMatch Net { get; private set; }

        /// <summary>Real seconds the game has been held up waiting for the other player (0 when it isn't).</summary>
        public float NetWaitSeconds { get; private set; }

        /// <summary>Where the replay was saved when a network match went out of sync (for the HUD).</summary>
        public string DesyncReplayPath { get; private set; }

        /// <summary>Computer players (bots) are run in sandbox matches (the debug panel can switch them all off).</summary>
        public bool AiOpponent = true;

        /// <summary>One scripted player per computer-controlled player in the match.</summary>
        public readonly System.Collections.Generic.List<ScriptedPlayer> Bots = new System.Collections.Generic.List<ScriptedPlayer>();

        /// <summary>The first bot (the debug panel shows its log); online, the network match's first bot.</summary>
        public ScriptedPlayer Opponent => Bots.Count > 0 ? Bots[0] : Net != null && Net.Bots.Count > 0 ? Net.Bots[0] : null;
        public bool Paused;
        public float Speed = 1f;

        /// <summary>0..1: how far rendering is between the previous tick and the current one.</summary>
        public float Alpha { get; private set; }

        /// <summary>Average real time one tick takes to simulate, in milliseconds.</summary>
        public double AverageTickMs { get; private set; }

        /// <summary>Raised whenever a new world replaces the old one (new match or a replay).</summary>
        public event Action<SimWorld> WorldChanged;

        readonly int[] sequence = new int[SimWorld.MaxPlayers];
        float accumulator;
        readonly Stopwatch tickWatch = new Stopwatch();

        static float TickSeconds => 1f / SimWorld.TicksPerSecond;

        public void StartMatch(MatchSetup setup, GameData data)
        {
            LeaveNetMatch();
            Data = data;
            PlayingReplay = null;
            SetWorld(new SimWorld(setup, data));
            GameLog.Write("New match, seed " + setup.Seed + ", map " + setup.MapWidth + "x" + setup.MapHeight);
        }

        public void StartReplay(Replay replay, GameData data)
        {
            LeaveNetMatch();
            var world = replay.CreateWorld(data); // throws if the data has changed since it was recorded
            Data = data;
            PlayingReplay = replay;
            SetWorld(world);
            GameLog.Write("Playing replay: seed " + replay.Setup.Seed + ", " + replay.EndTick + " ticks, " + replay.Commands.Count + " commands");
        }

        /// <summary>
        /// Starts a network match from a session that has finished its handshake: both machines build the same world
        /// from the host's seed, and from then on ticks only run when both players have finished them.
        /// </summary>
        public void StartNetMatch(LockstepSession session, GameData data)
        {
            LeaveNetMatch();
            Data = data;
            PlayingReplay = null;
            LocalPlayer = session.LocalPlayer;
            AiOpponent = false;
            Speed = 1f;
            Paused = false;
            DesyncReplayPath = null;
            var world = new SimWorld(session.CreateSetup(), data);
            if (session.Roster != null) PlayerNames.Set(session.Roster.Names());
            Net = new NetMatch(session, world, InputDelayTicks);
            SetWorld(world);
            GameLog.Write("Network match: " + (session.IsHost ? "hosting" : "joined") + ", player " + LocalPlayer + ", seed " + session.Seed +
                          ", map " + session.MapSize + " " + MapTypes.Name(session.MapType));
        }

        /// <summary>Leaves the network match, if any (the other player is told). The world stays as it is.</summary>
        public void LeaveNetMatch()
        {
            if (Net == null) return;
            Net.Session.Leave();
            Net = null;
            NetWaitSeconds = 0f;
        }

        void OnDestroy() => Net?.Session.Dispose();

        void SetWorld(SimWorld world)
        {
            World = world;
            Bots.Clear(); // a new world gets new bots
            UpdateOpponent();
            Array.Clear(sequence, 0, sequence.Length);
            accumulator = 0f;
            Alpha = 1f;
            AverageTickMs = 0;
            WorldChanged?.Invoke(world);
        }

        /// <summary>Sends a command into the simulation, scheduled InputDelayTicks ahead. Ignored during a replay.</summary>
        public void Issue(SimCommand command)
        {
            if (World == null || IsReplay) return;
            if (command.UnitIds.Length == 0 && !command.IsBuildingCommand) return;
            if (Net != null)
            {
                if (command.Player == Net.LocalPlayer) Net.Issue(command); // the other player's units aren't ours to command
                return;
            }
            command.Tick = World.Tick + InputDelayTicks;
            command.Sequence = sequence[command.Player]++;
            World.Enqueue(command);
        }

        void Update()
        {
            if (Net != null) { NetUpdate(); return; }
            if (World == null || Paused) return;
            if (IsReplay && World.Tick >= PlayingReplay.EndTick) { Alpha = 1f; return; }

            accumulator += Time.unscaledDeltaTime * Speed;
            int steps = 0;
            while (accumulator >= TickSeconds && steps < MaxTicksPerFrame)
            {
                if (IsReplay && World.Tick >= PlayingReplay.EndTick) { accumulator = 0f; break; }
                StepOnce();
                accumulator -= TickSeconds;
                steps++;
            }
            if (steps == MaxTicksPerFrame) accumulator = 0f; // can't keep up: slow down rather than spiral

            Alpha = Mathf.Clamp01(accumulator / TickSeconds);
        }

        /// <summary>
        /// Network play: real time decides how many ticks are due, but each only runs once the other player has
        /// finished it too. Pausing here holds both games (the other side waits for us).
        /// </summary>
        void NetUpdate()
        {
            Net.Pump();
            bool held = false;
            if (!Paused)
            {
                accumulator = Mathf.Min(accumulator + Time.unscaledDeltaTime, TickSeconds * MaxTicksPerFrame);
                int steps = 0;
                while (accumulator >= TickSeconds && steps < MaxTicksPerFrame)
                {
                    tickWatch.Restart();
                    if (!Net.TryStep()) { held = true; break; }
                    double ms = tickWatch.Elapsed.TotalMilliseconds;
                    AverageTickMs = AverageTickMs <= 0 ? ms : AverageTickMs * 0.95 + ms * 0.05;
                    accumulator -= TickSeconds;
                    steps++;
                }
            }
            NetWaitSeconds = held && Net.WaitingForPeer ? NetWaitSeconds + Time.unscaledDeltaTime : 0f;
            Alpha = held ? 1f : Mathf.Clamp01(accumulator / TickSeconds);

            if (Net.Desynced && DesyncReplayPath == null) SaveDesyncReplay();
        }

        void SaveDesyncReplay()
        {
            Paused = true;
            string msg = "NETWORK DESYNC at tick " + Net.DesyncTick + ": ours " + Net.LocalDesyncHash.ToString("X16") +
                         ", theirs " + Net.RemoteDesyncHash.ToString("X16");
            GameLog.Write(msg);
            try
            {
                System.IO.Directory.CreateDirectory(Paths.ReplayFolder);
                DesyncReplayPath = System.IO.Path.Combine(Paths.ReplayFolder,
                    "replay_desync_player" + Net.LocalPlayer + "_tick" + Net.DesyncTick + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt");
                System.IO.File.WriteAllText(DesyncReplayPath, Replay.FromWorld(World).ToText());
                GameLog.Write("Saved " + DesyncReplayPath);
            }
            catch (Exception e) { DesyncReplayPath = "(couldn't save: " + e.Message + ")"; }
        }

        /// <summary>Advances exactly one tick (also used by the HUD's step button while paused).</summary>
        /// <summary>Creates or removes the computer opponent to match AiOpponent.</summary>
        public void UpdateOpponent()
        {
            // Online, bots run inside the network match (every machine runs them the same way).
            bool want = AiOpponent && Net == null && World != null && !IsReplay && World.Setup.Scenario == Scenario.Sandbox;
            if (!want) { Bots.Clear(); return; }
            if (Bots.Count > 0) return;
            foreach (int p in BotPlayers(World.Setup)) Bots.Add(new ScriptedPlayer(World, p, 1000000 + p) { AttackWaves = true });
        }

        /// <summary>The players the computer plays in this setup (player 1 for an old-style two-player sandbox).</summary>
        public static System.Collections.Generic.List<int> BotPlayers(MatchSetup setup)
        {
            var list = new System.Collections.Generic.List<int>();
            if (setup.Computer == null) { if (setup.PlayerCount == 2) list.Add(1); return list; }
            for (int p = 0; p < setup.Computer.Length && p < setup.PlayerCount; p++) if (setup.Computer[p]) list.Add(p);
            return list;
        }

        public void StepOnce()
        {
            if (Net != null) { Net.TryStep(); return; } // still waits for the other player
            tickWatch.Restart();
            if (!IsReplay && World.Winner < 0) foreach (var bot in Bots) if (!World.Defeated[bot.Player]) bot.Update();
            World.Step();
            double ms = tickWatch.Elapsed.TotalMilliseconds;
            AverageTickMs = AverageTickMs <= 0 ? ms : AverageTickMs * 0.95 + ms * 0.05;

            if (IsReplay && PlayingReplay.Checkpoints.TryGetValue(World.Tick, out var expected) && expected != World.ComputeHash())
            {
                GameLog.Write("REPLAY DESYNC at tick " + World.Tick + " (expected " + expected.ToString("X16") + ", got " +
                              World.ComputeHash().ToString("X16") + ")");
                Paused = true;
            }
        }
    }
}

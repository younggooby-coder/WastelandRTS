using System;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// Developer panel: tick, state hash and timing, pause and speed, pathfinding stats, control groups,
    /// the determinism tools, and the live Phase 1 gate (200 units cross the city, with the lowest fps seen).
    /// F2 (or Pause) pauses, period steps one tick while paused, +/- change speed, F1 hides the panel.
    /// It sits on the left, below the top bar; it scrolls if the window is too short.
    /// </summary>
    public class DebugHUD : MonoBehaviour
    {
        public SimDriver driver;
        public SelectionController selection;
        public GameBootstrap bootstrap;

        static Rect panel = new Rect(10f, 46f, 360f, 640f);
        Vector2 scroll;
        static bool visible = true;

        string status = "";
        float fps, fpsTimer;
        int frames;
        GUIStyle label, header, small, toggleButton;

        // Live crossing test tracking.
        bool crossingRunning;
        int crossingStartTick;
        float crossingLowestFps;

        /// <summary>True if a screen point (Input System coordinates, y up) is over the panel.</summary>
        public static bool ContainsScreenPoint(Vector2 p) => visible && panel.Contains(new Vector2(p.x, Screen.height - p.y));

        static readonly float[] Speeds = { 0.25f, 0.5f, 1f, 2f, 4f, 8f };

        void Start()
        {
            driver.WorldChanged += _ => crossingRunning = false;
        }

        // ---------- Multiplayer (LAN test) ----------

        LockstepSession pending;          // hosting or joining, not started yet
        string joinAddress = "127.0.0.1";
        string portText = LockstepSession.DefaultPort.ToString();
        string netNote = "";
        string onlineCode = "";

        void UpdateNetwork()
        {
            if (pending == null) return;
            pending.Poll();
            if (pending.State == LockstepSession.Phase.Ready)
            {
                driver.StartNetMatch(pending, bootstrap.Data);
                netNote = "";
                pending = null;
            }
            else if (pending.State == LockstepSession.Phase.Ended)
            {
                netNote = pending.Status;
                pending = null;
            }
        }

        int Port => int.TryParse(portText, out int p) && p > 0 && p < 65536 ? p : LockstepSession.DefaultPort;

        void HostNetwork()
        {
            CancelPending();
            pending = new LockstepSession(bootstrap.Data.Hash);
            int size = bootstrap.mapTiles > 0 ? Mathf.Clamp(bootstrap.mapTiles, 64, 256) : bootstrap.Data.Map.SandboxSize;
            pending.Host(Port, UnityEngine.Random.Range(1, 1000000), size);
            netNote = "";
        }

        void JoinNetwork()
        {
            CancelPending();
            pending = new LockstepSession(bootstrap.Data.Hash);
            pending.Join(joinAddress.Trim(), Port);
            netNote = "";
        }

        void HostOnline()
        {
            CancelPending();
            pending = new LockstepSession(bootstrap.Data.Hash);
            int size = bootstrap.mapTiles > 0 ? Mathf.Clamp(bootstrap.mapTiles, 64, 256) : bootstrap.Data.Map.SandboxSize;
            pending.HostOnline(UnityEngine.Random.Range(1, 1000000), size);
            netNote = "";
        }

        void JoinOnline()
        {
            if (onlineCode.Trim().Length == 0) { netNote = "Type the join code your friend sees first."; return; }
            CancelPending();
            pending = new LockstepSession(bootstrap.Data.Hash);
            pending.JoinOnline(onlineCode);
            netNote = "";
        }

        void CancelPending()
        {
            pending?.Dispose();
            pending = null;
        }

        void OnDestroy() => pending?.Dispose();

        void MultiplayerSection()
        {
            GUILayout.Space(4f);
            GUILayout.Label("Multiplayer", header);
            var net = driver.Net;
            if (net != null)
            {
                var s = net.Session;
                string state = net.Desynced ? "OUT OF SYNC at tick " + net.DesyncTick
                             : !net.Connected ? s.Status
                             : (s.IsHost ? "Hosting" : "Joined") + " - you are player " + net.LocalPlayer + ". Ping " + Mathf.RoundToInt(s.PingMs) + " ms, " +
                               "checked in sync up to tick " + net.LastVerifiedTick + ".";
                GUILayout.Label((s.ViaRelay ? "Online (Unity Relay). " : "LAN. ") + state, small);
                if (GUILayout.Button("Leave network match")) { driver.LeaveNetMatch(); bootstrap.StartNewMatch(0); }
                return;
            }
            if (pending != null)
            {
                GUILayout.Label(pending.Status, small);
                if (pending.JoinCode != null)
                {
                    // Big and selectable, with a copy button, so it's easy to send to a friend.
                    var big = new GUIStyle(GUI.skin.textField) { fontSize = 22, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                    GUILayout.BeginHorizontal();
                    GUILayout.TextField(pending.JoinCode, big, GUILayout.Height(34f), GUILayout.Width(200f));
                    if (GUILayout.Button("Copy", GUILayout.Height(34f))) { GUIUtility.systemCopyBuffer = pending.JoinCode; netNote = "Copied. Send it to your friend."; }
                    GUILayout.EndHorizontal();
                    if (netNote.Length > 0) GUILayout.Label(netNote, small);
                }
                if (pending.IsHost && !pending.ViaRelay)
                    GUILayout.Label("Tell the other player one of: " + string.Join(", ", LockstepSession.LocalAddresses().ToArray()) + "  (port " + Port + ")", small);
                if (GUILayout.Button("Cancel")) CancelPending();
                return;
            }
            // Internet: through Unity Relay, with a join code. Works through routers, no setup.
            GUILayout.Label("Online (internet, join code):", small);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Host online")) HostOnline();
            onlineCode = GUILayout.TextField(onlineCode, 12, GUILayout.Width(90f));
            if (GUILayout.Button("Join online")) JoinOnline();
            GUILayout.EndHorizontal();

#if !UNITY_WEBGL || UNITY_EDITOR
            // Browsers can't open raw network sockets: the web build plays online only (through the relay).
            GUILayout.Label("LAN / direct IP:", small);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Port", label, GUILayout.Width(36f));
            portText = GUILayout.TextField(portText, 5, GUILayout.Width(60f));
            if (GUILayout.Button("Host")) HostNetwork();
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Host IP", label, GUILayout.Width(54f));
            joinAddress = GUILayout.TextField(joinAddress, 64, GUILayout.Width(140f));
            if (GUILayout.Button("Join")) JoinNetwork();
            GUILayout.EndHorizontal();
#endif
            if (netNote.Length > 0) GUILayout.Label("<color=#ff9a7a>" + netNote + "</color>", small);
        }

        /// <summary>Always on top, even with the panel hidden: waiting for the other player, out of sync, or disconnected.</summary>
        void NetBanner()
        {
            var net = driver.Net;
            if (net == null) return;
            string text = null;
            Color color = new Color(1f, 0.85f, 0.4f);
            if (net.Desynced)
            {
                text = "OUT OF SYNC at tick " + net.DesyncTick + ". The two games no longer match; this one is paused.\nReplay saved: " +
                       (driver.DesyncReplayPath ?? "...");
                color = new Color(1f, 0.4f, 0.35f);
            }
            else if (net.Problem != null) { text = "Network problem: " + net.Problem; color = new Color(1f, 0.4f, 0.35f); }
            else if (!net.Connected) text = "Disconnected: " + net.Session.Status + "  (Leave the network match in the debug panel, F1.)";
            else if (driver.NetWaitSeconds > 0.4f) text = "Waiting for the other player... " + driver.NetWaitSeconds.ToString("0") + " s";
            if (text == null) return;
            var style = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            style.normal.textColor = color;
            var r = new Rect((Screen.width - 640f) / 2f, 50f, 640f, 56f);
            GUI.color = new Color(0f, 0f, 0f, 0.75f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(r, text, style);
        }

        void Update()
        {
            frames++;
            fpsTimer += Time.unscaledDeltaTime;
            if (fpsTimer >= 0.5f)
            {
                fps = frames / fpsTimer;
                frames = 0;
                fpsTimer = 0f;
                if (crossingRunning && driver.World.Tick > crossingStartTick + SimWorld.TicksPerSecond)
                    crossingLowestFps = Mathf.Min(crossingLowestFps, fps);
            }

            TrackCrossing();
            UpdateNetwork();

            var k = Keyboard.current;
            if (k == null || ChatHUD.IsTyping) return;
            if (k.f1Key.wasPressedThisFrame) visible = !visible;
            if (GUIUtility.keyboardControl != 0) return; // typing in a text field (the multiplayer IP box)
            if (k.f2Key.wasPressedThisFrame || k.pauseKey.wasPressedThisFrame) driver.Paused = !driver.Paused;
            if (k.periodKey.wasPressedThisFrame && driver.Paused) driver.StepOnce();
            if (k.equalsKey.wasPressedThisFrame || k.numpadPlusKey.wasPressedThisFrame) ChangeSpeed(+1);
            if (k.minusKey.wasPressedThisFrame || k.numpadMinusKey.wasPressedThisFrame) ChangeSpeed(-1);
        }

        void ChangeSpeed(int direction)
        {
            int i = Array.IndexOf(Speeds, driver.Speed);
            if (i < 0) i = 2;
            driver.Speed = Speeds[Mathf.Clamp(i + direction, 0, Speeds.Length - 1)];
        }

        // ---------- Live gate test ----------

        void StartCrossing()
        {
            bootstrap.StartCityCrossing();
            crossingRunning = true;
            crossingStartTick = driver.World.Tick;
            crossingLowestFps = float.MaxValue;
            status = "Crossing: 200 units ordered to the far corner. Watch them go; results appear here.";
            GameLog.Write("Live city crossing started, seed " + driver.World.Setup.Seed);
        }

        void TrackCrossing()
        {
            if (!crossingRunning || driver.World == null) return;
            var world = driver.World;
            if (world.Tick <= crossingStartTick + SimDriver.InputDelayTicks + 1) return;

            int moving = 0;
            foreach (var u in world.Units) if (u.Owner == 0 && u.HasOrders) moving++;
            float seconds = (world.Tick - crossingStartTick) / (float)SimWorld.TicksPerSecond;

            if (moving > 0 && seconds < CityCrossingTest.MaxSeconds) return;

            crossingRunning = false;
            int arrived = CityCrossingTest.CountArrived(world);
            bool fpsOk = crossingLowestFps >= 55f;
            bool passed = moving == 0 && arrived >= 196 && world.Stats.OrdersAbandoned == 0 && fpsOk;
            status = (passed ? "GATE PASSED. " : "GATE NOT MET. ") + arrived + "/200 arrived in " + seconds.ToString("0.0") +
                     " s, " + world.Stats.OrdersAbandoned + " gave up, lowest " + crossingLowestFps.ToString("0") + " fps" +
                     (fpsOk ? "." : " (needs 55+; try a build, the editor is slower).");
            GameLog.Write("Live crossing: " + status);
        }

        // ---------- Panel ----------

        void OnGUI()
        {
            if (driver.World != null) NetBanner();
            if (!visible || driver.World == null) return;
            MakeStyles();
            var world = driver.World;
            panel.x = 10f;
            panel.height = Mathf.Max(120f, Mathf.Min(780f, Screen.height - panel.y - 20f));

            GUI.color = new Color(0f, 0f, 0f, 0.72f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture);
            GUI.color = Color.white;

            GUILayout.BeginArea(new Rect(panel.x + 10f, panel.y + 8f, panel.width - 20f, panel.height - 16f));
            scroll = GUILayout.BeginScrollView(scroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar);
            GUILayout.Label("WASTELAND RTS  ·  Phase 3 sandbox  (F1 hides)", header);
            GUILayout.Label(driver.IsReplay
                ? "REPLAY  ·  tick " + world.Tick + " / " + driver.PlayingReplay.EndTick
                : "LIVE  ·  controlling player " + driver.LocalPlayer + " (Tab to switch)", label);
            GUILayout.Space(4f);

            GUILayout.Label("Tick " + world.Tick + "   (" + (world.Tick / (float)SimWorld.TicksPerSecond).ToString("0.0") + " s of game)", label);
            GUILayout.Label("State hash  " + world.ComputeHash().ToString("X16"), label);
            GUILayout.Label("Seed " + world.Setup.Seed + "   ·   units " + world.Units.Count + "   ·   selected " +
                            (selection != null ? selection.SelectedCount : 0), label);
            GUILayout.Label("Sim " + driver.AverageTickMs.ToString("0.000") + " ms/tick   ·   " + fps.ToString("0") + " fps", label);
            GUILayout.Label("Paths: " + world.Pathfinder.FieldsBuilt + " fields built, " + world.Pathfinder.CachedFields +
                            " cached   ·   orders done " + world.Stats.OrdersCompleted + ", gave up " + world.Stats.OrdersAbandoned, small);
            GUILayout.Label(GroupsText(), small);

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(driver.Paused ? "Resume (F2)" : "Pause (F2)")) driver.Paused = !driver.Paused;
            GUI.enabled = driver.Paused;
            if (GUILayout.Button("Step (.)")) driver.StepOnce();
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Speed " + driver.Speed + "x", label, GUILayout.Width(70f));
            if (GUILayout.Button("-")) ChangeSpeed(-1);
            if (GUILayout.Button("+")) ChangeSpeed(+1);
            GUILayout.EndHorizontal();

            // Testing switches for the player you control (offline only: they'd be cheating online).
            GUILayout.Space(6f);
            GUILayout.Label("Testing", header);
            var me = world.Players[driver.LocalPlayer];
            GUI.enabled = driver.Net == null && !driver.IsReplay;
            GUILayout.BeginHorizontal();
            bool instant = me.CheatInstantBuild, free = me.CheatFree;
            if (GUILayout.Button((instant ? "<color=#7fe07f>ON</color>  " : "OFF  ") + "Instant build", toggleButton)) instant = !instant;
            if (GUILayout.Button((free ? "<color=#7fe07f>ON</color>  " : "OFF  ") + "Everything free", toggleButton)) free = !free;
            GUILayout.EndHorizontal();
            if (instant != me.CheatInstantBuild || free != me.CheatFree)
                driver.Issue(SimCommand.Cheat(driver.LocalPlayer, instant, free));
            GUI.enabled = true;
            if (driver.Net != null) GUILayout.Label("Not available in network matches.", small);

            GUILayout.Space(6f);
            GUILayout.Label("Match", header);
            GUILayout.BeginHorizontal();
            bool ai = GUILayout.Toggle(driver.AiOpponent, " Computer opponent (player 1)");
            if (ai != driver.AiOpponent) { driver.AiOpponent = ai; driver.UpdateOpponent(); }
            FogView.ShowFog = GUILayout.Toggle(FogView.ShowFog, " Fog");
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Controls: " + ControlScheme.Name, label, GUILayout.Width(130f));
            if (GUILayout.Button(ControlScheme.Wasd ? "Switch to Classic" : "Switch to WASD"))
            {
                ControlScheme.Current = ControlScheme.Wasd ? ControlScheme.Layout.Classic : ControlScheme.Layout.Wasd;
                selection.CancelMode();
                GameLog.Write("Control scheme: " + ControlScheme.Name);
            }
            GUILayout.EndHorizontal();
            if (driver.Opponent != null) GUILayout.Label("Opponent: " + driver.Opponent.WavesSent + " attack waves sent", small);
            if (world.Winner >= 0) GUILayout.Label("Match over: team " + (world.Winner + 1) + " won.", label);

            MultiplayerSection();

            GUILayout.Space(4f);
            GUILayout.Label("Phase 1 gate", header);
            if (GUILayout.Button(crossingRunning ? "Crossing in progress..." : "Run: 200 units cross the city")) StartCrossing();

            GUILayout.Space(4f);
            GUILayout.Label("Determinism", header);
            if (GUILayout.Button("Verify this match (re-simulate from start)")) VerifyCurrent();
            GUILayout.BeginHorizontal();
            GUI.enabled = !driver.IsReplay;
            if (GUILayout.Button("Save replay")) SaveReplay();
            GUI.enabled = true;
            if (GUILayout.Button("Play last replay")) PlayLastReplay();
            GUILayout.EndHorizontal();
            if (GUILayout.Button("Stress test: 10 min of random orders")) StressTest();
            if (GUILayout.Button(driver.IsReplay ? "Back to a new match" : "New match (new map seed)")) bootstrap.StartNewMatch(0);

            GUILayout.Space(6f);
            GUILayout.Label(status, small);
            GUILayout.Space(6f);
            GUILayout.Label("Drag/click select · double-click: same type · right-click move/gather/build · Shift queues · " +
                            "Ctrl+1-9 group\n" + ControlScheme.HelpLine + "\n" +
                            "Scroll zoom · [ ] rotate · Space home · minimap: click/drag to look, right-click to move", small);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        string GroupsText()
        {
            if (selection == null) return "";
            var sb = new System.Text.StringBuilder("Groups: ");
            bool any = false;
            for (int n = 1; n <= 9; n++)
            {
                int size = selection.GroupSize(n);
                if (size == 0) continue;
                sb.Append('[').Append(n).Append("] ").Append(size).Append("  ");
                any = true;
            }
            if (!any) sb.Append("none (Ctrl+1-9 to make one)");
            if (selection.AttackArmed) sb.Append("   · ATTACK-MOVE armed");
            return sb.ToString();
        }

        void VerifyCurrent()
        {
            var result = Replay.FromWorld(driver.World).Verify(driver.Data);
            status = result.ToString();
            GameLog.Write("Verify: " + status);
        }

        void SaveReplay()
        {
            try
            {
                Directory.CreateDirectory(Paths.ReplayFolder);
                string file = Path.Combine(Paths.ReplayFolder, "replay_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt");
                File.WriteAllText(file, Replay.FromWorld(driver.World).ToText());
                status = "Saved " + Path.GetFileName(file) + " (tick " + driver.World.Tick + ")";
                GameLog.Write("Saved replay " + file);
            }
            catch (Exception e) { status = "Couldn't save replay: " + e.Message; }
        }

        void PlayLastReplay()
        {
            try
            {
                if (!Directory.Exists(Paths.ReplayFolder)) { status = "No replays saved yet."; return; }
                var files = Directory.GetFiles(Paths.ReplayFolder, "replay_*.txt");
                if (files.Length == 0) { status = "No replays saved yet."; return; }
                Array.Sort(files);
                string file = files[files.Length - 1];
                driver.StartReplay(Replay.Parse(File.ReadAllText(file)), bootstrap.Data);
                status = "Playing " + Path.GetFileName(file) + ". The game pauses if it ever stops matching.";
            }
            catch (Exception e) { status = "Couldn't play replay: " + e.Message; }
        }

        void StressTest()
        {
            var report = DeterminismTest.Run(driver.Data, UnityEngine.Random.Range(1, int.MaxValue), 600, 6);
            status = report.Summary;
            GameLog.Write("Stress test: " + report.Summary);
        }

        void MakeStyles()
        {
            if (label != null) return;
            label = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = false };
            label.normal.textColor = new Color(0.9f, 0.88f, 0.82f);
            header = new GUIStyle(label) { fontStyle = FontStyle.Bold, fontSize = 14 };
            header.normal.textColor = new Color(0.95f, 0.75f, 0.4f);
            small = new GUIStyle(label) { fontSize = 11, wordWrap = true };
            toggleButton = new GUIStyle(GUI.skin.button) { richText = true };
            small.normal.textColor = new Color(0.8f, 0.78f, 0.72f);
        }
    }
}

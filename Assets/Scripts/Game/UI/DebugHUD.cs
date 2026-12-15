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
    /// It sits in the top-right corner, out of the way of the economy HUD.
    /// </summary>
    public class DebugHUD : MonoBehaviour
    {
        public SimDriver driver;
        public SelectionController selection;
        public GameBootstrap bootstrap;

        static Rect panel = new Rect(0f, 46f, 360f, 640f);
        static bool visible = true;

        string status = "";
        float fps, fpsTimer;
        int frames;
        GUIStyle label, header, small;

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

            var k = Keyboard.current;
            if (k == null) return;
            if (k.f1Key.wasPressedThisFrame) visible = !visible;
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
            if (!visible || driver.World == null) return;
            MakeStyles();
            var world = driver.World;
            panel.x = Screen.width - panel.width - 10f;

            GUI.color = new Color(0f, 0f, 0f, 0.72f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture);
            GUI.color = Color.white;

            GUILayout.BeginArea(new Rect(panel.x + 10f, panel.y + 8f, panel.width - 20f, panel.height - 16f));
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

            GUILayout.Space(6f);
            GUILayout.Label("Match", header);
            GUILayout.BeginHorizontal();
            bool ai = GUILayout.Toggle(driver.AiOpponent, " Computer opponent (player 1)");
            if (ai != driver.AiOpponent) { driver.AiOpponent = ai; driver.UpdateOpponent(); }
            FogView.ShowFog = GUILayout.Toggle(FogView.ShowFog, " Fog");
            GUILayout.EndHorizontal();
            if (driver.Opponent != null) GUILayout.Label("Opponent: " + driver.Opponent.WavesSent + " attack waves sent", small);
            if (world.Winner >= 0) GUILayout.Label("Match over: player " + world.Winner + " won.", label);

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
            GUILayout.FlexibleSpace();
            GUILayout.Label("Drag/click select · double-click: same type · right-click move/gather/build · A attack-move · " +
                            "Shift queues · S stop · Ctrl+1-9 group · F idle worker\n" +
                            "Arrows/edge pan · scroll zoom · [ ] rotate · Space home", small);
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
            small.normal.textColor = new Color(0.8f, 0.78f, 0.72f);
        }
    }
}

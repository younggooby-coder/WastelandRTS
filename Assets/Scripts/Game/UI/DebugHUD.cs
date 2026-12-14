using System;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// Phase 0 developer panel: tick, state hash and timing, pause and speed, and the determinism tools
    /// (verify the current match by re-simulating it, save a replay, play the last replay back).
    /// P pauses, period steps one tick while paused, +/- change speed, F1 hides the panel.
    /// </summary>
    public class DebugHUD : MonoBehaviour
    {
        public SimDriver driver;
        public SelectionController selection;
        public GameBootstrap bootstrap;

        static Rect panel = new Rect(10f, 10f, 340f, 470f);
        static bool visible = true;

        string status = "";
        float fps, fpsTimer;
        int frames;
        GUIStyle label, header, small;

        /// <summary>True if a screen point (Input System coordinates, y up) is over the panel.</summary>
        public static bool ContainsScreenPoint(Vector2 p) => visible && panel.Contains(new Vector2(p.x, Screen.height - p.y));

        static readonly float[] Speeds = { 0.25f, 0.5f, 1f, 2f, 4f, 8f };

        void Update()
        {
            frames++;
            fpsTimer += Time.unscaledDeltaTime;
            if (fpsTimer >= 0.5f) { fps = frames / fpsTimer; frames = 0; fpsTimer = 0f; }

            var k = Keyboard.current;
            if (k == null) return;
            if (k.f1Key.wasPressedThisFrame) visible = !visible;
            if (k.pKey.wasPressedThisFrame) driver.Paused = !driver.Paused;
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

        void OnGUI()
        {
            if (!visible || driver.World == null) return;
            MakeStyles();
            var world = driver.World;

            GUI.color = new Color(0f, 0f, 0f, 0.72f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture);
            GUI.color = Color.white;

            GUILayout.BeginArea(new Rect(panel.x + 10f, panel.y + 8f, panel.width - 20f, panel.height - 16f));
            GUILayout.Label("WASTELAND RTS  ·  Phase 0 sandbox", header);
            GUILayout.Label(driver.IsReplay
                ? "REPLAY  ·  tick " + world.Tick + " / " + driver.PlayingReplay.EndTick
                : "LIVE  ·  controlling player " + driver.LocalPlayer + " (Tab to switch)", label);
            GUILayout.Space(4f);

            GUILayout.Label("Tick " + world.Tick + "   (" + (world.Tick / (float)SimWorld.TicksPerSecond).ToString("0.0") + " s of game)", label);
            GUILayout.Label("State hash  " + world.ComputeHash().ToString("X16"), label);
            GUILayout.Label("Seed " + world.Setup.Seed + "   ·   units " + world.Units.Count + "   ·   selected " +
                            (selection != null ? selection.SelectedCount : 0), label);
            GUILayout.Label("Sim " + driver.AverageTickMs.ToString("0.000") + " ms/tick   ·   " + fps.ToString("0") + " fps", label);

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(driver.Paused ? "Resume (P)" : "Pause (P)")) driver.Paused = !driver.Paused;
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
            GUILayout.Label("Left-drag select · right-click move · S stop · Ctrl+A all\n" +
                            "Arrows/edge pan · scroll zoom · Q/E rotate · Space home · F1 hide", small);
            GUILayout.EndArea();
        }

        void VerifyCurrent()
        {
            var result = Replay.FromWorld(driver.World).Verify();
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
                driver.StartReplay(Replay.Parse(File.ReadAllText(file)));
                status = "Playing " + Path.GetFileName(file) + ". The game pauses if it ever stops matching.";
            }
            catch (Exception e) { status = "Couldn't load replay: " + e.Message; }
        }

        void StressTest()
        {
            var report = DeterminismTest.Run(UnityEngine.Random.Range(1, int.MaxValue), 600, 6);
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

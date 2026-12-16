using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Wasteland.Sim;

namespace Wasteland.EditorTools
{
    public static class SandboxMenu
    {
        const string ScenePath = "Assets/Scenes/Sandbox.unity";

        /// <summary>Creates (or recreates) the Phase 0 sandbox scene and makes it the first scene in the build.</summary>
        [MenuItem("RTS/Create Sandbox Scene", priority = 40)]
        public static void CreateScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            if (!AssetDatabase.IsValidFolder("Assets/Scenes"))
                AssetDatabase.CreateFolder("Assets", "Scenes");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var game = new GameObject("Game");
            game.AddComponent<GameBootstrap>();

            EditorSceneManager.SaveScene(scene, ScenePath);

            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => s.path == ScenePath);
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();

            Debug.Log("[RTS] Created " + ScenePath + ". Press Play to try the sandbox.");
        }

        /// <summary>
        /// The Phase 0 gate: runs 10 minutes of game time with random orders three times (different seeds),
        /// then re-simulates each from its replay and checks every state hash matches. Runs without entering Play.
        /// </summary>
        [MenuItem("RTS/Run Determinism Test", priority = 41)]
        public static void RunDeterminismTest()
        {
            var data = LoadData();
            if (data == null) return;
            int[] seeds = { 1, 4242, 987654 };
            bool allPassed = true;
            for (int i = 0; i < seeds.Length; i++)
            {
                EditorUtility.DisplayProgressBar("Determinism test", "Seed " + seeds[i], i / (float)seeds.Length);
                var report = DeterminismTest.Run(data, seeds[i], 600, 6);
                allPassed &= report.Passed;
                if (report.Passed) Debug.Log("[RTS] " + report.Summary);
                else Debug.LogError("[RTS] " + report.Summary);
            }
            EditorUtility.ClearProgressBar();
            EditorUtility.DisplayDialog("Determinism test",
                allPassed ? "PASSED: all three runs re-simulated to identical state hashes. Details are in the Console."
                          : "FAILED: a replay did not reproduce its match. See the Console for the first tick that differed.", "OK");
        }

        /// <summary>
        /// The Phase 1 gate, headless: 200 units cross the ruined city on three different maps.
        /// Checks they all arrive, none give up, the simulation stays inside its time budget, and replays match.
        /// For the frame-rate half of the gate, use the "Run: 200 units cross the city" button in Play mode.
        /// </summary>
        [MenuItem("RTS/Run Pathing Gate Test (200 units)", priority = 42)]
        public static void RunCrossingTest()
        {
            var data = LoadData();
            if (data == null) return;
            int[] seeds = { 1, 2, 3 };
            bool allPassed = true;
            for (int i = 0; i < seeds.Length; i++)
            {
                EditorUtility.DisplayProgressBar("Pathing gate test", "Map seed " + seeds[i] + ": 200 units crossing the city", i / (float)seeds.Length);
                var report = CityCrossingTest.Run(data, seeds[i]);
                allPassed &= report.Passed;
                if (report.Passed) Debug.Log("[RTS] " + report.Summary);
                else Debug.LogError("[RTS] " + report.Summary);
            }
            EditorUtility.ClearProgressBar();
            EditorUtility.DisplayDialog("Pathing gate test",
                allPassed ? "PASSED on all three maps: every unit arrived, none gave up, the sim stayed inside its time budget and replays matched. Details are in the Console."
                          : "FAILED on at least one map. See the Console for which part.", "OK");
        }

        /// <summary>
        /// The Phase 2 gate: both players run the same scripted build order for 10 minutes on a mirrored start.
        /// Writes a readable timeline (every 30 s: stored and gathered resources, workers, vehicles, buildings,
        /// power) to Logs/EconomyReport.txt and the same numbers to Logs/EconomyReport.csv for a spreadsheet.
        /// </summary>
        [MenuItem("RTS/Run Economy Test (10 minutes)", priority = 43)]
        public static void RunEconomyTest()
        {
            var data = LoadData();
            if (data == null) return;

            EditorUtility.DisplayProgressBar("Economy test", "Two scripted players, 10 minutes of game time...", 0.3f);
            EconomyTest.Report report;
            try { report = EconomyTest.Run(data, 1); }
            finally { EditorUtility.ClearProgressBar(); }

            string logs = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs");
            Directory.CreateDirectory(logs);
            File.WriteAllText(Path.Combine(logs, "EconomyReport.txt"), report.Summary + "\n\n" + report.Timeline);
            File.WriteAllText(Path.Combine(logs, "EconomyReport.csv"), report.Csv);

            if (report.Passed) Debug.Log("[RTS] " + report.Summary + "\n\n" + report.Timeline);
            else Debug.LogError("[RTS] " + report.Summary + "\n\n" + report.Timeline);
            EditorUtility.DisplayDialog("Economy test",
                (report.Passed ? "PASSED. " : "FAILED. ") + "The full timeline is in Logs/EconomyReport.txt (and .csv for a spreadsheet).\n\n" + report.Summary, "OK");
        }

        /// <summary>
        /// Multiplayer self-test: a host and a client in this editor talk over real localhost TCP, both issue random
        /// orders, and every checkpoint hash must match. Then it corrupts the client on purpose and checks the
        /// desync is caught. Results go to the Console and Logs/MultiplayerTest.txt.
        /// </summary>
        [MenuItem("RTS/Run Multiplayer Loopback Test", priority = 44)]
        public static void RunMultiplayerTest()
        {
            var data = LoadData();
            if (data == null) return;
            EditorUtility.DisplayProgressBar("Multiplayer loopback test", "Two players over localhost...", 0.3f);
            var normal = NetLoopbackTest.Run(data, 1200, 7, false);
            EditorUtility.DisplayProgressBar("Multiplayer loopback test", "Checking desync detection...", 0.8f);
            var corrupt = NetLoopbackTest.Run(data, 400, 11, true);
            EditorUtility.ClearProgressBar();
            string text = normal.Summary + "\n" + corrupt.Summary;
            if (normal.Passed && corrupt.Passed) Debug.Log("[RTS] " + text); else Debug.LogError("[RTS] " + text);
            string logs = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs");
            Directory.CreateDirectory(logs);
            File.WriteAllText(Path.Combine(logs, "MultiplayerTest.txt"), text);
            EditorUtility.DisplayDialog("Multiplayer loopback test", (normal.Passed && corrupt.Passed ? "PASSED.\n\n" : "FAILED.\n\n") + text, "OK");
        }

        static GameData LoadData()
        {
            var data = GameDataLoader.Load();
            if (data == null) EditorUtility.DisplayDialog("Game data", "GameData.txt couldn't be read:\n\n" + GameDataLoader.LastError, "OK");
            return data;
        }
    }
}

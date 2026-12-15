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
            int[] seeds = { 1, 4242, 987654 };
            bool allPassed = true;
            for (int i = 0; i < seeds.Length; i++)
            {
                EditorUtility.DisplayProgressBar("Determinism test", "Seed " + seeds[i], i / (float)seeds.Length);
                var report = DeterminismTest.Run(seeds[i], 600, 6);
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
            int[] seeds = { 1, 2, 3 };
            bool allPassed = true;
            for (int i = 0; i < seeds.Length; i++)
            {
                EditorUtility.DisplayProgressBar("Pathing gate test", "Map seed " + seeds[i] + ": 200 units crossing the city", i / (float)seeds.Length);
                var report = CityCrossingTest.Run(seeds[i]);
                allPassed &= report.Passed;
                if (report.Passed) Debug.Log("[RTS] " + report.Summary);
                else Debug.LogError("[RTS] " + report.Summary);
            }
            EditorUtility.ClearProgressBar();
            EditorUtility.DisplayDialog("Pathing gate test",
                allPassed ? "PASSED on all three maps: every unit arrived, none gave up, the sim stayed inside its time budget and replays matched. Details are in the Console."
                          : "FAILED on at least one map. See the Console for which part.", "OK");
        }
    }
}

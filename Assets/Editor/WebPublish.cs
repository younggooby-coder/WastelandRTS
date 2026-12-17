using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Wasteland.EditorTools
{
    /// <summary>
    /// Browser (WebGL) builds, and publishing them to itch.io with butler (itch's uploader). butler must be logged in
    /// once on this PC ("butler login"); it keeps its own credentials, so no key lives in the project.
    /// RTS > Build Web: builds into Builds/Web. RTS > Publish Web to itch.io: builds, then uploads to the page's
    /// "html5" channel. Online play works from the browser through Unity Relay over secure WebSockets.
    /// </summary>
    public static class WebPublish
    {
        const string ItchTarget = "younggooby/wasteland-rts:html5";
        const string ButlerPath = @"C:\Users\Gooby\butler-windows-amd64\butler.exe";

        static string OutDir => Path.Combine(GitRunner.ProjectRoot, "Builds", "Web");

        [MenuItem("RTS/Build Web (browser)", priority = 60)]
        public static void BuildOnly() => Build();

        [MenuItem("RTS/Publish Web to itch.io", priority = 61)]
        public static void BuildAndPublish()
        {
            if (!File.Exists(ButlerPath))
            {
                EditorUtility.DisplayDialog("Publish to itch.io", "butler wasn't found at\n" + ButlerPath, "OK");
                return;
            }
            if (Build()) Push();
        }

        /// <summary>Builds the browser version into Builds/Web. Returns true on success.</summary>
        public static bool Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[RTS] Stop Play mode before building.");
                return false;
            }
            // Gzip with the decompression fallback: loads on any web host (itch, GitHub Pages, a local server),
            // whatever headers it sends.
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.runInBackground = true;   // keep the lockstep match ticking when the tab loses focus

            var previous = EditorUserBuildSettings.activeBuildTarget;
            var previousGroup = BuildPipeline.GetBuildTargetGroup(previous);
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (Directory.Exists(OutDir)) Directory.Delete(OutDir, true);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = OutDir,
                target = BuildTarget.WebGL,
                options = BuildOptions.None
            });
            // Put the editor back on the desktop target so Play mode behaves as before.
            if (previous != BuildTarget.WebGL && EditorUserBuildSettings.activeBuildTarget != previous)
                EditorUserBuildSettings.SwitchActiveBuildTarget(previousGroup, previous);

            bool ok = report.summary.result == BuildResult.Succeeded;
            if (ok) Debug.Log("[RTS] Web build done: " + OutDir + " (" + (report.summary.totalSize / (1024 * 1024)) + " MB, " + report.summary.totalTime + ")");
            else Debug.LogError("[RTS] Web build failed: " + report.summary.totalErrors + " errors. See the console.");
            return ok;
        }

        /// <summary>Uploads Builds/Web to itch.io with butler (only the changed parts are sent).</summary>
        public static void Push()
        {
            string version = DateTime.Now.ToString("yyyy.MM.dd.HHmm");
            var info = new ProcessStartInfo(ButlerPath, "push \"" + OutDir + "\" " + ItchTarget + " --userversion " + version)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(ButlerPath)
            };
            string log = Path.Combine(GitRunner.ProjectRoot, "Logs", "butler_push.txt");
            File.WriteAllText(log, "butler push " + ItchTarget + " " + version + "\n");
            var p = new Process { StartInfo = info, EnableRaisingEvents = true };
            p.OutputDataReceived += (o, e) => { if (e.Data != null) File.AppendAllText(log, e.Data + "\n"); };
            p.ErrorDataReceived += (o, e) => { if (e.Data != null) File.AppendAllText(log, e.Data + "\n"); };
            p.Exited += (o, e) =>
            {
                int code = p.ExitCode;
                EditorApplication.delayCall += () =>
                {
                    if (code == 0) Debug.Log("[RTS] Published to itch.io (" + ItchTarget + ", version " + version + "). Log: " + log);
                    else Debug.LogError("[RTS] butler push failed (exit " + code + "). Log: " + log);
                };
            };
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            Debug.Log("[RTS] Uploading to itch.io in the background... (log: " + log + ")");
        }
    }
}

using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Wasteland.EditorTools
{
    /// <summary>
    /// RTS > Set Up GitHub Repository: one-time setup, same as the MOBA project.
    /// Turns the project folder into a git repository on the main branch, turns on Git LFS for art and audio,
    /// connects it to the GitHub repository, makes the first commit and pushes it.
    /// Safe to run again: each step is skipped if it's already done.
    /// </summary>
    public class GitSetupWindow : EditorWindow
    {
        const string UrlPref = "WastelandRTS.GitRemoteUrl";
        const string DefaultUrl = "https://github.com/younggooby-coder/WastelandRTS.git";

        string remoteUrl;
        string output = "";
        Vector2 scroll;

        [MenuItem("RTS/Set Up GitHub Repository", priority = 20)]
        public static void Open()
        {
            var window = GetWindow<GitSetupWindow>(true, "Set up GitHub");
            window.minSize = new Vector2(520f, 440f);
            window.remoteUrl = EditorPrefs.GetString(UrlPref, DefaultUrl);
            window.Show();
        }

        void OnGUI()
        {
            EditorGUILayout.HelpBox(
                "1. Create an EMPTY repository on GitHub (no README, no .gitignore), named like the address below.\n" +
                "2. Check the address, then click Set up and push.\n" +
                "GitHub may open a sign-in window the first time.", MessageType.Info);

            if (GUILayout.Button("Open GitHub to create the repository"))
                Application.OpenURL("https://github.com/new?name=WastelandRTS&visibility=private");

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("GitHub repository address", EditorStyles.boldLabel);
            remoteUrl = EditorGUILayout.TextField(remoteUrl);

            EditorGUILayout.Space();
            GUI.enabled = !string.IsNullOrWhiteSpace(remoteUrl);
            if (GUILayout.Button("Set up and push", GUILayout.Height(32f))) SetUp();
            GUI.enabled = true;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Result", EditorStyles.boldLabel);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.TextArea(output, EditorStyles.wordWrappedLabel);
            EditorGUILayout.EndScrollView();
        }

        void SetUp()
        {
            string url = remoteUrl.Trim();
            EditorPrefs.SetString(UrlPref, url);
            var log = new StringBuilder();

            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                output = "Stop Play mode first (Unity can't save scenes while playing), then click Set up and push again.";
                return;
            }

            try
            {
                EditorUtility.DisplayProgressBar("GitHub", "Checking git...", 0.05f);
                if (!GitRunner.Step(log, "--version")) return;
                bool lfs = GitRunner.Step(log, "lfs version");
                if (!lfs) log.AppendLine("Git LFS isn't installed. Art and audio files will be stored normally. Install it from git-lfs.com and run this again.\n");

                if (!File.Exists(Path.Combine(GitRunner.ProjectRoot, ".gitignore")))
                    log.AppendLine("WARNING: no .gitignore in the project folder, so Library/ and Temp/ would be committed. Stopping.\n");
                if (!File.Exists(Path.Combine(GitRunner.ProjectRoot, ".gitignore"))) return;

                EditorUtility.DisplayProgressBar("GitHub", "Creating the repository...", 0.15f);
                if (!GitRunner.IsRepository)
                {
                    if (!GitRunner.Step(log, "init -b main"))
                    {
                        if (!GitRunner.Step(log, "init")) return;
                        GitRunner.Step(log, "symbolic-ref HEAD refs/heads/main");
                    }
                }
                else log.AppendLine("Already a git repository.\n");

                if (lfs) GitRunner.Step(log, "lfs install --local");

                var existing = GitRunner.Run("remote get-url origin");
                if (!existing.Ok) { if (!GitRunner.Step(log, "remote add origin " + url)) return; }
                else if (existing.output.Trim() != url) { if (!GitRunner.Step(log, "remote set-url origin " + url)) return; }
                else log.AppendLine("Remote origin already set to " + url + "\n");

                EditorUtility.DisplayProgressBar("GitHub", "Making the first commit...", 0.35f);
                GitRunner.SaveEditor(log);
                GitRunner.ClearStaleLock(log);
                if (!GitRunner.Step(log, "add -A", 600000)) return;
                var commit = GitRunner.Run("commit -m \"Phase 0 foundations: deterministic sim, commands, replays, sandbox\"");
                GitRunner.Append(log, "git commit", commit);
                if (!commit.Ok && !commit.output.Contains("nothing to commit"))
                {
                    if (commit.output.Contains("user.email") || commit.output.Contains("identity"))
                        log.AppendLine("Git doesn't know your name/email yet. Run these once in a terminal, then try again:\n" +
                                       "  git config --global user.name \"Your Name\"\n  git config --global user.email \"you@example.com\"\n");
                    return;
                }

                EditorUtility.DisplayProgressBar("GitHub", "Pushing to GitHub (first push can take a minute)...", 0.6f);
                var push = GitRunner.Run("push -u origin main", 600000);
                GitRunner.Append(log, "git push -u origin main", push);
                if (!push.Ok && (push.output.Contains("fetch first") || push.output.Contains("non-fast-forward")))
                {
                    log.AppendLine("The GitHub repository already has files (probably a README). Merging them in...\n");
                    if (!GitRunner.Step(log, "pull origin main --no-rebase --no-edit --allow-unrelated-histories", 600000)) return;
                    push = GitRunner.Run("push -u origin main", 600000);
                    GitRunner.Append(log, "git push -u origin main", push);
                }

                if (push.Ok)
                {
                    log.AppendLine("Done. From now on use RTS > Save to GitHub and RTS > Get Latest from GitHub.");
                    Debug.Log("[RTS] Project connected to " + url);
                }
                else if (push.output.Contains("not found"))
                    log.AppendLine("GitHub says that repository doesn't exist (or this account can't reach it). Check the address matches the repository you created, then click Set up and push again.");
                else
                    log.AppendLine("The push didn't go through; the reason is in the git output above. Your work is committed locally, so nothing is lost.");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                output = log.ToString();
                Repaint();
            }
        }
    }
}

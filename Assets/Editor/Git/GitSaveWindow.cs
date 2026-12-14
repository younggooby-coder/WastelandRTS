using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Wasteland.EditorTools
{
    /// <summary>
    /// RTS > Save to GitHub / Get Latest from GitHub (same workflow as the MOBA project).
    ///  - Get latest: commits any unsaved local work, then pulls teammates' changes and merges them in.
    ///  - Save and push: commits, pulls (so a teammate's newer work is merged first), then pushes.
    /// If both people changed the same lines, the window lists the conflicted files and offers to undo the merge.
    /// </summary>
    public class GitSaveWindow : EditorWindow
    {
        string message = "";
        string changes = "";
        string output = "";
        Vector2 changesScroll, outputScroll;

        bool mergeInProgress;

        [MenuItem("RTS/Get Latest from GitHub", priority = 1)]
        public static void OpenAndPull()
        {
            Open();
            GetWindow<GitSaveWindow>().GetLatest();
        }

        [MenuItem("RTS/Save to GitHub", priority = 0)]
        public static void Open()
        {
            if (!GitRunner.IsRepository)
            {
                if (EditorUtility.DisplayDialog("GitHub", "This project isn't connected to GitHub yet. Set it up now?", "Set up", "Cancel"))
                    GitSetupWindow.Open();
                return;
            }
            var window = GetWindow<GitSaveWindow>(true, "GitHub");
            window.minSize = new Vector2(480f, 420f);
            window.message = "Update " + DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            window.output = "";
            window.RefreshChanges();
            window.Show();
        }

        void RefreshChanges()
        {
            var result = GitRunner.Run("status --short");
            changes = string.IsNullOrWhiteSpace(result.output) ? "(no changes)" : result.output;
            mergeInProgress = File.Exists(Path.Combine(GitRunner.ProjectRoot, ".git", "MERGE_HEAD"));
        }

        void OnGUI()
        {
            EditorGUILayout.LabelField("Changed files", EditorStyles.boldLabel);
            changesScroll = EditorGUILayout.BeginScrollView(changesScroll, GUILayout.Height(130f));
            EditorGUILayout.TextArea(changes, EditorStyles.wordWrappedLabel);
            EditorGUILayout.EndScrollView();

            if (GUILayout.Button("Refresh list")) RefreshChanges();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("What changed? (commit message)", EditorStyles.boldLabel);
            message = EditorGUILayout.TextField(message);

            EditorGUILayout.Space();
            GUI.enabled = !string.IsNullOrWhiteSpace(message) && !mergeInProgress;
            if (GUILayout.Button("Save and push to GitHub", GUILayout.Height(32f))) SaveAndPush();
            GUI.enabled = !mergeInProgress;
            if (GUILayout.Button("Get latest from GitHub (teammates' changes)", GUILayout.Height(28f))) GetLatest();
            GUI.enabled = true;

            if (mergeInProgress)
            {
                EditorGUILayout.HelpBox("A merge is in progress because you and a teammate changed the same lines. " +
                    "Ask Claude to resolve the conflicted files, or undo the merge to get back to how things were.", MessageType.Warning);
                if (GUILayout.Button("Undo the merge")) AbortMerge();
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Result", EditorStyles.boldLabel);
            outputScroll = EditorGUILayout.BeginScrollView(outputScroll);
            EditorGUILayout.TextArea(output, EditorStyles.wordWrappedLabel);
            EditorGUILayout.EndScrollView();
        }

        void SaveAndPush()
        {
            var log = new StringBuilder();
            try
            {
                if (!CommitLocal(log, message)) return;
                if (!Pull(log)) return;

                EditorUtility.DisplayProgressBar("GitHub", "Pushing to GitHub...", 0.8f);
                // The first push sets the branch's upstream; after that a plain push is enough.
                string pushArgs = HasUpstream() ? "push" : "push -u origin main";
                var push = GitRunner.Run(pushArgs, 600000);
                GitRunner.Append(log, "git " + pushArgs, push);
                if (push.Ok)
                {
                    log.AppendLine("Saved and pushed to GitHub.");
                    Debug.Log("[RTS] Saved to GitHub: " + message);
                }
                else Debug.LogWarning("[RTS] git push failed. See the GitHub window for details.");
            }
            finally
            {
                Finish(log);
            }
        }

        public void GetLatest()
        {
            var log = new StringBuilder();
            try
            {
                if (!CommitLocal(log, "Local work before getting latest (" + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ")")) return;
                if (!Pull(log)) return;
                log.AppendLine("You're up to date with GitHub.");
                Debug.Log("[RTS] Got latest changes from GitHub.");
            }
            finally
            {
                Finish(log);
                AssetDatabase.Refresh(); // load the teammate's changes into Unity
            }
        }

        /// <summary>Saves the editor and commits any local changes. Returns false if something went wrong.</summary>
        static bool CommitLocal(StringBuilder log, string commitMessage)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                log.AppendLine("Stop Play mode first (Unity can't save scenes while playing), then try again.");
                return false;
            }
            GitRunner.SaveEditor(log);
            GitRunner.ClearStaleLock(log);

            EditorUtility.DisplayProgressBar("GitHub", "Saving your changes...", 0.2f);
            var add = GitRunner.Run("add -A", 600000);
            GitRunner.Append(log, "git add -A", add);
            if (!add.Ok) return false;

            var commit = GitRunner.Run("commit -m \"" + commitMessage.Replace("\"", "'") + "\"");
            bool nothingToCommit = commit.output.Contains("nothing to commit");
            GitRunner.Append(log, "git commit", commit);
            return commit.Ok || nothingToCommit;
        }

        /// <summary>Pulls and merges teammates' changes. Returns false on failure or conflicts.</summary>
        static bool Pull(StringBuilder log)
        {
            EditorUtility.DisplayProgressBar("GitHub", "Getting teammates' changes...", 0.5f);
            string pullArgs = HasUpstream() ? "pull --no-rebase --no-edit" : "pull origin main --no-rebase --no-edit --allow-unrelated-histories";
            var pull = GitRunner.Run(pullArgs, 600000);
            GitRunner.Append(log, "git " + pullArgs, pull);
            if (pull.Ok) return true;

            // A brand-new, empty GitHub repository has nothing to pull yet; that's fine, go on and push.
            if (pull.output.Contains("couldn't find remote ref"))
            {
                log.AppendLine("GitHub has nothing yet; this push will be the first.\n");
                return true;
            }

            var conflicts = GitRunner.Run("diff --name-only --diff-filter=U");
            if (!string.IsNullOrWhiteSpace(conflicts.output))
            {
                log.AppendLine("CONFLICT: you and your teammate changed the same parts of these files:");
                log.AppendLine(conflicts.output);
                log.AppendLine();
                log.AppendLine("Nothing was pushed. Ask Claude to resolve these, or click \"Undo the merge\".");
                Debug.LogWarning("[RTS] Merge conflict with teammate's changes. See the GitHub window.");
            }
            return false;
        }

        static bool HasUpstream() => GitRunner.Run("rev-parse --abbrev-ref --symbolic-full-name @{u}").Ok;

        void AbortMerge()
        {
            var log = new StringBuilder();
            var abort = GitRunner.Run("merge --abort");
            GitRunner.Append(log, "git merge --abort", abort);
            if (abort.Ok) log.AppendLine("Merge undone. Your project is back to how it was before getting latest.");
            Finish(log);
            AssetDatabase.Refresh();
        }

        void Finish(StringBuilder log)
        {
            EditorUtility.ClearProgressBar();
            output = log.ToString();
            RefreshChanges();
            Repaint();
        }
    }
}

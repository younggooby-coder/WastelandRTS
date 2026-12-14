using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEngine;

namespace Wasteland.EditorTools
{
    /// <summary>Runs git commands in the project folder without freezing Unity or waiting on invisible prompts.</summary>
    public static class GitRunner
    {
        public struct Result
        {
            public int exitCode;
            public string output;
            public bool Ok => exitCode == 0;
        }

        public static string ProjectRoot => Directory.GetParent(Application.dataPath).FullName;

        public static bool IsRepository => Directory.Exists(Path.Combine(ProjectRoot, ".git"));

        public static Result Run(string arguments, int timeoutMs = 120000)
        {
            string[] candidates = { "git", @"C:\Program Files\Git\cmd\git.exe" };

            // core.safecrlf=false silences the "LF will be replaced by CRLF" warnings, and GIT_TERMINAL_PROMPT=0
            // makes git fail instead of waiting forever for a password typed into an invisible terminal.
            // (The Git Credential Manager sign-in window still appears when GitHub needs you to sign in.)
            string args = "-c core.safecrlf=false " + arguments;

            foreach (var exe in candidates)
            {
                try
                {
                    var info = new ProcessStartInfo(exe, args)
                    {
                        WorkingDirectory = ProjectRoot,
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        RedirectStandardInput = true,
                        CreateNoWindow = true
                    };
                    info.EnvironmentVariables["GIT_TERMINAL_PROMPT"] = "0";

                    using (var process = Process.Start(info))
                    {
                        process.StandardInput.Close();
                        // Read both outputs at the same time; reading one then the other can deadlock.
                        var stdout = process.StandardOutput.ReadToEndAsync();
                        var stderr = process.StandardError.ReadToEndAsync();

                        if (!process.WaitForExit(timeoutMs))
                        {
                            try { process.Kill(); } catch (Exception) { }
                            return new Result { exitCode = -1, output = "git " + arguments + " took too long and was stopped." };
                        }
                        process.WaitForExit();
                        return new Result { exitCode = process.ExitCode, output = (stdout.Result + stderr.Result).Trim() };
                    }
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    // That git path doesn't exist; try the next one.
                }
            }
            return new Result { exitCode = -1, output = "Couldn't find git. Is Git for Windows installed?" };
        }

        /// <summary>Runs a command and adds it and its output to a log. Returns whether it succeeded.</summary>
        public static bool Step(StringBuilder log, string arguments, int timeoutMs = 120000)
        {
            var result = Run(arguments, timeoutMs);
            Append(log, "git " + arguments, result);
            return result.Ok;
        }

        public static void Append(StringBuilder log, string title, Result result)
        {
            log.AppendLine("> " + title + (result.exitCode == 0 ? "" : "   (exit code " + result.exitCode + ")"));
            if (!string.IsNullOrWhiteSpace(result.output)) log.AppendLine(result.output.TrimEnd());
            log.AppendLine();
        }

        /// <summary>Saves assets and open scenes so git sees the latest work. Never throws.</summary>
        public static void SaveEditor(StringBuilder log)
        {
            try
            {
                UnityEditor.AssetDatabase.SaveAssets();
                UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
            }
            catch (Exception e)
            {
                log.AppendLine("Couldn't save open scenes (" + e.Message + "). Continuing with what's on disk.\n");
            }
        }

        /// <summary>
        /// If git was stopped mid-command it can leave .git/index.lock behind, which blocks every later command.
        /// Remove it, but only when no git program is actually running.
        /// </summary>
        public static void ClearStaleLock(StringBuilder log)
        {
            string lockPath = Path.Combine(ProjectRoot, ".git", "index.lock");
            if (!File.Exists(lockPath)) return;
            if (Process.GetProcessesByName("git").Length > 0)
            {
                log.AppendLine("Another git command is still running. Wait a moment and try again.");
                return;
            }
            try
            {
                File.Delete(lockPath);
                log.AppendLine("Removed a leftover git lock file from an earlier stopped command.");
            }
            catch (Exception e)
            {
                log.AppendLine("Couldn't remove .git/index.lock: " + e.Message);
            }
        }
    }
}

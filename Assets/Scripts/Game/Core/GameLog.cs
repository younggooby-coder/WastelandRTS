using System;
using System.IO;
using UnityEngine;

namespace Wasteland
{
    /// <summary>
    /// Writes notable events to Logs/Playtest.log in the project folder (and the Console),
    /// so problems seen during a playtest can be looked at afterwards. The file starts fresh each time you press Play.
    /// </summary>
    public static class GameLog
    {
        static string path;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void StartSession()
        {
            try
            {
                path = Path.Combine(Paths.ProjectRoot, "Logs", "Playtest.log");
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, "Playtest started " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + Environment.NewLine);
            }
            catch (Exception)
            {
                path = null; // no log file in a build without a writable project folder
            }
        }

        public static void Write(string message)
        {
            string line = "[" + Time.time.ToString("0.0") + "s] " + message;
            Debug.Log("[RTS] " + line);
            if (path == null) return;
            try { File.AppendAllText(path, line + Environment.NewLine); }
            catch (Exception) { }
        }
    }

    public static class Paths
    {
        /// <summary>The project folder in the editor; the app's data folder in a build.</summary>
        public static string ProjectRoot => Application.isEditor
            ? Directory.GetParent(Application.dataPath).FullName
            : Application.persistentDataPath;

        public static string ReplayFolder => Path.Combine(ProjectRoot, "Replays");
    }
}

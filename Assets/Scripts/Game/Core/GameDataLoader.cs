using UnityEngine;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// Loads Assets/Resources/Data/GameData.txt. Works in Play mode, in editor menus and in builds.
    /// A mistake in the file is reported with its line number (Console, playtest log and the HUD).
    /// </summary>
    public static class GameDataLoader
    {
        public const string ResourcePath = "Data/GameData";

        public static string LastError { get; private set; }

        public static GameData Load()
        {
            LastError = null;
            var asset = Resources.Load<TextAsset>(ResourcePath);
            if (asset == null)
            {
                LastError = "Couldn't find Assets/Resources/Data/GameData.txt";
                Debug.LogError("[RTS] " + LastError);
                return null;
            }
            try
            {
                var data = GameData.Parse(asset.text);
                Debug.Log("[RTS] Game data loaded: " + data);
                return data;
            }
            catch (GameData.DataException e)
            {
                LastError = e.Message;
                Debug.LogError("[RTS] " + e.Message);
                return null;
            }
            catch (System.Collections.Generic.KeyNotFoundException e)
            {
                LastError = e.Message;
                Debug.LogError("[RTS] " + e.Message);
                return null;
            }
        }
    }
}

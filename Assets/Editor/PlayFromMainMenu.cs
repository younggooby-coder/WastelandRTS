using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Wasteland.EditorTools
{
    /// <summary>
    /// Pressing Play always starts the game at the main menu, like the real build, whichever scene is open in
    /// the editor. Switch it off with RTS > Play Starts From Main Menu to play the open scene directly.
    /// </summary>
    [InitializeOnLoad]
    static class PlayFromMainMenu
    {
        const string Pref = "Wasteland.PlayFromMainMenu";
        const string MenuPath = "RTS/Play Starts From Main Menu";
        const string ScenePath = "Assets/Scenes/MainMenu.unity";

        static PlayFromMainMenu() => EditorApplication.delayCall += Apply;

        static bool Enabled => EditorPrefs.GetBool(Pref, true);

        static void Apply()
        {
            EditorSceneManager.playModeStartScene = Enabled ? AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) : null;
            Menu.SetChecked(MenuPath, Enabled);
        }

        [MenuItem(MenuPath)]
        static void Toggle()
        {
            EditorPrefs.SetBool(Pref, !Enabled);
            Apply();
            Debug.Log(Enabled ? "[RTS] Play now starts from the main menu." : "[RTS] Play now starts in the open scene.");
        }
    }
}

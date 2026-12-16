using UnityEngine;
using UnityEngine.InputSystem;

namespace Wasteland
{
    /// <summary>
    /// A small "Menu" button in the top-right corner (or F10): Resume, Leave match (online: back to the lobby) or
    /// Main menu, Quit. Deliberately plain, like the main menu.
    /// </summary>
    public class InGameMenu : MonoBehaviour
    {
        public SimDriver driver;
        bool open;

        static Rect button;

        /// <summary>True if a screen point (Input System coordinates, y up) is over the menu button or the open menu.</summary>
        public static bool Blocking(Vector2 p) => button.Contains(new Vector2(p.x, Screen.height - p.y)) || isOpen;
        static bool isOpen;
        public static bool IsOpen => isOpen;

        void Update()
        {
            var k = Keyboard.current;
            if (k != null && k.f10Key.wasPressedThisFrame) open = !open;
            isOpen = open;
        }

        void OnGUI()
        {
            button = new Rect(Screen.width - 92f, 8f, 84f, 28f);
            if (GUI.Button(button, open ? "Close" : "Menu (F10)")) open = !open;
            if (!open) return;

            bool online = driver != null && driver.Net != null || OnlineService.Instance?.State == OnlineService.Phase.Playing;
            var r = new Rect((Screen.width - 300f) / 2f, (Screen.height - 230f) / 2f, 300f, 230f);
            GUI.color = new Color(0f, 0f, 0f, 0.88f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
            var title = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            title.normal.textColor = new Color(0.95f, 0.75f, 0.4f);
            GUI.Label(new Rect(r.x, r.y + 10f, r.width, 30f), "Menu", title);

            float y = r.y + 54f;
            if (GUI.Button(new Rect(r.x + 40f, y, 220f, 40f), "Resume")) open = false;
            y += 50f;
            if (GUI.Button(new Rect(r.x + 40f, y, 220f, 40f), online ? "Leave match (back to lobby)" : "Main menu"))
            {
                open = false;
                GameBootstrap.BackToMenu();
            }
            y += 50f;
            if (GUI.Button(new Rect(r.x + 40f, y, 220f, 40f), "Quit game")) Application.Quit();
        }
    }
}

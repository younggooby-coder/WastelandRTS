using UnityEngine;
using UnityEngine.InputSystem;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// The in-game menu: Escape (or F10, or the "Menu" button top right). Escape first backs out of whatever you're
    /// doing - closes the chat box, cancels a building placement or a targeting mode - and opens the menu when
    /// there's nothing left to cancel; Escape again closes it.
    ///   Resume · Options (sound, controls) · Restart match (offline) · Resign (online) · Leave: back to the lobby
    ///   online, to the main menu offline · Quit game. Resigning, leaving, restarting and quitting ask first.
    ///   Online, leaving mid-match counts as resigning (the host resigns you for everyone when you drop out).
    /// Offline the game pauses while the menu is open; online it can't (everyone else is still playing), and says so.
    /// </summary>
    public class InGameMenu : MonoBehaviour
    {
        public SimDriver driver;
        public SelectionController selection;
        public GameBootstrap bootstrap;

        enum Page { Closed, Main, Options, Confirm }
        Page page = Page.Closed;
        System.Action confirmAction;
        string confirmText;
        bool pausedByMenu;

        static Rect button;
        static bool isOpen;

        /// <summary>True if a screen point (Input System coordinates, y up) is over the menu button or the open menu.</summary>
        public static bool Blocking(Vector2 p) => button.Contains(new Vector2(p.x, Screen.height - p.y)) || isOpen;
        public static bool IsOpen => isOpen;

        bool Online => driver != null && driver.Net != null || OnlineService.Instance?.State == OnlineService.Phase.Playing;

        void Update()
        {
            var k = Keyboard.current;
            if (k != null)
            {
                if (k.f10Key.wasPressedThisFrame) Toggle();
                else if (k.escapeKey.wasPressedThisFrame && !ChatHUD.IsTyping) Escape();
            }
            isOpen = page != Page.Closed;
        }

        void Escape()
        {
            if (page == Page.Options || page == Page.Confirm) { page = Page.Main; return; } // back one step
            if (page == Page.Main) { Close(); return; }
            // Nothing open: first back out of a placement or targeting mode, then open the menu.
            if (selection != null && selection.CurrentMode != SelectionController.Mode.Normal) { selection.CancelMode(); return; }
            Open();
        }

        void Toggle()
        {
            if (page == Page.Closed) Open();
            else Close();
        }

        void Open()
        {
            page = Page.Main;
            if (selection != null) selection.CancelMode();
            // Offline: the world waits while you're in the menu (unless it was already paused).
            if (!Online && driver != null && !driver.Paused) { driver.Paused = true; pausedByMenu = true; }
        }

        void Close()
        {
            page = Page.Closed;
            if (pausedByMenu && driver != null) driver.Paused = false;
            pausedByMenu = false;
        }

        void Ask(string text, System.Action action)
        {
            confirmText = text;
            confirmAction = action;
            page = Page.Confirm;
        }

        void OnDisable()
        {
            isOpen = false;
            if (pausedByMenu && driver != null) driver.Paused = false;
            pausedByMenu = false;
        }

        GUIStyle title, body, small, big;

        void OnGUI()
        {
            if (title == null)
            {
                title = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                title.normal.textColor = new Color(0.95f, 0.75f, 0.4f);
                body = new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.MiddleCenter, wordWrap = true, richText = true };
                small = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleLeft, richText = true };
                big = new GUIStyle(GUI.skin.button) { fontSize = 15 };
            }
            button = new Rect(Screen.width - 92f, 8f, 84f, 28f);
            if (GUI.Button(button, page != Page.Closed ? "Close" : "Menu (Esc)")) Toggle();
            if (page == Page.Closed) return;

            // Dim the game behind the menu.
            GUI.color = new Color(0f, 0f, 0f, 0.45f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;

            switch (page)
            {
                case Page.Main: MainPage(); break;
                case Page.Options: OptionsPage(); break;
                case Page.Confirm: ConfirmPage(); break;
            }
        }

        Rect Panel(float w, float h)
        {
            var r = new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);
            GUI.color = new Color(0.02f, 0.025f, 0.035f, 0.96f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = new Color(0.36f, 0.44f, 0.53f);
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, 2f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            return r;
        }

        void MainPage()
        {
            bool online = Online;
            bool canRestart = !online && bootstrap != null && driver != null && driver.World != null && !driver.IsReplay;
            var world = driver != null ? driver.World : null;
            int me = driver != null ? driver.LocalPlayer : 0;
            bool resigned = world != null && me < world.PlayerCount && world.Resigned[me];
            bool canResign = online && world != null && !resigned && world.Winner < 0 && me < world.PlayerCount && !world.Defeated[me];
            float h = 128f + (canRestart || canResign ? 5 : 4) * 50f;
            var r = Panel(320f, h);
            GUI.Label(new Rect(r.x, r.y + 12f, r.width, 30f), online ? "Menu" : "Paused", title);
            GUI.Label(new Rect(r.x + 10f, r.y + 44f, r.width - 20f, 40f),
                      resigned ? "<color=#ff9a80>You resigned. You can keep watching, or leave.</color>"
                      : online ? "<color=#ff9a80>Online: the match keeps running while this is open.</color>" : "The game is paused.", body);
            float y = r.y + 92f, x = r.x + 40f, w = r.width - 80f;
            if (GUI.Button(new Rect(x, y, w, 40f), "Resume", big)) Close();
            y += 50f;
            if (GUI.Button(new Rect(x, y, w, 40f), "Options", big)) page = Page.Options;
            y += 50f;
            if (canRestart)
            {
                if (GUI.Button(new Rect(x, y, w, 40f), "Restart match", big))
                    Ask("Restart this match from the beginning? (Same map, same players.)", () =>
                    {
                        Close();
                        bootstrap.StartNewMatch(driver.World.Setup.Seed);
                    });
                y += 50f;
            }
            if (canResign)
            {
                if (GUI.Button(new Rect(x, y, w, 40f), "Resign", big))
                    Ask("Resign? All your units are destroyed and you're out of the match (your buildings stay standing). You can keep watching.", () =>
                    {
                        driver.Issue(SimCommand.Resign(me));
                        page = Page.Main;
                    });
                y += 50f;
            }
            string leave = online ? "Leave match (back to lobby)" : "Exit to main menu";
            string leaveQuestion = !online ? "Leave this match and go back to the main menu?"
                : resigned || world == null || world.Winner >= 0 ? "Leave the match and go back to the lobby?"
                : driver.Net != null && driver.Net.Session.IsHost ? "Leave the match? You're the host, so the match ends for everyone."
                : "Leave the match? That counts as resigning: all your units are destroyed and you can't rejoin.";
            if (GUI.Button(new Rect(x, y, w, 40f), leave, big))
                Ask(leaveQuestion, () =>
                {
                    Close();
                    GameBootstrap.BackToMenu();
                });
            y += 50f;
            if (GUI.Button(new Rect(x, y, w, 40f), "Quit game", big))
                Ask(online ? "Quit the game? You'll leave the match." : "Quit the game?", () => Application.Quit());
        }

        void OptionsPage()
        {
            var r = Panel(420f, 360f);
            GUI.Label(new Rect(r.x, r.y + 12f, r.width, 30f), "Options", title);
            float y = r.y + 60f, x = r.x + 30f, w = r.width - 60f;

            GUI.Label(new Rect(x, y, w, 22f), "<b>Sound</b>", small); y += 26f;
            AudioSettingsStore.Master = Slider(x, ref y, w, "Master", AudioSettingsStore.Master);
            AudioSettingsStore.Effects = Slider(x, ref y, w, "Effects", AudioSettingsStore.Effects);
            AudioSettingsStore.Ambience = Slider(x, ref y, w, "Ambience", AudioSettingsStore.Ambience);
            bool muted = GUI.Toggle(new Rect(x, y, w, 22f), AudioSettingsStore.Muted, " Mute all sound");
            if (muted != AudioSettingsStore.Muted) AudioSettingsStore.Muted = muted;
            y += 36f;

            GUI.Label(new Rect(x, y, w, 22f), "<b>Controls</b>", small); y += 26f;
            GUI.Label(new Rect(x, y, 170f, 30f), "Hotkey layout: " + ControlScheme.Name, small);
            if (GUI.Button(new Rect(x + 180f, y, w - 180f, 30f), ControlScheme.Wasd ? "Switch to Classic" : "Switch to WASD"))
            {
                ControlScheme.Current = ControlScheme.Wasd ? ControlScheme.Layout.Classic : ControlScheme.Layout.Wasd;
                if (selection != null) selection.CancelMode();
                GameLog.Write("Control scheme: " + ControlScheme.Name);
            }
            y += 40f;
            GUI.Label(new Rect(x, y, w, 22f), "<size=11>Settings are saved for next time.</size>", small);

            if (GUI.Button(new Rect(r.x + (r.width - 160f) / 2f, r.yMax - 52f, 160f, 36f), "Back", big)) page = Page.Main;
        }

        float Slider(float x, ref float y, float w, string label, float value)
        {
            GUI.Label(new Rect(x, y, 90f, 22f), label, small);
            float v = GUI.HorizontalSlider(new Rect(x + 90f, y + 6f, w - 140f, 16f), value, 0f, 1f);
            GUI.Label(new Rect(x + w - 44f, y, 44f, 22f), Mathf.RoundToInt(v * 100f) + "%", small);
            y += 28f;
            return Mathf.Abs(v - value) > 0.001f ? v : value; // only write (and save) when it actually moved
        }

        void ConfirmPage()
        {
            var r = Panel(380f, 180f);
            GUI.Label(new Rect(r.x + 20f, r.y + 20f, r.width - 40f, 70f), confirmText, body);
            if (GUI.Button(new Rect(r.x + 40f, r.yMax - 60f, 130f, 40f), "Yes", big))
            {
                var action = confirmAction;
                confirmAction = null;
                action?.Invoke();
            }
            if (GUI.Button(new Rect(r.xMax - 170f, r.yMax - 60f, 130f, 40f), "Cancel", big)) page = Page.Main;
        }
    }
}

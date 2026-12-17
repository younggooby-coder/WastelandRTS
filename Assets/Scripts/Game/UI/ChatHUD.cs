using System.Collections.Generic;
using UnityEngine;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// In-game text chat, bottom left. Enter starts typing, Enter sends, Esc cancels, Tab switches between the Team
    /// and All channels. All goes to every player; Team only to your allies (none yet in a 1v1, so team lines stay on
    /// your screen). Chat travels over the match connection and never touches the simulation.
    /// While typing, IsTyping is true and the game's hotkeys and camera keys stand down.
    /// </summary>
    public sealed class ChatHUD : MonoBehaviour
    {
        public SimDriver driver;

        /// <summary>True while the chat box has the keyboard: hotkeys and camera keys must ignore keys.</summary>
        public static bool IsTyping { get; private set; }

        const string NameKey = "Wasteland.PlayerName";   // the name entered in the main menu
        const int MaxLength = 160, Keep = 60, ShowIdle = 7, ShowTyping = 12;
        const float LineSeconds = 10f, FadeSeconds = 2f;

        struct Line { public string Text; public float Time; }
        readonly List<Line> lines = new List<Line>();

        bool team;            // channel being typed into (remembered between messages)
        string draft = "";
        bool focusPending;
        GUIStyle lineStyle, inputStyle, tagStyle, hintStyle;

        readonly System.Collections.Generic.HashSet<int> resignShown = new System.Collections.Generic.HashSet<int>();

        void OnDisable() => IsTyping = false;
        void OnDestroy() => IsTyping = false;

        void Update()
        {
            var session = driver != null && driver.Net != null ? driver.Net.Session : null;
            if (session == null) return;
            while (session.ChatInbox.Count > 0)
            {
                var m = session.ChatInbox.Dequeue();
                if (m.Team && (driver.World == null || !driver.World.AreAllies(m.Player, driver.LocalPlayer))) continue; // not for us
                Add(m.Player, m.Team, m.Name, m.Text);
                GameAudio.PlayUi(UiSound.Ack);
            }
            // Resignations (including players the host resigned when they dropped out).
            var w = driver.World;
            if (w != null)
                foreach (var e in w.RecentResignations)
                {
                    if (!resignShown.Add(e.Player)) continue;
                    lines.Add(new Line { Text = "<color=#a0a8b0><i>" + Escape(PlayerNames.Of(e.Player)) + " resigned - their units are gone.</i></color>", Time = Time.unscaledTime });
                    if (lines.Count > Keep) lines.RemoveAt(0);
                }
            while (session.Notices.Count > 0)
            {
                lines.Add(new Line { Text = "<color=#a0a8b0><i>" + Escape(session.Notices.Dequeue()) + "</i></color>", Time = Time.unscaledTime });
                if (lines.Count > Keep) lines.RemoveAt(0);
            }
        }

        bool HasTeammates()
        {
            var world = driver != null ? driver.World : null;
            if (world == null) return false;
            for (int p = 0; p < world.PlayerCount; p++) if (p != driver.LocalPlayer && world.AreAllies(p, driver.LocalPlayer)) return true;
            return false;
        }

        string MyName(int player)
        {
            string n = PlayerPrefs.GetString(NameKey, "").Trim();
            return n.Length > 0 ? n : "Player " + (player + 1);
        }

        void Add(int player, bool teamChannel, string name, string text)
        {
            var c = Visuals.PlayerColor(player);
            string col = ColorUtility.ToHtmlStringRGB(Color.Lerp(c, Color.white, 0.25f));
            string tag = teamChannel ? "<color=#7fd6a0>[Team]</color> " : "<color=#e8c56a>[All]</color> ";
            lines.Add(new Line { Text = tag + "<color=#" + col + "><b>" + Escape(name) + ":</b></color> " + Escape(text), Time = Time.unscaledTime });
            if (lines.Count > Keep) lines.RemoveAt(0);
        }

        /// <summary>Stops typed text being read as rich-text tags.</summary>
        static string Escape(string s) => string.IsNullOrEmpty(s) ? "" : s.Replace("<", "<​");

        void Send()
        {
            string text = draft.Trim();
            draft = "";
            if (text.Length == 0) return;
            int me = driver.LocalPlayer;
            string name = MyName(me);
            Add(me, team, name, text);
            var session = driver.Net != null ? driver.Net.Session : null;
            if (session != null && (!team || HasTeammates())) session.SendChat(team, name, text);
        }

        void Open()
        {
            IsTyping = true;
            focusPending = true;
            draft = "";
        }

        void Close()
        {
            IsTyping = false;
            draft = "";
            GUIUtility.keyboardControl = 0;
        }

        void OnGUI()
        {
            if (driver == null || driver.World == null) { if (IsTyping) Close(); return; }
            GUI.depth = -20;
            Styles();
            var e = Event.current;

            // Keys first, before the text field gets them.
            if (e.type == EventType.KeyDown)
            {
                bool enter = e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter;
                if (!IsTyping)
                {
                    if (enter && GUIUtility.keyboardControl == 0 && !InGameMenu.IsOpen) { Open(); e.Use(); }
                }
                else if (enter) { Send(); Close(); e.Use(); }
                else if (e.keyCode == KeyCode.Escape) { Close(); e.Use(); }
                else if (e.keyCode == KeyCode.Tab) { team = !team; e.Use(); }
                else if (e.character == '\n' || e.character == '\t') e.Use();
            }

            float width = Mathf.Min(460f, Screen.width * 0.34f);
            float x = 12f, bottom = Screen.height - (IsTyping ? 26f : 12f);
            float lineH = 19f;

            // The input line.
            if (IsTyping)
            {
                var box = new Rect(x, bottom - 26f, width, 26f);
                GUI.color = new Color(0f, 0f, 0f, 0.7f);
                GUI.DrawTexture(box, Texture2D.whiteTexture);
                GUI.color = Color.white;
                var tagRect = new Rect(box.x + 6f, box.y + 4f, 56f, 18f);
                GUI.Label(tagRect, team ? "<color=#7fd6a0>[Team]</color>" : "<color=#e8c56a>[All]</color>", tagStyle);
                GUI.SetNextControlName("ChatInput");
                draft = GUI.TextField(new Rect(box.x + 60f, box.y + 3f, box.width - 66f, 20f), draft, MaxLength, inputStyle);
                if (focusPending || GUI.GetNameOfFocusedControl() != "ChatInput") { GUI.FocusControl("ChatInput"); focusPending = false; }
                string hint = "Enter send  ·  Tab " + (team ? "all chat" : "team chat") + "  ·  Esc cancel" +
                              (team && !HasTeammates() ? "   (no teammates: only you see team chat)" : "");
                GUI.Label(new Rect(x + 2f, box.yMax + 0f, width + 200f, 14f), hint, hintStyle);
                bottom = box.y - 4f;
            }

            // Recent lines: while typing, the last few with a backing; otherwise only fresh ones, fading out.
            float now = Time.unscaledTime;
            int show = IsTyping ? ShowTyping : ShowIdle;
            int start = Mathf.Max(0, lines.Count - show);
            int visible = 0;
            for (int i = start; i < lines.Count; i++) if (IsTyping || now - lines[i].Time < LineSeconds) visible++;
            if (visible == 0) return;

            float top = bottom - visible * lineH;
            if (IsTyping)
            {
                GUI.color = new Color(0f, 0f, 0f, 0.45f);
                GUI.DrawTexture(new Rect(x, top - 4f, width, visible * lineH + 6f), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
            float y = top;
            for (int i = start; i < lines.Count; i++)
            {
                float age = now - lines[i].Time;
                if (!IsTyping && age >= LineSeconds) continue;
                float a = IsTyping ? 1f : Mathf.Clamp01((LineSeconds - age) / FadeSeconds);
                var r = new Rect(x + 6f, y, width - 10f, lineH);
                GUI.color = new Color(0f, 0f, 0f, 0.8f * a);
                GUI.Label(new Rect(r.x + 1f, r.y + 1f, r.width, r.height), StripColors(lines[i].Text), lineStyle); // shadow
                GUI.color = new Color(1f, 1f, 1f, a);
                GUI.Label(r, lines[i].Text, lineStyle);
                y += lineH;
            }
            GUI.color = Color.white;
        }

        static string StripColors(string s) => System.Text.RegularExpressions.Regex.Replace(s, "<color=#[0-9A-Fa-f]{6}>|</color>", "");

        void Styles()
        {
            if (lineStyle != null) return;
            lineStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, richText = true, wordWrap = false, clipping = TextClipping.Clip };
            lineStyle.normal.textColor = new Color(0.92f, 0.9f, 0.85f);
            tagStyle = new GUIStyle(lineStyle) { fontStyle = FontStyle.Bold };
            inputStyle = new GUIStyle(GUI.skin.textField) { fontSize = 13 };
            hintStyle = new GUIStyle(GUI.skin.label) { fontSize = 10 };
            hintStyle.normal.textColor = new Color(0.7f, 0.68f, 0.6f);
        }
    }
}

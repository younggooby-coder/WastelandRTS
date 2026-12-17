using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Services.Lobbies.Models;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// The MainMenu scene's whole UI (immediate-mode GUI, drawn in a dark steel style that's easy to reskin later).
    /// Screens: name entry (first launch), main menu, the online lobby (games top-left with details and
    /// Enter/Create, chat bottom-left, players on the right) and the game room (players, chat, map panel with a
    /// preview, Back/Ready/Launch). All the online work is in OnlineService; this draws it and forwards clicks.
    /// </summary>
    public class MainMenu : MonoBehaviour
    {
        const string NameKey = "Wasteland.PlayerName";
        const float M = 16f; // outer margin

        enum Page { Name, Main, Online, Practice }
        Page page;
        string nameField = "";
        string chatField = "";
        string roomName = "";
        int newMapSize = 80;
        MapType newMapType = MapType.Ruins;
        // Practice vs computer: the map picked on the practice screen.
        MapType practiceType = MapType.Ruins;
        int practiceSize = 96, practiceSeed = 1;
        bool creating;
        string selectedRoom;
        float lastRowClick;
        Vector2 scrollGames, scrollPlayers, scrollChat, scrollRoomChat;
        int lastChatCount, lastRoomChatCount;
        GameData data;

        OnlineService Online => OnlineService.Instance;

        void Awake()
        {
            OnlineService.Ensure();
            data = GameDataLoader.Load();
            nameField = PlayerPrefs.GetString(NameKey, "");
            page = nameField.Length == 0 ? Page.Name : Online.State != OnlineService.Phase.Offline ? Page.Online : Page.Main;
            var cam = Camera.main;
            if (cam != null) { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.03f, 0.04f, 0.06f); }
        }

        bool enterDown; // read before any text field can swallow the key

        void OnGUI()
        {
            MakeStyles();
            enterDown = Event.current.type == EventType.KeyDown
                && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter || Event.current.character == '\n');
            switch (page)
            {
                case Page.Name: NameScreen(); break;
                case Page.Main: MainScreen(); break;
                case Page.Practice: PracticeScreen(); break;
                case Page.Online:
                    if (Online.State == OnlineService.Phase.Room || Online.State == OnlineService.Phase.Starting) RoomScreen();
                    else LobbyScreen();
                    break;
            }
        }

        // =====================================================================
        // Name and main menu
        // =====================================================================

        void NameScreen()
        {
            var r = Centered(480f, 250f);
            Panel(r);
            GUILayout.BeginArea(Inset(r, 22f));
            GUILayout.Label("WASTELAND RTS", title);
            GUILayout.Space(10f);
            GUILayout.Label("What should other players call you?", body);
            GUI.SetNextControlName("name");
            nameField = GUILayout.TextField(nameField, 20, field, GUILayout.Height(32f));
            GUI.FocusControl("name");
            GUILayout.Space(12f);
            bool ok = nameField.Trim().Length >= 2;
            GUI.enabled = ok;
            if (GUILayout.Button("CONTINUE", bigButton, GUILayout.Height(44f)) || (ok && enterDown))
            {
                PlayerPrefs.SetString(NameKey, nameField.Trim());
                PlayerPrefs.Save();
                page = Page.Main;
            }
            GUI.enabled = true;
            GUILayout.Label("2 to 20 characters. You can change it later.", small);
            GUILayout.EndArea();
        }

        void MainScreen()
        {
            var r = Centered(440f, 420f);
            Panel(r);
            GUILayout.BeginArea(Inset(r, 22f));
            GUILayout.Label("WASTELAND RTS", title);
            GUILayout.Label("Playing as <b>" + nameField + "</b>", body);
            GUILayout.Space(16f);
            if (GUILayout.Button("PLAY ONLINE", bigButton, GUILayout.Height(52f)))
            {
                Online.Message = "";
                Online.GoOnline(nameField);
                page = Page.Online;
            }
            if (GUILayout.Button("PRACTICE VS COMPUTER", bigButton, GUILayout.Height(52f)))
            {
                practiceSeed = Random.Range(1, 1000000);
                page = Page.Practice;
            }
            GUILayout.Space(6f);
            if (GUILayout.Button("Change name", button, GUILayout.Height(32f))) page = Page.Name;
            if (GUILayout.Button("Quit", button, GUILayout.Height(32f))) Application.Quit();
            GUILayout.FlexibleSpace();
            if (Online.Message.Length > 0) GUILayout.Label("<color=#ff8a70>" + Online.Message + "</color>", small);
            GUILayout.Label("Version " + Online.VersionTag, small);
            GUILayout.EndArea();
        }

        // =====================================================================
        // Practice vs computer: pick the map
        // =====================================================================

        MatchRoster roster;

        /// <summary>
        /// The offline lobby: you plus up to seven bots, each on a team (free-for-all or 2-4 teams), and the map.
        /// Laid out like the online room: players on the left, the map on the right, Back/Start along the bottom.
        /// </summary>
        void PracticeScreen()
        {
            if (roster == null) roster = GameBootstrap.PracticeRoster ?? MatchRoster.Practice(nameField);
            roster.Slots[0].Name = nameField;
            float W = Screen.width, H = Screen.height;

            var banner = new Rect(M, M, W - 2f * M, 92f);
            Panel(banner);
            GUI.Label(new Rect(banner.x + 22f, banner.y + 10f, banner.width * 0.6f, 36f), "PRACTICE VS COMPUTER", title);
            GUI.Label(new Rect(banner.x + 22f, banner.y + 52f, 600f, 26f), roster.Count + " players  ·  " + roster.Describe(), body);
            var right = new GUIStyle(body) { alignment = TextAnchor.MiddleRight };
            GUI.Label(new Rect(banner.x + banner.width * 0.4f, banner.y + 50f, banner.width * 0.6f - 22f, 30f),
                      roster.IsPlayable ? "<color=#8fe07a>Ready to start.</color>" : "<color=#ff6a5a>Put someone on another team.</color>", right);

            float panelW = Mathf.Clamp(W * 0.3f, 320f, 480f);
            var mapRect = new Rect(W - M - panelW, banner.yMax + M, panelW, H - banner.yMax - 3f * M - 64f);
            var table = new Rect(M, banner.yMax + M, mapRect.x - 2f * M, mapRect.height);
            PracticePlayers(table);
            PracticeMap(mapRect);

            float by = H - M - 60f;
            if (GUI.Button(new Rect(M, by, 240f, 60f), "BACK", bigButton)) page = Page.Main;
            GUI.enabled = roster.IsPlayable;
            if (GUI.Button(new Rect(W - M - 300f, by, 300f, 60f), "START", bigButton) || (roster.IsPlayable && enterDown))
            {
                OnlineService.PendingSession = null;
                GameBootstrap.PracticeChosen = true;
                GameBootstrap.PracticeMapType = practiceType;
                GameBootstrap.PracticeMapSize = Mathf.Max(practiceSize, roster.Count > 2 ? MapGrid.MinSizeFor(roster.Count, practiceType) : 0);
                GameBootstrap.PracticeSeed = practiceSeed;
                GameBootstrap.PracticeRoster = roster;
                SceneManager.LoadScene("Sandbox");
            }
            GUI.enabled = true;
        }

        void PracticePlayers(Rect r)
        {
            Panel(r);
            float[] cols = { 0.06f, 0.36f, 0.3f, 0.14f, 0.14f };
            var head = new Rect(r.x + 6f, r.y + 6f, r.width - 12f, 34f);
            HeaderRow(head, new[] { "", "NAME", "TEAM", "CONTROL", "" }, cols);
            float y = head.yMax + 6f;
            float w = r.width - 12f;
            for (int i = 0; i < roster.Count; i++)
            {
                var slot = roster.Slots[i];
                var row = new Rect(r.x + 6f, y, w, 32f);
                float x = row.x;
                Fill(new Rect(x + 8f, row.y + 7f, 18f, 18f), Visuals.PlayerColor(i));
                x += w * cols[0];
                GUI.Label(new Rect(x + 6f, row.y + 4f, w * cols[1] - 6f, 26f), slot.Name + (i == 0 ? "  <color=#7f8fa0>(you)</color>" : ""), cell);
                x += w * cols[1];
                // Team: < Team N > (free-for-all: everyone on their own)
                if (roster.FreeForAll) GUI.Label(new Rect(x + 6f, row.y + 4f, w * cols[2] - 6f, 26f), "<color=#7f8fa0>Free for all</color>", cell);
                else
                {
                    if (GUI.Button(new Rect(x + 4f, row.y + 2f, 30f, 28f), "<", button)) roster.CycleTeam(i, -1);
                    GUI.Label(new Rect(x + 38f, row.y + 4f, w * cols[2] - 76f, 26f), "Team " + (slot.Team + 1), new GUIStyle(cell) { alignment = TextAnchor.UpperCenter });
                    if (GUI.Button(new Rect(x + w * cols[2] - 34f, row.y + 2f, 30f, 28f), ">", button)) roster.CycleTeam(i, 1);
                }
                x += w * cols[2];
                GUI.Label(new Rect(x + 6f, row.y + 4f, w * cols[3] - 6f, 26f), slot.Bot ? "Computer" : "You", cell);
                x += w * cols[3];
                if (slot.Bot && roster.Count > 2 && GUI.Button(new Rect(x + 4f, row.y + 2f, w * cols[4] - 8f, 28f), "Remove", button)) { roster.Remove(i); break; }
                y += 34f;
            }

            y += 8f;
            GUI.enabled = roster.CanAddBot;
            if (GUI.Button(new Rect(r.x + 12f, y, 200f, 34f), "+ Add bot", button)) roster.AddBot();
            GUI.enabled = true;
            GUI.Label(new Rect(r.x + 224f, y + 6f, 300f, 26f), roster.Count + " / " + MatchRoster.LobbyMax + " players", dim);
            y += 50f;

            GUI.Label(new Rect(r.x + 12f, y, 300f, 26f), "Teams", header);
            y += 32f;
            float bx = r.x + 12f;
            if (GUI.Toggle(new Rect(bx, y, 150f, 34f), roster.FreeForAll, "Free for all", button) && !roster.FreeForAll) roster.SetTeamCount(roster.Count);
            bx += 156f;
            for (int t = 2; t <= Mathf.Min(4, roster.Count - 1); t++)
            {
                bool on = !roster.FreeForAll && roster.TeamCount == t;
                if (GUI.Toggle(new Rect(bx, y, 104f, 34f), on, t + " teams", button) && !on) roster.SetTeamCount(t);
                bx += 110f;
            }
            y += 44f;
            GUI.Label(new Rect(r.x + 12f, y, r.width - 24f, 60f),
                      "Teammates share vision. Pipe your network into a teammate's to share upgrades and send each other resources " +
                      "(select a building on the joined network). Bases are spread round the edge of the map.", small);
        }

        void PracticeMap(Rect r)
        {
            Panel(r);
            var head = new Rect(r.x + 6f, r.y + 6f, r.width - 12f, 34f);
            HeaderRow(head, new[] { "MAP" }, new[] { 1f });
            bool many = roster.Count > 2;
            var type = practiceType;
            int size = Mathf.Max(practiceSize, many ? MapGrid.MinSizeFor(roster.Count, type) : 0);

            float side = Mathf.Min(r.width - 40f, r.height - 250f);
            var box = new Rect(r.x + (r.width - side) / 2f, head.yMax + 14f, side, side);
            Fill(new Rect(box.x - 2f, box.y - 2f, box.width + 4f, box.height + 4f), Steel);
            var tex = Preview(practiceSeed, size, type, roster.Count);
            if (tex != null) GUI.DrawTexture(box, tex);

            float y = box.yMax + 14f;
            GUI.Label(new Rect(r.x + 16f, y + 4f, 110f, 26f), "Map type", body);
            float bx = r.x + 130f;
            foreach (var t in MapTypes.All)
            {
                if (GUI.Toggle(new Rect(bx, y, 96f, 32f), type == t, MapTypes.Name(t), button) && type != t) practiceType = t;
                bx += 100f;
            }
            GUI.enabled = true;
            y += 40f;
            GUI.Label(new Rect(r.x + 16f, y + 4f, 110f, 26f), "Map size", body);
            bx = r.x + 130f;
            foreach (int s in OnlineService.MapSizes)
            {
                GUI.enabled = !many || s >= MapGrid.MinSizeFor(roster.Count, type);
                if (GUI.Toggle(new Rect(bx, y, 60f, 32f), size == s, s.ToString(), button) && size != s) practiceSize = s;
                bx += 64f;
            }
            GUI.enabled = true;
            y += 40f;
            if (GUI.Button(new Rect(r.x + 130f, y, r.width - 146f, 32f), "New random map", button)) practiceSeed = Random.Range(1, 1000000);
            y += 40f;
            GUI.Label(new Rect(r.x + 16f, y, r.width - 32f, 48f),
                      (many ? "Map " + size + " x " + size + " (bigger maps unlock as players are added). " : "") + MapTypes.Blurb(type), small);
        }

        // =====================================================================
        // Online lobby
        // =====================================================================

        void LobbyScreen()
        {
            float W = Screen.width, H = Screen.height;

            if (Online.State == OnlineService.Phase.Connecting || Online.State == OnlineService.Phase.Offline)
            {
                var c = Centered(460f, 190f);
                Panel(c);
                GUILayout.BeginArea(Inset(c, 22f));
                if (Online.State == OnlineService.Phase.Connecting) GUILayout.Label("Connecting to the lobby...", header);
                else GUILayout.Label("<color=#ff8a70>" + (Online.Message.Length > 0 ? Online.Message : "Offline.") + "</color>", body);
                GUILayout.FlexibleSpace();
                GUILayout.BeginHorizontal();
                if (Online.State == OnlineService.Phase.Offline && GUILayout.Button("TRY AGAIN", button, GUILayout.Height(36f))) { Online.Message = ""; Online.GoOnline(nameField); }
                if (GUILayout.Button("BACK", button, GUILayout.Height(36f))) { Online.GoOffline(); Online.Message = ""; page = Page.Main; }
                GUILayout.EndHorizontal();
                GUILayout.EndArea();
                return;
            }

            float rightW = Mathf.Clamp(W * 0.24f, 260f, 420f);
            var players = new Rect(W - M - rightW, M, rightW, H - 2f * M - 74f);
            var back = new Rect(players.x + (rightW - 220f) / 2f, players.yMax + 14f, 220f, 56f);
            float leftW = players.x - 2f * M;
            float topH = Mathf.Clamp(H * 0.44f, 260f, 520f);
            var games = new Rect(M, M, leftW * 0.6f, topH);
            var details = new Rect(games.xMax + M, M, leftW - games.width - M, topH - 72f);
            var enter = new Rect(details.x, details.yMax + 14f, (details.width - 12f) / 2f, 56f);
            var create = new Rect(enter.xMax + 12f, enter.y, enter.width, 56f);
            var chat = new Rect(M, games.yMax + M, leftW, H - games.yMax - 2f * M);

            Lobby selected = null;
            foreach (var l in Online.Rooms) if (l.Id == selectedRoom) selected = l;

            GamesTable(games);
            Details(details, selected);
            bool canEnter = selected != null && !OnlineService.IsPlaying(selected) && selected.AvailableSlots > 0;
            GUI.enabled = canEnter && !creating;
            if (GUI.Button(enter, "ENTER", bigButton)) Online.JoinRoom(selected.Id);
            GUI.enabled = !creating;
            if (GUI.Button(create, "CREATE", bigButton)) { creating = true; if (roomName.Length == 0) roomName = nameField + "'s game"; }
            GUI.enabled = true;
            ChatPanel(chat, Online.LobbyChat, ref scrollChat, ref lastChatCount, false);
            PlayersPanel(players);
            if (GUI.Button(back, "BACK", bigButton)) { Online.GoOffline(); page = Page.Main; }

            if (creating) CreateDialog();
        }

        void GamesTable(Rect r)
        {
            Panel(r);
            float[] cols = { 0.46f, 0.2f, 0.14f, 0.2f };
            string[] names = { "GAME", "STATUS", "MAP", "PLAYERS" };
            var head = new Rect(r.x + 6f, r.y + 6f, r.width - 12f, 34f);
            HeaderRow(head, names, cols);

            var view = new Rect(r.x + 6f, head.yMax + 4f, r.width - 12f, r.height - head.height - 16f);
            float rowH = 30f;
            var content = new Rect(0f, 0f, view.width - 18f, Mathf.Max(view.height, Online.Rooms.Count * rowH));
            scrollGames = GUI.BeginScrollView(view, scrollGames, content);
            float y = 0f;
            // Open games first, then games in progress.
            foreach (bool wantOpen in new[] { true, false })
                foreach (var l in Online.Rooms)
                {
                    bool playing = OnlineService.IsPlaying(l);
                    if (playing == wantOpen) continue;
                    var row = new Rect(0f, y, content.width, rowH - 2f);
                    bool isSel = l.Id == selectedRoom;
                    if (isSel) Fill(row, RowSelected);
                    else if (row.Contains(Event.current.mousePosition)) Fill(row, RowHover);
                    var style = isSel ? cellSelected : cell;
                    string status = playing ? "Playing" : l.AvailableSlots > 0 ? "Open" : "Full";
                    Cells(row, new[] { l.Name, status, MapTypes.Name(OnlineService.MapTypeOf(l)) + " " + OnlineService.MapOf(l), l.Players.Count + " / " + l.MaxPlayers }, cols, style);
                    if (Event.current.type == EventType.MouseDown && row.Contains(Event.current.mousePosition))
                    {
                        bool dbl = isSel && Time.unscaledTime - lastRowClick < 0.35f;
                        selectedRoom = l.Id;
                        lastRowClick = Time.unscaledTime;
                        if (dbl && !playing && l.AvailableSlots > 0) Online.JoinRoom(l.Id);
                        Event.current.Use();
                    }
                    y += rowH;
                }
            if (Online.Rooms.Count == 0) GUI.Label(new Rect(8f, 6f, content.width, 24f), "No games yet. Press CREATE to host one.", dim);
            GUI.EndScrollView();
        }

        void Details(Rect r, Lobby l)
        {
            Panel(r);
            GUILayout.BeginArea(Inset(r, 18f));
            if (l == null)
            {
                GUILayout.Label("Online lobby", header);
                GUILayout.Space(8f);
                GUILayout.Label(Online.PlayersOnline().Count + " player(s) here", body);
                GUILayout.Space(8f);
                GUILayout.Label("Pick a game on the left to see it, then ENTER to join. Or CREATE your own.", body);
                GUILayout.FlexibleSpace();
                GUILayout.Label("Version " + Online.VersionTag, small);
            }
            else
            {
                bool playing = OnlineService.IsPlaying(l);
                GUILayout.Label(l.Name, header);
                GUILayout.Space(6f);
                GUILayout.Label(playing ? "<color=#e0b060>In progress</color>" : l.AvailableSlots > 0 ? "<color=#8fe07a>Open</color>" : "Full", body);
                GUILayout.Label(l.Players.Count + " / " + l.MaxPlayers + " players", body);
                GUILayout.Label(MapTypes.Name(OnlineService.MapTypeOf(l)) + " map, " + OnlineService.MapOf(l) + " x " + OnlineService.MapOf(l), body);
                var names = new List<string>();
                foreach (var p in l.Players) names.Add(OnlineService.NameOf(p) + (p.Id == l.HostId ? " (host)" : ""));
                GUILayout.Space(6f);
                GUILayout.Label(string.Join(playing ? "  vs  " : ", ", names.ToArray()), body);
                GUILayout.FlexibleSpace();
                GUILayout.Label(playing ? "This game has started." : "Press ENTER (or double-click it) to join.", small);
            }
            if (Online.Message.Length > 0) GUILayout.Label("<color=#ff8a70>" + Online.Message + "</color>", small);
            GUILayout.EndArea();
        }

        void PlayersPanel(Rect r)
        {
            Panel(r);
            var online = new List<Player>();
            if (Online.General?.Players != null)
            {
                var visible = Online.PlayersOnline();
                foreach (var p in Online.General.Players)
                    if (visible.Contains(p) || OnlineService.StatusOf(p) == "room") online.Add(p);
            }
            var head = new Rect(r.x + 6f, r.y + 6f, r.width - 12f, 34f);
            HeaderRow(head, new[] { "PLAYERS (" + online.Count + ")" }, new[] { 1f });
            var view = new Rect(r.x + 6f, head.yMax + 6f, r.width - 12f, r.height - head.height - 18f);
            var content = new Rect(0f, 0f, view.width - 18f, Mathf.Max(view.height, online.Count * 26f));
            scrollPlayers = GUI.BeginScrollView(view, scrollPlayers, content);
            float y = 0f;
            foreach (var p in online)
            {
                string extra = p.Id == Online.MyId ? "  <color=#7f8fa0>(you)</color>" : OnlineService.StatusOf(p) == "room" ? "  <color=#7f8fa0>(in a game room)</color>" : "";
                GUI.Label(new Rect(8f, y, content.width - 8f, 24f), OnlineService.NameOf(p) + extra, cell);
                y += 26f;
            }
            GUI.EndScrollView();
        }

        void CreateDialog()
        {
            Fill(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.5f));
            var r = Centered(520f, 250f);
            Panel(r);
            GUILayout.BeginArea(Inset(r, 22f));
            GUILayout.Label("Create a game", header);
            GUILayout.Space(8f);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Name", body, GUILayout.Width(70f));
            roomName = GUILayout.TextField(roomName, 32, field, GUILayout.Height(30f));
            GUILayout.EndHorizontal();
            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Map type", body, GUILayout.Width(70f));
            foreach (var t in MapTypes.All)
                if (GUILayout.Toggle(newMapType == t, MapTypes.Name(t), button, GUILayout.Width(96f), GUILayout.Height(30f))) newMapType = t;
            GUILayout.EndHorizontal();
            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Map size", body, GUILayout.Width(70f));
            foreach (int size in OnlineService.MapSizes)
                if (GUILayout.Toggle(newMapSize == size, size.ToString(), button, GUILayout.Width(64f), GUILayout.Height(30f))) newMapSize = size;
            GUILayout.EndHorizontal();
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("CREATE", bigButton, GUILayout.Height(44f)) || enterDown) { Online.CreateRoom(roomName, newMapSize, newMapType); creating = false; }
            if (GUILayout.Button("CANCEL", bigButton, GUILayout.Height(44f))) creating = false;
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        // =====================================================================
        // Chat
        // =====================================================================

        void ChatPanel(Rect r, List<OnlineService.ChatLine> lines, ref Vector2 scroll, ref int lastCount, bool inRoom)
        {
            Panel(r);
            var input = new Rect(r.x + 8f, r.yMax - 40f, r.width - 16f, 32f);
            var view = new Rect(r.x + 8f, r.y + 8f, r.width - 16f, input.y - r.y - 14f);
            float nameW = 150f, lineH = 22f;
            var heights = new List<float>();
            float total = 0f;
            float textW = view.width - 18f - nameW - 10f;
            foreach (var line in lines)
            {
                float h = Mathf.Max(lineH, chatText.CalcHeight(new GUIContent(line.Text), textW));
                heights.Add(h);
                total += h + 2f;
            }
            var content = new Rect(0f, 0f, view.width - 18f, Mathf.Max(view.height, total));
            if (lines.Count != lastCount) { scroll.y = content.height; lastCount = lines.Count; } // follow new lines
            scroll = GUI.BeginScrollView(view, scroll, content);
            float y = Mathf.Max(0f, view.height - total); // newest at the bottom, like a console
            for (int i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                var nameStyle = line.System ? chatSystem : line.Mine ? chatMine : chatName;
                GUI.Label(new Rect(4f, y, nameW, lineH), line.Name, nameStyle);
                GUI.Label(new Rect(nameW + 10f, y, textW, heights[i]), line.Text, line.System ? chatSystem : chatText);
                y += heights[i] + 2f;
            }
            GUI.EndScrollView();

            string controlName = inRoom ? "roomchat" : "lobbychat";
            bool focused = GUI.GetNameOfFocusedControl() == controlName;
            bool send = focused && enterDown && !creating;
            if (send) Event.current.Use(); // keep the text field from also handling this Enter
            var sendRect = new Rect(input.xMax - 90f, input.y, 90f, input.height);
            input.width -= 98f;
            GUI.SetNextControlName(controlName);
            chatField = GUI.TextField(input, chatField, 140, field);
            if (chatField.Length == 0 && !focused)
                GUI.Label(new Rect(input.x + 8f, input.y + 6f, input.width, 22f), "Type a message and press Enter...", dim);
            GUI.enabled = !creating && chatField.Trim().Length > 0;
            if (GUI.Button(sendRect, "SEND", button)) send = true;
            GUI.enabled = true;
            if (send && chatField.Trim().Length > 0)
            {
                Online.Say(chatField, inRoom);
                chatField = "";
                GUI.FocusControl(controlName); // stay in the box for the next line
            }
        }

        // =====================================================================
        // Game room
        // =====================================================================

        void RoomScreen()
        {
            var room = Online.Room;
            if (room == null) return;
            float W = Screen.width, H = Screen.height;
            bool host = Online.IsRoomHost;
            bool starting = Online.State == OnlineService.Phase.Starting;
            var roster = OnlineService.RosterOf(room);
            bool full = roster.Count >= 2;
            bool allReady = room.Players.TrueForAll(p => p.Id == room.HostId || OnlineService.IsReady(p));

            // Banner: name, players, status.
            var banner = new Rect(M, M, W - 2f * M, 92f);
            Panel(banner);
            GUI.Label(new Rect(banner.x + 22f, banner.y + 10f, banner.width * 0.6f, 36f), room.Name, title);
            GUI.Label(new Rect(banner.x + 22f, banner.y + 52f, 600f, 26f), room.Players.Count + (room.Players.Count == 1 ? " person" : " people") +
                      (roster.Count > room.Players.Count ? " + " + (roster.Count - room.Players.Count) + " bots" : "") + "  ·  " + roster.Describe(), body);
            string status = starting ? "<color=#8fe07a>Launching...</color>"
                          : !full ? "<color=#ff6a5a>Waiting for another player (or add a bot).</color>"
                          : !roster.IsPlayable ? "<color=#ff6a5a>Everyone is on one team.</color>"
                          : !allReady ? "<color=#ff6a5a>Everyone must be ready.</color>"
                          : host ? "<color=#8fe07a>Ready to launch!</color>" : "<color=#8fe07a>Waiting for the host to launch.</color>";
            var right = new GUIStyle(body) { alignment = TextAnchor.MiddleRight };
            GUI.Label(new Rect(banner.x + banner.width * 0.4f, banner.y + 50f, banner.width * 0.6f - 22f, 30f), status, right);

            // Map panel on the right; players and chat on the left; buttons along the bottom.
            float panelW = Mathf.Clamp(W * 0.26f, 300f, 460f);
            var mapPanel = new Rect(W - M - panelW, banner.yMax + M, panelW, H - banner.yMax - 3f * M - 64f);
            float leftW = mapPanel.x - 2f * M;
            var table = new Rect(M, banner.yMax + M, leftW, Mathf.Clamp(H * 0.5f, 300f, 470f));
            var chat = new Rect(M, table.yMax + M, leftW, mapPanel.yMax - table.yMax - M);
            float by = H - M - 60f;

            PlayersTable(table, room, roster, host, starting);
            ChatPanel(chat, Online.RoomChat, ref scrollRoomChat, ref lastRoomChatCount, true);
            MapPanel(mapPanel, room, host && !starting);

            if (GUI.Button(new Rect(M, by, 240f, 60f), host ? "CLOSE GAME" : "BACK", bigButton) && !starting) Online.LeaveRoom();
            bool meReady = false;
            foreach (var p in room.Players) if (p.Id == Online.MyId) meReady = OnlineService.IsReady(p);
            GUI.enabled = !starting;
            if (GUI.Button(new Rect(M + 260f, by, 240f, 60f), meReady ? "NOT READY" : "READY", bigButton)) Online.SetReady(!meReady);
            GUI.enabled = host && Online.CanStart && !starting;
            if (GUI.Button(new Rect(M + 520f, by, 300f, 60f), "LAUNCH GAME", bigButton)) Online.StartMatch();
            GUI.enabled = true;
            if (!host) GUI.Label(new Rect(M + 840f, by + 18f, 400f, 26f), "The host launches the game.", dim);
            if (Online.Message.Length > 0) GUI.Label(new Rect(M + 840f, by + 18f, W - M - 840f - panelW, 26f), "<color=#ff8a70>" + Online.Message + "</color>", small);
        }

        void PlayersTable(Rect r, Lobby room, MatchRoster roster, bool host, bool starting)
        {
            Panel(r);
            float[] cols = { 0.05f, 0.33f, 0.16f, 0.26f, 0.2f };
            var head = new Rect(r.x + 6f, r.y + 6f, r.width - 12f, 34f);
            HeaderRow(head, new[] { "", "NAME", "STATUS", "TEAM", "" }, cols);
            float y = head.yMax + 4f;
            float w = r.width - 12f;
            bool edit = host && !starting;
            for (int i = 0; i < roster.Count; i++)
            {
                var slot = roster.Slots[i];
                var row = new Rect(r.x + 6f, y, w, 30f);
                float x = row.x;
                Fill(new Rect(x + 6f, row.y + 6f, 18f, 18f), Visuals.PlayerColor(i));
                x += w * cols[0];
                bool me = slot.Id == Online.MyId;
                var p = slot.Bot ? null : room.Players.Find(q => q.Id == slot.Id);
                string name = slot.Name + (me ? "  <color=#7f8fa0>(you)</color>" : "") + (slot.Id == room.HostId ? "  <color=#7f8fa0>host</color>" : "");
                GUI.Label(new Rect(x + 4f, row.y + 3f, w * cols[1] - 4f, 26f), name, cell);
                x += w * cols[1];
                string status = slot.Bot ? "<color=#9fb0c0>Computer</color>" : slot.Id == room.HostId ? "" :
                                p != null && OnlineService.IsReady(p) ? "<color=#8fe07a>Ready</color>" : "<color=#d0a060>Not ready</color>";
                GUI.Label(new Rect(x + 4f, row.y + 3f, w * cols[2] - 4f, 26f), status, cell);
                x += w * cols[2];
                if (roster.FreeForAll) GUI.Label(new Rect(x + 4f, row.y + 3f, w * cols[3] - 4f, 26f), "<color=#7f8fa0>Free for all</color>", cell);
                else
                {
                    int index = i;
                    GUI.enabled = edit;
                    if (GUI.Button(new Rect(x + 2f, row.y + 1f, 28f, 28f), "<", button)) Online.EditRoster(ro => ro.CycleTeam(index, -1));
                    GUI.enabled = true;
                    GUI.Label(new Rect(x + 32f, row.y + 3f, w * cols[3] - 64f, 26f), "Team " + (slot.Team + 1), new GUIStyle(cell) { alignment = TextAnchor.UpperCenter });
                    GUI.enabled = edit;
                    if (GUI.Button(new Rect(x + w * cols[3] - 30f, row.y + 1f, 28f, 28f), ">", button)) Online.EditRoster(ro => ro.CycleTeam(index, 1));
                    GUI.enabled = true;
                }
                x += w * cols[3];
                if (edit && !me)
                {
                    int index = i;
                    var bounds = new Rect(x + 4f, row.y + 1f, w * cols[4] - 8f, 28f);
                    if (slot.Bot) { if (roster.Count > 2 && GUI.Button(bounds, "Remove", button)) Online.EditRoster(ro => ro.Remove(index)); }
                    else if (GUI.Button(bounds, "Kick", button)) Online.Kick(slot.Id);
                }
                y += 32f;
            }
            for (int i = roster.Count; i < MatchRoster.LobbyMax; i++)
            {
                GUI.Label(new Rect(r.x + 12f + w * cols[0], y + 3f, w, 26f), "<color=#5f6f80>Open slot</color>", cell);
                y += 32f;
            }

            if (!edit) return;
            y = Mathf.Min(y + 6f, r.yMax - 44f);
            float bx = r.x + 12f;
            GUI.enabled = roster.CanAddBot;
            if (GUI.Button(new Rect(bx, y, 140f, 34f), "+ Add bot", button)) Online.EditRoster(ro => ro.AddBot());
            GUI.enabled = true;
            bx += 156f;
            GUI.Label(new Rect(bx, y + 6f, 70f, 26f), "Teams", body);
            bx += 70f;
            if (GUI.Toggle(new Rect(bx, y, 130f, 34f), roster.FreeForAll, "Free for all", button) && !roster.FreeForAll)
                Online.EditRoster(ro => ro.SetTeamCount(ro.Count));
            bx += 136f;
            for (int t = 2; t <= Mathf.Min(4, roster.Count - 1); t++)
            {
                bool on = !roster.FreeForAll && roster.TeamCount == t;
                int teams = t;
                if (GUI.Toggle(new Rect(bx, y, 64f, 34f), on, t.ToString(), button) && !on) Online.EditRoster(ro => ro.SetTeamCount(teams));
                bx += 70f;
            }
        }

        // Map preview, cached by (seed, size, type).
        Texture2D preview;
        int previewSeed = -1, previewSize = -1;
        MapType previewType;
        int previewPlayers = 2;

        void MapPanel(Rect r, Lobby room, bool canEdit)
        {
            Panel(r);
            var head = new Rect(r.x + 6f, r.y + 6f, r.width - 12f, 34f);
            HeaderRow(head, new[] { "MAP" }, new[] { 1f });
            int size = OnlineService.MapOf(room), seed = OnlineService.SeedOf(room);
            var type = OnlineService.MapTypeOf(room);
            var roster = OnlineService.RosterOf(room);
            int players = Mathf.Max(2, roster.Count);
            if (players > 2)
            {
                size = Mathf.Max(size, MapGrid.MinSizeFor(players, type)); // what the match will actually use
            }

            float side = Mathf.Min(r.width - 40f, r.height - 262f);
            var box = new Rect(r.x + (r.width - side) / 2f, head.yMax + 14f, side, side);
            Fill(new Rect(box.x - 2f, box.y - 2f, box.width + 4f, box.height + 4f), Steel);
            var tex = Preview(seed, size, type, players);
            if (tex != null) GUI.DrawTexture(box, tex);

            float y = box.yMax + 14f;
            // Map type: < name > (changing it rolls a new map of that type)
            int ti = System.Array.IndexOf(MapTypes.All, type);
            GUI.Label(new Rect(r.x + 16f, y + 4f, 110f, 26f), "Map type", body);
            GUI.enabled = canEdit;
            if (GUI.Button(new Rect(r.x + 130f, y, 40f, 32f), "<", button))
                Online.SetMap(size, true, (int)MapTypes.All[(ti + MapTypes.All.Length - 1) % MapTypes.All.Length]);
            GUI.enabled = true;
            GUI.Label(new Rect(r.x + 174f, y + 4f, r.width - 240f, 26f), MapTypes.Name(type), new GUIStyle(body) { alignment = TextAnchor.UpperCenter });
            GUI.enabled = canEdit;
            if (GUI.Button(new Rect(r.xMax - 56f, y, 40f, 32f), ">", button))
                Online.SetMap(size, true, (int)MapTypes.All[(ti + 1) % MapTypes.All.Length]);
            GUI.enabled = true;
            y += 42f;
            // Map size: < value >
            int index = System.Array.IndexOf(OnlineService.MapSizes, size);
            GUI.Label(new Rect(r.x + 16f, y + 4f, 110f, 26f), "Map size", body);
            GUI.enabled = canEdit && index > 0;
            if (GUI.Button(new Rect(r.x + 130f, y, 40f, 32f), "<", button)) Online.SetMap(OnlineService.MapSizes[index - 1], false);
            GUI.enabled = true;
            GUI.Label(new Rect(r.x + 174f, y + 4f, r.width - 240f, 26f), size + " x " + size, new GUIStyle(body) { alignment = TextAnchor.UpperCenter });
            GUI.enabled = canEdit && index >= 0 && index < OnlineService.MapSizes.Length - 1;
            if (GUI.Button(new Rect(r.xMax - 56f, y, 40f, 32f), ">", button)) Online.SetMap(OnlineService.MapSizes[index + 1], false);
            GUI.enabled = true;
            y += 42f;
            GUI.Label(new Rect(r.x + 16f, y + 4f, 110f, 26f), "Map", body);
            GUI.enabled = canEdit;
            if (GUI.Button(new Rect(r.x + 130f, y, r.width - 146f, 32f), "New random map", button)) Online.SetMap(size, true);
            GUI.enabled = true;
            y += 42f;
            GUI.Label(new Rect(r.x + 16f, y, r.width - 32f, 24f), players + " players  ·  " + roster.Describe(), body);
            y += 26f;
            GUI.Label(new Rect(r.x + 16f, y, r.width - 32f, 40f), (canEdit ? "You're the host: you choose the map, bots and teams." : "The host chooses the map, bots and teams.") +
                      (players > 2 ? " Bigger maps are used as players are added." : ""), dim);
        }

        /// <summary>A small top-down picture of the map both players will get: ruins, wrecks, gas, sulfur and the two bases.</summary>
        Texture2D Preview(int seed, int size, MapType type, int players = 2)
        {
            if (data == null) return null;
            if (preview != null && seed == previewSeed && size == previewSize && type == previewType && players == previewPlayers) return preview;
            previewSeed = seed;
            previewSize = size;
            previewType = type;
            previewPlayers = players;
            var deposit = data.Source("gas_deposit");
            var sulfur = data.Sources.Find(x => x.Key == "sulfur_site");
            var rad = data.Sources.Find(x => x.Key == "radioactive_site");
            var map = MapGrid.Generate(seed, size, size, data.Start.FieldWrecks, data.Start.ExpansionDeposits, deposit.Width,
                                       sulfur != null ? data.Start.BaseSulfurSites : 0, sulfur != null ? data.Start.ExpansionSulfurSites : 0, sulfur != null ? sulfur.Width : 3, type,
                                       rad != null ? data.Start.BaseRadioactiveSites : 0, rad != null ? data.Start.ExpansionRadioactiveSites : 0, rad != null ? rad.Width : 3,
                                       players);
            if (preview == null || preview.width != size)
            {
                if (preview != null) Destroy(preview);
                preview = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            }
            var px = new Color32[size * size];
            Color32 ground = new Color(0.42f, 0.37f, 0.29f), ruin = new Color(0.2f, 0.19f, 0.18f);
            Color32 wreck = new Color(0.8f, 0.5f, 0.25f), gas = new Color(0.04f, 0.04f, 0.04f), sulfurC = new Color(0.95f, 0.78f, 0.2f);
            for (int i = 0; i < px.Length; i++) px[i] = ground;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int e = map.ElevationAt(x, y);
                    if (e > 0) px[y * size + x] = Color.Lerp(new Color(0.3f, 0.22f, 0.15f), new Color(0.62f, 0.52f, 0.4f), (e - 1) / (float)(MapGrid.MaxElevation - 1));
                    else if (map.FloorAt(x, y) > 0) px[y * size + x] = Color.Lerp(px[y * size + x], new Color(0.72f, 0.62f, 0.48f), Mathf.Clamp01(map.FloorAt(x, y) / 10f));
                }
            foreach (var ru in map.Ruins)
            {
                Color32 c = ru.Kind == RuinKind.Building ? ruin : ru.Kind == RuinKind.Wreck ? wreck : ru.Kind == RuinKind.GasDeposit ? gas : ru.Kind == RuinKind.RadioactiveSite ? new Color32(190, 255, 50, 255) : sulfurC;
                for (int x = ru.X; x < ru.X + ru.W; x++)
                    for (int y = ru.Y; y < ru.Y + ru.H; y++)
                        if (map.InBounds(x, y)) px[y * size + x] = c;
            }
            for (int p = 0; p < map.StartPositions.Count; p++)
            {
                map.WorldToTile(map.StartPositions[p], out int sx, out int sy);
                Color32 team = Visuals.PlayerColor(p);
                int dot = size >= 160 ? 4 : 3;
                for (int x = sx - dot; x <= sx + dot; x++)
                    for (int y = sy - dot; y <= sy + dot; y++)
                        if (map.InBounds(x, y)) px[y * size + x] = team;
            }
            preview.SetPixels32(px);
            preview.Apply(false);
            return preview;
        }

        // =====================================================================
        // Drawing helpers and styles (one place to restyle later)
        // =====================================================================

        static readonly Color PanelFill = new Color(0.02f, 0.025f, 0.035f, 0.96f);
        static readonly Color Steel = new Color(0.36f, 0.44f, 0.53f);
        static readonly Color SteelDark = new Color(0.18f, 0.23f, 0.29f);
        static readonly Color HeaderFill = new Color(0.23f, 0.3f, 0.37f);
        static readonly Color RowSelected = new Color(0.5f, 0.62f, 0.72f);
        static readonly Color RowHover = new Color(0.16f, 0.2f, 0.25f);

        GUIStyle title, header, body, small, dim, cell, cellSelected, headerCell, button, bigButton, field;
        GUIStyle chatName, chatMine, chatSystem, chatText;

        static void Fill(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        /// <summary>A dark panel with a two-tone steel frame.</summary>
        static void Panel(Rect r)
        {
            Fill(new Rect(r.x - 4f, r.y - 4f, r.width + 8f, r.height + 8f), SteelDark);
            Fill(new Rect(r.x - 2f, r.y - 2f, r.width + 4f, r.height + 4f), Steel);
            Fill(r, PanelFill);
        }

        void HeaderRow(Rect r, string[] names, float[] cols)
        {
            Fill(r, HeaderFill);
            Fill(new Rect(r.x, r.yMax - 2f, r.width, 2f), Steel);
            float x = r.x;
            for (int i = 0; i < names.Length; i++)
            {
                float w = r.width * cols[i];
                GUI.Label(new Rect(x + 10f, r.y, w - 10f, r.height), names[i], headerCell);
                if (i > 0) Fill(new Rect(x - 1f, r.y + 4f, 2f, r.height - 8f), Steel);
                x += w;
            }
        }

        static void Cells(Rect r, string[] values, float[] cols, GUIStyle style)
        {
            float x = r.x;
            for (int i = 0; i < values.Length; i++)
            {
                float w = r.width * cols[i];
                if (values[i].Length > 0) GUI.Label(new Rect(x + 10f, r.y, w - 10f, r.height), values[i], style);
                x += w;
            }
        }

        static bool EnterPressed() =>
            Event.current.type == EventType.KeyDown && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter);

        static Rect Centered(float w, float h) => new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);
        static Rect Inset(Rect r, float pad) => new Rect(r.x + pad, r.y + pad, r.width - 2f * pad, r.height - 2f * pad);

        static Texture2D Tex(Color top, Color bottom)
        {
            var t = new Texture2D(1, 8) { wrapMode = TextureWrapMode.Clamp };
            for (int i = 0; i < 8; i++) t.SetPixel(0, i, Color.Lerp(bottom, top, i / 7f));
            t.Apply();
            return t;
        }

        void MakeStyles()
        {
            if (title != null) return;
            var text = new Color(0.85f, 0.9f, 0.95f);
            body = new GUIStyle(GUI.skin.label) { fontSize = 16, richText = true, wordWrap = true };
            body.normal.textColor = text;
            small = new GUIStyle(body) { fontSize = 13 };
            small.normal.textColor = new Color(0.62f, 0.68f, 0.75f);
            dim = new GUIStyle(small) { wordWrap = false };
            dim.normal.textColor = new Color(0.45f, 0.52f, 0.6f);
            header = new GUIStyle(body) { fontSize = 20, fontStyle = FontStyle.Bold, wordWrap = false };
            header.normal.textColor = new Color(0.95f, 0.97f, 1f);
            title = new GUIStyle(header) { fontSize = 28 };
            cell = new GUIStyle(body) { wordWrap = false, clipping = TextClipping.Clip, alignment = TextAnchor.MiddleLeft };
            cellSelected = new GUIStyle(cell);
            cellSelected.normal.textColor = new Color(0.02f, 0.03f, 0.05f);
            headerCell = new GUIStyle(cell) { fontSize = 17, fontStyle = FontStyle.Bold };
            headerCell.normal.textColor = new Color(0.72f, 0.82f, 0.9f);

            button = new GUIStyle(GUI.skin.button) { fontSize = 15, richText = true };
            button.normal.background = Tex(new Color(0.4f, 0.48f, 0.57f), new Color(0.22f, 0.28f, 0.35f));
            button.hover.background = Tex(new Color(0.5f, 0.6f, 0.7f), new Color(0.28f, 0.35f, 0.43f));
            button.active.background = Tex(new Color(0.2f, 0.26f, 0.32f), new Color(0.35f, 0.43f, 0.52f));
            button.onNormal.background = Tex(new Color(0.62f, 0.74f, 0.84f), new Color(0.4f, 0.5f, 0.6f));
            button.onHover.background = button.onNormal.background;
            button.normal.textColor = button.hover.textColor = button.active.textColor = new Color(0.92f, 0.95f, 1f);
            button.onNormal.textColor = button.onHover.textColor = new Color(0.03f, 0.05f, 0.08f);
            button.border = new RectOffset(2, 2, 2, 2);
            bigButton = new GUIStyle(button) { fontSize = 22, fontStyle = FontStyle.Bold };

            field = new GUIStyle(GUI.skin.textField) { fontSize = 16 };
            field.normal.background = field.focused.background = field.hover.background = Tex(new Color(0.06f, 0.08f, 0.1f), new Color(0.04f, 0.05f, 0.07f));
            field.normal.textColor = field.focused.textColor = field.hover.textColor = text;
            field.padding = new RectOffset(8, 8, 6, 6);

            chatText = new GUIStyle(body) { fontSize = 15 };
            chatName = new GUIStyle(chatText) { wordWrap = false, clipping = TextClipping.Clip, fontStyle = FontStyle.Bold };
            chatName.normal.textColor = new Color(0.62f, 0.78f, 0.95f);
            chatMine = new GUIStyle(chatName);
            chatMine.normal.textColor = new Color(0.95f, 0.8f, 0.5f);
            chatSystem = new GUIStyle(chatText);
            chatSystem.normal.textColor = new Color(0.55f, 0.62f, 0.7f);
        }
    }
}

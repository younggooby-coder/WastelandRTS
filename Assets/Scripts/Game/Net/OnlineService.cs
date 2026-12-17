using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Lobbies;
using Unity.Services.Lobbies.Models;
using UnityEngine;
using UnityEngine.SceneManagement;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// Online presence, the general lobby and game rooms, on Unity's Lobby service. Lives across scenes
    /// (menu -> match -> menu). No accounts yet: an anonymous sign-in plus the name the player typed.
    ///
    ///  - General lobby: one shared lobby (fixed id per game version) that everyone online is in. Each player
    ///    carries their name and status (lobby / room / playing); "players online" are those with status lobby.
    ///    Everyone pings their presence every 20 s; players silent for over a minute are hidden, and the lobby's
    ///    host removes them after two.
    ///  - Rooms: one small lobby per game (2 players), tagged with the game version, holding its name, map size
    ///    and state (open / playing). The host keeps it alive with heartbeats, including during the match.
    ///  - Chat: see the Chat section below.
    ///  - Starting: the host opens a Relay room (LockstepSession.HostOnline) and writes its join code into the
    ///    room; the other player's game sees it and joins. Both then load the Sandbox scene, which picks up
    ///    PendingSession and starts the lockstep match once connected.
    /// Lobby calls are rate-limited, so everything is polled on timers and never more than one call at a time.
    /// </summary>
    public class OnlineService : MonoBehaviour
    {
        public static OnlineService Instance { get; private set; }

        /// <summary>The network session the next match should use (picked up by the Sandbox scene).</summary>
        public static LockstepSession PendingSession;

        public enum Phase { Offline, Connecting, Lobby, Room, Starting, Playing }
        public Phase State { get; private set; } = Phase.Offline;

        /// <summary>Last problem, for the menu to show (cleared on the next action).</summary>
        public string Message { get; set; } = "";

        public string PlayerName { get; private set; } = "";
        public string MyId { get; private set; } = "";
        public string VersionTag { get; private set; } = "";

        public Lobby General { get; private set; }
        public Lobby Room { get; private set; }
        public readonly List<Lobby> Rooms = new List<Lobby>();

        /// <summary>People per room (bots fill the other slots, up to MatchRoster.LobbyMax in all).</summary>
        public const int MaxRoomPlayers = MatchRoster.LobbyMax;
        public static readonly int[] MapSizes = { 64, 80, 96, 128 };

        const string KeyKind = "kind", KeyVersion = "ver", KeyState = "state", KeyMap = "map", KeyRelay = "relay", KeySeed = "seed", KeyMapType = "mtype", KeyRoster = "roster";
        const string KeyName = "name", KeyStatus = "status", KeyReady = "ready", KeyPing = "ping";
        const string KindRoom = "wasteland-room";
        const float GeneralRefresh = 2.5f, RoomsRefresh = 3f, RoomRefresh = 1.5f, PresenceEvery = 20f, HeartbeatEvery = 15f;
        static readonly TimeSpan HideAfter = TimeSpan.FromSeconds(60), RemoveAfter = TimeSpan.FromSeconds(120);

        // ---------- Chat ----------
        // Unity's Lobby service has no chat, so each player carries their last few messages in their lobby data
        // ("seq<TAB>text" lines); everyone merges what they see, in order, as they poll. Lines appear within a
        // couple of seconds. (Unity's Vivox service could replace this later for instant chat or voice.)

        public struct ChatLine { public string Name; public string Text; public bool System; public bool Mine; }

        /// <summary>The general lobby's chat, oldest first.</summary>
        public readonly List<ChatLine> LobbyChat = new List<ChatLine>();
        /// <summary>The current game room's chat, oldest first (cleared when you enter a room).</summary>
        public readonly List<ChatLine> RoomChat = new List<ChatLine>();

        const string KeyChat = "chat";
        const int ChatKeep = 5, ChatMaxLength = 140, ChatHistory = 200;
        readonly List<string> myLobbyLines = new List<string>(), myRoomLines = new List<string>();
        int myChatSeq;
        bool chatPendingLobby, chatPendingRoom;
        float chatTimer;
        readonly Dictionary<string, int> seenLobby = new Dictionary<string, int>(), seenRoom = new Dictionary<string, int>();
        readonly HashSet<string> lobbyMembers = new HashSet<string>();
        bool lobbyMembersKnown;

        /// <summary>Sends a chat line to the general lobby, or to the game room when inRoom.</summary>
        public void Say(string text, bool inRoom)
        {
            text = (text ?? "").Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ').Trim();
            if (text.Length == 0) return;
            if (text.Length > ChatMaxLength) text = text.Substring(0, ChatMaxLength);
            if (inRoom && Room == null) return;
            if (!inRoom && General == null) return;
            var mine = inRoom ? myRoomLines : myLobbyLines;
            mine.Add((++myChatSeq) + "\t" + text);
            while (mine.Count > ChatKeep) mine.RemoveAt(0);
            AddChat(inRoom ? RoomChat : LobbyChat, new ChatLine { Name = PlayerName, Text = text, Mine = true });
            (inRoom ? seenRoom : seenLobby)[MyId] = myChatSeq;
            if (inRoom) chatPendingRoom = true; else chatPendingLobby = true;
        }

        static void AddChat(List<ChatLine> list, ChatLine line)
        {
            list.Add(line);
            if (list.Count > ChatHistory) list.RemoveAt(0);
        }

        async void SendChat()
        {
            busy = true;
            bool room = chatPendingRoom && Room != null;
            try
            {
                var lines = room ? myRoomLines : myLobbyLines;
                var lobby = room ? Room : General;
                var update = new UpdatePlayerOptions
                {
                    Data = new Dictionary<string, PlayerDataObject>
                    {
                        { KeyChat, new PlayerDataObject(PlayerDataObject.VisibilityOptions.Public, string.Join("\n", lines.ToArray())) },
                        { KeyPing, new PlayerDataObject(PlayerDataObject.VisibilityOptions.Public, (pingCount++).ToString()) }
                    }
                };
                var result = await LobbyService.Instance.UpdatePlayerAsync(lobby.Id, MyId, update);
                if (room) { Room = result; chatPendingRoom = false; }
                else { General = result; chatPendingLobby = false; }
            }
            catch { chatTimer = 2f; } // e.g. rate limited: try again shortly
            finally { busy = false; }
        }

        /// <summary>Picks up new chat lines (and, for the general lobby, who arrived or left) from a fresh lobby.</summary>
        void ReadChat(Lobby lobby, bool room)
        {
            if (lobby?.Players == null) return;
            var seen = room ? seenRoom : seenLobby;
            var into = room ? RoomChat : LobbyChat;
            var fresh = new List<(int seq, string name, string text)>();
            foreach (var p in lobby.Players)
            {
                if (p.Id == MyId) continue;
                bool known = seen.TryGetValue(p.Id, out int last);
                int newest = last;
                if (p.Data != null && p.Data.TryGetValue(KeyChat, out var chat) && !string.IsNullOrEmpty(chat.Value))
                {
                    foreach (var entry in chat.Value.Split('\n'))
                    {
                        int tab = entry.IndexOf('\t');
                        if (tab <= 0 || !int.TryParse(entry.Substring(0, tab), out int seq)) continue;
                        if (seq > newest) newest = seq;
                        if (known && seq > last) fresh.Add((seq, NameOf(p), entry.Substring(tab + 1)));
                    }
                }
                seen[p.Id] = newest; // someone seen for the first time: their old lines aren't replayed
            }
            fresh.Sort((a, b) => a.seq.CompareTo(b.seq));
            foreach (var f in fresh) AddChat(into, new ChatLine { Name = f.name, Text = f.text });

            if (room) return;
            // Arrivals and departures in the general lobby.
            var now = new HashSet<string>();
            foreach (var p in lobby.Players) now.Add(p.Id);
            if (lobbyMembersKnown)
            {
                foreach (var p in lobby.Players)
                    if (!lobbyMembers.Contains(p.Id) && p.Id != MyId) AddChat(into, new ChatLine { Name = NameOf(p), Text = "entered the lobby.", System = true });
                foreach (var id in lobbyMembers)
                    if (!now.Contains(id) && lastNames.TryGetValue(id, out var gone)) AddChat(into, new ChatLine { Name = gone, Text = "left.", System = true });
            }
            lobbyMembers.Clear();
            foreach (var id in now) lobbyMembers.Add(id);
            lastNames.Clear();
            foreach (var p in lobby.Players) lastNames[p.Id] = NameOf(p);
            lobbyMembersKnown = true;
        }

        readonly Dictionary<string, string> lastNames = new Dictionary<string, string>();

        GameData data;
        bool busy;
        float generalTimer, roomsTimer, roomTimer, presenceTimer, heartbeatTimer;
        int pingCount;
        LockstepSession hostingSession;   // host: waiting for the Relay join code to publish it
        bool relayPublished;

        /// <summary>Makes sure the service exists (it survives scene loads).</summary>
        public static OnlineService Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("Online service");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<OnlineService>();
            return Instance;
        }

        void Awake()
        {
            data = GameDataLoader.Load();
            if (data != null)
                VersionTag = "v" + LockstepSession.ProtocolVersion + "-" + data.Hash.ToString("X16").Substring(0, 8).ToLowerInvariant();
        }

        // ---------- Going online / offline ----------

        public async void GoOnline(string name)
        {
            if (State != Phase.Offline || busy) return;
            PlayerName = name.Trim();
            Message = "";
            State = Phase.Connecting;
            busy = true;
            try
            {
                await RelayLineTransport.SignIn();
                MyId = AuthenticationService.Instance.PlayerId;
                var me = new Player(id: MyId, data: MyPlayerData("lobby"));
                var options = new CreateLobbyOptions { IsPrivate = false, Player = me };
                // One general lobby per game version: its id is fixed, so everyone ends up in the same one.
                General = await LobbyService.Instance.CreateOrJoinLobbyAsync("wastelandgeneral" + VersionTag.Replace("-", ""), "Wasteland general " + VersionTag, 100, options);
                State = Phase.Lobby;
                LobbyChat.Clear();
                seenLobby.Clear();
                lobbyMembersKnown = false;
                AddChat(LobbyChat, new ChatLine { Name = "Server", Text = "Welcome, " + PlayerName + ". " + (General.Players.Count - 1) + " other player(s) online.", System = true });
                ReadChat(General, false);
                generalTimer = roomsTimer = 0f;
                presenceTimer = PresenceEvery;
                heartbeatTimer = 0f;
            }
            catch (Exception e)
            {
                State = Phase.Offline;
                Message = "Couldn't go online: " + Explain(e);
            }
            finally { busy = false; }
        }

        public async void GoOffline()
        {
            var general = General;
            var room = Room;
            General = null;
            Room = null;
            Rooms.Clear();
            State = Phase.Offline;
            try
            {
                if (room != null) await LeaveOrClose(room);
                if (general != null) await LobbyService.Instance.RemovePlayerAsync(general.Id, MyId);
            }
            catch { }
        }

        void OnApplicationQuit()
        {
            // Best effort: tell the services we're gone (the presence timeout catches it otherwise).
            try
            {
                if (Room != null)
                {
                    if (Room.HostId == MyId) LobbyService.Instance.DeleteLobbyAsync(Room.Id);
                    else LobbyService.Instance.RemovePlayerAsync(Room.Id, MyId);
                }
                if (General != null) LobbyService.Instance.RemovePlayerAsync(General.Id, MyId);
            }
            catch { }
        }

        Dictionary<string, PlayerDataObject> MyPlayerData(string status, bool ready = false) => new Dictionary<string, PlayerDataObject>
        {
            { KeyName, new PlayerDataObject(PlayerDataObject.VisibilityOptions.Public, PlayerName) },
            { KeyStatus, new PlayerDataObject(PlayerDataObject.VisibilityOptions.Public, status) },
            { KeyReady, new PlayerDataObject(PlayerDataObject.VisibilityOptions.Public, ready ? "1" : "0") },
            { KeyPing, new PlayerDataObject(PlayerDataObject.VisibilityOptions.Public, (pingCount++).ToString()) }
        };

        async Task SetMyStatus(string status)
        {
            if (General == null) return;
            General = await LobbyService.Instance.UpdatePlayerAsync(General.Id, MyId, new UpdatePlayerOptions { Data = MyPlayerData(status) });
        }

        string MyStatus => State == Phase.Room ? "room" : State == Phase.Starting || State == Phase.Playing ? "playing" : "lobby";

        // ---------- Rooms ----------

        public async void CreateRoom(string roomName, int mapSize, Wasteland.Sim.MapType mapType = Wasteland.Sim.MapType.Ruins)
        {
            if (State != Phase.Lobby || busy) return;
            busy = true;
            Message = "";
            try
            {
                var options = new CreateLobbyOptions
                {
                    IsPrivate = false,
                    Player = new Player(id: MyId, data: MyPlayerData("room")),
                    Data = new Dictionary<string, DataObject>
                    {
                        { KeyKind, new DataObject(DataObject.VisibilityOptions.Public, KindRoom, DataObject.IndexOptions.S1) },
                        { KeyVersion, new DataObject(DataObject.VisibilityOptions.Public, VersionTag, DataObject.IndexOptions.S2) },
                        { KeyState, new DataObject(DataObject.VisibilityOptions.Public, "open", DataObject.IndexOptions.S3) },
                        { KeyMap, new DataObject(DataObject.VisibilityOptions.Public, mapSize.ToString()) },
                        { KeyMapType, new DataObject(DataObject.VisibilityOptions.Public, ((int)mapType).ToString()) },
                        { KeyRelay, new DataObject(DataObject.VisibilityOptions.Member, "") },
                        { KeySeed, new DataObject(DataObject.VisibilityOptions.Public, UnityEngine.Random.Range(1, 1000000).ToString()) },
                        { KeyRoster, new DataObject(DataObject.VisibilityOptions.Public, "T2|h:" + MyId + ":0") }
                    }
                };
                string nameToUse = string.IsNullOrWhiteSpace(roomName) ? PlayerName + "'s game" : roomName.Trim();
                Room = await LobbyService.Instance.CreateLobbyAsync(nameToUse, MaxRoomPlayers, options);
                State = Phase.Room;
                EnterRoomChat();
                roomTimer = 0f;
                heartbeatTimer = 0f;
                await SetMyStatus("room");
            }
            catch (Exception e) { Message = "Couldn't create the game: " + Explain(e); }
            finally { busy = false; }
        }

        public async void JoinRoom(string roomId)
        {
            if (State != Phase.Lobby || busy) return;
            busy = true;
            Message = "";
            try
            {
                Room = await LobbyService.Instance.JoinLobbyByIdAsync(roomId, new JoinLobbyByIdOptions { Player = new Player(id: MyId, data: MyPlayerData("room")) });
                State = Phase.Room;
                EnterRoomChat();
                roomTimer = 0f;
                await SetMyStatus("room");
            }
            catch (Exception e) { Message = "Couldn't join: " + Explain(e); }
            finally { busy = false; }
        }

        /// <summary>Back to the general lobby: the host closes the room, anyone else just leaves it.</summary>
        public async void LeaveRoom()
        {
            if (Room == null || busy) return;
            busy = true;
            var room = Room;
            Room = null;
            State = Phase.Lobby;
            try
            {
                await LeaveOrClose(room);
                await SetMyStatus("lobby");
            }
            catch (Exception e) { Message = Explain(e); }
            finally { busy = false; }
        }

        void EnterRoomChat()
        {
            RoomChat.Clear();
            seenRoom.Clear();
            myRoomLines.Clear();
            chatPendingRoom = false;
            ReadChat(Room, true);
            AddChat(RoomChat, new ChatLine { Name = "Server", Text = PlayerName + " entered \"" + Room.Name + "\".", System = true });
        }

        async Task LeaveOrClose(Lobby room)
        {
            if (room.HostId == MyId) await LobbyService.Instance.DeleteLobbyAsync(room.Id);
            else await LobbyService.Instance.RemovePlayerAsync(room.Id, MyId);
        }

        public bool IsRoomHost => Room != null && Room.HostId == MyId;

        public async void SetReady(bool ready)
        {
            if (Room == null || busy) return;
            busy = true;
            try { Room = await LobbyService.Instance.UpdatePlayerAsync(Room.Id, MyId, new UpdatePlayerOptions { Data = MyPlayerData("room", ready) }); }
            catch (Exception e) { Message = Explain(e); }
            finally { busy = false; }
        }

        /// <summary>Host: change the map size, the map type (mapType >= 0) and/or roll a new map (seed). Both players see the new preview.</summary>
        public async void SetMap(int size, bool newSeed, int mapType = -1)
        {
            if (!IsRoomHost || busy) return;
            busy = true;
            try
            {
                var d = new Dictionary<string, DataObject> { { KeyMap, new DataObject(DataObject.VisibilityOptions.Public, size.ToString()) } };
                if (mapType >= 0) d[KeyMapType] = new DataObject(DataObject.VisibilityOptions.Public, mapType.ToString());
                if (newSeed) d[KeySeed] = new DataObject(DataObject.VisibilityOptions.Public, UnityEngine.Random.Range(1, 1000000).ToString());
                Room = await LobbyService.Instance.UpdateLobbyAsync(Room.Id, new UpdateLobbyOptions { Data = d });
            }
            catch (Exception e) { Message = Explain(e); }
            finally { busy = false; }
        }

        public async void Kick(string playerId)
        {
            if (!IsRoomHost || busy || playerId == MyId) return;
            busy = true;
            try
            {
                await LobbyService.Instance.RemovePlayerAsync(Room.Id, playerId);
                Room = await LobbyService.Instance.GetLobbyAsync(Room.Id);
            }
            catch (Exception e) { Message = Explain(e); }
            finally { busy = false; }
        }

        public static bool IsReady(Player p) => p.Data != null && p.Data.TryGetValue(KeyReady, out var r) && r.Value == "1";
        public static string NameOf(Player p) => p.Data != null && p.Data.TryGetValue(KeyName, out var n) && !string.IsNullOrEmpty(n.Value) ? n.Value : "Player";
        public static string StatusOf(Player p) => p.Data != null && p.Data.TryGetValue(KeyStatus, out var s) ? s.Value : "";
        public static string Get(Lobby l, string key) => l?.Data != null && l.Data.TryGetValue(key, out var d) ? d.Value : "";
        public static int MapOf(Lobby l) => int.TryParse(Get(l, KeyMap), out int m) ? m : 80;
        public static bool IsPlaying(Lobby l) => Get(l, KeyState) == "playing";
        public static int SeedOf(Lobby l) => int.TryParse(Get(l, KeySeed), out int s) && s > 0 ? s : 1;
        public static Wasteland.Sim.MapType MapTypeOf(Lobby l) =>
            Wasteland.Sim.MapTypes.Parse(int.TryParse(Get(l, KeyMapType), out int t) ? t : 0);

        public bool CanStart
        {
            get
            {
                if (!IsRoomHost || busy || Room == null) return false;
                var roster = RosterOf(Room);
                return roster.Count >= 2 && roster.IsPlayable && Room.Players.TrueForAll(p => p.Id == MyId || IsReady(p));
            }
        }

        // ---------- Roster: who plays, bots and teams ----------
        // Kept in the room's data as "T<teams>|h:<lobby id>:<team>|b:<bot name>:<team>|..." in player order. The host
        // edits it; when people join or leave, the host's next refresh fits them in (dropping bots if the room is full).

        /// <summary>The room's line-up: people (with their lobby ids and names) and bots, each on a team.</summary>
        public static MatchRoster RosterOf(Lobby room)
        {
            var roster = new MatchRoster();
            if (room == null) return roster;
            string text = Get(room, KeyRoster);
            var parts = text.Length > 0 ? text.Split('|') : new string[0];
            int teams = 2;
            foreach (var part in parts)
            {
                if (part.StartsWith("T")) { int.TryParse(part.Substring(1), out teams); continue; }
                var f = part.Split(':');
                if (f.Length < 3) continue;
                int.TryParse(f[2], out int team);
                if (f[0] == "h")
                {
                    var player = room.Players.Find(x => x.Id == f[1]);
                    if (player == null) continue; // left; the host's next refresh tidies up
                    roster.Slots.Add(new MatchRoster.Slot { Id = f[1], Name = NameOf(player), Team = team });
                }
                else roster.Slots.Add(new MatchRoster.Slot { Bot = true, Name = f[1], Team = team });
            }
            // People not in the roster yet (just joined): at the end, on the next team round.
            foreach (var p in room.Players)
                if (!roster.Slots.Exists(x => x.Id == p.Id))
                    roster.Slots.Add(new MatchRoster.Slot { Id = p.Id, Name = NameOf(p), Team = roster.Slots.Count % Math.Max(2, teams) });
            // The host plays first (player 0).
            int hostAt = roster.Slots.FindIndex(x => x.Id == room.HostId);
            if (hostAt > 0) { var h = roster.Slots[hostAt]; roster.Slots.RemoveAt(hostAt); roster.Slots.Insert(0, h); }
            while (roster.Slots.Count > MatchRoster.LobbyMax)
            {
                int bot = roster.Slots.FindLastIndex(x => x.Bot);
                if (bot < 0) break;
                roster.Slots.RemoveAt(bot);
            }
            roster.TeamCount = Math.Max(2, Math.Min(teams, Math.Max(2, roster.Count)));
            foreach (var slot in roster.Slots) if (slot.Team >= roster.TeamCount) slot.Team %= roster.TeamCount;
            return roster;
        }

        static string Encode(MatchRoster roster)
        {
            var sb = new System.Text.StringBuilder("T" + roster.TeamCount);
            foreach (var slot in roster.Slots)
                sb.Append('|').Append(slot.Bot ? "b:" + slot.Name.Replace(":", "").Replace("|", "") : "h:" + slot.Id).Append(':').Append(slot.Team);
            return sb.ToString();
        }

        /// <summary>Host: change the line-up (add or remove a bot, move someone to another team, set the number of teams).</summary>
        public async void EditRoster(Action<MatchRoster> edit)
        {
            if (!IsRoomHost || busy) return;
            var roster = RosterOf(Room);
            edit(roster);
            await SaveRoster(roster);
        }

        async Task SaveRoster(MatchRoster roster)
        {
            busy = true;
            try
            {
                Room = await LobbyService.Instance.UpdateLobbyAsync(Room.Id, new UpdateLobbyOptions
                {
                    Data = new Dictionary<string, DataObject> { { KeyRoster, new DataObject(DataObject.VisibilityOptions.Public, Encode(roster)) } }
                });
            }
            catch (Exception e) { Message = Explain(e); }
            finally { busy = false; }
        }

        /// <summary>Host: open the Relay room, then (in Update) publish its join code to the room and load the match.</summary>
        public async void StartMatch()
        {
            if (!CanStart) return;
            busy = true;
            Message = "";
            try
            {
                int seed = SeedOf(Room); // the map both players have been looking at
                Room = await LobbyService.Instance.UpdateLobbyAsync(Room.Id, new UpdateLobbyOptions
                {
                    IsLocked = true,
                    Data = new Dictionary<string, DataObject>
                    {
                        { KeyState, new DataObject(DataObject.VisibilityOptions.Public, "playing", DataObject.IndexOptions.S3) }
                    }
                });
                var roster = RosterOf(Room);
                hostingSession = new LockstepSession(data.Hash) { MapType = MapTypeOf(Room) };
                hostingSession.HostOnline(seed, MapOf(Room), roster);
                relayPublished = false;
                State = Phase.Starting;
                await SetMyStatus("playing");
            }
            catch (Exception e) { Message = "Couldn't start: " + Explain(e); }
            finally { busy = false; }
        }

        async void PublishRelayCode(string code)
        {
            busy = true;
            try
            {
                Room = await LobbyService.Instance.UpdateLobbyAsync(Room.Id, new UpdateLobbyOptions
                {
                    Data = new Dictionary<string, DataObject> { { KeyRelay, new DataObject(DataObject.VisibilityOptions.Member, code) } }
                });
                relayPublished = true;
                LaunchMatch(hostingSession);
            }
            catch (Exception e) { Message = "Couldn't start: " + Explain(e); relayPublished = false; }
            finally { busy = false; }
        }

        void LaunchMatch(LockstepSession session)
        {
            PendingSession = session;
            hostingSession = null;
            State = Phase.Playing;
            SceneManager.LoadScene("Sandbox");
        }

        /// <summary>Called when a network match ends (or is left): back to the general lobby, in the menu scene.</summary>
        public void ReturnFromMatch()
        {
            PendingSession = null;
            hostingSession = null;
            var room = Room;
            Room = null;
            if (General != null)
            {
                State = Phase.Lobby;
                if (room != null) CloseAfterMatch(room);
            }
            else State = Phase.Offline;
            SceneManager.LoadScene("MainMenu");
        }

        async void CloseAfterMatch(Lobby room)
        {
            busy = true;
            try
            {
                await LeaveOrClose(room);
                await SetMyStatus("lobby");
            }
            catch { }
            finally { busy = false; }
        }

        // ---------- Polling ----------

        void Update()
        {
            if (State == Phase.Offline || State == Phase.Connecting) return;
            float dt = Time.unscaledDeltaTime;
            generalTimer -= dt; roomsTimer -= dt; roomTimer -= dt; presenceTimer -= dt; heartbeatTimer -= dt;

            if (State == Phase.Starting && hostingSession != null && !relayPublished && !busy)
            {
                if (hostingSession.JoinCode != null) PublishRelayCode(hostingSession.JoinCode);
                else if (hostingSession.State == LockstepSession.Phase.Ended) { Message = hostingSession.Status; hostingSession = null; State = Phase.Room; }
                return;
            }
            if (busy) return;

            chatTimer -= dt;
            if ((chatPendingLobby || chatPendingRoom) && chatTimer <= 0f) { chatTimer = 1f; SendChat(); return; }
            if (heartbeatTimer <= 0f) { heartbeatTimer = HeartbeatEvery; Heartbeats(); return; }
            if (presenceTimer <= 0f) { presenceTimer = PresenceEvery; Presence(); return; }
            if (State == Phase.Room && roomTimer <= 0f) { roomTimer = RoomRefresh; RefreshRoom(); return; }
            if (State == Phase.Playing) return; // in a match: just heartbeats and presence
            if (generalTimer <= 0f) { generalTimer = GeneralRefresh; RefreshGeneral(); return; }
            if (State == Phase.Lobby && roomsTimer <= 0f) { roomsTimer = RoomsRefresh; RefreshRooms(); }
        }

        async void Heartbeats()
        {
            busy = true;
            try
            {
                if (General != null && General.HostId == MyId) await LobbyService.Instance.SendHeartbeatPingAsync(General.Id);
                if (Room != null && Room.HostId == MyId) await LobbyService.Instance.SendHeartbeatPingAsync(Room.Id);
            }
            catch { }
            finally { busy = false; }
        }

        async void Presence()
        {
            busy = true;
            bool rejoin = false;
            try { await SetMyStatus(MyStatus); }
            catch (LobbyServiceException e) when (e.Reason == LobbyExceptionReason.LobbyNotFound || e.Reason == LobbyExceptionReason.PlayerNotFound)
            {
                rejoin = State == Phase.Lobby; // dropped from the general lobby (timed out): rejoin quietly
            }
            catch { }
            finally { busy = false; }
            if (rejoin)
            {
                General = null;
                State = Phase.Offline;
                GoOnline(PlayerName);
            }
        }

        async void RefreshGeneral()
        {
            if (General == null) return;
            busy = true;
            try
            {
                General = await LobbyService.Instance.GetLobbyAsync(General.Id);
                ReadChat(General, false);
                // The general lobby's host tidies up players whose game stopped pinging (crashed, lost connection).
                if (General.HostId == MyId)
                {
                    DateTime newest = NewestUpdate(General);
                    foreach (var p in General.Players)
                        if (p.Id != MyId && newest - p.LastUpdated > RemoveAfter)
                        {
                            await LobbyService.Instance.RemovePlayerAsync(General.Id, p.Id);
                            break; // one per refresh, to stay well inside the rate limits
                        }
                }
            }
            catch { }
            finally { busy = false; }
        }

        async void RefreshRooms()
        {
            busy = true;
            try
            {
                var result = await LobbyService.Instance.QueryLobbiesAsync(new QueryLobbiesOptions
                {
                    Count = 50,
                    Filters = new List<QueryFilter>
                    {
                        new QueryFilter(QueryFilter.FieldOptions.S1, KindRoom, QueryFilter.OpOptions.EQ),
                        new QueryFilter(QueryFilter.FieldOptions.S2, VersionTag, QueryFilter.OpOptions.EQ)
                    },
                    Order = new List<QueryOrder> { new QueryOrder(false, QueryOrder.FieldOptions.Created) }
                });
                Rooms.Clear();
                if (result?.Results != null) Rooms.AddRange(result.Results);
            }
            catch { }
            finally { busy = false; }
        }

        async void RefreshRoom()
        {
            if (Room == null) return;
            busy = true;
            try
            {
                Room = await LobbyService.Instance.GetLobbyAsync(Room.Id);
                ReadChat(Room, true);
                if (IsRoomHost && !IsPlaying(Room))
                {
                    var roster = RosterOf(Room);
                    string text = Encode(roster);
                    if (text != Get(Room, KeyRoster)) await SaveRoster(roster);
                }
                if (!Room.Players.Exists(p => p.Id == MyId))
                {
                    Room = null;
                    State = Phase.Lobby;
                    Message = "You were removed from the game.";
                    await SetMyStatus("lobby");
                }
                else if (!IsRoomHost && IsPlaying(Room) && Get(Room, KeyRelay).Length > 0)
                {
                    // The host started: join its Relay room and go to the match.
                    var session = new LockstepSession(data.Hash);
                    session.JoinOnline(Get(Room, KeyRelay), MyId);
                    await SetMyStatus("playing");
                    LaunchMatch(session);
                }
            }
            catch (LobbyServiceException e) when (e.Reason == LobbyExceptionReason.LobbyNotFound)
            {
                Room = null;
                State = Phase.Lobby;
                Message = "The host closed the game.";
                try { await SetMyStatus("lobby"); } catch { }
            }
            catch { }
            finally { busy = false; }
        }

        // ---------- What the menu shows ----------

        /// <summary>Everyone in the general lobby who isn't in a game, and has pinged recently.</summary>
        public List<Player> PlayersOnline()
        {
            var list = new List<Player>();
            if (General?.Players == null) return list;
            DateTime newest = NewestUpdate(General);
            foreach (var p in General.Players)
                if (StatusOf(p) == "lobby" && (p.Id == MyId || newest - p.LastUpdated <= HideAfter)) list.Add(p);
            return list;
        }

        /// <summary>The latest activity in the lobby: a clock-skew-free stand-in for "now" on the server.</summary>
        static DateTime NewestUpdate(Lobby l)
        {
            DateTime newest = DateTime.MinValue;
            foreach (var p in l.Players) if (p.LastUpdated > newest) newest = p.LastUpdated;
            return newest;
        }

        public static string Explain(Exception e)
        {
            if (e is LobbyServiceException le)
            {
                switch (le.Reason)
                {
                    case LobbyExceptionReason.LobbyFull: return "that game is full.";
                    case LobbyExceptionReason.LobbyNotFound: return "that game no longer exists.";
                    case LobbyExceptionReason.LobbyLocked: return "that game has already started.";
                    case LobbyExceptionReason.RateLimited: return "too many requests - try again in a moment.";
                }
            }
            return RelayLineTransport.Explain(e);
        }
    }
}

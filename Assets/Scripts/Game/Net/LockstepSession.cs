using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// The network half of lockstep multiplayer, for 2 or more players (lobbies offer up to 8; the protocol has no
    /// fixed limit). No Unity code, so the editor's loopback self-test can run several of these in one process.
    ///
    /// Star layout: every client connects to the host, and the host passes each player's messages on to everyone
    /// else (so it works through Unity Relay or one open port, with no client-to-client links). Only commands
    /// cross the wire; every machine runs the same deterministic simulation. Bots run on every machine identically
    /// and send nothing. Protocol (one text line per message; each link keeps its order):
    ///   HELLO version dataHash [id]       first thing, both ways: refuse a different game version or game data.
    ///                                     A client sends its lobby id (or "-") so the host knows which slot it is.
    ///   NAME p name                       host -> clients: player p's display name (sent before START)
    ///   START seed mapSize mapType you n teams bots
    ///                                     host -> client: the match; you = your player number; teams = n numbers
    ///                                     joined by commas; bots = n 0/1 flags joined by commas
    ///   CMD serializedCommand             a command for a future tick (carries its player)
    ///   END p tick                        "player p has sent all its commands for this tick" (in order per player)
    ///   HASH p tick stateHash             a checkpoint fingerprint (clients send theirs to the host; the host
    ///                                     sends its own to everyone, so every client is compared with the host)
    ///   CHAT p T|A name<TAB>text          chat; the host passes it on
    ///   GONE p reason                     host -> clients: player p left; nobody waits for them any more
    ///   PING ms / PONG ms                 round trip to the host, for the HUD
    ///   BYE reason                        leaving
    /// A tick may only be simulated once every player still in the match has sent END for it (NetMatch's rule).
    /// If the host leaves, the match ends for everyone. Networking runs on background threads; everything
    /// received is queued and handled in Poll(), on the caller's thread.
    /// </summary>
    public sealed class LockstepSession : IDisposable
    {
        public const int ProtocolVersion = 2;
        public const int DefaultPort = 7777;

        public enum Phase { Idle, Listening, Connecting, Handshaking, Ready, Running, Ended }

        public Phase State { get; private set; } = Phase.Idle;
        public bool IsHost { get; private set; }

        /// <summary>This machine's player number (the host is always player 0).</summary>
        public int LocalPlayer { get; private set; }

        /// <summary>The players in the match, their teams and which are bots (the host's roster; clients get it in START).</summary>
        public MatchRoster Roster { get; private set; }
        public int PlayerCount => Roster != null ? Roster.Count : 2;

        /// <summary>For two-player code: the other player.</summary>
        public int RemotePlayer => LocalPlayer == 0 ? 1 : 0;

        /// <summary>What's happening, in words, for the HUD.</summary>
        public string Status { get; private set; } = "Not connected.";

        /// <summary>Set when the session ended badly (refused, dropped, protocol error).</summary>
        public string Error { get; private set; }

        /// <summary>The match the host chose (valid once State is Ready).</summary>
        public int Seed { get; private set; }
        public int MapSize { get; private set; }
        /// <summary>Which map generator to use. The host sets it before hosting; a client gets it in START.</summary>
        public MapType MapType { get; set; }

        /// <summary>The earliest END among the other players still in the match: everyone has sent all their commands
        /// through this tick (int.MaxValue when nobody else is left to wait for).</summary>
        public int PeerClosedThrough
        {
            get
            {
                int min = int.MaxValue;
                for (int p = 0; p < closedThrough.Length; p++)
                    if (p != LocalPlayer && human[p] && !gone[p] && closedThrough[p] < min) min = closedThrough[p];
                return min;
            }
        }

        /// <summary>Players who left during the match (their units stay, idle).</summary>
        public bool HasLeft(int player) => player >= 0 && player < gone.Length && gone[player];

        /// <summary>Host: players who dropped out of the running match, not yet resigned on their behalf (NetMatch does that).</summary>
        public readonly Queue<int> LeftPlayers = new Queue<int>();

        /// <summary>Players who left, not yet announced in chat (ChatHUD takes them).</summary>
        public readonly Queue<string> Notices = new Queue<string>();

        public float PingMs { get; private set; }

        /// <summary>The port actually being listened on (Host with port 0 picks a free one; used by the self-test).</summary>
        public int ListeningPort { get; private set; }

        /// <summary>The Relay join code to give the other players (internet play, host side), or null.</summary>
        public string JoinCode { get; private set; }

        /// <summary>True when the connection goes through Unity Relay (internet) rather than direct TCP (LAN).</summary>
        public bool ViaRelay { get; private set; }

        /// <summary>Host: how many clients have connected and said hello, and how many it's waiting for.</summary>
        public int ClientsJoined => linkPlayer.Count;
        public int ClientsExpected { get; private set; }

        readonly ulong dataHash;
        readonly ConcurrentQueue<KeyValuePair<int, string>> inbox = new ConcurrentQueue<KeyValuePair<int, string>>();
        readonly List<SimCommand> peerCommands = new List<SimCommand>();
        readonly List<HashReport> peerHashes = new List<HashReport>();
        ILockstepTransport transport;
        readonly Dictionary<int, int> linkPlayer = new Dictionary<int, int>(); // host: connection -> player
        readonly HashSet<int> helloSentTo = new HashSet<int>();
        bool clientHelloReceived;
        int[] closedThrough = new int[2];
        bool[] gone = new bool[2], human = { true, true };
        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        long lastPing;
        string myId = "-";

        public LockstepSession(ulong dataHash) { this.dataHash = dataHash; }

        /// <summary>Transports report "__CONNECTED", each received line, and "__CLOSED reason" through this.</summary>
        void Push(int connection, string line) => inbox.Enqueue(new KeyValuePair<int, string>(connection, line));

        void SetRoster(MatchRoster roster)
        {
            Roster = roster;
            int n = roster.Count;
            closedThrough = new int[n];
            gone = new bool[n];
            human = new bool[n];
            for (int p = 0; p < n; p++) { closedThrough[p] = -1; human[p] = !roster.Slots[p].Bot; }
            ClientsExpected = 0;
            for (int p = 1; p < n; p++) if (human[p]) ClientsExpected++;
        }

        /// <summary>A plain one-against-one roster (LAN games from the debug panel, the self-test).</summary>
        static MatchRoster Duel()
        {
            var r = new MatchRoster();
            r.Slots.Add(new MatchRoster.Slot { Name = "Host", Team = 0 });
            r.Slots.Add(new MatchRoster.Slot { Name = "Guest", Team = 1 });
            r.TeamCount = 2;
            return r;
        }

        /// <summary>The match setup every machine builds: map, players, teams, bots, shared vision.</summary>
        public MatchSetup CreateSetup()
        {
            var setup = MatchSetup.Sandbox(Seed, MapSize, MapType);
            (Roster ?? Duel()).ApplyTo(ref setup);
            return setup;
        }

        // ---------- Starting: LAN / direct IP (TCP) ----------

        /// <summary>Waits for the roster's other people to connect on this port (one other player if no roster).
        /// The host picks the match (seed and map size).</summary>
        public void Host(int port, int seed, int mapSize, MatchRoster roster = null)
        {
            IsHost = true;
            LocalPlayer = 0;
            Seed = seed;
            MapSize = mapSize;
            SetRoster(roster ?? Duel());
            State = Phase.Listening;
            Status = "Waiting for players to join on port " + port + "...";
            try
            {
                var tcp = TcpLineTransport.Listen(port, Push);
                transport = tcp;
                ListeningPort = tcp.Port;
            }
            catch (Exception e) { End("Couldn't open port " + port + ": " + e.Message, true); }
        }

        /// <summary>Connects to a host. The match settings arrive from the host once the handshake is done.</summary>
        public void Join(string address, int port, string lobbyId = null)
        {
            IsHost = false;
            myId = string.IsNullOrEmpty(lobbyId) ? "-" : lobbyId;
            State = Phase.Connecting;
            Status = "Connecting to " + address + ":" + port + "...";
            transport = TcpLineTransport.Connect(address, port, Push);
        }

        // ---------- Starting: internet (Unity Relay) ----------

        /// <summary>
        /// Creates a Relay room for the roster's other people and gets a short join code for them. Works through any
        /// router: every machine connects out to Unity's relay server. Needs the project linked to Unity Cloud.
        /// </summary>
        public async void HostOnline(int seed, int mapSize, MatchRoster roster = null)
        {
            IsHost = true;
            LocalPlayer = 0;
            ViaRelay = true;
            Seed = seed;
            MapSize = mapSize;
            SetRoster(roster ?? Duel());
            State = Phase.Connecting;
            Status = "Signing in to Unity's online services...";
            try
            {
                await RelayLineTransport.SignIn();
                if (State == Phase.Ended) return;
                Status = "Creating an online room...";
                var created = await RelayLineTransport.Host(Push, Math.Max(1, ClientsExpected));
                if (State == Phase.Ended) { created.transport.Dispose(); return; }
                transport = created.transport;
                JoinCode = created.joinCode;
                State = Phase.Listening;
                Status = "Online room ready. Join code: " + JoinCode + "  - waiting for players...";
                if (ClientsExpected == 0) TryStart();
            }
            catch (Exception e) { End("Couldn't create an online room: " + RelayLineTransport.Explain(e), true); }
        }

        /// <summary>Joins a host's Relay room by its join code. lobbyId tells the host which player this is.</summary>
        public async void JoinOnline(string joinCode, string lobbyId = null)
        {
            IsHost = false;
            ViaRelay = true;
            myId = string.IsNullOrEmpty(lobbyId) ? "-" : lobbyId;
            State = Phase.Connecting;
            Status = "Signing in to Unity's online services...";
            try
            {
                await RelayLineTransport.SignIn();
                if (State == Phase.Ended) return;
                Status = "Joining room " + joinCode.Trim().ToUpperInvariant() + "...";
                var t = await RelayLineTransport.Join(joinCode.Trim(), Push);
                if (State == Phase.Ended) { t.Dispose(); return; }
                transport = t;
                Status = "Connecting through the relay...";
            }
            catch (Exception e) { End("Couldn't join room " + joinCode.Trim() + ": " + RelayLineTransport.Explain(e), true); }
        }

        // ---------- Main-thread work ----------

        /// <summary>Handles everything received since the last call. Call once per frame (and before stepping).</summary>
        public void Poll()
        {
            transport?.Update();
            while (inbox.TryDequeue(out var item)) Handle(item.Key, item.Value);
            if ((State == Phase.Running || State == Phase.Ready) && clock.ElapsedMilliseconds - lastPing > 1000 && !IsHost)
            {
                lastPing = clock.ElapsedMilliseconds;
                SendTo(0, "PING " + lastPing.ToString(CultureInfo.InvariantCulture));
            }
        }

        int PlayerOn(int link) => IsHost ? (linkPlayer.TryGetValue(link, out int p) ? p : -1) : 0;

        void Handle(int link, string line)
        {
            if (State == Phase.Ended) return;
            int space = line.IndexOf(' ');
            string key = space < 0 ? line : line.Substring(0, space);
            string rest = space < 0 ? "" : line.Substring(space + 1);
            var inv = CultureInfo.InvariantCulture;
            try
            {
                switch (key)
                {
                    case "__CONNECTED":
                        if (helloSentTo.Contains(link)) break;
                        if (State == Phase.Connecting || State == Phase.Listening) State = IsHost ? State : Phase.Handshaking;
                        if (!IsHost) Status = "Connected. Checking versions...";
                        SendTo(link, "HELLO " + ProtocolVersion.ToString(inv) + " " + dataHash.ToString("X16", inv) + (IsHost ? "" : " " + myId));
                        helloSentTo.Add(link);
                        break;
                    case "__CLOSED":
                        LinkLost(link, rest);
                        break;
                    case "HELLO":
                    {
                        var p = rest.Split(' ');
                        int version = int.Parse(p[0], inv);
                        ulong theirData = ulong.Parse(p[1], NumberStyles.HexNumber, inv);
                        if (version != ProtocolVersion) { RefuseLink(link, "A different version of the game (protocol " + version + ", host " + ProtocolVersion + ")."); return; }
                        if (theirData != dataHash) { RefuseLink(link, "Different GameData.txt, so the games would play out differently. Use the same version on every machine."); return; }
                        if (IsHost) Welcome(link, p.Length > 2 ? p[2] : "-");
                        else { clientHelloReceived = true; Status = "Waiting for the host's match settings..."; }
                        break;
                    }
                    case "NAME":
                    {
                        if (IsHost) break;
                        int sp = rest.IndexOf(' ');
                        int pl = int.Parse(rest.Substring(0, sp), inv);
                        pendingNames[pl] = rest.Substring(sp + 1);
                        break;
                    }
                    case "START":
                    {
                        if (IsHost || !clientHelloReceived) { Refuse("Protocol error: unexpected START."); return; }
                        var p = rest.Split(' ');
                        Seed = int.Parse(p[0], inv);
                        MapSize = int.Parse(p[1], inv);
                        MapType = MapTypes.Parse(int.Parse(p[2], inv));
                        LocalPlayer = int.Parse(p[3], inv);
                        int n = int.Parse(p[4], inv);
                        var teams = p[5].Split(',');
                        var bots = p[6].Split(',');
                        var roster = new MatchRoster();
                        int maxTeam = 0;
                        for (int i = 0; i < n; i++)
                        {
                            int team = int.Parse(teams[i], inv);
                            if (team > maxTeam) maxTeam = team;
                            roster.Slots.Add(new MatchRoster.Slot
                            {
                                Team = team, Bot = bots[i] == "1",
                                Name = pendingNames.TryGetValue(i, out var nm) ? nm : "Player " + (i + 1)
                            });
                        }
                        roster.TeamCount = maxTeam + 1;
                        SetRoster(roster);
                        State = Phase.Ready;
                        Status = "Match settings received.";
                        break;
                    }
                    case "CMD":
                    {
                        if (!SimCommand.TryParse(rest, out var command)) { RefuseLink(link, "Protocol error: unreadable command."); return; }
                        if (IsHost)
                        {
                            if (command.Player != PlayerOn(link)) { RefuseLink(link, "Protocol error: a command for the wrong player."); return; }
                            Relay(link, line);
                        }
                        else if (command.Player == LocalPlayer || command.Player < 0 || command.Player >= PlayerCount) { Refuse("Protocol error: a command for the wrong player."); return; }
                        peerCommands.Add(command);
                        break;
                    }
                    case "END":
                    {
                        int pl, tick;
                        if (IsHost) { pl = PlayerOn(link); tick = int.Parse(rest, inv); if (pl < 0) break; Relay(link, "END " + pl.ToString(inv) + " " + rest); }
                        else { var p = rest.Split(' '); pl = int.Parse(p[0], inv); tick = int.Parse(p[1], inv); }
                        if (pl >= 0 && pl < closedThrough.Length && tick > closedThrough[pl]) closedThrough[pl] = tick;
                        break;
                    }
                    case "HASH":
                    {
                        var p = rest.Split(' ');
                        int pl = IsHost ? PlayerOn(link) : int.Parse(p[0], inv);
                        int o = IsHost ? 0 : 1;
                        peerHashes.Add(new HashReport { Player = pl, Tick = int.Parse(p[o], inv), Hash = ulong.Parse(p[o + 1], NumberStyles.HexNumber, inv) });
                        break;
                    }
                    case "CHAT":
                    {
                        // Client -> host: "CHAT T|A name<TAB>text"; host -> clients: "CHAT p T|A name<TAB>text".
                        int pl;
                        string body = rest;
                        if (IsHost) { pl = PlayerOn(link); if (pl < 0) break; Relay(link, "CHAT " + pl.ToString(inv) + " " + rest); }
                        else { int sp = rest.IndexOf(' '); if (sp < 0) break; pl = int.Parse(rest.Substring(0, sp), inv); body = rest.Substring(sp + 1); }
                        if (body.Length < 3) break;
                        int tab = body.IndexOf('\t', 2);
                        if (tab < 0) break;
                        ChatInbox.Enqueue(new ChatMessage { Player = pl, Team = body[0] == 'T', Name = body.Substring(2, tab - 2), Text = body.Substring(tab + 1) });
                        break;
                    }
                    case "GONE":
                    {
                        if (IsHost) break;
                        int sp = rest.IndexOf(' ');
                        int pl = int.Parse(sp < 0 ? rest : rest.Substring(0, sp), inv);
                        MarkGone(pl, sp < 0 ? "" : rest.Substring(sp + 1));
                        break;
                    }
                    case "PING": SendTo(link, "PONG " + rest); break;
                    case "PONG": PingMs = clock.ElapsedMilliseconds - long.Parse(rest, inv); break;
                    case "BYE": LinkLost(link, rest.Length > 0 ? rest : "Left the match."); break;
                }
            }
            catch (Exception e) { RefuseLink(link, "Protocol error (" + key + "): " + e.Message); }
        }

        readonly Dictionary<int, string> pendingNames = new Dictionary<int, string>();

        /// <summary>Host: a client said hello. Give it its slot (by lobby id, else the next free one); start once everyone's in.</summary>
        void Welcome(int link, string id)
        {
            if (State != Phase.Listening && State != Phase.Handshaking) { RefuseLink(link, "The match has already started."); return; }
            int slot = -1;
            if (id != "-")
                for (int p = 1; p < Roster.Count; p++)
                    if (human[p] && Roster.Slots[p].Id == id && !linkPlayer.ContainsValue(p)) { slot = p; break; }
            if (slot < 0)
                for (int p = 1; p < Roster.Count; p++)
                    if (human[p] && !linkPlayer.ContainsValue(p) && (Roster.Slots[p].Id == null || id == "-")) { slot = p; break; }
            if (slot < 0) { RefuseLink(link, "This game is full."); return; }
            linkPlayer[link] = slot;
            Status = "Players connected: " + (linkPlayer.Count + 1) + " of " + (ClientsExpected + 1) + "...";
            TryStart();
        }

        void TryStart()
        {
            if (!IsHost || linkPlayer.Count < ClientsExpected || State == Phase.Ready || State == Phase.Running) return;
            transport?.StopAccepting();
            var inv = CultureInfo.InvariantCulture;
            var teams = new string[Roster.Count];
            var bots = new string[Roster.Count];
            for (int p = 0; p < Roster.Count; p++) { teams[p] = Roster.Slots[p].Team.ToString(inv); bots[p] = Roster.Slots[p].Bot ? "1" : "0"; }
            foreach (var kv in linkPlayer)
            {
                for (int p = 0; p < Roster.Count; p++) SendTo(kv.Key, "NAME " + p.ToString(inv) + " " + Clean(Roster.Slots[p].Name, 24));
                SendTo(kv.Key, "START " + Seed.ToString(inv) + " " + MapSize.ToString(inv) + " " + ((int)MapType).ToString(inv) + " " +
                               kv.Value.ToString(inv) + " " + Roster.Count.ToString(inv) + " " + string.Join(",", teams) + " " + string.Join(",", bots));
            }
            State = Phase.Ready;
            Status = ClientsExpected == 0 ? "Ready." : ClientsExpected == 1 ? "A player joined." : "Everyone joined.";
        }

        /// <summary>Host: sends a line from one client on to every other client.</summary>
        void Relay(int fromLink, string line)
        {
            foreach (var kv in linkPlayer) if (kv.Key != fromLink) SendTo(kv.Key, line);
        }

        void Broadcast(string line)
        {
            if (IsHost) { foreach (var kv in linkPlayer) SendTo(kv.Key, line); }
            else SendTo(0, line);
        }

        void LinkLost(int link, string reason)
        {
            if (!IsHost) { End(reason.Length > 0 ? reason : "Lost the connection to the host.", true); return; }
            if (!linkPlayer.TryGetValue(link, out int p)) { transport?.Drop(link); return; }
            linkPlayer.Remove(link);
            transport?.Drop(link);
            if (State == Phase.Listening || State == Phase.Handshaking) { Status = "A player dropped out before the start."; return; }
            MarkGone(p, reason);
            Broadcast("GONE " + p.ToString(CultureInfo.InvariantCulture) + " " + reason);
            LeftPlayers.Enqueue(p); // NetMatch resigns them for everyone (their units die, their buildings stay)
        }

        void MarkGone(int player, string reason)
        {
            if (player < 0 || player >= gone.Length || gone[player]) return;
            gone[player] = true;
            string name = Roster != null && player < Roster.Count ? Roster.Slots[player].Name : "Player " + (player + 1);
            Notices.Enqueue(name + " left the match.");
        }

        void RefuseLink(int link, string reason)
        {
            if (!IsHost) { Refuse(reason); return; }
            SendTo(link, "BYE " + reason);
            LinkLost(link, reason);
        }

        /// <summary>The match is built on this machine: from now on, ticks are exchanged.</summary>
        public void MarkRunning()
        {
            if (State == Phase.Ready) State = Phase.Running;
            Status = "Playing as player " + (LocalPlayer + 1) + ".";
        }

        // ---------- Lockstep traffic ----------

        public void SendCommand(SimCommand command) => Broadcast("CMD " + command.Serialize());

        /// <summary>A chat line from another player (not part of the game: never touches the simulation).</summary>
        public struct ChatMessage { public int Player; public bool Team; public string Name, Text; }

        /// <summary>Chat lines received and not yet shown (the chat box takes them).</summary>
        public readonly Queue<ChatMessage> ChatInbox = new Queue<ChatMessage>();

        /// <summary>Sends a chat line. Tabs and line breaks are removed (they'd break the line protocol).
        /// Everyone gets team lines too (the host can't know who's reading); receivers drop what isn't theirs.</summary>
        public void SendChat(bool team, string name, string text)
        {
            string body = (team ? "T " : "A ") + Clean(name, 24) + "\t" + Clean(text, 160);
            Broadcast(IsHost ? "CHAT 0 " + body : "CHAT " + body);
        }

        static string Clean(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char c in s) if (c >= ' ' && c != '\u007f') sb.Append(c);
            string r = sb.ToString().Trim();
            return r.Length > max ? r.Substring(0, max) : r;
        }

        int localClosedThrough = -1;

        /// <summary>Tells the other players that every command of ours for ticks up to this one has been sent.</summary>
        public void CloseThrough(int tick)
        {
            var inv = CultureInfo.InvariantCulture;
            while (localClosedThrough < tick)
            {
                localClosedThrough++;
                Broadcast(IsHost ? "END 0 " + localClosedThrough.ToString(inv) : "END " + localClosedThrough.ToString(inv));
            }
        }

        /// <summary>Our checkpoint fingerprint: a client tells the host; the host tells everyone.</summary>
        public void SendHash(int tick, ulong hash)
        {
            var inv = CultureInfo.InvariantCulture;
            string body = tick.ToString(inv) + " " + hash.ToString("X16", inv);
            Broadcast(IsHost ? "HASH 0 " + body : "HASH " + body);
        }

        /// <summary>The other players' commands received since the last call (in arrival order).</summary>
        public List<SimCommand> TakePeerCommands()
        {
            var list = new List<SimCommand>(peerCommands);
            peerCommands.Clear();
            return list;
        }

        public struct HashReport { public int Player, Tick; public ulong Hash; }

        /// <summary>Checkpoint hashes received from others (NetMatch removes the ones it has checked).</summary>
        public List<HashReport> PeerHashes => peerHashes;

        // ---------- Ending ----------

        void SendTo(int link, string line)
        {
            if (transport == null || State == Phase.Ended) return;
            transport.Send(link, line);
        }

        void Refuse(string reason)
        {
            Broadcast("BYE " + reason);
            End(reason, true);
        }

        void End(string reason, bool isError)
        {
            if (State == Phase.Ended) return;
            State = Phase.Ended;
            Status = reason;
            if (isError) Error = reason;
            Close();
        }

        /// <summary>Leaves the match, telling the others (if the host leaves, the match ends for everyone).</summary>
        public void Leave()
        {
            Broadcast(IsHost ? "BYE The host left the match." : "BYE Left the match.");
            End("You left the match.", false);
        }

        void Close()
        {
            var t = transport;
            transport = null;
            try { t?.Dispose(); } catch { }
        }

        public void Dispose()
        {
            if (State != Phase.Ended) Leave();
            Close();
        }

        /// <summary>This machine's IPv4 addresses, to tell the other players where to connect.</summary>
        public static List<string> LocalAddresses()
        {
            var list = new List<string>();
            try
            {
                foreach (var a in Dns.GetHostAddresses(Dns.GetHostName()))
                    if (a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a)) list.Add(a.ToString());
            }
            catch { }
            if (list.Count == 0) list.Add("127.0.0.1");
            return list;
        }
    }
}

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
    /// The network half of two-player lockstep over TCP (LAN or direct IP). No Unity code, so the editor's
    /// loopback self-test can run two of these in one process.
    ///
    /// Only commands cross the wire; both machines run the same deterministic simulation. Protocol (one text line
    /// per message, in order, TCP keeps the order):
    ///   HELLO version dataHash            both, first thing: refuse a different game version or game data
    ///   START seed mapSize                host -> client: the match to build (host is player 0, client player 1)
    ///   CMD serializedCommand             a command for a future tick
    ///   END tick                          "I've sent all my commands for this tick" (always in order)
    ///   HASH tick stateHash               the sender's state fingerprint at a checkpoint tick
    ///   PING ms / PONG ms                 round trip, for the HUD
    ///   BYE reason                        leaving
    /// A tick may only be simulated once the other player's END for it has arrived (NetMatch does that part).
    /// Networking runs on background threads; everything they receive is queued and handled in Poll(), on the
    /// caller's thread, so the simulation is only ever touched from one thread.
    /// </summary>
    public sealed class LockstepSession : IDisposable
    {
        public const int ProtocolVersion = 1;
        public const int DefaultPort = 7777;

        public enum Phase { Idle, Listening, Connecting, Handshaking, Ready, Running, Ended }

        public Phase State { get; private set; } = Phase.Idle;
        public bool IsHost { get; private set; }
        public int LocalPlayer => IsHost ? 0 : 1;
        public int RemotePlayer => IsHost ? 1 : 0;

        /// <summary>What's happening, in words, for the HUD.</summary>
        public string Status { get; private set; } = "Not connected.";

        /// <summary>Set when the session ended badly (refused, dropped, protocol error).</summary>
        public string Error { get; private set; }

        /// <summary>The match the host chose (valid once State is Ready).</summary>
        public int Seed { get; private set; }
        public int MapSize { get; private set; }
        /// <summary>Which map generator to use. The host sets it before hosting; a client gets it in START.</summary>
        public MapType MapType { get; set; }

        /// <summary>The other player's END: they've sent all their commands up to and including this tick.</summary>
        public int PeerClosedThrough { get; private set; } = -1;
        public float PingMs { get; private set; }

        /// <summary>The port actually being listened on (Host with port 0 picks a free one; used by the self-test).</summary>
        public int ListeningPort { get; private set; }

        /// <summary>The Relay join code to give the other player (internet play, host side), or null.</summary>
        public string JoinCode { get; private set; }

        /// <summary>True when the connection goes through Unity Relay (internet) rather than direct TCP (LAN).</summary>
        public bool ViaRelay { get; private set; }

        readonly ulong dataHash;
        readonly ConcurrentQueue<string> inbox = new ConcurrentQueue<string>();
        readonly List<SimCommand> peerCommands = new List<SimCommand>();
        readonly Dictionary<int, ulong> peerHashes = new Dictionary<int, ulong>();
        ILockstepTransport transport;
        bool helloReceived, helloSent;
        int localClosedThrough = -1;
        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        long lastPing;

        public LockstepSession(ulong dataHash) { this.dataHash = dataHash; }

        /// <summary>Transports report "__CONNECTED", each received line, and "__CLOSED reason" through this.</summary>
        void Push(string line) => inbox.Enqueue(line);

        // ---------- Starting: LAN / direct IP (TCP) ----------

        /// <summary>Waits for one player to connect on this port. The host picks the match (seed and map size).</summary>
        public void Host(int port, int seed, int mapSize)
        {
            IsHost = true;
            Seed = seed;
            MapSize = mapSize;
            State = Phase.Listening;
            Status = "Waiting for a player to join on port " + port + "...";
            try
            {
                var tcp = TcpLineTransport.Listen(port, Push);
                transport = tcp;
                ListeningPort = tcp.Port;
            }
            catch (Exception e) { End("Couldn't open port " + port + ": " + e.Message, true); }
        }

        /// <summary>Connects to a host. The match settings arrive from the host once the handshake is done.</summary>
        public void Join(string address, int port)
        {
            IsHost = false;
            State = Phase.Connecting;
            Status = "Connecting to " + address + ":" + port + "...";
            transport = TcpLineTransport.Connect(address, port, Push);
        }

        // ---------- Starting: internet (Unity Relay) ----------

        /// <summary>
        /// Creates a Relay room for one other player and gets a short join code for them. Works through any router:
        /// both machines connect out to Unity's relay server. Needs the project linked to Unity Cloud.
        /// </summary>
        public async void HostOnline(int seed, int mapSize)
        {
            IsHost = true;
            ViaRelay = true;
            Seed = seed;
            MapSize = mapSize;
            State = Phase.Connecting;
            Status = "Signing in to Unity's online services...";
            try
            {
                await RelayLineTransport.SignIn();
                if (State == Phase.Ended) return;
                Status = "Creating an online room...";
                var created = await RelayLineTransport.Host(Push);
                if (State == Phase.Ended) { created.transport.Dispose(); return; }
                transport = created.transport;
                JoinCode = created.joinCode;
                State = Phase.Listening;
                Status = "Online room ready. Join code: " + JoinCode + "  - waiting for your friend...";
            }
            catch (Exception e) { End("Couldn't create an online room: " + RelayLineTransport.Explain(e), true); }
        }

        /// <summary>Joins a friend's Relay room by its join code.</summary>
        public async void JoinOnline(string joinCode)
        {
            IsHost = false;
            ViaRelay = true;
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
            while (inbox.TryDequeue(out var line)) Handle(line);
            if ((State == Phase.Running || State == Phase.Ready) && clock.ElapsedMilliseconds - lastPing > 1000)
            {
                lastPing = clock.ElapsedMilliseconds;
                Send("PING " + lastPing.ToString(CultureInfo.InvariantCulture));
            }
        }

        void Handle(string line)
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
                        if (helloSent) break;
                        State = Phase.Handshaking;
                        Status = "Connected. Checking versions...";
                        Send("HELLO " + ProtocolVersion.ToString(inv) + " " + dataHash.ToString("X16", inv));
                        helloSent = true;
                        TryFinishHandshake();
                        break;
                    case "__CLOSED":
                        End(rest, true);
                        break;
                    case "HELLO":
                    {
                        var p = rest.Split(' ');
                        int version = int.Parse(p[0], inv);
                        ulong theirData = ulong.Parse(p[1], NumberStyles.HexNumber, inv);
                        if (version != ProtocolVersion) { Refuse("The other player runs a different version of the game (protocol " + version + ", ours " + ProtocolVersion + ")."); return; }
                        if (theirData != dataHash) { Refuse("The other player's GameData.txt is different from ours, so the games would play out differently. Use the same version on both machines."); return; }
                        helloReceived = true;
                        TryFinishHandshake();
                        break;
                    }
                    case "START":
                    {
                        if (IsHost) { Refuse("Protocol error: the client sent START."); return; }
                        var p = rest.Split(' ');
                        Seed = int.Parse(p[0], inv);
                        MapSize = int.Parse(p[1], inv);
                        MapType = p.Length > 2 ? MapTypes.Parse(int.Parse(p[2], inv)) : MapType.Ruins;
                        State = Phase.Ready;
                        Status = "Match settings received.";
                        break;
                    }
                    case "CMD":
                        if (!SimCommand.TryParse(rest, out var command)) { Refuse("Protocol error: unreadable command."); return; }
                        if (command.Player != RemotePlayer) { Refuse("Protocol error: a command for the wrong player."); return; }
                        peerCommands.Add(command);
                        break;
                    case "END":
                    {
                        int tick = int.Parse(rest, inv);
                        if (tick > PeerClosedThrough) PeerClosedThrough = tick;
                        break;
                    }
                    case "HASH":
                    {
                        var p = rest.Split(' ');
                        peerHashes[int.Parse(p[0], inv)] = ulong.Parse(p[1], NumberStyles.HexNumber, inv);
                        break;
                    }
                    case "CHAT":
                    {
                        // "CHAT T|A name<TAB>text": T = team channel, A = all. Unreadable lines are just dropped.
                        if (rest.Length < 3) break;
                        int tab = rest.IndexOf('\t', 2);
                        if (tab < 0) break;
                        ChatInbox.Enqueue(new ChatMessage
                        {
                            Player = RemotePlayer, Team = rest[0] == 'T',
                            Name = rest.Substring(2, tab - 2), Text = rest.Substring(tab + 1)
                        });
                        break;
                    }
                    case "PING": Send("PONG " + rest); break;
                    case "PONG": PingMs = clock.ElapsedMilliseconds - long.Parse(rest, inv); break;
                    case "BYE": End(rest.Length > 0 ? rest : "The other player left.", true); break;
                }
            }
            catch (Exception e) { Refuse("Protocol error (" + key + "): " + e.Message); }
        }

        void TryFinishHandshake()
        {
            if (!helloSent || !helloReceived) return;
            if (IsHost)
            {
                Send("START " + Seed.ToString(CultureInfo.InvariantCulture) + " " + MapSize.ToString(CultureInfo.InvariantCulture) + " " +
                     ((int)MapType).ToString(CultureInfo.InvariantCulture));
                State = Phase.Ready;
                Status = "A player joined.";
            }
            else Status = "Waiting for the host's match settings...";
        }

        /// <summary>The match is built on this machine: from now on, ticks are exchanged.</summary>
        public void MarkRunning()
        {
            if (State == Phase.Ready) State = Phase.Running;
            Status = "Playing as player " + LocalPlayer + ".";
        }

        // ---------- Lockstep traffic ----------

        public void SendCommand(SimCommand command) => Send("CMD " + command.Serialize());

        /// <summary>A chat line from the other player (not part of the game: never touches the simulation).</summary>
        public struct ChatMessage { public int Player; public bool Team; public string Name, Text; }

        /// <summary>Chat lines received and not yet shown (the chat box takes them).</summary>
        public readonly System.Collections.Generic.Queue<ChatMessage> ChatInbox = new System.Collections.Generic.Queue<ChatMessage>();

        /// <summary>Sends a chat line. Tabs and line breaks are removed (they'd break the line protocol).</summary>
        public void SendChat(bool team, string name, string text) =>
            Send("CHAT " + (team ? "T " : "A ") + Clean(name, 24) + "\t" + Clean(text, 160));

        static string Clean(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new System.Text.StringBuilder(s.Length);
            foreach (char c in s) if (c >= ' ' && c != '\u007f') sb.Append(c);
            string r = sb.ToString().Trim();
            return r.Length > max ? r.Substring(0, max) : r;
        }

        /// <summary>Tells the other player that every command of ours for ticks up to this one has been sent.</summary>
        public void CloseThrough(int tick)
        {
            while (localClosedThrough < tick)
            {
                localClosedThrough++;
                Send("END " + localClosedThrough.ToString(CultureInfo.InvariantCulture));
            }
        }

        public void SendHash(int tick, ulong hash) =>
            Send("HASH " + tick.ToString(CultureInfo.InvariantCulture) + " " + hash.ToString("X16", CultureInfo.InvariantCulture));

        /// <summary>The other player's commands received since the last call (in arrival order).</summary>
        public List<SimCommand> TakePeerCommands()
        {
            var list = new List<SimCommand>(peerCommands);
            peerCommands.Clear();
            return list;
        }

        /// <summary>The other player's checkpoint hashes received so far (NetMatch removes the ones it has checked).</summary>
        public Dictionary<int, ulong> PeerHashes => peerHashes;

        // ---------- Ending ----------

        void Send(string line)
        {
            if (transport == null || State == Phase.Ended) return;
            transport.Send(line);
        }

        void Refuse(string reason)
        {
            Send("BYE " + reason);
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

        /// <summary>Leaves the match, telling the other player.</summary>
        public void Leave()
        {
            Send("BYE The other player left the match.");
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

        /// <summary>This machine's IPv4 addresses, to tell the other player where to connect.</summary>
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

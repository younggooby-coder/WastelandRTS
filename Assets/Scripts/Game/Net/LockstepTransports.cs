using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Networking.Transport;
using Unity.Networking.Transport.Relay;
using Unity.Networking.Transport.Utilities;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;

namespace Wasteland
{
    /// <summary>
    /// Carries the lockstep session's text lines, reliably and in order, over one or more connections. A client
    /// has one connection (to the host, number 0); a host has one per client (numbered from 1 as they arrive).
    /// It reports "__CONNECTED", every line received, and "__CLOSED reason" through the push callback, with the
    /// connection they came from.
    /// </summary>
    public interface ILockstepTransport : IDisposable
    {
        void Send(int connection, string line);

        /// <summary>Drops one connection (a host closing on one client).</summary>
        void Drop(int connection);

        /// <summary>Hosts: stop taking new connections (the match has started).</summary>
        void StopAccepting();

        /// <summary>Called every Poll, on the main thread (Relay does its networking here).</summary>
        void Update();
    }

    /// <summary>
    /// LAN / direct IP: TCP, one line per message. A host accepts connections until told to stop; reading and
    /// accepting happen on background threads, and received lines are pushed to the session's queue.
    /// </summary>
    public sealed class TcpLineTransport : ILockstepTransport
    {
        sealed class Link
        {
            public TcpClient Client;
            public StreamWriter Writer;
            public readonly object SendLock = new object();
            public volatile bool Closed;
        }

        readonly Action<int, string> push;
        readonly Dictionary<int, Link> links = new Dictionary<int, Link>();
        readonly object linksLock = new object();
        TcpListener listener;
        volatile bool closed, accepting = true;
        int nextId = 1;

        public int Port { get; private set; }

        TcpLineTransport(Action<int, string> push) { this.push = push; }

        public static TcpLineTransport Listen(int port, Action<int, string> push)
        {
            var t = new TcpLineTransport(push);
            t.listener = new TcpListener(IPAddress.Any, port);
            t.listener.Start();
            t.Port = ((IPEndPoint)t.listener.LocalEndpoint).Port;
            new Thread(() =>
            {
                try
                {
                    while (!t.closed && t.accepting)
                    {
                        var c = t.listener.AcceptTcpClient();
                        if (!t.accepting) { c.Close(); break; }
                        int id;
                        lock (t.linksLock) id = t.nextId++;
                        new Thread(() => t.Attach(id, c)) { IsBackground = true, Name = "Lockstep link " + id }.Start();
                    }
                }
                catch (Exception e) { if (!t.closed && t.accepting) push(0, "__CLOSED Stopped listening: " + e.Message); }
            }) { IsBackground = true, Name = "Lockstep host" }.Start();
            return t;
        }

        public static TcpLineTransport Connect(string address, int port, Action<int, string> push)
        {
            var t = new TcpLineTransport(push) { Port = port, accepting = false };
            new Thread(() =>
            {
                try
                {
                    var c = new TcpClient();
                    c.Connect(address, port);
                    t.Attach(0, c);
                }
                catch (Exception e) { if (!t.closed) push(0, "__CLOSED Couldn't connect: " + e.Message); }
            }) { IsBackground = true, Name = "Lockstep join" }.Start();
            return t;
        }

        /// <summary>Background thread: connected. Announce it, then read lines until the connection closes.</summary>
        void Attach(int id, TcpClient c)
        {
            c.NoDelay = true;
            var stream = c.GetStream();
            var link = new Link { Client = c, Writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" } };
            lock (linksLock) links[id] = link;
            push(id, "__CONNECTED");
            var reader = new StreamReader(stream, new UTF8Encoding(false));
            try
            {
                string line;
                while (!closed && !link.Closed && (line = reader.ReadLine()) != null) push(id, line);
                if (!closed && !link.Closed) push(id, "__CLOSED The other player disconnected.");
            }
            catch (Exception e) { if (!closed && !link.Closed) push(id, "__CLOSED Connection lost: " + e.Message); }
        }

        public void Send(int connection, string line)
        {
            Link link;
            lock (linksLock) links.TryGetValue(connection, out link);
            if (link == null || link.Closed || closed) return;
            try { lock (link.SendLock) link.Writer.WriteLine(line); }
            catch (Exception e) { push(connection, "__CLOSED Connection lost: " + e.Message); }
        }

        public void Drop(int connection)
        {
            Link link;
            lock (linksLock) { links.TryGetValue(connection, out link); links.Remove(connection); }
            if (link == null) return;
            link.Closed = true;
            try { link.Client.Close(); } catch { }
        }

        public void StopAccepting()
        {
            accepting = false;
            try { listener?.Stop(); } catch { }
        }

        public void Update() { }

        public void Dispose()
        {
            closed = true;
            StopAccepting();
            List<Link> all;
            lock (linksLock) { all = new List<Link>(links.Values); links.Clear(); }
            foreach (var l in all) { l.Closed = true; try { l.Client.Close(); } catch { } }
        }
    }

    /// <summary>
    /// Internet play through Unity Relay: both players connect out to Unity's relay server (no port forwarding),
    /// the host shares a short join code. Messages go over Unity Transport on a reliable, ordered pipeline (with
    /// fragmentation for long ones). Lines are batched, several per packet, and sent each Update.
    /// Needs the project linked to a Unity Cloud project (Edit > Project Settings > Services).
    /// </summary>
    public sealed class RelayLineTransport : ILockstepTransport
    {
        // Secure WebSockets on every platform, so browser (WebGL) and desktop players can share a room (a WebSocket
        // client can only reach a relay allocation made for WebSockets).
        const string ConnectionType = "wss";
        const int MaxBatchBytes = 3000;         // fits a FixedString4096Bytes with room to spare

        sealed class Link
        {
            public NetworkConnection Connection;
            public readonly Queue<string> Outbox = new Queue<string>();
        }

        readonly Action<int, string> push;
        readonly bool isHost;
        NetworkDriver driver;
        NetworkPipeline pipeline;
        readonly Dictionary<int, Link> links = new Dictionary<int, Link>();
        readonly List<int> linkIds = new List<int>();
        readonly StringBuilder batch = new StringBuilder();
        bool closed, accepting = true;
        int nextId = 1;

        RelayLineTransport(RelayServerData data, bool host, Action<int, string> push)
        {
            this.push = push;
            isHost = host;
            var settings = new NetworkSettings();
            settings.WithRelayParameters(ref data);
            settings.WithFragmentationStageParameters(payloadCapacity: 16 * 1024);
            settings.WithReliableStageParameters(windowSize: 64);
#if UNITY_WEBGL && !UNITY_EDITOR
            driver = NetworkDriver.Create(settings);                                  // WebSockets are the only option in a browser
#else
            driver = NetworkDriver.Create(new WebSocketNetworkInterface(), settings);  // match the browser players
#endif
            pipeline = driver.CreatePipeline(typeof(FragmentationPipelineStage), typeof(ReliableSequencedPipelineStage));
            if (driver.Bind(NetworkEndpoint.AnyIpv4) != 0) throw new Exception("couldn't bind to the relay");
            if (host)
            {
                if (driver.Listen() != 0) throw new Exception("couldn't listen on the relay");
            }
            else
            {
                links[0] = new Link { Connection = driver.Connect(data.Endpoint) };
                linkIds.Add(0);
                accepting = false;
            }
        }

        /// <summary>Starts Unity Services and signs in anonymously (once per run of the game).</summary>
        public static async Task SignIn()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized) await UnityServices.InitializeAsync();
            if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        /// <summary>Opens a Relay room for up to this many clients.</summary>
        public static async Task<(RelayLineTransport transport, string joinCode)> Host(Action<int, string> push, int maxClients = 1)
        {
            Allocation allocation = await RelayService.Instance.CreateAllocationAsync(Math.Max(1, maxClients));
            string code = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);
            return (new RelayLineTransport(allocation.ToRelayServerData(ConnectionType), true, push), code);
        }

        public static async Task<RelayLineTransport> Join(string joinCode, Action<int, string> push)
        {
            JoinAllocation allocation = await RelayService.Instance.JoinAllocationAsync(joinCode);
            return new RelayLineTransport(allocation.ToRelayServerData(ConnectionType), false, push);
        }

        /// <summary>A readable reason for a failed sign-in or Relay call, with the usual fix.</summary>
        public static string Explain(Exception e)
        {
            string m = e.Message;
            if (m.Contains("project") && (m.Contains("ID") || m.Contains("Id") || m.Contains("linked") || m.Contains("cloud")))
                return m + " - link the project to Unity Cloud: Edit > Project Settings > Services.";
            if (m.ToLowerInvariant().Contains("join code") || m.ToLowerInvariant().Contains("not found"))
                return "that join code wasn't found (codes are case-insensitive and expire once the host leaves).";
            return m;
        }

        public void Send(int connection, string line)
        {
            if (!closed && links.TryGetValue(connection, out var link)) link.Outbox.Enqueue(line);
        }

        public void Drop(int connection)
        {
            if (!links.TryGetValue(connection, out var link)) return;
            Flush(link);
            if (link.Connection.IsCreated) driver.Disconnect(link.Connection);
            links.Remove(connection);
            linkIds.Remove(connection);
        }

        public void StopAccepting() => accepting = false;

        public void Update()
        {
            if (closed || !driver.IsCreated) return;
            driver.ScheduleUpdate().Complete();

            if (isHost)
            {
                NetworkConnection incoming;
                while ((incoming = driver.Accept()) != default)
                {
                    if (!accepting) { driver.Disconnect(incoming); continue; } // the match has started
                    int id = nextId++;
                    links[id] = new Link { Connection = incoming };
                    linkIds.Add(id);
                    push(id, "__CONNECTED");
                }
            }

            for (int i = 0; i < linkIds.Count; i++)
            {
                int id = linkIds[i];
                var link = links[id];
                if (!link.Connection.IsCreated) continue;
                NetworkEvent.Type type;
                bool gone = false;
                while ((type = driver.PopEventForConnection(link.Connection, out DataStreamReader reader)) != NetworkEvent.Type.Empty)
                {
                    if (type == NetworkEvent.Type.Connect) push(id, "__CONNECTED");
                    else if (type == NetworkEvent.Type.Data)
                    {
                        string text = reader.ReadFixedString4096().ToString();
                        foreach (var line in text.Split('\n'))
                            if (line.Length > 0) push(id, line);
                    }
                    else if (type == NetworkEvent.Type.Disconnect)
                    {
                        push(id, "__CLOSED " + (isHost ? "A player disconnected." : "Lost the connection to the host."));
                        gone = true;
                        break;
                    }
                }
                if (gone) { links.Remove(id); linkIds.RemoveAt(i); i--; continue; }
                Flush(link);
            }
        }

        /// <summary>Sends queued lines, several per packet. Anything the driver can't take now waits for the next Update.</summary>
        void Flush(Link link)
        {
            var outbox = link.Outbox;
            while (outbox.Count > 0 && link.Connection.IsCreated)
            {
                batch.Clear();
                int count = 0;
                foreach (var line in outbox)
                {
                    if (count > 0 && batch.Length + line.Length + 1 > MaxBatchBytes) break;
                    if (count > 0) batch.Append('\n');
                    batch.Append(line);
                    count++;
                }
                if (driver.BeginSend(pipeline, link.Connection, out DataStreamWriter writer) != 0) return;
                writer.WriteFixedString4096(new FixedString4096Bytes(batch.ToString()));
                if (writer.HasFailedWrites) { driver.AbortSend(writer); return; }
                if (driver.EndSend(writer) < 0) return; // the driver's queue is full: try again next frame
                for (int i = 0; i < count; i++) outbox.Dequeue();
            }
        }

        public void Dispose()
        {
            if (closed) return;
            closed = true;
            try
            {
                if (driver.IsCreated)
                {
                    foreach (var link in links.Values)
                    {
                        Flush(link);
                        if (link.Connection.IsCreated) driver.Disconnect(link.Connection);
                    }
                    driver.ScheduleUpdate().Complete();
                    driver.Dispose();
                }
            }
            catch { }
        }
    }
}

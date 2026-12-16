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
    /// Carries the lockstep session's text lines between the two players, reliably and in order. It reports
    /// "__CONNECTED", every line received, and "__CLOSED reason" through the push callback.
    /// </summary>
    public interface ILockstepTransport : IDisposable
    {
        void Send(string line);

        /// <summary>Called every Poll, on the main thread (Relay does its networking here).</summary>
        void Update();
    }

    /// <summary>
    /// LAN / direct IP: one TCP connection, one line per message. Reading and accepting happen on background
    /// threads; received lines are pushed to the session's queue.
    /// </summary>
    public sealed class TcpLineTransport : ILockstepTransport
    {
        readonly Action<string> push;
        readonly object sendLock = new object();
        TcpListener listener;
        TcpClient client;
        StreamWriter writer;
        volatile bool closed;

        public int Port { get; private set; }

        TcpLineTransport(Action<string> push) { this.push = push; }

        public static TcpLineTransport Listen(int port, Action<string> push)
        {
            var t = new TcpLineTransport(push);
            t.listener = new TcpListener(IPAddress.Any, port);
            t.listener.Start();
            t.Port = ((IPEndPoint)t.listener.LocalEndpoint).Port;
            new Thread(() =>
            {
                try
                {
                    var c = t.listener.AcceptTcpClient();
                    t.listener.Stop();
                    t.Attach(c);
                }
                catch (Exception e) { if (!t.closed) push("__CLOSED Stopped listening: " + e.Message); }
            }) { IsBackground = true, Name = "Lockstep host" }.Start();
            return t;
        }

        public static TcpLineTransport Connect(string address, int port, Action<string> push)
        {
            var t = new TcpLineTransport(push) { Port = port };
            new Thread(() =>
            {
                try
                {
                    var c = new TcpClient();
                    c.Connect(address, port);
                    t.Attach(c);
                }
                catch (Exception e) { if (!t.closed) push("__CLOSED Couldn't connect: " + e.Message); }
            }) { IsBackground = true, Name = "Lockstep join" }.Start();
            return t;
        }

        /// <summary>Background thread: connected. Announce it, then read lines until the connection closes.</summary>
        void Attach(TcpClient c)
        {
            c.NoDelay = true;
            client = c;
            var stream = c.GetStream();
            writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
            push("__CONNECTED");
            var reader = new StreamReader(stream, new UTF8Encoding(false));
            try
            {
                string line;
                while (!closed && (line = reader.ReadLine()) != null) push(line);
                if (!closed) push("__CLOSED The other player disconnected.");
            }
            catch (Exception e) { if (!closed) push("__CLOSED Connection lost: " + e.Message); }
        }

        public void Send(string line)
        {
            if (writer == null || closed) return;
            try { lock (sendLock) writer.WriteLine(line); }
            catch (Exception e) { push("__CLOSED Connection lost: " + e.Message); }
        }

        public void Update() { }

        public void Dispose()
        {
            closed = true;
            try { listener?.Stop(); } catch { }
            try { client?.Close(); } catch { }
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
        const string ConnectionType = "dtls";   // encrypted UDP
        const int MaxBatchBytes = 3000;         // fits a FixedString4096Bytes with room to spare

        readonly Action<string> push;
        readonly bool isHost;
        NetworkDriver driver;
        NetworkPipeline pipeline;
        NetworkConnection connection;
        readonly Queue<string> outbox = new Queue<string>();
        readonly StringBuilder batch = new StringBuilder();
        bool closed;

        RelayLineTransport(RelayServerData data, bool host, Action<string> push)
        {
            this.push = push;
            isHost = host;
            var settings = new NetworkSettings();
            settings.WithRelayParameters(ref data);
            settings.WithFragmentationStageParameters(payloadCapacity: 16 * 1024);
            settings.WithReliableStageParameters(windowSize: 64);
            driver = NetworkDriver.Create(settings);
            pipeline = driver.CreatePipeline(typeof(FragmentationPipelineStage), typeof(ReliableSequencedPipelineStage));
            if (driver.Bind(NetworkEndpoint.AnyIpv4) != 0) throw new Exception("couldn't bind to the relay");
            if (host)
            {
                if (driver.Listen() != 0) throw new Exception("couldn't listen on the relay");
            }
            else connection = driver.Connect(data.Endpoint);
        }

        /// <summary>Starts Unity Services and signs in anonymously (once per run of the game).</summary>
        public static async Task SignIn()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized) await UnityServices.InitializeAsync();
            if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        public static async Task<(RelayLineTransport transport, string joinCode)> Host(Action<string> push)
        {
            Allocation allocation = await RelayService.Instance.CreateAllocationAsync(1);
            string code = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);
            return (new RelayLineTransport(allocation.ToRelayServerData(ConnectionType), true, push), code);
        }

        public static async Task<RelayLineTransport> Join(string joinCode, Action<string> push)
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

        public void Send(string line)
        {
            if (!closed) outbox.Enqueue(line);
        }

        public void Update()
        {
            if (closed || !driver.IsCreated) return;
            driver.ScheduleUpdate().Complete();

            if (isHost)
            {
                NetworkConnection incoming;
                while ((incoming = driver.Accept()) != default)
                {
                    if (connection.IsCreated) { driver.Disconnect(incoming); continue; } // one opponent only
                    connection = incoming;
                    push("__CONNECTED");
                }
            }
            if (!connection.IsCreated) return;

            NetworkEvent.Type type;
            while ((type = driver.PopEventForConnection(connection, out DataStreamReader reader)) != NetworkEvent.Type.Empty)
            {
                if (type == NetworkEvent.Type.Connect) push("__CONNECTED");
                else if (type == NetworkEvent.Type.Data)
                {
                    string text = reader.ReadFixedString4096().ToString();
                    foreach (var line in text.Split('\n'))
                        if (line.Length > 0) push(line);
                }
                else if (type == NetworkEvent.Type.Disconnect)
                {
                    push("__CLOSED " + (isHost ? "Your friend disconnected." : "Lost the connection to the host."));
                    connection = default;
                    return;
                }
            }
            Flush();
        }

        /// <summary>Sends queued lines, several per packet. Anything the driver can't take now waits for the next Update.</summary>
        void Flush()
        {
            while (outbox.Count > 0)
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
                if (driver.BeginSend(pipeline, connection, out DataStreamWriter writer) != 0) return;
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
                    Flush();
                    if (connection.IsCreated) driver.Disconnect(connection);
                    driver.ScheduleUpdate().Complete();
                    driver.Dispose();
                }
            }
            catch { }
        }
    }
}

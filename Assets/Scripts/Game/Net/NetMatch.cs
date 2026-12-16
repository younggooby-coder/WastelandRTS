using System.Collections.Generic;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// One machine's side of a lockstep match: its copy of the world, the session to the other player, and the
    /// rules for when a tick may run. No Unity code (the loopback self-test runs two of these in one process).
    ///
    /// The rule: local commands are stamped InputDelay ticks ahead and sent straight away. Just before the world
    /// steps tick T, this machine announces it has sent everything for tick T + InputDelay (no later input can be
    /// stamped that early any more). Tick T may only run once the other player has announced the same for T,
    /// which also means all their commands for T have arrived (TCP keeps order). So both machines run every tick
    /// with exactly the same commands. Every checkpoint, both send their state hash; any difference is a desync.
    /// </summary>
    public sealed class NetMatch
    {
        public readonly LockstepSession Session;
        public readonly SimWorld World;
        public readonly int InputDelay;
        public int LocalPlayer => Session.LocalPlayer;

        /// <summary>The first checkpoint tick where the two machines disagreed, or -1.</summary>
        public int DesyncTick { get; private set; } = -1;
        public ulong LocalDesyncHash, RemoteDesyncHash;
        public bool Desynced => DesyncTick >= 0;

        /// <summary>Highest checkpoint confirmed identical on both machines.</summary>
        public int LastVerifiedTick { get; private set; }

        /// <summary>A protocol problem that isn't a desync (e.g. a command arrived too late to use).</summary>
        public string Problem { get; private set; }

        int sequence;

        public NetMatch(LockstepSession session, SimWorld world, int inputDelay)
        {
            Session = session;
            World = world;
            InputDelay = inputDelay;
            Session.MarkRunning();
            // Ticks before the first possible command have nothing in them: close them now.
            Session.CloseThrough(World.Tick + InputDelay - 1);
        }

        public bool Connected => Session.State == LockstepSession.Phase.Running;

        /// <summary>True while the other player hasn't finished a tick we're ready to run.</summary>
        public bool WaitingForPeer => Connected && !Desynced && Session.PeerClosedThrough < World.Tick;

        /// <summary>Schedules one of our commands and sends it to the other player.</summary>
        public void Issue(SimCommand command)
        {
            if (!Connected || Desynced) return;
            command.Player = LocalPlayer;
            command.Tick = World.Tick + InputDelay;
            command.Sequence = sequence++;
            World.Enqueue(command);
            Session.SendCommand(command);
        }

        /// <summary>Takes in whatever has arrived: the other player's commands and hashes.</summary>
        public void Pump()
        {
            Session.Poll();
            foreach (var command in Session.TakePeerCommands())
            {
                // Can't happen if both sides follow the rule; if it does, this machine would play without it.
                if (!World.Enqueue(command)) Problem = "A command for tick " + command.Tick + " arrived after that tick had run.";
            }
            CheckHashes();
        }

        /// <summary>Runs one tick if the other player has finished it. False if it has to wait (or the match is over).</summary>
        public bool TryStep()
        {
            Pump();
            if (!Connected || Desynced || Problem != null) return false;
            if (Session.PeerClosedThrough < World.Tick) return false;

            Session.CloseThrough(World.Tick + InputDelay);
            World.Step();
            if (World.Tick % SimWorld.CheckpointInterval == 0 && World.Checkpoints.TryGetValue(World.Tick, out ulong hash))
                Session.SendHash(World.Tick, hash);
            CheckHashes();
            return true;
        }

        readonly List<int> checkedTicks = new List<int>();

        void CheckHashes()
        {
            if (Desynced) return;
            checkedTicks.Clear();
            foreach (var kv in Session.PeerHashes)
            {
                if (!World.Checkpoints.TryGetValue(kv.Key, out ulong mine)) continue; // we haven't got there yet
                checkedTicks.Add(kv.Key);
                if (mine != kv.Value)
                {
                    if (!Desynced || kv.Key < DesyncTick)
                    {
                        DesyncTick = kv.Key;
                        LocalDesyncHash = mine;
                        RemoteDesyncHash = kv.Value;
                    }
                }
                else if (kv.Key > LastVerifiedTick) LastVerifiedTick = kv.Key;
            }
            foreach (int t in checkedTicks) Session.PeerHashes.Remove(t);
        }
    }
}

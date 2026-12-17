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

        /// <summary>The computer players. Every machine runs the same bots on the same ticks, so their orders are the
        /// same everywhere and never need sending.</summary>
        public readonly List<ScriptedPlayer> Bots = new List<ScriptedPlayer>();

        public NetMatch(LockstepSession session, SimWorld world, int inputDelay)
        {
            Session = session;
            World = world;
            InputDelay = inputDelay;
            foreach (int p in SimDriver.BotPlayers(world.Setup)) Bots.Add(new ScriptedPlayer(world, p, 1000000 + p) { AttackWaves = true });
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
            // Host: anyone who dropped out is resigned for everyone. The command goes out before our END for its tick
            // (one tick past what we've closed), and everything that player sent came through us before they left, so
            // every machine resigns them on the same tick.
            while (Session.IsHost && Session.LeftPlayers.Count > 0)
            {
                int gone = Session.LeftPlayers.Dequeue();
                if (!Connected || World.Resigned[gone]) continue;
                var resign = SimCommand.Resign(gone);
                resign.Tick = World.Tick + InputDelay + 1;
                resign.Sequence = 3000000 + gone; // after anything of theirs on that tick
                World.Enqueue(resign);
                Session.SendCommand(resign);
            }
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
            if (World.Winner < 0) foreach (var bot in Bots) if (!World.Defeated[bot.Player]) bot.Update();
            World.Step();
            if (World.Tick % SimWorld.CheckpointInterval == 0 && World.Checkpoints.TryGetValue(World.Tick, out ulong hash))
                Session.SendHash(World.Tick, hash);
            CheckHashes();
            return true;
        }

        /// <summary>Which player's hash disagreed with ours first (-1 if none).</summary>
        public int DesyncPlayer { get; private set; } = -1;

        void CheckHashes()
        {
            if (Desynced) return;
            var reports = Session.PeerHashes;
            for (int i = 0; i < reports.Count; i++)
            {
                var r = reports[i];
                if (!World.Checkpoints.TryGetValue(r.Tick, out ulong mine)) continue; // we haven't got there yet
                reports.RemoveAt(i--);
                if (mine != r.Hash)
                {
                    if (!Desynced || r.Tick < DesyncTick)
                    {
                        DesyncTick = r.Tick;
                        DesyncPlayer = r.Player;
                        LocalDesyncHash = mine;
                        RemoteDesyncHash = r.Hash;
                    }
                }
                else if (r.Tick > LastVerifiedTick) LastVerifiedTick = r.Tick;
            }
        }
    }
}

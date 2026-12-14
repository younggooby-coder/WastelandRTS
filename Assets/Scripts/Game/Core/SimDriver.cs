using System;
using System.Diagnostics;
using UnityEngine;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// Runs the simulation at its fixed tick rate, however fast Unity is rendering, and is the single door
    /// through which input reaches the simulation (Issue). Rendering reads Alpha to smooth between ticks.
    /// </summary>
    public class SimDriver : MonoBehaviour
    {
        /// <summary>
        /// Commands run this many ticks after they are issued. Online, this hides the network delay;
        /// offline it costs 100 ms of response, which players don't notice at RTS speeds.
        /// </summary>
        public const int InputDelayTicks = 2;
        const int MaxTicksPerFrame = 40;

        public SimWorld World { get; private set; }
        public Replay PlayingReplay { get; private set; }
        public bool IsReplay => PlayingReplay != null;

        public int LocalPlayer = 0;
        public bool Paused;
        public float Speed = 1f;

        /// <summary>0..1: how far rendering is between the previous tick and the current one.</summary>
        public float Alpha { get; private set; }

        /// <summary>Average real time one tick takes to simulate, in milliseconds.</summary>
        public double AverageTickMs { get; private set; }

        /// <summary>Raised whenever a new world replaces the old one (new match or a replay).</summary>
        public event Action<SimWorld> WorldChanged;

        readonly int[] sequence = new int[SimWorld.PlayerCount];
        float accumulator;
        readonly Stopwatch tickWatch = new Stopwatch();

        static float TickSeconds => 1f / SimWorld.TicksPerSecond;

        public void StartMatch(MatchSetup setup)
        {
            PlayingReplay = null;
            SetWorld(new SimWorld(setup));
            GameLog.Write("New match, seed " + setup.Seed + ", map " + setup.MapWidth + "x" + setup.MapHeight);
        }

        public void StartReplay(Replay replay)
        {
            PlayingReplay = replay;
            SetWorld(replay.CreateWorld());
            GameLog.Write("Playing replay: seed " + replay.Setup.Seed + ", " + replay.EndTick + " ticks, " + replay.Commands.Count + " commands");
        }

        void SetWorld(SimWorld world)
        {
            World = world;
            Array.Clear(sequence, 0, sequence.Length);
            accumulator = 0f;
            Alpha = 1f;
            AverageTickMs = 0;
            WorldChanged?.Invoke(world);
        }

        /// <summary>Sends a command into the simulation, scheduled InputDelayTicks ahead. Ignored during a replay.</summary>
        public void Issue(SimCommand command)
        {
            if (World == null || IsReplay || command.UnitIds.Length == 0) return;
            command.Tick = World.Tick + InputDelayTicks;
            command.Sequence = sequence[command.Player]++;
            World.Enqueue(command);
        }

        void Update()
        {
            if (World == null || Paused) return;
            if (IsReplay && World.Tick >= PlayingReplay.EndTick) { Alpha = 1f; return; }

            accumulator += Time.unscaledDeltaTime * Speed;
            int steps = 0;
            while (accumulator >= TickSeconds && steps < MaxTicksPerFrame)
            {
                if (IsReplay && World.Tick >= PlayingReplay.EndTick) { accumulator = 0f; break; }
                StepOnce();
                accumulator -= TickSeconds;
                steps++;
            }
            if (steps == MaxTicksPerFrame) accumulator = 0f; // can't keep up: slow down rather than spiral

            Alpha = Mathf.Clamp01(accumulator / TickSeconds);
        }

        /// <summary>Advances exactly one tick (also used by the HUD's step button while paused).</summary>
        public void StepOnce()
        {
            tickWatch.Restart();
            World.Step();
            double ms = tickWatch.Elapsed.TotalMilliseconds;
            AverageTickMs = AverageTickMs <= 0 ? ms : AverageTickMs * 0.95 + ms * 0.05;

            if (IsReplay && PlayingReplay.Checkpoints.TryGetValue(World.Tick, out var expected) && expected != World.ComputeHash())
            {
                GameLog.Write("REPLAY DESYNC at tick " + World.Tick + " (expected " + expected.ToString("X16") + ", got " +
                              World.ComputeHash().ToString("X16") + ")");
                Paused = true;
            }
        }
    }
}

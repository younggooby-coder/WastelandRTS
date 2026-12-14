# Wasteland RTS

A real-time strategy game set in a nuclear-fallout wasteland. Working title.

Unity 6 (6000.7.0f1), Universal Render Pipeline, Input System. Git with LFS, hosted on GitHub.

## Status: Phase 0, Foundations

The full plan is in the design doc ("Fallout RTS: Work plan to baseline"). Phase 0 delivers:

- A **deterministic simulation** (`Assets/Scripts/Sim`, assembly `Wasteland.Sim`) that knows nothing about Unity.
  It uses fixed-point math (`Fix`, `FixVec2`), seeded random numbers (`DeterministicRandom`), and a fixed 20 Hz tick.
  The assembly is set to *No Engine References*, so Unity code can't leak into the rules.
- **Commands** (`SimCommand`) are the only way input changes the game. Each one is stamped with the tick it runs on,
  two ticks after it was issued, as lockstep multiplayer would do.
- **Replays** (`Replay`): a seed plus commands, with a state hash every second. Replaying a match rebuilds it exactly,
  and the hashes show the first tick where a run goes wrong.
- A **seeded wasteland map** (`MapGrid`): a ruined city in the middle, scattered ruins, wrecks along old streets,
  and two clear start areas.
- A **Unity sandbox** (`Assets/Scripts/Game`): greybox visuals, RTS camera, selection and move orders, and a debug panel.

### Phase 0 gate

> The same commands, run twice, end in the identical state.

Check it with **RTS > Run Determinism Test**. It runs three 10-minute matches with random orders, replays each, and compares every hash.
In play mode, the debug panel's **Verify this match** button does the same for the match you're playing.

## Getting started

1. Open the project in Unity 6000.7.0f1.
2. **RTS > Create Sandbox Scene** (first time only), then press Play.

| Control | Action |
| --- | --- |
| Left-click / drag | Select units (Shift adds) |
| Right-click | Move |
| S | Stop |
| Ctrl+A | Select all your units |
| Tab | Switch which player you control (testing) |
| Arrows / screen edge | Pan |
| Scroll | Zoom |
| Q / E, middle-drag | Rotate |
| Space / Home | Jump to your start area |
| P, `.` | Pause, step one tick |
| + / - | Simulation speed |
| F1 | Hide debug panel |

## Git workflow (same as the MOBA project)

- **RTS > Set Up GitHub Repository**: one-time setup. Creates the repo, turns on LFS, sets the remote, then makes and pushes the first commit.
- **RTS > Save to GitHub**: commit, pull teammates' work, push.
- **RTS > Get Latest from GitHub**: commit local work, then pull.

Large binary files (models, textures, audio, fonts) go through Git LFS (see `.gitattributes`).
Replays and logs stay on your machine.

## Rules for simulation code

1. No `float`, `double`, `UnityEngine.*`, `System.Random` or `DateTime` in `Assets/Scripts/Sim`. Use `Fix`, `FixVec2` and `DeterministicRandom` instead.
2. Never iterate a `Dictionary` or `HashSet` to decide anything. Their order isn't guaranteed. Iterate sorted lists.
3. New state must be added to `SimWorld.ComputeHash()`, or desyncs in it go unnoticed.
4. Views read the simulation, and input sends commands to it. Nothing else touches it.

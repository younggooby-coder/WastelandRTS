# Wasteland RTS

A real-time strategy game set in a nuclear-fallout wasteland. Working title.

Unity 6 (6000.7.0f1), Universal Render Pipeline, Input System. Git with LFS, hosted on GitHub.

## Status: Phase 1, Movement and control

The full plan is in the design doc ("Fallout RTS: Work plan to baseline").

### Phase 0, Foundations (done)

- A **deterministic simulation** (`Assets/Scripts/Sim`, assembly `Wasteland.Sim`) that knows nothing about Unity.
  It uses fixed-point math (`Fix`, `FixVec2`), seeded random numbers (`DeterministicRandom`), and a fixed 20 Hz tick.
  The assembly is set to *No Engine References*, so Unity code can't leak into the rules.
- **Commands** (`SimCommand`) are the only way input changes the game. Each one is stamped with the tick it runs on,
  two ticks after it was issued, as lockstep multiplayer would do.
- **Replays** (`Replay`): a seed plus commands, with a state hash every second.
- A **seeded wasteland map** (`MapGrid`) and a greybox **Unity sandbox** (`Assets/Scripts/Game`).
- Gate check: **RTS > Run Determinism Test**.

### Phase 1, Movement and control

- **Flow-field pathfinding** (`Pathing/FlowField`, `Pathing/Pathfinder`). For each goal tile, one integer search builds
  a distance-to-goal for the whole map, shared by every unit sent there. Steps cost 10 straight and 14 diagonal,
  and diagonal steps can't cut between two blocked corners. Fields are cached per goal tile.
  Clicking on a ruin sends units to the nearest open ground.
- **Steering** (`World/SimWorld.Movement.cs`). Each unit heads straight for its formation spot when the line is clear.
  Otherwise it aims at the farthest flow-field tile it can see, up to 4 ahead.
- **Separation** through a spatial grid (`World/SpatialGrid`). Idle units give way to moving ones. Units meeting head-on
  both sidestep right. Units are pushed back out of ruins and off corners.
- **Arrival**. A group spreads into a loose square around the target. A unit stops at its spot, or when a groupmate
  that already arrived holds it up. A unit stuck for 10 s gives up, and that is counted.
- **Orders**: move, attack-move (holds when an enemy is in range; Phase 3 adds firing), stop, and Shift to queue.
- **Control**: box select, double-click to select a type, control groups, and route lines for selected units.

#### Phase 1 gate

> 200 units cross a ruined city without jamming, at 60 fps.

- **RTS > Run Pathing Gate Test (200 units)**: headless, on three maps. Passes when every unit arrives, none give up,
  the sim averages under 2 ms per tick, and the replay matches.
- In Play mode, the debug panel's **Run: 200 units cross the city** button runs it live and reports the lowest fps.
  The editor runs slower than a build, so test fps in a build if the editor result is borderline.

The movement code was first checked offline with a line-by-line port using the same integer math:
- 200 of 200 arrived on three maps (51 to 57 s)
- the units also got through a wall with a single one-tile gap
- two 100-unit armies swapped corners head-on
- no unit gave up in any of these runs

## Getting started

1. Open the project in Unity 6000.7.0f1.
2. **RTS > Create Sandbox Scene** (first time only), then press Play.

| Control | Action |
| --- | --- |
| Left-click / drag | Select units (Shift adds or removes) |
| Double-click (or Ctrl+click) | Select all your units of that type on screen |
| Right-click | Move |
| A, then left-click | Attack-move (right-click or Esc cancels) |
| Shift + order | Queue it after current orders |
| S | Stop |
| Ctrl+1-9 / Shift+1-9 | Make / add to a control group |
| 1-9 | Select a control group (press twice to jump the camera to it) |
| Ctrl+A | Select all your units |
| Tab | Switch which player you control (testing) |
| Arrows / screen edge | Pan |
| Scroll | Zoom |
| Q / E, middle-drag | Rotate |
| Space / Home | Jump to your start area |
| P, `.` | Pause, step one tick |
| + / - | Simulation speed |
| F1 | Hide debug panel |

If Ctrl+number opens editor windows instead of making a group, click into the Game view first.
Unity's editor shortcuts can take priority over the game while it doesn't have focus.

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

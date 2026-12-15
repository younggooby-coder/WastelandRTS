# Wasteland RTS

A real-time strategy game set in a nuclear-fallout wasteland. Working title.

Unity 6 (6000.7.0f1), Universal Render Pipeline, Input System. Git with LFS, hosted on GitHub.

## Status: Phase 3, Combat and first match

The full plan is in the design doc ("Fallout RTS: Work plan to baseline").

### Map size and base distance

Bases sit 16 tiles in from opposite corners, so `[map] sandbox_size` in the data file sets how far apart they are.
- **Phases 0 to 2:** the sandbox was 128 × 128 tiles, with starts at tiles (16, 16) and (111, 111).
  That's 95 tiles apart on each axis, about 134 tiles (269 world units) corner to corner.
- **From Phase 3 the default is 80 × 80**, with starts at (16, 16) and (63, 63).
  That's 47 tiles apart on each axis, about 67 tiles (133 world units), half the old distance.
- The 200-unit crossing test still uses 128.

### Phase 3, Combat and first match

All the numbers are in `GameData.txt`: `[combat]`, plus `hp`, `armor`, `armor_class`, `vision` and `weapon_*` on each unit and building.

- **Vision and fog of war:** every unit and building sees a circle around it, and ruined buildings block sight.
  You only see enemies inside your vision; enemy buildings stay drawn once spotted.
  Explored ground is dimmed, and unexplored ground is dark. The rules use vision too: nothing can target what its player can't see.
- **Targeting:** idle units and units on attack-move pick the best visible enemy in range.
  Armed units come first, then workers, then buildings, nearest first. Units on a plain move hold fire.
  Right-click an enemy to attack it; Ctrl+right-click an enemy pipe to cut it.
- **Firing:** a unit fires when its target is in range and no ruin is in the way; otherwise it closes in.
  Idle units chase up to `idle_leash`, then walk back to where they stood.
- **Damage per shot:** weapon damage × bonus against the target's armor class, minus armor, but at least `min_damage` of it.
  A unit next to a ruin or wreck is in cover and takes `cover_reduction` less.
  Out of the box: gun trucks beat bikes, bikes shred workers, and both are slow against buildings.
- **Salvage:** whatever is destroyed leaves a scrap pile worth `salvage_fraction` of its scrap cost.
  Workers gather it like a wreck, and piles on the same spot merge. This is the recycling scrap economy.
- **Pipes can be destroyed** (`pipe_hp` each tile). Cutting a pipeline splits the network, with its power and its stores.
- **Winning:** a player whose last depository is destroyed loses, and a VICTORY or DEFEAT banner appears.
- **Computer opponent:** in the sandbox, player 1 runs the scripted build order, defends its base, and sends attack waves at your depository.
  Waves start at 6 vehicles and grow each time. Switch it off, or turn the fog overlay off, in the debug panel (F1).

#### Phase 3 gate

> A match is played start to finish.

Play the sandbox against the computer opponent until one depository falls.

### Phase 2, Core economy (done)

**All the numbers are in `Assets/Resources/Data/GameData.txt`.** That covers resources, sources, units, buildings, pipes and the starting base.
Edit it and press Play; no code changes. A mistake in the file stops the game with the exact line number.
Replays remember a fingerprint of the file, so they won't play back with different numbers.

- **Resources** (`[resource ...]`): scrap and gas for now. The HUD lists whatever is in the file.
  A new faction's resource is a new section, not new code.
- **Sources** (`[source ...]`):
  - **Wrecks** hold scrap. Workers fill up and haul it to a depository, and the wrecks shrink and disappear when emptied.
  - **Gas deposits** are fixed strategic points that never run out. A refinery built on one pipes gas into its network.
  - Each base starts with two scrap fields and two deposits (one with a refinery already on it).
    More deposits sit beside ruins for expansions. Every resource on the map is placed in mirrored pairs, so both sides are equally rich.
- **Pipes and networks**: workers lay pipe on the ground (units drive over it). Buildings joined by finished pipe, or touching, form a **network**.
  - Windmills supply power; depositories, refineries and garages use it. Short on power, everything runs at supply/demand speed; with none, it stops.
  - An unpowered depository still takes deliveries, but unloading takes up to 50% longer.
  - **Resources are stored in a network's depositories.** A garage can only spend what its own network holds.
    New construction is paid by your nearest network that can afford it.
    An expansion is either its own closed network or joined to home by a long pipeline.
- **Auto-pipe**: placing a building also orders the shortest pipe from it to your network.
  The route goes around ruins and resources, up to 60 tiles, to anything of yours that is or will be on a network with a depository.
  It's added to the cost and shown as you aim. Workers build the building first, then lay the pipe.
  With no route in reach (or Alt held), it starts its own separate network.
- **Production**: depositories train scavengers, garages train scout bikes and gun trucks (up to 5 queued, refunded if cancelled), with rally points.
- **Starting base**: a depository, a windmill and a refinery, already piped together, plus 5 scavengers and a small escort.

#### Phase 2 gate

> A 10-minute build-up reads clearly, and the numbers are in data.

**RTS > Run Economy Test (10 minutes)** runs both players through the same scripted build order on a mirrored start:
workers to 12, a second windmill, a garage, a refinery on the second deposit with its pipeline, then vehicles.
It writes the timeline (every 30 s: stored and gathered resources, workers, vehicles, buildings, power) to
`Logs/EconomyReport.txt` and `Logs/EconomyReport.csv`. It passes when both players finish the build order,
no job is abandoned, the mirrored players end within 15% of each other, and the replay matches.

Before deploying, it was run offline in a line-by-line Python port reading the same data file:
- both players finished the build order by 1:35
- no worker idled or gave up a job
- power settled at 12 / 12
- the two players ended within 4% of each other on two maps

Balance note: gas piles up (about 700 unspent at 10:00) while scrap becomes the limit once the base fields run dry,
around minute 4. Phase 3's scrap from destroyed units is meant to feed that back.

### Phase 0, Foundations (done)

- A **deterministic simulation** (`Assets/Scripts/Sim`, assembly `Wasteland.Sim`) that knows nothing about Unity.
  It uses fixed-point math (`Fix`, `FixVec2`), seeded random numbers (`DeterministicRandom`), and a fixed 20 Hz tick.
  The assembly is set to *No Engine References*, so Unity code can't leak into the rules.
- **Commands** (`SimCommand`) are the only way input changes the game. Each one is stamped with the tick it runs on,
  two ticks after it was issued, as lockstep multiplayer would do.
- **Replays** (`Replay`): a seed plus commands, with a state hash every second.
- A **seeded wasteland map** (`MapGrid`) and a greybox **Unity sandbox** (`Assets/Scripts/Game`).
- Gate check: **RTS > Run Determinism Test**.

### Phase 1, Movement and control (done)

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
| Left-click / drag | Select units (Shift adds or removes); click a building to select it |
| Double-click (or Ctrl+click) | Select all your units, or buildings, of that type on screen |
| Right-click | Move. On an enemy you can see: attack it. With workers: on a wreck or salvage, gather; on your depository, unload and then gather from the nearest wreck; on your unfinished building or pipe, help build |
| W / G / R / D (workers selected) | Place a windmill / garage / refinery (snaps onto a gas deposit) / depository (hotkeys come from the data file). The shortest pipe to your network comes with it, shown as you aim; hold Alt to place it unconnected |
| P (workers selected) | Lay pipe by hand: click the start, then the end (Shift keeps going from the end) |
| Q W E R T (building selected) | Train its 1st to 5th unit type; Backspace cancels the last one |
| Right-click (building selected) | Set the rally point (on a wreck: new workers start gathering there) |
| A, then left-click | Attack-move (fight anything met on the way) |
| Ctrl + right-click an enemy pipe | Attack that tile of pipe |
| Shift + order | Queue it after current orders |
| S | Stop |
| Esc / right-click | Cancel placing |
| F | Jump to the next idle worker |
| Ctrl+1-9 / Shift+1-9 / 1-9 | Make / add to / select a control group (press twice to jump the camera to it) |
| Ctrl+A | Select all your units |
| Tab | Switch which player you control (testing) |
| Arrows / screen edge | Pan |
| Scroll | Zoom |
| [ and ], middle-drag | Rotate |
| Space / Home | Jump to your start area |
| F2, `.` | Pause, step one tick |
| + / - | Simulation speed |
| F1 | Hide the debug panel |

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

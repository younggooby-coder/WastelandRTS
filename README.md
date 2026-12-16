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
  Right-click an enemy (unit, building or pipe tile) to attack it, so you can cut their pipes.
- **Firing:** a unit fires when its target is in range and no ruin is in the way; otherwise it closes in.
  Idle units chase up to `idle_leash`, then walk back to where they stood.
- **Damage per shot:** weapon damage × bonus against the target's armor class, minus armor, but at least `min_damage` of it.
  A unit next to a ruin or wreck is in cover and takes `cover_reduction` less.
  Out of the box: gun trucks beat bikes, bikes shred workers, and both are slow against buildings.
- **Salvage:** whatever is destroyed leaves a scrap pile worth `salvage_fraction` of its scrap cost.
  Workers gather it like a wreck, and piles on the same spot merge. This is the recycling scrap economy.
- **Pipes can be destroyed** (`pipe_hp` each tile). Cutting a pipeline splits the network, with its power and its stores.
- **Winning:** a player whose last Command HQ is destroyed loses, and a VICTORY or DEFEAT banner appears.
- **Computer opponent:** in the sandbox, player 1 runs the scripted build order, defends its base, and sends attack waves at your Command HQ.
  Waves start at 6 vehicles and grow each time. Switch it off, or turn the fog overlay off, in the debug panel (F1).

#### Phase 3 gate

> A match is played start to finish.

Play the sandbox against the computer opponent until one Command HQ falls.

### Phase 2, Core economy (done)

**All the numbers are in `Assets/Resources/Data/GameData.txt`.** That covers resources, sources, units, buildings, pipes and the starting base.
Edit it and press Play; no code changes. A mistake in the file stops the game with the exact line number.
Replays remember a fingerprint of the file, so they won't play back with different numbers.

- **Resources** (`[resource ...]`): scrap and gas for now. The HUD lists whatever is in the file.
  A new faction's resource is a new section, not new code.
- **Sources** (`[source ...]`):
  - **Wrecks** hold scrap. Workers fill up (20 per load) and haul it to a Command HQ, and the wrecks shrink and disappear when emptied.
  - **Gas deposits** are fixed strategic points that never run out. A refinery built on one pipes gas into its network.
  - Each base starts with two scrap fields and two deposits (one with a refinery already on it).
    More deposits sit beside ruins for expansions. Every resource on the map is placed in mirrored pairs, so both sides are equally rich.
- **Pipes and networks**: workers lay pipe on the ground (units drive over it). Buildings joined by finished pipe, or touching, form a **network**.
  - Windmills supply power; Command HQs, refineries, factories and upgrade buildings use it. Short on power, everything runs at supply/demand speed; with none, it stops.
  - An unpowered Command HQ still takes deliveries, but unloading takes up to 50% longer.
  - **Resources are stored in a network's Command HQs.** A factory can only spend what its own network holds.
    New construction is paid by your nearest network that can afford it: the pipe when you place the building (pipes are
    free by default: [pipes] cost_per_tile), the building itself once that pipe is laid and a worker starts on it (until then it waits for the money).
    An expansion is either its own closed network or joined to home by a long pipeline.
- **Auto-pipe**: placing a building also orders the shortest pipe from it to your network.
  The route goes around ruins and resources, up to 60 tiles, to anything of yours that is or will be on a network with a Command HQ.
  It's added to the cost and shown as you aim. Workers build the building first, then lay the pipe.
  With no route in reach (or Alt held), it starts its own separate network.
- **Command HQ** (formerly the depository): workers unload here, it stores the network's resources, and it's what passes upgrades to your units: an upgrade building only counts while it's piped into a network with a Command HQ.
- **Gatling tower**: a powered defensive tower that shoots the best enemy in range (fast kinetic fire: good against bikes, weak against tanks).
- **Building health**: click a building to see its health and armor. Scavengers repair damaged buildings for scrap.
- **Repair bay**: beams 10 hp a second into the most damaged of your units standing still nearby (powered).
- **Production**: Command HQs train scavengers, factories train scout bikes and gun trucks, armored factories (need a finished factory; cheap enough to rush) train tanks and helicopters. Up to 5 queued, each paid for when it starts; rally points.
- **Damage types**: every weapon deals a type (kinetic bullets by default; tanks fire explosive shells). Targets can resist a type: tanks shrug off 33% of kinetic damage. A future flamethrower's fire damage would ignore that.
- **Inspect enemies**: left-click an enemy unit you can see to show its health, armor, resistances, weapon and its owner's upgrades.
- **Helicopters fly**: straight over ruins and buildings, seeing and shooting over them, never in cover. Every armed unit can shoot them.
- **Iron sites**: strategic sites, one inside each base and more out by the ruins (fair pairs). Workers build a **damage upgrade** (+15% weapon damage) or a **range upgrade** (+1 tile of weapon range) on one. The bonus goes to all your units, scales with the building's power, and stacks across sites.
- **Starting base**: a Command HQ, two windmills (east and west of it) and two refineries, already piped together, plus 5 scavengers and a small escort.

#### Phase 2 gate

> A 10-minute build-up reads clearly, and the numbers are in data.

**RTS > Run Economy Test (10 minutes)** runs both players through the same scripted build order on a mirrored start:
workers to 12, a factory, a refinery on the second deposit with its pipeline, then vehicles.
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

Two keyboard layouts; switch in the debug panel (saved between sessions). **WASD is the default.**
Where the two differ, the table shows WASD / Classic.

| Control | Action |
| --- | --- |
| Left-click / drag | Select units (Shift adds or removes); click a building to select it |
| Double-click (or Ctrl+click) | Select all your units, or buildings, of that type on screen |
| Right-click | Move. On an enemy you can see: attack it. With workers: on a wreck or salvage, gather; on your Command HQ, unload and then gather from the nearest wreck; on your unfinished building or pipe, help build. On an enemy pipe: armed units attack it |
| Building buttons in a scavenger's panel (Classic also: W / G / R / D) | Place a windmill / factory / refinery (snaps onto a gas deposit) / Command HQ; also the armored factory, the Gatling tower (T), the repair bay (B), and the damage and range upgrades (snap onto an iron site) (Classic hotkeys come from the data file). The shortest pipe to your network comes with it, shown as you aim; hold Alt to place it unconnected |
| P (workers selected) | Lay pipe by hand: click the start, then the end (Shift keeps going from the end) |
| Z X C V B / Q W E R T (building selected) | Queue its 1st to 5th unit type (up to 5 in the queue). Each unit is paid for when it starts production, so you can queue more than you can afford; the top bar shows your resources after the queue (→). Backspace cancels the last one (refunded only if it had started) |
| Right-click (building selected) | Set the rally point (on a wreck: new workers start gathering there) |
| Q / A, then left-click | Attack-move (fight anything met on the way) |
| E / H | Hold position: stop, shoot what comes into weapon range, never chase. Any new order ends it |
| Right-click an enemy pipe (or attack-move click it) | Attack that tile of pipe, cutting their network |
| Shift + order | Queue it after current orders |
| X / S | Stop |
| R / E (scavengers selected), then click your building | Repair it (or right-click your damaged building). Workers repair as fast as they'd build it; a full repair costs half the building's scrap cost, paid as they go |
| Esc / right-click | Cancel placing |
| F | Jump to the next idle worker |
| Ctrl+1-9 / Shift+1-9 / 1-9 | Make / add to / select a control group (press twice to jump the camera to it) |
| Ctrl+A | Select all your units |
| Tab | Switch which player you control (testing) |
| WASD (WASD layout), arrows, screen edge | Pan (WASD is ignored while Ctrl or Alt is held) |
| Scroll | Zoom |
| [ and ], middle-drag | Rotate |
| Space / Home | Jump to your start area |
| Minimap (bottom-right) | Left-click or drag: move the camera · right-click: order selected units there · with attack-move armed, left-click attack-moves |
| Hold Alt | Show the health bar of every unit and building you can see, yours and the enemy's |
| F2, `.` | Pause, step one tick |
| + / - | Simulation speed |
| F1 | Hide the debug panel (top-left) |

If Ctrl+number opens editor windows instead of making a group, click into the Game view first.
Unity's editor shortcuts can take priority over the game while it doesn't have focus.

## Main menu and online lobby

The game opens on the **main menu** (Assets/Scenes/MainMenu.unity): Play Online, Practice vs Computer, Change name,
Quit. The first launch asks for a player name (saved on that PC). No accounts yet: an anonymous Unity sign-in plus
that name.

**Online lobby** (Play Online):
- **Players online**: everyone in the lobby who isn't in a game.
- **Open games**: games waiting for a second player, with Join.
- **Games in progress**: who's playing whom.
- **Create game**: name it, pick a map size; it appears under Open games for everyone.

**Game room**: both players, ready flags, map size (host picks), Kick (host), Leave / Close game. The host presses
Start when both are ready: the match connects by itself (no codes to type) and both games load the map.

**In a match**: Menu (top right, or F10) > Leave match returns to the lobby; so does the button on the
VICTORY / DEFEAT banner. Practice games return to the main menu.

How it works: Unity's Lobby service. Everyone online is in one shared general lobby per game version (their name
and status ride along; games that stop pinging for a minute are hidden, then removed). Each game room is its own
small lobby. Starting a match opens a Unity Relay room and passes its code through the game room. Players on a
different build (different game data) are in a different general lobby and don't see each other.
Setup: the project must be linked to Unity Cloud (Edit > Project Settings > Services). Free tier limits apply.

To test in the editor, open MainMenu.unity and press Play (opening Sandbox.unity and pressing Play still starts
a practice game directly). The debug panel's Multiplayer section (host/join by code, LAN) is still there for testing.

## Multiplayer (LAN test)

Two players over a local network (or direct IP), lockstep: only orders cross the network and both machines run
the same deterministic simulation. A tick only runs once both players have sent everything for it, so a slow
connection shows "Waiting for the other player..." rather than drifting apart. Every second both machines compare
a fingerprint of the whole game; if they ever differ, the game says OUT OF SYNC, pauses, and saves each side's
replay (`Replays/replay_desync_...`) so the cause can be found.

- **Host**: debug panel (F1) > Multiplayer > Host. It shows this machine's IP addresses to give the other player.
  The host picks the map; the host is player 0, the joiner player 1.
- **Join**: type the host's IP (127.0.0.1 for the same PC) > Join.
- **On one PC**: build the game (File > Build And Run) and run it next to the editor: host in one, join from the
  other. Windows may ask to allow the game through the firewall the first time: allow it on private networks.
- Both machines need the same game version and the same GameData.txt (checked when connecting).
- The computer opponent, Tab (switch player) and speed changes are off in a network match. Pausing pauses both.
- **RTS > Run Multiplayer Loopback Test** checks it all without a second machine: a host and a client in the editor
  talk over localhost with random orders from both sides for a minute of game, every checkpoint must match;
  then it corrupts one side on purpose and checks the desync is caught. Results: Console and Logs/MultiplayerTest.txt.
- Port 7777 by default (TCP). Internet play (through Unity's Relay) and reconnecting come later.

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

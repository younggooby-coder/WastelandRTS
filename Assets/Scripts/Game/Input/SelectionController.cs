using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// Selecting and ordering. Everything here turns into SimCommands; nothing touches the simulation directly.
    ///
    /// Units:      left-click / drag a box to select (Shift adds), double-click: every unit of that type on screen.
    ///             Right-click: move - on an enemy you can see, attack it (Ctrl+right-click a pipe to attack the
    ///             pipe) - or, with workers, gather from a wreck / help build a site or pipe.
    ///             A then click: attack-move. S: stop. Shift with any order: queue it.
    /// Workers:    the building hotkeys from the data file (W windmill, G factory, R refinery, D depository) pick up
    ///             a building to place. Placing it also lays the shortest pipe to your network (shown as you aim;
    ///             hold Alt to place it unconnected). P lays pipe by hand (click the start, click the end).
    ///             Right-click your depository: unload, then gather from the nearest wreck.
    /// Resources:  click a wreck or gas deposit to see how much is left in it.
    /// Buildings:  click to select. Q/W/E/R/T train the 1st-5th unit it makes, Backspace cancels the last one,
    ///             right-click sets the rally point (on a wreck: new workers start gathering there).
    /// Anywhere:   Esc or right-click cancels placing. Ctrl+1-9 / 1-9 control groups. Tab switches player (testing).
    /// </summary>
    public class SelectionController : MonoBehaviour
    {
        public SimDriver driver;
        public WorldView worldView;
        public Camera cam;
        public RtsCamera rtsCamera;

        public enum Mode { Normal, AttackMove, PlaceBuilding, PipeStart, PipeEnd, Repair, Attack }

        const float DragThreshold = 6f;
        const float DoubleTapSeconds = 0.35f;

        static readonly Color MoveColor = new Color(0.45f, 0.95f, 0.4f);
        static readonly Color AttackColor = new Color(0.95f, 0.3f, 0.25f);
        static readonly Color GatherColor = new Color(0.95f, 0.8f, 0.35f);

        readonly HashSet<int> selected = new HashSet<int>();
        readonly HashSet<int> selectedBuildings = new HashSet<int>();
        int selectedNode;   // a resource node being inspected (0 = none)
        readonly Dictionary<int, List<int>> controlGroups = new Dictionary<int, List<int>>(); // key: player * 10 + number
        readonly List<int> scratch = new List<int>();

        bool dragging;
        Vector2 dragStart;

        float lastClickTime = -10f;
        int lastClickedType = -1;
        float lastGroupTapTime = -10f;
        int lastGroupTapped = -1;

        ClickMarker clickMarker;

        WaypointLines lines;

        // Placement state.
        public Mode CurrentMode { get; private set; }
        public BuildingArchetype Placing { get; private set; }
        int pipeStartX, pipeStartY;
        /// <summary>What the line modes (PipeStart/PipeEnd) are laying: a pipe, a road or a wall.</summary>
        public LineKind Laying { get; private set; } = LineKind.Pipe;
        GameObject ghost;
        Renderer ghostRenderer;
        bool ghostValid;
        int ghostX, ghostY;
        int routeX = int.MinValue, routeY, routeVersion = -1;
        bool routeAlt;
        List<int> ghostRoute;
        public ResourceCost GhostCost { get; private set; }
        public bool GhostConnects => ghostRoute != null;
        readonly List<GameObject> pipePreview = new List<GameObject>();
        public int PreviewPipeTiles { get; private set; }
        public bool PreviewPipeValid { get; private set; }
        public int PreviewWallBlocked { get; private set; } // wall preview: tiles that will be left out (something's in the way)

        public int SelectedCount => selected.Count;
        public IEnumerable<int> Selected => selected;
        public IEnumerable<int> SelectedBuildings => selectedBuildings;
        public int SelectedBuildingCount => selectedBuildings.Count;
        public int SelectedNode => selectedNode;
        /// <summary>The pipe tile being inspected (y * width + x), yours or a visible enemy one; -1 for none.</summary>
        public int SelectedPipe => selectedPipe;
        /// <summary>What the selected tile thing is: a pipe, road or wall.</summary>
        public LineKind SelectedTileKind { get; private set; }
        int selectedPipe = -1;
        GameObject pipeMarker;

        /// <summary>An enemy unit clicked to look at (not commanded), or 0.</summary>
        public int InspectedEnemy => inspectedEnemy;
        int inspectedEnemy;
        public bool AttackArmed => CurrentMode == Mode.AttackMove;

        void Start()
        {
            if (cam == null) cam = Camera.main;
            clickMarker = new ClickMarker(); // a reticle (move) or snapping brackets (attack) where you give an order

            ghost = Visuals.Shape(PrimitiveType.Cube, null, "Placement ghost", Vector3.zero, Vector3.one, MoveColor);
            ghostRenderer = ghost.GetComponent<Renderer>();
            ghost.SetActive(false);

            lines = new WaypointLines(MoveColor, AttackColor);
            driver.WorldChanged += _ =>
            {
                ClearSelection();
                controlGroups.Clear();
                autoGroups.Clear();
                seenUnits.Clear();
                CancelMode();
            };
        }

        SimWorld World => driver.World;

        void Update()
        {
            var mouse = Mouse.current;
            var keyboard = Keyboard.current;
            if (mouse == null || World == null) return;

            Vector2 m = mouse.position.ReadValue();
            bool overUi = DebugHUD.ContainsScreenPoint(m) || EconomyHUD.ContainsScreenPoint(m) || MinimapHUD.ContainsScreenPoint(m) || InGameMenu.Blocking(m);
            bool shift = keyboard != null && keyboard.shiftKey.isPressed;
            bool ctrl = keyboard != null && keyboard.ctrlKey.isPressed;
            bool hasGround = GroundPoint(m, out var ground);

            JoinNewUnits();
            UpdatePlacementPreview(hasGround, ground);

            // ----- Mouse -----
            if (mouse.leftButton.wasPressedThisFrame && !overUi)
            {
                switch (CurrentMode)
                {
                    case Mode.AttackMove:
                        // Clicking an enemy (unit, building or pipe) attacks that; clicking ground attack-moves there.
                        if (hasGround && TileOf(ground, out int atx, out int aty) && EnemyUnder(ground, atx, aty) is int foe && foe != 0)
                        {
                            scratch.Clear();
                            foreach (int id in selected) if (World.TryGetUnit(id, out var su) && su.Type.HasWeapon) scratch.Add(id);
                            if (scratch.Count > 0) { IssueAck(SimCommand.Attack(driver.LocalPlayer, new List<int>(scratch), foe, shift)); Mark(ground, AttackColor); FlashTarget(foe); }
                        }
                        else if (hasGround) IssueAt(ground, OrderKind.AttackMove, shift);
                        if (!shift) CancelMode();
                        break;
                    case Mode.Attack:
                        // F: click any unit, building or pipe - even your own - to attack it; the ground, to attack-move there.
                        if (hasGround && TileOf(ground, out int ftx, out int fty) && AnyTargetUnder(m, ground, ftx, fty) is int target && target != 0)
                        {
                            var armed = ArmedSelected();
                            if (armed.Count > 0)
                            {
                                IssueAck(SimCommand.Attack(driver.LocalPlayer, armed, target, shift, true));
                                Mark(ground, AttackColor);
                                FlashTarget(target);
                            }
                        }
                        else if (hasGround) IssueAt(ground, OrderKind.AttackMove, shift);
                        if (!shift) CancelMode();
                        break;
                    case Mode.Repair:
                        // Click one of your finished buildings: the selected scavengers go and repair it.
                        if (hasGround && TileOf(ground, out int rtx, out int rty))
                        {
                            int rid = World.BuildingIdAt(rtx, rty);
                            if (rid != 0 && World.TryGetBuilding(rid, out var rb) && rb.Owner == driver.LocalPlayer && rb.IsComplete)
                            {
                                IssueAck(SimCommand.Repair(driver.LocalPlayer, Workers(), rid, shift));
                                Mark(ground, GatherColor);
                                FlashBuilding(rb, GatherColor);
                                if (!shift) CancelMode();
                            }
                        }
                        break;
                    case Mode.PlaceBuilding:
                        if (ghostValid)
                        {
                            bool alt = keyboard != null && keyboard.altKey.isPressed;
                            IssueAck(SimCommand.PlaceBuilding(driver.LocalPlayer, Workers(), Placing.TypeId, ghostX, ghostY, shift, !alt));
                            if (!shift) CancelMode();
                        }
                        else GameAudio.PlayUi(UiSound.Error); // can't go there
                        break;
                    case Mode.PipeStart:
                        if (hasGround && TileOf(ground, out int sx, out int sy))
                        {
                            pipeStartX = sx;
                            pipeStartY = sy;
                            CurrentMode = Mode.PipeEnd;
                        }
                        break;
                    case Mode.PipeEnd:
                        if (hasGround && TileOf(ground, out int ex, out int ey) && PreviewPipeValid)
                        {
                            bool diagonal = LineDiagonal;
                            bool vertical = diagonal ? false : PipeVerticalFirst(ex, ey);
                            bool routed = diagonal && Laying == LineKind.Pipe; // pipes find their own way round obstacles
                            IssueAck(SimCommand.BuildLine(driver.LocalPlayer, Workers(), Laying, pipeStartX, pipeStartY, ex, ey, vertical, shift, diagonal, routed));
                            if (shift) { pipeStartX = ex; pipeStartY = ey; } // keep laying from the end
                            else CancelMode();
                        }
                        else if (hasGround) GameAudio.PlayUi(UiSound.Error); // blocked or can't afford
                        break;
                    default:
                        dragging = true;
                        dragStart = m;
                        break;
                }
            }
            if (dragging && mouse.leftButton.wasReleasedThisFrame)
            {
                dragging = false;
                if ((m - dragStart).magnitude < DragThreshold) ClickSelect(m, shift, ctrl);
                else
                {
                    if (!shift) ClearSelection();
                    BoxSelect(dragStart, m);
                }
            }

            if (mouse.rightButton.wasPressedThisFrame && !overUi)
            {
                if (CurrentMode != Mode.Normal) CancelMode();
                else if (hasGround) RightClick(ground, shift);
            }

            // ----- Keyboard -----
            if (keyboard != null && !ChatHUD.IsTyping && !InGameMenu.IsOpen) HandleKeys(keyboard, shift, ctrl); // typing in chat or in the menu: no hotkeys

            PruneSelection();
            UpdateMarker();
            UpdateFlash();
            lines.Draw(World, selected, shift); // end-spot rings; the routes themselves only while Shift is held (queuing)
        }

        void HandleKeys(Keyboard keyboard, bool shift, bool ctrl)
        {
            // Escape is InGameMenu's: it cancels a placement or targeting mode first, then opens the menu.
            bool alt = keyboard.altKey.isPressed;

            bool haveWorkers = Workers().Count > 0;
            bool haveUnits = selected.Count > 0;

            if (haveUnits && !ctrl)
            {
                if (keyboard[ControlScheme.AttackMove].wasPressedThisFrame) BeginAttackMove();
                if (keyboard.fKey.wasPressedThisFrame && ArmedSelected().Count > 0) BeginAttack();
                if (keyboard[ControlScheme.Stop].wasPressedThisFrame) StopSelected();
                if (keyboard[ControlScheme.Hold].wasPressedThisFrame) HoldSelected();
            }

            if (haveWorkers && !ctrl)
            {
                if (keyboard.pKey.wasPressedThisFrame) BeginPipe();
                if (keyboard.oKey.wasPressedThisFrame) BeginLine(LineKind.Road);
                if (keyboard.lKey.wasPressedThisFrame) BeginLine(LineKind.Wall);
                if (keyboard[ControlScheme.Repair].wasPressedThisFrame) BeginRepair();
                if (ControlScheme.BuildingHotkeys)
                foreach (var b in World.Data.Buildings)
                {
                    if (!b.Buildable || b.Hotkey.Length != 1) continue;
                    if (KeyFor(keyboard, b.Hotkey[0]) is var k && k != null && k.wasPressedThisFrame) BeginPlacement(b);
                }
            }

            if (selectedBuildings.Count > 0 && !haveUnits && !ctrl)
            {
                var trainKeys = ControlScheme.TrainKeys;
                for (int i = 0; i < trainKeys.Length; i++)
                    if (keyboard[trainKeys[i]].wasPressedThisFrame) TrainSlot(i);
                if (keyboard.backspaceKey.wasPressedThisFrame) CancelLastTraining();
                if (keyboard.cKey.wasPressedThisFrame) CancelConstruction(); // only touches unfinished sites
            }

            if (ctrl && keyboard.aKey.wasPressedThisFrame)
            {
                ClearSelection();
                foreach (var view in worldView.Views)
                    if (view.Unit.Owner == driver.LocalPlayer) Select(view);
            }

            for (int n = 1; n <= 9; n++)
            {
                if (!keyboard[(Key)((int)Key.Digit1 + n - 1)].wasPressedThisFrame) continue;
                if (alt && AnyTrainerSelected()) SetAutoGroup(n); // Alt+number: this building's new units join group n
                else if (ctrl) SetGroup(n, false);
                else if (shift) SetGroup(n, true);
                else RecallGroup(n);
            }

            if (keyboard.tabKey.wasPressedThisFrame && driver.Net == null) // in a network match you are who you are
            {
                driver.LocalPlayer = (driver.LocalPlayer + 1) % World.PlayerCount;
                ClearSelection();
                CancelMode();
                GameLog.Write("Now controlling player " + driver.LocalPlayer);
            }
        }

        static UnityEngine.InputSystem.Controls.KeyControl KeyFor(Keyboard keyboard, char letter)
        {
            if (letter < 'A' || letter > 'Z') return null;
            return keyboard[(Key)((int)Key.A + (letter - 'A'))];
        }

        // ---------- Public actions (also used by the HUD's buttons) ----------

        /// <summary>Scavengers selected: the next left-click on one of your buildings sends them to repair it.</summary>
        public void BeginRepair()
        {
            if (Workers().Count > 0) { CancelMode(); CurrentMode = Mode.Repair; }
        }

        public void BeginAttackMove()
        {
            if (selected.Count > 0) { CancelMode(); CurrentMode = Mode.AttackMove; }
        }

        /// <summary>F: the selected combat units attack whatever is clicked next (even your own), or attack-move to the ground.</summary>
        public void BeginAttack()
        {
            if (ArmedSelected().Count > 0) { CancelMode(); CurrentMode = Mode.Attack; }
        }

        /// <summary>True when the selection has at least one unit with a weapon (F then means attack, not idle worker).</summary>
        public bool HasArmedSelected
        {
            get
            {
                foreach (int id in selected) if (World.TryGetUnit(id, out var u) && u.Type.HasWeapon) return true;
                return false;
            }
        }

        List<int> ArmedSelected()
        {
            var list = new List<int>();
            foreach (int id in selected) if (World.TryGetUnit(id, out var u) && u.Type.HasWeapon) list.Add(id);
            return list;
        }

        /// <summary>
        /// Anything attackable at the mouse: a visible enemy first (unit, building, pipe), then your own unit (not one of
        /// the attackers), building or finished pipe. Returns its target id (pipes as -(tile + 1)), or 0 for open ground.
        /// </summary>
        int AnyTargetUnder(Vector2 screen, Vector3 point, int tx, int ty)
        {
            int enemy = EnemyUnder(point, tx, ty);
            if (enemy != 0) return enemy;
            var own = UnitUnder(screen);
            if (own != null && !selected.Contains(own.Unit.Id)) return own.Unit.Id;
            int bid = World.BuildingIdAt(tx, ty);
            if (bid != 0 && World.TryGetBuilding(bid, out var b) && b.Owner == driver.LocalPlayer) return b.Id;
            // Neutral tile things you know about: a wall, else a pipe (not one under a building - hit the building), else a road.
            bool known = World.IsExplored(driver.LocalPlayer, tx, ty) || World.Setup.Scenario != Scenario.Sandbox;
            if (!known) return 0;
            int t = ty * World.Map.Width + tx;
            if (World.WallDoneAt(tx, ty)) return World.TileTargetId(LineKind.Wall, t);
            if (World.PipeDoneAt(tx, ty) && World.BuildingIdAt(tx, ty) == 0) return World.TileTargetId(LineKind.Pipe, t);
            if (World.RoadDoneAt(tx, ty)) return World.TileTargetId(LineKind.Road, t);
            return 0;
        }

        public void BeginPlacement(BuildingArchetype type)
        {
            if (Workers().Count == 0 || !type.Buildable) return;
            CancelMode();
            Placing = type;
            CurrentMode = Mode.PlaceBuilding;
        }

        public void BeginPipe() => BeginLine(LineKind.Pipe);

        /// <summary>Workers: lay a pipe, road or wall - click where it starts, then where it ends.</summary>
        public void BeginLine(LineKind kind)
        {
            if (Workers().Count == 0) return;
            CancelMode();
            Laying = kind;
            CurrentMode = Mode.PipeStart;
        }

        public void CancelMode()
        {
            CurrentMode = Mode.Normal;
            Placing = null;
            routeX = int.MinValue;
            ghostRoute = null;
            if (ghost != null) ghost.SetActive(false);
            foreach (var p in pipePreview) p.SetActive(false);
            PreviewPipeTiles = 0;
        }

        public void StopSelected()
        {
            if (selected.Count > 0) driver.Issue(SimCommand.Stop(driver.LocalPlayer, selected));
        }

        /// <summary>Selected units stop and hold position: they shoot what comes into range but don't chase.</summary>
        public void HoldSelected()
        {
            CancelMode();
            if (selected.Count > 0) driver.Issue(SimCommand.HoldPosition(driver.LocalPlayer, selected));
        }

        /// <summary>Issues a player order and plays the "order received" blip.</summary>
        void IssueAck(SimCommand c)
        {
            driver.Issue(c);
            GameAudio.PlayUi(UiSound.Ack);
        }

        /// <summary>Trains the i-th unit type of the selected buildings (each selected building that can).</summary>
        public void TrainSlot(int index)
        {
            foreach (int id in selectedBuildings)
            {
                if (!World.TryGetBuilding(id, out var b) || index >= b.Type.Trains.Count) continue;
                driver.Issue(SimCommand.Train(driver.LocalPlayer, id, b.Type.Trains[index].TypeId));
            }
        }

        /// <summary>Drops the unit at this place in the selected building's queue (refunded if it had started).</summary>
        public void CancelTraining(int buildingId, int queueIndex) =>
            driver.Issue(SimCommand.CancelTrain(driver.LocalPlayer, buildingId, queueIndex));

        public void CancelLastTraining()
        {
            foreach (int id in selectedBuildings) driver.Issue(SimCommand.CancelTrain(driver.LocalPlayer, id));
        }

        /// <summary>True when the selection includes one of your unfinished buildings (C cancels it).</summary>
        public bool HasCancellableSite
        {
            get
            {
                foreach (int id in selectedBuildings)
                    if (World.TryGetBuilding(id, out var b) && b.Owner == driver.LocalPlayer && !b.IsComplete) return true;
                return false;
            }
        }

        /// <summary>Cancels every selected unfinished building of yours: the network's share comes back, scrap the
        /// scavengers dumped in drops on the ground.</summary>
        public void CancelConstruction()
        {
            foreach (int id in selectedBuildings)
                if (World.TryGetBuilding(id, out var b) && b.Owner == driver.LocalPlayer && !b.IsComplete)
                    driver.Issue(SimCommand.CancelBuild(driver.LocalPlayer, id));
        }

        /// <summary>Selects just this unit, and optionally centres the camera on it (the idle-worker button / F).</summary>
        /// <summary>
        /// Left-click on the minimap. With attack-move armed, the selected units attack-move to that point and
        /// this returns true; otherwise it returns false and the minimap moves the camera.
        /// </summary>
        public bool MinimapLeftClick(Vector3 point, bool shift)
        {
            if (CurrentMode != Mode.AttackMove && CurrentMode != Mode.Attack) return false;
            IssueAt(point, OrderKind.AttackMove, shift);
            if (!shift) CancelMode();
            return true;
        }

        /// <summary>Right-click on the minimap: the same as right-clicking that spot on the ground.</summary>
        public void MinimapRightClick(Vector3 point, bool shift)
        {
            if (World == null) return;
            if (CurrentMode != Mode.Normal) CancelMode();
            else RightClick(point, shift);
        }

        public void SelectOnlyAndLook(int unitId, bool look = true)
        {
            if (!worldView.TryGetView(unitId, out var view)) return;
            ClearSelection();
            Select(view);
            if (look && rtsCamera != null) rtsCamera.LookAt(view.transform.position);
        }

        /// <summary>Selected units of the local player that are workers.</summary>
        public List<int> Workers()
        {
            var list = new List<int>();
            foreach (int id in selected)
                if (World.TryGetUnit(id, out var u) && u.IsWorker && u.Owner == driver.LocalPlayer) list.Add(id);
            return list;
        }

        // ---------- Orders ----------

        enum OrderKind { Move, AttackMove, Gather }

        void RightClick(Vector3 point, bool shift)
        {
            TileOf(point, out int tx, out int ty);

            // Buildings selected: set the rally point (onto a wreck: new workers gather there).
            if (selectedBuildings.Count > 0 && selected.Count == 0)
            {
                var node = World.Map.InBounds(tx, ty) ? World.NodeAt(tx, ty) : null;
                int nodeId = node != null && node.Type.HarvestedByWorkers ? node.Id : 0;
                driver.Issue(SimCommand.SetRally(driver.LocalPlayer, selectedBuildings, Visuals.ToSim(point), nodeId));
                Mark(point, GatherColor);
                return;
            }
            if (selected.Count == 0) return;

            // Right-click an enemy you can see: armed units attack it, the rest move there.
            int enemy = EnemyUnder(point, tx, ty);
            if (enemy != 0)
            {
                scratch.Clear();
                foreach (int id in selected) if (World.TryGetUnit(id, out var u) && u.Type.HasWeapon) scratch.Add(id);
                if (scratch.Count > 0)
                {
                    var armed = new List<int>(scratch);
                    IssueAck(SimCommand.Attack(driver.LocalPlayer, armed, enemy, shift));
                    MoveOthers(armed, point, shift);
                    Mark(point, AttackColor);
                    FlashTarget(enemy);
                    return;
                }
            }

            var workers = Workers();
            if (workers.Count > 0 && World.Map.InBounds(tx, ty))
            {
                // Right-click a wreck: workers gather, everyone else moves there.
                var node = World.NodeAt(tx, ty);
                if (node != null && node.Type.HarvestedByWorkers)
                {
                    IssueAck(SimCommand.Gather(driver.LocalPlayer, workers, node.Id, shift));
                    MoveOthers(workers, point, shift);
                    Mark(point, GatherColor);
                    FlashArea(node.X, node.Y, node.Width, node.Height, GatherColor);
                    return;
                }
                // Right-click your depository: unload there, then gather from the wreck nearest it.
                int bid = World.BuildingIdAt(tx, ty);
                if (bid != 0 && World.TryGetBuilding(bid, out var depot) && depot.Owner == driver.LocalPlayer &&
                    depot.IsComplete && depot.Store != null)
                {
                    IssueAck(SimCommand.ReturnCargo(driver.LocalPlayer, workers, depot.Id, shift));
                    MoveOthers(workers, point, shift);
                    Mark(point, GatherColor);
                    FlashBuilding(depot, GatherColor);
                    return;
                }
                // Right-click your unfinished building or pipe: workers help build it.
                if (bid != 0 && World.TryGetBuilding(bid, out var b) && b.Owner == driver.LocalPlayer && !b.IsComplete)
                {
                    IssueAck(SimCommand.Construct(driver.LocalPlayer, workers, b.Id, shift));
                    MoveOthers(workers, point, shift);
                    Mark(point, GatherColor);
                    FlashBuilding(b, GatherColor);
                    return;
                }
                // Right-click your damaged finished building: workers repair it.
                if (bid != 0 && World.TryGetBuilding(bid, out var hurt) && hurt.Owner == driver.LocalPlayer && hurt.IsComplete && hurt.Hp < hurt.Type.Hp)
                {
                    IssueAck(SimCommand.Repair(driver.LocalPlayer, workers, hurt.Id, shift));
                    MoveOthers(workers, point, shift);
                    Mark(point, GatherColor);
                    FlashBuilding(hurt, GatherColor);
                    return;
                }
                var job = World.PipeJobAt(tx, ty);
                if (job != null && job.Owner == driver.LocalPlayer)
                {
                    IssueAck(SimCommand.Construct(driver.LocalPlayer, workers, job.Id, shift));
                    MoveOthers(workers, point, shift);
                    Mark(point, GatherColor);
                    FlashArea(tx, ty, 1, 1, GatherColor);
                    return;
                }
            }
            IssueAt(point, OrderKind.Move, shift);
        }

        void MoveOthers(List<int> workers, Vector3 point, bool shift)
        {
            scratch.Clear();
            foreach (int id in selected) if (!workers.Contains(id)) scratch.Add(id);
            if (scratch.Count > 0) IssueAck(SimCommand.Move(driver.LocalPlayer, scratch, Visuals.ToSim(point), shift));
        }

        void IssueAt(Vector3 point, OrderKind kind, bool queued)
        {
            if (selected.Count == 0) return;
            FixVec2 target = Visuals.ToSim(point);
            driver.Issue(kind == OrderKind.AttackMove
                ? SimCommand.AttackMove(driver.LocalPlayer, selected, target, queued)
                : SimCommand.Move(driver.LocalPlayer, selected, target, queued));
            Mark(point, kind == OrderKind.AttackMove ? AttackColor : MoveColor);
        }

        // ---------- Target flash: a blinking outline around the building (or wreck, or pipe) an order was given on ----------

        // ---------- Target outline ----------
        // What you just ordered an attack on (or a worker onto) gets a glowing outline on the ground round it: a
        // building or tile gets a rectangle, a unit a ring. It holds about 1.2 s, pulsing, then fades. Glowing and
        // drawn over the ground (and raised on mesas), so it reads even under a big building.

        GameObject flash;
        Transform[] flashBars;
        Transform flashRing;
        Material flashMat, flashGlowMat;
        Color flashColor;
        float flashTime = -10f;
        int flashUnitId;
        const float FlashSeconds = 1.2f;

        void EnsureFlash()
        {
            if (flash != null) return;
            flash = new GameObject("Order target outline");
            var shader = Shader.Find("Sprites/Default");
            flashMat = new Material(shader) { renderQueue = 3100 };
            flashGlowMat = new Material(shader) { renderQueue = 3099 };
            flashBars = new Transform[8];
            for (int i = 0; i < 8; i++)
            {
                var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.Destroy(bar.GetComponent<Collider>());
                bar.name = i < 4 ? "Edge" : "Edge glow";
                bar.transform.SetParent(flash.transform, false);
                var r = bar.GetComponent<Renderer>();
                r.sharedMaterial = i < 4 ? flashMat : flashGlowMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                flashBars[i] = bar.transform;
            }
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.Destroy(ring.GetComponent<Collider>());
            ring.transform.SetParent(flash.transform, false);
            ring.GetComponent<Renderer>().sharedMaterial = flashGlowMat;
            flashRing = ring.transform;
            flash.SetActive(false);
        }

        void FlashArea(int x, int y, int w, int h, Color color)
        {
            EnsureFlash();
            flashUnitId = 0;
            float t = MapGrid.TileSize.ToFloat(), pad = 0.4f, thick = 0.26f;
            float x0 = x * t - pad, z0 = y * t - pad, x1 = (x + w) * t + pad, z1 = (y + h) * t + pad;
            float cx = (x0 + x1) / 2f, cz = (z0 + z1) / 2f, wx = x1 - x0, wz = z1 - z0;
            float yv = TerrainShape.HeightAt(cx, cz) + 0.12f;
            for (int g = 0; g < 2; g++)
            {
                float th = g == 0 ? thick : thick * 2.6f, hgt = g == 0 ? 0.14f : 0.06f;
                int o = g * 4;
                flashBars[o + 0].position = new Vector3(cx, yv, z0); flashBars[o + 0].localScale = new Vector3(wx + th, hgt, th);
                flashBars[o + 1].position = new Vector3(cx, yv, z1); flashBars[o + 1].localScale = new Vector3(wx + th, hgt, th);
                flashBars[o + 2].position = new Vector3(x0, yv, cz); flashBars[o + 2].localScale = new Vector3(th, hgt, wz + th);
                flashBars[o + 3].position = new Vector3(x1, yv, cz); flashBars[o + 3].localScale = new Vector3(th, hgt, wz + th);
            }
            foreach (var bar in flashBars) bar.gameObject.SetActive(true);
            flashRing.gameObject.SetActive(false);
            flashColor = color;
            flashTime = Time.unscaledTime;
        }

        void FlashUnit(SimUnit u, Color color)
        {
            EnsureFlash();
            flashUnitId = u.Id;
            foreach (var bar in flashBars) bar.gameObject.SetActive(false);
            flashRing.gameObject.SetActive(true);
            flashColor = color;
            flashTime = Time.unscaledTime;
        }

        void FlashBuilding(SimBuilding b, Color color) => FlashArea(b.X, b.Y, b.Type.Width, b.Type.Height, color);

        /// <summary>Outlines whatever an attack was ordered on: an enemy building or pipe tile, or a ring under a unit.</summary>
        void FlashTarget(int targetId)
        {
            if (targetId > 0 && World.TryGetBuilding(targetId, out var b)) FlashBuilding(b, AttackColor);
            else if (targetId > 0 && World.TryGetUnit(targetId, out var u)) FlashUnit(u, AttackColor);
            else if (World.DecodeTileTarget(targetId, out _, out int t)) FlashArea(t % World.Map.Width, t / World.Map.Width, 1, 1, AttackColor);
        }

        /// <summary>Pulses (two beats) and fades over FlashSeconds; a unit's ring follows the unit.</summary>
        void UpdateFlash()
        {
            if (flash == null) return;
            float age = Time.unscaledTime - flashTime;
            bool show = age < FlashSeconds;
            if (flash.activeSelf != show) flash.SetActive(show);
            if (!show) return;
            float pulse = 0.65f + 0.35f * Mathf.Cos(age * Mathf.PI * 2f / 0.4f);
            float fade = age < FlashSeconds - 0.35f ? 1f : (FlashSeconds - age) / 0.35f;
            var bright = Color.Lerp(flashColor, Color.white, 0.25f);
            flashMat.color = new Color(bright.r, bright.g, bright.b, fade * (0.7f + 0.3f * pulse));
            flashGlowMat.color = new Color(flashColor.r, flashColor.g, flashColor.b, fade * 0.35f * pulse);
            if (flashUnitId != 0)
            {
                if (World == null || !World.TryGetUnit(flashUnitId, out var u)) { flash.SetActive(false); flashTime = -10f; return; }
                var p = Visuals.ToWorld(u.Position, u.Type.Flying ? 0.1f : 0.1f);
                float r = u.Type.Radius.ToFloat() * 2f + 0.9f;
                flashRing.position = p;
                flashRing.localScale = new Vector3(r * (1f + 0.08f * pulse), 0.02f, r * (1f + 0.08f * pulse));
            }
        }

        // Order marker colours: bright green move, red attack, gold for work orders.
        static readonly Color MarkMove = new Color(0.3f, 1f, 0.45f), MarkAttack = new Color(1f, 0.22f, 0.18f);

        void Mark(Vector3 point, Color color) =>
            clickMarker.Show(point, color == MoveColor ? MarkMove : color == AttackColor ? MarkAttack : color, color == AttackColor);

        // ---------- Placement previews ----------

        void UpdatePlacementPreview(bool hasGround, Vector3 point)
        {
            if (CurrentMode == Mode.PlaceBuilding && Placing != null && hasGround && TileOf(point, out int tx, out int ty))
            {
                int x = tx - Placing.Width / 2, y = ty - Placing.Height / 2;
                if (Placing.BuiltOn != null)
                {
                    // Extractors snap onto the free deposit under (or right next to) the cursor.
                    // A small site (1x1) can sit under any part of the footprint: it follows the cursor, kept over the site.
                    var node = NearestFreeSource(tx, ty, Placing.BuiltOn);
                    if (node != null)
                    {
                        x = Mathf.Clamp(x, node.X + node.Width - Placing.Width, node.X);
                        y = Mathf.Clamp(y, node.Y + node.Height - Placing.Height, node.Y);
                    }
                }
                ghostX = x;
                ghostY = y;
                bool placeable = World.CanPlaceBuilding(driver.LocalPlayer, Placing, x, y);

                // The shortest pipe to the network, worked out again only when the spot (or the map) changes.
                var kb = Keyboard.current;
                bool alt = kb != null && kb.altKey.isPressed;
                if (x != routeX || y != routeY || alt != routeAlt || World.PipeVersion + World.NetworkVersion != routeVersion)
                {
                    routeX = x;
                    routeY = y;
                    routeAlt = alt;
                    routeVersion = World.PipeVersion + World.NetworkVersion;
                    ghostRoute = placeable && !alt && !Placing.Gate ? World.FindPipeRoute(driver.LocalPlayer, x, y, Placing.Width, Placing.Height) : null;
                }
                var cost = new ResourceCost(World.Data.Resources.Count);
                var pipe = World.PipeCost(ghostRoute != null ? ghostRoute.Count : 0);
                for (int r = 0; r < cost.Amounts.Length; r++) cost.Amounts[r] = Placing.Cost[r] + pipe[r];
                GhostCost = cost;

                // Only the pipe is paid on placing; the building waits for the money once its pipe is laid.
                bool pipeNeeded = ghostRoute != null && ghostRoute.Count > 0;
                ghostValid = placeable && (!pipeNeeded || World.CanPayForConstruction(driver.LocalPlayer, pipe));
                if (ghostRoute != null && ghostRoute.Count > 0) DrawPipePreview(ghostRoute, ghostValid);
                else foreach (var p in pipePreview) if (p.activeSelf) p.SetActive(false);
                float tile = MapGrid.TileSize.ToFloat();
                ghost.SetActive(true);
                float gx = (x + Placing.Width / 2f) * tile, gz = (y + Placing.Height / 2f) * tile;
                ghost.transform.position = new Vector3(gx, 0.4f + TerrainShape.HeightAt(gx, gz), gz);
                ghost.transform.localScale = new Vector3(Placing.Width * tile - 0.2f, 0.8f, Placing.Height * tile - 0.2f);
                ghostRenderer.sharedMaterial = Visuals.MakeMaterial(ghostValid ? MoveColor : AttackColor);
            }
            else if (ghost != null && ghost.activeSelf) ghost.SetActive(false);

            if (CurrentMode == Mode.PipeEnd && hasGround && TileOf(point, out int ex, out int ey))
            {
                List<int> path;
                bool noRoute = false;
                if (Laying == LineKind.Pipe && LineDiagonal)
                {
                    // Pipes route round whatever's in the way (worked out again only when the ends or the map change).
                    path = RoutedPreview(ex, ey);
                    if (path == null) { noRoute = true; path = SimWorld.DiagonalPath(World.Map, pipeStartX, pipeStartY, ex, ey, false); }
                }
                else path = LineDiagonal ? SimWorld.DiagonalPath(World.Map, pipeStartX, pipeStartY, ex, ey, false)
                                         : SimWorld.PipePath(World.Map, pipeStartX, pipeStartY, ex, ey, PipeVerticalFirst(ex, ey));
                if (Laying == LineKind.Wall)
                {
                    // Walls build whatever they can: green where a tile goes up, red where something's in the way.
                    var kept = path.Count <= 200 ? World.TrimWallPath(driver.LocalPlayer, path) : new List<int>();
                    PreviewPipeValid = kept.Count > 0;
                    PreviewPipeTiles = kept.Count;
                    PreviewWallBlocked = 0;
                    foreach (int t in path) if (World.WallTileState(driver.LocalPlayer, t) < 0) PreviewWallBlocked++;
                    DrawPipePreview(path, PreviewPipeValid, true);
                }
                else
                {
                    int newTiles = 0;
                    PreviewPipeValid = !noRoute && World.CheckLine(Laying, driver.LocalPlayer, path, out newTiles) &&
                                       World.CanPayForConstruction(driver.LocalPlayer, World.LineCost(Laying, newTiles));
                    PreviewPipeTiles = newTiles;
                    PreviewWallBlocked = 0;
                    DrawPipePreview(path, PreviewPipeValid);
                }
            }
            else if (CurrentMode == Mode.PipeStart && hasGround && TileOf(point, out int sx, out int sy))
            {
                DrawPipePreview(new List<int> { sy * World.Map.Width + sx }, true);
                PreviewPipeTiles = 0;
            }
            else if (CurrentMode != Mode.PlaceBuilding)
            {
                foreach (var p in pipePreview) if (p.activeSelf) p.SetActive(false);
            }
        }

        int routeSX = -1, routeSY, routeEX, routeEY, routeStamp = -1;
        List<int> routeCache;

        /// <summary>The routed pipe for the preview, cached until the ends or the pipes/buildings change.</summary>
        List<int> RoutedPreview(int ex, int ey)
        {
            int stamp = World.PipeVersion * 31 + World.Buildings.Count;
            if (routeSX != pipeStartX || routeSY != pipeStartY || routeEX != ex || routeEY != ey || routeStamp != stamp)
            {
                routeSX = pipeStartX; routeSY = pipeStartY; routeEX = ex; routeEY = ey; routeStamp = stamp;
                routeCache = World.RoutePipe(driver.LocalPlayer, pipeStartX, pipeStartY, ex, ey);
            }
            return routeCache;
        }

        /// <summary>Pipes, roads and walls run straight and at 45 degrees by default; hold Ctrl for the old L-shaped line.</summary>
        static bool LineDiagonal => Keyboard.current == null || !Keyboard.current.ctrlKey.isPressed;

        bool PipeVerticalFirst(int ex, int ey) => Mathf.Abs(ey - pipeStartY) > Mathf.Abs(ex - pipeStartX);

        void DrawPipePreview(List<int> path, bool valid, bool perTileWall = false)
        {
            float tile = MapGrid.TileSize.ToFloat();
            var mat = Visuals.MakeMaterial(valid ? MoveColor : AttackColor);
            var good = Visuals.MakeMaterial(MoveColor);
            var bad = Visuals.MakeMaterial(AttackColor);
            for (int i = 0; i < path.Count; i++)
            {
                if (i >= pipePreview.Count)
                    pipePreview.Add(Visuals.Shape(PrimitiveType.Cube, null, "Pipe preview", Vector3.zero, new Vector3(1.2f, 0.12f, 1.2f), MoveColor));
                var p = pipePreview[i];
                int t = path[i];
                p.SetActive(true);
                float px = (t % World.Map.Width + 0.5f) * tile, pz = (t / World.Map.Width + 0.5f) * tile;
                p.transform.position = new Vector3(px, 0.08f + TerrainShape.HeightAt(px, pz), pz);
                p.GetComponent<Renderer>().sharedMaterial = perTileWall ? (World.WallTileState(driver.LocalPlayer, t) < 0 ? bad : good) : mat;
            }
            for (int i = path.Count; i < pipePreview.Count; i++) if (pipePreview[i].activeSelf) pipePreview[i].SetActive(false);
        }

        ResourceNode NearestFreeSource(int tx, int ty, SourceType type)
        {
            ResourceNode best = null;
            int bestD = 4 * 4;
            foreach (var n in World.Nodes)
            {
                if (n.Type != type || n.OccupiedBy != 0) continue;
                int dx = tx - (n.X + n.Width / 2), dy = ty - (n.Y + n.Height / 2);
                int d = dx * dx + dy * dy;
                if (d <= bestD) { bestD = d; best = n; }
            }
            return best;
        }

        // ---------- Selecting ----------

        void ClickSelect(Vector2 screen, bool shift, bool ctrl)
        {
            UnitView hit = UnitUnder(screen);
            BuildingView hitBuilding = hit == null ? BuildingUnder(screen) : null;

            int clickedType = hit != null ? hit.Unit.Type.TypeId : hitBuilding != null ? 1000 + hitBuilding.Building.Type.TypeId : -1;
            bool doubleClick = clickedType >= 0 && Time.unscaledTime - lastClickTime < DoubleTapSeconds && lastClickedType == clickedType;
            lastClickTime = Time.unscaledTime;
            lastClickedType = clickedType;

            if (!shift) ClearSelection();

            // Nothing of yours there: an enemy you can see gets inspected (its details show in the panel).
            if (hit == null && hitBuilding == null && !shift && EnemyUnitUnder(screen) is UnitView enemy)
            {
                inspectedEnemy = enemy.Unit.Id;
                enemy.SetSelected(true);
                return;
            }

            if (hit != null)
            {
                ClearInspection();
                ClearBuildingSelection();
                if (doubleClick || ctrl) SelectTypeOnScreen(hit.Unit.Type.TypeId);
                else if (shift && selected.Contains(hit.Unit.Id)) Deselect(hit);
                else Select(hit);
            }
            else if (hitBuilding == null && !shift && NodeUnder(screen) is NodeView nodeView)
            {
                selectedNode = nodeView.Node.Id;
                nodeView.SetSelected(true);
            }
            else if (hitBuilding == null && !shift && PipeUnder(screen, out int pipeTile))
            {
                selectedPipe = pipeTile;
                ShowPipeMarker();
            }
            else if (hitBuilding != null)
            {
                ClearUnitSelection();
                if (doubleClick || ctrl)
                {
                    foreach (var v in worldView.BuildingViews)
                        if (v.Building.Owner == driver.LocalPlayer && v.Building.Type == hitBuilding.Building.Type) SelectBuilding(v);
                }
                else SelectBuilding(hitBuilding);
            }
        }

        /// <summary>The aircraft drawn under the mouse (they fly above their ground spot), or null.</summary>
        UnitView FlyerUnder(Vector2 screen, bool enemies)
        {
            int me = driver.LocalPlayer;
            UnitView best = null;
            float bestDistance = FlyerPickPixels;
            foreach (var view in worldView.Views)
            {
                if (!view.Unit.Type.Flying || World.AreAllies(view.Unit.Owner, me) == enemies) continue;
                if (enemies && !World.IsVisible(me, view.Unit.Position)) continue;
                Vector3 s = cam.WorldToScreenPoint(view.PickPoint);
                if (s.z <= 0f) continue;
                float d = Vector2.Distance(new Vector2(s.x, s.y), screen);
                if (d < bestDistance) { best = view; bestDistance = d; }
            }
            return best;
        }

        const float FlyerPickPixels = 30f;

        UnitView UnitUnder(Vector2 screen)
        {
            var flyer = FlyerUnder(screen, false);
            if (flyer != null) return flyer;
            if (!GroundPoint(screen, out var point)) return null;
            UnitView best = null;
            float bestDistance = float.MaxValue;
            foreach (var view in worldView.Views)
            {
                if (view.Unit.Owner != driver.LocalPlayer) continue;
                float reach = view.Unit.Type.Radius.ToFloat() + 1f;
                float d = Vector3.Distance(Flat(view.transform.position), point);
                if (d < reach && d < bestDistance) { best = view; bestDistance = d; }
            }
            return best;
        }

        /// <summary>
        /// A visible enemy at this point: a unit near it, a building over it, or (holding Ctrl) a finished pipe
        /// tile. Returns its target id, or 0.
        /// </summary>
        int EnemyUnder(Vector3 point, int tx, int ty)
        {
            int me = driver.LocalPlayer;
            if (Mouse.current != null && !MinimapHUD.ContainsScreenPoint(Mouse.current.position.ReadValue()))
            {
                var flyer = FlyerUnder(Mouse.current.position.ReadValue(), true);
                if (flyer != null) return flyer.Unit.Id;
            }
            UnitView best = null;
            float bestDistance = float.MaxValue;
            foreach (var view in worldView.Views)
            {
                if (World.AreAllies(view.Unit.Owner, me) || !World.IsVisible(me, view.Unit.Position)) continue;
                float d = Vector3.Distance(Flat(view.transform.position), point);
                if (d < view.Unit.Type.Radius.ToFloat() + 1.2f && d < bestDistance) { best = view; bestDistance = d; }
            }
            if (best != null) return best.Unit.Id;

            if (!World.Map.InBounds(tx, ty)) return 0;
            int bid = World.BuildingIdAt(tx, ty);
            if (bid != 0 && World.TryGetBuilding(bid, out var b) && !World.AreAllies(b.Owner, me) && World.IsExplored(me, tx, ty)) return b.Id;

            // Pipes are neutral: never targeted by a right-click or attack-move, only on purpose with F.
            return 0;
        }

        /// <summary>A pipe tile under the mouse: one you're laying, or a finished (neutral) one in ground you've explored.</summary>
        bool PipeUnder(Vector2 screen, out int tile)
        {
            tile = -1;
            if (!GroundPoint(screen, out var point) || !TileOf(point, out int tx, out int ty)) return false;
            if (TileKnown(LineKind.Wall, tx, ty)) SelectedTileKind = LineKind.Wall;
            else if (TileKnown(LineKind.Pipe, tx, ty) && World.BuildingIdAt(tx, ty) == 0) SelectedTileKind = LineKind.Pipe;
            else if (TileKnown(LineKind.Road, tx, ty)) SelectedTileKind = LineKind.Road;
            else return false;
            tile = ty * World.Map.Width + tx;
            return true;
        }

        /// <summary>A pipe, road or wall tile the player knows about: their own being laid, or a finished one in explored ground.</summary>
        bool TileKnown(LineKind kind, int tx, int ty)
        {
            int owner = kind == LineKind.Road ? World.RoadOwnerAt(tx, ty) : kind == LineKind.Wall ? World.WallOwnerAt(tx, ty) : World.PipeOwnerAt(tx, ty);
            bool done = kind == LineKind.Road ? World.RoadDoneAt(tx, ty) : kind == LineKind.Wall ? World.WallDoneAt(tx, ty) : World.PipeDoneAt(tx, ty);
            if (owner < 0) return false;
            if (owner == driver.LocalPlayer && !done) return true; // yours, being laid
            if (!done) return false;                               // someone else's, being laid
            return World.Setup.Scenario != Scenario.Sandbox || World.IsExplored(driver.LocalPlayer, tx, ty);
        }

        public static string LineName(LineKind kind) => kind == LineKind.Road ? "ROAD" : kind == LineKind.Wall ? "WALL" : "PIPE";

        /// <summary>A green frame around the selected pipe tile.</summary>
        void ShowPipeMarker()
        {
            if (pipeMarker == null)
            {
                pipeMarker = new GameObject("Pipe selection");
                float t = MapGrid.TileSize.ToFloat(), e = t * 0.5f;
                var green = new Color(0.45f, 0.95f, 0.4f);
                Visuals.Shape(PrimitiveType.Cube, pipeMarker.transform, "Edge", new Vector3(0f, 0.05f, e), new Vector3(t, 0.06f, 0.12f), green);
                Visuals.Shape(PrimitiveType.Cube, pipeMarker.transform, "Edge", new Vector3(0f, 0.05f, -e), new Vector3(t, 0.06f, 0.12f), green);
                Visuals.Shape(PrimitiveType.Cube, pipeMarker.transform, "Edge", new Vector3(e, 0.05f, 0f), new Vector3(0.12f, 0.06f, t), green);
                Visuals.Shape(PrimitiveType.Cube, pipeMarker.transform, "Edge", new Vector3(-e, 0.05f, 0f), new Vector3(0.12f, 0.06f, t), green);
            }
            int w = World.Map.Width;
            pipeMarker.transform.position = Visuals.ToWorld(World.Map.TileCenter(selectedPipe % w, selectedPipe / w));
            pipeMarker.SetActive(true);
        }

        void ClearPipeSelection()
        {
            selectedPipe = -1;
            if (pipeMarker != null) pipeMarker.SetActive(false);
        }

        NodeView NodeUnder(Vector2 screen)
        {
            if (!GroundPoint(screen, out var point) || !TileOf(point, out int tx, out int ty)) return null;
            var node = World.NodeAt(tx, ty);
            return node != null && worldView.TryGetNodeView(node.Id, out var view) ? view : null;
        }

        BuildingView BuildingUnder(Vector2 screen)
        {
            if (!GroundPoint(screen, out var point) || !TileOf(point, out int tx, out int ty)) return null;
            int id = World.BuildingIdAt(tx, ty);
            if (id == 0 || !worldView.TryGetBuildingView(id, out var view)) return null;
            return view.Building.Owner == driver.LocalPlayer ? view : null;
        }

        void SelectTypeOnScreen(int typeId)
        {
            var screen = new Rect(0f, 0f, Screen.width, Screen.height);
            foreach (var view in worldView.Views)
            {
                if (view.Unit.Owner != driver.LocalPlayer || view.Unit.Type.TypeId != typeId) continue;
                Vector3 s = cam.WorldToScreenPoint(view.PickPoint);
                if (s.z > 0f && screen.Contains(new Vector2(s.x, s.y))) Select(view);
            }
        }

        void BoxSelect(Vector2 a, Vector2 b)
        {
            var rect = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
            foreach (var view in worldView.Views)
            {
                if (view.Unit.Owner != driver.LocalPlayer) continue;
                Vector3 s = cam.WorldToScreenPoint(view.PickPoint);
                if (s.z > 0f && rect.Contains(new Vector2(s.x, s.y))) Select(view);
            }
            if (selected.Count > 0) { ClearBuildingSelection(); ClearNodeSelection(); ClearInspection(); ClearPipeSelection(); }
        }

        void Select(UnitView view)
        {
            selected.Add(view.Unit.Id);
            view.SetSelected(true);
        }

        void Deselect(UnitView view)
        {
            selected.Remove(view.Unit.Id);
            view.SetSelected(false);
        }

        void SelectBuilding(BuildingView view)
        {
            selectedBuildings.Add(view.Building.Id);
            view.SetSelected(true);
        }

        void ClearInspection()
        {
            if (inspectedEnemy != 0 && worldView.TryGetView(inspectedEnemy, out var view) && view != null) view.SetSelected(false);
            inspectedEnemy = 0;
        }

        /// <summary>A visible enemy unit at this screen point (aircraft where they're drawn), or null.</summary>
        UnitView EnemyUnitUnder(Vector2 screen)
        {
            var flyer = FlyerUnder(screen, true);
            if (flyer != null) return flyer;
            if (!GroundPoint(screen, out var point)) return null;
            int me = driver.LocalPlayer;
            UnitView best = null;
            float bestDistance = float.MaxValue;
            foreach (var view in worldView.Views)
            {
                if (view.Unit.Owner == me || view.Unit.Type.Flying || !World.IsVisible(me, view.Unit.Position)) continue;
                float d = Vector3.Distance(Flat(view.transform.position), point);
                if (d < view.Unit.Type.Radius.ToFloat() + 1f && d < bestDistance) { best = view; bestDistance = d; }
            }
            return best;
        }

        void ClearSelection()
        {
            ClearInspection();
            ClearUnitSelection();
            ClearBuildingSelection();
            ClearNodeSelection();
            ClearPipeSelection();
        }

        void ClearNodeSelection()
        {
            if (selectedNode != 0 && worldView.TryGetNodeView(selectedNode, out var view) && view != null) view.SetSelected(false);
            selectedNode = 0;
        }

        void ClearUnitSelection()
        {
            foreach (int id in selected)
                if (worldView.TryGetView(id, out var view) && view != null) view.SetSelected(false);
            selected.Clear();
            if (CurrentMode != Mode.Normal) CancelMode();
        }

        void ClearBuildingSelection()
        {
            foreach (int id in selectedBuildings)
                if (worldView.TryGetBuildingView(id, out var view) && view != null) view.SetSelected(false);
            selectedBuildings.Clear();
        }

        /// <summary>Drops units and buildings that no longer exist.</summary>
        void PruneSelection()
        {
            scratch.Clear();
            foreach (int id in selected) if (!World.TryGetUnit(id, out _)) scratch.Add(id);
            foreach (int id in scratch) selected.Remove(id);
            scratch.Clear();
            foreach (int id in selectedBuildings) if (!World.TryGetBuilding(id, out _)) scratch.Add(id);
            foreach (int id in scratch) selectedBuildings.Remove(id);
            if (selectedNode != 0 && !World.TryGetNode(selectedNode, out _)) selectedNode = 0; // emptied and gone
            // A selected pipe that was destroyed, or an enemy pipe that went back into the fog.
            if (selectedPipe >= 0)
            {
                int w = World.Map.Width;
                if (!TileKnown(SelectedTileKind, selectedPipe % w, selectedPipe / w)) ClearPipeSelection();
            }
            // An inspected enemy that died or went back into the fog.
            if (inspectedEnemy != 0 && (!World.TryGetUnit(inspectedEnemy, out var enemy) || !World.IsVisible(driver.LocalPlayer, enemy.Position)))
                ClearInspection();
        }

        // ---------- Control groups ----------

        int GroupKey(int n) => driver.LocalPlayer * 10 + n;

        void SetGroup(int n, bool add)
        {
            if (!controlGroups.TryGetValue(GroupKey(n), out var group))
            {
                group = new List<int>();
                controlGroups[GroupKey(n)] = group;
            }
            if (!add) group.Clear();
            foreach (int id in selected) if (!group.Contains(id)) group.Add(id);
            foreach (int id in selectedBuildings) if (!group.Contains(id)) group.Add(id);
            GameLog.Write("Control group " + n + ": " + group.Count);
        }

        void RecallGroup(int n)
        {
            if (!controlGroups.TryGetValue(GroupKey(n), out var group) || group.Count == 0) return;
            group.RemoveAll(id => !World.TryGetUnit(id, out _) && !World.TryGetBuilding(id, out _));

            ClearSelection();
            foreach (int id in group)
            {
                if (worldView.TryGetView(id, out var view)) Select(view);
                else if (worldView.TryGetBuildingView(id, out var bview)) SelectBuilding(bview);
            }

            // Second tap in quick succession: jump the camera to the group.
            if (lastGroupTapped == n && Time.unscaledTime - lastGroupTapTime < DoubleTapSeconds && rtsCamera != null)
            {
                Vector3 sum = Vector3.zero;
                int count = 0;
                foreach (int id in group)
                {
                    if (worldView.TryGetView(id, out var view)) { sum += view.transform.position; count++; }
                    else if (worldView.TryGetBuildingView(id, out var bview)) { sum += bview.transform.position; count++; }
                }
                if (count > 0) rtsCamera.LookAt(sum / count);
            }
            lastGroupTapped = n;
            lastGroupTapTime = Time.unscaledTime;
        }

        // ---------- Auto-join: a building's new units go straight into a control group ----------

        readonly Dictionary<int, int> autoGroups = new Dictionary<int, int>(); // building id -> group number (local only)
        readonly HashSet<int> seenUnits = new HashSet<int>();

        /// <summary>The control group this building's new units join (0 = none).</summary>
        public int AutoGroupOf(int buildingId) => autoGroups.TryGetValue(buildingId, out int n) ? n : 0;

        /// <summary>
        /// New units from the selected production buildings join group n (0 stops it). Picking the number they
        /// already use switches it off.
        /// </summary>
        public void SetAutoGroup(int n)
        {
            var trainers = new List<int>();
            bool allAlready = true;
            foreach (int id in selectedBuildings)
                if (World.TryGetBuilding(id, out var b) && b.Owner == driver.LocalPlayer && b.Type.Trains.Count > 0)
                {
                    trainers.Add(id);
                    if (AutoGroupOf(id) != n) allAlready = false;
                }
            if (trainers.Count == 0) return;
            if (allAlready) n = 0;
            foreach (int id in trainers)
            {
                if (n == 0) autoGroups.Remove(id);
                else autoGroups[id] = n;
            }
            GameLog.Write(n == 0 ? "Auto-join off" : "New units join group " + n);
        }

        bool AnyTrainerSelected()
        {
            foreach (int id in selectedBuildings)
                if (World.TryGetBuilding(id, out var b) && b.Owner == driver.LocalPlayer && b.Type.Trains.Count > 0) return true;
            return false;
        }

        /// <summary>Puts freshly trained units into their building's auto-join group.</summary>
        void JoinNewUnits()
        {
            if (World == null) return;
            foreach (var view in worldView.Views)
            {
                var u = view.Unit;
                if (!seenUnits.Add(u.Id)) continue;
                if (u.Owner != driver.LocalPlayer || u.TrainedAt == 0 || !autoGroups.TryGetValue(u.TrainedAt, out int n)) continue;
                if (!controlGroups.TryGetValue(GroupKey(n), out var group))
                {
                    group = new List<int>();
                    controlGroups[GroupKey(n)] = group;
                }
                if (!group.Contains(u.Id)) group.Add(u.Id);
            }
        }

        public int GroupSize(int n) =>
            controlGroups.TryGetValue(GroupKey(n), out var group) ? group.Count : 0;

        // ---------- Helpers ----------

        bool GroundPoint(Vector2 screen, out Vector3 point)
        {
            point = Vector3.zero;
            Ray ray = cam.ScreenPointToRay(screen);
            // Hills: the point on the terrain under the mouse (on its map position; the rules are flat).
            var terrain = WorldView.TerrainCollider;
            if (terrain != null && terrain.Raycast(ray, out RaycastHit hit, 5000f))
            {
                point = new Vector3(hit.point.x, 0f, hit.point.z);
                return true;
            }
            var ground = new Plane(Vector3.up, Vector3.zero);
            if (!ground.Raycast(ray, out float enter)) return false;
            point = ray.GetPoint(enter);
            return true;
        }

        bool TileOf(Vector3 point, out int tx, out int ty)
        {
            float tile = MapGrid.TileSize.ToFloat();
            tx = Mathf.FloorToInt(point.x / tile);
            ty = Mathf.FloorToInt(point.z / tile);
            return World.Map.InBounds(tx, ty);
        }

        void UpdateMarker() => clickMarker.Update();

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        void OnGUI()
        {
            var mouse = Mouse.current;
            if (mouse == null || World == null) return;
            Vector2 now = mouse.position.ReadValue();
            var at = new Rect(now.x + 18f, Screen.height - now.y - 8f, 320f, 24f);

            var style = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
            switch (CurrentMode)
            {
                case Mode.AttackMove:
                    style.normal.textColor = AttackColor;
                    GUI.Label(at, "ATTACK-MOVE", style);
                    break;
                case Mode.Attack:
                    style.normal.textColor = AttackColor;
                    GUI.Label(new Rect(at.x, at.y, 460f, 24f), "ATTACK: click a unit, building or pipe (even yours), or the ground", style);
                    break;
                case Mode.Repair:
                    style.normal.textColor = GatherColor;
                    GUI.Label(new Rect(at.x, at.y, 420f, 24f), "REPAIR: click one of your buildings (costs scrap)", style);
                    break;
                case Mode.PlaceBuilding:
                {
                    style.normal.textColor = ghostValid ? MoveColor : AttackColor;
                    string pipeNote = Placing.Gate ? "  - gates need no pipe"
                                    : ghostRoute == null ? (routeAlt ? "  - unconnected (Alt)" : "  - no pipe route: its own separate network")
                                    : ghostRoute.Count == 0 ? "  - touches your network"
                                    : "  - includes " + ghostRoute.Count + " tiles of pipe";
                    string problem = ghostValid ? "" : Placing.Requires != null && !World.HasFinished(driver.LocalPlayer, Placing.Requires)
                        ? "  (needs a finished " + Placing.Requires.Name.ToLowerInvariant() + ")"
                        : Placing.BuiltOn != null && !World.CanPlaceBuilding(driver.LocalPlayer, Placing, ghostX, ghostY)
                        ? "  (must sit on a free " + Placing.BuiltOn.Name.ToLowerInvariant() + ")" : "  (blocked, or can't afford the pipe)";
                    var wide = new Rect(at.x, at.y, 640f, 24f);
                    GUI.Label(wide, Placing.Name + "  " + EconomyHUD.CostText(World.Data, GhostCost ?? Placing.Cost) + "  ·  " +
                                    EconomyHUD.PowerText(Placing).ToLowerInvariant() + pipeNote + problem, style);
                    break;
                }
                case Mode.PipeStart:
                    style.normal.textColor = MoveColor;
                    GUI.Label(at, LineName(Laying) + ": click where it starts", style);
                    break;
                case Mode.PipeEnd:
                    style.normal.textColor = PreviewPipeValid ? MoveColor : AttackColor;
                    string lineCost = Laying == LineKind.Wall ? (PreviewPipeTiles * World.WallTileCost) + " scrap from the scavengers' loads"
                                    : EconomyHUD.CostText(World.Data, World.LineCost(Laying, PreviewPipeTiles));
                    GUI.Label(new Rect(at.x, at.y, 520f, 24f), LineName(Laying) + ": " + PreviewPipeTiles + " tiles, " + lineCost +
                                  (PreviewPipeValid ? (PreviewWallBlocked > 0 ? "  (" + PreviewWallBlocked + " blocked, skipped)" : "")
                                                    : Laying == LineKind.Wall ? "  (nothing here can be walled)" : "  (blocked or can't afford)"), style);
                    break;
            }

            if (!dragging || (now - dragStart).magnitude < DragThreshold) return;

            // GUI space has y pointing down.
            var r = Rect.MinMaxRect(Mathf.Min(dragStart.x, now.x), Screen.height - Mathf.Max(dragStart.y, now.y),
                                    Mathf.Max(dragStart.x, now.x), Screen.height - Mathf.Min(dragStart.y, now.y));
            var old = GUI.color;
            GUI.color = new Color(MoveColor.r, MoveColor.g, MoveColor.b, 0.15f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = new Color(MoveColor.r, MoveColor.g, MoveColor.b, 0.9f);
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, 1f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.yMax - 1f, r.width, 1f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.y, 1f, r.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.xMax - 1f, r.y, 1f, r.height), Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}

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
    /// Workers:    the building hotkeys from the data file (W windmill, G garage, R refinery, D depository) pick up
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

        public enum Mode { Normal, AttackMove, PlaceBuilding, PipeStart, PipeEnd }

        const float DragThreshold = 6f;
        const float DoubleTapSeconds = 0.35f;

        static readonly Color MoveColor = new Color(0.45f, 0.95f, 0.4f);
        static readonly Color AttackColor = new Color(0.95f, 0.3f, 0.25f);
        static readonly Color GatherColor = new Color(0.95f, 0.8f, 0.35f);
        static readonly Key[] TrainKeys = { Key.Q, Key.W, Key.E, Key.R, Key.T };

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

        Vector3 markerPoint;
        float markerTime = -10f;
        GameObject marker;
        Renderer markerRenderer;

        WaypointLines lines;

        // Placement state.
        public Mode CurrentMode { get; private set; }
        public BuildingArchetype Placing { get; private set; }
        int pipeStartX, pipeStartY;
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

        public int SelectedCount => selected.Count;
        public IEnumerable<int> Selected => selected;
        public IEnumerable<int> SelectedBuildings => selectedBuildings;
        public int SelectedBuildingCount => selectedBuildings.Count;
        public int SelectedNode => selectedNode;
        public bool AttackArmed => CurrentMode == Mode.AttackMove;

        void Start()
        {
            if (cam == null) cam = Camera.main;
            marker = Visuals.Shape(PrimitiveType.Cylinder, null, "Order marker", Vector3.zero, new Vector3(1.6f, 0.01f, 1.6f), MoveColor);
            markerRenderer = marker.GetComponent<Renderer>();
            marker.SetActive(false);

            ghost = Visuals.Shape(PrimitiveType.Cube, null, "Placement ghost", Vector3.zero, Vector3.one, MoveColor);
            ghostRenderer = ghost.GetComponent<Renderer>();
            ghost.SetActive(false);

            lines = new WaypointLines(MoveColor, AttackColor);
            driver.WorldChanged += _ =>
            {
                ClearSelection();
                controlGroups.Clear();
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
            bool overUi = DebugHUD.ContainsScreenPoint(m) || EconomyHUD.ContainsScreenPoint(m);
            bool shift = keyboard != null && keyboard.shiftKey.isPressed;
            bool ctrl = keyboard != null && keyboard.ctrlKey.isPressed;
            bool hasGround = GroundPoint(m, out var ground);

            UpdatePlacementPreview(hasGround, ground);

            // ----- Mouse -----
            if (mouse.leftButton.wasPressedThisFrame && !overUi)
            {
                switch (CurrentMode)
                {
                    case Mode.AttackMove:
                        if (hasGround) IssueAt(ground, OrderKind.AttackMove, shift);
                        if (!shift) CancelMode();
                        break;
                    case Mode.PlaceBuilding:
                        if (ghostValid)
                        {
                            bool alt = keyboard != null && keyboard.altKey.isPressed;
                            driver.Issue(SimCommand.PlaceBuilding(driver.LocalPlayer, Workers(), Placing.TypeId, ghostX, ghostY, shift, !alt));
                            if (!shift) CancelMode();
                        }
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
                            bool vertical = PipeVerticalFirst(ex, ey);
                            driver.Issue(SimCommand.BuildPipe(driver.LocalPlayer, Workers(), pipeStartX, pipeStartY, ex, ey, vertical, shift));
                            if (shift) { pipeStartX = ex; pipeStartY = ey; } // keep laying from the end
                            else CancelMode();
                        }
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
            if (keyboard != null) HandleKeys(keyboard, shift, ctrl);

            PruneSelection();
            UpdateMarker();
            lines.Draw(World, selected);
        }

        void HandleKeys(Keyboard keyboard, bool shift, bool ctrl)
        {
            if (keyboard.escapeKey.wasPressedThisFrame) CancelMode();

            bool haveWorkers = Workers().Count > 0;
            bool haveUnits = selected.Count > 0;

            if (haveUnits && !ctrl)
            {
                if (keyboard.aKey.wasPressedThisFrame) BeginAttackMove();
                if (keyboard.sKey.wasPressedThisFrame) driver.Issue(SimCommand.Stop(driver.LocalPlayer, selected));
            }

            if (haveWorkers && !ctrl)
            {
                if (keyboard.pKey.wasPressedThisFrame) BeginPipe();
                foreach (var b in World.Data.Buildings)
                {
                    if (!b.Buildable || b.Hotkey.Length != 1) continue;
                    if (KeyFor(keyboard, b.Hotkey[0]) is var k && k != null && k.wasPressedThisFrame) BeginPlacement(b);
                }
            }

            if (selectedBuildings.Count > 0 && !haveUnits && !ctrl)
            {
                for (int i = 0; i < TrainKeys.Length; i++)
                    if (keyboard[TrainKeys[i]].wasPressedThisFrame) TrainSlot(i);
                if (keyboard.backspaceKey.wasPressedThisFrame) CancelLastTraining();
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
                if (ctrl) SetGroup(n, false);
                else if (shift) SetGroup(n, true);
                else RecallGroup(n);
            }

            if (keyboard.tabKey.wasPressedThisFrame)
            {
                driver.LocalPlayer = (driver.LocalPlayer + 1) % SimWorld.PlayerCount;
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

        public void BeginAttackMove()
        {
            if (selected.Count > 0) { CancelMode(); CurrentMode = Mode.AttackMove; }
        }

        public void BeginPlacement(BuildingArchetype type)
        {
            if (Workers().Count == 0 || !type.Buildable) return;
            CancelMode();
            Placing = type;
            CurrentMode = Mode.PlaceBuilding;
        }

        public void BeginPipe()
        {
            if (Workers().Count == 0) return;
            CancelMode();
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

        /// <summary>Trains the i-th unit type of the selected buildings (each selected building that can).</summary>
        public void TrainSlot(int index)
        {
            foreach (int id in selectedBuildings)
            {
                if (!World.TryGetBuilding(id, out var b) || index >= b.Type.Trains.Count) continue;
                driver.Issue(SimCommand.Train(driver.LocalPlayer, id, b.Type.Trains[index].TypeId));
            }
        }

        public void CancelLastTraining()
        {
            foreach (int id in selectedBuildings) driver.Issue(SimCommand.CancelTrain(driver.LocalPlayer, id));
        }

        /// <summary>Selects just this unit, and optionally centres the camera on it (the idle-worker button / F).</summary>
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
                    driver.Issue(SimCommand.Attack(driver.LocalPlayer, armed, enemy, shift));
                    MoveOthers(armed, point, shift);
                    Mark(point, AttackColor);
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
                    driver.Issue(SimCommand.Gather(driver.LocalPlayer, workers, node.Id, shift));
                    MoveOthers(workers, point, shift);
                    Mark(point, GatherColor);
                    return;
                }
                // Right-click your depository: unload there, then gather from the wreck nearest it.
                int bid = World.BuildingIdAt(tx, ty);
                if (bid != 0 && World.TryGetBuilding(bid, out var depot) && depot.Owner == driver.LocalPlayer &&
                    depot.IsComplete && depot.Store != null)
                {
                    driver.Issue(SimCommand.ReturnCargo(driver.LocalPlayer, workers, depot.Id, shift));
                    MoveOthers(workers, point, shift);
                    Mark(point, GatherColor);
                    return;
                }
                // Right-click your unfinished building or pipe: workers help build it.
                if (bid != 0 && World.TryGetBuilding(bid, out var b) && b.Owner == driver.LocalPlayer && !b.IsComplete)
                {
                    driver.Issue(SimCommand.Construct(driver.LocalPlayer, workers, b.Id, shift));
                    MoveOthers(workers, point, shift);
                    Mark(point, GatherColor);
                    return;
                }
                var job = World.PipeJobAt(tx, ty);
                if (job != null && job.Owner == driver.LocalPlayer)
                {
                    driver.Issue(SimCommand.Construct(driver.LocalPlayer, workers, job.Id, shift));
                    MoveOthers(workers, point, shift);
                    Mark(point, GatherColor);
                    return;
                }
            }
            IssueAt(point, OrderKind.Move, shift);
        }

        void MoveOthers(List<int> workers, Vector3 point, bool shift)
        {
            scratch.Clear();
            foreach (int id in selected) if (!workers.Contains(id)) scratch.Add(id);
            if (scratch.Count > 0) driver.Issue(SimCommand.Move(driver.LocalPlayer, scratch, Visuals.ToSim(point), shift));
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

        void Mark(Vector3 point, Color color)
        {
            markerPoint = point;
            markerTime = Time.unscaledTime;
            markerRenderer.sharedMaterial = Visuals.MakeMaterial(color);
        }

        // ---------- Placement previews ----------

        void UpdatePlacementPreview(bool hasGround, Vector3 point)
        {
            if (CurrentMode == Mode.PlaceBuilding && Placing != null && hasGround && TileOf(point, out int tx, out int ty))
            {
                int x = tx - Placing.Width / 2, y = ty - Placing.Height / 2;
                if (Placing.BuiltOn != null)
                {
                    // Extractors snap onto the free deposit under (or right next to) the cursor.
                    var node = NearestFreeSource(tx, ty, Placing.BuiltOn);
                    if (node != null) { x = node.X; y = node.Y; }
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
                    ghostRoute = placeable && !alt ? World.FindPipeRoute(driver.LocalPlayer, x, y, Placing.Width, Placing.Height) : null;
                }
                var cost = new ResourceCost(World.Data.Resources.Count);
                var pipe = World.PipeCost(ghostRoute != null ? ghostRoute.Count : 0);
                for (int r = 0; r < cost.Amounts.Length; r++) cost.Amounts[r] = Placing.Cost[r] + pipe[r];
                GhostCost = cost;

                ghostValid = placeable && World.CanPayForConstruction(driver.LocalPlayer, cost);
                if (ghostRoute != null && ghostRoute.Count > 0) DrawPipePreview(ghostRoute, ghostValid);
                else foreach (var p in pipePreview) if (p.activeSelf) p.SetActive(false);
                float tile = MapGrid.TileSize.ToFloat();
                ghost.SetActive(true);
                ghost.transform.position = new Vector3((x + Placing.Width / 2f) * tile, 0.4f, (y + Placing.Height / 2f) * tile);
                ghost.transform.localScale = new Vector3(Placing.Width * tile - 0.2f, 0.8f, Placing.Height * tile - 0.2f);
                ghostRenderer.sharedMaterial = Visuals.MakeMaterial(ghostValid ? MoveColor : AttackColor);
            }
            else if (ghost != null && ghost.activeSelf) ghost.SetActive(false);

            if (CurrentMode == Mode.PipeEnd && hasGround && TileOf(point, out int ex, out int ey))
            {
                var path = SimWorld.PipePath(World.Map, pipeStartX, pipeStartY, ex, ey, PipeVerticalFirst(ex, ey));
                PreviewPipeValid = World.CheckPipe(driver.LocalPlayer, path, out int newTiles) &&
                                   World.CanPayForConstruction(driver.LocalPlayer, World.PipeCost(newTiles));
                PreviewPipeTiles = newTiles;
                DrawPipePreview(path, PreviewPipeValid);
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

        bool PipeVerticalFirst(int ex, int ey) => Mathf.Abs(ey - pipeStartY) > Mathf.Abs(ex - pipeStartX);

        void DrawPipePreview(List<int> path, bool valid)
        {
            float tile = MapGrid.TileSize.ToFloat();
            var mat = Visuals.MakeMaterial(valid ? MoveColor : AttackColor);
            for (int i = 0; i < path.Count; i++)
            {
                if (i >= pipePreview.Count)
                    pipePreview.Add(Visuals.Shape(PrimitiveType.Cube, null, "Pipe preview", Vector3.zero, new Vector3(1.2f, 0.12f, 1.2f), MoveColor));
                var p = pipePreview[i];
                int t = path[i];
                p.SetActive(true);
                p.transform.position = new Vector3((t % World.Map.Width + 0.5f) * tile, 0.08f, (t / World.Map.Width + 0.5f) * tile);
                p.GetComponent<Renderer>().sharedMaterial = mat;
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
            if (hit != null)
            {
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

        UnitView UnitUnder(Vector2 screen)
        {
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
            UnitView best = null;
            float bestDistance = float.MaxValue;
            foreach (var view in worldView.Views)
            {
                if (view.Unit.Owner == me || !World.IsVisible(me, view.Unit.Position)) continue;
                float d = Vector3.Distance(Flat(view.transform.position), point);
                if (d < view.Unit.Type.Radius.ToFloat() + 1.2f && d < bestDistance) { best = view; bestDistance = d; }
            }
            if (best != null) return best.Unit.Id;

            if (!World.Map.InBounds(tx, ty)) return 0;
            int bid = World.BuildingIdAt(tx, ty);
            if (bid != 0 && World.TryGetBuilding(bid, out var b) && b.Owner != me && World.IsExplored(me, tx, ty)) return b.Id;

            var kb = Keyboard.current;
            if (kb != null && kb.ctrlKey.isPressed && World.PipeDoneAt(tx, ty) && World.PipeOwnerAt(tx, ty) != me && World.IsVisible(me, tx, ty))
                return -(ty * World.Map.Width + tx + 1);
            return 0;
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
                Vector3 s = cam.WorldToScreenPoint(view.transform.position);
                if (s.z > 0f && screen.Contains(new Vector2(s.x, s.y))) Select(view);
            }
        }

        void BoxSelect(Vector2 a, Vector2 b)
        {
            var rect = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
            foreach (var view in worldView.Views)
            {
                if (view.Unit.Owner != driver.LocalPlayer) continue;
                Vector3 s = cam.WorldToScreenPoint(view.transform.position);
                if (s.z > 0f && rect.Contains(new Vector2(s.x, s.y))) Select(view);
            }
            if (selected.Count > 0) { ClearBuildingSelection(); ClearNodeSelection(); }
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

        void ClearSelection()
        {
            ClearUnitSelection();
            ClearBuildingSelection();
            ClearNodeSelection();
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

        public int GroupSize(int n) =>
            controlGroups.TryGetValue(GroupKey(n), out var group) ? group.Count : 0;

        // ---------- Helpers ----------

        bool GroundPoint(Vector2 screen, out Vector3 point)
        {
            point = Vector3.zero;
            Ray ray = cam.ScreenPointToRay(screen);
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

        void UpdateMarker()
        {
            float age = Time.unscaledTime - markerTime;
            bool show = age < 0.5f;
            marker.SetActive(show);
            if (!show) return;
            float s = Mathf.Lerp(2.2f, 0.6f, age / 0.5f);
            marker.transform.position = markerPoint + Vector3.up * 0.05f;
            marker.transform.localScale = new Vector3(s, 0.01f, s);
        }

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
                case Mode.PlaceBuilding:
                {
                    style.normal.textColor = ghostValid ? MoveColor : AttackColor;
                    string pipeNote = ghostRoute == null ? (routeAlt ? "  - unconnected (Alt)" : "  - no pipe route: its own separate network")
                                    : ghostRoute.Count == 0 ? "  - touches your network"
                                    : "  - includes " + ghostRoute.Count + " tiles of pipe";
                    string problem = ghostValid ? "" : Placing.BuiltOn != null && !World.CanPlaceBuilding(driver.LocalPlayer, Placing, ghostX, ghostY)
                        ? "  (must sit on a free " + Placing.BuiltOn.Name.ToLowerInvariant() + ")" : "  (blocked or can't afford)";
                    var wide = new Rect(at.x, at.y, 640f, 24f);
                    GUI.Label(wide, Placing.Name + "  " + EconomyHUD.CostText(World.Data, GhostCost ?? Placing.Cost) + "  ·  " +
                                    EconomyHUD.PowerText(Placing).ToLowerInvariant() + pipeNote + problem, style);
                    break;
                }
                case Mode.PipeStart:
                    style.normal.textColor = MoveColor;
                    GUI.Label(at, "PIPE: click where it starts", style);
                    break;
                case Mode.PipeEnd:
                    style.normal.textColor = PreviewPipeValid ? MoveColor : AttackColor;
                    GUI.Label(at, "PIPE: " + PreviewPipeTiles + " tiles, " + EconomyHUD.CostText(World.Data, World.PipeCost(PreviewPipeTiles)) +
                                  (PreviewPipeValid ? "" : "  (blocked or can't afford)"), style);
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

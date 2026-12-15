using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// Selecting and ordering units. Everything here turns into SimCommands; nothing touches the simulation directly.
    ///  - Left-click / drag a box: select (Shift adds). Double-click a unit: select every unit of that type on screen.
    ///  - Right-click: move. A then left-click: attack-move. Hold Shift with either to queue it after current orders.
    ///  - S: stop. Ctrl+A: select all.
    ///  - Ctrl+1..9: make a control group. 1..9: select it (press twice to jump the camera there). Shift+1..9: add to it.
    ///  - Tab: switch which player you control (testing).
    /// </summary>
    public class SelectionController : MonoBehaviour
    {
        public SimDriver driver;
        public WorldView worldView;
        public Camera cam;
        public RtsCamera rtsCamera;

        const float DragThreshold = 6f;
        const float DoubleTapSeconds = 0.35f;

        static readonly Color MoveColor = new Color(0.45f, 0.95f, 0.4f);
        static readonly Color AttackColor = new Color(0.95f, 0.3f, 0.25f);

        readonly HashSet<int> selected = new HashSet<int>();
        readonly Dictionary<int, List<int>> controlGroups = new Dictionary<int, List<int>>(); // key: player * 10 + number
        readonly List<int> scratch = new List<int>();

        bool dragging;
        Vector2 dragStart;
        bool attackArmed;

        float lastClickTime = -10f;
        int lastClickedType = -1;
        float lastGroupTapTime = -10f;
        int lastGroupTapped = -1;

        Vector3 markerPoint;
        float markerTime = -10f;
        GameObject marker;
        Material markerMaterialMove, markerMaterialAttack;
        Renderer markerRenderer;

        WaypointLines lines;

        public int SelectedCount => selected.Count;
        public IEnumerable<int> Selected => selected;
        public bool AttackArmed => attackArmed;

        void Start()
        {
            if (cam == null) cam = Camera.main;
            marker = Visuals.Shape(PrimitiveType.Cylinder, null, "Order marker", Vector3.zero, new Vector3(1.6f, 0.01f, 1.6f), MoveColor);
            markerRenderer = marker.GetComponent<Renderer>();
            markerMaterialMove = Visuals.MakeMaterial(MoveColor);
            markerMaterialAttack = Visuals.MakeMaterial(AttackColor);
            marker.SetActive(false);

            lines = new WaypointLines(MoveColor, AttackColor);
            driver.WorldChanged += _ =>
            {
                ClearSelection();
                controlGroups.Clear();
                attackArmed = false;
            };
        }

        void Update()
        {
            var mouse = Mouse.current;
            var keyboard = Keyboard.current;
            if (mouse == null || driver.World == null) return;

            Vector2 m = mouse.position.ReadValue();
            bool overUi = DebugHUD.ContainsScreenPoint(m);
            bool shift = keyboard != null && keyboard.shiftKey.isPressed;
            bool ctrl = keyboard != null && keyboard.ctrlKey.isPressed;

            // ----- Mouse -----
            if (mouse.leftButton.wasPressedThisFrame && !overUi)
            {
                if (attackArmed)
                {
                    if (GroundPoint(m, out var point)) IssueAt(point, true, shift);
                    if (!shift) attackArmed = false;
                }
                else
                {
                    dragging = true;
                    dragStart = m;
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
                if (attackArmed) attackArmed = false; // right-click cancels the attack cursor
                else if (GroundPoint(m, out var point)) IssueAt(point, false, shift);
            }

            // ----- Keyboard -----
            if (keyboard != null)
            {
                if (keyboard.aKey.wasPressedThisFrame && !ctrl && selected.Count > 0) attackArmed = true;
                if (keyboard.escapeKey.wasPressedThisFrame) attackArmed = false;

                if (keyboard.sKey.wasPressedThisFrame && !ctrl && selected.Count > 0)
                    driver.Issue(SimCommand.Stop(driver.LocalPlayer, selected));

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
                    attackArmed = false;
                    GameLog.Write("Now controlling player " + driver.LocalPlayer);
                }
            }

            PruneSelection();
            UpdateMarker();
            lines.Draw(driver.World, selected);
        }

        // ---------- Orders ----------

        void IssueAt(Vector3 point, bool attack, bool queued)
        {
            if (selected.Count == 0) return;
            FixVec2 target = Visuals.ToSim(point);
            driver.Issue(attack
                ? SimCommand.AttackMove(driver.LocalPlayer, selected, target, queued)
                : SimCommand.Move(driver.LocalPlayer, selected, target, queued));
            markerPoint = point;
            markerTime = Time.unscaledTime;
            markerRenderer.sharedMaterial = attack ? markerMaterialAttack : markerMaterialMove;
        }

        // ---------- Selecting ----------

        void ClickSelect(Vector2 screen, bool shift, bool ctrl)
        {
            UnitView hit = UnitUnder(screen);
            bool doubleClick = hit != null && Time.unscaledTime - lastClickTime < DoubleTapSeconds && lastClickedType == hit.Unit.Type.TypeId;
            lastClickTime = Time.unscaledTime;
            lastClickedType = hit != null ? hit.Unit.Type.TypeId : -1;

            if (!shift) ClearSelection();
            if (hit == null) return;

            if (doubleClick || ctrl) SelectTypeOnScreen(hit.Unit.Type.TypeId);
            else if (shift && selected.Contains(hit.Unit.Id)) Deselect(hit);
            else Select(hit);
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

        void ClearSelection()
        {
            foreach (int id in selected)
                if (worldView.TryGetView(id, out var view) && view != null) view.SetSelected(false);
            selected.Clear();
        }

        /// <summary>Drops units that no longer exist (nothing dies yet, but Phase 3 adds combat).</summary>
        void PruneSelection()
        {
            if (selected.Count == 0) return;
            scratch.Clear();
            foreach (int id in selected) if (!driver.World.TryGetUnit(id, out _)) scratch.Add(id);
            foreach (int id in scratch) selected.Remove(id);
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
            GameLog.Write("Control group " + n + ": " + group.Count + " units");
        }

        void RecallGroup(int n)
        {
            if (!controlGroups.TryGetValue(GroupKey(n), out var group) || group.Count == 0) return;
            group.RemoveAll(id => !driver.World.TryGetUnit(id, out _));

            ClearSelection();
            foreach (int id in group)
                if (worldView.TryGetView(id, out var view)) Select(view);

            // Second tap in quick succession: jump the camera to the group.
            if (lastGroupTapped == n && Time.unscaledTime - lastGroupTapTime < DoubleTapSeconds && rtsCamera != null && group.Count > 0)
            {
                Vector3 sum = Vector3.zero;
                int count = 0;
                foreach (int id in group)
                    if (worldView.TryGetView(id, out var view)) { sum += view.transform.position; count++; }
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
            if (mouse == null) return;
            Vector2 now = mouse.position.ReadValue();

            if (attackArmed)
            {
                var style = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
                style.normal.textColor = AttackColor;
                GUI.Label(new Rect(now.x + 16f, Screen.height - now.y - 8f, 160f, 24f), "ATTACK-MOVE", style);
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

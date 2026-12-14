using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// Click or drag a box to select your units (Shift adds), right-click to move them, S to stop,
    /// Ctrl+A to select all. Tab switches which player you control, for testing both sides.
    /// Everything here turns into SimCommands; nothing touches the simulation directly.
    /// </summary>
    public class SelectionController : MonoBehaviour
    {
        public SimDriver driver;
        public WorldView worldView;
        public Camera cam;

        const float DragThreshold = 6f;

        readonly HashSet<int> selected = new HashSet<int>();
        bool dragging;
        Vector2 dragStart;
        Vector3 markerPoint;
        float markerTime = -10f;
        GameObject marker;

        public int SelectedCount => selected.Count;

        void Start()
        {
            if (cam == null) cam = Camera.main;
            marker = Visuals.Shape(PrimitiveType.Cylinder, null, "Move marker", Vector3.zero, new Vector3(1.6f, 0.01f, 1.6f), new Color(0.45f, 0.95f, 0.4f));
            marker.SetActive(false);
            driver.WorldChanged += _ => ClearSelection();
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

            if (mouse.leftButton.wasPressedThisFrame && !overUi)
            {
                dragging = true;
                dragStart = m;
            }
            if (dragging && mouse.leftButton.wasReleasedThisFrame)
            {
                dragging = false;
                if (!shift) ClearSelection();
                if ((m - dragStart).magnitude < DragThreshold) ClickSelect(m);
                else BoxSelect(dragStart, m);
            }

            if (mouse.rightButton.wasPressedThisFrame && !overUi && selected.Count > 0 && GroundPoint(m, out var point))
            {
                driver.Issue(SimCommand.Move(driver.LocalPlayer, selected, Visuals.ToSim(point)));
                markerPoint = point;
                markerTime = Time.unscaledTime;
            }

            if (keyboard != null)
            {
                if (keyboard.sKey.wasPressedThisFrame && selected.Count > 0)
                    driver.Issue(SimCommand.Stop(driver.LocalPlayer, selected));
                if (ctrl && keyboard.aKey.wasPressedThisFrame)
                {
                    ClearSelection();
                    foreach (var view in worldView.Views)
                        if (view.Unit.Owner == driver.LocalPlayer) Select(view);
                }
                if (keyboard.tabKey.wasPressedThisFrame)
                {
                    driver.LocalPlayer = (driver.LocalPlayer + 1) % SimWorld.PlayerCount;
                    ClearSelection();
                    GameLog.Write("Now controlling player " + driver.LocalPlayer);
                }
            }

            UpdateMarker();
        }

        void ClickSelect(Vector2 screen)
        {
            if (!GroundPoint(screen, out var point)) return;
            UnitView best = null;
            float bestDistance = float.MaxValue;
            foreach (var view in worldView.Views)
            {
                if (view.Unit.Owner != driver.LocalPlayer) continue;
                float reach = view.Unit.Type.Radius.ToFloat() + 1f;
                float d = Vector3.Distance(Flat(view.transform.position), point);
                if (d < reach && d < bestDistance) { best = view; bestDistance = d; }
            }
            if (best != null) Select(best);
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

        void ClearSelection()
        {
            foreach (int id in selected)
                if (worldView.TryGetView(id, out var view) && view != null) view.SetSelected(false);
            selected.Clear();
        }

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
            if (!dragging || Mouse.current == null) return;
            Vector2 now = Mouse.current.position.ReadValue();
            if ((now - dragStart).magnitude < DragThreshold) return;

            // GUI space has y pointing down.
            var r = Rect.MinMaxRect(Mathf.Min(dragStart.x, now.x), Screen.height - Mathf.Max(dragStart.y, now.y),
                                    Mathf.Max(dragStart.x, now.x), Screen.height - Mathf.Min(dragStart.y, now.y));
            var old = GUI.color;
            GUI.color = new Color(0.45f, 0.95f, 0.4f, 0.15f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = new Color(0.45f, 0.95f, 0.4f, 0.9f);
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, 1f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.yMax - 1f, r.width, 1f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.y, 1f, r.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.xMax - 1f, r.y, 1f, r.height), Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}

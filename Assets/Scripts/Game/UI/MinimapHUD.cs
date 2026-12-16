using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// Minimap in the bottom-right corner, north up.
    /// Shows the ground and ruins, fog of war, wrecks and gas deposits you've explored, your units and buildings,
    /// enemies you can see (enemy buildings stay marked once spotted), a red ping where you're being shot at,
    /// and the camera's view as an outline.
    /// Left-click or drag moves the camera. Right-click orders the selected units there, like right-clicking the ground.
    /// With attack-move armed (A), left-click attack-moves there instead.
    /// Only reads the simulation; every order goes through SelectionController and the normal command path.
    /// </summary>
    public class MinimapHUD : MonoBehaviour
    {
        public SimDriver driver;
        public SelectionController selection;
        public RtsCamera rtsCamera;
        public Camera cam;

        const float Margin = 10f;
        const float Border = 2f;

        static Rect frame;      // whole minimap including the border, GUI coordinates (y down)
        static bool visible;

        /// <summary>The minimap's size on screen, for laying out other panels around it.</summary>
        public static float Size => Mathf.Round(Mathf.Clamp(Screen.height * 0.24f, 150f, 280f));

        /// <summary>True if a screen point (Input System coordinates, y up) is over the minimap.</summary>
        public static bool ContainsScreenPoint(Vector2 p) => visible && frame.Contains(new Vector2(p.x, Screen.height - p.y));

        static readonly Color Ground = new Color(0.42f, 0.37f, 0.29f);
        static readonly Color RuinColor = new Color(0.22f, 0.2f, 0.18f);
        static readonly Color Unexplored = Color.black;
        static readonly Color ScrapColor = new Color(0.8f, 0.5f, 0.25f);
        static readonly Color GasColor = new Color(0.45f, 0.85f, 0.45f);
        static readonly Color IronColor = new Color(0.5f, 0.7f, 1f);
        static readonly Color RadioactiveColor = new Color(0.75f, 1f, 0.2f);
        static readonly Color PingColor = new Color(1f, 0.15f, 0.1f);
        static readonly Color ViewColor = new Color(1f, 1f, 1f, 0.9f);
        const float RememberedShade = 0.55f;

        Texture2D texture;
        Color32[] terrain, pixels;
        SimWorld builtFor;
        int drawnStamp = -1, drawnPlayer = -1;
        bool drawnFog;

        readonly HashSet<int> spottedBuildings = new HashSet<int>();
        readonly HashSet<int> selectedIds = new HashSet<int>();

        struct Ping { public Vector2 Pos; public float Time; }
        readonly List<Ping> pings = new List<Ping>();
        int lastShotTick;
        const float PingSeconds = 3f;

        bool draggingCamera;
        Material lineMaterial;

        void Start()
        {
            driver.WorldChanged += OnWorldChanged;
        }

        void OnDestroy()
        {
            if (driver != null) driver.WorldChanged -= OnWorldChanged;
        }

        void OnWorldChanged(SimWorld world)
        {
            spottedBuildings.Clear();
            pings.Clear();
            lastShotTick = world.Tick;
            draggingCamera = false;
            builtFor = null; // rebuild the texture on the next frame
        }

        bool Active => driver != null && driver.World != null;

        // ---------- Layout ----------

        Rect MapRect => new Rect(frame.x + Border, frame.y + Border, frame.width - 2f * Border, frame.height - 2f * Border);

        void Layout()
        {
            float s = Size;
            frame = new Rect(Screen.width - s - Margin, Screen.height - s - Margin, s, s);
        }

        // ---------- Input ----------

        void Update()
        {
            visible = Active;
            if (!Active) return;
            Layout();
            UpdatePings();

            var mouse = Mouse.current;
            if (mouse == null) return;
            Vector2 m = mouse.position.ReadValue();
            bool over = ContainsScreenPoint(m);
            var keyboard = Keyboard.current;
            bool shift = keyboard != null && keyboard.shiftKey.isPressed;

            if (mouse.leftButton.wasPressedThisFrame && over)
            {
                Vector3 point = ScreenToWorld(m);
                if (selection == null || !selection.MinimapLeftClick(point, shift)) draggingCamera = true;
            }
            if (!mouse.leftButton.isPressed) draggingCamera = false;
            if (draggingCamera && rtsCamera != null) rtsCamera.LookAt(ScreenToWorld(m));

            if (mouse.rightButton.wasPressedThisFrame && over && selection != null)
                selection.MinimapRightClick(ScreenToWorld(m), shift);
        }

        /// <summary>Input System screen point (y up) over the minimap to a ground point in the world (clamped to the map).</summary>
        Vector3 ScreenToWorld(Vector2 p)
        {
            var map = driver.World.Map;
            var r = MapRect;
            float u = Mathf.Clamp01((p.x - r.x) / r.width);
            float v = Mathf.Clamp01(((Screen.height - p.y) - r.y) / r.height);
            return new Vector3(u * map.WorldWidth.ToFloat(), 0f, (1f - v) * map.WorldHeight.ToFloat());
        }

        /// <summary>World ground point to a GUI point (y down) on the minimap.</summary>
        Vector2 WorldToGui(float wx, float wz)
        {
            var map = driver.World.Map;
            var r = MapRect;
            return new Vector2(r.x + wx / map.WorldWidth.ToFloat() * r.width,
                               r.yMax - wz / map.WorldHeight.ToFloat() * r.height);
        }

        Vector2 WorldToGui(FixVec2 p) => WorldToGui(p.X.ToFloat(), p.Y.ToFloat());

        // ---------- Attack pings ----------

        void UpdatePings()
        {
            var world = driver.World;
            int me = driver.LocalPlayer;
            foreach (var shot in world.RecentShots)
            {
                if (shot.Tick <= lastShotTick || shot.Owner == me) continue;
                Vector2 pos = new Vector2(shot.To.X.ToFloat(), shot.To.Y.ToFloat());
                bool near = false;
                foreach (var p in pings)
                    if ((p.Pos - pos).sqrMagnitude < 20f * 20f && Time.unscaledTime - p.Time < PingSeconds) { near = true; break; }
                if (!near) pings.Add(new Ping { Pos = pos, Time = Time.unscaledTime });
            }
            foreach (var shot in world.RecentShots) if (shot.Tick > lastShotTick) lastShotTick = shot.Tick;
            pings.RemoveAll(p => Time.unscaledTime - p.Time > PingSeconds);
        }

        // ---------- Background texture ----------

        void BuildTerrain(SimWorld world)
        {
            var map = world.Map;
            builtFor = world;
            if (texture == null || texture.width != map.Width || texture.height != map.Height)
            {
                if (texture != null) Destroy(texture);
                texture = new Texture2D(map.Width, map.Height, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp
                };
            }
            int n = map.Width * map.Height;
            terrain = new Color32[n];
            pixels = new Color32[n];
            Color32 ground = Ground;
            for (int i = 0; i < n; i++) terrain[i] = ground;
            // Hills: brown, paler the higher they are.
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                {
                    int e = map.ElevationAt(x, y);
                    if (e > 0) terrain[y * map.Width + x] = Color.Lerp(new Color(0.36f, 0.27f, 0.19f), new Color(0.6f, 0.5f, 0.38f), (e - 1) / (float)(MapGrid.MaxElevation - 1));
                }
            // (Ruins, wrecks and deposits are resource nodes, drawn as markers - so a salvaged ruin vanishes.)
            drawnStamp = -1;
        }

        void UpdateTexture()
        {
            var world = driver.World;
            if (builtFor != world) BuildTerrain(world);

            bool fog = FogOn(world);
            if (world.VisionStamp == drawnStamp && driver.LocalPlayer == drawnPlayer && fog == drawnFog) return;
            drawnStamp = world.VisionStamp;
            drawnPlayer = driver.LocalPlayer;
            drawnFog = fog;

            var map = world.Map;
            int p = driver.LocalPlayer;
            Color32 dark = Unexplored;
            for (int y = 0; y < map.Height; y++)
            {
                for (int x = 0; x < map.Width; x++)
                {
                    int i = y * map.Width + x;
                    if (!fog || world.IsVisible(p, x, y)) pixels[i] = terrain[i];
                    else if (world.IsExplored(p, x, y))
                    {
                        var c = terrain[i];
                        pixels[i] = new Color32((byte)(c.r * RememberedShade), (byte)(c.g * RememberedShade), (byte)(c.b * RememberedShade), 255);
                    }
                    else pixels[i] = dark;
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false);
        }

        bool FogOn(SimWorld world) => FogView.ShowFog && world.Setup.Scenario == Scenario.Sandbox;

        // ---------- Drawing ----------

        void OnGUI()
        {
            if (!Active) return;
            Layout();
            var world = driver.World;
            int me = driver.LocalPlayer;
            bool fog = FogOn(world);

            if (Event.current.type == EventType.Repaint) UpdateTexture();

            Fill(frame, new Color(0f, 0f, 0f, 0.85f));
            var r = MapRect;
            if (texture == null) return;
            GUI.DrawTexture(r, texture);

            GUI.BeginGroup(r); // clips markers that poke over the edge
            var origin = new Vector2(r.x, r.y);
            var map = world.Map;
            float tilePx = r.width / map.Width;

            // Resources: explored wrecks and salvage, and gas deposits.
            foreach (var node in world.Nodes)
            {
                if (!node.Endless && node.Amount <= 0) continue;
                if (fog && !world.IsExplored(me, node.X + node.Width / 2, node.Y + node.Height / 2)) continue;
                var c = WorldToGui(node.Center) - origin;
                if (node.Type.Key == "ruin")
                {
                    // A ruin: its footprint, in ruin grey.
                    float rw = tilePx * node.Width, rh = tilePx * node.Height;
                    Fill(new Rect(c.x - rw / 2f, c.y - rh / 2f, rw, rh), RuinColor);
                    continue;
                }
                float s = Mathf.Max(node.Type.HarvestedByWorkers ? 2f : 4f, tilePx * Mathf.Max(node.Width, node.Height));
                Fill(new Rect(c.x - s / 2f, c.y - s / 2f, s, s), node.Type.HarvestedByWorkers ? ScrapColor : node.Type.Key == "radioactive_site" ? RadioactiveColor : node.Resource == null ? IronColor : GasColor);
            }

            // Buildings: yours always; enemy ones once you've seen them.
            foreach (var b in world.Buildings)
            {
                if (!b.IsAlive) continue;
                if (b.Owner != me && fog && !spottedBuildings.Contains(b.Id))
                {
                    if (!world.IsVisible(me, b.Center)) continue;
                    spottedBuildings.Add(b.Id);
                }
                var c = WorldToGui(b.Center) - origin;
                float w = Mathf.Max(4f, tilePx * b.Width), h = Mathf.Max(4f, tilePx * b.Height);
                var color = Visuals.PlayerColor(b.Owner);
                if (!b.IsComplete) color = Color.Lerp(color, Color.black, 0.45f);
                Fill(new Rect(c.x - w / 2f - 1f, c.y - h / 2f - 1f, w + 2f, h + 2f), Color.black);
                Fill(new Rect(c.x - w / 2f, c.y - h / 2f, w, h), color);
            }

            // Units: yours (selected ones in white) and enemies you can see right now.
            selectedIds.Clear();
            if (selection != null) foreach (int id in selection.Selected) selectedIds.Add(id);
            float dot = Mathf.Max(3f, tilePx * 1.5f);
            foreach (var u in world.Units)
            {
                if (u.Owner != me && fog && !world.IsVisible(me, u.Position)) continue;
                var c = WorldToGui(u.Position) - origin;
                Fill(new Rect(c.x - dot / 2f, c.y - dot / 2f, dot, dot), selectedIds.Contains(u.Id) ? Color.white : Visuals.PlayerColor(u.Owner));
            }

            // Pings: a shrinking red square where enemies are shooting at you.
            foreach (var p in pings)
            {
                float age = (Time.unscaledTime - p.Time) / PingSeconds;
                if (Mathf.Repeat(age * 6f, 1f) > 0.7f) continue; // blink
                var c = WorldToGui(p.Pos.x, p.Pos.y) - origin;
                float s = Mathf.Lerp(26f, 8f, age);
                Outline(new Rect(c.x - s / 2f, c.y - s / 2f, s, s), PingColor, 2f);
            }
            GUI.EndGroup();

            DrawCameraView(r);
        }

        /// <summary>The camera's footprint on the ground: a trapezoid, rotated with the camera.</summary>
        void DrawCameraView(Rect r)
        {
            if (cam == null || Event.current.type != EventType.Repaint) return;
            var ground = new Plane(Vector3.up, Vector3.zero);
            var corners = new Vector2[4];
            Vector2[] viewport = { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            for (int i = 0; i < 4; i++)
            {
                var ray = cam.ViewportPointToRay(new Vector3(viewport[i].x, viewport[i].y, 0f));
                Vector3 hit = ground.Raycast(ray, out float d) && d < 2000f ? ray.GetPoint(d) : ray.GetPoint(600f);
                corners[i] = WorldToGui(hit.x, hit.z);
            }

            if (lineMaterial == null)
            {
                var shader = Shader.Find("Hidden/Internal-Colored");
                if (shader == null) return;
                lineMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                lineMaterial.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
                lineMaterial.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            }

            GL.PushMatrix();
            lineMaterial.SetPass(0);
            GL.LoadPixelMatrix(0f, Screen.width, Screen.height, 0f); // GUI coordinates: y down
            GL.Begin(GL.LINES);
            GL.Color(ViewColor);
            for (int i = 0; i < 4; i++)
            {
                Vector2 a = corners[i], b = corners[(i + 1) % 4];
                if (!Clip(ref a, ref b, r)) continue;
                GL.Vertex3(a.x, a.y, 0f);
                GL.Vertex3(b.x, b.y, 0f);
            }
            GL.End();
            GL.PopMatrix();
        }

        /// <summary>Liang–Barsky: trims the segment to the rectangle. False if nothing is left.</summary>
        static bool Clip(ref Vector2 a, ref Vector2 b, Rect r)
        {
            float t0 = 0f, t1 = 1f;
            Vector2 d = b - a;
            float[] p = { -d.x, d.x, -d.y, d.y };
            float[] q = { a.x - r.xMin, r.xMax - a.x, a.y - r.yMin, r.yMax - a.y };
            for (int i = 0; i < 4; i++)
            {
                if (Mathf.Approximately(p[i], 0f)) { if (q[i] < 0f) return false; continue; }
                float t = q[i] / p[i];
                if (p[i] < 0f) { if (t > t1) return false; if (t > t0) t0 = t; }
                else { if (t < t0) return false; if (t < t1) t1 = t; }
            }
            Vector2 start = a;
            a = start + d * t0;
            b = start + d * t1;
            return true;
        }

        static void Fill(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        static void Outline(Rect r, Color c, float t)
        {
            Fill(new Rect(r.x, r.y, r.width, t), c);
            Fill(new Rect(r.x, r.yMax - t, r.width, t), c);
            Fill(new Rect(r.x, r.y, t, r.height), c);
            Fill(new Rect(r.xMax - t, r.y, t, r.height), c);
        }
    }
}

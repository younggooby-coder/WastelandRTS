using System.Collections.Generic;
using UnityEngine;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// Small pictures of each unit type for the HUD. The first time a type (in a team colour) is asked for, a copy
    /// of a live unit's model is rendered once, off to the side of the world on its own layer, into a little texture
    /// that's kept for the rest of the match. Rendering happens in LateUpdate, never inside OnGUI; until a picture
    /// is ready Get returns null and the HUD draws a plain tile.
    /// </summary>
    public class UnitPortraits : MonoBehaviour
    {
        const int Layer = 31;
        const int Size = 160;   // the HUD shows these at up to ~180 px on big screens
        static readonly Vector3 Stage = new Vector3(0f, -1000f, 0f);
        static readonly Color Background = new Color(0.13f, 0.12f, 0.11f);

        static UnitPortraits instance;
        readonly Dictionary<string, Texture> done = new Dictionary<string, Texture>();
        readonly Dictionary<string, KeyValuePair<UnitArchetype, int>> pending = new Dictionary<string, KeyValuePair<UnitArchetype, int>>();
        // Buildings and lines (pipe, road, wall) for the scavenger's build menu.
        struct OtherRequest { public BuildingArchetype Building; public int Line; public int Owner; public SimWorld World; public SourceType Site; }
        readonly Dictionary<string, OtherRequest> pendingOther = new Dictionary<string, OtherRequest>();
        Camera cam;

        static string KeyOf(UnitArchetype type, int owner) => type.Key + "#" + owner;

        /// <summary>The picture for this unit's type and team, or null if it isn't rendered yet (it will be shortly).</summary>
        public static Texture Get(UnitView view) => view == null ? null : Get(view.Unit.Type, view.Unit.Owner);

        /// <summary>The picture of a unit type in a player's colour (no unit of it needs to exist).</summary>
        public static Texture Get(UnitArchetype type, int owner)
        {
            if (type == null) return null;
            if (instance == null)
            {
                instance = new GameObject("Unit portraits").AddComponent<UnitPortraits>();
                var main = Camera.main;
                if (main != null) main.cullingMask &= ~(1 << Layer); // the staging area never shows in the game view
            }
            string key = KeyOf(type, owner);
            if (instance.done.TryGetValue(key, out var tex)) return tex;
            instance.pending[key] = new KeyValuePair<UnitArchetype, int>(type, owner);
            return null;
        }

        static UnitPortraits Instance()
        {
            if (instance == null)
            {
                instance = new GameObject("Unit portraits").AddComponent<UnitPortraits>();
                var main = Camera.main;
                if (main != null) main.cullingMask &= ~(1 << Layer);
            }
            return instance;
        }

        /// <summary>The picture of a finished building of this type in a player's colour (null until rendered).</summary>
        public static Texture Get(BuildingArchetype type, int owner, SimWorld world)
        {
            if (type == null || world == null) return null;
            var me = Instance();
            string key = "b:" + type.Key + "#" + owner;
            if (me.done.TryGetValue(key, out var tex)) return tex;
            me.pendingOther[key] = new OtherRequest { Building = type, Owner = owner, World = world, Line = -1 };
            return null;
        }

        /// <summary>A picture of a strategic site (gas deposit, sulfur site, radioactive site), for the corner badge on
        /// the build tiles of buildings that go on one (null until rendered).</summary>
        public static Texture GetSite(SourceType site)
        {
            if (site == null) return null;
            var me = Instance();
            string key = "s:" + site.Key;
            if (me.done.TryGetValue(key, out var tex)) return tex;
            me.pendingOther[key] = new OtherRequest { Site = site, Line = -1 };
            return null;
        }

        /// <summary>The picture of a line type: 0 pipe, 1 road, 2 wall (null until rendered).</summary>
        public static Texture GetLine(int line)
        {
            var me = Instance();
            string key = "l:" + line;
            if (me.done.TryGetValue(key, out var tex)) return tex;
            me.pendingOther[key] = new OtherRequest { Line = line };
            return null;
        }

        void LateUpdate()
        {
            if (pending.Count > 0)
            {
                foreach (var kv in pending)
                    done[kv.Key] = Render(kv.Value.Key, kv.Value.Value);
                pending.Clear();
            }
            if (pendingOther.Count > 0)
            {
                foreach (var kv in pendingOther) done[kv.Key] = RenderOther(kv.Key, kv.Value);
                pendingOther.Clear();
            }
        }

        Texture RenderOther(string key, OtherRequest req)
        {
            var copy = new GameObject("Portrait model");
            copy.transform.SetPositionAndRotation(Stage, Quaternion.identity);
            if (req.Building != null)
            {
                // A finished stand-in of the building, built by its real view (never part of the game).
                var b = new SimBuilding(-1, req.Owner, req.Building, 0, 0) { IsComplete = true, Paid = true };
                var view = BuildingView.Create(b, req.World, copy.transform);
                view.enabled = false;
                view.transform.localPosition = Vector3.zero;
                foreach (var t in view.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Selection" || t.name == "Scaffold") t.gameObject.SetActive(false);
                return Shoot(copy, key, 30f, 0.72f);
            }
            if (req.Site != null)
            {
                // The site's own map model, full size (as on the map before sites shrank to one tile), close up.
                float w = 3f * MapGrid.TileSize.ToFloat();
                if (req.Site.Key == "radioactive_site") SiteModel.RadioactiveSite(copy.transform, w, w, 4242);
                else if (req.Site.Resource == null) SiteModel.SulfurSite(copy.transform, w, w, 4242);
                else SiteModel.GasDeposit(copy.transform, w, w, 4242);
                return Shoot(copy, key, 50f, 0.95f);
            }
            BuildLine(copy.transform, req.Line);
            return Shoot(copy, key, 38f, 0.8f);
        }

        /// <summary>Little scenes for the line types: a pipe run, a gravel road, a wall stretch.</summary>
        static void BuildLine(Transform root, int line)
        {
            var dirt = new Color(0.4f, 0.35f, 0.28f);
            Visuals.Shape(PrimitiveType.Cube, root, "Ground", new Vector3(0f, -0.05f, 0f), new Vector3(4.2f, 0.1f, 4.2f), dirt);
            if (line == 0)
            {
                var pipe = new Color(0.5f, 0.48f, 0.44f);
                var plate = new Color(0.34f, 0.33f, 0.31f);
                for (int i = -1; i <= 1; i++)
                    Visuals.Shape(PrimitiveType.Cube, root, "Plate", new Vector3(i * 1.4f, 0.04f, 0f), new Vector3(1.1f, 0.08f, 1.1f), plate);
                var run = Visuals.Shape(PrimitiveType.Cylinder, root, "Pipe", new Vector3(0f, 0.18f, 0f), new Vector3(0.42f, 2.1f, 0.42f), pipe);
                run.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                for (int i = -1; i <= 1; i += 2)
                {
                    var flange = Visuals.Shape(PrimitiveType.Cylinder, root, "Flange", new Vector3(i * 0.7f, 0.18f, 0f), new Vector3(0.6f, 0.06f, 0.6f), plate);
                    flange.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                }
                Visuals.Shape(PrimitiveType.Cube, root, "Stripe", new Vector3(0f, 0.41f, 0f), new Vector3(0.25f, 0.02f, 0.3f), new Color(0.95f, 0.75f, 0.2f));
            }
            else if (line == 1)
            {
                Visuals.Shape(PrimitiveType.Cube, root, "Road", new Vector3(0f, 0.01f, 0f), new Vector3(4.2f, 0.04f, 2.2f), new Color(0.58f, 0.5f, 0.4f));
                var rng = new System.Random(7);
                for (int i = 0; i < 26; i++)
                {
                    float x = (float)rng.NextDouble() * 4f - 2f, z = (float)rng.NextDouble() * 2f - 1f, sz = 0.1f + (float)rng.NextDouble() * 0.14f;
                    float g = 0.42f + (float)rng.NextDouble() * 0.25f;
                    Visuals.Shape(PrimitiveType.Cube, root, "Pebble", new Vector3(x, 0.05f, z), new Vector3(sz, sz * 0.6f, sz), new Color(g, g * 0.95f, g * 0.88f));
                }
                Visuals.Shape(PrimitiveType.Cube, root, "Rut", new Vector3(0f, 0.035f, 0.45f), new Vector3(4.2f, 0.01f, 0.22f), new Color(0.46f, 0.4f, 0.32f));
                Visuals.Shape(PrimitiveType.Cube, root, "Rut", new Vector3(0f, 0.035f, -0.45f), new Vector3(4.2f, 0.01f, 0.22f), new Color(0.46f, 0.4f, 0.32f));
            }
            else
            {
                var concrete = new Color(0.62f, 0.6f, 0.56f);
                var dark = new Color(0.45f, 0.43f, 0.4f);
                for (int i = -1; i <= 1; i++)
                {
                    Visuals.Shape(PrimitiveType.Cube, root, "Block", new Vector3(i * 1.32f, 0.75f, 0f), new Vector3(1.28f, 1.5f, 0.7f), concrete);
                    Visuals.Shape(PrimitiveType.Cube, root, "Cap", new Vector3(i * 1.32f, 1.55f, 0f), new Vector3(1.32f, 0.12f, 0.78f), dark);
                }
                Visuals.Shape(PrimitiveType.Cube, root, "Stripe", new Vector3(0f, 0.5f, -0.36f), new Vector3(3.9f, 0.18f, 0.02f), new Color(0.9f, 0.72f, 0.2f));
            }
        }

        Texture Render(UnitArchetype type, int owner)
        {
            var copy = new GameObject("Portrait model");
            copy.transform.SetPositionAndRotation(Stage, Quaternion.identity);
            UnitView.BuildBody(copy.transform, type, owner, out _, out _);
            foreach (var t in copy.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Ground marker" || t.name == "Cargo") t.gameObject.SetActive(false);
            }
            return Shoot(copy, KeyOf(type, owner), 28f, 0.78f);
        }

        /// <summary>Renders a staged model from a three-quarter view, framed to fit, then throws the model away.</summary>
        Texture Shoot(GameObject copy, string name, float pitch, float fit)
        {
            foreach (var t in copy.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;

            var bounds = new Bounds(Stage, Vector3.zero);
            bool first = true;
            foreach (var r in copy.GetComponentsInChildren<Renderer>())
            {
                if (first) { bounds = r.bounds; first = false; }
                else bounds.Encapsulate(r.bounds);
            }

            if (cam == null)
            {
                cam = new GameObject("Portrait camera").AddComponent<Camera>();
                cam.transform.SetParent(transform, false);
                cam.enabled = false;
                cam.orthographic = true;
                cam.cullingMask = 1 << Layer;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Background;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 60f;
            }
            // A three-quarter view from the front-left, like a unit card.
            cam.transform.rotation = Quaternion.Euler(pitch, 215f, 0f);
            cam.transform.position = bounds.center - cam.transform.forward * 40f;
            cam.farClipPlane = 100f;
            cam.orthographicSize = Mathf.Max(0.5f, bounds.extents.magnitude * fit);

            var rt = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "Portrait " + name };
            rt.Create();
            cam.targetTexture = rt;
            bool fog = RenderSettings.fog;
            RenderSettings.fog = false;
            cam.Render();
            RenderSettings.fog = fog;
            cam.targetTexture = null;

            copy.SetActive(false);
            Destroy(copy);
            return rt;
        }

        void OnDestroy()
        {
            foreach (var t in done.Values) if (t is RenderTexture rt) rt.Release();
            if (instance == this) instance = null;
        }
    }
}

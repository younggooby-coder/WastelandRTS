using System.Collections.Generic;
using UnityEngine;

namespace Wasteland
{
    /// <summary>
    /// See-through silhouettes for units hidden behind buildings. Buildings get an extra, invisible material that
    /// marks their pixels (XRayOccluder shader); units get an extra material that draws only where they're behind a
    /// marked pixel (XRaySilhouette shader): your own in your colour, everyone else's in red.
    /// The materials are appended to each renderer's list (Unity draws the mesh again with each extra material), so
    /// the model code doesn't need to know about any of this. Models that rebuild their parts are picked up by a
    /// periodic re-scan.
    /// </summary>
    public static class XRay
    {
        public static readonly Color EnemyColor = new Color(0.95f, 0.18f, 0.12f, 0.75f);

        static Material occluder;
        static readonly Dictionary<Color, Material> silhouettes = new Dictionary<Color, Material>();
        static bool failed;

        public static Material Occluder
        {
            get
            {
                if (occluder == null && !failed)
                {
                    var shader = Resources.Load<Shader>("Shaders/XRayOccluder");
                    if (shader == null || !shader.isSupported) { failed = true; return null; }
                    occluder = new Material(shader) { name = "X-ray occluder", renderQueue = 2010 };
                }
                return occluder;
            }
        }

        public static Material Silhouette(Color color)
        {
            if (failed) return null;
            if (silhouettes.TryGetValue(color, out var m) && m != null) return m;
            var shader = Resources.Load<Shader>("Shaders/XRaySilhouette");
            if (shader == null || !shader.isSupported) { failed = true; return null; }
            m = new Material(shader) { name = "X-ray silhouette", renderQueue = 3050 };
            m.SetColor("_Color", color);
            silhouettes[color] = m;
            return m;
        }

        /// <summary>The silhouette colour for a unit, as the local player sees it.</summary>
        public static Color ColorFor(int owner, int localPlayer)
        {
            if (owner == localPlayer || localPlayer < 0)
            {
                var c = Visuals.PlayerColor(owner);
                return new Color(Mathf.Min(1f, c.r * 1.25f), Mathf.Min(1f, c.g * 1.25f), Mathf.Min(1f, c.b * 1.25f), 0.75f);
            }
            return EnemyColor;
        }

        /// <summary>Appends 'extra' to every mesh renderer under 'root' that doesn't have it yet.</summary>
        internal static void Apply(Transform root, Material extra, List<MeshRenderer> scratch)
        {
            if (extra == null || root == null) return;
            root.GetComponentsInChildren(true, scratch);
            foreach (var r in scratch)
            {
                var mats = r.sharedMaterials;
                if (mats.Length > 0 && mats[mats.Length - 1] == extra) continue;
                bool has = false;
                foreach (var m in mats) if (m == extra) { has = true; break; }
                if (has) continue;
                var next = new Material[mats.Length + 1];
                mats.CopyTo(next, 0);
                next[mats.Length] = extra;
                r.sharedMaterials = next;
            }
        }
    }

    /// <summary>On a building view: marks its pixels so units behind it show through.</summary>
    public sealed class XRayOccluderMark : MonoBehaviour
    {
        readonly List<MeshRenderer> scratch = new List<MeshRenderer>();
        int lastCount = -1;
        float nextScan;

        void LateUpdate()
        {
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 0.5f;
            // Models swap parts (construction -> finished, animations add pieces): re-apply when the count changes.
            int count = CountRenderers();
            if (count == lastCount) return;
            lastCount = count;
            XRay.Apply(transform, XRay.Occluder, scratch);
        }

        int CountRenderers()
        {
            GetComponentsInChildren(true, scratch);
            return scratch.Count;
        }
    }

    /// <summary>On a unit view: draws the unit's model as a tinted silhouette wherever a building hides it.</summary>
    public sealed class XRayUnit : MonoBehaviour
    {
        public Transform Model;   // the unit's body (not its selection rings)
        public int Owner;
        public int LocalPlayer;

        readonly List<MeshRenderer> scratch = new List<MeshRenderer>();
        int lastCount = -1;
        float nextScan;

        void LateUpdate()
        {
            if (Model == null || Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 1f;
            Model.GetComponentsInChildren(true, scratch);
            if (scratch.Count == lastCount) return;
            lastCount = scratch.Count;
            XRay.Apply(Model, XRay.Silhouette(XRay.ColorFor(Owner, LocalPlayer)), scratch);
        }
    }
}

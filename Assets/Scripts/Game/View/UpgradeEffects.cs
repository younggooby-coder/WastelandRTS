using System.Collections.Generic;
using UnityEngine;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// What it looks like when a unit picks up upgrades from a Command HQ or Repair bay (about 1.6 s):
    ///   - a gold beam from the building to the unit, with a bright pulse running down it;
    ///   - a column of light rising off the unit, three gold chevrons climbing through it, and a ring at its feet;
    ///   - a floating label naming what it got ("+ Nitrous, Ballistics 2"), drifting up and fading.
    /// Everything follows the unit while it plays. Looks only.
    /// </summary>
    public sealed class UpgradeEffects
    {
        const float Seconds = 1.6f;
        static readonly Color Gold = new Color(1f, 0.82f, 0.3f), Pale = new Color(1f, 0.95f, 0.7f);

        sealed class Effect
        {
            public int UnitId, SourceId;
            public float Started;
            public GameObject Root;
            public Transform Beam, Pulse, Column, Ring, Label;
            public Transform[] Chevrons;
            public Material BeamMat, ColumnMat, RingMat, ChevronMat;
            public TextMesh Text;
        }

        readonly List<Effect> live = new List<Effect>();
        readonly Shader shader;
        readonly Font font;
        Mesh chevron;

        public UpgradeEffects()
        {
            shader = Shader.Find("Sprites/Default");
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        Material Mat(Color c, int queue)
        {
            var m = new Material(shader) { renderQueue = queue };
            m.color = c;
            return m;
        }

        Transform Prim(PrimitiveType type, Transform parent, string name, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            Object.Destroy(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(parent, false);
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }

        public void Spawn(SimWorld.UpgradeEvent e)
        {
            // One effect per unit at a time: a newer handout restarts it.
            for (int i = live.Count - 1; i >= 0; i--) if (live[i].UnitId == e.UnitId) { Object.Destroy(live[i].Root); live.RemoveAt(i); }
            var fx = new Effect { UnitId = e.UnitId, SourceId = e.SourceId, Started = Time.time };
            fx.Root = new GameObject("Upgrade effect");
            var root = fx.Root.transform;
            fx.BeamMat = Mat(Gold, 3090);
            fx.ColumnMat = Mat(Gold, 3091);
            fx.RingMat = Mat(Gold, 3092);
            fx.ChevronMat = Mat(Pale, 3093);
            fx.Beam = Prim(PrimitiveType.Cylinder, root, "Beam", fx.BeamMat);
            fx.Pulse = Prim(PrimitiveType.Sphere, root, "Beam pulse", fx.ChevronMat);
            fx.Column = Prim(PrimitiveType.Cylinder, root, "Light column", fx.ColumnMat);
            fx.Ring = Prim(PrimitiveType.Cylinder, root, "Ring", fx.RingMat);
            if (chevron == null) chevron = ChevronMesh();
            fx.Chevrons = new Transform[3];
            for (int i = 0; i < 3; i++)
            {
                var go = new GameObject("Chevron");
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = chevron;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = fx.ChevronMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                fx.Chevrons[i] = go.transform;
            }
            if (!string.IsNullOrEmpty(e.Gained))
            {
                var label = new GameObject("Upgrade label");
                label.transform.SetParent(root, false);
                var tm = label.AddComponent<TextMesh>();
                tm.font = font;
                tm.text = "+ " + e.Gained;
                tm.fontSize = 64;
                tm.characterSize = 0.07f;
                tm.anchor = TextAnchor.MiddleCenter;
                tm.alignment = TextAlignment.Center;
                tm.fontStyle = FontStyle.Bold;
                tm.color = Pale;
                label.GetComponent<MeshRenderer>().sharedMaterial = font.material;
                fx.Label = label.transform;
                fx.Text = tm;
            }
            live.Add(fx);
        }

        public void Update(SimWorld world)
        {
            var cam = Camera.main;
            for (int i = live.Count - 1; i >= 0; i--)
            {
                var fx = live[i];
                float t = (Time.time - fx.Started) / Seconds;
                if (t >= 1f || world == null || !world.TryGetUnit(fx.UnitId, out var u))
                {
                    Object.Destroy(fx.Root);
                    live.RemoveAt(i);
                    continue;
                }
                Vector3 feet = Visuals.ToWorld(u.Position, u.Type.Flying ? UnitView.FlyHeight - 0.6f : 0.05f);
                float fade = t < 0.75f ? 1f : 1f - (t - 0.75f) / 0.25f;

                // Beam from the building's top to the unit: bright at first, gone by half way; a pulse runs down it.
                bool beam = t < 0.5f && world.TryGetBuilding(fx.SourceId, out var src);
                fx.Beam.gameObject.SetActive(beam);
                fx.Pulse.gameObject.SetActive(beam);
                if (beam)
                {
                    world.TryGetBuilding(fx.SourceId, out src);
                    Vector3 from = Visuals.ToWorld(src.Center, 3.5f), to = feet + Vector3.up * 1.2f;
                    Vector3 d = to - from;
                    float len = d.magnitude;
                    fx.Beam.position = from + d * 0.5f;
                    fx.Beam.rotation = Quaternion.FromToRotation(Vector3.up, d.normalized);
                    float bw = Mathf.Lerp(0.22f, 0.05f, t / 0.5f);
                    fx.Beam.localScale = new Vector3(bw, len / 2f, bw);
                    fx.BeamMat.color = new Color(Gold.r, Gold.g, Gold.b, 0.75f * (1f - t / 0.5f));
                    float p = Mathf.Clamp01(t / 0.3f);
                    fx.Pulse.position = Vector3.Lerp(from, to, p);
                    fx.Pulse.localScale = Vector3.one * (0.5f * (1f - t / 0.5f) + 0.15f);
                }

                // Column of light rising off the unit.
                float rise = Mathf.Clamp01(t / 0.35f);
                float colH = Mathf.Lerp(0.2f, 3.2f, rise);
                fx.Column.position = feet + Vector3.up * colH / 2f;
                float colW = Mathf.Lerp(1.6f, 1.1f, rise) * (u.Type.Radius.ToFloat() + 0.4f);
                fx.Column.localScale = new Vector3(colW, colH / 2f, colW);
                fx.ColumnMat.color = new Color(Gold.r, Gold.g, Gold.b, 0.22f * fade);

                // Ring at its feet, opening out.
                float rr = Mathf.Lerp(0.6f, 2.4f, 1f - (1f - t) * (1f - t)) * (u.Type.Radius.ToFloat() + 0.5f);
                fx.Ring.position = feet + Vector3.up * 0.03f;
                fx.Ring.localScale = new Vector3(rr, 0.01f, rr);
                fx.RingMat.color = new Color(Gold.r, Gold.g, Gold.b, 0.4f * (1f - t));

                // Chevrons climbing through the column, facing the camera.
                for (int k = 0; k < fx.Chevrons.Length; k++)
                {
                    float c = Mathf.Repeat(t * 1.8f + k / 3f, 1f);
                    var ch = fx.Chevrons[k];
                    ch.position = feet + Vector3.up * (0.4f + c * 2.8f);
                    if (cam != null) ch.rotation = Quaternion.LookRotation(cam.transform.forward, Vector3.up);
                    ch.localScale = Vector3.one * (0.9f * Mathf.Sin(c * Mathf.PI)) * fade;
                }
                fx.ChevronMat.color = new Color(Pale.r, Pale.g, Pale.b, fade);

                // The label drifts up above the unit and fades, always facing the camera.
                if (fx.Label != null)
                {
                    fx.Label.position = feet + Vector3.up * (3.4f + t * 1.2f);
                    if (cam != null) fx.Label.rotation = Quaternion.LookRotation(cam.transform.forward, cam.transform.up);
                    float la = t < 0.1f ? t / 0.1f : fade;
                    fx.Text.color = new Color(Pale.r, Pale.g, Pale.b, la);
                    float scale = Mathf.Clamp(cam != null ? Vector3.Distance(cam.transform.position, feet) / 40f : 1f, 0.8f, 3f);
                    fx.Label.localScale = Vector3.one * scale;
                }
            }
        }

        public void Clear()
        {
            foreach (var fx in live) Object.Destroy(fx.Root);
            live.Clear();
        }

        /// <summary>An upward chevron "^" in the XY plane (faces the camera when rotated to its forward).</summary>
        static Mesh ChevronMesh()
        {
            const float w = 0.35f, h = 0.22f, thick = 0.09f;
            var m = new Mesh { name = "Upgrade chevron" };
            m.vertices = new[]
            {
                new Vector3(0f, h, 0f), new Vector3(-w, 0f, 0f), new Vector3(w, 0f, 0f),
                new Vector3(0f, h - thick * 1.6f, 0f), new Vector3(-w + thick, -thick * 0.2f, 0f), new Vector3(w - thick, -thick * 0.2f, 0f)
            };
            m.triangles = new[] { 0, 1, 3, 1, 4, 3, 0, 3, 2, 2, 3, 5, 0, 3, 1, 1, 3, 4, 0, 2, 3, 2, 5, 3 };
            var c = new Color[6]; for (int i = 0; i < 6; i++) c[i] = Color.white;
            m.colors = c;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}

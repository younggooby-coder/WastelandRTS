using UnityEngine;

namespace Wasteland
{
    /// <summary>
    /// The order marker where you click: flat on the ground, glowing, gone in about two thirds of a second.
    ///   Move (green; gold for work orders): a reticle closes in on the spot - an outer ring shrinks onto it with
    ///   four short ticks riding round it a quarter turn - then a bright dot blinks in the centre and a faint
    ///   shock ring runs out from it.
    ///   Attack (red): four corner brackets swing in a quarter turn and snap tight round the spot, a crosshair
    ///   draws across it, and the whole thing flashes once before fading.
    /// One instance per kind of use; Show restarts it.
    /// </summary>
    public sealed class ClickMarker
    {
        const float Duration = 0.65f;

        readonly Transform root;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        static readonly int ColorId = Shader.PropertyToID("_Color");

        // Move pieces
        readonly Transform outer, outerGlow, dot, dotGlow, shock;
        readonly Transform[] ticks = new Transform[4];
        // Attack pieces
        readonly Transform[] brackets = new Transform[4], bracketGlows = new Transform[4];
        readonly Transform crossA, crossB, crossGlowA, crossGlowB, centre;

        Vector3 point;
        Color color = Color.green;
        bool attack;
        float started = -10f;

        public ClickMarker()
        {
            root = new GameObject("Order marker").transform;
            var shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            var mat = new Material(shader) { name = "Order marker", renderQueue = 3100 };
            var glowMat = new Material(shader) { name = "Order marker glow", renderQueue = 3099 };

            outerGlow = Part("Reticle glow", Ring(0.78f, 1.2f, 56), glowMat);
            outer = Part("Reticle", Ring(0.92f, 1f, 56), mat);
            for (int i = 0; i < 4; i++) ticks[i] = Part("Tick", Quad(0.07f, 0.32f), mat);
            dotGlow = Part("Dot glow", Disc(0.42f, 24), glowMat);
            dot = Part("Dot", Disc(0.16f, 20), mat);
            shock = Part("Shock ring", Ring(0.94f, 1f, 56), glowMat);

            for (int i = 0; i < 4; i++)
            {
                bracketGlows[i] = Part("Bracket glow", Bracket(0.2f, 0.62f), glowMat);
                brackets[i] = Part("Bracket", Bracket(0.07f, 0.55f), mat);
            }
            crossGlowA = Part("Cross glow", Quad(0.22f, 1.5f), glowMat);
            crossGlowB = Part("Cross glow", Quad(0.22f, 1.5f), glowMat);
            crossA = Part("Cross", Quad(0.06f, 1.3f), mat);
            crossB = Part("Cross", Quad(0.06f, 1.3f), mat);
            centre = Part("Centre", Disc(0.12f, 16), mat);
            root.gameObject.SetActive(false);
        }

        Transform Part(string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }

        /// <summary>Shows the marker at a ground point. attack picks the bracket style (otherwise the reticle).</summary>
        public void Show(Vector3 at, Color c, bool attackStyle = false)
        {
            point = at + Vector3.up * 0.07f;
            color = c;
            attack = attackStyle;
            started = Time.unscaledTime;
            root.gameObject.SetActive(true);
            root.position = point;
            Update();
        }

        public void Update()
        {
            float t = (Time.unscaledTime - started) / Duration;
            if (t >= 1f) { if (root.gameObject.activeSelf) root.gameObject.SetActive(false); return; }
            root.position = point;
            var bright = Color.Lerp(color, Color.white, 0.4f);
            float fade = t < 0.7f ? 1f : 1f - (t - 0.7f) / 0.3f;
            SetActive(!attack, outer, outerGlow, dot, dotGlow, shock, ticks[0], ticks[1], ticks[2], ticks[3]);
            SetActive(attack, brackets[0], brackets[1], brackets[2], brackets[3], bracketGlows[0], bracketGlows[1], bracketGlows[2], bracketGlows[3],
                      crossA, crossB, crossGlowA, crossGlowB, centre);
            if (attack) AnimateAttack(t, bright, fade);
            else AnimateMove(t, bright, fade);
        }

        void AnimateMove(float t, Color bright, float fade)
        {
            // 0 - 0.45: the reticle closes in (ease-out) while the ticks ride a quarter turn round it.
            float close = Mathf.Clamp01(t / 0.45f);
            float e = 1f - (1f - close) * (1f - close) * (1f - close);
            float radius = Mathf.Lerp(1.45f, 0.42f, e);
            outer.localScale = outerGlow.localScale = new Vector3(radius, 1f, radius);
            Tint(outer, bright, fade * Mathf.Lerp(0.55f, 1f, e));
            Tint(outerGlow, color, fade * 0.3f);
            float spin = Mathf.Lerp(0f, 90f, e);
            for (int i = 0; i < 4; i++)
            {
                float ang = (45f + 90f * i + spin) * Mathf.Deg2Rad;
                var dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                ticks[i].localPosition = dir * (radius + 0.12f);
                ticks[i].localRotation = Quaternion.LookRotation(dir, Vector3.up);
                Tint(ticks[i], bright, fade);
            }
            // 0.4 on: the centre dot blinks in; 0.45 on: the shock ring runs out and fades.
            float d = Mathf.Clamp01((t - 0.4f) / 0.15f);
            float pop = d < 1f ? Mathf.Lerp(0.4f, 1.25f, d) : Mathf.Lerp(1.25f, 1f, Mathf.Clamp01((t - 0.55f) / 0.1f));
            dot.localScale = dotGlow.localScale = Vector3.one * pop;
            Tint(dot, bright, d * fade);
            Tint(dotGlow, color, d * fade * 0.45f);
            float s = Mathf.Clamp01((t - 0.45f) / 0.55f);
            float sr = Mathf.Lerp(0.4f, 1.6f, 1f - (1f - s) * (1f - s));
            shock.localScale = new Vector3(sr, 1f, sr);
            Tint(shock, bright, s > 0f ? (1f - s) * 0.7f : 0f);
        }

        void AnimateAttack(float t, Color bright, float fade)
        {
            // 0 - 0.35: brackets swing in a quarter turn and tighten; a small overshoot makes them snap.
            float a = Mathf.Clamp01(t / 0.35f);
            float e = 1f - (1f - a) * (1f - a);
            float snap = a < 1f ? Mathf.Lerp(1.6f, 0.52f, e) : 0.52f + 0.06f * Mathf.Sin(Mathf.Clamp01((t - 0.35f) / 0.15f) * Mathf.PI);
            float spin = Mathf.Lerp(-90f, 0f, e);
            for (int i = 0; i < 4; i++)
            {
                var rot = Quaternion.Euler(0f, 45f + 90f * i + spin, 0f);
                brackets[i].localPosition = bracketGlows[i].localPosition = rot * Vector3.forward * snap;
                brackets[i].localRotation = bracketGlows[i].localRotation = rot;
                Tint(brackets[i], bright, fade);
                Tint(bracketGlows[i], color, fade * 0.35f);
            }
            // 0.25 - 0.45: the crosshair draws out from the middle; 0.38 - 0.5: one bright flash.
            float c = Mathf.Clamp01((t - 0.25f) / 0.2f);
            float flash = t > 0.38f && t < 0.5f ? 1f - Mathf.Abs((t - 0.44f) / 0.06f) : 0f;
            var crossColor = Color.Lerp(bright, Color.white, Mathf.Clamp01(flash));
            crossA.localScale = crossB.localScale = crossGlowA.localScale = crossGlowB.localScale = new Vector3(1f, 1f, Mathf.Max(0.001f, c));
            crossA.localRotation = crossGlowA.localRotation = Quaternion.Euler(0f, 45f, 0f);
            crossB.localRotation = crossGlowB.localRotation = Quaternion.Euler(0f, -45f, 0f);
            Tint(crossA, crossColor, fade * c);
            Tint(crossB, crossColor, fade * c);
            Tint(crossGlowA, color, fade * c * (0.3f + 0.4f * Mathf.Clamp01(flash)));
            Tint(crossGlowB, color, fade * c * (0.3f + 0.4f * Mathf.Clamp01(flash)));
            centre.localScale = Vector3.one * (1f + 0.8f * Mathf.Clamp01(flash));
            Tint(centre, crossColor, fade * c);
        }

        static void SetActive(bool on, params Transform[] parts)
        {
            foreach (var p in parts) if (p.gameObject.activeSelf != on) p.gameObject.SetActive(on);
        }

        void Tint(Transform t, Color c, float alpha)
        {
            block.SetColor(ColorId, new Color(c.r, c.g, c.b, Mathf.Clamp01(alpha)));
            t.GetComponent<Renderer>().SetPropertyBlock(block);
        }

        // ---------- Flat meshes (XZ plane, facing up) ----------

        static Mesh Ring(float inner, float outer, int segments)
        {
            var m = new Mesh { name = "Marker ring" };
            var v = new Vector3[segments * 2];
            var tri = new int[segments * 6];
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                v[i * 2] = d * inner;
                v[i * 2 + 1] = d * outer;
                int n = (i + 1) % segments;
                tri[i * 6 + 0] = i * 2; tri[i * 6 + 1] = n * 2; tri[i * 6 + 2] = i * 2 + 1;
                tri[i * 6 + 3] = i * 2 + 1; tri[i * 6 + 4] = n * 2; tri[i * 6 + 5] = n * 2 + 1;
            }
            return Finish(m, v, tri);
        }

        static Mesh Disc(float radius, int segments)
        {
            var m = new Mesh { name = "Marker disc" };
            var v = new Vector3[segments + 1];
            var tri = new int[segments * 3];
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                v[i + 1] = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius;
                tri[i * 3] = 0; tri[i * 3 + 1] = (i + 1) % segments + 1; tri[i * 3 + 2] = i + 1;
            }
            return Finish(m, v, tri);
        }

        /// <summary>A flat bar along local Z from 0 to length (scaling Z grows it outward from the middle when centred).</summary>
        static Mesh Quad(float width, float length)
        {
            var m = new Mesh { name = "Marker bar" };
            float w = width / 2f, l = length / 2f;
            var v = new[] { new Vector3(-w, 0f, -l), new Vector3(w, 0f, -l), new Vector3(w, 0f, l), new Vector3(-w, 0f, l) };
            return Finish(m, v, new[] { 0, 2, 1, 0, 3, 2 });
        }

        /// <summary>An "L" corner bracket whose corner sits at the origin pointing +Z (arms run back along -X±).</summary>
        static Mesh Bracket(float thick, float arm)
        {
            var m = new Mesh { name = "Marker bracket" };
            // Two bars meeting at the origin, each at 45 degrees back from +Z.
            var a = Quaternion.Euler(0f, 135f, 0f) * Vector3.forward;
            var b = Quaternion.Euler(0f, -135f, 0f) * Vector3.forward;
            var na = Vector3.Cross(Vector3.up, a).normalized * thick / 2f;
            var nb = Vector3.Cross(Vector3.up, b).normalized * thick / 2f;
            var v = new[]
            {
                -na, na, a * arm + na, a * arm - na,
                -nb, nb, b * arm + nb, b * arm - nb
            };
            var tri = new[] { 0, 1, 2, 0, 2, 3, 4, 6, 5, 4, 7, 6, 0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7 }; // both faces
            return Finish(m, v, tri);
        }

        static Mesh Finish(Mesh m, Vector3[] v, int[] tri)
        {
            var c = new Color[v.Length];
            for (int i = 0; i < c.Length; i++) c[i] = Color.white;
            m.vertices = v;
            m.colors = c;
            m.triangles = tri;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}

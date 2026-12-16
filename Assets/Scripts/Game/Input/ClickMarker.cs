using UnityEngine;

namespace Wasteland
{
    /// <summary>
    /// The order marker where you click (League of Legends style): four glowing arrows start up in the air around
    /// the spot and slide down and inward, converging where the units are headed, while a ring on the ground
    /// tightens into the same point - then everything fades. Green for a move, red for an attack, and so on.
    /// The arrows always face the camera, so they read the same from any angle.
    /// </summary>
    public sealed class ClickMarker
    {
        // League-style: four glowing chevrons drop from above and snap together on the spot, then a small ripple
        // pops on the ground where they land. Quick (under half a second), bright, with a soft glow round each shape.
        const float Duration = 0.42f, Land = 0.55f;   // Land: share of the time the chevrons take to arrive
        const int Arrows = 4;

        readonly Transform root;
        readonly Transform[] arrows = new Transform[Arrows], glows = new Transform[Arrows];
        readonly Renderer[] arrowRenderers = new Renderer[Arrows], glowRenderers = new Renderer[Arrows];
        readonly Transform ring, ringGlow;
        readonly Renderer ringRenderer, ringGlowRenderer;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        static readonly int ColorId = Shader.PropertyToID("_Color");

        Vector3 point;
        Color color = Color.green;
        float started = -10f;

        public ClickMarker()
        {
            root = new GameObject("Order marker").transform;
            var shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            var mat = new Material(shader) { name = "Order marker", renderQueue = 3100 };
            var glowMat = new Material(shader) { name = "Order marker glow", renderQueue = 3099 };

            var chevron = ChevronMesh(0.055f);
            var chevronGlow = ChevronMesh(0.16f);
            for (int i = 0; i < Arrows; i++)
            {
                glows[i] = Part("Chevron glow", chevronGlow, glowMat, out glowRenderers[i]);
                arrows[i] = Part("Chevron", chevron, mat, out arrowRenderers[i]);
            }
            ringGlow = Part("Ripple glow", RingMesh(0.7f, 1.12f, 48), glowMat, out ringGlowRenderer);
            ring = Part("Ripple", RingMesh(0.9f, 1f, 48), mat, out ringRenderer);
            root.gameObject.SetActive(false);
        }

        Transform Part(string name, Mesh mesh, Material mat, out Renderer renderer)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            renderer = r;
            return go.transform;
        }

        public void Show(Vector3 at, Color c)
        {
            point = at;
            color = c;
            started = Time.unscaledTime;
            root.gameObject.SetActive(true);
            Update();
        }

        public void Update()
        {
            float t = (Time.unscaledTime - started) / Duration;
            if (t >= 1f) { if (root.gameObject.activeSelf) root.gameObject.SetActive(false); return; }

            var cam = Camera.main;
            Vector3 camFwd = cam != null ? cam.transform.forward : Vector3.down;
            Vector3 camUp = cam != null ? cam.transform.up : Vector3.forward;
            float spin = cam != null ? cam.transform.eulerAngles.y : 0f;
            var bright = Color.Lerp(color, Color.white, 0.35f);

            // Chevrons: fall in fast and snap together, then fade as they reach the ground.
            float a = Mathf.Clamp01(t / Land);
            float ease = 1f - (1f - a) * (1f - a);
            float chevronAlpha = a < 0.75f ? 1f : 1f - (a - 0.75f) / 0.25f;
            float radius = Mathf.Lerp(1.15f, 0.12f, ease);
            float height = Mathf.Lerp(2.1f, 0.15f, ease);
            float size = Mathf.Lerp(1.25f, 0.9f, ease);
            for (int i = 0; i < Arrows; i++)
            {
                float ang = (spin + 45f + 90f * i) * Mathf.Deg2Rad;
                Vector3 pos = point + new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang)) * radius + Vector3.up * height;
                Vector3 onScreen = Vector3.ProjectOnPlane(point - pos, camFwd);
                Vector3 up = onScreen.sqrMagnitude > 1e-6f ? -onScreen.normalized : camUp;
                var rot = Quaternion.LookRotation(camFwd, up);
                bool show = chevronAlpha > 0.01f;
                arrows[i].gameObject.SetActive(show);
                glows[i].gameObject.SetActive(show);
                if (!show) continue;
                arrows[i].SetPositionAndRotation(pos, rot);
                glows[i].SetPositionAndRotation(pos - camFwd * 0.01f, rot);
                arrows[i].localScale = glows[i].localScale = Vector3.one * size;
                Tint(arrowRenderers[i], bright, chevronAlpha);
                Tint(glowRenderers[i], color, chevronAlpha * 0.35f);
            }

            // Ripple: pops out on the ground as the chevrons land, then fades.
            float r = Mathf.Clamp01((t - Land * 0.8f) / (1f - Land * 0.8f));
            bool ripple = r > 0f;
            ring.gameObject.SetActive(ripple);
            ringGlow.gameObject.SetActive(ripple);
            if (ripple)
            {
                float rs = Mathf.Lerp(0.25f, 1.05f, 1f - (1f - r) * (1f - r));
                float ra = 1f - r;
                ring.SetPositionAndRotation(point + Vector3.up * 0.06f, Quaternion.identity);
                ringGlow.SetPositionAndRotation(point + Vector3.up * 0.055f, Quaternion.identity);
                ring.localScale = ringGlow.localScale = new Vector3(rs, 1f, rs);
                Tint(ringRenderer, bright, ra);
                Tint(ringGlowRenderer, color, ra * 0.3f);
            }
        }

        void Tint(Renderer r, Color c, float alpha)
        {
            block.SetColor(ColorId, new Color(c.r, c.g, c.b, alpha));
            r.SetPropertyBlock(block);
        }

        /// <summary>A chevron (a "V" pointing down local -Y, no shaft) with arms of the given thickness.</summary>
        static Mesh ChevronMesh(float thick)
        {
            // Outer V and inner V offset upward by the thickness: a solid chevron band.
            float w = 0.19f, h = 0.36f;   // a pointed arrowhead (about 55 degrees), so it still reads as a "V" when tilted
            var m = new Mesh { name = "Order chevron" };
            m.vertices = new[]
            {
                new Vector3(0f, -thick, 0f),          // 0 outer tip
                new Vector3(-w - thick, h, 0f),       // 1 outer left
                new Vector3(w + thick, h, 0f),        // 2 outer right
                new Vector3(0f, thick * 1.6f, 0f),    // 3 inner tip
                new Vector3(-w + thick * 0.4f, h + thick * 1.6f, 0f), // 4 inner left
                new Vector3(w - thick * 0.4f, h + thick * 1.6f, 0f)   // 5 inner right
            };
            m.triangles = new[] { 0, 1, 3, 1, 4, 3, 0, 3, 2, 2, 3, 5 };
            var c = new Color[6]; for (int i = 0; i < 6; i++) c[i] = Color.white;
            m.colors = c;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>A flat ring on the ground (XZ plane) between two radii.</summary>
        static Mesh RingMesh(float inner, float outer, int segments)
        {
            var m = new Mesh { name = "Order ring" };
            var v = new Vector3[segments * 2];
            var c = new Color[segments * 2];
            var tri = new int[segments * 6];
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                v[i * 2] = d * inner;
                v[i * 2 + 1] = d * outer;
                c[i * 2] = c[i * 2 + 1] = Color.white;
                int n = (i + 1) % segments;
                tri[i * 6 + 0] = i * 2; tri[i * 6 + 1] = n * 2; tri[i * 6 + 2] = i * 2 + 1;
                tri[i * 6 + 3] = i * 2 + 1; tri[i * 6 + 4] = n * 2; tri[i * 6 + 5] = n * 2 + 1;
            }
            m.vertices = v;
            m.colors = c;
            m.triangles = tri;
            m.RecalculateBounds();
            return m;
        }
    }
}

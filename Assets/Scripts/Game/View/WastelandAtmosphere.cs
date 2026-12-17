using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wasteland
{
    /// <summary>
    /// The air of the wasteland, view-only (never game state): pale ash and dust drifting with the wind round
    /// the camera's view of the ground (a few dim embers among it), 2-4 dust devils wandering the open map and
    /// fading out and back in elsewhere, a dull orange glow low along the map edges, and a far-off mushroom
    /// cloud on the horizon beyond the north edge. One root GameObject; destroy it (or the component's
    /// gameObject) on world change: OnDestroy frees the materials it made. Nothing casts or receives shadows,
    /// nothing has a collider. World units: the map spans x 0..mapWidth, z 0..mapHeight, ground at y 0; the
    /// root should sit at the world origin (parent at origin, unrotated).
    /// </summary>
    public sealed class WastelandAtmosphere : MonoBehaviour
    {
        const int FlakeCount = 96;
        const int DevilRings = 5;

        static readonly Color AshFlake = new Color(0.86f, 0.83f, 0.78f, 0.7f);
        static readonly Color DustFlake = new Color(0.58f, 0.54f, 0.48f, 0.55f);
        static readonly Color EmberFlake = new Color(1f, 0.5f, 0.15f, 0.85f);
        static readonly Color DevilDust = new Color(0.62f, 0.55f, 0.44f, 0.16f);
        static readonly Color HorizonGlow = new Color(0.95f, 0.45f, 0.15f, 1f);
        static readonly Color CloudDark = new Color(0.22f, 0.17f, 0.13f);
        static readonly Color CloudMid = new Color(0.31f, 0.24f, 0.18f);
        static readonly Color CloudGlow = new Color(1f, 0.5f, 0.18f, 0.45f);

        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        /// <summary>Horizontal wind direction (unit, y 0), also handy for tumbleweeds: same as WindFor(seed).</summary>
        public Vector3 Wind { get; private set; }

        /// <summary>The mushroom cloud's root (move or hide it if it sits badly for a map).</summary>
        public Transform MushroomCloud { get; private set; }

        float mapW, mapH;
        Camera cam;
        readonly List<Material> owned = new List<Material>();

        // Ash
        Transform[] flakes;
        Vector3[] flakePos, flakeVel, flakeEuler, flakeSpin;
        float[] flakePhase;

        // Dust devils
        sealed class Devil
        {
            public Transform root;
            public Transform[] rings;
            public Transform[] debris;
            public Material mat;
            public Vector3 pos;
            public float heading, turn, speed, life, age, size, spinSpeed, spin, fade, phase;
        }
        Devil[] devils;

        // Glow
        Material[] glowMats;
        Color[] glowBase;

        /// <summary>Wind direction for a seed (deterministic, so clutter can be laid out with the same wind).</summary>
        public static Vector3 WindFor(int seed)
        {
            var rnd = new System.Random(seed ^ 0x3c6ef37);
            float a = (float)rnd.NextDouble() * Mathf.PI * 2f;
            return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
        }

        public static WastelandAtmosphere Create(Transform parent, float mapWidth, float mapHeight, int seed)
        {
            var go = new GameObject("Wasteland atmosphere");
            if (parent != null) go.transform.SetParent(parent, false);
            var a = go.AddComponent<WastelandAtmosphere>();
            a.Build(Mathf.Max(8f, mapWidth), Mathf.Max(8f, mapHeight), seed);
            return a;
        }

        void Build(float w, float h, int seed)
        {
            mapW = w;
            mapH = h;
            Wind = WindFor(seed);
            var rnd = new System.Random(seed);
            BuildFlakes();
            BuildDevils(0, rnd);   // dust devils: switched off (the user didn't like them); the rnd call is kept so the rest stays the same
            rnd.Next(3);
            BuildHorizon(rnd);
        }

        // ---------------------------------------------------------------- ash in the air

        void BuildFlakes()
        {
            var root = new GameObject("Ash in the air").transform;
            root.SetParent(transform, false);
            Material ash = OwnedMaterial(AshFlake), dust = OwnedMaterial(DustFlake), ember = OwnedMaterial(EmberFlake);
            flakes = new Transform[FlakeCount];
            flakePos = new Vector3[FlakeCount];
            flakeVel = new Vector3[FlakeCount];
            flakeEuler = new Vector3[FlakeCount];
            flakeSpin = new Vector3[FlakeCount];
            flakePhase = new float[FlakeCount];
            Vector3 c = new Vector3(mapW * 0.5f, 0f, mapH * 0.5f);
            for (int i = 0; i < FlakeCount; i++)
            {
                Material m = i % 12 == 0 ? ember : i % 3 == 0 ? dust : ash;
                float s = i % 12 == 0 ? Random.Range(0.08f, 0.13f) : Random.Range(0.1f, 0.22f);
                var go = Prim(PrimitiveType.Quad, root, "Ash", new Vector3(s, s * Random.Range(0.6f, 1f), 1f), m);
                flakes[i] = go.transform;
                flakePos[i] = c + new Vector3(Random.Range(-20f, 20f), Random.Range(0.5f, 12f), Random.Range(-20f, 20f));
                float gust = Random.Range(0.6f, 1.5f);
                flakeVel[i] = Wind * gust + new Vector3(0f, -Random.Range(0.12f, 0.4f), 0f);
                flakeEuler[i] = new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), Random.Range(0f, 360f));
                flakeSpin[i] = new Vector3(Random.Range(-90f, 90f), Random.Range(-120f, 120f), Random.Range(-90f, 90f));
                flakePhase[i] = Random.Range(0f, 100f);
            }
        }

        void UpdateFlakes(float dt, float t)
        {
            // The box: around where the camera's view centre meets the ground, sized by camera height.
            Vector3 centre = new Vector3(mapW * 0.5f, 0f, mapH * 0.5f);
            float camY = 30f;
            if (cam != null)
            {
                Transform ct = cam.transform;
                camY = Mathf.Max(2f, ct.position.y);
                Vector3 f = ct.forward;
                if (f.y < -0.05f)
                {
                    float k = -ct.position.y / f.y;
                    centre = ct.position + f * k;
                }
                else centre = new Vector3(ct.position.x, 0f, ct.position.z);
                centre.y = 0f;
            }
            float hx = Mathf.Clamp(camY * 0.9f, 12f, 50f), hz = Mathf.Clamp(camY * 0.75f, 10f, 42f);
            float top = Mathf.Clamp(camY * 0.45f, 4f, 16f);

            for (int i = 0; i < FlakeCount; i++)
            {
                Vector3 p = flakePos[i];
                Vector3 v = flakeVel[i];
                float ph = flakePhase[i];
                p.x += (v.x + Mathf.Sin(t * 0.9f + ph) * 0.25f) * dt;
                p.z += (v.z + Mathf.Cos(t * 0.7f + ph) * 0.25f) * dt;
                p.y += (v.y + Mathf.Sin(t * 1.3f + ph * 2f) * 0.08f) * dt;

                // Wrap round the box so the density stays even as the camera moves.
                float dx = p.x - centre.x, dz = p.z - centre.z;
                if (dx > hx) p.x -= 2f * hx; else if (dx < -hx) p.x += 2f * hx;
                if (dz > hz) p.z -= 2f * hz; else if (dz < -hz) p.z += 2f * hz;
                if (p.x - centre.x > hx || p.x - centre.x < -hx) p.x = centre.x + Random.Range(-hx, hx);
                if (p.z - centre.z > hz || p.z - centre.z < -hz) p.z = centre.z + Random.Range(-hz, hz);
                if (p.y < 0.05f || p.y > top * 1.2f)
                {
                    p.y = Random.Range(top * 0.6f, top);
                    p.x = centre.x + Random.Range(-hx, hx);
                    p.z = centre.z + Random.Range(-hz, hz);
                }
                flakePos[i] = p;

                Vector3 e = flakeEuler[i] + flakeSpin[i] * dt;
                flakeEuler[i] = e;
                Transform tr = flakes[i];
                tr.SetPositionAndRotation(p, Quaternion.Euler(e));
            }
        }

        // ---------------------------------------------------------------- dust devils

        void BuildDevils(int count, System.Random rnd)
        {
            devils = new Devil[count];
            for (int i = 0; i < count; i++)
            {
                var d = new Devil();
                d.mat = OwnedMaterial(DevilDust);
                d.root = new GameObject("Dust devil").transform;
                d.root.SetParent(transform, false);
                d.size = 0.8f + (float)rnd.NextDouble() * 0.6f;
                d.rings = new Transform[DevilRings];
                for (int k = 0; k < DevilRings; k++)
                {
                    float dia = (0.5f + k * 0.5f) * d.size;
                    var go = Prim(PrimitiveType.Cylinder, d.root, "Swirl", new Vector3(dia, 0.55f * d.size, dia * 0.72f), d.mat);
                    d.rings[k] = go.transform;
                }
                // Base cloud of kicked-up dust.
                var cloud = Prim(PrimitiveType.Sphere, d.root, "Dust skirt", new Vector3(2.6f, 0.7f, 2.6f) * d.size, d.mat);
                cloud.transform.localPosition = new Vector3(0f, 0.1f, 0f);
                // Bits of grit whirling round (lit, so the spin reads).
                d.debris = new Transform[3];
                for (int k = 0; k < 3; k++)
                {
                    var bit = Prim(PrimitiveType.Cube, d.root, "Grit", Vector3.one * 0.12f, Visuals.MakeMaterial(new Color(0.3f, 0.27f, 0.22f)));
                    d.debris[k] = bit.transform;
                }
                d.spinSpeed = 220f + (float)rnd.NextDouble() * 160f;
                d.phase = (float)rnd.NextDouble() * 100f;
                Respawn(d, true);
                devils[i] = d;
            }
        }

        void Respawn(Devil d, bool first)
        {
            float m = Mathf.Min(8f, Mathf.Min(mapW, mapH) * 0.15f);
            d.pos = new Vector3(Random.Range(m, mapW - m), 0f, Random.Range(m, mapH - m));
            d.heading = Mathf.Atan2(Wind.x, Wind.z) * Mathf.Rad2Deg + Random.Range(-60f, 60f);
            d.turn = Random.Range(-15f, 15f);
            d.speed = Random.Range(0.8f, 1.6f);
            d.life = Random.Range(25f, 55f);
            d.age = first ? Random.Range(0f, d.life * 0.6f) : 0f;
            d.fade = 0f;
        }

        void UpdateDevils(float dt, float t)
        {
            for (int i = 0; i < devils.Length; i++)
            {
                var d = devils[i];
                d.age += dt;
                if (d.age > d.life + 3f) { Respawn(d, false); }

                // Wander: slowly turning heading, pushed along by the wind; bounce off the map edges.
                d.turn = Mathf.Clamp(d.turn + Mathf.Sin(t * 0.21f + d.phase) * 8f * dt, -25f, 25f);
                d.heading += d.turn * dt;
                float hr = d.heading * Mathf.Deg2Rad;
                Vector3 vel = new Vector3(Mathf.Sin(hr), 0f, Mathf.Cos(hr)) * d.speed + Wind * 0.4f;
                d.pos += vel * dt;
                if (d.pos.x < 2f || d.pos.x > mapW - 2f || d.pos.z < 2f || d.pos.z > mapH - 2f)
                {
                    d.heading += 180f;
                    d.pos.x = Mathf.Clamp(d.pos.x, 2f, mapW - 2f);
                    d.pos.z = Mathf.Clamp(d.pos.z, 2f, mapH - 2f);
                }

                // Fade in over 3 s, out over the last 3 s.
                float target = Mathf.Clamp01(Mathf.Min(d.age / 3f, (d.life + 3f - d.age) / 3f));
                d.fade = target;
                Color c = DevilDust;
                c.a *= d.fade;
                SetColor(d.mat, c);

                d.spin = Mathf.Repeat(d.spin + d.spinSpeed * dt, 360f);
                d.root.position = d.pos;
                float sz = d.size;
                for (int k = 0; k < DevilRings; k++)
                {
                    // Each ring higher, wider, swaying off-centre and spinning at its own rate.
                    float y = (0.4f + k * 1.0f) * sz;
                    float sway = k * 0.18f * sz;
                    Vector3 off = new Vector3(Mathf.Sin(t * 1.1f + k * 0.7f + d.phase) * sway, y, Mathf.Cos(t * 0.9f + k * 0.5f + d.phase) * sway);
                    Transform r = d.rings[k];
                    r.localPosition = off;
                    r.localRotation = Quaternion.Euler(Mathf.Sin(t + k) * 6f, d.spin * (1f + k * 0.15f), 0f);
                }
                for (int k = 0; k < d.debris.Length; k++)
                {
                    float a = (d.spin * 1.6f + k * 120f) * Mathf.Deg2Rad;
                    float y = (0.4f + Mathf.Repeat(t * 0.6f + k * 0.33f, 1f) * 3.2f) * sz;
                    float rad = (0.35f + y * 0.22f);
                    Transform b = d.debris[k];
                    b.localPosition = new Vector3(Mathf.Cos(a) * rad, y, Mathf.Sin(a) * rad);
                    b.localRotation = Quaternion.Euler(d.spin * 2f, d.spin, 0f);
                    b.localScale = Vector3.one * 0.12f * d.fade;
                }
            }
        }

        // ---------------------------------------------------------------- horizon

        void BuildHorizon(System.Random rnd)
        {
            var root = new GameObject("Horizon").transform;
            root.SetParent(transform, false);

            // Three stacked glow bands per edge, fading upward, standing well outside the map.
            float[] bandY0 = { 0f, 10f, 24f };
            float[] bandH = { 10f, 14f, 22f };
            float[] bandA = { 0.3f, 0.16f, 0.07f };
            glowMats = new Material[4];
            glowBase = new Color[4];
            for (int b = 0; b < 3; b++)
            {
                Color c = HorizonGlow;
                c.a = bandA[b];
                glowMats[b] = OwnedMaterial(c);
                glowBase[b] = c;
            }
            float m = 40f;
            for (int edge = 0; edge < 4; edge++)
            {
                bool ns = edge < 2;
                float len = (ns ? mapW : mapH) + 2f * m + 20f;
                Vector3 mid = edge == 0 ? new Vector3(mapW * 0.5f, 0f, mapH + m)
                            : edge == 1 ? new Vector3(mapW * 0.5f, 0f, -m)
                            : edge == 2 ? new Vector3(mapW + m, 0f, mapH * 0.5f)
                            : new Vector3(-m, 0f, mapH * 0.5f);
                for (int b = 0; b < 3; b++)
                {
                    var q = Prim(PrimitiveType.Quad, root, "Horizon glow", new Vector3(len, bandH[b], 1f), glowMats[b]);
                    q.transform.position = mid + new Vector3(0f, bandY0[b] + bandH[b] * 0.5f, 0f);
                    q.transform.rotation = Quaternion.Euler(0f, ns ? 0f : 90f, 0f);
                }
            }

            // Mushroom cloud far beyond the north edge, somewhere in the middle third.
            glowMats[3] = OwnedMaterial(CloudGlow);
            glowBase[3] = CloudGlow;
            var mc = new GameObject("Mushroom cloud").transform;
            mc.SetParent(root, false);
            float dist = Mathf.Max(mapW, mapH) * 0.35f + 45f;
            mc.position = new Vector3(mapW * (0.33f + (float)rnd.NextDouble() * 0.34f), 0f, mapH + dist);
            mc.rotation = Quaternion.Euler(0f, (float)rnd.NextDouble() * 360f, 0f);
            MushroomCloud = mc;

            Material dark = Visuals.MakeMaterial(CloudDark), midM = Visuals.MakeMaterial(CloudMid);
            Solid(PrimitiveType.Sphere, mc, "Dust skirt", new Vector3(0f, 0f, 0f), new Vector3(34f, 7f, 34f), dark);
            Solid(PrimitiveType.Cylinder, mc, "Stem", new Vector3(0f, 7f, 0f), new Vector3(9f, 7f, 9f), dark);
            Solid(PrimitiveType.Cylinder, mc, "Stem", new Vector3(0f, 20f, 0f), new Vector3(6.5f, 7f, 6.5f), dark);
            Solid(PrimitiveType.Cylinder, mc, "Stem", new Vector3(0f, 33f, 0f), new Vector3(7.5f, 7f, 7.5f), dark);
            Solid(PrimitiveType.Sphere, mc, "Condensation ring", new Vector3(0f, 19f, 0f), new Vector3(14f, 4f, 14f), midM);
            Solid(PrimitiveType.Sphere, mc, "Cap", new Vector3(0f, 46f, 0f), new Vector3(36f, 16f, 36f), midM);
            Solid(PrimitiveType.Sphere, mc, "Cap top", new Vector3(0f, 52f, 0f), new Vector3(26f, 15f, 26f), dark);
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI * 2f / 8f + (float)rnd.NextDouble() * 0.3f;
                float s = 9f + (float)rnd.NextDouble() * 4f;
                Solid(PrimitiveType.Sphere, mc, "Roll", new Vector3(Mathf.Cos(a) * 16f, 43f + (float)rnd.NextDouble() * 4f, Mathf.Sin(a) * 16f),
                    new Vector3(s, s * 0.75f, s), i % 2 == 0 ? dark : midM);
            }
            Prim(PrimitiveType.Sphere, mc, "Cap underglow", new Vector3(30f, 4f, 30f), glowMats[3]).transform.localPosition = new Vector3(0f, 40f, 0f);
            Prim(PrimitiveType.Sphere, mc, "Ground glow", new Vector3(20f, 5f, 20f), glowMats[3]).transform.localPosition = new Vector3(0f, 1f, 0f);
            Prim(PrimitiveType.Cylinder, mc, "Stem glow", new Vector3(10f, 6f, 10f), glowMats[3]).transform.localPosition = new Vector3(0f, 6f, 0f);
        }

        void UpdateGlow(float t)
        {
            float k = 0.85f + 0.15f * Mathf.Sin(t * 0.35f);
            for (int i = 0; i < glowMats.Length; i++)
            {
                Color c = glowBase[i];
                c.a *= i == 3 ? 0.8f + 0.2f * Mathf.Sin(t * 0.5f + 1f) : k;
                SetColor(glowMats[i], c);
            }
        }

        // ---------------------------------------------------------------- loop

        void Update()
        {
            if (cam == null) cam = Camera.main;
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            float t = Time.time;
            if (flakes != null) UpdateFlakes(dt, t);
            if (devils != null) UpdateDevils(dt, t);
            if (glowMats != null) UpdateGlow(t);
        }

        void OnDestroy()
        {
            for (int i = 0; i < owned.Count; i++)
                if (owned[i] != null) Destroy(owned[i]);
            owned.Clear();
        }

        // ---------------------------------------------------------------- helpers

        /// <summary>A see-through unlit material of its own (copied from ModelKit.Glow's shader), freed on destroy.</summary>
        Material OwnedMaterial(Color c)
        {
            var m = new Material(ModelKit.Glow(c));
            SetColor(m, c);
            owned.Add(m);
            return m;
        }

        static void SetColor(Material m, Color c)
        {
            if (m.HasProperty(ColorId)) m.SetColor(ColorId, c);
            if (m.HasProperty(BaseColorId)) m.SetColor(BaseColorId, c);
        }

        /// <summary>A primitive with no collider and no shadows, under parent at local origin, with the given material.</summary>
        static GameObject Prim(PrimitiveType type, Transform parent, string name, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col != null)
            {
                if (Application.isPlaying) Destroy(col);
                else DestroyImmediate(col);
            }
            go.transform.SetParent(parent, false);
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }

        static void Solid(PrimitiveType type, Transform parent, string name, Vector3 pos, Vector3 scale, Material mat)
            => Prim(type, parent, name, scale, mat).transform.localPosition = pos;
    }
}

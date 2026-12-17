using System.Collections.Generic;
using UnityEngine;
using static Wasteland.ModelKit;

namespace Wasteland
{
    /// <summary>
    /// Landscape clutter for the nuclear wasteland: rocks and boulders, blast craters, ash drifts, cracked dry mud
    /// and dry riverbeds, fused green glass, bones (and one giant mutant skeleton landmark), dead scrub and
    /// tumbleweeds. Purely visual: no colliders, nothing blocks units, buildings or vision. No living things.
    /// Deterministic: shapes come only from the seed via System.Random, never UnityEngine.Random, so every machine
    /// builds the same clutter. Every builder returns a root under parent at local (0,0,0), pivot on the (flat)
    /// ground. Everything but a rolling tumbleweed is static, so after positioning a caller may merge it with
    /// StaticBatchingUtility.Combine(root) (do not do that to a tumbleweed with a TumbleweedRoller).
    /// </summary>
    public static class ClutterLand
    {
        static readonly Color RockLight = new Color(0.47f, 0.44f, 0.4f);
        static readonly Color RockMid = new Color(0.37f, 0.35f, 0.32f);
        static readonly Color RockDark = new Color(0.26f, 0.25f, 0.23f);
        static readonly Color RockRust = new Color(0.43f, 0.33f, 0.25f);
        static readonly Color Dirt = new Color(0.4f, 0.36f, 0.29f);
        static readonly Color Scorch = new Color(0.13f, 0.12f, 0.11f);
        static readonly Color Soot = new Color(0.07f, 0.065f, 0.06f);
        static readonly Color CraterFloor = new Color(0.19f, 0.175f, 0.16f);
        static readonly Color RimEarth = new Color(0.34f, 0.31f, 0.27f);
        static readonly Color RimDark = new Color(0.24f, 0.22f, 0.2f);
        static readonly Color AshWhite = new Color(0.68f, 0.67f, 0.64f);
        static readonly Color AshPale = new Color(0.6f, 0.59f, 0.56f);
        static readonly Color AshMid = new Color(0.49f, 0.48f, 0.46f);
        static readonly Color Mud = new Color(0.66f, 0.6f, 0.5f);
        static readonly Color MudPale = new Color(0.74f, 0.69f, 0.59f);
        static readonly Color MudGap = new Color(0.27f, 0.23f, 0.19f);
        static readonly Color GlassDark = new Color(0.05f, 0.11f, 0.07f);
        static readonly Color GlassGreen = new Color(0.11f, 0.26f, 0.14f);
        static readonly Color GlassBright = new Color(0.28f, 0.47f, 0.27f);
        static readonly Color Bone = new Color(0.8f, 0.77f, 0.68f);
        static readonly Color BoneDark = new Color(0.63f, 0.59f, 0.51f);
        static readonly Color Horn = new Color(0.45f, 0.4f, 0.32f);
        static readonly Color BoneHole = new Color(0.1f, 0.09f, 0.08f);
        static readonly Color Twig = new Color(0.45f, 0.4f, 0.31f);
        static readonly Color TwigGrey = new Color(0.52f, 0.5f, 0.46f);
        static readonly Color TwigDark = new Color(0.3f, 0.26f, 0.2f);
        static readonly Color Ember = new Color(1f, 0.42f, 0.1f, 0.9f);
        static readonly Color EmberDim = new Color(0.75f, 0.2f, 0.05f, 0.55f);

        // ================================================================ rocks

        /// <summary>0 weathered boulder, 1 split boulder, 2 low rock shelf.</summary>
        public const int RockVariants = 3;

        /// <summary>One rock of the given variant (wrapped), randomly sized and turned by seed.</summary>
        public static Transform Rock(Transform parent, int variant, int seed)
        {
            var rnd = new System.Random(seed);
            return RockAt(parent, ((variant % RockVariants) + RockVariants) % RockVariants, rnd, Vector3.zero, R(rnd, 0.85f, 1.2f));
        }

        /// <summary>Angular weathered boulder, ~1-1.6 units across, up to ~1.2 tall. 4-6 primitives.</summary>
        public static Transform Boulder(Transform parent, int seed) => Rock(parent, 0, seed);

        /// <summary>Boulder cracked in two, the halves leaning apart, ~1.5-2 units across. 7-9 primitives.</summary>
        public static Transform SplitBoulder(Transform parent, int seed) => Rock(parent, 1, seed);

        /// <summary>Low stepped shelf of stone slabs with loose plates, ~2.5-3.5 units across, ~0.6 tall. 7-10 primitives.</summary>
        public static Transform RockShelf(Transform parent, int seed) => Rock(parent, 2, seed);

        /// <summary>
        /// A field of 2-8 mixed rocks (bigger in the middle) with loose stones on a gravel patch, within radius.
        /// density 0..1: how many rocks and how tightly packed. Roughly 20-85 primitives.
        /// </summary>
        public static Transform RockCluster(Transform parent, float radius, float density, int seed)
        {
            var rnd = new System.Random(seed);
            density = Mathf.Clamp01(density);
            radius = Mathf.Max(1.5f, radius);
            var root = Group(parent, "Rocks", Vector3.zero);
            Disc(root, "Gravel", Vector3.zero, radius * R(rnd, 2.0f, 2.3f), radius * R(rnd, 1.7f, 2.0f), 0.011f, R(rnd, 0f, 180f), Dirt);

            int rocks = Mathf.Clamp(Mathf.RoundToInt(2f + density * 6f + R(rnd, -1f, 1f)), 2, 8);
            float spacing = Mathf.Lerp(1.6f, 1.05f, density);
            var used = new List<Vector3>(16);
            for (int i = 0; i < rocks; i++)
            {
                if (!Place(rnd, radius, spacing, used, out var p)) continue;
                float rim = p.magnitude / radius;
                double v = rnd.NextDouble();
                int variant = i == 0 ? 0 : v < 0.55 ? 0 : v < 0.8 ? 1 : 2;
                RockAt(root, variant, rnd, p, R(rnd, 0.75f, 1.15f) * Mathf.Lerp(1.15f, 0.7f, rim));
            }
            int stones = 3 + Mathf.RoundToInt(density * 6f);
            for (int i = 0; i < stones; i++)
                Pebble(root, rnd, RandomIn(rnd, radius * 1.15f), R(rnd, 0.12f, 0.3f), RockColor(rnd));
            return root;
        }

        static Transform RockAt(Transform parent, int variant, System.Random rnd, Vector3 pos, float scale)
        {
            var t = Group(parent, variant == 0 ? "Boulder" : variant == 1 ? "Split boulder" : "Rock shelf", pos);
            t.localRotation = Quaternion.Euler(0f, R(rnd, 0f, 360f), 0f);
            t.localScale = Vector3.one * scale;
            switch (variant)
            {
                case 0: BoulderShape(t, rnd); break;
                case 1: SplitShape(t, rnd); break;
                default: ShelfShape(t, rnd); break;
            }
            return t;
        }

        static Color RockColor(System.Random rnd)
        {
            double v = rnd.NextDouble();
            return v < 0.4 ? RockMid : v < 0.7 ? RockLight : v < 0.88 ? RockDark : RockRust;
        }

        static void BoulderShape(Transform t, System.Random rnd)
        {
            Color c = RockColor(rnd), c2 = Shade(c, 0.85f);
            float s = R(rnd, 0.9f, 1.3f);
            Disc(t, "Dust", Vector3.zero, s * 1.9f, s * 1.6f, 0.013f, R(rnd, 0f, 180f), Dirt);
            Box(t, "Rock", new Vector3(0f, 0.32f * s, 0f), new Vector3(1.1f, 0.85f, 0.95f) * s, c,
                new Vector3(R(rnd, -14f, 14f), R(rnd, 0f, 90f), R(rnd, -14f, 14f)));
            Box(t, "Rock", new Vector3(R(rnd, -0.2f, 0.2f) * s, 0.28f * s, R(rnd, -0.2f, 0.2f) * s), new Vector3(0.85f, 0.7f, 0.8f) * s, c2,
                new Vector3(R(rnd, 20f, 40f), R(rnd, 0f, 360f), R(rnd, -25f, 25f)));
            Part(PrimitiveType.Sphere, t, "Rock", new Vector3(0f, 0.12f * s, 0f), new Vector3(1.15f, 0.6f, 1.0f) * s, c);
            if (rnd.NextDouble() < 0.6)
                Box(t, "Weathered top", new Vector3(R(rnd, -0.15f, 0.15f) * s, 0.72f * s, R(rnd, -0.15f, 0.15f) * s), new Vector3(0.5f, 0.22f, 0.45f) * s,
                    Shade(c, 1.12f), new Vector3(R(rnd, -10f, 10f), R(rnd, 0f, 360f), R(rnd, -10f, 10f)));
            if (rnd.NextDouble() < 0.5)
                Pebble(t, rnd, Dir(R(rnd, 0f, 360f), 90f) * 0.75f * s, R(rnd, 0.2f, 0.35f) * s, c2);
        }

        static void SplitShape(Transform t, System.Random rnd)
        {
            Color c = RockColor(rnd);
            float s = R(rnd, 1f, 1.3f), gap = R(rnd, 0.08f, 0.18f) * s, tilt = R(rnd, 6f, 14f);
            Disc(t, "Dust", Vector3.zero, s * 2.2f, s * 1.8f, 0.013f, R(rnd, 0f, 180f), Dirt);
            Box(t, "Crack shadow", new Vector3(0f, 0.02f, 0f), new Vector3(gap + 0.08f, 0.04f, 0.95f * s), Soot);
            for (int side = -1; side <= 1; side += 2)
            {
                Color hc = side < 0 ? c : Shade(c, 0.88f);
                // Rotation about z leans the top away from the crack (side -1 leans to -x).
                Box(t, "Half", new Vector3(side * (0.3f * s + gap * 0.5f), 0.36f * s, 0f), new Vector3(0.6f, 0.9f, 1.0f) * s, hc,
                    new Vector3(R(rnd, -5f, 5f), R(rnd, -6f, 6f), -side * tilt));
                Part(PrimitiveType.Sphere, t, "Rounded back", new Vector3(side * (0.5f * s + gap * 0.5f), 0.28f * s, 0f),
                    new Vector3(0.55f, 0.75f, 0.95f) * s, hc);
            }
            int chips = 2 + rnd.Next(2);
            for (int i = 0; i < chips; i++)
                Pebble(t, rnd, new Vector3(R(rnd, -0.3f, 0.3f) * s, 0f, (rnd.Next(2) == 0 ? -1f : 1f) * R(rnd, 0.6f, 0.85f) * s), R(rnd, 0.12f, 0.24f) * s, c);
        }

        static void ShelfShape(Transform t, System.Random rnd)
        {
            Color c = RockColor(rnd);
            float s = R(rnd, 1f, 1.3f);
            Disc(t, "Dust", Vector3.zero, s * 3.0f, s * 2.3f, 0.013f, 0f, Dirt);
            float y = 0f, w = 2.2f * s, d = 1.6f * s;
            Vector3 off = Vector3.zero;
            int layers = 3 + rnd.Next(2);
            for (int i = 0; i < layers; i++)
            {
                float h = R(rnd, 0.12f, 0.22f) * s;
                Box(t, "Slab", off + new Vector3(0f, y + h * 0.5f, 0f), new Vector3(w, h, d), i % 2 == 0 ? c : Shade(c, 0.88f),
                    new Vector3(R(rnd, -3f, 3f), R(rnd, -12f, 12f), R(rnd, -3f, 3f)));
                y += h;
                w *= R(rnd, 0.62f, 0.78f);
                d *= R(rnd, 0.65f, 0.8f);
                off += new Vector3(R(rnd, -0.25f, 0.25f) * s, 0f, R(rnd, -0.2f, 0.2f) * s);
            }
            int loose = 1 + rnd.Next(2);
            for (int i = 0; i < loose; i++)
            {
                float a = R(rnd, 0f, 360f);
                Box(t, "Loose slab", Dir(a, 90f) * R(rnd, 1.05f, 1.3f) * s + new Vector3(0f, 0.12f * s, 0f),
                    new Vector3(R(rnd, 0.4f, 0.7f), 0.1f, R(rnd, 0.3f, 0.5f)) * s, Shade(c, 0.92f), new Vector3(R(rnd, 15f, 35f), a, 0f));
            }
            for (int i = 0; i < 2; i++)
                Pebble(t, rnd, Dir(R(rnd, 0f, 360f), 90f) * R(rnd, 0.9f, 1.4f) * s, R(rnd, 0.12f, 0.22f) * s, c);
        }

        static void Pebble(Transform parent, System.Random rnd, Vector3 p, float size, Color color)
            => Box(parent, "Stone", new Vector3(p.x, size * 0.3f, p.z), new Vector3(size, size * R(rnd, 0.6f, 0.9f), size * R(rnd, 0.7f, 1f)), color,
                new Vector3(R(rnd, -25f, 25f), R(rnd, 0f, 360f), R(rnd, -25f, 25f)));

        // ================================================================ craters

        /// <summary>
        /// A blast crater (radius 1.5-7, sensibly 2-6): scorched ring, dark floor and pit (faked: no real hole), a
        /// raised broken earth rim with upturned slabs, cracks radiating out, rubble, and glowing embers in big
        /// ones (radius 4+). Footprint ~1.6x radius. Roughly 45-80 primitives.
        /// </summary>
        public static Transform Crater(Transform parent, float radius, int seed)
        {
            var rnd = new System.Random(seed);
            radius = Mathf.Clamp(radius, 1.5f, 7f);
            var root = Group(parent, "Crater", Vector3.zero);
            root.localRotation = Quaternion.Euler(0f, R(rnd, 0f, 360f), 0f);
            float hk = Mathf.Sqrt(radius / 3f);

            Disc(root, "Blast scorch", Vector3.zero, radius * R(rnd, 2.9f, 3.3f), radius * R(rnd, 2.6f, 3.0f), 0.011f, R(rnd, 0f, 180f), Scorch);
            Disc(root, "Floor", Vector3.zero, radius * 1.75f, radius * 1.65f, 0.019f, R(rnd, 0f, 180f), CraterFloor);
            Disc(root, "Pit", new Vector3(R(rnd, -0.1f, 0.1f) * radius, 0f, R(rnd, -0.1f, 0.1f) * radius), radius * 1.05f, radius * 0.95f, 0.026f,
                R(rnd, 0f, 180f), Soot);

            // Raised lip: tangential slabs round the pit, outer edge tilted down; a few gaps where it broke.
            int segs = Mathf.Clamp(Mathf.RoundToInt(10f + radius * 2f), 12, 22);
            float ringR = radius * 0.9f;
            for (int i = 0; i < segs; i++)
            {
                float a = i * 360f / segs + R(rnd, -6f, 6f);
                if (rnd.NextDouble() < 0.12) continue;
                float rr = ringR * R(rnd, 0.94f, 1.06f);
                float len = 2f * Mathf.PI * rr / segs * R(rnd, 1.05f, 1.3f);
                float h = R(rnd, 0.18f, 0.34f) * hk, w = R(rnd, 0.5f, 0.8f) * hk;
                Box(root, "Rim", Dir(a, 90f) * rr + new Vector3(0f, h * 0.3f, 0f), new Vector3(len, h, w), i % 3 == 0 ? RimDark : RimEarth,
                    new Vector3(R(rnd, 10f, 22f), a, R(rnd, -4f, 4f)));
            }

            // Broken rim chunks and upturned slabs of ground thrown outward.
            int chunks = Mathf.Clamp(Mathf.RoundToInt(4f + radius * 1.5f), 5, 13);
            for (int i = 0; i < chunks; i++)
            {
                float a = R(rnd, 0f, 360f);
                Vector3 p = Dir(a, 90f) * radius * R(rnd, 0.8f, 1.08f);
                if (rnd.NextDouble() < 0.3)
                    Box(root, "Upturned slab", p + new Vector3(0f, 0.15f * hk, 0f),
                        new Vector3(R(rnd, 0.5f, 0.9f) * hk, 0.08f, R(rnd, 0.4f, 0.7f) * hk), RimEarth, new Vector3(R(rnd, 30f, 60f), a, R(rnd, -10f, 10f)));
                else
                {
                    float sz = R(rnd, 0.25f, 0.55f) * hk;
                    double cv = rnd.NextDouble();
                    Box(root, "Rim chunk", p + new Vector3(0f, sz * 0.35f, 0f), new Vector3(sz, sz * R(rnd, 0.6f, 1f), sz * R(rnd, 0.7f, 1.1f)),
                        cv < 0.4 ? RockDark : cv < 0.7 ? Scorch : RimEarth, new Vector3(R(rnd, -30f, 30f), R(rnd, 0f, 360f), R(rnd, -30f, 30f)));
                }
            }

            // Cracks radiating out over the scorch, each with a kink.
            int cracks = 5 + rnd.Next(4) + (int)(radius * 0.5f);
            for (int i = 0; i < cracks; i++)
            {
                float a = i * 360f / cracks + R(rnd, -15f, 15f);
                Vector3 p0 = Dir(a, 90f) * radius * R(rnd, 0.85f, 1.0f);
                float len = radius * R(rnd, 0.45f, 0.9f);
                Vector3 p1 = p0 + Dir(a + R(rnd, -25f, 25f), 90f) * len * 0.5f;
                Vector3 p2 = p1 + Dir(a + R(rnd, -30f, 30f), 90f) * len * 0.5f;
                float cw = R(rnd, 0.05f, 0.1f) * hk;
                Strip(root, "Crack", p0, p1, cw, 0.042f, Soot);
                Strip(root, "Crack", p1, p2, cw * 0.6f, 0.042f, Soot);
            }

            // Rubble thrown out past the rim.
            int rubble = 4 + Mathf.RoundToInt(radius * 1.2f);
            for (int i = 0; i < rubble; i++)
                Pebble(root, rnd, Dir(R(rnd, 0f, 360f), 90f) * radius * R(rnd, 1.05f, 1.6f), R(rnd, 0.1f, 0.28f) * hk, rnd.NextDouble() < 0.5 ? RockDark : RimEarth);

            // Embers still smouldering in the pit of big craters.
            if (radius >= 4f)
            {
                Vector3 e = new Vector3(R(rnd, -0.25f, 0.25f) * radius, 0.03f, R(rnd, -0.25f, 0.25f) * radius);
                float es = radius * R(rnd, 0.3f, 0.45f);
                GlowPart(PrimitiveType.Sphere, root, "Ember glow", e, new Vector3(es * 1.6f, 0.04f, es * 1.3f), EmberDim);
                GlowPart(PrimitiveType.Sphere, root, "Ember", e + new Vector3(0f, 0.01f, 0f), new Vector3(es * 0.6f, 0.06f, es * 0.5f), Ember);
                for (int i = 0; i < 2; i++)
                    GlowPart(PrimitiveType.Sphere, root, "Spark", e + Dir(R(rnd, 0f, 360f), 90f) * es * R(rnd, 0.6f, 1.1f) + new Vector3(0f, 0.01f, 0f),
                        new Vector3(0.22f, 0.05f, 0.18f), Ember);
            }
            return root;
        }

        // ================================================================ ash drifts

        /// <summary>
        /// Soft grey ash heaped like dirty snow: wind-shaped mounds on a pale ash bed with a few charred bits poking
        /// out, within radius (0.8-8). Footprint ~1.05x radius. Roughly 8-26 primitives.
        /// </summary>
        public static Transform AshDrift(Transform parent, float radius, int seed)
        {
            var rnd = new System.Random(seed);
            radius = Mathf.Clamp(radius, 0.8f, 8f);
            var root = Group(parent, "Ash drift", Vector3.zero);
            float wind = R(rnd, 0f, 360f);
            Disc(root, "Ash bed", Vector3.zero, radius * 2.1f, radius * 1.7f, 0.012f, wind + R(rnd, -20f, 20f), AshMid);
            Disc(root, "Ash bed", RandomIn(rnd, radius * 0.35f), radius * 1.4f, radius * 1.1f, 0.02f, wind + R(rnd, -20f, 20f), AshPale);

            int mounds = Mathf.Clamp(Mathf.RoundToInt(3f + radius * 2f), 3, 16);
            float big = Mathf.Min(1.6f, 0.6f + radius * 0.25f);
            for (int i = 0; i < mounds; i++)
            {
                Vector3 p = i == 0 ? Vector3.zero : RandomIn(rnd, radius * 0.85f);
                float rim = p.magnitude / radius;
                float len = R(rnd, 0.9f, 1.8f) * Mathf.Lerp(1.2f, 0.6f, rim) * big;
                float w = len * R(rnd, 0.45f, 0.7f), h = R(rnd, 0.18f, 0.4f) * Mathf.Lerp(1f, 0.5f, rim) * Mathf.Min(1.3f, big);
                int ci = rnd.Next(3);
                // Sphere centred on the ground: the top half is the mound (h tall), long axis along the wind.
                Part(PrimitiveType.Sphere, root, "Drift", p, new Vector3(w, h * 2f, len), ci == 0 ? AshWhite : ci == 1 ? AshPale : AshMid,
                    new Vector3(0f, wind + R(rnd, -20f, 20f), 0f));
            }
            int bits = 1 + rnd.Next(2) + Mathf.RoundToInt(radius * 0.4f);
            for (int i = 0; i < bits && i < 5; i++)
            {
                Vector3 p = RandomIn(rnd, radius * 0.9f);
                Box(root, "Charred bit", new Vector3(p.x, 0.06f, p.z), new Vector3(R(rnd, 0.06f, 0.1f), R(rnd, 0.06f, 0.1f), R(rnd, 0.3f, 0.6f)), Soot,
                    new Vector3(R(rnd, -25f, 25f), R(rnd, 0f, 360f), 0f));
            }
            return root;
        }

        // ================================================================ cracked mud

        /// <summary>
        /// A dried lake bed: pale curled mud plates with dark gaps between, thinning toward the edge, within radius
        /// (1-9). Flat (plates ~0.04-0.08 above ground). Footprint ~radius. Roughly 30-70 primitives.
        /// </summary>
        public static Transform CrackedGround(Transform parent, float radius, int seed)
        {
            var rnd = new System.Random(seed);
            radius = Mathf.Clamp(radius, 1f, 9f);
            var root = Group(parent, "Cracked ground", Vector3.zero);
            root.localRotation = Quaternion.Euler(0f, R(rnd, 0f, 360f), 0f);
            Disc(root, "Mud gaps", Vector3.zero, radius * 2f, radius * R(rnd, 1.75f, 2f), 0.012f, 0f, MudGap);

            float cell = Mathf.Max(0.55f, radius / 4.2f);
            int n = Mathf.CeilToInt(radius / cell);
            for (int gz = -n - 1; gz <= n + 1; gz++)
                for (int gx = -n - 1; gx <= n + 1; gx++)
                {
                    // Offset rows (hex-like), jittered.
                    Vector3 c = new Vector3((gx + ((gz & 1) != 0 ? 0.5f : 0f)) * cell, 0f, gz * cell * 0.87f);
                    c += new Vector3(R(rnd, -0.15f, 0.15f) * cell, 0f, R(rnd, -0.15f, 0.15f) * cell);
                    float rim = c.magnitude / radius;
                    if (rim > R(rnd, 0.85f, 1f)) continue;
                    if (rim > 0.75f && rnd.NextDouble() < 0.35) continue;
                    MudPlate(root, rnd, c, cell * R(rnd, 0.74f, 0.88f) * Mathf.Lerp(1f, 0.75f, rim * rim));
                }
            return root;
        }

        /// <summary>
        /// A dry, cracked riverbed winding along +Z, centred on the pivot (spans z -length/2..+length/2): dark silt
        /// channel, cracked mud plates, sandy banks and stones. length 4-60, width 1.5-10. Footprint length x
        /// (width + meander ~1.2x width). Roughly 50-115 primitives (fewer for short/narrow beds).
        /// </summary>
        public static Transform DryRiverbed(Transform parent, float length, float width, int seed)
        {
            var rnd = new System.Random(seed);
            length = Mathf.Clamp(length, 4f, 60f);
            width = Mathf.Clamp(width, 1.5f, 10f);
            var root = Group(parent, "Dry riverbed", Vector3.zero);
            float amp = width * R(rnd, 0.3f, 0.6f), freq = 2f * Mathf.PI * R(rnd, 0.5f, 1.1f) / length;
            float ph = R(rnd, 0f, 6.28f), ph2 = R(rnd, 0f, 6.28f), half = length * 0.5f;

            // Channel and banks: flat strips following the meander (alternating heights so overlaps never flicker).
            int segs = Mathf.Clamp(Mathf.CeilToInt(length / 2.5f), 2, 16);
            for (int i = 0; i < segs; i++)
            {
                float z0 = -half + length * i / segs, z1 = -half + length * (i + 1) / segs;
                Vector3 a = new Vector3(RiverX(z0, amp, freq, ph), 0f, z0), b = new Vector3(RiverX(z1, amp, freq, ph), 0f, z1);
                Vector3 ext = (b - a).normalized * 0.3f;
                float w = RiverW((z0 + z1) * 0.5f, width, freq, ph2);
                Strip(root, "Channel", a - ext, b + ext, w, 0.012f + (i % 2) * 0.003f, MudGap);
                Vector3 across = new Vector3((b - a).z, 0f, -(b - a).x).normalized;
                for (int side = -1; side <= 1; side += 2)
                    Strip(root, "Bank", a - ext + across * side * (w * 0.5f + 0.15f), b + ext + across * side * (w * 0.5f + 0.15f),
                        R(rnd, 0.45f, 0.8f), 0.016f + (i % 2) * 0.003f, Dirt);
            }

            // Cracked plates on the bed.
            float cell = Mathf.Max(0.6f, Mathf.Sqrt(length * width / 55f));
            int nz = Mathf.Max(1, Mathf.FloorToInt(length / cell)), nx = Mathf.Max(1, Mathf.FloorToInt(width / cell));
            for (int iz = 0; iz < nz; iz++)
                for (int ix = 0; ix < nx; ix++)
                {
                    float z = -half + (iz + 0.5f) * length / nz + R(rnd, -0.15f, 0.15f) * cell;
                    float u = (ix + 0.5f) / nx - 0.5f + R(rnd, -0.1f, 0.1f) / nx;
                    float w = RiverW(z, width, freq, ph2);
                    if (Mathf.Abs(u) > 0.38f && rnd.NextDouble() < 0.4) continue;
                    MudPlate(root, rnd, new Vector3(RiverX(z, amp, freq, ph) + u * w * 0.92f, 0f, z), cell * R(rnd, 0.72f, 0.86f));
                }

            // Stones along the banks.
            int stones = Mathf.Clamp(Mathf.RoundToInt(length / 4f), 2, 12);
            for (int i = 0; i < stones; i++)
            {
                float z = R(rnd, -half, half);
                float side = rnd.Next(2) == 0 ? -1f : 1f;
                Pebble(root, rnd, new Vector3(RiverX(z, amp, freq, ph) + side * (RiverW(z, width, freq, ph2) * 0.5f + R(rnd, 0.1f, 0.6f)), 0f, z),
                    R(rnd, 0.15f, 0.4f), RockColor(rnd));
            }
            return root;
        }

        /// <summary>DryRiverbed with a seeded width of 2.5-5 (for line placement that only gives a length).</summary>
        public static Transform DryRiverbed(Transform parent, float length, int seed)
            => DryRiverbed(parent, length, 2.5f + (float)new System.Random(seed ^ 0x2f6b1).NextDouble() * 2.5f, seed);

        static float RiverX(float z, float amp, float freq, float ph) => amp * Mathf.Sin(z * freq + ph);
        static float RiverW(float z, float width, float freq, float ph2) => width * (0.85f + 0.15f * Mathf.Sin(z * freq * 2.3f + ph2));

        /// <summary>One dried mud plate (sometimes curled up a little); tops at different heights so overlaps never flicker.</summary>
        static void MudPlate(Transform parent, System.Random rnd, Vector3 c, float size)
        {
            bool curled = rnd.NextDouble() < 0.2;
            float th = R(rnd, 0.03f, 0.05f);
            Box(parent, "Mud plate", new Vector3(c.x, th * 0.5f + R(rnd, 0.005f, 0.03f), c.z), new Vector3(size, th, size * R(rnd, 0.75f, 1f)),
                rnd.NextDouble() < 0.55 ? Mud : MudPale,
                new Vector3(curled ? R(rnd, -9f, 9f) : R(rnd, -2f, 2f), R(rnd, 0f, 360f), curled ? R(rnd, -9f, 9f) : R(rnd, -2f, 2f)));
        }

        // ================================================================ fused glass

        static readonly Dictionary<Color, Material> glossy = new Dictionary<Color, Material>();

        /// <summary>A shiny copy of the shared lit material in this colour (cached per colour).</summary>
        static Material Glossy(Color c)
        {
            if (glossy.TryGetValue(c, out var m) && m != null) return m;
            m = new Material(Visuals.MakeMaterial(c));
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.88f);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.88f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0.05f);
            glossy[c] = m;
            return m;
        }

        static GameObject GlossPart(PrimitiveType type, Transform parent, string name, Vector3 pos, Vector3 scale, Color color, Vector3 euler)
        {
            var go = Part(type, parent, name, pos, scale, color, euler);
            go.GetComponent<Renderer>().sharedMaterial = Glossy(color);
            return go;
        }

        /// <summary>
        /// Trinitite: glossy green-black puddles of sand melted to glass, on a scorch mark, with brighter green
        /// streaks, a few jagged frozen splashes and bubble pits, within radius (0.6-6). Footprint ~1.2x radius.
        /// Roughly 8-30 primitives.
        /// </summary>
        public static Transform FusedGlass(Transform parent, float radius, int seed)
        {
            var rnd = new System.Random(seed);
            radius = Mathf.Clamp(radius, 0.6f, 6f);
            var root = Group(parent, "Fused glass", Vector3.zero);
            Disc(root, "Scorch", Vector3.zero, radius * 2.4f, radius * 2.1f, 0.011f, R(rnd, 0f, 180f), Scorch);

            int blobs = Mathf.Clamp(Mathf.RoundToInt(3f + radius * 2.5f), 3, 16);
            float big = Mathf.Min(1.8f, 0.5f + radius * 0.35f);
            for (int i = 0; i < blobs; i++)
            {
                Vector3 p = i == 0 ? Vector3.zero : RandomIn(rnd, radius * 0.75f);
                float rim = p.magnitude / radius;
                float sx = R(rnd, 0.7f, 1.4f) * Mathf.Lerp(1.3f, 0.6f, rim) * big, sz = sx * R(rnd, 0.55f, 1f);
                GlossPart(PrimitiveType.Sphere, root, "Glass", p, new Vector3(sx, R(rnd, 0.05f, 0.12f), sz), i % 3 == 0 ? GlassGreen : GlassDark,
                    new Vector3(0f, R(rnd, 0f, 180f), 0f));
            }
            int streaks = 1 + Mathf.Min(3, Mathf.RoundToInt(radius));
            for (int i = 0; i < streaks; i++)
            {
                Vector3 p = RandomIn(rnd, radius * 0.6f);
                float l = R(rnd, 0.3f, 0.7f) * big;
                GlossPart(PrimitiveType.Sphere, root, "Glass streak", p + new Vector3(0f, 0.02f, 0f), new Vector3(l * 0.35f, 0.1f, l), GlassBright,
                    new Vector3(0f, R(rnd, 0f, 180f), 0f));
            }
            int shards = rnd.Next(2) + Mathf.Min(3, Mathf.RoundToInt(radius * 0.6f));
            for (int i = 0; i < shards; i++)
            {
                Vector3 p = RandomIn(rnd, radius * 0.7f);
                float h = R(rnd, 0.15f, 0.35f);
                GlossPart(PrimitiveType.Cube, root, "Frozen splash", p + new Vector3(0f, h * 0.35f, 0f), new Vector3(R(rnd, 0.12f, 0.25f), h, 0.04f),
                    GlassGreen, new Vector3(R(rnd, -30f, 30f), R(rnd, 0f, 360f), R(rnd, -30f, 30f)));
            }
            int pits = 1 + rnd.Next(3);
            for (int i = 0; i < pits; i++)
            {
                Vector3 p = RandomIn(rnd, radius * 0.6f);
                Part(PrimitiveType.Sphere, root, "Bubble pit", p + new Vector3(0f, 0.03f, 0f), new Vector3(0.14f, 0.07f, 0.14f), Soot);
            }
            return root;
        }

        // ================================================================ bones

        /// <summary>
        /// A dead beast's remains: a horned cattle skull, a collapsed ribcage on its spine and a few scattered long
        /// bones on a dust patch. Footprint radius ~1.4. Roughly 28-38 primitives.
        /// </summary>
        public static Transform BonePile(Transform parent, int seed)
        {
            var rnd = new System.Random(seed);
            var root = Group(parent, "Bones", Vector3.zero);
            root.localRotation = Quaternion.Euler(0f, R(rnd, 0f, 360f), 0f);
            Disc(root, "Dust", Vector3.zero, R(rnd, 2.4f, 3f), R(rnd, 2f, 2.4f), 0.012f, R(rnd, 0f, 180f), Dirt);

            // Ribcage: spine on the ground along x, ribs arching up and out, some missing.
            Vector3 rc = new Vector3(R(rnd, -0.3f, 0.1f), 0f, R(rnd, 0.1f, 0.4f));
            float spine = R(rnd, 1.1f, 1.4f);
            Limb(root, rc + new Vector3(-spine * 0.5f, 0.07f, 0f), rc + new Vector3(spine * 0.5f, 0.09f, 0f), 0.09f, BoneDark, true);
            int ribs = 3 + rnd.Next(3);
            for (int i = 0; i < ribs; i++)
            {
                float x = rc.x - spine * 0.38f + i * spine * 0.76f / (ribs - 1);
                float mid = 1f - Mathf.Abs(i - (ribs - 1) * 0.5f) / ribs * 0.8f;
                for (int side = -1; side <= 1; side += 2)
                {
                    if (rnd.NextDouble() < 0.25) continue;
                    float h = R(rnd, 0.3f, 0.45f) * mid, w = R(rnd, 0.3f, 0.42f) * mid;
                    Vector3 a = new Vector3(x, 0.09f, rc.z);
                    Vector3 b = new Vector3(x + R(rnd, -0.04f, 0.04f), h, rc.z + side * w * 0.6f);
                    Vector3 c = new Vector3(x + R(rnd, -0.12f, 0.02f), 0.02f, rc.z + side * w * R(rnd, 1.05f, 1.25f));
                    Limb(root, a, b, 0.045f, Bone, false);
                    if (rnd.NextDouble() < 0.8) Limb(root, b, c, 0.04f, Bone, false);
                }
            }

            // Cattle skull lying a little rolled over.
            var skull = Group(root, "Skull", new Vector3(R(rnd, 0.6f, 0.9f), 0f, R(rnd, -0.7f, -0.4f)));
            skull.localRotation = Quaternion.Euler(R(rnd, -5f, 5f), R(rnd, 0f, 360f), R(rnd, -15f, 15f));
            Box(skull, "Cranium", new Vector3(0f, 0.13f, 0f), new Vector3(0.32f, 0.22f, 0.3f), Bone);
            Box(skull, "Snout", new Vector3(0f, 0.09f, 0.31f), new Vector3(0.2f, 0.14f, 0.42f), Bone, new Vector3(8f, 0f, 0f));
            Box(skull, "Nose", new Vector3(0f, 0.055f, 0.52f), new Vector3(0.16f, 0.1f, 0.1f), BoneDark);
            for (int side = -1; side <= 1; side += 2)
            {
                Part(PrimitiveType.Sphere, skull, "Eye socket", new Vector3(side * 0.13f, 0.17f, 0.13f), new Vector3(0.09f, 0.08f, 0.08f), BoneHole);
                Vector3 h0 = new Vector3(side * 0.15f, 0.2f, -0.05f), h1 = new Vector3(side * 0.42f, 0.23f, -0.02f);
                Vector3 h2 = new Vector3(side * R(rnd, 0.52f, 0.6f), R(rnd, 0.36f, 0.45f), R(rnd, 0.05f, 0.14f));
                Limb(skull, h0, h1, 0.07f, Horn, true);
                Limb(skull, h1, h2, 0.045f, Horn, true);
            }

            // Scattered long bones and fragments.
            int longs = 2 + rnd.Next(2);
            for (int i = 0; i < longs; i++)
            {
                Vector3 p = Dir(R(rnd, 0f, 360f), 90f) * R(rnd, 0.6f, 1.2f);
                float yaw = R(rnd, 0f, 360f), len = R(rnd, 0.4f, 0.65f);
                Vector3 a = p - Dir(yaw, 90f) * len * 0.5f + new Vector3(0f, 0.04f, 0f), b = p + Dir(yaw, 90f) * len * 0.5f + new Vector3(0f, 0.04f, 0f);
                Limb(root, a, b, 0.05f, Bone, true);
                Part(PrimitiveType.Sphere, root, "Knuckle", a, new Vector3(0.1f, 0.08f, 0.1f), BoneDark);
                if (i == 0) Part(PrimitiveType.Sphere, root, "Knuckle", b, new Vector3(0.09f, 0.07f, 0.09f), BoneDark);
            }
            int bits = 1 + rnd.Next(2);
            for (int i = 0; i < bits; i++)
                Pebble(root, rnd, Dir(R(rnd, 0f, 360f), 90f) * R(rnd, 0.4f, 1.3f), R(rnd, 0.08f, 0.14f), Bone);
            return root;
        }

        /// <summary>
        /// Landmark: the half-buried skeleton of a huge mutant beast, ~12.5-14 long (along local +Z, skull at +Z)
        /// and ~6.5 wide: a spine rising out of the sand over a ribcage arching ~4-5 tall into the ground, a
        /// three-eyed skull with tusks and swept horns, sand heaps and a few loose bones. Footprint radius ~7.
        /// Roughly 95-110 primitives.
        /// </summary>
        public static Transform GiantSkeleton(Transform parent, int seed)
        {
            var rnd = new System.Random(seed);
            var root = Group(parent, "Giant skeleton", Vector3.zero);
            root.localRotation = Quaternion.Euler(0f, R(rnd, 0f, 360f), 0f);
            var t = Group(root, "Body", Vector3.zero);
            t.localScale = Vector3.one * R(rnd, 0.84f, 0.92f);

            Disc(t, "Sand", new Vector3(0f, 0f, -0.5f), 9f, 15f, 0.012f, 0f, Dirt);
            Disc(t, "Ash", new Vector3(R(rnd, -0.6f, 0.6f), 0f, R(rnd, -1f, 1f)), 6.5f, 10f, 0.02f, R(rnd, -8f, 8f), AshMid);
            // Sand heaped over the tail and the buried ends of the ribs.
            Part(PrimitiveType.Sphere, t, "Sand heap", new Vector3(R(rnd, -0.5f, 0.5f), 0f, -6.3f), new Vector3(2.6f, 1.2f, 3.4f), Dirt);
            for (int i = 0; i < 4; i++)
            {
                float side = i % 2 == 0 ? -1f : 1f;
                Part(PrimitiveType.Sphere, t, "Sand heap", new Vector3(side * R(rnd, 2.3f, 3.2f), 0f, R(rnd, -3.8f, 1.6f)),
                    new Vector3(R(rnd, 1.6f, 2.6f), R(rnd, 0.6f, 1.1f), R(rnd, 2.2f, 3.6f)), i < 2 ? Dirt : AshMid, new Vector3(0f, R(rnd, -20f, 20f), 0f));
            }

            // Spine: out of the sand at the tail, over the ribcage, down the neck to the skull.
            const int V = 13;
            float wob = R(rnd, 0f, 6.28f);
            var sp = new Vector3[V];
            for (int i = 0; i < V; i++)
            {
                float z = Mathf.Lerp(-7f, 4.2f, i / (float)(V - 1));
                sp[i] = new Vector3(Mathf.Sin(z * 0.35f + wob) * 0.3f, SpineY(z), z);
            }
            for (int i = 0; i < V - 1; i++)
            {
                float mid = 1f - Mathf.Abs(i - V * 0.45f) / V;
                Limb(t, Vector3.Lerp(sp[i], sp[i + 1], 0.08f), Vector3.Lerp(sp[i], sp[i + 1], 0.92f), 0.48f * mid + 0.12f, i % 2 == 0 ? Bone : BoneDark, false);
                if (sp[i].z > -4.2f && sp[i].z < 2.2f)
                    Limb(t, sp[i], sp[i] + new Vector3(0f, R(rnd, 0.45f, 0.7f), -0.2f), 0.13f, BoneDark, false);
            }

            // Ribs: 8 pairs of half-ellipse arches from the spine down into the sand, swept back; a few broken.
            const int NR = 8;
            for (int r = 0; r < NR; r++)
            {
                float f = r / (float)(NR - 1);
                float z = Mathf.Lerp(-3.4f, 1.3f, f);
                float top = SpineY(z) - 0.15f;
                float w = 2.5f + Mathf.Sin(f * Mathf.PI) * 0.7f;
                float sx = Mathf.Sin(z * 0.35f + wob) * 0.3f;
                for (int side = -1; side <= 1; side += 2)
                {
                    int segsOn = rnd.NextDouble() < 0.15 ? 2 : 3;
                    Vector3 prev = new Vector3(sx, top, z);
                    for (int k = 1; k <= segsOn; k++)
                    {
                        float phi = k * 33f * Mathf.Deg2Rad;
                        if (k == segsOn && segsOn == 2) phi = 52f * Mathf.Deg2Rad;
                        Vector3 q = new Vector3(sx + side * w * Mathf.Sin(phi), top * Mathf.Cos(phi), z - 0.5f * Mathf.Sin(phi));
                        Limb(t, prev, q, 0.27f - k * 0.04f, (r + k) % 3 == 0 ? BoneDark : Bone, true);
                        prev = q;
                    }
                }
            }

            // Skull lying on the ground at the end of the neck, a little turned and rolled, half sunk.
            var skull = Group(t, "Skull", new Vector3(sp[V - 1].x, -0.1f, 5.5f));
            skull.localRotation = Quaternion.Euler(R(rnd, -6f, 3f), R(rnd, -25f, 25f), R(rnd, -12f, 12f));
            Box(skull, "Cranium", new Vector3(0f, 0.55f, -0.2f), new Vector3(1.6f, 1.2f, 1.7f), Bone, new Vector3(R(rnd, -8f, 0f), 0f, 0f));
            Box(skull, "Brow", new Vector3(0f, 1.05f, 0.5f), new Vector3(1.8f, 0.3f, 0.4f), BoneDark);
            Box(skull, "Upper jaw", new Vector3(0f, 0.45f, 1.4f), new Vector3(1.0f, 0.6f, 2.0f), Bone, new Vector3(6f, 0f, 0f));
            Box(skull, "Lower jaw", new Vector3(0f, 0.05f, 1.3f), new Vector3(0.9f, 0.3f, 1.8f), BoneDark, new Vector3(-10f, 0f, 0f));
            Part(PrimitiveType.Sphere, skull, "Third eye", new Vector3(0f, 1.12f, 0.05f), new Vector3(0.34f, 0.2f, 0.3f), BoneHole);
            for (int side = -1; side <= 1; side += 2)
            {
                Part(PrimitiveType.Sphere, skull, "Eye socket", new Vector3(side * 0.62f, 0.8f, 0.45f), new Vector3(0.45f, 0.4f, 0.4f), BoneHole);
                Box(skull, "Nostril", new Vector3(side * 0.22f, 0.76f, 2.3f), new Vector3(0.16f, 0.08f, 0.22f), BoneHole, new Vector3(6f, 0f, 0f));
                // Tusk curving forward and down.
                Vector3 k0 = new Vector3(side * 0.45f, 0.35f, 2.1f), k1 = new Vector3(side * 0.7f, 0.2f, 2.8f), k2 = new Vector3(side * 0.62f, 0.5f, 3.3f);
                Limb(skull, k0, k1, 0.2f, Bone, true);
                Limb(skull, k1, k2, 0.13f, BoneDark, true);
                Box(skull, "Fang", new Vector3(side * 0.38f, 0.12f, 1.75f), new Vector3(0.1f, 0.35f, 0.1f), Bone);
                Box(skull, "Fang", new Vector3(side * 0.36f, 0.14f, 1.3f), new Vector3(0.09f, 0.3f, 0.09f), Bone);
                // Horn swept back and up.
                Vector3 h0 = new Vector3(side * 0.6f, 1.0f, -0.6f), h1 = new Vector3(side * 1.25f, 1.45f, -1.3f);
                Vector3 h2 = new Vector3(side * 1.6f, 2.3f, -1.8f), h3 = new Vector3(side * R(rnd, 1.45f, 1.75f), R(rnd, 3.0f, 3.4f), R(rnd, -1.7f, -1.3f));
                Limb(skull, h0, h1, 0.34f, Horn, true);
                Limb(skull, h1, h2, 0.25f, Horn, true);
                Limb(skull, h2, h3, 0.15f, Horn, true);
            }
            Limb(skull, new Vector3(0f, 1.1f, -0.7f), new Vector3(0f, 1.7f, -1.2f), 0.2f, Horn, true); // broken middle horn

            // Loose bones: a fallen rib and a leg bone half buried beside the body.
            float fs = rnd.Next(2) == 0 ? -1f : 1f;
            Vector3 fa = new Vector3(fs * R(rnd, 3.6f, 4.4f), 0.1f, R(rnd, -2f, 1f));
            Limb(t, fa, fa + new Vector3(fs * 0.6f, 0f, 1.6f), 0.2f, BoneDark, true);
            Limb(t, fa + new Vector3(fs * 0.6f, 0f, 1.6f), fa + new Vector3(fs * 0.4f, 0f, 2.8f), 0.16f, BoneDark, true);
            Vector3 la = new Vector3(-fs * R(rnd, 3.8f, 4.6f), 0.05f, R(rnd, -5f, -3f)), lb = la + new Vector3(-fs * 0.8f, 0.5f, 2.2f);
            Limb(t, la, lb, 0.32f, Bone, true);
            Part(PrimitiveType.Sphere, t, "Joint", lb, new Vector3(0.6f, 0.5f, 0.6f), BoneDark);
            for (int i = 0; i < 2; i++)
                Pebble(t, rnd, Dir(R(rnd, 0f, 360f), 90f) * R(rnd, 4.5f, 6f), R(rnd, 0.3f, 0.5f), BoneDark);
            return root;
        }

        /// <summary>Height of the giant skeleton's spine along z: buried tail, arched back, neck dropping to the skull.</summary>
        static float SpineY(float z)
        {
            if (z < -3.5f) return Mathf.Lerp(-0.3f, 3.6f, Mathf.SmoothStep(0f, 1f, (z + 7f) / 3.5f));
            if (z < 1.5f) return 3.6f + Mathf.Sin((z + 3.5f) / 5f * Mathf.PI) * 0.8f;
            return Mathf.Lerp(3.6f, 0.9f, (z - 1.5f) / 2.7f);
        }

        // ================================================================ scrub

        /// <summary>One low dead bush of spiky dry twigs, ~0.7-1.3 across, ~0.5 tall. 6-13 primitives.</summary>
        public static Transform DeadBush(Transform parent, int seed)
        {
            var rnd = new System.Random(seed);
            return Bush(parent, rnd, Vector3.zero, R(rnd, 0.85f, 1.2f));
        }

        /// <summary>
        /// A patch of 3-9 dead bushes (bigger in the middle) on a dry dirt patch within radius. density 0..1: how
        /// many bushes and how tightly packed. Roughly 25-110 primitives.
        /// </summary>
        public static Transform ScrubPatch(Transform parent, float radius, float density, int seed)
        {
            var rnd = new System.Random(seed);
            density = Mathf.Clamp01(density);
            radius = Mathf.Max(1f, radius);
            var root = Group(parent, "Scrub", Vector3.zero);
            Disc(root, "Dry dirt", Vector3.zero, radius * R(rnd, 2f, 2.3f), radius * R(rnd, 1.7f, 2f), 0.012f, R(rnd, 0f, 180f), Dirt);
            int bushes = Mathf.Clamp(Mathf.RoundToInt(3f + density * 6f + R(rnd, -1f, 1f)), 3, 9);
            float spacing = Mathf.Lerp(0.95f, 0.6f, density);
            var used = new List<Vector3>(12);
            for (int i = 0; i < bushes; i++)
            {
                if (!Place(rnd, radius, spacing, used, out var p)) continue;
                Bush(root, rnd, p, R(rnd, 0.8f, 1.2f) * Mathf.Lerp(1.1f, 0.7f, p.magnitude / radius));
            }
            return root;
        }

        static Transform Bush(Transform parent, System.Random rnd, Vector3 pos, float scale)
        {
            var t = Group(parent, "Dead bush", pos);
            t.localRotation = Quaternion.Euler(0f, R(rnd, 0f, 360f), 0f);
            t.localScale = Vector3.one * scale;
            double cv = rnd.NextDouble();
            Color c = cv < 0.45 ? Twig : cv < 0.8 ? TwigGrey : TwigDark;
            Color tip = c == Twig ? TwigGrey : Twig;
            Part(PrimitiveType.Sphere, t, "Crown", Vector3.zero, new Vector3(0.22f, 0.12f, 0.22f), TwigDark);
            int n = 4 + rnd.Next(3);
            float y0 = R(rnd, 0f, 360f);
            for (int i = 0; i < n; i++)
            {
                float yaw = y0 + i * 360f / n + R(rnd, -20f, 20f), tilt = R(rnd, 30f, 70f), len = R(rnd, 0.35f, 0.6f);
                Vector3 b = Dir(yaw, tilt) * len;
                Limb(t, Vector3.zero, b, 0.035f, c, false);
                if (rnd.NextDouble() < 0.55)
                {
                    Vector3 m = b * R(rnd, 0.5f, 0.7f);
                    Limb(t, m, m + Dir(yaw + R(rnd, -50f, 50f), Mathf.Max(5f, tilt - R(rnd, 10f, 25f))) * len * 0.5f, 0.025f, tip, false);
                }
            }
            return t;
        }

        // ================================================================ tumbleweed

        /// <summary>
        /// A round tangle of dry twigs, ~0.8-1.2 across, resting on the ground (pivot at its foot). The ball is the
        /// child named "Body" (TumbleweedRoller spins it). Static unless you add a TumbleweedRoller (see the
        /// overload). 17-23 primitives.
        /// </summary>
        public static Transform Tumbleweed(Transform parent, int seed)
        {
            var rnd = new System.Random(seed);
            var root = Group(parent, "Tumbleweed", Vector3.zero);
            float d = R(rnd, 0.8f, 1.2f), r = d * 0.5f;
            var body = Group(root, "Body", new Vector3(0f, r * 0.92f, 0f));
            body.localRotation = Quaternion.Euler(R(rnd, 0f, 360f), R(rnd, 0f, 360f), R(rnd, 0f, 360f));
            Color c = rnd.NextDouble() < 0.6 ? Twig : TwigGrey;
            Part(PrimitiveType.Sphere, body, "Core", Vector3.zero, Vector3.one * d * 0.3f, TwigDark);
            int n = 16 + rnd.Next(6);
            for (int i = 0; i < n; i++)
            {
                Vector3 a = OnSphere(rnd) * r * R(rnd, 0.8f, 1f);
                Vector3 b = i % 2 == 0 ? OnSphere(rnd) * r * R(rnd, 0.8f, 1f) : a * 0.15f;
                Limb(body, a, b, R(rnd, 0.025f, 0.04f), i % 3 == 0 ? TwigDark : c, false);
            }
            return root;
        }

        /// <summary>
        /// A tumbleweed that rolls slowly with the wind (wind: direction in the parent's space, y ignored) and wraps
        /// back within homeRadius of where it stands when it starts. Position it before the next frame.
        /// </summary>
        public static Transform Tumbleweed(Transform parent, int seed, Vector3 wind, float homeRadius)
        {
            var t = Tumbleweed(parent, seed);
            TumbleweedRoller.Attach(t, wind, homeRadius, seed);
            return t;
        }

        // ================================================================ helpers

        static float R(System.Random rnd, float a, float b) => a + (float)rnd.NextDouble() * (b - a);

        static Color Shade(Color c, float k) => new Color(Mathf.Clamp01(c.r * k), Mathf.Clamp01(c.g * k), Mathf.Clamp01(c.b * k));

        /// <summary>Unit direction: yaw around Y (degrees), tilt away from straight up (degrees; 90 = horizontal).</summary>
        static Vector3 Dir(float yaw, float tilt)
        {
            float y = yaw * Mathf.Deg2Rad, t = tilt * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(t) * Mathf.Sin(y), Mathf.Cos(t), Mathf.Sin(t) * Mathf.Cos(y));
        }

        static Vector3 OnSphere(System.Random rnd)
        {
            float z = R(rnd, -1f, 1f), a = R(rnd, 0f, Mathf.PI * 2f), rxy = Mathf.Sqrt(1f - z * z);
            return new Vector3(rxy * Mathf.Cos(a), z, rxy * Mathf.Sin(a));
        }

        /// <summary>A cylinder (round) or square cube from a to b in the parent's space.</summary>
        static void Limb(Transform parent, Vector3 a, Vector3 b, float thick, Color color, bool round)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 0.001f) return;
            var go = round
                ? Part(PrimitiveType.Cylinder, parent, "Bone", (a + b) * 0.5f, new Vector3(thick, len / 2f, thick), color)
                : Part(PrimitiveType.Cube, parent, "Stick", (a + b) * 0.5f, new Vector3(thick, len, thick), color);
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, d / len);
        }

        /// <summary>A flat elliptical ground patch (casts no shadow).</summary>
        static void Disc(Transform parent, string name, Vector3 p, float sx, float sz, float y, float yaw, Color color)
        {
            // No flat ground patches under clutter (ash ovals, dust, scorch and stain discs): the pieces stand on the bare
            // ground. Only patches that are the thing itself stay (a crater's floor and pit, the cracks of dried mud).
            if (!(name == "Floor" || name == "Pit" || name == "Mud gaps")) return;
            var go = Part(PrimitiveType.Cylinder, parent, name, new Vector3(p.x, y, p.z), new Vector3(sx, 0.01f, sz), color, new Vector3(0f, yaw, 0f));
            go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>A flat strip on the ground from a to b (y and height ignored on a, b), width wide, top at about y.</summary>
        static void Strip(Transform parent, string name, Vector3 a, Vector3 b, float width, float y, Color color)
        {
            Vector3 d = b - a;
            d.y = 0f;
            float len = d.magnitude;
            if (len < 0.001f) return;
            var go = Part(PrimitiveType.Cube, parent, name, new Vector3((a.x + b.x) * 0.5f, y, (a.z + b.z) * 0.5f), new Vector3(width, 0.012f, len), color,
                new Vector3(0f, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 0f));
            go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static Vector3 RandomIn(System.Random rnd, float radius)
        {
            float a = R(rnd, 0f, Mathf.PI * 2f), r = radius * Mathf.Sqrt((float)rnd.NextDouble());
            return new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
        }

        /// <summary>A random spot in the disc at least spacing from every used spot (gives up after 24 tries).</summary>
        static bool Place(System.Random rnd, float radius, float spacing, List<Vector3> used, out Vector3 p)
        {
            for (int attempt = 0; attempt < 24; attempt++)
            {
                p = RandomIn(rnd, radius);
                bool ok = true;
                for (int i = 0; i < used.Count; i++)
                    if ((used[i] - p).sqrMagnitude < spacing * spacing) { ok = false; break; }
                if (!ok) continue;
                used.Add(p);
                return true;
            }
            p = Vector3.zero;
            return false;
        }
    }

    /// <summary>
    /// Rolls a tumbleweed (from ClutterLand.Tumbleweed) slowly along the wind in gusts, with a little bounce and
    /// sideways wander. It travels across a disc of homeRadius around where it stood when it started, shrinks away
    /// at the far side and grows back in at the near side, so it never wanders off. View-only; no allocations.
    /// </summary>
    public sealed class TumbleweedRoller : MonoBehaviour
    {
        /// <summary>Wind direction in the parent's space (y ignored).</summary>
        public Vector3 wind = new Vector3(1f, 0f, 0.3f);
        public float homeRadius = 10f;
        /// <summary>Top rolling speed, units per second.</summary>
        public float speed = 1f;

        Transform body;
        Vector3 home, side, axis, baseScale;
        Quaternion spin;
        float along, lateral, phase, bodyY, ballR, roll;
        bool started;

        public static TumbleweedRoller Attach(Transform tumbleweed, Vector3 wind, float homeRadius, int seed)
        {
            var rnd = new System.Random(seed ^ 0x5bd1e99);
            var r = tumbleweed.gameObject.AddComponent<TumbleweedRoller>();
            r.wind = wind;
            r.homeRadius = Mathf.Max(2f, homeRadius);
            r.speed = 0.8f + (float)rnd.NextDouble() * 0.7f;
            r.phase = (float)rnd.NextDouble() * 100f;
            r.along = ((float)rnd.NextDouble() * 2f - 1f) * r.homeRadius * 0.8f;
            r.lateral = ((float)rnd.NextDouble() * 2f - 1f) * r.homeRadius * 0.4f;
            return r;
        }

        void Start()
        {
            home = transform.localPosition;
            transform.localRotation = Quaternion.identity;
            baseScale = transform.localScale;
            body = transform.Find("Body");
            if (body == null) body = transform.childCount > 0 ? transform.GetChild(0) : null;
            bodyY = body != null ? body.localPosition.y : 0.5f;
            ballR = Mathf.Max(0.2f, bodyY);
            spin = body != null ? body.localRotation : Quaternion.identity;
            Vector3 w = wind;
            w.y = 0f;
            if (w.sqrMagnitude < 0.0001f) w = Vector3.right;
            wind = w.normalized;
            side = new Vector3(-wind.z, 0f, wind.x);
            axis = Vector3.Cross(Vector3.up, wind);
            started = true;
        }

        void Update()
        {
            if (!started) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            float t = Time.time + phase;
            float hr = homeRadius;

            // Gusts: mostly rolling, sometimes nearly still.
            float gust = Mathf.Max(0.08f, 0.6f + 0.5f * Mathf.Sin(t * 0.6f) * Mathf.Sin(t * 0.23f + 1.3f));
            float v = speed * gust;
            along += v * dt;
            lateral = Mathf.Clamp(lateral + Mathf.Sin(t * 0.4f) * 0.3f * dt, -hr * 0.7f, hr * 0.7f);
            if (along > hr)
            {
                along = -hr;
                lateral = Mathf.Clamp(-lateral * 0.5f + Mathf.Sin(t * 1.7f) * hr * 0.3f, -hr * 0.6f, hr * 0.6f);
            }

            float edge = Mathf.Clamp01((hr - Mathf.Abs(along)) / (hr * 0.15f));
            transform.localPosition = home + wind * along + side * lateral;
            transform.localScale = baseScale * edge;
            if (body == null) return;
            float hop = Mathf.Abs(Mathf.Sin(t * 2.1f)) * 0.22f * gust * gust;
            body.localPosition = new Vector3(0f, bodyY + hop, 0f);
            roll = Mathf.Repeat(roll + v * dt / ballR * Mathf.Rad2Deg, 360f);
            body.localRotation = Quaternion.AngleAxis(roll, axis) * spin;
        }
    }
}

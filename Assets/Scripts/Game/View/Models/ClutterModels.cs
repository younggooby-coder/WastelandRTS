using System.Collections.Generic;
using UnityEngine;
using static Wasteland.ModelKit;

namespace Wasteland
{
    /// <summary>
    /// Map clutter for the nuclear wasteland: dead trees (charred black or sun-bleached grey, bare, broken crowns,
    /// a few with sickly yellow-green shelf fungus) and clusters of them with ground litter (stumps, fallen logs,
    /// snapped trunks, dry scrub) on ash-grey patches. Purely visual and static: no colliders, no animation.
    /// Deterministic: shapes come only from the seed via System.Random, never UnityEngine.Random, so every machine
    /// builds the same clutter. Clusters never move, so after positioning one a caller may merge it into a few draw
    /// calls with StaticBatchingUtility.Combine(clusterRoot) (it must not be moved afterwards).
    /// </summary>
    public static class ClutterModels
    {
        static readonly Color Charred = new Color(0.09f, 0.085f, 0.08f);
        static readonly Color CharredGrey = new Color(0.17f, 0.16f, 0.15f);
        static readonly Color Bleached = new Color(0.62f, 0.6f, 0.55f);
        static readonly Color BleachedDark = new Color(0.47f, 0.45f, 0.41f);
        static readonly Color Deadwood = new Color(0.3f, 0.27f, 0.24f);
        static readonly Color Lichen = new Color(0.66f, 0.68f, 0.3f);
        static readonly Color Scrub = new Color(0.47f, 0.41f, 0.27f);
        static readonly Color Ash = new Color(0.36f, 0.35f, 0.33f);
        static readonly Color AshDark = new Color(0.22f, 0.21f, 0.2f);

        /// <summary>0 broken-top snag, 1 forked charred tree, 2 leaning bleached tree, 3 short gnarled tree.</summary>
        public const int TreeVariants = 4;

        /// <summary>
        /// One dead tree, about 2.4-5 units tall. variant: 0..TreeVariants-1 (wrapped). seed: size, lean, yaw, branches.
        /// Returns the tree's root (pivot at the base, on the ground) under parent at local (0,0,0).
        /// </summary>
        public static Transform DeadTree(Transform parent, int variant, int seed)
        {
            var rnd = new System.Random(seed);
            return Tree(parent, ((variant % TreeVariants) + TreeVariants) % TreeVariants, rnd, Vector3.zero, R(rnd, 0.85f, 1.15f));
        }

        /// <summary>
        /// A clump of dead trees with litter around local (0,0,0) within radius world units (tiles are 2 units):
        /// 3-9 trees of mixed variants and sizes (smaller toward the rim), stumps, fallen logs, snapped trunks, dry
        /// scrub and ash patches. density 0..1: how many trees and how tightly packed. Roughly 45-125 primitives.
        /// </summary>
        public static Transform TreeCluster(Transform parent, float radius, float density, int seed)
        {
            var rnd = new System.Random(seed);
            density = Mathf.Clamp01(density);
            radius = Mathf.Max(1.5f, radius);
            var root = Group(parent, "Dead trees", Vector3.zero);

            // Ash ground: one big irregular patch plus a couple of darker scorch spots.
            Disc(root, "Ash", Vector3.zero, radius * R(rnd, 2.2f, 2.5f), radius * R(rnd, 1.9f, 2.2f), 0.012f, R(rnd, 0f, 180f), Ash);
            int spots = 1 + Mathf.RoundToInt(density * 2f);
            for (int i = 0; i < spots; i++)
                Disc(root, "Scorch", RandomIn(rnd, radius * 0.8f), R(rnd, 0.8f, 1.6f), R(rnd, 0.6f, 1.2f), 0.018f, R(rnd, 0f, 180f), AshDark);

            // Trees, spaced apart (tighter when dense); variants cycle through a shuffled order so a clump is mixed.
            int trees = Mathf.Clamp(Mathf.RoundToInt(3f + density * 6f + R(rnd, -1f, 1f)), 3, 9);
            float spacing = Mathf.Lerp(1.4f, 0.85f, density);
            var used = new List<Vector3>(16);
            int offset = rnd.Next(TreeVariants);
            for (int i = 0; i < trees; i++)
            {
                if (!Place(rnd, radius, spacing, used, out var p)) continue;
                int variant = (offset + i + (i >= TreeVariants ? rnd.Next(2) : 0)) % TreeVariants;
                float rim = p.magnitude / radius;
                Tree(root, variant, rnd, p, R(rnd, 0.8f, 1.15f) * Mathf.Lerp(1f, 0.8f, rim));
            }

            // Litter between the trees.
            int litter = Mathf.RoundToInt(2f + density * 3f + R(rnd, 0f, 2f));
            for (int i = 0; i < litter; i++)
            {
                if (!Place(rnd, radius * 1.1f, 0.7f, used, out var p)) continue;
                float yaw = R(rnd, 0f, 360f);
                switch (rnd.Next(5))
                {
                    case 0: Stump(root, rnd, p); break;
                    case 1: FallenLog(root, rnd, p, yaw); break;
                    case 2: SnappedTrunk(root, rnd, p, yaw); break;
                    default: DryScrub(root, rnd, p); break;
                }
            }
            return root;
        }

        // ---------------------------------------------------------------- trees

        static Transform Tree(Transform parent, int variant, System.Random rnd, Vector3 pos, float scale)
        {
            var t = Group(parent, "Dead tree", pos);
            t.localRotation = Quaternion.Euler(0f, R(rnd, 0f, 360f), 0f);
            t.localScale = Vector3.one * scale;
            Disc(t, "Scorch", Vector3.zero, R(rnd, 0.7f, 1.1f), R(rnd, 0.6f, 0.95f), 0.022f, R(rnd, 0f, 180f), Charred);
            switch (variant)
            {
                case 0: Snag(t, rnd); break;
                case 1: Forked(t, rnd); break;
                case 2: Leaning(t, rnd); break;
                default: Gnarled(t, rnd); break;
            }
            return t;
        }

        /// <summary>Tall straight snag, broken off at the top with a splinter, a few stubby branches.</summary>
        static void Snag(Transform t, System.Random rnd)
        {
            Color wood = rnd.NextDouble() < 0.7 ? Charred : BleachedDark;
            Color twig = wood == Charred ? CharredGrey : Bleached;
            float h = R(rnd, 3.4f, 4.8f), seg = h / 3f;
            float[] thick = { 0.34f, 0.26f, 0.19f };
            Vector3 p = Vector3.zero;
            float yaw = R(rnd, 0f, 360f);
            Vector3[] knots = new Vector3[3];
            for (int i = 0; i < 3; i++)
            {
                float len = i == 2 ? seg * R(rnd, 0.5f, 0.8f) : seg;
                Vector3 q = p + Dir(yaw + R(rnd, -40f, 40f), R(rnd, 1f, 6f)) * len;
                Limb(t, p, q, thick[i], wood, true);
                knots[i] = q;
                p = q;
            }
            // Jagged broken top.
            Limb(t, p, p + Dir(R(rnd, 0f, 360f), R(rnd, 15f, 30f)) * R(rnd, 0.35f, 0.55f), 0.08f, twig, false);
            // Stub branches, one with a fork.
            int stubs = 3;
            for (int i = 0; i < stubs; i++)
            {
                Vector3 a = Vector3.Lerp(Vector3.zero, p, R(rnd, 0.35f, 0.85f));
                float by = yaw + i * 120f + R(rnd, -30f, 30f);
                Vector3 b = a + Dir(by, R(rnd, 50f, 78f)) * R(rnd, 0.45f, 0.95f);
                Limb(t, a, b, 0.1f, wood, false);
                if (i == 0) Limb(t, b, b + Dir(by + R(rnd, 20f, 40f), R(rnd, 25f, 45f)) * R(rnd, 0.3f, 0.5f), 0.065f, twig, false);
            }
            if (rnd.NextDouble() < 0.4) Fungus(t, rnd, knots[0] * R(rnd, 0.3f, 0.8f), thick[0]);
        }

        /// <summary>Charred tree: a short trunk splitting into 2-3 leaders, each ending in a spiky fork.</summary>
        static void Forked(Transform t, System.Random rnd)
        {
            Color wood = rnd.NextDouble() < 0.75 ? Charred : Deadwood;
            float trunk = R(rnd, 1.4f, 2.0f);
            Vector3 top = Dir(R(rnd, 0f, 360f), R(rnd, 0f, 5f)) * trunk;
            Limb(t, Vector3.zero, top, 0.32f, wood, true);
            int leaders = rnd.NextDouble() < 0.5 ? 2 : 3;
            float yaw0 = R(rnd, 0f, 360f);
            for (int i = 0; i < leaders; i++)
            {
                float ly = yaw0 + i * 360f / leaders + R(rnd, -20f, 20f), lt = R(rnd, 16f, 34f);
                Vector3 end = top + Dir(ly, lt) * R(rnd, 1.1f, 1.7f);
                Limb(t, top, end, 0.17f, wood, true);
                for (int k = 0; k < 2; k++)
                {
                    float fy = ly + (k == 0 ? -1f : 1f) * R(rnd, 20f, 45f);
                    Vector3 f = end + Dir(fy, lt + R(rnd, -10f, 25f)) * R(rnd, 0.55f, 1.0f);
                    Limb(t, end, f, 0.09f, CharredGrey, false);
                    if (k == 0 && rnd.NextDouble() < 0.5)
                        Limb(t, f, f + Dir(fy + R(rnd, -50f, 50f), R(rnd, 10f, 35f)) * R(rnd, 0.25f, 0.4f), 0.06f, CharredGrey, false);
                }
            }
            if (rnd.NextDouble() < 0.35) Fungus(t, rnd, top * R(rnd, 0.3f, 0.7f), 0.32f);
        }

        /// <summary>Sun-bleached tree leaning over, with a few long bare branches and a snapped crown.</summary>
        static void Leaning(Transform t, System.Random rnd)
        {
            float lean = R(rnd, 0f, 360f), tilt = R(rnd, 12f, 22f);
            Vector3 mid = Dir(lean, tilt) * R(rnd, 1.6f, 2.1f);
            Vector3 top = mid + Dir(lean + R(rnd, -15f, 15f), tilt + R(rnd, 3f, 9f)) * R(rnd, 1.5f, 2.0f);
            Limb(t, Vector3.zero, mid, 0.27f, Bleached, true);
            Limb(t, mid, top, 0.19f, Bleached, true);
            Limb(t, top, top + Dir(lean + R(rnd, -60f, 60f), R(rnd, 10f, 30f)) * R(rnd, 0.3f, 0.45f), 0.08f, BleachedDark, false);
            for (int i = 0; i < 4; i++)
            {
                float f = 0.45f + i * 0.15f + R(rnd, -0.04f, 0.04f);
                Vector3 a = f <= 0.5f ? Vector3.Lerp(Vector3.zero, mid, f / 0.5f) : Vector3.Lerp(mid, top, (f - 0.5f) / 0.5f);
                float by = lean + 180f * (i % 2) + R(rnd, -70f, 70f);
                Vector3 b = a + Dir(by, R(rnd, 45f, 75f)) * R(rnd, 0.9f, 1.5f);
                Limb(t, a, b, 0.085f, BleachedDark, false);
                Vector3 c = Vector3.Lerp(a, b, R(rnd, 0.5f, 0.75f));
                Limb(t, c, c + Dir(by + R(rnd, 25f, 55f) * (i % 2 == 0 ? 1f : -1f), R(rnd, 20f, 45f)) * R(rnd, 0.3f, 0.5f), 0.06f, BleachedDark, false);
            }
            if (rnd.NextDouble() < 0.5) Fungus(t, rnd, mid * R(rnd, 0.3f, 0.7f), 0.27f);
        }

        /// <summary>Short, thick, twisted tree with contorted two-part branches; usually carries fungus.</summary>
        static void Gnarled(Transform t, System.Random rnd)
        {
            Color wood = rnd.NextDouble() < 0.5 ? Deadwood : CharredGrey;
            float[] thick = { 0.4f, 0.32f, 0.25f };
            Vector3 p = Vector3.zero;
            float yaw = R(rnd, 0f, 360f);
            for (int i = 0; i < 3; i++)
            {
                yaw += R(rnd, 70f, 150f);
                Vector3 q = p + Dir(yaw, R(rnd, 12f, 28f)) * R(rnd, 0.5f, 0.75f);
                Limb(t, p, q, thick[i], wood, true);
                p = q;
            }
            int branches = rnd.NextDouble() < 0.5 ? 3 : 4;
            float by0 = R(rnd, 0f, 360f);
            for (int i = 0; i < branches; i++)
            {
                Vector3 a = i == 0 ? p : Vector3.Lerp(Vector3.zero, p, R(rnd, 0.55f, 0.95f));
                float by = by0 + i * 360f / branches + R(rnd, -25f, 25f);
                Vector3 b = a + Dir(by, R(rnd, 30f, 60f)) * R(rnd, 0.55f, 0.85f);
                Vector3 c = b + Dir(by + R(rnd, -50f, 50f), R(rnd, 5f, 40f)) * R(rnd, 0.45f, 0.75f);
                Limb(t, a, b, 0.13f, wood, false);
                Limb(t, b, c, 0.09f, CharredGrey, false);
            }
            Fungus(t, rnd, p * R(rnd, 0.25f, 0.6f), 0.38f);
        }

        // ---------------------------------------------------------------- litter

        static void Stump(Transform root, System.Random rnd, Vector3 p)
        {
            float h = R(rnd, 0.3f, 0.6f), d = R(rnd, 0.35f, 0.5f);
            Cyl(root, "Stump", p + new Vector3(0f, h / 2f, 0f), d, h, rnd.NextDouble() < 0.6 ? Charred : Deadwood);
            Limb(root, p + new Vector3(0f, h * 0.9f, 0f), p + new Vector3(0f, h, 0f) + Dir(R(rnd, 0f, 360f), R(rnd, 5f, 25f)) * R(rnd, 0.2f, 0.35f),
                d * 0.35f, CharredGrey, false);
        }

        static void FallenLog(Transform root, System.Random rnd, Vector3 p, float yaw)
        {
            float len = R(rnd, 1.8f, 2.8f), d = R(rnd, 0.22f, 0.3f);
            Vector3 along = Dir(yaw, 90f) * (len / 2f);
            Vector3 a = p - along + new Vector3(0f, d / 2f, 0f), b = p + along + new Vector3(0f, d / 2f, 0f);
            bool bleached = rnd.NextDouble() < 0.5;
            Limb(root, a, b, d, bleached ? BleachedDark : Charred, true);
            int stubs = 1 + rnd.Next(2);
            for (int i = 0; i < stubs; i++)
            {
                Vector3 s = Vector3.Lerp(a, b, R(rnd, 0.3f, 0.85f));
                Limb(root, s, s + Dir(yaw + R(rnd, 60f, 120f) * (i == 0 ? 1f : -1f), R(rnd, 30f, 60f)) * R(rnd, 0.4f, 0.8f), 0.06f,
                    bleached ? Bleached : CharredGrey, false);
            }
        }

        static void SnappedTrunk(Transform root, System.Random rnd, Vector3 p, float yaw)
        {
            float h = R(rnd, 0.8f, 1.3f), d = R(rnd, 0.28f, 0.36f);
            Color wood = rnd.NextDouble() < 0.6 ? Charred : BleachedDark;
            Cyl(root, "Snapped trunk", p + new Vector3(0f, h / 2f, 0f), d, h, wood);
            Limb(root, p + new Vector3(0f, h * 0.85f, 0f), p + new Vector3(0f, h, 0f) + Dir(yaw, R(rnd, 10f, 25f)) * 0.35f, 0.09f, CharredGrey, false);
            // The broken-off top lies beside it, pointing away.
            float len = R(rnd, 1.3f, 1.9f), dd = d * 0.8f;
            Vector3 a = p + Dir(yaw, 90f) * 0.35f + new Vector3(0f, dd / 2f, 0f);
            Limb(root, a, a + Dir(yaw + R(rnd, -20f, 20f), 90f) * len, dd, wood, true);
        }

        static void DryScrub(Transform root, System.Random rnd, Vector3 p)
        {
            int n = 3 + rnd.Next(2);
            float y0 = R(rnd, 0f, 360f);
            Color c = rnd.NextDouble() < 0.3 ? Lichen * 0.85f : Scrub;
            for (int i = 0; i < n; i++)
                Limb(root, p, p + Dir(y0 + i * 360f / n + R(rnd, -25f, 25f), R(rnd, 25f, 55f)) * R(rnd, 0.35f, 0.65f), 0.04f, c, false);
        }

        // ---------------------------------------------------------------- helpers

        static float R(System.Random rnd, float a, float b) => a + (float)rnd.NextDouble() * (b - a);

        /// <summary>Unit direction: yaw around Y (degrees), tilt away from straight up (degrees; 90 = horizontal).</summary>
        static Vector3 Dir(float yaw, float tilt)
        {
            float y = yaw * Mathf.Deg2Rad, t = tilt * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(t) * Mathf.Sin(y), Mathf.Cos(t), Mathf.Sin(t) * Mathf.Cos(y));
        }

        /// <summary>A trunk segment (cylinder) or branch (square cube) from a to b in the parent's space.</summary>
        static void Limb(Transform parent, Vector3 a, Vector3 b, float thick, Color color, bool round)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 0.001f) return;
            var go = round
                ? Part(PrimitiveType.Cylinder, parent, "Trunk", (a + b) * 0.5f, new Vector3(thick, len / 2f, thick), color)
                : Part(PrimitiveType.Cube, parent, "Branch", (a + b) * 0.5f, new Vector3(thick, len, thick), color);
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, d / len);
        }

        /// <summary>A flat elliptical ground patch.</summary>
        // No flat ground patches under clutter (ash ovals, scorch and dust discs): the pieces stand on the bare ground.
        // (Kept as a no-op so the random numbers each piece uses come out as before.)
        static void Disc(Transform parent, string name, Vector3 p, float sx, float sz, float y, float yaw, Color color) { }

        /// <summary>A sickly yellow-green shelf fungus on the trunk at height point, sticking out of its side.</summary>
        static void Fungus(Transform t, System.Random rnd, Vector3 at, float trunkThick)
        {
            Vector3 side = Dir(R(rnd, 0f, 360f), 90f) * (trunkThick * 0.5f);
            Part(PrimitiveType.Sphere, t, "Fungus", at + side, new Vector3(0.3f, 0.08f, 0.3f), Lichen);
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
}

using System.Collections.Generic;
using UnityEngine;
using static Wasteland.ModelKit;

namespace Wasteland
{
    /// <summary>
    /// Man-made wasteland clutter: burnt-out cars and a school bus (and road jams of them), power-pole lines with
    /// sagging and snapped wires, highway / billboard / shelter / radiation / keep-out signs, junk (tyres, drums, a dead
    /// fridge, a shopping trolley, junk piles), barbed-wire fence runs, leaking toxic barrels and glowing waste puddles
    /// (the only animated pieces, see GlowPulse), broken concrete with rebar, and a ruined wall with a flash shadow.
    /// Purely visual: no colliders, nothing alive. Deterministic from the seed (System.Random only). Every builder puts
    /// its piece's pivot on the ground at local (0,0,0) under parent and assumes flat ground. Signs and the wall face
    /// local -Z (toward the usual RTS camera), with a little yaw jitter; the caller may rotate the returned root.
    /// Static pieces may be merged with StaticBatchingUtility.Combine after placing - but not the glowing puddles.
    /// </summary>
    public static class ClutterProps
    {
        static readonly Color Charred = new Color(0.09f, 0.085f, 0.08f);
        static readonly Color CharredGrey = new Color(0.17f, 0.16f, 0.15f);
        static readonly Color RustDark = new Color(0.3f, 0.17f, 0.1f);
        static readonly Color BusYellow = new Color(0.72f, 0.57f, 0.2f);
        static readonly Color BusRoof = new Color(0.7f, 0.66f, 0.52f);
        static readonly Color SignGreen = new Color(0.16f, 0.34f, 0.23f);
        static readonly Color SignRed = new Color(0.6f, 0.16f, 0.12f);
        static readonly Color Galvanized = new Color(0.52f, 0.53f, 0.52f);
        static readonly Color PoleWood = new Color(0.33f, 0.26f, 0.18f);
        static readonly Color PoleWoodDark = new Color(0.24f, 0.19f, 0.14f);
        static readonly Color Insulator = new Color(0.45f, 0.58f, 0.5f);
        static readonly Color Wire = new Color(0.1f, 0.1f, 0.1f);
        static readonly Color BarbWire = new Color(0.27f, 0.2f, 0.15f);
        static readonly Color Brick = new Color(0.47f, 0.31f, 0.24f);
        static readonly Color BleachedWall = new Color(0.76f, 0.73f, 0.67f);
        static readonly Color FlashShadow = new Color(0.07f, 0.065f, 0.06f);
        static readonly Color Board = new Color(0.74f, 0.72f, 0.66f);
        static readonly Color FridgeWhite = new Color(0.74f, 0.72f, 0.66f);
        static readonly Color ToxicDrum = new Color(0.52f, 0.55f, 0.24f);
        static readonly Color ToxicStain = new Color(0.17f, 0.21f, 0.1f);
        static readonly Color ToxicGlow = new Color(0.55f, 0.95f, 0.25f);
        static readonly Color ToxicGlowDim = new Color(0.32f, 0.6f, 0.14f);
        static readonly Color TrolleyWire = new Color(0.5f, 0.47f, 0.43f);
        static readonly Color[] Faded =
        {
            new Color(0.55f, 0.3f, 0.25f),   // faded red
            new Color(0.33f, 0.4f, 0.45f),   // faded blue
            new Color(0.38f, 0.45f, 0.35f),  // faded green
            new Color(0.65f, 0.6f, 0.48f),   // faded cream
            new Color(0.3f, 0.45f, 0.45f)    // faded teal
        };

        // ================================================================ vehicles

        public const int CarVariants = 3;   // 0 sedan, 1 pickup, 2 hatchback

        /// <summary>A burnt-out car (random variant): upright (maybe on bare rims), on its roof, or on its side.</summary>
        public static Transform BurntCar(Transform parent, int seed)
        {
            var rnd = new System.Random(seed);
            return Car(parent, rnd.Next(CarVariants), rnd);
        }

        public static Transform BurntCar(Transform parent, int variant, int seed)
            => Car(parent, ((variant % CarVariants) + CarVariants) % CarVariants, new System.Random(seed));

        static Transform Car(Transform parent, int variant, System.Random rnd)
        {
            var root = Group(parent, "Burnt car", Vector3.zero);
            root.localRotation = Quaternion.Euler(0f, R(rnd, 0f, 360f), 0f);

            double paint = rnd.NextDouble();
            Color body = paint < 0.4 ? CharredGrey : paint < 0.75 ? Rust : Faded[rnd.Next(Faded.Length)];
            Color patch = body == CharredGrey ? (Chance(rnd, 0.5) ? Rust : Faded[rnd.Next(Faded.Length)]) : Charred;
            double poseRoll = rnd.NextDouble();
            int pose = poseRoll < 0.62 ? 0 : poseRoll < 0.82 ? 1 : 2;   // upright, on its roof, on its side
            bool rims = Chance(rnd, 0.5);

            float len, wid, lowH, cabL, cabZ, cabH;
            switch (variant)
            {
                case 1: len = 2.5f; wid = 1.05f; lowH = 0.4f; cabL = 0.8f; cabZ = 0.3f; cabH = 0.38f; break;   // pickup
                case 2: len = 1.9f; wid = 0.95f; lowH = 0.36f; cabL = 1.0f; cabZ = -0.2f; cabH = 0.34f; break; // hatchback
                default: len = 2.2f; wid = 1.0f; lowH = 0.36f; cabL = 1.05f; cabZ = -0.1f; cabH = 0.32f; break; // sedan
            }
            float wr = rims ? 0.17f : 0.24f;
            float lowY = wr + 0.1f, cabY = lowY + lowH / 2f + cabH / 2f;
            float top = cabY + cabH / 2f;

            Disc(root, "Scorch", Vector3.zero, wid * 1.9f, len * 1.35f, 0.015f, R(rnd, -10f, 10f), Charred);

            var b = Group(root, "Body", Vector3.zero);
            Box(b, "Body", new Vector3(0f, lowY, 0f), new Vector3(wid, lowH, len), body);
            Box(b, "Cabin", new Vector3(0f, cabY, cabZ), new Vector3(wid * 0.88f, cabH, cabL), body);
            Box(b, "Broken windows", new Vector3(0f, cabY + 0.02f, cabZ), new Vector3(wid * 0.9f, cabH * 0.58f, cabL + 0.03f), Glass);
            Box(b, "Grille", new Vector3(0f, lowY, len / 2f + 0.01f), new Vector3(wid * 0.8f, lowH * 0.45f, 0.02f), Charred);
            for (int s = -1; s <= 1; s += 2)
            {
                Box(b, "Bumper", new Vector3(0f, lowY - lowH * 0.3f, s * (len / 2f + 0.03f)), new Vector3(wid * 1.02f, 0.1f, 0.06f), RustDark);
                for (int k = -1; k <= 1; k += 2)
                    Wheel(b, new Vector3(s * wid / 2f, wr, k * (len / 2f - 0.42f)), wr * 2f, 0.2f, rims ? RustDark : Rubber);
            }
            switch (variant)
            {
                case 1:
                {
                    float bedZ = (-len / 2f + (cabZ - cabL / 2f)) / 2f, bedL = (cabZ - cabL / 2f) - (-len / 2f);
                    float wy = lowY + lowH / 2f + 0.12f;
                    Box(b, "Bed side", new Vector3(-wid / 2f + 0.03f, wy, bedZ), new Vector3(0.06f, 0.24f, bedL), body);
                    Box(b, "Bed side", new Vector3(wid / 2f - 0.03f, wy, bedZ), new Vector3(0.06f, 0.24f, bedL), body);
                    Box(b, "Tailgate", new Vector3(0f, wy, -len / 2f + 0.03f), new Vector3(wid, 0.24f, 0.06f), patch);
                    if (Chance(rnd, 0.5))
                        Part(PrimitiveType.Cylinder, b, "Drum", new Vector3(0f, lowY + lowH / 2f + 0.2f, bedZ), new Vector3(0.38f, 0.28f, 0.38f), Rust, new Vector3(0f, R(rnd, -30f, 30f), 90f));
                    break;
                }
                case 2:
                    Box(b, "Hatch", new Vector3(0f, cabY - 0.04f, cabZ - cabL / 2f - 0.1f), new Vector3(wid * 0.86f, cabH * 0.95f, 0.28f), body, new Vector3(35f, 0f, 0f));
                    break;
                default:
                    if (Chance(rnd, 0.4))
                        Box(b, "Trunk lid", new Vector3(0f, lowY + lowH / 2f + 0.14f, -len / 2f + 0.32f), new Vector3(wid * 0.85f, 0.04f, 0.5f), patch, new Vector3(-32f, 0f, 0f));
                    break;
            }
            if (Chance(rnd, 0.3))
                Box(b, "Hood", new Vector3(0f, lowY + lowH / 2f + 0.16f, len / 2f - 0.42f), new Vector3(wid * 0.85f, 0.04f, 0.6f), patch, new Vector3(28f, 0f, 0f));
            // Faded paint / rust / scorch patches on the hood and a flank.
            Box(b, "Patch", new Vector3(R(rnd, -0.2f, 0.2f), lowY + lowH / 2f + 0.006f, R(rnd, 0.3f, len / 2f - 0.3f)),
                new Vector3(R(rnd, 0.25f, 0.45f), 0.012f, R(rnd, 0.25f, 0.45f)), patch);
            float side = Chance(rnd, 0.5) ? 1f : -1f;
            Box(b, "Patch", new Vector3(side * (wid / 2f + 0.006f), lowY + R(rnd, -0.05f, 0.05f), R(rnd, -0.5f, 0.5f)),
                new Vector3(0.012f, lowH * 0.55f, R(rnd, 0.35f, 0.7f)), Chance(rnd, 0.5) ? Rust : patch);

            switch (pose)
            {
                case 1:
                    b.localPosition = new Vector3(0f, top - 0.04f, 0f);
                    b.localRotation = Quaternion.Euler(R(rnd, -3f, 3f), 0f, 180f + R(rnd, -4f, 4f));
                    break;
                case 2:
                    b.localPosition = new Vector3(0f, wid / 2f + 0.1f, 0f);
                    b.localRotation = Quaternion.Euler(R(rnd, -3f, 3f), 0f, (Chance(rnd, 0.5) ? 90f : -90f) + R(rnd, -5f, 5f));
                    break;
                default:
                    b.localRotation = Quaternion.Euler(R(rnd, -3f, 3f), 0f, R(rnd, -4f, 4f));
                    break;
            }
            return root;
        }

        /// <summary>A rusted school bus (~8.4 long): faded yellow, broken windows, flat tyres, sagging to one side.</summary>
        public static Transform SchoolBus(Transform parent, int seed) => Bus(parent, new System.Random(seed));

        static Transform Bus(Transform parent, System.Random rnd)
        {
            var root = Group(parent, "School bus", Vector3.zero);
            root.localRotation = Quaternion.Euler(0f, R(rnd, 0f, 360f), 0f);
            var b = Group(root, "Body", Vector3.zero);
            b.localRotation = Quaternion.Euler(R(rnd, -1.5f, 1.5f), 0f, (Chance(rnd, 0.5) ? 1f : -1f) * R(rnd, 2f, 6f));
            const float W = 2.1f;
            Box(b, "Body", new Vector3(0f, 1.45f, -0.7f), new Vector3(W, 1.8f, 7.0f), BusYellow);
            Box(b, "Roof", new Vector3(0f, 2.41f, -0.7f), new Vector3(W * 0.96f, 0.14f, 6.95f), BusRoof);
            Box(b, "Broken windows", new Vector3(0f, 1.85f, -0.6f), new Vector3(W + 0.02f, 0.6f, 6.3f), Glass);
            for (int i = 0; i < 7; i++)
                Box(b, "Pillar", new Vector3(0f, 1.85f, -3.6f + i * 0.98f), new Vector3(W + 0.04f, 0.6f, 0.12f), BusYellow);
            Box(b, "Stripe", new Vector3(0f, 1.42f, -0.7f), new Vector3(W + 0.03f, 0.07f, 7.0f), Charred);
            Box(b, "Stripe", new Vector3(0f, 1.15f, -0.7f), new Vector3(W + 0.03f, 0.07f, 7.0f), Charred);
            Box(b, "Hood", new Vector3(0f, 1.0f, 3.35f), new Vector3(1.9f, 0.9f, 1.1f), BusYellow);
            Box(b, "Grille", new Vector3(0f, 1.0f, 3.92f), new Vector3(1.2f, 0.5f, 0.04f), Charred);
            Box(b, "Windshield", new Vector3(0f, 1.85f, 2.82f), new Vector3(W * 0.9f, 0.6f, 0.06f), Glass);
            Box(b, "Bumper", new Vector3(0f, 0.62f, 4.0f), new Vector3(2.15f, 0.22f, 0.15f), Charred);
            Box(b, "Bumper", new Vector3(0f, 0.62f, -4.27f), new Vector3(2.15f, 0.22f, 0.15f), Charred);
            Box(b, "Rear door", new Vector3(0f, 1.4f, -4.21f), new Vector3(1.0f, 1.4f, 0.04f), DarkSteel);
            Box(b, "Entry door", new Vector3(W / 2f + 0.015f, 1.25f, 2.2f), new Vector3(0.03f, 1.4f, 0.7f), Glass);
            Box(b, "Stop arm", new Vector3(-(W / 2f + 0.05f), 1.7f, 2.0f), new Vector3(0.04f, 0.4f, 0.4f), SignRed);
            // Flat tyres: squashed vertically (the cylinder's local X ends up vertical).
            foreach (float z in new[] { 2.9f, -2.6f })
                for (int s = -1; s <= 1; s += 2)
                    Part(PrimitiveType.Cylinder, b, "Flat tyre", new Vector3(s * (W / 2f - 0.05f), 0.34f, z), new Vector3(0.68f, 0.15f, 0.9f), Rubber, new Vector3(0f, 0f, 90f));
            int rust = 3 + rnd.Next(3);
            for (int i = 0; i < rust; i++)
            {
                if (i == 0)
                {
                    Box(b, "Rust", new Vector3(R(rnd, -0.5f, 0.5f), 2.49f, R(rnd, -3.5f, 2f)), new Vector3(R(rnd, 0.6f, 1.2f), 0.012f, R(rnd, 0.8f, 2f)), Rust);
                    continue;
                }
                float s = Chance(rnd, 0.5) ? 1f : -1f;
                Box(b, "Rust", new Vector3(s * (W / 2f + 0.015f), R(rnd, 0.75f, 1.35f), R(rnd, -3.6f, 2.5f)), new Vector3(0.012f, R(rnd, 0.3f, 0.6f), R(rnd, 0.5f, 1.3f)), Rust);
            }
            return root;
        }

        /// <summary>
        /// An abandoned road jam: 3-7 wrecks (occasionally the bus, if length >= 12) along local +Z over length units,
        /// centred on the origin, in two rough lanes, some slewed sideways.
        /// </summary>
        public static Transform CarJam(Transform parent, float length, int seed)
        {
            var rnd = new System.Random(seed);
            var root = Group(parent, "Car jam", Vector3.zero);
            float z = -length / 2f;
            bool bus = false;
            for (int n = 0; n < 7; n++)
            {
                bool takeBus = !bus && length >= 12f && Chance(rnd, 0.18);
                float itemLen = takeBus ? 8.8f : 2.7f;
                if (z + itemLen > length / 2f) break;
                float lane = Chance(rnd, 0.5) ? -1.1f : 1.1f;
                var pos = new Vector3(lane + R(rnd, -0.35f, 0.35f), 0f, z + itemLen / 2f);
                float yaw = (lane < 0f ? 180f : 0f) + (Chance(rnd, 0.2) ? R(rnd, 30f, 80f) * (Chance(rnd, 0.5) ? 1f : -1f) : R(rnd, -12f, 12f));
                if (takeBus) yaw = (lane < 0f ? 180f : 0f) + R(rnd, -6f, 6f);
                var t = takeBus ? Bus(root, rnd) : Car(root, rnd.Next(CarVariants), rnd);
                t.localPosition = pos;
                t.localRotation = Quaternion.Euler(0f, yaw, 0f);
                bus |= takeBus;
                z += itemLen + R(rnd, 0.3f, 1.4f);
            }
            return root;
        }

        // ================================================================ power poles

        /// <summary>A single wooden power pole (80% standing, maybe leaning; 20% snapped with its top lying beside).</summary>
        public static Transform PowerPole(Transform parent, int seed)
        {
            var rnd = new System.Random(seed);
            var root = Group(parent, "Power pole", Vector3.zero);
            BuildPole(root, rnd, Vector3.zero, R(rnd, 0f, 360f), Chance(rnd, 0.2), out _, out _);
            return root;
        }

        /// <summary>
        /// Poles every 6-8 units along local +Z (centred on the origin) with two sagging wires per span; one or two
        /// poles may be snapped, their neighbours' wires drooping to the ground there.
        /// </summary>
        public static Transform PoleLine(Transform parent, float length, int seed)
        {
            var rnd = new System.Random(seed);
            var root = Group(parent, "Pole line", Vector3.zero);
            var left = new List<Vector3>(12);
            var right = new List<Vector3>(12);
            var snapped = new List<bool>(12);
            var bases = new List<Vector3>(12);
            for (float z = -length / 2f; z <= length / 2f + 0.01f; z += R(rnd, 6f, 8f))
                bases.Add(new Vector3(R(rnd, -0.3f, 0.3f), 0f, z));
            int snaps = (length >= 20f && Chance(rnd, 0.6) ? 1 : 0) + (length >= 40f && Chance(rnd, 0.4) ? 1 : 0);
            if (length < 20f && Chance(rnd, 0.3)) snaps = 1;
            int s0 = bases.Count > 2 ? 1 + rnd.Next(bases.Count - 2) : -1, s1 = bases.Count > 4 ? 1 + rnd.Next(bases.Count - 2) : -1;
            for (int i = 0; i < bases.Count; i++)
            {
                bool snap = (snaps >= 1 && i == s0) || (snaps >= 2 && i == s1);
                BuildPole(root, rnd, bases[i], R(rnd, -8f, 8f), snap, out var a, out var b);
                left.Add(a);
                right.Add(b);
                snapped.Add(snap);
            }
            for (int i = 0; i + 1 < bases.Count; i++)
            {
                if (snapped[i] && snapped[i + 1]) continue;
                for (int w = 0; w < 2; w++)
                {
                    Vector3 a = w == 0 ? left[i] : right[i], b = w == 0 ? left[i + 1] : right[i + 1];
                    if (!snapped[i] && !snapped[i + 1])
                    {
                        Sag(root, a, b, R(rnd, 0.35f, 0.6f), 3, 0.03f, Wire);
                    }
                    else
                    {
                        // From the standing pole down to the ground near the snapped one (a/b of a snapped pole are ground points).
                        Vector3 from = snapped[i] ? b : a, to = snapped[i] ? a : b;
                        Sag(root, from, to, R(rnd, 0.2f, 0.4f), 2, 0.03f, Wire);
                    }
                }
            }
            return root;
        }

        /// <summary>
        /// One pole at pos (yaw = crossarm across the line). Standing: a/b are the outer insulator tops (in parent space).
        /// Snapped: a stump, the broken top and crossarm lying beside it; a/b are ground points for drooping wires.
        /// </summary>
        static void BuildPole(Transform parent, System.Random rnd, Vector3 pos, float yaw, bool snap, out Vector3 a, out Vector3 b)
        {
            var p = Group(parent, snap ? "Snapped pole" : "Pole", pos);
            if (snap)
            {
                float h = R(rnd, 1.2f, 2.2f);
                p.localRotation = Quaternion.Euler(0f, yaw, 0f);
                Cyl(p, "Stump", new Vector3(0f, h / 2f, 0f), 0.2f, h, PoleWood);
                Rod(p, new Vector3(0f, h - 0.05f, 0f), new Vector3(0.04f, h + R(rnd, 0.2f, 0.4f), 0.02f), 0.07f, PoleWoodDark);
                float fall = (Chance(rnd, 0.5) ? 1f : -1f) * R(rnd, 15f, 40f);   // falls roughly along the line
                Vector3 dir = Quaternion.Euler(0f, fall, 0f) * Vector3.forward;
                float len = R(rnd, 2.6f, 3.4f);
                Vector3 s = new Vector3(0f, 0.1f, 0f) + dir * 0.3f, e = s + dir * len;
                RoundRod(p, s, e, 0.19f, PoleWood);
                Box(p, "Crossarm", e - dir * 0.35f + new Vector3(0f, 0.06f, 0f), new Vector3(1.7f, 0.1f, 0.1f), PoleWoodDark, new Vector3(0f, fall + R(rnd, -20f, 20f), 0f));
                a = pos + p.localRotation * new Vector3(-0.8f, 0.02f, R(rnd, -1f, 1f));
                b = pos + p.localRotation * new Vector3(0.8f, 0.02f, R(rnd, -1f, 1f));
                return;
            }
            float lean = Chance(rnd, 0.25) ? R(rnd, 5f, 11f) : R(rnd, 0f, 3f);
            p.localRotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(lean * R(rnd, -1f, 1f), 0f, lean * (Chance(rnd, 0.5) ? 1f : -1f));
            float H = R(rnd, 4.6f, 5.4f);
            Cyl(p, "Pole", new Vector3(0f, H / 2f, 0f), 0.2f, H, PoleWood);
            float armY = H - 0.35f;
            Box(p, "Crossarm", new Vector3(0f, armY, 0f), new Vector3(1.7f, 0.1f, 0.1f), PoleWoodDark, new Vector3(0f, 0f, R(rnd, -4f, 4f)));
            for (int i = -1; i <= 1; i++)
                Cyl(p, "Insulator", i == 0 ? new Vector3(0f, H + 0.08f, 0f) : new Vector3(i * 0.7f, armY + 0.13f, 0f), 0.08f, 0.16f, Insulator);
            if (Chance(rnd, 0.4)) Box(p, "Crossarm", new Vector3(0f, H - 0.85f, 0f), new Vector3(1.3f, 0.09f, 0.09f), PoleWoodDark);
            if (Chance(rnd, 0.25)) Cyl(p, "Transformer", new Vector3(0f, H - 1.5f, 0.25f), 0.36f, 0.55f, Steel);
            a = pos + p.localRotation * new Vector3(-0.7f, armY + 0.2f, 0f);
            b = pos + p.localRotation * new Vector3(0.7f, armY + 0.2f, 0f);
        }

        // ================================================================ signs

        /// <summary>A bent green highway sign on two posts, panel twisted, rust spots.</summary>
        public static Transform HighwaySign(Transform parent, int seed)
        {
            var rnd = new System.Random(seed);
            var root = Facing(parent, "Highway sign", rnd, 30f);
            Cyl(root, "Post", new Vector3(-1.3f, 1.5f, 0.05f), 0.12f, 3.0f, Galvanized);
            Vector3 knee = new Vector3(1.3f, R(rnd, 1.2f, 1.8f), 0.05f);
            RoundRod(root, new Vector3(1.3f, 0f, 0.05f), knee, 0.12f, Galvanized);
            RoundRod(root, knee, new Vector3(1.3f + R(rnd, 0.2f, 0.5f), 2.9f, R(rnd, -0.3f, 0.3f)), 0.12f, Galvanized);
            var panel = Group(root, "Panel", new Vector3(0f, 2.4f, -0.05f));
            panel.localRotation = Quaternion.Euler(R(rnd, -18f, 18f), R(rnd, -8f, 8f), R(rnd, -10f, 10f));
            Box(panel, "Panel", Vector3.zero, new Vector3(3.0f, 1.3f, 0.06f), SignGreen);
            for (int i = 0; i < 3; i++)
                Box(panel, "Legend", new Vector3(R(rnd, -0.3f, 0.3f), 0.35f - i * 0.33f, -0.035f), new Vector3(R(rnd, 1.2f, 2.2f), 0.12f, 0.01f), OffWhite * 0.85f);
            int rust = 1 + rnd.Next(2);
            for (int i = 0; i < rust; i++)
                Box(panel, "Rust", new Vector3(R(rnd, -1.2f, 1.2f), R(rnd, -0.45f, 0.45f), -0.037f), new Vector3(R(rnd, 0.3f, 0.7f), R(rnd, 0.2f, 0.4f), 0.012f), Rust);
            return root;
        }

        /// <summary>A faded billboard on three stilts with a catwalk, its poster peeling in patchy colour blocks.</summary>
        public static Transform Billboard(Transform parent, int seed)
        {
            var rnd = new System.Random(seed);
            var root = Facing(parent, "Billboard", rnd, 20f);
            for (int i = -1; i <= 1; i++)
                Box(root, "Stilt", new Vector3(i * 2f, 2.1f, 0.12f), new Vector3(0.18f, 4.2f, 0.18f), PoleWoodDark);
            for (int s = -1; s <= 1; s += 2)
                Rod(root, new Vector3(s * 2f, 0.9f, 1.0f), new Vector3(s * 2f, 3.4f, 0.15f), 0.1f, PoleWoodDark);
            var panel = Group(root, "Panel", new Vector3(0f, 4.0f, 0f));
            panel.localRotation = Quaternion.Euler(R(rnd, -4f, 4f), 0f, R(rnd, -4f, 4f));
            Box(panel, "Panel", Vector3.zero, new Vector3(5.2f, 2.6f, 0.12f), new Color(0.6f, 0.58f, 0.52f));
            Box(panel, "Catwalk", new Vector3(0f, -1.35f, -0.25f), new Vector3(5.2f, 0.06f, 0.5f), DarkSteel);
            int blocks = 4 + rnd.Next(3);
            for (int i = 0; i < blocks; i++)
            {
                Color c = i == 0 ? CharredGrey : Faded[rnd.Next(Faded.Length)];   // first block: a torn-off, bare section
                Box(panel, "Poster", new Vector3(R(rnd, -1.8f, 1.8f), R(rnd, -0.8f, 0.8f), -0.066f - i * 0.002f),
                    new Vector3(R(rnd, 0.6f, 2.0f), R(rnd, 0.4f, 1.2f), 0.01f), c);
            }
            return root;
        }

        /// <summary>A fallout-shelter sign (black disc, three yellow inward triangles) on a broken concrete wall piece.</summary>
        public static Transform FalloutShelterSign(Transform parent, int seed)
        {
            var rnd = new System.Random(seed);
            var root = Facing(parent, "Fallout shelter sign", rnd, 25f);
            Box(root, "Wall", new Vector3(0f, 1.1f, 0.2f), new Vector3(1.8f, 2.2f, 0.35f), Concrete);
            Box(root, "Wall", new Vector3(R(rnd, -0.6f, -0.3f), 2.35f, 0.2f), new Vector3(0.7f, 0.4f, 0.35f), Concrete);
            Vector3 c = new Vector3(0f, 1.35f, 0f);
            Box(root, "Plate", c + new Vector3(0f, 0f, 0.01f), new Vector3(1.1f, 1.1f, 0.03f), Hazard);
            Part(PrimitiveType.Cylinder, root, "Disc", c + new Vector3(0f, 0f, -0.01f), new Vector3(0.9f, 0.005f, 0.9f), Charred, new Vector3(90f, 0f, 0f));
            // Three triangles pointing at the centre, each as three stepped bars.
            float[] radii = { 0.15f, 0.25f, 0.35f }, widths = { 0.07f, 0.18f, 0.29f };
            for (int k = 0; k < 3; k++)
            {
                float ang = 90f + k * 120f;
                Vector3 radial = new Vector3(Mathf.Cos(ang * Mathf.Deg2Rad), Mathf.Sin(ang * Mathf.Deg2Rad), 0f);
                for (int i = 0; i < 3; i++)
                    Box(root, "Triangle", c + radial * radii[i] + new Vector3(0f, 0f, -0.02f), new Vector3(widths[i], 0.11f, 0.01f), Hazard, new Vector3(0f, 0f, ang - 90f));
            }
            Box(root, "Rust streak", c + new Vector3(R(rnd, -0.4f, 0.4f), -0.75f, 0.02f), new Vector3(0.12f, 0.5f, 0.01f), Rust);
            return root;
        }

        /// <summary>A radiation warning sign: yellow plate with a black trefoil on a leaning post.</summary>
        public static Transform RadiationSign(Transform parent, int seed)
        {
            var rnd = new System.Random(seed);
            var root = Facing(parent, "Radiation sign", rnd, 25f);
            root.localRotation *= Quaternion.Euler(R(rnd, -8f, 8f), 0f, R(rnd, -8f, 8f));
            Cyl(root, "Post", new Vector3(0f, 0.95f, 0f), 0.08f, 1.9f, Galvanized);
            Vector3 c = new Vector3(0f, 1.6f, -0.06f);
            Box(root, "Plate", c, new Vector3(0.8f, 0.8f, 0.03f), Hazard);
            Part(PrimitiveType.Cylinder, root, "Trefoil centre", c + new Vector3(0f, 0f, -0.02f), new Vector3(0.12f, 0.005f, 0.12f), Charred, new Vector3(90f, 0f, 0f));
            float[] radii = { 0.16f, 0.27f }, widths = { 0.16f, 0.27f };   // a 60-degree blade is about r wide at radius r
            for (int k = 0; k < 3; k++)
            {
                float ang = 30f + k * 120f;
                Vector3 radial = new Vector3(Mathf.Cos(ang * Mathf.Deg2Rad), Mathf.Sin(ang * Mathf.Deg2Rad), 0f);
                for (int i = 0; i < 2; i++)
                    Box(root, "Trefoil", c + radial * radii[i] + new Vector3(0f, 0f, -0.02f), new Vector3(widths[i], 0.11f, 0.01f), Charred, new Vector3(0f, 0f, ang - 90f));
            }
            Box(root, "Rust", c + new Vector3(R(rnd, -0.25f, 0.25f), -0.3f, -0.017f), new Vector3(0.2f, 0.12f, 0.01f), Rust);
            return root;
        }

        /// <summary>A crooked "keep out" board: weathered white board with red stripes on two stakes.</summary>
        public static Transform KeepOutBoard(Transform parent, int seed)
        {
            var rnd = new System.Random(seed);
            var root = Facing(parent, "Keep out board", rnd, 30f);
            root.localRotation *= Quaternion.Euler(R(rnd, -6f, 6f), 0f, R(rnd, -6f, 6f));
            for (int s = -1; s <= 1; s += 2)
                Box(root, "Stake", new Vector3(s * 0.55f, 0.7f, 0.03f), new Vector3(0.08f, 1.4f, 0.08f), Wood * 0.7f);
            var board = Group(root, "Board", new Vector3(0f, 1.0f, -0.04f));
            board.localRotation = Quaternion.Euler(0f, 0f, R(rnd, -8f, 8f));
            Box(board, "Board", Vector3.zero, new Vector3(1.4f, 0.7f, 0.04f), Board);
            Box(board, "Stripe", new Vector3(0f, 0.2f, -0.025f), new Vector3(1.4f, 0.12f, 0.01f), SignRed);
            Box(board, "Stripe", new Vector3(0f, -0.2f, -0.025f), new Vector3(1.4f, 0.12f, 0.01f), SignRed);
            return root;
        }

        // ================================================================ junk

        /// <summary>A stack of 3-5 tyres, maybe one leaning against it.</summary>
        public static Transform TyreStack(Transform parent, int seed)
        {
            var rnd = new System.Random(seed);
            var root = Group(parent, "Tyre stack", Vector3.zero);
            int n = 3 + rnd.Next(3);
            float y = 0f;
            for (int i = 0; i < n; i++)
            {
                Part(PrimitiveType.Cylinder, root, "Tyre", new Vector3(R(rnd, -0.07f, 0.07f), y + 0.13f, R(rnd, -0.07f, 0.07f)), new Vector3(0.75f, 0.13f, 0.75f), Rubber,
                    new Vector3(R(rnd, -4f, 4f), 0f, R(rnd, -4f, 4f)));
                y += 0.26f;
            }
            Cyl(root, "Hole", new Vector3(0f, y + 0.003f, 0f), 0.38f, 0.01f, Charred);
            if (Chance(rnd, 0.5))
                Part(PrimitiveType.Cylinder, root, "Tyre", new Vector3(0.62f, 0.36f, 0f), new Vector3(0.75f, 0.13f, 0.75f), Rubber, new Vector3(0f, R(rnd, -30f, 30f), 70f));
            return root;
        }

        /// <summary>3-6 oil drums (rusty or faded paint), some tipped over.</summary>
        public static Transform DrumGroup(Transform parent, int seed)
        {
            var rnd = new System.Random(seed);
            var root = Group(parent, "Oil drums", Vector3.zero);
            int n = 3 + rnd.Next(4);
            var used = new List<Vector3>(8);
            for (int i = 0; i < n; i++)
            {
                if (!Place(rnd, 0.8f, 0.62f, used, out var p)) continue;
                double c = rnd.NextDouble();
                Color col = c < 0.4 ? Rust : c < 0.55 ? RustDark : Faded[rnd.Next(Faded.Length)];
                Drum(root, rnd, p, col, Chance(rnd, 0.3));
            }
            return root;
        }

        /// <summary>A dead fridge lying on its back, door hanging open.</summary>
        public static Transform DeadFridge(Transform parent, int seed)
        {
            var rnd = new System.Random(seed);
            var root = Group(parent, "Dead fridge", Vector3.zero);
            root.localRotation = Quaternion.Euler(0f, R(rnd, 0f, 360f), R(rnd, -3f, 3f));
            Box(root, "Fridge", new Vector3(0f, 0.34f, 0f), new Vector3(0.75f, 0.68f, 1.7f), FridgeWhite);
            Box(root, "Inside", new Vector3(0f, 0.685f, 0f), new Vector3(0.62f, 0.02f, 1.55f), CharredGrey);
            var hinge = Group(root, "Door hinge", new Vector3(0.375f, 0.68f, 0f));
            hinge.localRotation = Quaternion.Euler(0f, 0f, -R(rnd, 25f, 65f));
            Box(hinge, "Door", new Vector3(-0.375f, 0.03f, 0f), new Vector3(0.75f, 0.06f, 1.68f), FridgeWhite * 0.95f);
            Box(hinge, "Handle", new Vector3(-0.68f, 0.075f, 0.2f), new Vector3(0.05f, 0.04f, 0.4f), Steel);
            Box(root, "Rust", new Vector3(-0.38f, R(rnd, 0.2f, 0.45f), R(rnd, -0.5f, 0.5f)), new Vector3(0.012f, 0.25f, R(rnd, 0.3f, 0.6f)), Rust);
            return root;
        }

        /// <summary>A wire shopping trolley (one wheel missing), upright or on its side.</summary>
        public static Transform ShoppingTrolley(Transform parent, int seed)
        {
            var rnd = new System.Random(seed);
            var root = Group(parent, "Shopping trolley", Vector3.zero);
            root.localRotation = Quaternion.Euler(0f, R(rnd, 0f, 360f), 0f);
            var t = Group(root, "Trolley", Vector3.zero);
            const float th = 0.025f, x = 0.28f, z0 = -0.45f, z1 = 0.45f, yb = 0.35f, yt = 0.8f;
            Color w = TrolleyWire;
            Rod(t, new Vector3(-x, yt, z1), new Vector3(x, yt, z1), th, w);
            Rod(t, new Vector3(-x, yt, z0), new Vector3(x, yt, z0), th, w);
            Rod(t, new Vector3(-x, yt, z0), new Vector3(-x, yt, z1), th, w);
            Rod(t, new Vector3(x, yt, z0), new Vector3(x, yt, z1), th, w);
            Rod(t, new Vector3(-0.22f, yb, z0), new Vector3(-0.22f, yb, z1 - 0.1f), th, w);
            Rod(t, new Vector3(0.22f, yb, z0), new Vector3(0.22f, yb, z1 - 0.1f), th, w);
            Rod(t, new Vector3(-0.22f, yb, z1 - 0.1f), new Vector3(-x, yt, z1), th, w);
            Rod(t, new Vector3(0.22f, yb, z1 - 0.1f), new Vector3(x, yt, z1), th, w);
            Rod(t, new Vector3(-0.22f, yb, z0), new Vector3(-x, 0.95f, z0 - 0.1f), th, w);   // back corners up to the handle
            Rod(t, new Vector3(0.22f, yb, z0), new Vector3(x, 0.95f, z0 - 0.1f), th, w);
            Box(t, "Handle", new Vector3(0f, 0.95f, z0 - 0.1f), new Vector3(2f * x + 0.06f, 0.05f, 0.05f), SignRed * 0.7f);
            Rod(t, new Vector3(-0.2f, 0.1f, z0), new Vector3(-0.2f, 0.1f, z1 - 0.05f), 0.035f, DarkSteel);
            Rod(t, new Vector3(0.2f, 0.1f, z0), new Vector3(0.2f, 0.1f, z1 - 0.05f), 0.035f, DarkSteel);
            int missing = rnd.Next(4);
            for (int i = 0; i < 4; i++)
            {
                if (i == missing) continue;
                Box(t, "Wheel", new Vector3((i & 1) == 0 ? -0.2f : 0.2f, 0.05f, (i & 2) == 0 ? z0 : z1 - 0.05f), new Vector3(0.04f, 0.1f, 0.1f), Rubber);
            }
            if (Chance(rnd, 0.4))
            {
                t.localPosition = new Vector3(0f, x + 0.02f, 0f);
                t.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }
            return root;
        }

        /// <summary>A junk pile within radius: a heap of scrap sheets, plus tyres, drums, a fridge, a trolley, loose doors and bits.</summary>
        public static Transform JunkPile(Transform parent, float radius, int seed)
        {
            var rnd = new System.Random(seed);
            radius = Mathf.Max(1.2f, radius);
            var root = Group(parent, "Junk pile", Vector3.zero);
            Color[] scrap = { Rust, RustDark, DarkSteel, Steel, CharredGrey };
            int sheets = 5 + rnd.Next(4);
            for (int i = 0; i < sheets; i++)
                Box(root, "Scrap", new Vector3(R(rnd, -0.5f, 0.5f), R(rnd, 0.1f, 0.5f), R(rnd, -0.5f, 0.5f)),
                    new Vector3(R(rnd, 0.4f, 1.2f), R(rnd, 0.05f, 0.25f), R(rnd, 0.4f, 1.2f)), scrap[rnd.Next(scrap.Length)],
                    new Vector3(R(rnd, -35f, 35f), R(rnd, 0f, 360f), R(rnd, -35f, 35f)));
            var used = new List<Vector3>(12) { Vector3.zero };
            int items = Mathf.Clamp(Mathf.RoundToInt(2f + radius), 3, 6);
            for (int i = 0; i < items; i++)
            {
                if (!Place(rnd, radius, 1.1f, used, out var p)) continue;
                Transform t;
                switch (rnd.Next(5))
                {
                    case 0: t = TyreStack(root, rnd.Next()); break;
                    case 1: t = DrumGroup(root, rnd.Next()); break;
                    case 2: t = DeadFridge(root, rnd.Next()); break;
                    case 3: t = ShoppingTrolley(root, rnd.Next()); break;
                    default:
                    {
                        t = Group(root, "Car door", Vector3.zero);
                        t.localRotation = Quaternion.Euler(R(rnd, -10f, 10f), R(rnd, 0f, 360f), 0f);
                        Box(t, "Door", new Vector3(0f, 0.05f, 0f), new Vector3(1.0f, 0.06f, 0.8f), Chance(rnd, 0.5) ? Rust : Faded[rnd.Next(Faded.Length)]);
                        Box(t, "Window", new Vector3(0.05f, 0.085f, 0.15f), new Vector3(0.7f, 0.01f, 0.35f), Glass);
                        break;
                    }
                }
                t.localPosition = p;
            }
            int bits = 4 + rnd.Next(5);
            for (int i = 0; i < bits; i++)
            {
                Vector3 p = RandomIn(rnd, radius);
                float s = R(rnd, 0.1f, 0.28f);
                Box(root, "Bit", p + new Vector3(0f, s * 0.3f, 0f), new Vector3(s, s * 0.6f, s * R(rnd, 0.6f, 1.6f)), scrap[rnd.Next(scrap.Length)],
                    new Vector3(R(rnd, -20f, 20f), R(rnd, 0f, 360f), R(rnd, -20f, 20f)));
            }
            return root;
        }

        // ================================================================ fence

        /// <summary>
        /// A barbed-wire fence along local +Z over length (centred): leaning posts every ~2.5 units, sagging strands
        /// (3, or 2 on runs over 24 units), missing posts and broken spans with strands dangling to the ground.
        /// </summary>
        public static Transform FenceRun(Transform parent, float length, int seed)
        {
            var rnd = new System.Random(seed);
            var root = Group(parent, "Barbed-wire fence", Vector3.zero);
            int strands = length <= 24f ? 3 : 2;
            float[] heights = strands == 3 ? new[] { 0.45f, 0.85f, 1.2f } : new[] { 0.55f, 1.1f };
            Color postCol = Chance(rnd, 0.5) ? PoleWoodDark : RustDark;
            bool havePrev = false;
            Vector3 prevBase = Vector3.zero, prevDir = Vector3.up;
            for (float z = -length / 2f; z <= length / 2f + 0.01f; z += R(rnd, 2.2f, 2.8f))
            {
                if (Chance(rnd, 0.12)) { havePrev = false; continue; }   // missing post: a gap
                Vector3 bas = new Vector3(R(rnd, -0.15f, 0.15f), 0f, z);
                Vector3 dir = Dir(R(rnd, 0f, 360f), Chance(rnd, 0.2) ? R(rnd, 15f, 35f) : R(rnd, 0f, 9f));
                Rod(root, bas, bas + dir * 1.35f, 0.08f, postCol);
                if (havePrev)
                {
                    bool broken = Chance(rnd, 0.15);
                    for (int s = 0; s < strands; s++)
                    {
                        Vector3 a = prevBase + prevDir * heights[s], b = bas + dir * heights[s];
                        if (!broken) Sag(root, a, b, R(rnd, 0.05f, 0.18f), 2, 0.02f, BarbWire);
                        else if (Chance(rnd, 0.6))
                            Sag(root, a, new Vector3(a.x + R(rnd, -0.4f, 0.4f), 0.02f, a.z + R(rnd, 0.6f, 1.4f)), 0.1f, 2, 0.02f, BarbWire);
                    }
                }
                havePrev = true;
                prevBase = bas;
                prevDir = dir;
            }
            return root;
        }

        // ================================================================ toxic waste (animated)

        /// <summary>2-4 rusty toxic barrels, one tipped and leaking a thin glowing stream into a pulsing green puddle.</summary>
        public static Transform LeakingBarrels(Transform parent, int seed)
        {
            var rnd = new System.Random(seed);
            var root = Group(parent, "Leaking barrels", Vector3.zero);
            root.localRotation = Quaternion.Euler(0f, R(rnd, 0f, 360f), 0f);
            var glow = new List<Renderer>(6);
            var puddle = Puddle(root, rnd, R(rnd, 0.9f, 1.3f), glow);
            int n = 2 + rnd.Next(3);
            float a0 = R(rnd, 0f, 360f);
            for (int i = 0; i < n; i++)
            {
                float ang = (a0 + i * 360f / n + R(rnd, -20f, 20f)) * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                Color col = Chance(rnd, 0.6) ? ToxicDrum : Rust;
                if (i == 0)
                {
                    // Tipped, its open end at the puddle's rim, a glowing trickle running out.
                    Vector3 c = dir * 1.0f + new Vector3(0f, 0.28f, 0f);
                    Part(PrimitiveType.Cylinder, root, "Barrel", c, new Vector3(0.55f, 0.425f, 0.55f), col, new Vector3(90f, Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, 0f));
                    var drip = GlowPart(PrimitiveType.Cube, root, "Leak", dir * 0.55f + new Vector3(0f, 0.03f, 0f), new Vector3(0.12f, 0.02f, 0.3f), ToxicGlow);
                    drip.transform.localRotation = Quaternion.LookRotation(dir);
                    glow.Add(drip.GetComponent<Renderer>());
                }
                else Drum(root, rnd, dir * R(rnd, 1.0f, 1.3f), col, Chance(rnd, 0.25));
            }
            AddPulse(root, glow, puddle, rnd);
            return root;
        }

        /// <summary>A glowing sickly-green waste puddle on a dark stain, pulsing gently; maybe a half-sunk drum lid.</summary>
        public static Transform WastePuddle(Transform parent, int seed)
        {
            var rnd = new System.Random(seed);
            var root = Group(parent, "Waste puddle", Vector3.zero);
            root.localRotation = Quaternion.Euler(0f, R(rnd, 0f, 360f), 0f);
            var glow = new List<Renderer>(5);
            var puddle = Puddle(root, rnd, R(rnd, 0.8f, 1.4f), glow);
            if (Chance(rnd, 0.4))
                Part(PrimitiveType.Cylinder, root, "Drum lid", new Vector3(R(rnd, -0.4f, 0.4f), 0.05f, R(rnd, -0.4f, 0.4f)), new Vector3(0.55f, 0.015f, 0.55f), Rust,
                    new Vector3(R(rnd, 8f, 20f), R(rnd, 0f, 360f), 0f));
            AddPulse(root, glow, puddle, rnd);
            return root;
        }

        static Transform Puddle(Transform root, System.Random rnd, float size, List<Renderer> glow)
        {
            Disc(root, "Toxic stain", Vector3.zero, size * R(rnd, 1.9f, 2.3f), size * R(rnd, 1.5f, 1.9f), 0.01f, R(rnd, 0f, 180f), ToxicStain);
            var g = Group(root, "Puddle", Vector3.zero);
            int n = 2 + rnd.Next(2);
            for (int i = 0; i < n; i++)
            {
                Vector3 p = i == 0 ? Vector3.zero : new Vector3(R(rnd, -0.4f, 0.4f), 0f, R(rnd, -0.4f, 0.4f)) * size;
                var d = GlowPart(PrimitiveType.Cylinder, g, "Glow", new Vector3(p.x, 0.02f + i * 0.004f, p.z),
                    new Vector3(size * R(rnd, 0.9f, 1.4f), 0.005f, size * R(rnd, 0.7f, 1.1f)), ToxicGlow);
                d.transform.localRotation = Quaternion.Euler(0f, R(rnd, 0f, 180f), 0f);
                glow.Add(d.GetComponent<Renderer>());
            }
            return g;
        }

        static void AddPulse(Transform root, List<Renderer> glow, Transform breathe, System.Random rnd)
        {
            var pulse = root.gameObject.AddComponent<GlowPulse>();
            pulse.Targets = glow.ToArray();
            pulse.Breathe = breathe;
            pulse.Dim = ToxicGlowDim;
            pulse.Bright = ToxicGlow;
            pulse.Speed = R(rnd, 1.1f, 1.7f);
            pulse.Phase = R(rnd, 0f, 6.28f);
        }

        // ================================================================ concrete

        /// <summary>A broken concrete slab (small, medium or large) resting on one edge, rusty rebar out of the break.</summary>
        public static Transform ConcreteChunk(Transform parent, int seed)
        {
            var rnd = new System.Random(seed);
            double s = rnd.NextDouble();
            return Chunk(parent, rnd, Vector3.zero, s < 0.4 ? 0 : s < 0.8 ? 1 : 2);
        }

        /// <summary>Concrete rubble within radius: 3-10 slabs of mixed sizes plus gravel and a dust patch.</summary>
        public static Transform ConcreteRubble(Transform parent, float radius, int seed)
        {
            var rnd = new System.Random(seed);
            radius = Mathf.Max(1f, radius);
            var root = Group(parent, "Concrete rubble", Vector3.zero);
            Disc(root, "Dust", Vector3.zero, radius * 2.1f, radius * 1.8f, 0.01f, R(rnd, 0f, 180f), new Color(0.5f, 0.49f, 0.46f));
            int n = Mathf.Clamp(Mathf.RoundToInt(3f + radius * 1.2f), 3, 10);
            var used = new List<Vector3>(12);
            for (int i = 0; i < n; i++)
            {
                if (!Place(rnd, radius, 0.9f, used, out var p)) continue;
                double s = rnd.NextDouble();
                Chunk(root, rnd, p, s < 0.4 ? 0 : s < 0.8 ? 1 : 2);
            }
            int gravel = 4 + rnd.Next(5);
            for (int i = 0; i < gravel; i++)
            {
                float sz = R(rnd, 0.1f, 0.25f);
                Box(root, "Gravel", RandomIn(rnd, radius) + new Vector3(0f, sz * 0.3f, 0f), new Vector3(sz, sz * 0.7f, sz * R(rnd, 0.7f, 1.4f)),
                    Chance(rnd, 0.5) ? Concrete : DarkConcrete, new Vector3(R(rnd, -25f, 25f), R(rnd, 0f, 360f), R(rnd, -25f, 25f)));
            }
            return root;
        }

        static Transform Chunk(Transform parent, System.Random rnd, Vector3 pos, int size)
        {
            float sx, th, sz;
            switch (size)
            {
                case 0: sx = R(rnd, 0.6f, 1.0f); th = R(rnd, 0.15f, 0.22f); sz = R(rnd, 0.5f, 0.9f); break;
                case 1: sx = R(rnd, 1.2f, 1.8f); th = R(rnd, 0.2f, 0.3f); sz = R(rnd, 1.0f, 1.5f); break;
                default: sx = R(rnd, 2.0f, 2.8f); th = R(rnd, 0.25f, 0.35f); sz = R(rnd, 1.6f, 2.2f); break;
            }
            var g = Group(parent, "Concrete chunk", pos);
            g.localRotation = Quaternion.Euler(0f, R(rnd, 0f, 360f), 0f);
            // Resting on its -Z edge, the +Z (broken) edge raised.
            float tilt = R(rnd, 3f, 22f), tr = tilt * Mathf.Deg2Rad;
            var s = Group(g, "Slab", new Vector3(0f, th / 2f * Mathf.Cos(tr) + sz / 2f * Mathf.Sin(tr) - 0.04f, 0f));
            s.localRotation = Quaternion.Euler(-tilt, 0f, R(rnd, -4f, 4f));
            Box(s, "Slab", Vector3.zero, new Vector3(sx, th, sz), Chance(rnd, 0.6) ? Concrete : DarkConcrete);
            if (Chance(rnd, 0.5))
            {
                float c = sx * R(rnd, 0.25f, 0.4f);
                Box(g, "Broken piece", new Vector3(R(rnd, -sx / 2f, sx / 2f), c * 0.25f, sz / 2f + c * 0.6f), new Vector3(c, c * 0.5f, c * R(rnd, 0.7f, 1.2f)), DarkConcrete,
                    new Vector3(R(rnd, -15f, 15f), R(rnd, 0f, 360f), R(rnd, -15f, 15f)));
            }
            int bars = size + 1 + rnd.Next(2);
            for (int i = 0; i < bars; i++)
            {
                Vector3 a = new Vector3(R(rnd, -sx * 0.4f, sx * 0.4f), R(rnd, -th * 0.2f, th * 0.2f), sz / 2f - 0.05f);
                Vector3 b = a + new Vector3(R(rnd, -0.15f, 0.15f), R(rnd, -0.1f, 0.3f), R(rnd, 0.3f, 0.8f));
                Rod(s, a, b, 0.035f, Rust);
                if (Chance(rnd, 0.4)) Rod(s, b, b + new Vector3(R(rnd, -0.2f, 0.2f), R(rnd, -0.35f, -0.15f), R(rnd, 0.05f, 0.25f)), 0.035f, Rust);
            }
            return g;
        }

        // ================================================================ flash shadow

        /// <summary>
        /// A free-standing ruined wall fragment (~3 wide, up to ~2.6 tall, jagged top, brick or concrete) with the dark
        /// silhouette of a person burnt onto a bleached patch of its face; rebar on top and rubble at its foot.
        /// </summary>
        public static Transform FlashShadowWall(Transform parent, int seed)
        {
            var rnd = new System.Random(seed);
            var root = Facing(parent, "Flash shadow wall", rnd, 25f);
            Color wall = Chance(rnd, 0.5) ? Brick : Concrete;
            Box(root, "Footing", new Vector3(0f, 0.1f, 0f), new Vector3(3.2f, 0.2f, 0.5f), DarkConcrete);
            // Four columns of different heights give a jagged broken top; the middle two are tall enough for the figure.
            float[] w = new float[4];
            float total = 0f;
            for (int i = 0; i < 4; i++) { w[i] = R(rnd, 0.6f, 0.9f); total += w[i]; }
            float x = -1.5f, tallTop = 0f, tallX = 0f;
            for (int i = 0; i < 4; i++)
            {
                float cw = w[i] * 3f / total;
                float h = (i == 1 || i == 2) ? R(rnd, 2.3f, 2.6f) : R(rnd, 1.0f, 1.9f);
                Box(root, "Wall", new Vector3(x + cw / 2f, h / 2f, 0f), new Vector3(cw + 0.01f, h, 0.35f), wall);
                if (h > tallTop) { tallTop = h; tallX = x + cw / 2f; }
                x += cw;
            }
            float fx = R(rnd, -0.25f, 0.25f), fz = -0.18f;
            Box(root, "Bleached", new Vector3(fx, 1.15f, fz), new Vector3(1.5f, 2.0f, 0.01f), BleachedWall);
            float sz = fz - 0.01f;
            Box(root, "Shadow", new Vector3(fx, 1.72f, sz), new Vector3(0.2f, 0.24f, 0.01f), FlashShadow);                           // head
            Box(root, "Shadow", new Vector3(fx, 1.3f, sz), new Vector3(0.34f, 0.58f, 0.01f), FlashShadow);                            // torso
            Box(root, "Shadow", new Vector3(fx - 0.09f, 0.72f, sz), new Vector3(0.12f, 0.62f, 0.01f), FlashShadow, new Vector3(0f, 0f, -4f)); // legs
            Box(root, "Shadow", new Vector3(fx + 0.09f, 0.72f, sz), new Vector3(0.12f, 0.62f, 0.01f), FlashShadow, new Vector3(0f, 0f, 4f));
            Box(root, "Shadow", new Vector3(fx - 0.24f, 1.3f, sz), new Vector3(0.09f, 0.55f, 0.01f), FlashShadow, new Vector3(0f, 0f, -8f));  // arm at side
            Box(root, "Shadow", new Vector3(fx + 0.27f, 1.6f, sz), new Vector3(0.09f, 0.5f, 0.01f), FlashShadow, new Vector3(0f, 0f, 35f));   // arm raised
            for (int i = 0; i < 2; i++)
            {
                Vector3 a = new Vector3(tallX + R(rnd, -0.25f, 0.25f), tallTop - 0.05f, R(rnd, -0.08f, 0.08f));
                Rod(root, a, a + Dir(R(rnd, 0f, 360f), R(rnd, 0f, 30f)) * R(rnd, 0.3f, 0.6f), 0.035f, Rust);
            }
            for (int i = 0; i < 3; i++)
            {
                float s = R(rnd, 0.2f, 0.45f);
                Box(root, "Rubble", new Vector3(R(rnd, -1.6f, 1.6f), s * 0.3f, R(rnd, -0.9f, -0.4f)), new Vector3(s, s * 0.6f, s * R(rnd, 0.8f, 1.4f)), wall,
                    new Vector3(R(rnd, -20f, 20f), R(rnd, 0f, 360f), R(rnd, -20f, 20f)));
            }
            return root;
        }

        // ================================================================ helpers

        static float R(System.Random rnd, float a, float b) => a + (float)rnd.NextDouble() * (b - a);
        static bool Chance(System.Random rnd, double p) => rnd.NextDouble() < p;

        /// <summary>Unit direction: yaw around Y (degrees), tilt away from straight up (degrees; 90 = horizontal).</summary>
        static Vector3 Dir(float yaw, float tilt)
        {
            float y = yaw * Mathf.Deg2Rad, t = tilt * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(t) * Mathf.Sin(y), Mathf.Cos(t), Mathf.Sin(t) * Mathf.Cos(y));
        }

        /// <summary>A root that faces local -Z, with a little random yaw.</summary>
        static Transform Facing(Transform parent, string name, System.Random rnd, float jitter)
        {
            var t = Group(parent, name, Vector3.zero);
            t.localRotation = Quaternion.Euler(0f, R(rnd, -jitter, jitter), 0f);
            return t;
        }

        /// <summary>A square bar (cube) from a to b in the parent's space.</summary>
        static void Rod(Transform parent, Vector3 a, Vector3 b, float thick, Color color)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 0.001f) return;
            var go = Part(PrimitiveType.Cube, parent, "Rod", (a + b) * 0.5f, new Vector3(thick, len, thick), color);
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, d / len);
        }

        /// <summary>A round bar (cylinder) from a to b in the parent's space.</summary>
        static void RoundRod(Transform parent, Vector3 a, Vector3 b, float thick, Color color)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 0.001f) return;
            var go = Part(PrimitiveType.Cylinder, parent, "Rod", (a + b) * 0.5f, new Vector3(thick, len / 2f, thick), color);
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, d / len);
        }

        /// <summary>A sagging wire from a to b as segs straight pieces (parabolic sag of depth sag at the middle).</summary>
        static void Sag(Transform parent, Vector3 a, Vector3 b, float sag, int segs, float thick, Color color)
        {
            Vector3 prev = a;
            for (int i = 1; i <= segs; i++)
            {
                float t = (float)i / segs;
                Vector3 p = Vector3.Lerp(a, b, t) - Vector3.up * (sag * 4f * t * (1f - t));
                Rod(parent, prev, p, thick, color);
                prev = p;
            }
        }

        static void Wheel(Transform parent, Vector3 pos, float diameter, float width, Color color)
            => Part(PrimitiveType.Cylinder, parent, "Wheel", pos, new Vector3(diameter, width / 2f, diameter), color, new Vector3(0f, 0f, 90f));

        static void Drum(Transform parent, System.Random rnd, Vector3 p, Color col, bool tipped)
        {
            if (tipped)
            {
                Part(PrimitiveType.Cylinder, parent, "Drum", p + new Vector3(0f, 0.275f, 0f), new Vector3(0.55f, 0.425f, 0.55f), col, new Vector3(0f, R(rnd, 0f, 360f), 90f));
                return;
            }
            Cyl(parent, "Drum", p + new Vector3(0f, 0.425f, 0f), 0.55f, 0.85f, col);
            if (Chance(rnd, 0.5)) Cyl(parent, "Band", p + new Vector3(0f, R(rnd, 0.25f, 0.6f), 0f), 0.57f, 0.06f, col == ToxicDrum ? Hazard * 0.8f : RustDark);
        }

        // No flat ground patches under clutter (ash ovals, scorch and dust discs): the pieces stand on the bare ground.
        // (Kept as a no-op so the random numbers each piece uses come out as before.)
        static void Disc(Transform parent, string name, Vector3 p, float sx, float sz, float y, float yaw, Color color) { }

        static Vector3 RandomIn(System.Random rnd, float radius)
        {
            float a = R(rnd, 0f, Mathf.PI * 2f), r = radius * Mathf.Sqrt((float)rnd.NextDouble());
            return new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
        }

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
    /// Gently pulses the glow of toxic puddles: lerps the shared glow material's colour per renderer through one
    /// cached MaterialPropertyBlock (no material copies, no allocations per frame) and breathes the puddle's size by
    /// a few percent. Added by ClutterProps.LeakingBarrels / WastePuddle.
    /// </summary>
    public sealed class GlowPulse : MonoBehaviour
    {
        public Renderer[] Targets;
        public Transform Breathe;
        public Color Dim, Bright;
        public float Speed = 1.4f, Phase;

        static int baseColorId = -1, colorId;
        MaterialPropertyBlock block;
        Vector3 baseScale;

        void Start()
        {
            if (baseColorId < 0)
            {
                baseColorId = Shader.PropertyToID("_BaseColor");
                colorId = Shader.PropertyToID("_Color");
            }
            block = new MaterialPropertyBlock();
            if (Breathe != null) baseScale = Breathe.localScale;
        }

        void Update()
        {
            if (block == null || Targets == null) return;
            float t = 0.5f + 0.5f * Mathf.Sin(Time.time * Speed + Phase);
            Color c = Color.Lerp(Dim, Bright, t);
            block.SetColor(baseColorId, c);
            block.SetColor(colorId, c);
            for (int i = 0; i < Targets.Length; i++)
                if (Targets[i] != null) Targets[i].SetPropertyBlock(block);
            if (Breathe != null)
            {
                float k = 1f + 0.04f * t;
                Breathe.localScale = new Vector3(baseScale.x * k, baseScale.y, baseScale.z * k);
            }
        }
    }
}

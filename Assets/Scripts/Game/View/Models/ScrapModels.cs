using UnityEngine;

namespace Wasteland
{
    /// <summary>
    /// A built scrap pile. Its pieces sit in four layers: layer 0 is the core that stays to the end, layers 3, 2 and 1
    /// are stripped away as the pile drops below 75%, 50% and 25%.
    /// </summary>
    public class ScrapPile
    {
        public readonly GameObject[] Layers = new GameObject[4];
        public int Tier;            // 0 tiny, 1 small, 2 medium, 3 big (wrecks); salvage uses 0
        public string Variant;
        public bool KeepScale;      // ruins: keep the footprint, only strip layers
        int shownStep = -1;
        float shownSize = -1f;

        static readonly float[] StepScale = { 0f, 0.74f, 0.85f, 0.94f, 1f };

        /// <summary>Applies the depletion step for "left" (0..1). size scales the whole pile (salvage grows with its amount).</summary>
        public void Show(Transform body, float left, float size)
        {
            int step = left > 0.75f ? 4 : left > 0.5f ? 3 : left > 0.25f ? 2 : 1;
            if (step == shownStep && Mathf.Abs(size - shownSize) < 0.001f) return;
            shownStep = step;
            shownSize = size;
            for (int i = 1; i < 4; i++)
            {
                bool on = step > i;
                if (Layers[i].activeSelf != on) Layers[i].SetActive(on);
            }
            if (KeepScale) return;
            float s = StepScale[step] * size;
            body.localScale = new Vector3(s, s * StepScale[step], s);
        }
    }

    /// <summary>
    /// Code-built scrap piles for resource nodes: wrecks picked by size tier and a stable per-node seed, and
    /// salvage heaps left where things were destroyed. All parts share per-colour materials and have no colliders.
    /// </summary>
    public static class ScrapModels
    {
        static readonly Color[] Rust =
        {
            new Color(0.45f, 0.24f, 0.13f), new Color(0.36f, 0.27f, 0.2f),
            new Color(0.3f, 0.32f, 0.3f), new Color(0.5f, 0.36f, 0.2f)
        };
        static readonly Color[] Paint =
        {
            new Color(0.3f, 0.38f, 0.42f), new Color(0.6f, 0.5f, 0.25f), new Color(0.32f, 0.38f, 0.28f),
            new Color(0.5f, 0.22f, 0.16f), new Color(0.55f, 0.53f, 0.48f), new Color(0.45f, 0.24f, 0.13f)
        };
        static readonly Color Corrugated = new Color(0.52f, 0.5f, 0.46f);
        static readonly Color DarkMetal = new Color(0.22f, 0.21f, 0.2f);
        static readonly Color Tyre = new Color(0.1f, 0.1f, 0.1f);
        static readonly Color Glass = new Color(0.12f, 0.14f, 0.15f);
        static readonly Color Appliance = new Color(0.68f, 0.66f, 0.58f);
        static readonly Color BusYellow = new Color(0.66f, 0.52f, 0.2f);
        static readonly Color Olive = new Color(0.3f, 0.33f, 0.2f);
        static readonly Color Hazard = new Color(0.7f, 0.56f, 0.15f);
        static readonly Color OilStain = new Color(0.12f, 0.12f, 0.1f);
        static readonly Color Charred = new Color(0.17f, 0.16f, 0.15f);
        static readonly Color Soot = new Color(0.09f, 0.085f, 0.08f);
        static readonly Color SchoolYellow = new Color(0.72f, 0.57f, 0.2f);
        static readonly Color SignRed = new Color(0.6f, 0.16f, 0.12f);

        public static int TierOf(int max) => max <= 100 ? 0 : max <= 220 ? 1 : max <= 400 ? 2 : 3;

        /// <summary>Places parts into the pile's layers, in a movable local frame (so variants can be stacked and offset).</summary>
        class B
        {
            public Transform[] L = new Transform[4];
            public System.Random rng;
            public Vector3 fp = Vector3.zero;
            public Quaternion fr = Quaternion.identity;
            public float fs = 1f;
            public int shift;   // satellites: push every part to a later-stripped layer

            public float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            public bool Chance(double p) => rng.NextDouble() < p;
            public Color Pick(Color[] c) => c[rng.Next(c.Length)];

            public void Frame(Vector3 pos, float yaw, float pitch, float roll, float scale)
            {
                fp = pos; fr = Quaternion.Euler(pitch, yaw, roll); fs = scale;
            }

            public GameObject P(int layer, PrimitiveType t, string name, Vector3 pos, Vector3 scale, Color c, Vector3 euler)
            {
                int l = Mathf.Min(3, layer + shift);
                var go = ModelKit.Part(t, L[l], name, fp + fr * (pos * fs), scale * fs, c);
                go.transform.localRotation = fr * Quaternion.Euler(euler);
                return go;
            }
            public GameObject Box(int layer, string name, Vector3 pos, Vector3 scale, Color c, Vector3 euler = default(Vector3))
                => P(layer, PrimitiveType.Cube, name, pos, scale, c, euler);
            public GameObject Cyl(int layer, string name, Vector3 pos, float dia, float h, Color c, Vector3 euler = default(Vector3))
                => P(layer, PrimitiveType.Cylinder, name, pos, new Vector3(dia, h / 2f, dia), c, euler);
            public GameObject Ball(int layer, string name, Vector3 pos, Vector3 scale, Color c, Vector3 euler = default(Vector3))
                => P(layer, PrimitiveType.Sphere, name, pos, scale, c, euler);
            /// <summary>A wheel/tyre lying with its axle along local X.</summary>
            public GameObject Wheel(int layer, Vector3 pos, float dia, float width)
                => Cyl(layer, "Wheel", pos, dia, width, Tyre, new Vector3(0f, 0f, 90f));

            /// <summary>Loose bits of metal scattered in a ring.</summary>
            public void Debris(int layer, int n, float r0, float r1, float s0, float s1)
            {
                for (int i = 0; i < n; i++)
                {
                    float a = R(0f, Mathf.PI * 2f), d = R(r0, r1), sz = R(s0, s1);
                    Box(layer, "Scrap", new Vector3(Mathf.Cos(a) * d, sz * 0.25f, Mathf.Sin(a) * d), new Vector3(sz, sz * 0.45f, sz * 0.8f),
                        Rust[rng.Next(Rust.Length)], new Vector3(R(-30f, 30f), R(0f, 360f), R(-30f, 30f)));
                }
            }
        }

        static B NewBuilder(Transform body, int seed, out ScrapPile pile)
        {
            pile = new ScrapPile();
            var b = new B { rng = new System.Random(seed) };
            for (int i = 0; i < 4; i++)
            {
                var g = new GameObject("Layer " + i);
                g.transform.SetParent(body, false);
                pile.Layers[i] = g;
                b.L[i] = g.transform;
            }
            return b;
        }

        // ---------------- Wrecks ----------------

        /// <summary>Builds a wreck for a node with starting amount "max" under body. seed must be stable per node.</summary>
        /// <param name="bus">A 3-tile wreck (1x3 or 3x1 on the map): always the school bus, laid along the body's +Z.</param>
        public static ScrapPile BuildWreck(Transform body, int seed, int max, bool bus = false)
        {
            ScrapPile pile;
            var b = NewBuilder(body, seed, out pile);
            int tier = bus ? 3 : TierOf(max);
            pile.Tier = tier;
            switch (tier)
            {
                case 0:
                {
                    b.Frame(Vector3.zero, 0f, 0f, 0f, 0.95f);
                    pile.Variant = Tiny(b, b.rng.Next(5));
                    b.Frame(Vector3.zero, 0f, 0f, 0f, 1f);
                    b.Debris(3, 2, 0.5f, 0.8f, 0.15f, 0.3f);
                    break;
                }
                case 1:
                {
                    b.Frame(Vector3.zero, 0f, 0f, 0f, 0.85f);
                    pile.Variant = b.Chance(0.3) ? BurntCar(b, b.rng.Next(3), PickPose(b)) : Small(b, b.rng.Next(6));
                    b.Frame(Vector3.zero, 0f, 0f, 0f, 1f);
                    b.Debris(3, 3, 0.6f, 0.95f, 0.18f, 0.32f);
                    break;
                }
                case 2:
                {
                    b.Ball(0, "Heap", new Vector3(0f, 0f, 0f), new Vector3(2.0f, 0.45f, 1.9f), DarkMetal * 1.15f);
                    b.Frame(new Vector3(0f, 0.08f, 0f), 0f, 0f, 0f, 0.85f);
                    pile.Variant = b.Chance(0.25) ? BurntCarMedium(b) : Medium(b, b.rng.Next(6));
                    // A smaller find at the edge that goes early.
                    float a = b.R(0f, 360f);
                    b.Frame(Quaternion.Euler(0f, a, 0f) * new Vector3(0.95f, 0f, 0f), b.R(0f, 360f), 0f, 0f, 0.5f);
                    b.shift = 2;
                    Tiny(b, b.rng.Next(5));
                    b.shift = 0;
                    b.Frame(Vector3.zero, 0f, 0f, 0f, 1f);
                    b.Debris(3, 4, 0.7f, 1.05f, 0.2f, 0.35f);
                    b.Debris(2, 2, 0.5f, 0.9f, 0.2f, 0.3f);
                    break;
                }
                default:
                {
                    if (bus)
                    {
                        // A school bus wreck (~5.3 long) filling its 3-tile node lengthwise, finds strewn beside it.
                        b.Frame(Vector3.zero, b.Chance(0.5) ? 0f : 180f, 0f, 0f, 1f);
                        pile.Variant = SchoolBus(b);
                        for (int i = 0; i < 2; i++)
                        {
                            float a = b.R(-40f, 40f) + i * 180f;
                            b.Frame(Quaternion.Euler(0f, a, 0f) * new Vector3(1.6f, 0f, 0f), b.R(0f, 360f), 0f, 0f, 0.5f);
                            b.shift = 1 + i;
                            Tiny(b, b.rng.Next(5));
                        }
                        b.shift = 0;
                        b.Frame(Vector3.zero, 0f, 0f, 0f, 1f);
                        b.Debris(3, 5, 1.2f, 1.8f, 0.2f, 0.4f);
                        b.Debris(2, 3, 1.0f, 1.5f, 0.2f, 0.35f);
                        break;
                    }
                    // A proper junk mountain: a mound, a big wreck on top, satellites around it.
                    b.Ball(0, "Mound", new Vector3(0f, 0.05f, 0f), new Vector3(2.3f, 0.9f, 2.1f), DarkMetal * 1.1f);
                    b.Ball(1, "Mound", new Vector3(b.R(-0.4f, 0.4f), 0.35f, b.R(-0.4f, 0.4f)), new Vector3(1.6f, 0.7f, 1.5f), Rust[1] * 0.8f);
                    for (int i = 0; i < 4; i++)
                        b.Box(i < 2 ? 1 : 2, "Sheet", new Vector3(b.R(-0.9f, 0.9f), 0.35f, b.R(-0.9f, 0.9f)), new Vector3(0.9f, 0.04f, 0.7f),
                            Corrugated * b.R(0.65f, 1f), new Vector3(b.R(-30f, 30f), b.R(0f, 360f), b.R(-30f, 30f)));
                    b.Frame(new Vector3(0f, 0.32f, 0f), b.R(-15f, 15f), b.R(-4f, 4f), b.R(-6f, 6f), 0.82f);
                    pile.Variant = Big(b, b.rng.Next(5));
                    for (int i = 0; i < 2; i++)
                    {
                        float a = b.R(0f, 360f) + i * 180f;
                        b.Frame(Quaternion.Euler(0f, a, 0f) * new Vector3(1.05f, 0f, 0f), b.R(0f, 360f), 0f, 0f, 0.5f);
                        b.shift = 1 + i;
                        Tiny(b, b.rng.Next(5));
                    }
                    b.shift = 0;
                    b.Frame(Vector3.zero, 0f, 0f, 0f, 1f);
                    b.Debris(3, 6, 0.9f, 1.3f, 0.2f, 0.4f);
                    b.Debris(2, 3, 0.7f, 1.1f, 0.2f, 0.35f);
                    break;
                }
            }
            return pile;
        }

        static string Tiny(B b, int v)
        {
            switch (v)
            {
                case 0: Barrels(b); return "Barrels";
                case 1: Fridges(b); return "Fridge pile";
                case 2: EngineBlock(b); return "Engine block";
                case 3: Tyres(b); return "Tyre stack";
                default: JunkHeap(b); return "Junk heap";
            }
        }

        static string Small(B b, int v)
        {
            switch (v)
            {
                case 0: Car(b, b.Pick(Paint), b.Chance(0.25)); return "Car";
                case 1: Shack(b); return "Shack";
                case 2: Rubble(b); return "Rubble";
                case 3: Container(b, b.Pick(Rust), 1.8f); return "Container";
                case 4: Boiler(b, b.Pick(Rust)); return "Boiler";
                default: Tractor(b, b.Chance(0.5) ? Paint[3] : Paint[2]); return "Tractor";
            }
        }

        static string Medium(B b, int v)
        {
            switch (v)
            {
                case 0: Bus(b, b.Chance(0.6) ? BusYellow : b.Pick(Paint)); return "Bus";
                case 1: Container(b, b.Pick(Rust), 2.4f); Barrels(b, new Vector3(-1.0f, 0f, 0.6f), 0.6f); return "Container + drums";
                case 2: Boiler(b, b.Pick(Rust)); EngineBlock(b, new Vector3(0.9f, 0f, -0.6f), 0.6f); return "Boiler + engine";
                case 3: Tractor(b, b.Chance(0.5) ? Paint[3] : Paint[2]); Tyres(b, new Vector3(-0.9f, 0f, -0.5f), 0.6f); return "Tractor + tyres";
                case 4: Girders(b, 1f); return "Girder pile";
                default: CarStack(b, 2); return "Car stack";
            }
        }

        static string Big(B b, int v)
        {
            switch (v)
            {
                case 0: Bus(b, b.Chance(0.6) ? BusYellow : b.Pick(Paint)); b.shift = 1; Car(b, b.Pick(Paint), false, new Vector3(0.25f, 1.5f, 0.3f), 0.7f, 25f); b.shift = 0; return "Bus with car on top";
                case 1: Tank(b); return "Tank wreck";
                case 2: CarStack(b, 3); return "Car tower";
                case 3: ContainerStack(b); return "Container stack";
                default: Girders(b, 1.4f); b.shift = 1; Boiler(b, b.Pick(Rust), new Vector3(0.2f, 0.9f, 0f), 0.6f); b.shift = 0; return "Girder heap";
            }
        }

        // ---------------- Burnt cars and the school bus ----------------

        /// <summary>0 upright (62%), 1 on its roof (20%), 2 on its side (18%).</summary>
        static int PickPose(B b)
        {
            double r = b.rng.NextDouble();
            return r < 0.62 ? 0 : r < 0.82 ? 1 : 2;
        }

        static string BurntCarMedium(B b)
        {
            string name = BurntCar(b, b.rng.Next(3), PickPose(b));
            if (b.Chance(0.5)) { Tyres(b, new Vector3(-1.1f, 0f, -0.7f), 0.55f); return name + " + tyres"; }
            Barrels(b, new Vector3(1.1f, 0f, 0.8f), 0.55f);
            return name + " + drums";
        }

        /// <summary>
        /// A burnt-out car (style 0 sedan, 1 pickup, 2 hatchback; ~2.3-2.9 long before the tier's scale): charred, rusty
        /// or faded paint, dark broken windows, maybe on bare rims. Stripping (layer 3 goes first): a loose door, popped
        /// lids, patches and the rear wheels; then the cabin, windows, front wheels and bumpers; then the body shell;
        /// the bare chassis stays to the end. Flipped or on-its-side cars keep the crushed shell (what touches the ground)
        /// as the core instead, so nothing is left floating.
        /// </summary>
        static string BurntCar(B b, int style, int pose)
        {
            Vector3 fp; Quaternion fr; float fs;
            Nest(b, Vector3.zero, 1f, out fp, out fr, out fs);
            double paint = b.rng.NextDouble();
            Color body = paint < 0.4 ? Charred : paint < 0.75 ? Rust[0] : b.Pick(Paint);
            Color patch = body == Charred ? Rust[0] : Soot;
            bool rims = b.Chance(0.5);
            float len, wid = 1.4f, lowH = 0.5f, cabL, cabZ, cabH;
            switch (style)
            {
                case 1: len = 2.9f; lowH = 0.55f; cabL = 0.95f; cabZ = 0.4f; cabH = 0.48f; break;
                case 2: len = 2.3f; wid = 1.32f; cabL = 1.2f; cabZ = -0.25f; cabH = 0.44f; break;
                default: len = 2.6f; cabL = 1.25f; cabZ = -0.12f; cabH = 0.42f; break;
            }
            float wr = rims ? 0.21f : 0.3f, lowY = wr + 0.12f, cabY = lowY + lowH / 2f + cabH / 2f, top = cabY + cabH / 2f;
            bool upright = pose == 0;
            int lChassis = upright ? 0 : 1, lShell = upright ? 1 : 0, lCab = upright ? 2 : 0, lWin = upright ? 2 : 1;

            // On the ground, unaffected by the car's pose.
            // (no ground stain disc under scrap: removed for a cleaner look)
            b.Box(3, "Loose door", new Vector3((b.Chance(0.5) ? 1f : -1f) * (wid * 0.5f + 0.6f), 0.05f, b.R(-0.6f, 0.6f)), new Vector3(0.95f, 0.05f, 0.8f), body,
                new Vector3(b.R(-5f, 5f), b.R(0f, 360f), b.R(-5f, 5f)));

            switch (pose)
            {
                case 1:
                    b.fp = fp + fr * (new Vector3(0f, top - 0.05f, 0f) * fs);
                    b.fr = fr * Quaternion.Euler(b.R(-3f, 3f), 0f, 180f + b.R(-4f, 4f));
                    break;
                case 2:
                    b.fp = fp + fr * (new Vector3(0f, wid / 2f + 0.12f, 0f) * fs);
                    b.fr = fr * Quaternion.Euler(b.R(-3f, 3f), 0f, (b.Chance(0.5) ? 90f : -90f) + b.R(-5f, 5f));
                    break;
                default:
                    b.fr = fr * Quaternion.Euler(b.R(-3f, 3f), 0f, b.R(-4f, 4f));
                    break;
            }
            b.Box(lChassis, "Chassis", new Vector3(0f, lowY - lowH * 0.3f, 0f), new Vector3(wid * 0.7f, lowH * 0.45f, len * 0.92f), DarkMetal);
            b.Box(lShell, "Body", new Vector3(0f, lowY, 0f), new Vector3(wid, lowH, len), body);
            b.Box(lShell, "Grille", new Vector3(0f, lowY, len / 2f + 0.01f), new Vector3(wid * 0.8f, lowH * 0.45f, 0.02f), Soot);
            b.Box(lCab, "Cabin", new Vector3(0f, cabY, cabZ), new Vector3(wid * 0.88f, cabH, cabL), body);
            b.Box(lWin, "Broken windows", new Vector3(0f, cabY + 0.02f, cabZ), new Vector3(wid * 0.9f, cabH * 0.58f, cabL + 0.03f), Glass);
            for (int s = -1; s <= 1; s += 2)
            {
                b.Box(2, "Bumper", new Vector3(0f, lowY - lowH * 0.3f, s * (len / 2f + 0.04f)), new Vector3(wid * 1.02f, 0.12f, 0.07f), Rust[1]);
                for (int k = -1; k <= 1; k += 2)
                {
                    var w = b.Cyl(k > 0 ? 2 : 3, "Wheel", new Vector3(s * wid / 2f, wr, k * (len / 2f - 0.5f)), wr * 2f, 0.24f, rims ? Rust[2] * 0.7f : Tyre, new Vector3(0f, 0f, 90f));
                    w.name = rims ? "Rim" : "Wheel";
                }
            }
            switch (style)
            {
                case 1:
                {
                    float bedEnd = cabZ - cabL / 2f, bedZ = (-len / 2f + bedEnd) / 2f, bedL = bedEnd + len / 2f, wy = lowY + lowH / 2f + 0.14f;
                    b.Box(2, "Bed side", new Vector3(-wid / 2f + 0.04f, wy, bedZ), new Vector3(0.07f, 0.28f, bedL), body);
                    b.Box(3, "Bed side", new Vector3(wid / 2f - 0.04f, wy, bedZ), new Vector3(0.07f, 0.28f, bedL), body);
                    b.Box(3, "Tailgate", new Vector3(0f, wy, -len / 2f + 0.04f), new Vector3(wid, 0.28f, 0.07f), patch);
                    break;
                }
                case 2:
                    b.Box(lCab, "Hatch", new Vector3(0f, cabY - 0.05f, cabZ - cabL / 2f - 0.12f), new Vector3(wid * 0.86f, cabH * 0.95f, 0.32f), body, new Vector3(35f, 0f, 0f));
                    break;
                default:
                    if (b.Chance(0.4))
                        b.Box(3, "Trunk lid", new Vector3(0f, lowY + lowH / 2f + 0.17f, -len / 2f + 0.38f), new Vector3(wid * 0.85f, 0.05f, 0.6f), patch, new Vector3(-32f, 0f, 0f));
                    break;
            }
            if (b.Chance(0.35))
                b.Box(3, "Hood", new Vector3(0f, lowY + lowH / 2f + 0.19f, len / 2f - 0.5f), new Vector3(wid * 0.85f, 0.05f, 0.72f), patch, new Vector3(28f, 0f, 0f));
            b.Box(3, "Patch", new Vector3(b.R(-0.25f, 0.25f), lowY + lowH / 2f + 0.007f, b.R(0.35f, len / 2f - 0.35f)),
                new Vector3(b.R(0.3f, 0.55f), 0.014f, b.R(0.3f, 0.55f)), patch);
            float side = b.Chance(0.5) ? 1f : -1f;
            b.Box(3, "Patch", new Vector3(side * (wid / 2f + 0.007f), lowY, b.R(-0.6f, 0.6f)), new Vector3(0.014f, lowH * 0.55f, b.R(0.4f, 0.85f)), b.Chance(0.5) ? Rust[0] : patch);
            Unnest(b, fp, fr, fs);
            return (style == 1 ? "Burnt pickup" : style == 2 ? "Burnt hatchback" : "Burnt sedan") + (pose == 1 ? " (on its roof)" : pose == 2 ? " (on its side)" : rims ? " (on rims)" : "");
        }

        /// <summary>
        /// A rusted school bus scaled down to a ~5.3 long landmark wreck (~1.9 tall), sagging to one side on flat tyres.
        /// Stripping: roof, rust patches, stop arm, a loose roof panel and the rear tyres go first; then the window
        /// band, pillars, windscreen, rear door and front tyres; then the lower body, hood and bumpers; the bare chassis
        /// frame and axles stay to the end.
        /// </summary>
        static string SchoolBus(B b)
        {
            Vector3 fp; Quaternion fr; float fs;
            Nest(b, Vector3.zero, 1f, out fp, out fr, out fs);
            // (no ground stain disc under scrap: removed for a cleaner look)
            b.Box(3, "Roof panel", new Vector3(b.Chance(0.5) ? 1.4f : -1.4f, 0.06f, b.R(-1.5f, 1.0f)), new Vector3(1.1f, 0.05f, 1.4f), SchoolYellow * 0.85f,
                new Vector3(b.R(-6f, 6f), b.R(0f, 360f), b.R(-6f, 6f)));
            b.fr = fr * Quaternion.Euler(b.R(-1.5f, 1.5f), 0f, (b.Chance(0.5) ? 1f : -1f) * b.R(2f, 5f));
            const float W = 1.6f, zb = -0.45f, bodyL = 4.4f;   // body z -2.65..1.75, hood to 2.45
            Color y = SchoolYellow * b.R(0.88f, 1.02f);
            // Core: chassis frame and axles.
            b.Box(0, "Chassis", new Vector3(0f, 0.32f, 0f), new Vector3(1.1f, 0.22f, 5.0f), DarkMetal);
            b.Box(0, "Axle", new Vector3(0f, 0.27f, 1.85f), new Vector3(1.5f, 0.1f, 0.12f), DarkMetal);
            b.Box(0, "Axle", new Vector3(0f, 0.27f, -1.6f), new Vector3(1.5f, 0.1f, 0.12f), DarkMetal);
            // Lower body.
            b.Box(1, "Lower body", new Vector3(0f, 0.78f, zb), new Vector3(W, 0.7f, bodyL), y);
            b.Box(1, "Stripe", new Vector3(0f, 1.02f, zb), new Vector3(W + 0.03f, 0.06f, bodyL), Soot);
            b.Box(1, "Stripe", new Vector3(0f, 0.8f, zb), new Vector3(W + 0.03f, 0.06f, bodyL), Soot);
            b.Box(1, "Hood", new Vector3(0f, 0.72f, 2.1f), new Vector3(1.45f, 0.62f, 0.7f), y);
            b.Box(1, "Grille", new Vector3(0f, 0.72f, 2.46f), new Vector3(0.9f, 0.36f, 0.03f), Soot);
            b.Box(1, "Bumper", new Vector3(0f, 0.42f, 2.55f), new Vector3(1.65f, 0.16f, 0.12f), Soot);
            b.Box(1, "Bumper", new Vector3(0f, 0.42f, -2.72f), new Vector3(1.65f, 0.16f, 0.12f), Soot);
            // Upper body: broken window band with pillars, windscreen, rear emergency door.
            b.Box(2, "Broken windows", new Vector3(0f, 1.4f, zb), new Vector3(W + 0.02f, 0.5f, bodyL - 0.1f), Glass);
            for (int i = 0; i < 5; i++)
                b.Box(2, "Pillar", new Vector3(0f, 1.4f, zb - bodyL / 2f + 0.3f + i * (bodyL - 0.6f) / 4f), new Vector3(W + 0.04f, 0.5f, 0.1f), y);
            b.Box(2, "Windscreen", new Vector3(0f, 1.4f, zb + bodyL / 2f + 0.01f), new Vector3(W * 0.9f, 0.48f, 0.04f), Glass);
            b.Box(2, "Rear door", new Vector3(0f, 1.05f, zb - bodyL / 2f - 0.01f), new Vector3(0.7f, 1.0f, 0.03f), DarkMetal);
            // Roof and loose bits.
            b.Box(3, "Roof", new Vector3(0f, 1.7f, zb), new Vector3(W * 0.97f, 0.1f, bodyL - 0.05f), new Color(0.7f, 0.66f, 0.52f));
            b.Box(3, "Stop arm", new Vector3(-(W / 2f + 0.04f), 1.25f, 1.2f), new Vector3(0.03f, 0.3f, 0.3f), SignRed);
            int rust = 2 + b.rng.Next(2);
            for (int i = 0; i < rust; i++)
            {
                float s = b.Chance(0.5) ? 1f : -1f;
                b.Box(3, "Rust", new Vector3(s * (W / 2f + 0.012f), b.R(0.6f, 1.0f), b.R(-2.4f, 1.5f)), new Vector3(0.012f, b.R(0.25f, 0.45f), b.R(0.4f, 0.9f)), Rust[0]);
            }
            // Flat tyres (squashed: the cylinder's local X ends up vertical).
            for (int k = 0; k < 2; k++)
                for (int s = -1; s <= 1; s += 2)
                    b.P(k == 0 ? 2 : 3, PrimitiveType.Cylinder, "Flat tyre", new Vector3(s * (W / 2f - 0.03f), 0.26f, k == 0 ? 1.85f : -1.6f),
                        new Vector3(0.52f, 0.12f, 0.68f), Tyre, new Vector3(0f, 0f, 90f));
            Unnest(b, fp, fr, fs);
            return "School bus";
        }

        // Each variant builds around the current frame. Optional (offset, scale) nest it inside the current frame.

        static void Nest(B b, Vector3 offset, float scale, out Vector3 fp, out Quaternion fr, out float fs)
        {
            fp = b.fp; fr = b.fr; fs = b.fs;
            b.fp = fp + fr * (offset * fs);
            b.fs = fs * scale;
        }
        static void Unnest(B b, Vector3 fp, Quaternion fr, float fs) { b.fp = fp; b.fr = fr; b.fs = fs; }

        static void Car(B b, Color color, bool tipped) => Car(b, color, tipped, Vector3.zero, 1f, 0f);

        static void Car(B b, Color color, bool tipped, Vector3 offset, float scale, float yaw)
        {
            Vector3 fp; Quaternion fr; float fs;
            Nest(b, offset, scale, out fp, out fr, out fs);
            b.fr = fr * Quaternion.Euler(0f, yaw, tipped ? 18f : 0f);
            b.Box(0, "Body", new Vector3(0f, 0.45f, 0f), new Vector3(1.5f, 0.55f, 2.6f), color);
            b.Box(0, "Rust patch", new Vector3(0.2f, 0.73f, 0.8f), new Vector3(0.9f, 0.02f, 0.7f), Rust[0]);
            b.Box(1, "Cabin", new Vector3(0f, 0.93f, -0.2f), new Vector3(1.3f, 0.42f, 1.2f), color * 0.8f);
            b.Box(1, "Windows", new Vector3(0f, 0.95f, -0.2f), new Vector3(1.32f, 0.24f, 1.0f), Glass);
            b.Wheel(2, new Vector3(-0.78f, 0.3f, 0.85f), 0.55f, 0.16f);
            b.Wheel(2, new Vector3(0.78f, 0.3f, 0.85f), 0.55f, 0.16f);
            b.Wheel(3, new Vector3(0.78f, 0.3f, -0.85f), 0.55f, 0.16f);
            b.Box(3, "Bonnet", new Vector3(1.15f, 0.06f, 1.0f), new Vector3(0.9f, 0.05f, 0.8f), color * 0.9f, new Vector3(0f, 30f, 8f));
            Unnest(b, fp, fr, fs);
        }

        static void CarStack(B b, int count)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3 fp; Quaternion fr; float fs;
                Nest(b, new Vector3(b.R(-0.15f, 0.15f), i * 0.62f, b.R(-0.2f, 0.2f)), 0.9f, out fp, out fr, out fs);
                b.fr = fr * Quaternion.Euler(b.R(-4f, 4f), b.R(-25f, 25f), b.R(-5f, 5f));
                int layer = i == 0 ? 0 : i == 1 ? 1 : 2;
                Color c = b.Pick(Paint);
                // Crushed cars: flat body, squashed cabin.
                b.Box(layer, "Crushed car", new Vector3(0f, 0.28f, 0f), new Vector3(1.5f, 0.5f, 2.5f), c);
                b.Box(layer, "Crushed cabin", new Vector3(0f, 0.56f, -0.2f), new Vector3(1.3f, 0.12f, 1.1f), c * 0.75f);
                b.Box(layer, "Windows", new Vector3(0f, 0.45f, -0.2f), new Vector3(1.52f, 0.12f, 1.0f), Glass);
                b.Wheel(Mathf.Min(3, layer + 2), new Vector3(0.78f, 0.22f, 0.85f), 0.45f, 0.14f);
                Unnest(b, fp, fr, fs);
            }
        }

        static void Bus(B b, Color color)
        {
            b.Box(0, "Lower body", new Vector3(0f, 0.5f, 0f), new Vector3(1.6f, 0.65f, 3.0f), color);
            b.Box(0, "Stripe", new Vector3(0f, 0.6f, 0f), new Vector3(1.62f, 0.08f, 3.02f), DarkMetal);
            b.Box(1, "Upper body", new Vector3(0f, 1.1f, 0f), new Vector3(1.6f, 0.55f, 3.0f), color * 0.95f);
            b.Box(1, "Windows", new Vector3(0f, 1.12f, 0.1f), new Vector3(1.62f, 0.28f, 2.6f), Glass);
            b.Box(1, "Windscreen", new Vector3(0f, 1.08f, 1.51f), new Vector3(1.4f, 0.35f, 0.02f), Glass);
            b.Box(2, "Roof", new Vector3(0f, 1.4f, -0.2f), new Vector3(1.55f, 0.06f, 2.2f), color * 0.85f);
            b.Box(2, "Roof rack", new Vector3(0.1f, 1.5f, 0.3f), new Vector3(1.1f, 0.12f, 1.0f), Rust[0]);
            b.Box(3, "Roof panel", new Vector3(1.1f, 0.1f, -1.0f), new Vector3(1.0f, 0.05f, 1.2f), color * 0.85f, new Vector3(0f, 20f, 10f));
            for (int i = 0; i < 2; i++)
            {
                b.Wheel(i == 0 ? 2 : 3, new Vector3(-0.8f, 0.28f, i == 0 ? 1.0f : -1.0f), 0.55f, 0.18f);
                b.Wheel(i == 0 ? 3 : 2, new Vector3(0.8f, 0.28f, i == 0 ? 1.0f : -1.0f), 0.55f, 0.18f);
            }
        }

        static void Tractor(B b, Color color)
        {
            b.Box(0, "Chassis", new Vector3(0f, 0.55f, 0.1f), new Vector3(0.7f, 0.45f, 1.8f), color);
            b.Wheel(0, new Vector3(-0.6f, 0.62f, -0.5f), 1.25f, 0.32f);
            b.Wheel(1, new Vector3(0.6f, 0.62f, -0.5f), 1.25f, 0.32f);
            b.Wheel(2, new Vector3(-0.48f, 0.33f, 0.75f), 0.66f, 0.2f);
            b.Wheel(3, new Vector3(0.48f, 0.33f, 0.75f), 0.66f, 0.2f);
            b.Box(1, "Hood", new Vector3(0f, 0.92f, 0.5f), new Vector3(0.62f, 0.4f, 0.95f), color * 0.9f);
            b.Cyl(2, "Exhaust", new Vector3(0.2f, 1.35f, 0.75f), 0.1f, 0.6f, DarkMetal);
            b.Box(2, "Seat", new Vector3(0f, 1.0f, -0.45f), new Vector3(0.4f, 0.12f, 0.4f), DarkMetal);
            b.Box(3, "Cab post", new Vector3(-0.35f, 1.4f, -0.75f), new Vector3(0.07f, 0.9f, 0.07f), DarkMetal);
            b.Box(3, "Cab post", new Vector3(0.35f, 1.4f, -0.75f), new Vector3(0.07f, 0.9f, 0.07f), DarkMetal);
            b.Box(3, "Cab roof", new Vector3(0f, 1.85f, -0.6f), new Vector3(0.95f, 0.05f, 0.7f), color * 0.8f, new Vector3(12f, 0f, 6f));
        }

        static void Shack(B b)
        {
            b.Box(0, "Wall", new Vector3(-0.75f, 0.6f, 0f), new Vector3(0.08f, 1.2f, 2f), Corrugated);
            b.Box(1, "Wall", new Vector3(0f, 0.45f, -0.95f), new Vector3(1.5f, 0.9f, 0.08f), Corrugated * 0.85f, new Vector3(-12f, 0f, 0f));
            b.Box(2, "Roof", new Vector3(0.05f, 0.75f, 0.1f), new Vector3(1.8f, 0.06f, 2.1f), b.Pick(Rust), new Vector3(8f, 0f, -24f));
            b.Box(0, "Door", new Vector3(0.6f, 0.06f, 0.75f), new Vector3(0.7f, 0.05f, 1.1f), Rust[2], new Vector3(0f, 30f, 0f));
            b.Cyl(3, "Stove pipe", new Vector3(-0.5f, 0.15f, 0.6f), 0.18f, 0.9f, DarkMetal, new Vector3(90f, 40f, 0f));
            b.Debris(3, 3, 0.4f, 0.9f, 0.2f, 0.4f);
        }

        static void Rubble(B b)
        {
            b.Ball(0, "Mound", new Vector3(0f, 0.1f, 0f), new Vector3(2.1f, 0.7f, 1.9f), DarkMetal * 1.2f);
            for (int i = 0; i < 4; i++)
                b.Box(i < 2 ? 1 : 2, "Girder", new Vector3(b.R(-0.4f, 0.4f), 0.35f + i * 0.08f, b.R(-0.4f, 0.4f)),
                    new Vector3(0.14f, 0.2f, b.R(1.6f, 2.4f)), Rust[i % Rust.Length], new Vector3(b.R(-15f, 15f), i * 47f + b.R(0f, 20f), b.R(-10f, 10f)));
            for (int i = 0; i < 3; i++)
                b.Box(3, "Sheet", new Vector3(b.R(-0.6f, 0.6f), 0.3f, b.R(-0.6f, 0.6f)), new Vector3(0.9f, 0.04f, 0.7f),
                    Corrugated * b.R(0.7f, 1f), new Vector3(b.R(-25f, 25f), b.R(0f, 360f), b.R(-25f, 25f)));
        }

        static void Container(B b, Color color, float length)
        {
            b.Box(0, "Container", new Vector3(0f, 0.55f, -0.2f), new Vector3(1.2f, 1.1f, length), color, new Vector3(0f, 0f, 8f));
            int ribs = Mathf.RoundToInt(length / 0.6f);
            for (int i = 0; i < ribs; i++)
                b.Box(1, "Rib", new Vector3(0.62f, 0.55f, -0.2f - length / 2f + 0.3f + i * (length - 0.6f) / Mathf.Max(1, ribs - 1)),
                    new Vector3(0.04f, 1.05f, 0.08f), color * 0.7f, new Vector3(0f, 0f, 8f));
            b.Box(2, "Door", new Vector3(-0.2f, 0.04f, -0.2f + length / 2f + 0.6f), new Vector3(1.1f, 0.05f, 0.9f), color * 0.85f, new Vector3(0f, 15f, 0f));
            for (int i = 0; i < 3; i++)
            {
                bool tipped = b.Chance(0.5);
                b.Cyl(i == 0 ? 2 : 3, "Drum", new Vector3(-0.95f + b.R(0f, 0.3f), tipped ? 0.22f : 0.4f, 0.4f + i * 0.45f), 0.42f, 0.8f,
                    i == 1 ? Hazard : Rust[(i + 2) % Rust.Length], tipped ? new Vector3(90f, b.R(0f, 180f), 0f) : Vector3.zero);
            }
        }

        static void ContainerStack(B b)
        {
            Color c1 = b.Pick(Rust), c2 = b.Pick(Paint);
            b.Box(0, "Container", new Vector3(0f, 0.55f, 0f), new Vector3(1.25f, 1.1f, 2.7f), c1);
            b.Box(1, "Container", new Vector3(0.15f, 1.65f, 0.1f), new Vector3(1.2f, 1.1f, 2.4f), c2, new Vector3(0f, 18f, 3f));
            b.Box(1, "Doors", new Vector3(0.15f, 1.65f, 0.1f), new Vector3(1.0f, 0.9f, 2.42f), c2 * 0.75f, new Vector3(0f, 18f, 3f));
            for (int i = 0; i < 4; i++)
                b.Box(2, "Rib", new Vector3(0.64f, 0.55f, -1.05f + i * 0.7f), new Vector3(0.04f, 1.05f, 0.08f), c1 * 0.7f);
            b.Box(2, "Ladder", new Vector3(-0.66f, 1.0f, 0.6f), new Vector3(0.05f, 1.9f, 0.35f), DarkMetal, new Vector3(0f, 0f, -8f));
            b.Box(3, "Tarp", new Vector3(0.2f, 2.25f, 0.1f), new Vector3(1.1f, 0.06f, 1.4f), Paint[2], new Vector3(6f, 30f, -8f));
        }

        static void Boiler(B b, Color color) => Boiler(b, color, Vector3.zero, 1f);

        static void Boiler(B b, Color color, Vector3 offset, float scale)
        {
            Vector3 fp; Quaternion fr; float fs;
            Nest(b, offset, scale, out fp, out fr, out fs);
            b.Cyl(0, "Tank", new Vector3(0f, 0.55f, 0f), 1.1f, 2.2f, color, new Vector3(90f, 0f, 0f));
            b.Cyl(1, "Band", new Vector3(0f, 0.55f, 0.5f), 1.16f, 0.12f, DarkMetal, new Vector3(90f, 0f, 0f));
            b.Cyl(1, "Band", new Vector3(0f, 0.55f, -0.5f), 1.16f, 0.12f, DarkMetal, new Vector3(90f, 0f, 0f));
            b.Cyl(2, "Pipe stub", new Vector3(0f, 1.1f, -0.4f), 0.2f, 0.6f, DarkMetal);
            b.Cyl(3, "Pipe", new Vector3(0.75f, 0.12f, 0.3f), 0.16f, 1.2f, Rust[1], new Vector3(90f, 35f, 0f));
            b.Debris(3, 3, 0.6f, 1.0f, 0.25f, 0.5f);
            Unnest(b, fp, fr, fs);
        }

        static void Girders(B b, float height)
        {
            b.Ball(0, "Base heap", new Vector3(0f, 0f, 0f), new Vector3(1.9f, 0.5f, 1.8f), DarkMetal * 1.2f);
            int n = 7;
            for (int i = 0; i < n; i++)
            {
                int layer = i < 2 ? 0 : i < 4 ? 1 : i < 6 ? 2 : 3;
                float y = 0.2f + i * 0.16f * height;
                Color c = Rust[i % Rust.Length];
                Vector3 e = new Vector3(b.R(-20f, 20f), i * 61f + b.R(0f, 25f), b.R(-12f, 12f));
                Vector3 p = new Vector3(b.R(-0.3f, 0.3f), y, b.R(-0.3f, 0.3f));
                float len = b.R(1.8f, 2.4f);
                // I-beam: web plus two flanges.
                b.Box(layer, "Girder web", p, new Vector3(0.05f, 0.22f, len), c, e);
                var q = Quaternion.Euler(e);
                b.Box(layer, "Girder flange", p + q * new Vector3(0f, 0.11f, 0f), new Vector3(0.2f, 0.04f, len), c, e);
                b.Box(layer, "Girder flange", p + q * new Vector3(0f, -0.11f, 0f), new Vector3(0.2f, 0.04f, len), c, e);
            }
            b.Box(3, "Sheet", new Vector3(b.R(-0.5f, 0.5f), 0.25f, b.R(-0.5f, 0.5f)), new Vector3(1.0f, 0.04f, 0.8f), Corrugated, new Vector3(b.R(-20f, 20f), b.R(0f, 360f), 10f));
        }

        static void Tank(B b)
        {
            Color hull = Olive * b.R(0.85f, 1.05f);
            b.Box(0, "Hull", new Vector3(0f, 0.55f, 0f), new Vector3(1.5f, 0.55f, 2.6f), hull);
            b.Box(0, "Glacis", new Vector3(0f, 0.6f, 1.35f), new Vector3(1.5f, 0.35f, 0.5f), hull * 0.9f, new Vector3(35f, 0f, 0f));
            b.Box(0, "Track", new Vector3(-0.85f, 0.35f, 0f), new Vector3(0.35f, 0.6f, 2.8f), DarkMetal);
            b.Box(1, "Track", new Vector3(0.85f, 0.35f, 0f), new Vector3(0.35f, 0.6f, 2.8f), DarkMetal);
            b.Box(2, "Turret", new Vector3(0.1f, 1.05f, -0.2f), new Vector3(1.1f, 0.45f, 1.2f), hull * 0.95f, new Vector3(0f, 35f, 4f));
            b.Cyl(2, "Gun", new Vector3(0.55f, 0.95f, 0.65f), 0.14f, 1.6f, DarkMetal, new Vector3(100f, 35f, 0f));
            b.Box(3, "Hatch", new Vector3(-0.9f, 0.06f, -1.3f), new Vector3(0.45f, 0.06f, 0.45f), hull, new Vector3(0f, 20f, 10f));
            b.Box(3, "Track links", new Vector3(1.3f, 0.06f, -0.6f), new Vector3(0.35f, 0.08f, 1.3f), DarkMetal, new Vector3(0f, 25f, 0f));
            b.Box(1, "Star", new Vector3(-0.3f, 0.84f, 0.2f), new Vector3(0.35f, 0.02f, 0.35f), new Color(0.75f, 0.73f, 0.65f), new Vector3(0f, 45f, 0f));
        }

        static void Barrels(B b) => Barrels(b, Vector3.zero, 1f);

        static void Barrels(B b, Vector3 offset, float scale)
        {
            Vector3 fp; Quaternion fr; float fs;
            Nest(b, offset, scale, out fp, out fr, out fs);
            // (no ground stain disc under scrap: removed for a cleaner look)
            for (int i = 0; i < 6; i++)
            {
                int layer = i < 2 ? 0 : i < 3 ? 1 : i < 5 ? 2 : 3;
                bool tipped = i >= 3 && b.Chance(0.6);
                float a = i * 1.1f, d = i == 0 ? 0f : 0.45f + (i % 2) * 0.12f;
                Color c = i % 3 == 0 ? Hazard : i % 3 == 1 ? Rust[0] : Paint[0];
                b.Cyl(layer, "Drum", new Vector3(Mathf.Cos(a) * d, tipped ? 0.22f : 0.4f, Mathf.Sin(a) * d), 0.44f, 0.8f, c,
                    tipped ? new Vector3(90f, b.R(0f, 180f), 0f) : Vector3.zero);
            }
            b.Cyl(1, "Drum on top", new Vector3(0.1f, 1.0f, 0.05f), 0.44f, 0.8f, Rust[3], new Vector3(b.R(-12f, 12f), 0f, b.R(-12f, 12f)));
            Unnest(b, fp, fr, fs);
        }

        static void Fridges(B b)
        {
            b.Box(0, "Fridge", new Vector3(0f, 0.3f, 0f), new Vector3(0.7f, 0.6f, 1.4f), Appliance * 0.95f, new Vector3(0f, 10f, 0f));
            b.Box(0, "Fridge door", new Vector3(0.36f, 0.3f, 0f), new Vector3(0.04f, 0.5f, 1.3f), Appliance * 0.8f, new Vector3(0f, 10f, 0f));
            b.Box(1, "Washer", new Vector3(-0.2f, 0.85f, 0.15f), new Vector3(0.6f, 0.6f, 0.6f), Appliance, new Vector3(5f, 25f, -6f));
            b.Cyl(1, "Porthole", new Vector3(-0.2f, 0.88f, 0.46f), 0.35f, 0.02f, Glass, new Vector3(90f, 25f, 0f));
            b.Box(2, "Stove", new Vector3(-0.7f, 0.3f, -0.4f), new Vector3(0.6f, 0.6f, 0.6f), Appliance * 0.75f, new Vector3(0f, -20f, 0f));
            b.Box(2, "Hob", new Vector3(-0.7f, 0.61f, -0.4f), new Vector3(0.5f, 0.02f, 0.5f), DarkMetal, new Vector3(0f, -20f, 0f));
            b.Box(3, "Loose door", new Vector3(0.75f, 0.05f, -0.7f), new Vector3(0.6f, 0.05f, 1.0f), Appliance * 0.85f, new Vector3(0f, 40f, 6f));
        }

        static void EngineBlock(B b) => EngineBlock(b, Vector3.zero, 1f);

        static void EngineBlock(B b, Vector3 offset, float scale)
        {
            Vector3 fp; Quaternion fr; float fs;
            Nest(b, offset, scale, out fp, out fr, out fs);
            // (no ground stain disc under scrap: removed for a cleaner look)
            b.Box(0, "Block", new Vector3(0f, 0.35f, 0f), new Vector3(0.8f, 0.6f, 1.1f), DarkMetal * 1.3f);
            b.Box(1, "Head", new Vector3(-0.2f, 0.75f, 0f), new Vector3(0.5f, 0.25f, 1.15f), Rust[2], new Vector3(0f, 0f, 20f));
            b.Box(1, "Head", new Vector3(0.2f, 0.75f, 0f), new Vector3(0.5f, 0.25f, 1.15f), Rust[2], new Vector3(0f, 0f, -20f));
            b.Cyl(2, "Flywheel", new Vector3(0f, 0.4f, -0.65f), 0.75f, 0.1f, DarkMetal, new Vector3(90f, 0f, 0f));
            b.Cyl(2, "Manifold", new Vector3(0.5f, 0.6f, 0f), 0.12f, 1.0f, Rust[0], new Vector3(90f, 0f, 0f));
            b.Wheel(3, new Vector3(0.75f, 0.12f, 0.55f), 0.7f, 0.24f).transform.localRotation = b.fr * Quaternion.Euler(0f, 30f, 0f);
            Unnest(b, fp, fr, fs);
        }

        static void Tyres(B b) => Tyres(b, Vector3.zero, 1f);

        static void Tyres(B b, Vector3 offset, float scale)
        {
            Vector3 fp; Quaternion fr; float fs;
            Nest(b, offset, scale, out fp, out fr, out fs);
            for (int s = 0; s < 2; s++)
            {
                int n = s == 0 ? 4 : 3;
                Vector3 c = s == 0 ? new Vector3(-0.3f, 0f, 0f) : new Vector3(0.45f, 0f, 0.35f);
                for (int i = 0; i < n; i++)
                {
                    int layer = i == 0 ? 0 : i == 1 ? 1 : i == 2 ? 2 : 3;
                    b.Cyl(layer, "Tyre", c + new Vector3(b.R(-0.05f, 0.05f), 0.12f + i * 0.24f, b.R(-0.05f, 0.05f)), 0.75f, 0.22f, Tyre,
                        new Vector3(b.R(-5f, 5f), 0f, b.R(-5f, 5f)));
                    b.Cyl(layer, "Hub", c + new Vector3(0f, 0.12f + i * 0.24f, 0f), 0.36f, 0.23f, DarkMetal * 1.4f);
                }
            }
            b.Cyl(3, "Loose tyre", new Vector3(-0.2f, 0.35f, 0.75f), 0.75f, 0.22f, Tyre, new Vector3(70f, 20f, 0f));
            Unnest(b, fp, fr, fs);
        }

        static void JunkHeap(B b)
        {
            b.Ball(0, "Heap", new Vector3(0f, 0.05f, 0f), new Vector3(1.4f, 0.55f, 1.3f), DarkMetal * 1.25f);
            b.Debris(1, 3, 0.1f, 0.4f, 0.3f, 0.45f);
            b.Box(2, "Sheet", new Vector3(0.1f, 0.3f, 0f), new Vector3(0.8f, 0.04f, 0.6f), Corrugated, new Vector3(20f, b.R(0f, 360f), 15f));
            b.Cyl(2, "Pipe", new Vector3(-0.2f, 0.35f, 0.1f), 0.12f, 1.2f, Rust[0], new Vector3(75f, b.R(0f, 360f), 0f));
            b.Debris(3, 3, 0.4f, 0.7f, 0.2f, 0.3f);
        }

        // ---------------- Salvage ----------------

        /// <summary>A heap left where something was destroyed. Size comes from its amount (see SalvageSize).</summary>
        public static ScrapPile BuildSalvage(Transform body, int seed)
        {
            ScrapPile pile;
            var b = NewBuilder(body, seed, out pile);
            int v = b.rng.Next(4);
            // (no ground stain disc under scrap: removed for a cleaner look)
            switch (v)
            {
                case 0:
                    pile.Variant = "Scrap heap";
                    b.Debris(0, 3, 0f, 0.3f, 0.35f, 0.55f);
                    b.Debris(1, 2, 0.2f, 0.5f, 0.3f, 0.5f);
                    b.Debris(2, 3, 0.3f, 0.7f, 0.25f, 0.45f);
                    b.Debris(3, 3, 0.5f, 0.9f, 0.2f, 0.35f);
                    break;
                case 1:
                    pile.Variant = "Burnt chassis";
                    b.Box(0, "Chassis", new Vector3(0f, 0.2f, 0f), new Vector3(0.9f, 0.25f, 1.5f), DarkMetal, new Vector3(0f, 0f, 8f));
                    b.Box(1, "Twisted panel", new Vector3(0.2f, 0.45f, 0.2f), new Vector3(0.8f, 0.05f, 0.9f), Rust[0], new Vector3(25f, 30f, 20f));
                    b.Wheel(2, new Vector3(-0.6f, 0.28f, 0.6f), 0.55f, 0.16f);
                    b.Box(2, "Plate", new Vector3(0.6f, 0.08f, -0.5f), new Vector3(0.6f, 0.06f, 0.5f), Olive, new Vector3(5f, 40f, 0f));
                    b.Debris(3, 4, 0.5f, 0.9f, 0.15f, 0.3f);
                    break;
                case 2:
                    pile.Variant = "Plates and crates";
                    b.Box(0, "Plate stack", new Vector3(0f, 0.12f, 0f), new Vector3(1.0f, 0.24f, 0.8f), Rust[2], new Vector3(0f, 15f, 0f));
                    b.Box(1, "Crate", new Vector3(-0.45f, 0.25f, 0.45f), new Vector3(0.5f, 0.5f, 0.5f), ModelKit.Wood * 0.8f, new Vector3(0f, 30f, 0f));
                    b.Box(2, "Plate", new Vector3(0.2f, 0.35f, -0.1f), new Vector3(0.8f, 0.05f, 0.6f), Rust[1], new Vector3(-10f, 60f, 12f));
                    b.Box(2, "Crate", new Vector3(0.55f, 0.2f, 0.5f), new Vector3(0.4f, 0.4f, 0.4f), ModelKit.Wood * 0.7f, new Vector3(0f, -20f, 8f));
                    b.Debris(3, 3, 0.5f, 0.9f, 0.15f, 0.3f);
                    break;
                default:
                    pile.Variant = "Pipe tangle";
                    b.Ball(0, "Heap", new Vector3(0f, 0f, 0f), new Vector3(1.2f, 0.45f, 1.1f), DarkMetal * 1.2f);
                    for (int i = 0; i < 4; i++)
                        b.Cyl(i < 2 ? 1 : 2, "Pipe", new Vector3(b.R(-0.3f, 0.3f), 0.3f + i * 0.06f, b.R(-0.3f, 0.3f)), 0.14f, b.R(1.0f, 1.5f), Rust[i % Rust.Length],
                            new Vector3(b.R(70f, 100f), i * 50f + b.R(0f, 30f), 0f));
                    b.Debris(3, 3, 0.4f, 0.8f, 0.15f, 0.3f);
                    break;
            }
            return pile;
        }

        /// <summary>Overall scale of a salvage heap holding "amount" scrap (a light bike's crumbs to a tank's wreck).</summary>
        public static float SalvageSize(int amount) => Mathf.Clamp(0.55f + amount / 160f, 0.55f, 1.3f);
    }
}

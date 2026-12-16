using UnityEngine;
using static Wasteland.ModelKit;

namespace Wasteland
{
    /// <summary>
    /// A strategic site's model. Ground staining stays under whatever is built there; everything in Detail (outcrops,
    /// wellhead, pool, effects) hides once a building stands on the site. Tick runs the gas deposit's bubbles and wisps.
    /// </summary>
    public class SiteModel
    {
        public GameObject Detail;
        Transform[] bubbles, wisps;
        Vector3[] bubbleHome, wispHome;
        float[] bubblePhase, wispPhase;
        Transform[] sheens;
        float time;

        Transform[] pulses, motes;
        Vector3[] pulseBase, moteHome;
        float[] motePhase;

        public void Tick(float dt)
        {
            if (pulses != null) TickRadioactive(dt);
            if (bubbles == null) return;
            time += dt;
            for (int i = 0; i < bubbles.Length; i++)
            {
                // Rise a little from the pool surface, swell, then pop (vanish) and start again.
                float t = (time * 0.55f + bubblePhase[i]) % 1f;
                float s = t < 0.85f ? Mathf.Lerp(0.04f, 0.16f, t / 0.85f) : 0f;
                bubbles[i].localPosition = bubbleHome[i] + new Vector3(0f, t * 0.12f, 0f);
                bubbles[i].localScale = new Vector3(s, s * 0.8f, s);
            }
            for (int i = 0; i < wisps.Length; i++)
            {
                // Faint gas puffs: drift up and sideways, grow, then shrink away.
                float t = (time * 0.22f + wispPhase[i]) % 1f;
                float s = Mathf.Sin(t * Mathf.PI) * (0.5f + 0.4f * wispPhase[i]);
                wisps[i].localPosition = wispHome[i] + new Vector3(t * 0.35f, t * 1.6f, t * 0.15f);
                wisps[i].localScale = new Vector3(s, s * 0.7f, s);
            }
            for (int i = 0; i < sheens.Length; i++)
                sheens[i].localRotation = Quaternion.Euler(0f, time * (8f + i * 5f) * (i % 2 == 0 ? 1f : -1f), 0f);
        }

        // ---------------- Iron site ----------------

        static readonly Color OreRed = new Color(0.52f, 0.24f, 0.15f);
        static readonly Color OreBrown = new Color(0.4f, 0.24f, 0.17f);
        static readonly Color OreDark = new Color(0.32f, 0.17f, 0.12f);
        static readonly Color Vein = new Color(0.24f, 0.25f, 0.27f);
        static readonly Color Stain = new Color(0.55f, 0.32f, 0.16f);
        static readonly Color SurveyBlue = new Color(0.45f, 0.6f, 0.8f);

        /// <summary>An iron ore deposit: rust-stained ground, boulder outcrops with dark metallic veins and glints,
        /// scattered ore, an abandoned ore cart on a rail stub, a pickaxe, and blue-topped survey stakes.</summary>
        public static SiteModel IronSite(Transform body, float w, float h, int seed)
        {
            var m = new SiteModel();
            var rng = new System.Random(seed);
            System.Func<float, float, float> R = (a, b) => a + (float)rng.NextDouble() * (b - a);

            // Ground staining (stays under a building).
            Cyl(body, "Stain", new Vector3(0f, 0.012f, 0f), w * 1.05f, 0.01f, Stain * 0.75f);
            for (int i = 0; i < 4; i++)
                Cyl(body, "Stain patch", new Vector3(R(-0.3f, 0.3f) * w, 0.018f + i * 0.005f, R(-0.3f, 0.3f) * h), R(1.2f, 2.4f), 0.01f, i % 2 == 0 ? Stain : Stain * 0.6f);

            m.Detail = new GameObject("Ore deposit");
            m.Detail.transform.SetParent(body, false);
            var d = m.Detail.transform;
            Color glint = new Color(0.85f, 0.86f, 0.9f);

            // Outcrops: clusters of chunky boulders with veins and glints.
            Vector2[] centres = { new Vector2(-0.22f, 0.2f), new Vector2(0.22f, 0.25f), new Vector2(0.05f, -0.2f), new Vector2(-0.3f, -0.25f) };
            for (int c = 0; c < centres.Length; c++)
            {
                Vector3 cp = new Vector3(centres[c].x * w, 0f, centres[c].y * h);
                int n = 2 + rng.Next(3);
                for (int k = 0; k < n; k++)
                {
                    float s = R(0.55f, 1.25f) * (c == 0 ? 1.15f : 1f);
                    Vector3 p = cp + new Vector3(R(-0.5f, 0.5f), s * 0.28f, R(-0.5f, 0.5f));
                    Vector3 e = new Vector3(R(-20f, 20f), R(0f, 360f), R(-20f, 20f));
                    Color col = k % 3 == 0 ? OreRed : k % 3 == 1 ? OreBrown : OreDark;
                    if (k % 2 == 0) Box(d, "Boulder", p, new Vector3(s, s * 0.65f, s * 0.85f), col, e);
                    else Part(PrimitiveType.Sphere, d, "Boulder", p, new Vector3(s, s * 0.7f, s * 0.9f), col, e);
                    // A dark metallic vein cutting through it, and a glint or two.
                    Box(d, "Vein", p + new Vector3(0f, s * 0.1f, 0f), new Vector3(s * 1.02f, 0.06f, s * 0.12f), Vein, e + new Vector3(0f, 0f, R(-25f, 25f)));
                    if (rng.NextDouble() < 0.7)
                        GlowPart(PrimitiveType.Sphere, d, "Glint", p + new Vector3(R(-0.2f, 0.2f) * s, s * 0.33f, R(-0.2f, 0.2f) * s), Vector3.one * 0.07f, glint);
                }
            }
            // Scattered ore chunks.
            for (int i = 0; i < 14; i++)
            {
                float s = R(0.15f, 0.32f);
                Box(d, "Ore chunk", new Vector3(R(-0.45f, 0.45f) * w, s * 0.3f, R(-0.45f, 0.45f) * h), new Vector3(s, s * 0.7f, s * 0.85f),
                    i % 3 == 0 ? Vein * 1.3f : OreRed * R(0.8f, 1.1f), new Vector3(R(-30f, 30f), R(0f, 360f), R(-30f, 30f)));
            }

            // Abandoned ore cart on a short rail stub (front-right).
            var cart = Group(d, "Ore cart", new Vector3(w * 0.28f, 0f, -h * 0.3f));
            cart.localRotation = Quaternion.Euler(0f, R(-25f, 25f) + 90f, 0f);
            for (int s = -1; s <= 1; s += 2)
                Box(cart, "Rail", new Vector3(s * 0.3f, 0.05f, 0f), new Vector3(0.06f, 0.06f, 2.4f), Rust * 0.9f);
            for (int k = 0; k < 5; k++)
                Box(cart, "Sleeper", new Vector3(0f, 0.025f, -1.0f + k * 0.5f), new Vector3(0.85f, 0.05f, 0.14f), Wood * 0.7f);
            Box(cart, "Rail end", new Vector3(0f, 0.15f, 1.15f), new Vector3(0.8f, 0.2f, 0.1f), Wood * 0.6f);
            Box(cart, "Tub", new Vector3(0f, 0.45f, -0.3f), new Vector3(0.7f, 0.45f, 0.95f), Rust, new Vector3(0f, 0f, 4f));
            Box(cart, "Tub rim", new Vector3(0f, 0.69f, -0.3f), new Vector3(0.74f, 0.05f, 0.99f), DarkSteel);
            Part(PrimitiveType.Sphere, cart, "Ore load", new Vector3(0f, 0.68f, -0.3f), new Vector3(0.6f, 0.3f, 0.85f), OreRed);
            for (int s = -1; s <= 1; s += 2)
                for (int k = -1; k <= 1; k += 2)
                    Cyl(cart, "Cart wheel", new Vector3(s * 0.3f, 0.17f, -0.3f + k * 0.32f), 0.3f, 0.06f, DarkSteel, new Vector3(0f, 0f, 90f));

            // A pickaxe leaning on the big outcrop.
            Vector3 pk = new Vector3(centres[0].x * w + 0.75f, 0f, centres[0].y * h - 0.5f);
            Strut(d, "Pick handle", pk, pk + new Vector3(-0.35f, 0.85f, 0.15f), 0.06f, Wood);
            Box(d, "Pick head", pk + new Vector3(-0.35f, 0.87f, 0.15f), new Vector3(0.5f, 0.07f, 0.07f), DarkSteel, new Vector3(0f, 25f, 15f));

            // Survey stakes with blue tops at the corners (stay out on the edge).
            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI / 2f + Mathf.PI / 4f;
                Vector3 sp = new Vector3(Mathf.Cos(a) * w * 0.55f, 0f, Mathf.Sin(a) * h * 0.55f);
                Box(d, "Stake", sp + new Vector3(0f, 0.35f, 0f), new Vector3(0.09f, 0.7f, 0.09f), Wood);
                Box(d, "Stake top", sp + new Vector3(0f, 0.68f, 0f), new Vector3(0.14f, 0.14f, 0.14f), SurveyBlue);
                Box(d, "Flag", sp + new Vector3(0.12f, 0.6f, 0f), new Vector3(0.18f, 0.12f, 0.02f), SurveyBlue * 0.9f);
            }
            return m;
        }

        // ---------------- Gas deposit ----------------

        static readonly Color OilPool = new Color(0.05f, 0.05f, 0.06f);
        static readonly Color OilStain = new Color(0.12f, 0.13f, 0.11f);
        static readonly Color Sulfur = new Color(0.6f, 0.48f, 0.24f);
        static readonly Color CraterMud = new Color(0.27f, 0.22f, 0.17f);
        static readonly Color StakeTop = new Color(0.12f, 0.11f, 0.1f);

        /// <summary>A natural gas / oil seep: stained, cracked ground, a black oily crater pool with a faint dark gloss,
        /// a rusted capped wellhead and a broken valve pipe, black oily bubbles rising and popping, and puffs of sooty dark smoke.</summary>
        public static SiteModel GasDeposit(Transform body, float w, float h, int seed)
        {
            var m = new SiteModel();
            var rng = new System.Random(seed);
            System.Func<float, float, float> R = (a, b) => a + (float)rng.NextDouble() * (b - a);

            // Ground staining with a sulphur-yellow tinge and cracks (stays under the refinery).
            Cyl(body, "Stain", new Vector3(0f, 0.012f, 0f), w * 1.08f, 0.01f, OilStain);
            Cyl(body, "Sulphur ring", new Vector3(0f, 0.018f, 0f), w * 0.78f, 0.01f, Sulfur * 0.6f);
            Cyl(body, "Inner stain", new Vector3(0f, 0.024f, 0f), w * 0.66f, 0.01f, OilStain * 0.8f);
            for (int i = 0; i < 9; i++)
            {
                float a = i * 40f + R(-12f, 12f);
                float len = R(0.5f, 1.0f);
                Vector3 dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                Box(body, "Crack", dir * (w * 0.34f + len / 2f) + new Vector3(0f, 0.03f, 0f), new Vector3(0.06f, 0.01f, len), OilPool, new Vector3(0f, a + R(-10f, 10f), 0f));
            }

            m.Detail = new GameObject("Gas seep");
            m.Detail.transform.SetParent(body, false);
            var d = m.Detail.transform;

            // Crater: a rim of low mud mounds around the pool, slightly off centre.
            Vector3 pc = new Vector3(-w * 0.08f, 0f, h * 0.05f);
            float pr = Mathf.Min(w, h) * 0.24f;
            for (int i = 0; i < 9; i++)
            {
                float a = i * 40f * Mathf.Deg2Rad + R(-0.2f, 0.2f);
                Vector3 p = pc + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (pr + 0.15f);
                float s = R(0.6f, 1.0f);
                Part(PrimitiveType.Sphere, d, "Rim", p, new Vector3(s, R(0.25f, 0.4f), s * 0.7f), i % 2 == 0 ? CraterMud : CraterMud * 0.8f, new Vector3(0f, -a * Mathf.Rad2Deg, 0f));
            }
            Cyl(d, "Pool", pc + new Vector3(0f, 0.05f, 0f), pr * 2f, 0.02f, OilPool);
            // A faint dark-grey gloss: thin see-through films drifting slowly on the black pool (no colour).
            Color[] sheen = { new Color(0.16f, 0.16f, 0.17f, 0.35f), new Color(0.1f, 0.1f, 0.11f, 0.4f), new Color(0.2f, 0.2f, 0.21f, 0.25f) };   // dark-grey gloss only
            m.sheens = new Transform[3];
            for (int i = 0; i < 3; i++)
            {
                var sg = Group(d, "Sheen", pc + new Vector3(0f, 0.065f + i * 0.004f, 0f));
                GlowPart(PrimitiveType.Cylinder, sg, "Film", new Vector3(R(-0.3f, 0.3f) * pr, 0f, R(-0.3f, 0.3f) * pr),
                    new Vector3(pr * R(0.8f, 1.2f), 0.002f, pr * R(0.5f, 0.8f)), sheen[i]);
                m.sheens[i] = sg;
            }

            // Rusted capped wellhead sticking out of the ground at an angle, and a broken valve pipe.
            Vector3 wh = new Vector3(w * 0.25f, 0f, -h * 0.2f);
            var well = Group(d, "Wellhead", wh);
            well.localRotation = Quaternion.Euler(8f, 20f, -6f);
            Cyl(well, "Casing", new Vector3(0f, 0.45f, 0f), 0.42f, 0.9f, Rust);
            Cyl(well, "Flange", new Vector3(0f, 0.9f, 0f), 0.62f, 0.1f, DarkSteel);
            for (int i = 0; i < 6; i++)
                Cyl(well, "Bolt", new Vector3(Mathf.Cos(i * 1.047f) * 0.26f, 0.97f, Mathf.Sin(i * 1.047f) * 0.26f), 0.06f, 0.06f, Steel);
            Cyl(well, "Cap", new Vector3(0f, 1.0f, 0f), 0.5f, 0.1f, Rust * 1.1f);
            Cyl(well, "Side outlet", new Vector3(0.3f, 0.6f, 0f), 0.16f, 0.4f, Rust * 0.9f, new Vector3(0f, 0f, 90f));
            Cyl(well, "Valve stem", new Vector3(0.5f, 0.75f, 0f), 0.05f, 0.3f, DarkSteel);
            Cyl(well, "Valve wheel", new Vector3(0.5f, 0.9f, 0f), 0.3f, 0.03f, new Color(0.6f, 0.2f, 0.15f));
            Box(well, "Warning plate", new Vector3(0f, 0.55f, -0.22f), new Vector3(0.25f, 0.18f, 0.02f), Hazard);
            Vector3 bp = new Vector3(-w * 0.32f, 0f, -h * 0.28f);
            Strut(d, "Broken pipe", bp + new Vector3(0f, 0.05f, 0f), bp + new Vector3(0.25f, 0.75f, 0.1f), 0.18f, Rust * 0.85f);
            Cyl(d, "Broken flange", bp + new Vector3(0.25f, 0.76f, 0.1f), 0.28f, 0.06f, DarkSteel, new Vector3(15f, 0f, -18f));
            Strut(d, "Fallen pipe", bp + new Vector3(0.4f, 0.08f, 0.5f), bp + new Vector3(1.6f, 0.08f, 0.9f), 0.16f, Rust * 0.75f);

            // Dark marker stakes with a hazard band at the corners.
            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI / 2f + Mathf.PI / 4f;
                Vector3 sp = new Vector3(Mathf.Cos(a) * w * 0.55f, 0f, Mathf.Sin(a) * h * 0.55f);
                Box(d, "Stake", sp + new Vector3(0f, 0.35f, 0f), new Vector3(0.09f, 0.7f, 0.09f), Wood);
                Box(d, "Stake top", sp + new Vector3(0f, 0.68f, 0f), new Vector3(0.14f, 0.14f, 0.14f), StakeTop);
                Box(d, "Stake band", sp + new Vector3(0f, 0.5f, 0f), new Vector3(0.11f, 0.08f, 0.11f), Hazard);
            }

            // Bubbles on the pool and gas wisps from the pool and the wellhead outlet.
            int nb = 6;
            m.bubbles = new Transform[nb]; m.bubbleHome = new Vector3[nb]; m.bubblePhase = new float[nb];
            for (int i = 0; i < nb; i++)
            {
                float a = R(0f, Mathf.PI * 2f), r = R(0f, pr * 0.75f);
                m.bubbleHome[i] = pc + new Vector3(Mathf.Cos(a) * r, 0.07f, Mathf.Sin(a) * r);
                m.bubblePhase[i] = (float)i / nb + R(0f, 0.1f);
                m.bubbles[i] = Part(PrimitiveType.Sphere, d, "Bubble", m.bubbleHome[i], Vector3.one * 0.1f, new Color(0.03f, 0.03f, 0.035f)).transform;   // black oily bubbles
            }
            int nw = 4;
            Color wispCol = new Color(0.09f, 0.075f, 0.06f, 0.42f);   // sooty, near-black smoke
            m.wisps = new Transform[nw]; m.wispHome = new Vector3[nw]; m.wispPhase = new float[nw];
            for (int i = 0; i < nw; i++)
            {
                m.wispHome[i] = i < 3 ? pc + new Vector3(R(-0.4f, 0.4f) * pr, 0.15f, R(-0.4f, 0.4f) * pr)
                                      : wh + new Vector3(0.55f, 0.65f, 0.1f);
                m.wispPhase[i] = (float)i / nw;
                var wg = GlowPart(PrimitiveType.Sphere, d, "Gas wisp", m.wispHome[i], Vector3.one * 0.3f, wispCol);
                m.wisps[i] = wg.transform;
            }
            m.Tick(0.01f);
            return m;
        }

        // ---------------- Radioactive site ----------------

        static readonly Color Scorch = new Color(0.16f, 0.15f, 0.12f);
        static readonly Color Sickly = new Color(0.42f, 0.48f, 0.2f);
        static readonly Color WasteYellow = new Color(0.78f, 0.62f, 0.12f);
        static readonly Color Glowing = new Color(0.62f, 1f, 0.25f);
        static readonly Color GlowHalo = new Color(0.6f, 1f, 0.25f, 0.28f);

        void TickRadioactive(float dt)
        {
            time += dt;
            // Slow glow pulse on the sludge pools and crystals.
            float k = 1f + 0.12f * Mathf.Sin(time * 1.6f);
            for (int i = 0; i < pulses.Length; i++)
            {
                float ki = 1f + (k - 1f) * (i % 2 == 0 ? 1f : -0.6f);
                pulses[i].localScale = pulseBase[i] * ki;
            }
            // Faint green motes drifting up, fading (shrinking) as they rise.
            for (int i = 0; i < motes.Length; i++)
            {
                float t = (time * 0.18f + motePhase[i]) % 1f;
                motes[i].localPosition = moteHome[i] + new Vector3(Mathf.Sin(time * 0.7f + i) * 0.15f, t * 2.2f, Mathf.Cos(time * 0.5f + i) * 0.15f);
                float s = 0.09f * Mathf.Sin(t * Mathf.PI);
                motes[i].localScale = new Vector3(s, s, s);
            }
        }

        /// <summary>A black trefoil (radiation symbol) on a yellow label, facing local -Z, centred on pos.</summary>
        internal static void Trefoil(Transform t, Vector3 pos, float size, Vector3 euler)
        {
            var g = Group(t, "Trefoil", pos);
            g.localRotation = Quaternion.Euler(euler);
            Box(g, "Label", Vector3.zero, new Vector3(size, size, 0.01f), WasteYellow * 1.15f);
            for (int k = 0; k < 3; k++)
            {
                var blade = Group(g, "Blade", new Vector3(0f, 0f, -0.006f));
                blade.localRotation = Quaternion.Euler(0f, 0f, 90f + k * 120f);
                Box(blade, "Blade", new Vector3(size * 0.26f, 0f, 0f), new Vector3(size * 0.32f, size * 0.3f, 0.01f), Rubber);
            }
            Cyl(g, "Hub", new Vector3(0f, 0f, -0.008f), size * 0.16f, 0.01f, Rubber, new Vector3(90f, 0f, 0f));
        }

        /// <summary>
        /// A contaminated waste dump: scorched, cracked ground with a sickly glow, a crater of glowing green sludge,
        /// leaking yellow waste drums with trefoils (some tipped, oozing), a half-buried ruptured containment cask,
        /// chain-link fence scraps with radiation placards, glowing crystals and slag. Sludge and crystals pulse
        /// slowly; faint green motes drift up.
        /// </summary>
        public static SiteModel RadioactiveSite(Transform body, float w, float h, int seed)
        {
            var m = new SiteModel();
            var rng = new System.Random(seed);
            System.Func<float, float, float> R = (a, b) => a + (float)rng.NextDouble() * (b - a);

            // Ground: scorched stain with a sickly yellow-green inner ring and cracks (stays under a building).
            Cyl(body, "Scorch", new Vector3(0f, 0.012f, 0f), w * 1.05f, 0.01f, Scorch);
            Cyl(body, "Sickly ring", new Vector3(0f, 0.018f, 0f), w * 0.8f, 0.01f, Sickly * 0.75f);
            Cyl(body, "Inner scorch", new Vector3(0f, 0.024f, 0f), w * 0.6f, 0.01f, Scorch * 1.2f);
            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f + R(-15f, 15f), len = R(0.5f, 1.0f);
                Vector3 dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                Box(body, "Crack", dir * (w * 0.33f + len / 2f) + new Vector3(0f, 0.03f, 0f), new Vector3(0.06f, 0.01f, len), Glowing * 0.45f, new Vector3(0f, a, 0f));
            }

            m.Detail = new GameObject("Contamination");
            m.Detail.transform.SetParent(body, false);
            var d = m.Detail.transform;
            var pulses = new System.Collections.Generic.List<Transform>();

            // Sludge crater with glowing pools.
            Vector3 pc = new Vector3(-w * 0.1f, 0f, h * 0.08f);
            float pr = Mathf.Min(w, h) * 0.2f;
            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f * Mathf.Deg2Rad + R(-0.2f, 0.2f);
                float s = R(0.55f, 0.9f);
                Part(PrimitiveType.Sphere, d, "Crater rim", pc + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (pr + 0.2f), new Vector3(s, R(0.22f, 0.35f), s * 0.7f), Scorch * 1.4f, new Vector3(0f, -a * Mathf.Rad2Deg, 0f));
            }
            pulses.Add(GlowPart(PrimitiveType.Cylinder, d, "Sludge pool", pc + new Vector3(0f, 0.05f, 0f), new Vector3(pr * 2f, 0.01f, pr * 1.8f), Glowing * 0.8f).transform);
            pulses.Add(GlowPart(PrimitiveType.Cylinder, d, "Sludge glow", pc + new Vector3(0f, 0.07f, 0f), new Vector3(pr * 2.5f, 0.01f, pr * 2.3f), GlowHalo).transform);

            // Waste drums: some standing, some tipped and oozing sludge.
            Vector3[] drumSpots = { new Vector3(w * 0.25f, 0f, h * 0.22f), new Vector3(w * 0.32f, 0f, h * 0.08f), new Vector3(w * 0.18f, 0f, h * 0.32f),
                                    new Vector3(-w * 0.3f, 0f, -h * 0.25f), new Vector3(w * 0.05f, 0f, -h * 0.05f) };
            for (int i = 0; i < drumSpots.Length; i++)
            {
                bool tipped = i >= 3 || rng.NextDouble() < 0.3;
                var dr = Group(d, "Waste drum", drumSpots[i] + new Vector3(0f, tipped ? 0.22f : 0.4f, 0f));
                dr.localRotation = tipped ? Quaternion.Euler(90f, R(0f, 360f), 0f) : Quaternion.Euler(R(-6f, 6f), R(0f, 360f), R(-6f, 6f));
                Cyl(dr, "Drum", Vector3.zero, 0.44f, 0.8f, i % 2 == 0 ? WasteYellow : WasteYellow * 0.8f);
                Cyl(dr, "Rib", new Vector3(0f, 0.18f, 0f), 0.46f, 0.04f, Rust);
                Cyl(dr, "Rib", new Vector3(0f, -0.18f, 0f), 0.46f, 0.04f, Rust);
                Cyl(dr, "Rust streak", new Vector3(0.12f, -0.1f, 0.12f), 0.2f, 0.4f, Rust * 0.9f);
                Trefoil(dr, new Vector3(0f, 0f, -0.225f), 0.28f, Vector3.zero);
                if (tipped)
                {
                    // Glowing sludge oozing out of the open end.
                    Vector3 lip = dr.localPosition + dr.localRotation * new Vector3(0f, 0.42f, 0f);
                    pulses.Add(GlowPart(PrimitiveType.Cylinder, d, "Ooze", new Vector3(lip.x, 0.03f, lip.z), new Vector3(R(0.6f, 0.9f), 0.01f, R(0.5f, 0.8f)), Glowing * 0.85f).transform);
                }
            }

            // Half-buried ruptured containment cask.
            var cask = Group(d, "Containment cask", new Vector3(-w * 0.28f, 0f, h * 0.27f));
            cask.localRotation = Quaternion.Euler(0f, R(20f, 50f), 0f);
            Cyl(cask, "Cask", new Vector3(0f, 0.25f, 0f), 0.95f, 2.0f, Steel * 1.1f, new Vector3(75f, 0f, 0f));
            Cyl(cask, "Cask band", new Vector3(0f, 0.35f, 0.3f), 1.0f, 0.12f, WasteYellow, new Vector3(75f, 0f, 0f));
            Cyl(cask, "Cask band", new Vector3(0f, 0.12f, -0.4f), 1.0f, 0.12f, WasteYellow, new Vector3(75f, 0f, 0f));
            Box(cask, "Rupture", new Vector3(0.3f, 0.55f, 0.55f), new Vector3(0.35f, 0.08f, 0.45f), Rubber, new Vector3(10f, 0f, 20f));
            pulses.Add(GlowPart(PrimitiveType.Sphere, cask, "Rupture glow", new Vector3(0.3f, 0.6f, 0.55f), new Vector3(0.3f, 0.1f, 0.38f), Glowing).transform);
            Trefoil(cask, new Vector3(-0.2f, 0.62f, -0.1f), 0.4f, new Vector3(-75f, 0f, 0f));
            Part(PrimitiveType.Sphere, cask, "Dirt mound", new Vector3(0f, 0f, -0.9f), new Vector3(1.6f, 0.6f, 1.0f), Scorch * 1.5f);

            // Fence scraps with radiation placards.
            for (int i = 0; i < 2; i++)
            {
                Vector3 fp = i == 0 ? new Vector3(-w * 0.42f, 0f, -h * 0.05f) : new Vector3(w * 0.12f, 0f, -h * 0.42f);
                float yaw = i == 0 ? 90f + R(-15f, 15f) : R(-15f, 15f);
                var fence = Group(d, "Fence scrap", fp);
                fence.localRotation = Quaternion.Euler(0f, yaw, R(-12f, 12f));
                for (int k = -1; k <= 1; k += 2)
                    Box(fence, "Fence post", new Vector3(k * 0.7f, 0.55f, 0f), new Vector3(0.06f, 1.1f, 0.06f), Steel * 0.8f);
                Box(fence, "Chain link", new Vector3(0f, 0.6f, 0f), new Vector3(1.4f, 0.8f, 0.015f), new Color(0.45f, 0.45f, 0.44f, 1f) * 0.8f);
                for (int k = 0; k < 4; k++)
                    Box(fence, "Wire", new Vector3(-0.6f + k * 0.4f, 0.6f, -0.01f), new Vector3(0.02f, 0.8f, 0.01f), DarkSteel, new Vector3(0f, 0f, 30f));
                Trefoil(fence, new Vector3(0.1f, 0.68f, -0.02f), 0.36f, Vector3.zero);
            }

            // Glowing crystals and slag.
            for (int i = 0; i < 9; i++)
            {
                Vector3 p = new Vector3(R(-0.42f, 0.42f) * w, 0f, R(-0.42f, 0.42f) * h);
                if (i < 5)
                {
                    float s = R(0.15f, 0.3f);
                    var cr = GlowPart(PrimitiveType.Cube, d, "Crystal", p + new Vector3(0f, s * 0.8f, 0f), new Vector3(s * 0.6f, s * 2f, s * 0.6f), Glowing * R(0.85f, 1f));
                    cr.transform.localRotation = Quaternion.Euler(R(-25f, 25f), R(0f, 90f), R(-25f, 25f));
                    pulses.Add(cr.transform);
                }
                else
                {
                    float s = R(0.25f, 0.45f);
                    Box(d, "Slag", p + new Vector3(0f, s * 0.25f, 0f), new Vector3(s, s * 0.5f, s * 0.8f), Scorch * 1.6f, new Vector3(R(-20f, 20f), R(0f, 360f), R(-20f, 20f)));
                }
            }
            // Warning sign on a post at the front.
            Vector3 sp = new Vector3(w * 0.38f, 0f, -h * 0.36f);
            Box(d, "Sign post", sp + new Vector3(0f, 0.6f, 0f), new Vector3(0.08f, 1.2f, 0.08f), Wood);
            Trefoil(d, sp + new Vector3(0f, 1.15f, -0.06f), 0.5f, new Vector3(0f, R(-20f, 20f), R(-8f, 8f)));

            m.pulses = pulses.ToArray();
            m.pulseBase = new Vector3[m.pulses.Length];
            for (int i = 0; i < m.pulses.Length; i++) m.pulseBase[i] = m.pulses[i].localScale;

            // Motes.
            int nm = 7;
            m.motes = new Transform[nm]; m.moteHome = new Vector3[nm]; m.motePhase = new float[nm];
            for (int i = 0; i < nm; i++)
            {
                m.moteHome[i] = i < 4 ? pc + new Vector3(R(-0.5f, 0.5f) * pr, 0.1f, R(-0.5f, 0.5f) * pr)
                                      : new Vector3(R(-0.35f, 0.35f) * w, 0.1f, R(-0.35f, 0.35f) * h);
                m.motePhase[i] = (float)i / nm;
                m.motes[i] = GlowPart(PrimitiveType.Sphere, d, "Mote", m.moteHome[i], Vector3.one * 0.08f, new Color(0.7f, 1f, 0.35f, 0.7f)).transform;
            }
            m.Tick(0.01f);
            return m;
        }
    }
}

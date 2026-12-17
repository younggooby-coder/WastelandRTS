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
            if (steam != null) TickSteam(dt);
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

        // ---------------- Sulfur site ----------------

        static readonly Color SulfurYellow = new Color(0.93f, 0.8f, 0.2f);
        static readonly Color SulfurPale = new Color(0.86f, 0.8f, 0.5f);
        static readonly Color SulfurAmber = new Color(0.82f, 0.58f, 0.14f);
        static readonly Color CrustGrey = new Color(0.52f, 0.5f, 0.43f);
        static readonly Color VentDark = new Color(0.12f, 0.11f, 0.09f);
        static readonly Color SulfurStain = new Color(0.64f, 0.58f, 0.34f);
        static readonly Color Steam = new Color(0.92f, 0.92f, 0.86f, 0.32f);

        Transform[] steam;
        Vector3[] steamHome;
        float[] steamPhase;
        float steamTime;

        void TickSteam(float dt)
        {
            steamTime += dt;
            for (int i = 0; i < steam.Length; i++)
            {
                // Puffs of steam from the vents: rise, swell and fade (shrink) away, then start again.
                float t = (steamTime * 0.28f + steamPhase[i]) % 1f;
                float s = Mathf.Sin(t * Mathf.PI) * (0.45f + 0.35f * steamPhase[i]);
                steam[i].localPosition = steamHome[i] + new Vector3(t * 0.25f, t * 1.9f, t * 0.1f);
                steam[i].localScale = new Vector3(s, s * 0.8f, s);
            }
        }

        /// <summary>A sulfur field: pale yellow-stained ground with a cracked grey crust, bright yellow crystal clusters
        /// grown round three steaming fumarole vents (puffs of steam rise from them), loose sulfur lumps, a heap of
        /// dug sulfur with sacks and a shovel, and yellow-topped hazard stakes round the edge.</summary>
        public static SiteModel SulfurSite(Transform body, float w, float h, int seed)
        {
            if (ImportedModel.Available("SulfurSite")) return ImportedSulfurSite(body, w, seed);
            var m = new SiteModel();
            var rng = new System.Random(seed);
            System.Func<float, float, float> R = (a, b) => a + (float)rng.NextDouble() * (b - a);

            // Ground staining and cracked crust plates (stay under a building).
            Cyl(body, "Stain", new Vector3(0f, 0.012f, 0f), w * 1.08f, 0.01f, SulfurStain * 0.8f);
            Cyl(body, "Yellow ring", new Vector3(0f, 0.017f, 0f), w * 0.8f, 0.01f, SulfurPale * 0.85f);
            for (int i = 0; i < 7; i++)
            {
                float a = i * 51f + R(-15f, 15f);
                Vector3 dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                Box(body, "Crust plate", dir * R(0.25f, 0.42f) * w + new Vector3(0f, 0.025f, 0f), new Vector3(R(0.7f, 1.2f), 0.03f, R(0.5f, 0.9f)),
                    i % 2 == 0 ? CrustGrey : CrustGrey * 0.85f, new Vector3(0f, a + R(-20f, 20f), 0f));
            }
            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f + R(-10f, 10f);
                float len = R(0.4f, 0.9f);
                Vector3 dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                Box(body, "Crack", dir * (w * 0.3f + len / 2f) + new Vector3(0f, 0.045f, 0f), new Vector3(0.05f, 0.01f, len), SulfurAmber * 0.7f, new Vector3(0f, a, 0f));
            }

            m.Detail = new GameObject("Sulfur field");
            m.Detail.transform.SetParent(body, false);
            var d = m.Detail.transform;

            // Fumaroles: low crusted mounds with a dark mouth, yellow crystals grown round the rim, steam rising.
            Vector2[] vents = { new Vector2(-0.18f, 0.18f), new Vector2(0.24f, 0.08f), new Vector2(-0.05f, -0.24f) };
            var puffs = new System.Collections.Generic.List<Transform>();
            var homes = new System.Collections.Generic.List<Vector3>();
            var phases = new System.Collections.Generic.List<float>();
            for (int v = 0; v < vents.Length; v++)
            {
                Vector3 vp = new Vector3(vents[v].x * w, 0f, vents[v].y * h);
                float size = v == 0 ? 1.25f : R(0.8f, 1.05f);
                Part(PrimitiveType.Sphere, d, "Vent mound", vp + new Vector3(0f, 0.08f, 0f), new Vector3(size * 1.3f, 0.4f * size, size * 1.15f), CrustGrey * 0.95f);
                Part(PrimitiveType.Sphere, d, "Sulfur crust", vp + new Vector3(0f, 0.14f, 0f), new Vector3(size * 0.95f, 0.3f * size, size * 0.85f), SulfurPale);
                Cyl(d, "Vent mouth", vp + new Vector3(0f, 0.25f * size, 0f), 0.32f * size, 0.04f, VentDark);
                Cyl(d, "Vent rim", vp + new Vector3(0f, 0.24f * size, 0f), 0.46f * size, 0.03f, SulfurAmber);
                // Needle crystals bristling round the vent.
                int crystals = 6 + rng.Next(4);
                for (int k = 0; k < crystals; k++)
                {
                    float a = k * (360f / crystals) + R(-15f, 15f);
                    Vector3 dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                    float len = R(0.22f, 0.45f) * size;
                    Vector3 cp = vp + dir * (0.3f * size) + new Vector3(0f, 0.2f * size + len * 0.35f, 0f);
                    var col = k % 3 == 0 ? SulfurYellow : k % 3 == 1 ? SulfurYellow * 1.08f : SulfurAmber;
                    Box(d, "Crystal", cp, new Vector3(0.09f, len, 0.09f), col, new Vector3(R(20f, 40f), a, 0f));
                }
                if (rng.NextDouble() < 0.8)
                    GlowPart(PrimitiveType.Sphere, d, "Crystal glint", vp + new Vector3(R(-0.2f, 0.2f), 0.35f * size, R(-0.2f, 0.2f)), Vector3.one * 0.06f, new Color(1f, 0.95f, 0.6f));
                // Steam: three puffs per vent, staggered.
                for (int k = 0; k < 3; k++)
                {
                    var home = vp + new Vector3(0f, 0.3f * size, 0f);
                    var puff = GlowPart(PrimitiveType.Sphere, d, "Steam", home, Vector3.one * 0.3f, Steam).transform;
                    puffs.Add(puff); homes.Add(home); phases.Add((k / 3f + v * 0.21f) % 1f);
                }
            }
            m.steam = puffs.ToArray();
            m.steamHome = homes.ToArray();
            m.steamPhase = phases.ToArray();

            // Loose sulfur lumps scattered about.
            for (int i = 0; i < 16; i++)
            {
                float sz = R(0.12f, 0.3f);
                Vector3 p = new Vector3(R(-0.45f, 0.45f) * w, sz * 0.3f, R(-0.45f, 0.45f) * h);
                var e = new Vector3(R(-30f, 30f), R(0f, 360f), R(-30f, 30f));
                if (i % 3 == 0) Part(PrimitiveType.Sphere, d, "Sulfur lump", p, new Vector3(sz, sz * 0.7f, sz * 0.9f), SulfurYellow * R(0.9f, 1.05f), e);
                else Box(d, "Sulfur lump", p, new Vector3(sz, sz * 0.6f, sz * 0.8f), i % 2 == 0 ? SulfurAmber : SulfurYellow * 0.95f, e);
            }

            // A heap of dug sulfur with sacks and a shovel (front-right).
            Vector3 hp = new Vector3(w * 0.3f, 0f, -h * 0.3f);
            Part(PrimitiveType.Sphere, d, "Sulfur heap", hp + new Vector3(0f, 0.2f, 0f), new Vector3(1.0f, 0.55f, 0.85f), SulfurYellow);
            Part(PrimitiveType.Sphere, d, "Heap top", hp + new Vector3(0.1f, 0.42f, 0.05f), new Vector3(0.5f, 0.3f, 0.45f), SulfurYellow * 1.05f);
            for (int k = 0; k < 3; k++)
            {
                Vector3 sp = hp + new Vector3(-0.75f + k * 0.08f, 0.17f + (k == 2 ? 0.25f : 0f), -0.25f + (k % 2) * 0.42f);
                Box(d, "Sack", sp, new Vector3(0.42f, 0.25f, 0.3f), Sand * 0.95f, new Vector3(0f, R(-20f, 20f), R(-6f, 6f)));
                Box(d, "Sack tie", sp + new Vector3(0.21f, 0f, 0f), new Vector3(0.04f, 0.14f, 0.14f), Sand * 0.7f);
            }
            Strut(d, "Shovel handle", hp + new Vector3(0.45f, 0f, 0.35f), hp + new Vector3(0.15f, 0.95f, 0.15f), 0.05f, Wood);
            Box(d, "Shovel blade", hp + new Vector3(0.48f, 0.08f, 0.37f), new Vector3(0.24f, 0.03f, 0.3f), DarkSteel, new Vector3(-20f, 30f, 0f));

            // Hazard stakes at the corners: yellow tops with a black band (stay out on the edge).
            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI / 2f + Mathf.PI / 4f;
                Vector3 sp = new Vector3(Mathf.Cos(a) * w * 0.55f, 0f, Mathf.Sin(a) * h * 0.55f);
                Box(d, "Stake", sp + new Vector3(0f, 0.35f, 0f), new Vector3(0.09f, 0.7f, 0.09f), Wood);
                Box(d, "Stake top", sp + new Vector3(0f, 0.68f, 0f), new Vector3(0.14f, 0.14f, 0.14f), Hazard);
                Box(d, "Stake band", sp + new Vector3(0f, 0.56f, 0f), new Vector3(0.12f, 0.05f, 0.12f), VentDark);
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
            if (ImportedModel.Available("GasSite")) return ImportedGasDeposit(body, w, seed);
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
            if (ImportedModel.Available("RadioactiveSite")) return ImportedRadioactiveSite(body, w, seed);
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
        // ---------------- Blender models (Assets/Resources/Models/*Site.fbx, sources in Art/Sites) ----------------

        /// <summary>
        /// Spawns a site modelled in Blender (3 units across = the 3-tile design size, so scaled by w / 3). Its "XX_Base"
        /// empty holds the ground staining (stays under a building), "XX_Detail" everything else; the moving effects are
        /// added by code at the empties the model marks for them. Returns the model and the detail group's spots by name.
        /// </summary>
        static SiteModel SpawnImported(string key, string prefix, Transform body, float w, out Transform detailGroup, string[] keep,
                                       out System.Collections.Generic.Dictionary<string, Vector3> spots)
        {
            var m = new SiteModel();
            var root = ImportedModel.Spawn(key, body, w / 3f, 180f);
            root.localPosition = new Vector3(0f, 0.02f, 0f);   // just clear of the ground
            var baseG = ImportedModel.Regroup(ImportedModel.FindDeep(root, prefix + "_Base"), root, "Base");
            detailGroup = ImportedModel.Regroup(ImportedModel.FindDeep(root, prefix + "_Detail"), root, "Detail");

            // Effect spots (empties), in the body's space.
            spots = new System.Collections.Generic.Dictionary<string, Vector3>();
            foreach (var t in detailGroup.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith(prefix + "_") && t.GetComponent<Renderer>() == null) spots[t.name] = body.InverseTransformPoint(t.position);

            // Everything that hides under a building goes in one object (the model's detail plus the effects).
            m.Detail = new GameObject("Site detail");
            m.Detail.transform.SetParent(body, false);
            detailGroup.SetParent(m.Detail.transform, true);
            return m;
        }

        static void FinishImported(string key, Transform body, Transform[] groups, params string[] keep)
        {
            ImportedModel.Finish(key, Color.white, groups, keep);
        }

        static Transform BaseOf(Transform body, string key) { return ImportedModel.FindDeep(body.Find(key), "Base"); }

        /// <summary>Puffs of smoke or steam rising from each spot (three per spot, staggered): what draws the eye to a
        /// strategic site. Runs on the same loop as the sulfur steam.</summary>
        static void AddSmoke(SiteModel m, Transform d, System.Collections.Generic.List<Vector3> spots, Color color)
        {
            var puffs = new System.Collections.Generic.List<Transform>(m.steam ?? new Transform[0]);
            var homes = new System.Collections.Generic.List<Vector3>(m.steamHome ?? new Vector3[0]);
            var phases = new System.Collections.Generic.List<float>(m.steamPhase ?? new float[0]);
            for (int v = 0; v < spots.Count; v++)
                for (int k = 0; k < 3; k++)
                {
                    puffs.Add(GlowPart(PrimitiveType.Sphere, d, "Smoke", spots[v], Vector3.one * 0.3f, color).transform);
                    homes.Add(spots[v]); phases.Add((k / 3f + v * 0.21f + 0.1f) % 1f);
                }
            m.steam = puffs.ToArray(); m.steamHome = homes.ToArray(); m.steamPhase = phases.ToArray();
        }

        static SiteModel ImportedSulfurSite(Transform body, float w, int seed)
        {
            Transform detail; System.Collections.Generic.Dictionary<string, Vector3> spots;
            var m = SpawnImported("SulfurSite", "SU", body, w, out detail, null, out spots);
            FinishImported("SulfurSite", body, new[] { BaseOf(body, "SulfurSite"), detail });
            var puffs = new System.Collections.Generic.List<Transform>();
            var homes = new System.Collections.Generic.List<Vector3>();
            var phases = new System.Collections.Generic.List<float>();
            for (int v = 1; v <= 3; v++)
            {
                Vector3 home;
                if (!spots.TryGetValue("SU_SteamVent" + v, out home)) continue;
                for (int k = 0; k < 3; k++)
                {
                    puffs.Add(GlowPart(PrimitiveType.Sphere, m.Detail.transform, "Steam", home, Vector3.one * 0.3f, Steam).transform);
                    homes.Add(home); phases.Add((k / 3f + v * 0.21f) % 1f);
                }
            }
            m.steam = puffs.ToArray(); m.steamHome = homes.ToArray(); m.steamPhase = phases.ToArray();
            m.Tick(0.01f);
            return m;
        }

        static SiteModel ImportedGasDeposit(Transform body, float w, int seed)
        {
            Transform detail; System.Collections.Generic.Dictionary<string, Vector3> spots;
            var m = SpawnImported("GasSite", "GS", body, w, out detail, null, out spots);
            // The oily sheen on the pool turns slowly, so it gets its own group.
            var sheenObj = ImportedModel.FindDeep(detail, "GS_Sheen");
            Transform sheen = sheenObj != null ? ImportedModel.Regroup(sheenObj, detail, "Sheen") : null;
            var groups = sheen != null ? new[] { BaseOf(body, "GasSite"), detail, sheen } : new[] { BaseOf(body, "GasSite"), detail };
            FinishImported("GasSite", body, groups);
            m.sheens = sheen != null ? new[] { sheen } : new Transform[0];

            var d = m.Detail.transform;
            var bh = new System.Collections.Generic.List<Vector3>();
            for (int i = 1; i <= 5; i++) { Vector3 p; if (spots.TryGetValue("GS_Bubble" + i, out p)) bh.Add(p); }
            m.bubbles = new Transform[bh.Count]; m.bubbleHome = bh.ToArray(); m.bubblePhase = new float[bh.Count];
            for (int i = 0; i < bh.Count; i++)
            {
                m.bubblePhase[i] = (i * 0.37f + 0.05f) % 1f;
                m.bubbles[i] = Part(PrimitiveType.Sphere, d, "Bubble", bh[i], Vector3.one * 0.1f, new Color(0.03f, 0.03f, 0.035f)).transform;
            }
            // Grey smoke rising from the pool and the gas vent (in place of the old faint wisps).
            var smoke = new System.Collections.Generic.List<Vector3>();
            for (int i = 1; i <= 2; i++) { Vector3 p; if (spots.TryGetValue("GS_Wisp" + i, out p)) smoke.Add(p); }
            if (smoke.Count > 0) smoke.Add(smoke[0] + new Vector3(0.45f, 0f, -0.35f));   // a second plume off the pool
            m.wisps = new Transform[0]; m.wispHome = new Vector3[0]; m.wispPhase = new float[0];
            AddSmoke(m, d, smoke, new Color(0.42f, 0.41f, 0.4f, 0.4f));
            m.Tick(0.01f);
            return m;
        }

        static SiteModel ImportedRadioactiveSite(Transform body, float w, int seed)
        {
            Transform detail; System.Collections.Generic.Dictionary<string, Vector3> spots;
            var m = SpawnImported("RadioactiveSite", "RA", body, w, out detail, null, out spots);
            var keep = new string[8];
            for (int i = 0; i < 8; i++) keep[i] = "RA_Pulse" + (i + 1);
            FinishImported("RadioactiveSite", body, new[] { BaseOf(body, "RadioactiveSite"), detail }, keep);

            // Glowing sludge and puddles pulse (kept as their own parts so they can swell).
            var pulses = new System.Collections.Generic.List<Transform>();
            foreach (var k in keep) { var t = ImportedModel.FindDeep(detail, k); if (t != null) pulses.Add(t); }
            m.pulses = pulses.ToArray();
            m.pulseBase = new Vector3[m.pulses.Length];
            for (int i = 0; i < m.pulses.Length; i++) m.pulseBase[i] = m.pulses[i].localScale;

            var mh = new System.Collections.Generic.List<Vector3>();
            for (int i = 1; i <= 4; i++) { Vector3 p; if (spots.TryGetValue("RA_Mote" + i, out p)) { mh.Add(p); mh.Add(p + new Vector3(0.3f, 0f, -0.25f)); } }
            m.motes = new Transform[mh.Count]; m.moteHome = mh.ToArray(); m.motePhase = new float[mh.Count];
            for (int i = 0; i < mh.Count; i++)
            {
                m.motePhase[i] = (float)i / mh.Count;
                m.motes[i] = GlowPart(PrimitiveType.Sphere, m.Detail.transform, "Mote", mh[i], Vector3.one * 0.08f, new Color(0.7f, 1f, 0.35f, 0.7f)).transform;
            }
            // Sickly green fumes rising off the sludge.
            var fumes = new System.Collections.Generic.List<Vector3>();
            foreach (var n in new[] { "RA_Mote1", "RA_Mote2", "RA_Mote3" }) { Vector3 p; if (spots.TryGetValue(n, out p)) fumes.Add(p); }
            AddSmoke(m, m.Detail.transform, fumes, new Color(0.62f, 0.95f, 0.4f, 0.3f));
            m.Tick(0.01f);
            return m;
        }
    }
}

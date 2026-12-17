using UnityEngine;
using static Wasteland.ModelKit;

namespace Wasteland
{
    /// <summary>
    /// Ballistics Lab (on a sulfur site): a bullet factory in olive and brass. An enclosed workshop with a sawtooth roof
    /// and a smokestack; out front a production line where a stamping press thumps rhythmically and brass cartridges
    /// ride a conveyor to the loading door, where crates of boxed and belted ammo are stacked. Hoppers of brass
    /// casings feed the press; a big brass bullet sign sits on the roof.
    /// </summary>
    public class BallisticsLabModel
    {
        public Vector3 LampPos;
        Transform press;
        Transform[] carts = new Transform[9];
        float pressTop, beltX0, beltX1, beltY, beltZ, time;

        static readonly Color Brass = new Color(0.78f, 0.6f, 0.28f);
        static readonly Color OliveWall = new Color(0.34f, 0.37f, 0.24f);

        public static BallisticsLabModel Build(Transform f, float w, float d, Color team)
        {
            var m = new BallisticsLabModel();
            float hw = w / 2f, hd = d / 2f;
            Box(f, "Slab", new Vector3(0f, 0.1f, 0f), new Vector3(w, 0.2f, d), DarkConcrete);

            // Workshop hall (back part) with corrugated walls and a sawtooth roof.
            float hz0 = -0.3f, hz1 = hd - 0.1f, hallH = 2.2f;
            float hzc = (hz0 + hz1) / 2f, hdep = hz1 - hz0;
            Box(f, "Hall", new Vector3(0f, 0.2f + hallH / 2f, hzc), new Vector3(w - 0.2f, hallH, hdep), OliveWall);
            for (int i = 0; i < 9; i++)
                Box(f, "Corrugation", new Vector3(-hw + 0.4f + i * (w - 0.8f) / 8f, 0.2f + hallH / 2f, hz0 - 0.01f), new Vector3(0.06f, hallH - 0.1f, 0.02f), OliveWall * 0.82f);
            Box(f, "Hall door", new Vector3(-hw + 0.9f, 0.85f, hz0 - 0.02f), new Vector3(0.9f, 1.3f, 0.03f), Rubber);
            Box(f, "Wall stripe", new Vector3(0f, 0.2f + hallH - 0.3f, hz0 - 0.02f), new Vector3(w - 0.2f, 0.14f, 0.02f), team);
            int teeth = 3;
            float tw = (w - 0.2f) / teeth;
            for (int t = 0; t < teeth; t++)
            {
                float x = -hw + 0.1f + tw * (t + 0.5f);
                Box(f, "Sawtooth", new Vector3(x - 0.05f, 0.2f + hallH + 0.38f, hzc), new Vector3(tw * 1.02f, 0.08f, hdep), Rust, new Vector3(0f, 0f, -22f));
                Box(f, "Sawtooth glass", new Vector3(x + tw / 2f - 0.07f, 0.2f + hallH + 0.36f, hzc), new Vector3(0.05f, 0.72f, hdep - 0.1f), Glass);
                Box(f, "Sawtooth trim", new Vector3(x + tw / 2f - 0.04f, 0.2f + hallH + 0.76f, hzc), new Vector3(0.08f, 0.06f, hdep), team);
            }
            Cyl(f, "Smokestack", new Vector3(-hw + 0.6f, 3.6f, hz1 - 0.5f), 0.4f, 2.8f, DarkSteel);
            Cyl(f, "Stack band", new Vector3(-hw + 0.6f, 4.4f, hz1 - 0.5f), 0.44f, 0.18f, team);
            // Brass bullet sign on the roof front.
            var sign = Group(f, "Bullet sign", new Vector3(0.4f, 0.2f + hallH + 1.25f, hz0 + 0.3f));
            sign.localRotation = Quaternion.Euler(0f, 0f, 90f);
            Cyl(sign, "Case", new Vector3(0f, -0.25f, 0f), 0.45f, 0.9f, Brass);
            Part(PrimitiveType.Sphere, sign, "Bullet", new Vector3(0f, 0.3f, 0f), new Vector3(0.4f, 0.65f, 0.4f), new Color(0.72f, 0.42f, 0.22f));
            Cyl(sign, "Rim", new Vector3(0f, -0.7f, 0f), 0.48f, 0.06f, Brass * 0.85f);
            for (int s = -1; s <= 1; s += 2)
                Box(f, "Sign strut", new Vector3(0.4f + s * 0.4f, 0.2f + hallH + 0.5f, hz0 + 0.3f), new Vector3(0.06f, 0.8f, 0.06f), DarkSteel);

            // Production line in front: hoppers -> stamping press -> conveyor -> loading door.
            m.beltZ = -1.15f; m.beltY = 0.72f; m.beltX0 = -hw + 1.3f; m.beltX1 = hw - 1.2f;
            float bl = m.beltX1 - m.beltX0, bc = (m.beltX0 + m.beltX1) / 2f;
            Box(f, "Conveyor frame", new Vector3(bc, 0.45f, m.beltZ), new Vector3(bl + 0.3f, 0.45f, 0.5f), DarkSteel);
            Box(f, "Belt", new Vector3(bc, m.beltY - 0.03f, m.beltZ), new Vector3(bl + 0.2f, 0.04f, 0.4f), Rubber);
            for (int k = 0; k < 6; k++)
                Box(f, "Leg", new Vector3(m.beltX0 + k * bl / 5f, 0.25f, m.beltZ - 0.22f), new Vector3(0.06f, 0.3f, 0.06f), Steel);
            for (int i = 0; i < m.carts.Length; i++)
            {
                var c = Group(f, "Cartridge", new Vector3(m.beltX0, m.beltY, m.beltZ));
                Cyl(c, "Case", new Vector3(0f, 0.09f, 0f), 0.1f, 0.18f, Brass);
                Part(PrimitiveType.Sphere, c, "Tip", new Vector3(0f, 0.2f, 0f), new Vector3(0.09f, 0.12f, 0.09f), new Color(0.72f, 0.42f, 0.22f));
                m.carts[i] = c;
            }
            // Stamping press at the start of the line.
            Vector3 pp = new Vector3(m.beltX0 - 0.35f, 0.2f, m.beltZ);
            Box(f, "Press base", pp + new Vector3(0f, 0.3f, 0f), new Vector3(0.8f, 0.6f, 0.8f), Steel);
            for (int s = -1; s <= 1; s += 2)
                Box(f, "Press column", pp + new Vector3(s * 0.32f, 1.1f, 0f), new Vector3(0.12f, 1.2f, 0.5f), team * 0.85f);
            Box(f, "Press crown", pp + new Vector3(0f, 1.75f, 0f), new Vector3(0.85f, 0.25f, 0.6f), DarkSteel);
            Cyl(f, "Flywheel", pp + new Vector3(0.48f, 1.6f, 0f), 0.55f, 0.08f, DarkSteel, new Vector3(0f, 0f, 90f));
            m.pressTop = 1.35f;
            m.press = Group(f, "Press ram", pp + new Vector3(0f, m.pressTop, 0f));
            Box(m.press, "Ram", Vector3.zero, new Vector3(0.45f, 0.3f, 0.4f), Steel * 0.8f);
            Box(f, "Hazard", pp + new Vector3(0f, 0.62f, -0.41f), new Vector3(0.8f, 0.08f, 0.02f), Hazard);
            // Hoppers of brass casings.
            for (int k = 0; k < 2; k++)
            {
                Vector3 hp = new Vector3(-hw + 0.45f + k * 0.75f, 0.2f, -hd + 0.45f);
                for (int s = -1; s <= 1; s += 2)
                    Box(f, "Hopper leg", hp + new Vector3(s * 0.22f, 0.45f, 0f), new Vector3(0.05f, 0.9f, 0.05f), DarkSteel);
                Cyl(f, "Hopper", hp + new Vector3(0f, 1.15f, 0f), 0.6f, 0.5f, Steel);
                Cyl(f, "Hopper funnel", hp + new Vector3(0f, 0.8f, 0f), 0.3f, 0.3f, Steel * 0.85f);
                Part(PrimitiveType.Sphere, f, "Brass heap", hp + new Vector3(0f, 1.4f, 0f), new Vector3(0.55f, 0.2f, 0.55f), Brass);
            }
            // Loading door with stacked ammo crates and belted ammo.
            Box(f, "Loading door", new Vector3(hw - 0.85f, 0.95f, hz0 - 0.02f), new Vector3(1.2f, 1.5f, 0.03f), DarkSteel);
            for (int k = 0; k < 6; k++)
            {
                Vector3 p = new Vector3(hw - 0.5f - (k % 2) * 0.48f, 0.38f + (k / 2) * 0.32f, -hd + 0.55f + ((k / 2) % 2) * 0.05f);
                Box(f, "Ammo box", p, new Vector3(0.44f, 0.3f, 0.32f), k % 3 == 2 ? Olive * 0.85f : Olive * 1.1f);
                Box(f, "Box stencil", p + new Vector3(0f, 0f, -0.165f), new Vector3(0.2f, 0.08f, 0.01f), Hazard * 0.9f);
            }
            for (int k = 0; k < 2; k++)
            {
                Vector3 p = new Vector3(hw - 1.4f, 0.36f, -hd + 0.5f + k * 0.42f);
                Box(f, "Belt crate", p, new Vector3(0.4f, 0.32f, 0.36f), Olive);
                Box(f, "Belted ammo", p + new Vector3(0f, 0.18f, 0f), new Vector3(0.36f, 0.04f, 0.3f), Brass, new Vector3(0f, 0f, 8f));
            }
            m.LampPos = new Vector3(hw - 0.3f, 2.55f, hz0 + 0.2f);
            m.Tick(0f);
            return m;
        }

        public void Tick(float dt)
        {
            time += dt;
            float cycle = time * 1.25f;                // one stamp per 0.8 s
            float c = cycle % 1f;
            float down = c < 0.2f ? c / 0.2f : c < 0.3f ? 1f : Mathf.Max(0f, 1f - (c - 0.3f) / 0.4f);
            var p = press.localPosition;
            press.localPosition = new Vector3(p.x, pressTop - down * 0.35f, p.z);
            // Cartridges ride the belt in steps after each stamp.
            float step = Mathf.Floor(cycle) + Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((c - 0.35f) / 0.5f));
            float len = beltX1 - beltX0;
            for (int i = 0; i < carts.Length; i++)
            {
                float u = ((step * 0.35f + i * len / carts.Length) % len + len) % len;
                carts[i].localPosition = new Vector3(beltX0 + u, beltY, beltZ);
            }
        }
    }

    /// <summary>
    /// Napalm Works (on a sulfur site): a scorched chemical plant that cooks sulfur into napalm gel. A brick boiler
    /// house with a sulfur hopper on its roof feeds a big riveted cooking kettle sitting over a glowing firebox, its
    /// stirring paddle turning; a hazard-banded distillation column and a pair of storage tanks are piped together;
    /// a flare stack burns off the fumes with a flickering flame; orange napalm drums stand stacked by the loading
    /// bay under a flame placard. Scorch marks on the slab.
    /// </summary>
    public class NapalmWorksModel
    {
        public Vector3 LampPos;
        Transform paddle, flare, fireGlow;
        Vector3 flareScale, glowScale;
        float time;

        static readonly Color Brick = new Color(0.42f, 0.24f, 0.18f);
        static readonly Color KettleIron = new Color(0.28f, 0.27f, 0.26f);
        static readonly Color NapalmOrange = new Color(0.82f, 0.36f, 0.1f);
        static readonly Color SulfurYellow = new Color(0.93f, 0.8f, 0.2f);
        static readonly Color Soot = new Color(0.09f, 0.085f, 0.08f);
        static readonly Color FireCore = new Color(1f, 0.55f, 0.12f);
        static readonly Color FireTip = new Color(1f, 0.85f, 0.35f);

        public static NapalmWorksModel Build(Transform f, float w, float d, Color team)
        {
            var m = new NapalmWorksModel();
            float hw = w / 2f, hd = d / 2f;
            Box(f, "Slab", new Vector3(0f, 0.1f, 0f), new Vector3(w, 0.2f, d), DarkConcrete);
            for (int i = 0; i < 3; i++)
                Cyl(f, "Scorch", new Vector3(-0.6f + i * 0.9f, 0.205f, -hd + 0.7f + (i % 2) * 0.5f), 0.45f + i * 0.12f, 0.01f, Soot * 1.6f);

            // Boiler house (back-left): brick with a team stripe, a sulfur hopper on the roof.
            Vector3 bh = new Vector3(-hw + 1.15f, 0.2f, hd - 0.9f);
            Box(f, "Boiler house", bh + new Vector3(0f, 0.95f, 0f), new Vector3(2.0f, 1.9f, 1.5f), Brick);
            Box(f, "House roof", bh + new Vector3(0f, 1.95f, 0f), new Vector3(2.1f, 0.1f, 1.6f), DarkSteel);
            Box(f, "House stripe", bh + new Vector3(0f, 1.6f, -0.76f), new Vector3(2.0f, 0.14f, 0.02f), team);
            Box(f, "House door", bh + new Vector3(0.45f, 0.6f, -0.76f), new Vector3(0.6f, 1.1f, 0.03f), Rubber);
            for (int k = 0; k < 2; k++)
                Box(f, "Window", bh + new Vector3(-0.7f + k * 0.5f, 1.1f, -0.76f), new Vector3(0.4f, 0.3f, 0.02f), Glass);
            Vector3 hop = bh + new Vector3(-0.35f, 2.0f, 0.2f);
            for (int s = -1; s <= 1; s += 2)
                Box(f, "Hopper leg", hop + new Vector3(s * 0.25f, 0.2f, 0f), new Vector3(0.05f, 0.4f, 0.05f), DarkSteel);
            Cyl(f, "Hopper", hop + new Vector3(0f, 0.6f, 0f), 0.7f, 0.5f, Steel);
            Part(PrimitiveType.Sphere, f, "Sulfur load", hop + new Vector3(0f, 0.86f, 0f), new Vector3(0.62f, 0.22f, 0.62f), SulfurYellow);
            Strut(f, "Feed chute", hop + new Vector3(0.2f, 0.35f, 0f), new Vector3(0.35f, 1.9f, 0.25f), 0.12f, Steel * 0.85f);

            // Cooking kettle over a glowing firebox (centre front), with a turning stirrer.
            Vector3 kp = new Vector3(0.35f, 0.2f, 0.1f);
            Box(f, "Firebox", kp + new Vector3(0f, 0.25f, 0f), new Vector3(1.4f, 0.5f, 1.4f), Brick * 0.85f);
            Box(f, "Firebox mouth", kp + new Vector3(0f, 0.22f, -0.71f), new Vector3(0.6f, 0.3f, 0.02f), Soot);
            m.fireGlow = GlowPart(PrimitiveType.Cube, f, "Fire glow", kp + new Vector3(0f, 0.2f, -0.7f), new Vector3(0.5f, 0.22f, 0.03f), FireCore).transform;
            m.glowScale = m.fireGlow.localScale;
            Cyl(f, "Kettle", kp + new Vector3(0f, 0.95f, 0f), 1.3f, 0.9f, KettleIron);
            Cyl(f, "Kettle rim", kp + new Vector3(0f, 1.42f, 0f), 1.38f, 0.06f, KettleIron * 0.8f);
            Cyl(f, "Kettle band", kp + new Vector3(0f, 0.8f, 0f), 1.34f, 0.08f, Hazard);
            Cyl(f, "Napalm gel", kp + new Vector3(0f, 1.38f, 0f), 1.18f, 0.02f, NapalmOrange * 0.85f);
            for (int r = 0; r < 8; r++)
            {
                float a = r * 45f * Mathf.Deg2Rad;
                Part(PrimitiveType.Sphere, f, "Rivet", kp + new Vector3(Mathf.Cos(a) * 0.66f, 1.1f, Mathf.Sin(a) * 0.66f), Vector3.one * 0.06f, KettleIron * 0.7f);
            }
            Box(f, "Stirrer bridge", kp + new Vector3(0f, 1.62f, 0f), new Vector3(1.4f, 0.08f, 0.12f), DarkSteel);
            Box(f, "Stirrer motor", kp + new Vector3(0f, 1.78f, 0f), new Vector3(0.3f, 0.26f, 0.3f), team * 0.85f);
            m.paddle = Group(f, "Stirrer", kp + new Vector3(0f, 1.62f, 0f));
            Cyl(m.paddle, "Shaft", new Vector3(0f, -0.25f, 0f), 0.06f, 0.5f, Steel);
            Box(m.paddle, "Paddle", new Vector3(0f, -0.25f, 0f), new Vector3(0.9f, 0.05f, 0.1f), Steel * 0.9f);

            // Distillation column and two storage tanks (right side), piped to the kettle.
            Vector3 col = new Vector3(hw - 0.6f, 0.2f, hd - 0.6f);
            Cyl(f, "Column", col + new Vector3(0f, 1.6f, 0f), 0.5f, 3.2f, Steel);
            for (int k = 0; k < 4; k++)
                Cyl(f, "Column band", col + new Vector3(0f, 0.5f + k * 0.75f, 0f), 0.54f, 0.08f, k % 2 == 0 ? Hazard : DarkSteel);
            Part(PrimitiveType.Sphere, f, "Column cap", col + new Vector3(0f, 3.2f, 0f), new Vector3(0.5f, 0.3f, 0.5f), Steel * 0.9f);
            for (int t = 0; t < 2; t++)
            {
                Vector3 tp = new Vector3(hw - 0.55f, 0.2f, -0.25f - t * 0.95f);
                Cyl(f, "Storage tank", tp + new Vector3(0f, 0.6f, 0f), 0.8f, 1.2f, NapalmOrange);
                Cyl(f, "Tank band", tp + new Vector3(0f, 0.95f, 0f), 0.84f, 0.08f, Hazard);
                Cyl(f, "Tank top", tp + new Vector3(0f, 1.22f, 0f), 0.6f, 0.04f, DarkSteel);
                Strut(f, "Tank pipe", tp + new Vector3(-0.35f, 0.4f, 0f), kp + new Vector3(0.6f, 0.5f, 0f), 0.08f, DarkSteel);
            }
            Strut(f, "Vapour pipe", kp + new Vector3(0.3f, 1.45f, 0.3f), col + new Vector3(-0.2f, 2.4f, 0f), 0.1f, Steel * 0.8f);

            // Flare stack (left side, between the boiler house and the drums) burning off the fumes.
            Vector3 fs = new Vector3(-hw + 0.35f, 0.2f, -0.2f);
            Cyl(f, "Flare stack", fs + new Vector3(0f, 1.9f, 0f), 0.22f, 3.8f, DarkSteel);
            Cyl(f, "Flare tip", fs + new Vector3(0f, 3.85f, 0f), 0.3f, 0.12f, Soot);
            for (int k = 0; k < 3; k++)
                Strut(f, "Guy wire", fs + new Vector3(0f, 2.6f, 0f), fs + Quaternion.Euler(0f, k * 120f + 30f, 0f) * new Vector3(0f, -0.2f, 0.75f), 0.02f, DarkSteel);
            m.flare = Group(f, "Flare", fs + new Vector3(0f, 3.95f, 0f));
            GlowPart(PrimitiveType.Sphere, m.flare, "Flame core", new Vector3(0f, 0.18f, 0f), new Vector3(0.28f, 0.42f, 0.28f), FireCore);
            GlowPart(PrimitiveType.Sphere, m.flare, "Flame tip", new Vector3(0.03f, 0.42f, 0f), new Vector3(0.16f, 0.32f, 0.16f), FireTip);
            m.flareScale = m.flare.localScale;

            // Napalm drums by the loading bay (front-left) under a flame placard.
            for (int k = 0; k < 7; k++)
            {
                int row = k < 4 ? 0 : 1;
                float x = -hw + 0.4f + (row == 0 ? k : k - 4 + 0.5f) * 0.42f;
                Vector3 dp = new Vector3(x, 0.2f + 0.3f + row * 0.6f, -hd + 0.45f);
                Cyl(f, "Napalm drum", dp, 0.38f, 0.6f, NapalmOrange * (k % 2 == 0 ? 1f : 0.9f));
                Cyl(f, "Drum hoop", dp + new Vector3(0f, 0.12f, 0f), 0.4f, 0.04f, Soot);
            }
            Box(f, "Placard post", new Vector3(-hw + 1.95f, 0.9f, -hd + 0.25f), new Vector3(0.06f, 1.4f, 0.06f), DarkSteel);
            Box(f, "Placard", new Vector3(-hw + 1.95f, 1.6f, -hd + 0.22f), new Vector3(0.5f, 0.5f, 0.03f), Hazard, new Vector3(0f, 0f, 45f));
            Part(PrimitiveType.Sphere, f, "Placard flame", new Vector3(-hw + 1.95f, 1.58f, -hd + 0.2f), new Vector3(0.16f, 0.24f, 0.02f), NapalmOrange);

            m.LampPos = bh + new Vector3(0.9f, 2.1f, -0.6f);
            m.Tick(0f);
            return m;
        }

        public void Tick(float dt)
        {
            time += dt;
            paddle.localRotation = Quaternion.Euler(0f, time * 50f, 0f);
            // The flare flickers: quick uneven pulses in height and width.
            float flick = 0.85f + 0.12f * Mathf.Sin(time * 13f) + 0.08f * Mathf.Sin(time * 29f + 1.3f);
            flare.localScale = new Vector3(flareScale.x * (0.9f + 0.1f * Mathf.Sin(time * 17f)), flareScale.y * flick, flareScale.z * (0.9f + 0.1f * Mathf.Sin(time * 17f)));
            float g = 0.8f + 0.2f * Mathf.Sin(time * 5f) * Mathf.Sin(time * 2.3f);
            fireGlow.localScale = new Vector3(glowScale.x * g, glowScale.y * (0.85f + 0.15f * g), glowScale.z);
        }
    }

    /// <summary>
    /// Resistances Lab (on a sulfur site): a small steel mill in dark steel with an orange furnace glow. A blast
    /// furnace tower with a glowing tap hole and a chimney, an ore hopper fed by an inclined conveyor, a rolling-mill
    /// line where a glowing hot plate slides through roller stands, and pallets of finished grey armour plate.
    /// </summary>
    public class ResistancesLabModel
    {
        public Vector3 LampPos;
        Transform plate, tapGlow;
        Transform[] rollers;
        Vector3 tapScale;
        float lineX0, lineX1, time;

        static readonly Color MillSteel = new Color(0.26f, 0.27f, 0.29f);
        static readonly Color Hot = new Color(1f, 0.52f, 0.14f);
        static readonly Color Ore = new Color(0.5f, 0.24f, 0.15f);

        public static ResistancesLabModel Build(Transform f, float w, float d, Color team)
        {
            var m = new ResistancesLabModel();
            float hw = w / 2f, hd = d / 2f;
            Box(f, "Slab", new Vector3(0f, 0.1f, 0f), new Vector3(w, 0.2f, d), DarkConcrete);

            // Blast furnace tower, back-right.
            Vector3 bf = new Vector3(hw - 1.2f, 0.2f, hd - 1.2f);
            Box(f, "Furnace base", bf + new Vector3(0f, 0.35f, 0f), new Vector3(1.9f, 0.7f, 1.9f), MillSteel * 1.2f);
            Cyl(f, "Furnace stack", bf + new Vector3(0f, 2.2f, 0f), 1.45f, 3.0f, MillSteel);
            for (int k = 0; k < 4; k++)
                Cyl(f, "Furnace band", bf + new Vector3(0f, 1.0f + k * 0.7f, 0f), 1.52f, 0.1f, k == 2 ? team : DarkSteel);
            Cyl(f, "Furnace top", bf + new Vector3(0f, 3.8f, 0f), 1.0f, 0.3f, DarkSteel);
            Cyl(f, "Chimney", bf + new Vector3(0.3f, 4.9f, 0.3f), 0.35f, 2.0f, MillSteel * 0.9f);
            Cyl(f, "Chimney cap", bf + new Vector3(0.3f, 5.95f, 0.3f), 0.45f, 0.08f, DarkSteel);
            Strut(f, "Downcomer", bf + new Vector3(-0.5f, 3.7f, 0f), bf + new Vector3(-1.2f, 1.0f, -0.4f), 0.22f, MillSteel * 1.1f);
            Box(f, "Tap hole", bf + new Vector3(-0.5f, 0.8f, -0.73f), new Vector3(0.5f, 0.4f, 0.04f), DarkSteel);
            m.tapGlow = GlowPart(PrimitiveType.Cube, f, "Tap glow", bf + new Vector3(-0.5f, 0.8f, -0.76f), new Vector3(0.36f, 0.26f, 0.02f), Hot).transform;
            m.tapScale = m.tapGlow.localScale;
            Box(f, "Runner", bf + new Vector3(-0.5f, 0.23f, -1.2f), new Vector3(0.25f, 0.05f, 0.9f), DarkSteel);
            GlowPart(PrimitiveType.Cube, f, "Molten runner", bf + new Vector3(-0.5f, 0.26f, -1.2f), new Vector3(0.15f, 0.02f, 0.85f), Hot);

            // Ore hopper on legs, back-left, fed by an inclined conveyor from the front-left corner.
            Vector3 oh = new Vector3(-hw + 1.0f, 0.2f, hd - 0.9f);
            for (int s = -1; s <= 1; s += 2)
                for (int k = -1; k <= 1; k += 2)
                    Box(f, "Hopper leg", oh + new Vector3(s * 0.4f, 0.75f, k * 0.4f), new Vector3(0.08f, 1.5f, 0.08f), DarkSteel);
            Box(f, "Ore hopper", oh + new Vector3(0f, 1.8f, 0f), new Vector3(1.0f, 0.6f, 1.0f), Rust);
            Box(f, "Hopper chute", oh + new Vector3(0.5f, 1.35f, 0f), new Vector3(0.6f, 0.15f, 0.3f), Rust * 0.8f, new Vector3(0f, 0f, -25f));
            Part(PrimitiveType.Sphere, f, "Ore heap", oh + new Vector3(0f, 2.12f, 0f), new Vector3(0.9f, 0.35f, 0.9f), Ore);
            Strut(f, "Feed conveyor", new Vector3(-hw + 0.3f, 0.35f, -0.3f), oh + new Vector3(-0.2f, 2.05f, -0.5f), 0.32f, DarkSteel);
            Strut(f, "Feed belt", new Vector3(-hw + 0.3f, 0.5f, -0.3f), oh + new Vector3(-0.2f, 2.2f, -0.5f), 0.22f, Rubber);
            for (int k = 0; k < 4; k++)
            {
                float t = 0.15f + k * 0.22f;
                Vector3 a = Vector3.Lerp(new Vector3(-hw + 0.3f, 0.55f, -0.3f), oh + new Vector3(-0.2f, 2.25f, -0.5f), t);
                Part(PrimitiveType.Sphere, f, "Ore lump", a, new Vector3(0.16f, 0.12f, 0.16f), Ore);
            }
            Strut(f, "Conveyor leg", new Vector3(-hw + 0.5f, 0.2f, 0.2f), new Vector3(-hw + 0.5f, 1.1f, 0.2f), 0.06f, DarkSteel);

            // Rolling-mill line along the front.
            m.lineX0 = -hw + 0.5f; m.lineX1 = hw - 1.9f;
            float lz = -0.75f, ly = 0.62f;
            Box(f, "Mill bed", new Vector3((m.lineX0 + m.lineX1) / 2f, 0.38f, lz), new Vector3(m.lineX1 - m.lineX0 + 0.4f, 0.36f, 0.8f), DarkSteel);
            int stands = 3;
            m.rollers = new Transform[stands * 2];
            for (int k = 0; k < stands; k++)
            {
                float x = Mathf.Lerp(m.lineX0 + 0.6f, m.lineX1 - 0.4f, k / (float)(stands - 1));
                for (int s = -1; s <= 1; s += 2)
                    Box(f, "Stand housing", new Vector3(x, 0.95f, lz + s * 0.45f), new Vector3(0.35f, 1.1f, 0.14f), team * (k == 1 ? 0.9f : 0.7f));
                Box(f, "Stand cap", new Vector3(x, 1.55f, lz), new Vector3(0.4f, 0.14f, 1.05f), MillSteel);
                for (int r = 0; r < 2; r++)
                {
                    var roll = Group(f, "Roller", new Vector3(x, ly + (r == 0 ? -0.13f : 0.15f), lz));
                    Cyl(roll, "Roll", Vector3.zero, 0.24f, 0.8f, Steel * 0.9f, new Vector3(90f, 0f, 0f));
                    Box(roll, "Roll mark", new Vector3(0f, 0.12f, 0f), new Vector3(0.04f, 0.02f, 0.78f), DarkSteel);
                    m.rollers[k * 2 + r] = roll;
                }
            }
            m.plate = Group(f, "Hot plate", new Vector3(m.lineX0, ly + 0.01f, lz));
            GlowPart(PrimitiveType.Cube, m.plate, "Hot slab", Vector3.zero, new Vector3(0.9f, 0.05f, 0.6f), Hot);

            // Pallets of finished armour plate, front-right.
            Vector3 pp = new Vector3(hw - 0.85f, 0.2f, -0.6f);
            for (int p = 0; p < 2; p++)
            {
                Vector3 pc = pp + new Vector3(0f, 0f, -0.9f + p * 1.25f);
                Box(f, "Pallet", pc + new Vector3(0f, 0.06f, 0f), new Vector3(1.1f, 0.12f, 0.9f), Wood * 0.75f);
                for (int k = 0; k < 5 - p; k++)
                    Box(f, "Armour plate", pc + new Vector3((k % 2) * 0.03f, 0.16f + k * 0.07f, 0f), new Vector3(1.0f, 0.06f, 0.8f), Steel * (k % 2 == 0 ? 1.05f : 0.92f));
                Box(f, "Strap", pc + new Vector3(0f, 0.3f, 0f), new Vector3(0.05f, 0.4f, 0.82f), team);
            }
            m.LampPos = new Vector3(-hw + 0.3f, 0.45f, -hd + 0.3f);
            m.Tick(0.7f);
            return m;
        }

        public void Tick(float dt)
        {
            time += dt;
            // The hot plate slides through the stands (4 s per pass), then the next one enters.
            float t = (time / 4f) % 1f;
            var p = plate.localPosition;
            plate.localPosition = new Vector3(Mathf.Lerp(lineX0, lineX1, t), p.y, p.z);
            for (int i = 0; i < rollers.Length; i++)
                rollers[i].localRotation = Quaternion.Euler(0f, 0f, (i % 2 == 0 ? -1f : 1f) * time * 180f);
            float g = 1f + 0.08f * Mathf.Sin(time * 7f) * Mathf.Sin(time * 2.3f);
            tapGlow.localScale = new Vector3(tapScale.x * g, tapScale.y * g, tapScale.z);
        }
    }
}

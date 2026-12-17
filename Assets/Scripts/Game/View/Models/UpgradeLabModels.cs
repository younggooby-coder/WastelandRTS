using UnityEngine;
using static Wasteland.ModelKit;

namespace Wasteland
{
    /// <summary>Shared bits for the radioactive-site upgrade buildings.</summary>
    static class LabKit
    {
        public static readonly Color RadGlow = new Color(0.62f, 1f, 0.25f);

        // 3x5 pixel glyphs, top row first.
        static readonly string[] GlyphN = { "1..1", "11.1", "1.11", "1..1", "1..1" };
        static readonly string[] Glyph2 = { "111", "..1", "111", "1..", "111" };
        static readonly string[] GlyphO = { "111", "1.1", "1.1", "1.1", "111" };

        /// <summary>A stencilled word made of pixel boxes on a plate's face (local -Z), centred on pos.</summary>
        public static void StencilN2O(Transform t, Vector3 pos, float px, Color color)
        {
            var glyphs = new[] { GlyphN, Glyph2, GlyphO };
            int cols = 0;
            foreach (var g in glyphs) cols += g[0].Length + 1;
            cols -= 1;
            float width = cols * px;
            int start = 0;
            foreach (var glyph in glyphs)
            {
                for (int row = 0; row < 5; row++)
                    for (int col = 0; col < glyph[row].Length; col++)
                    {
                        if (glyph[row][col] != '1') continue;
                        float x = -width / 2f + (start + col + 0.5f) * px;
                        float y = (2 - row) * px;
                        Box(t, "Stencil", pos + new Vector3(x, y, 0f), new Vector3(px * 0.95f, px * 0.95f, 0.01f), color);
                    }
                start += glyph[0].Length + 1;
            }
        }
    }

    /// <summary>
    /// Nitrous Plant (on a radioactive site): racks of frosted blue-white N2O cylinders with a stencilled panel, a big
    /// horizontal storage tank, a compressor with fan, gauges and pipes, a hose filling station, and a vent stack that
    /// puffs white vapour. A blue light flashes on the compressor; trefoil plates and a yellow-green glow strip tie it
    /// to the site.
    /// </summary>
    public class NitrousPlantModel
    {
        public Vector3 LampPos;
        Transform[] puffs = new Transform[3];
        Vector3 puffHome;
        Renderer blueLight;
        float time;

        static readonly Color GasBlue = new Color(0.55f, 0.7f, 0.9f);
        static readonly Color Frost = new Color(0.9f, 0.93f, 0.96f);

        public static NitrousPlantModel Build(Transform f, float w, float d, Color team)
        {
            var m = new NitrousPlantModel();
            float hw = w / 2f, hd = d / 2f;
            Box(f, "Slab", new Vector3(0f, 0.1f, 0f), new Vector3(w, 0.2f, d), DarkConcrete);

            // Cylinder rack, back-left: 2 x 3 standing tanks in a team-colour frame.
            Vector3 rc = new Vector3(-hw + 1.4f, 0.2f, hd - 1.1f);
            for (int r = 0; r < 2; r++)
                for (int c = 0; c < 3; c++)
                {
                    Vector3 p = rc + new Vector3(-0.75f + c * 0.75f, 0f, -0.35f + r * 0.7f);
                    Cyl(f, "N2O tank", p + new Vector3(0f, 1.0f, 0f), 0.6f, 1.9f, GasBlue);
                    Cyl(f, "Frost", p + new Vector3(0f, 0.3f, 0f), 0.63f, 0.45f, Frost);
                    Part(PrimitiveType.Sphere, f, "Tank dome", p + new Vector3(0f, 1.95f, 0f), new Vector3(0.6f, 0.3f, 0.6f), GasBlue * 1.05f);
                    Cyl(f, "Valve", p + new Vector3(0f, 2.15f, 0f), 0.15f, 0.2f, DarkSteel);
                    Cyl(f, "Tank band", p + new Vector3(0f, 1.3f, 0f), 0.62f, 0.1f, OffWhite);
                }
            for (int k = -1; k <= 1; k += 2)
            {
                Box(f, "Rack rail", rc + new Vector3(0f, 0.8f, k * 0.72f), new Vector3(2.4f, 0.1f, 0.08f), team * 0.85f);
                Box(f, "Rack rail", rc + new Vector3(0f, 1.6f, k * 0.72f), new Vector3(2.4f, 0.1f, 0.08f), team * 0.85f);
                Box(f, "Rack post", rc + new Vector3(k * 1.15f, 1.0f, -0.72f), new Vector3(0.1f, 2.0f, 0.1f), DarkSteel);
                Box(f, "Rack post", rc + new Vector3(k * 1.15f, 1.0f, 0.72f), new Vector3(0.1f, 2.0f, 0.1f), DarkSteel);
            }
            GlowPart(PrimitiveType.Cube, f, "Rad glow strip", rc + new Vector3(0f, 0.04f, -0.8f), new Vector3(2.4f, 0.04f, 0.08f), LabKit.RadGlow);
            // Stencil panel on the rack front.
            Box(f, "Stencil panel", rc + new Vector3(0f, 1.2f, -0.78f), new Vector3(1.3f, 0.55f, 0.04f), OffWhite * 0.9f);
            LabKit.StencilN2O(f, rc + new Vector3(0f, 1.2f, -0.81f), 0.09f, new Color(0.15f, 0.3f, 0.65f));

            // Big horizontal storage tank, right.
            Vector3 st = new Vector3(hw - 1.0f, 0.2f, 0.4f);
            for (int k = -1; k <= 1; k += 2)
                Box(f, "Saddle", st + new Vector3(0f, 0.35f, k * 1.0f), new Vector3(1.1f, 0.7f, 0.25f), DarkSteel);
            Cyl(f, "Storage tank", st + new Vector3(0f, 0.95f, 0f), 1.3f, 3.2f, Frost * 0.95f, new Vector3(90f, 0f, 0f));
            Part(PrimitiveType.Sphere, f, "Tank end", st + new Vector3(0f, 0.95f, 1.6f), new Vector3(1.3f, 1.3f, 0.5f), Frost * 0.95f);
            Part(PrimitiveType.Sphere, f, "Tank end", st + new Vector3(0f, 0.95f, -1.6f), new Vector3(1.3f, 1.3f, 0.5f), Frost * 0.95f);
            Cyl(f, "Tank stripe", st + new Vector3(0f, 0.95f, 0.5f), 1.33f, 0.25f, GasBlue, new Vector3(90f, 0f, 0f));
            Cyl(f, "Tank stripe", st + new Vector3(0f, 0.95f, -0.5f), 1.33f, 0.12f, team, new Vector3(90f, 0f, 0f));
            for (int k = 0; k < 3; k++)
                Part(PrimitiveType.Sphere, f, "Frost patch", st + new Vector3(0.35f - k * 0.3f, 0.5f + k * 0.12f, -1.1f + k * 0.9f), new Vector3(0.5f, 0.25f, 0.6f), Color.white * 0.97f);
            SiteModel.Trefoil(f, st + new Vector3(-0.66f, 1.0f, -0.9f), 0.32f, new Vector3(0f, 90f, 0f));

            // Compressor housing, front-left, with fan, gauges, flashing blue light and a trefoil plate.
            Vector3 cp = new Vector3(-hw + 1.2f, 0.2f, -hd + 1.3f);
            Box(f, "Compressor", cp + new Vector3(0f, 0.6f, 0f), new Vector3(1.6f, 1.2f, 1.2f), Steel);
            Box(f, "Compressor stripe", cp + new Vector3(0f, 1.0f, -0.61f), new Vector3(1.6f, 0.12f, 0.02f), team);
            Cyl(f, "Fan shroud", cp + new Vector3(-0.3f, 1.25f, 0f), 0.75f, 0.1f, DarkSteel);
            for (int k = 0; k < 3; k++)
                Box(f, "Fan blade", cp + new Vector3(-0.3f, 1.31f, 0f), new Vector3(0.65f, 0.02f, 0.1f), Steel * 0.7f, new Vector3(0f, k * 60f, 0f));
            for (int k = 0; k < 3; k++)
            {
                Vector3 g = cp + new Vector3(-0.5f + k * 0.4f, 0.6f, -0.615f);
                Cyl(f, "Gauge", g, 0.22f, 0.03f, OffWhite, new Vector3(90f, 0f, 0f));
                Box(f, "Needle", g + new Vector3(0f, 0.02f, -0.02f), new Vector3(0.02f, 0.09f, 0.01f), new Color(0.8f, 0.15f, 0.1f), new Vector3(0f, 0f, -30f + k * 35f));
            }
            SiteModel.Trefoil(f, cp + new Vector3(0.55f, 0.55f, -0.61f), 0.3f, Vector3.zero);
            Cyl(f, "Light base", cp + new Vector3(0.5f, 1.24f, 0.3f), 0.18f, 0.06f, DarkSteel);
            m.blueLight = GlowPart(PrimitiveType.Sphere, f, "Blue light", cp + new Vector3(0.5f, 1.36f, 0.3f), Vector3.one * 0.2f, new Color(0.3f, 0.6f, 1f)).GetComponent<Renderer>();
            // Pipes: compressor -> rack, compressor -> storage tank.
            Strut(f, "Pipe", cp + new Vector3(0f, 0.9f, 0.6f), rc + new Vector3(-0.75f, 0.9f, -0.4f), 0.1f, Steel * 0.85f);
            Strut(f, "Pipe", cp + new Vector3(0.8f, 0.4f, 0f), new Vector3(st.x - 0.6f, 0.4f, cp.z), 0.1f, Steel * 0.85f);
            Strut(f, "Pipe", new Vector3(st.x - 0.6f, 0.4f, cp.z), st + new Vector3(-0.6f, 0.4f, -1.2f), 0.1f, Steel * 0.85f);

            // Hose filling station, front-right.
            Vector3 fs = new Vector3(hw - 1.0f, 0.2f, -hd + 0.75f);
            Box(f, "Island", fs + new Vector3(0f, 0.08f, 0f), new Vector3(1.0f, 0.16f, 0.6f), Concrete);
            for (int k = 0; k < 4; k++)
                Box(f, "Island hazard", fs + new Vector3(-0.4f + k * 0.27f, 0.17f, -0.31f), new Vector3(0.13f, 0.16f, 0.02f), k % 2 == 0 ? Hazard : Rubber);
            Box(f, "Pump", fs + new Vector3(0f, 0.75f, 0f), new Vector3(0.45f, 1.15f, 0.35f), GasBlue * 0.9f);
            Box(f, "Pump head", fs + new Vector3(0f, 1.38f, 0f), new Vector3(0.5f, 0.15f, 0.4f), team);
            Box(f, "Pump screen", fs + new Vector3(0f, 1.0f, -0.18f), new Vector3(0.28f, 0.2f, 0.02f), Glass);
            Strut(f, "Hose", fs + new Vector3(0.24f, 1.1f, 0f), fs + new Vector3(0.5f, 0.5f, -0.1f), 0.06f, Rubber);
            Strut(f, "Hose", fs + new Vector3(0.5f, 0.5f, -0.1f), fs + new Vector3(0.3f, 0.75f, -0.2f), 0.06f, Rubber);
            Box(f, "Nozzle", fs + new Vector3(0.28f, 0.8f, -0.22f), new Vector3(0.06f, 0.18f, 0.06f), DarkSteel);

            // Vent stack with vapour puffs, back-right.
            Vector3 vs = new Vector3(hw - 0.45f, 0.2f, hd - 0.45f);
            Cyl(f, "Vent stack", vs + new Vector3(0f, 1.6f, 0f), 0.26f, 3.2f, Steel);
            Cyl(f, "Vent band", vs + new Vector3(0f, 2.6f, 0f), 0.3f, 0.2f, team);
            Cyl(f, "Vent cap", vs + new Vector3(0f, 3.25f, 0f), 0.36f, 0.08f, DarkSteel);
            m.puffHome = vs + new Vector3(0f, 3.4f, 0f);
            for (int i = 0; i < 3; i++)
                m.puffs[i] = GlowPart(PrimitiveType.Sphere, f, "Vapour", m.puffHome, Vector3.one * 0.3f, new Color(0.95f, 0.97f, 1f, 0.35f)).transform;

            m.LampPos = new Vector3(-hw + 0.35f, 1.6f, -hd + 0.35f);
            m.Tick(0.6f);
            return m;
        }

        public void Tick(float dt)
        {
            time += dt;
            for (int i = 0; i < puffs.Length; i++)
            {
                float t = (time * 0.35f + i / 3f) % 1f;
                float s = Mathf.Sin(t * Mathf.PI) * 0.55f;
                puffs[i].localPosition = puffHome + new Vector3(t * 0.4f, t * 1.3f, t * 0.15f);
                puffs[i].localScale = new Vector3(s, s * 0.8f, s);
            }
            bool on = (time % 1.1f) < 0.35f;
            if (blueLight.enabled != on) blueLight.enabled = on;
        }
    }

    /// <summary>
    /// Run-and-gun Lab (on a radioactive site): a test range. A turntable in front carries a bare vehicle frame that
    /// rocks while a gun on a gimbal above it stays level (a weapon stabiliser rig); the table rotates slowly while the
    /// lab is complete. A fortified back wall with sandbags and a trefoil plate, ammo crates, target boards, and a
    /// sensor mast with a spinning dish.
    /// </summary>
    public class RunGunLabModel
    {
        public Vector3 LampPos;
        Transform table, frame, dish;
        float time;

        // The Blender model (Art/Concepts/RunGunLab.blend): a patched-up nuclear plant on the radioactive site.
        Transform rig;
        Renderer stackLamp;
        Transform[] steam;
        Vector3[] steamHome;
        float[] steamPhase;
        float steamScale;

        static readonly Color SteamColor = new Color(0.92f, 0.92f, 0.88f, 0.34f);

        /// <summary>
        /// The Blender run-and-gun lab: a cracked reactor dome, cooling tower, stack, control block and a test range with
        /// a gimballed gun rig. Modelled 3 x 3 units; scaled to the footprint. The gun rig sweeps, the stack lamp blinks
        /// and steam rises from the cooling tower and the dome vent.
        /// </summary>
        static RunGunLabModel BuildImported(Transform f, float w, float d, Color team)
        {
            var m = new RunGunLabModel();
            float k = Mathf.Min(w, d) / 3f;
            var root = ImportedModel.Spawn("RunGunLab", f, k, 180f);

            // Gun rig: gathered into a group turning about its post (Blender (x, y, z) is (x, z, y) here).
            m.rig = Group(f, "Gun rig", new Vector3(0.97f, 0.98f, -0.75f) * k);
            foreach (var n in new[] { "RG_RigOuter", "RG_RigInner", "RG_RigGun", "RG_RigBarrel0", "RG_RigBarrel1", "RG_RigBarrel2", "RG_RigBarrel3", "RG_RigShield" })
            {
                var t = ImportedModel.FindDeep(root, n);
                if (t != null) t.SetParent(m.rig, true);
            }
            ImportedModel.Finish("RunGunLab", team, new[] { root, m.rig }, "RG_StackLamp");
            var lamp = ImportedModel.FindDeep(root, "RG_StackLamp");
            m.stackLamp = lamp != null ? lamp.GetComponent<Renderer>() : null;

            // Steam: from the cooling tower's mouth and the dome vent.
            Vector3[] vents = { new Vector3(0.78f, 1.47f, 0.72f) * k, new Vector3(-0.62f, 1.14f, 0.5f) * k };
            int per = 4;
            m.steam = new Transform[vents.Length * per]; m.steamHome = new Vector3[m.steam.Length]; m.steamPhase = new float[m.steam.Length];
            m.steamScale = k;
            for (int v = 0; v < vents.Length; v++)
                for (int i = 0; i < per; i++)
                {
                    int j = v * per + i;
                    m.steamHome[j] = vents[v];
                    m.steamPhase[j] = (i / (float)per + v * 0.37f) % 1f;
                    m.steam[j] = GlowPart(PrimitiveType.Sphere, f, "Steam", vents[v], Vector3.one * 0.3f, SteamColor).transform;
                }
            m.LampPos = new Vector3(-1.36f, 1.32f, 1.33f) * k;
            m.Tick(0.5f);
            return m;
        }

        public static RunGunLabModel Build(Transform f, float w, float d, Color team)
        {
            if (ImportedModel.Available("RunGunLab")) return BuildImported(f, w, d, team);
            var m = new RunGunLabModel();
            float hw = w / 2f, hd = d / 2f;
            Box(f, "Slab", new Vector3(0f, 0.1f, 0f), new Vector3(w, 0.2f, d), DarkConcrete);
            for (int k = 0; k < 9; k++)
            {
                Box(f, "Hazard", new Vector3(-hw + 0.35f + k * (w - 0.7f) / 8f, 0.21f, -hd + 0.2f), new Vector3(0.3f, 0.02f, 0.2f), Hazard, new Vector3(0f, 40f, 0f));
            }

            // Fortified back wall (test garage) with armour, sandbags, a team stripe and a trefoil plate.
            Box(f, "Back wall", new Vector3(0f, 1.2f, hd - 0.35f), new Vector3(w - 0.3f, 2.0f, 0.5f), Concrete * 0.9f);
            Box(f, "Wall cap", new Vector3(0f, 2.25f, hd - 0.35f), new Vector3(w - 0.2f, 0.12f, 0.6f), DarkSteel);
            Box(f, "Wall stripe", new Vector3(0f, 1.8f, hd - 0.61f), new Vector3(w - 0.3f, 0.14f, 0.02f), team);
            for (int k = -1; k <= 1; k += 2)
                Box(f, "Armour plate", new Vector3(k * w * 0.25f, 0.95f, hd - 0.62f), new Vector3(w * 0.3f, 1.0f, 0.05f), k < 0 ? Rust : Steel * 0.85f, new Vector3(-6f, 0f, k * 2f));
            SiteModel.Trefoil(f, new Vector3(0f, 1.2f, hd - 0.63f), 0.45f, Vector3.zero);
            Box(f, "Garage door", new Vector3(-w * 0.25f, 0.9f, hd - 0.65f), new Vector3(1.2f, 1.2f, 0.03f), DarkSteel);
            for (int i = 0; i < 6; i++)
                Part(PrimitiveType.Sphere, f, "Sandbag", new Vector3(w * 0.05f + i * 0.45f, 0.35f + (i % 2) * 0.05f, hd - 0.75f), new Vector3(0.5f, 0.24f, 0.32f), Sand);

            // Turntable with the stabiliser rig.
            Vector3 tc = new Vector3(-0.3f, 0.2f, -0.35f);
            Cyl(f, "Turntable base", tc + new Vector3(0f, 0.05f, 0f), 2.9f, 0.1f, DarkSteel);
            GlowPart(PrimitiveType.Cylinder, f, "Rad glow ring", tc + new Vector3(0f, 0.11f, 0f), new Vector3(3.0f, 0.01f, 3.0f), LabKit.RadGlow * 0.8f);
            m.table = Group(f, "Turntable", tc + new Vector3(0f, 0.12f, 0f));
            Cyl(m.table, "Table", new Vector3(0f, 0.05f, 0f), 2.7f, 0.1f, Steel * 0.8f);
            for (int k = 0; k < 8; k++)
                Box(m.table, "Table stripe", Quaternion.Euler(0f, k * 45f, 0f) * new Vector3(0f, 0.11f, 1.15f), new Vector3(0.3f, 0.02f, 0.2f), k % 2 == 0 ? Hazard : Rubber, new Vector3(0f, k * 45f, 0f));
            // The vehicle frame rocks (see Tick) ...
            m.frame = Group(m.table, "Test frame", new Vector3(0f, 0.45f, 0f));
            Box(m.frame, "Frame rail", new Vector3(-0.35f, 0f, 0f), new Vector3(0.1f, 0.12f, 1.8f), DarkSteel);
            Box(m.frame, "Frame rail", new Vector3(0.35f, 0f, 0f), new Vector3(0.1f, 0.12f, 1.8f), DarkSteel);
            for (int k = -1; k <= 1; k += 2)
            {
                Box(m.frame, "Cross member", new Vector3(0f, 0f, k * 0.7f), new Vector3(0.8f, 0.1f, 0.1f), DarkSteel);
                for (int s = -1; s <= 1; s += 2)
                    Cyl(m.frame, "Test wheel", new Vector3(s * 0.52f, -0.12f, k * 0.6f), 0.5f, 0.15f, Rubber, new Vector3(0f, 0f, 90f));
            }
            Box(m.frame, "Mount plate", new Vector3(0f, 0.08f, 0f), new Vector3(0.6f, 0.05f, 0.6f), team);
            // ... while the gun on the gimbal stays level (child of the table, not the frame).
            var gimbal = Group(m.table, "Gimbal", new Vector3(0f, 1.05f, 0f));
            for (int s = -1; s <= 1; s += 2)
                Box(gimbal, "Gimbal post", new Vector3(s * 0.32f, -0.3f, 0f), new Vector3(0.07f, 0.6f, 0.07f), Steel);
            Cyl(gimbal, "Gimbal ring", Vector3.zero, 0.75f, 0.05f, Hazard, new Vector3(0f, 0f, 90f));
            Box(gimbal, "Receiver", new Vector3(0f, 0.02f, 0f), new Vector3(0.22f, 0.22f, 0.55f), DarkSteel);
            Cyl(gimbal, "Barrel", new Vector3(0f, 0.04f, 0.6f), 0.08f, 0.8f, Steel * 0.75f, new Vector3(90f, 0f, 0f));
            Box(gimbal, "Muzzle brake", new Vector3(0f, 0.04f, 1.0f), new Vector3(0.14f, 0.1f, 0.12f), DarkSteel);
            Box(gimbal, "Ammo drum", new Vector3(0.16f, -0.05f, -0.05f), new Vector3(0.12f, 0.2f, 0.2f), Olive);
            Box(gimbal, "Sight", new Vector3(0f, 0.17f, 0.05f), new Vector3(0.06f, 0.08f, 0.2f), Glass);

            // Ammo crates, front-left.
            for (int k = 0; k < 5; k++)
                Box(f, "Ammo crate", new Vector3(-hw + 0.55f + (k % 3) * 0.55f, 0.4f + (k / 3) * 0.4f, -hd + 0.85f + (k % 2) * 0.05f), new Vector3(0.5f, 0.38f, 0.38f), k == 4 ? Hazard * 0.8f : Olive * 1.1f);
            // Target boards, right side.
            for (int k = 0; k < 3; k++)
            {
                Vector3 tp = new Vector3(hw - 0.55f, 0.2f, -hd + 0.9f + k * 1.2f);
                Box(f, "Target post", tp + new Vector3(0f, 0.6f, 0f), new Vector3(0.08f, 1.2f, 0.08f), Wood);
                var board = Group(f, "Target", tp + new Vector3(-0.06f, 1.15f, 0f));   // rings face the turntable (-X)
                board.localRotation = Quaternion.Euler(0f, 90f + (k - 1) * 12f, 0f);
                Box(board, "Board", Vector3.zero, new Vector3(0.75f, 0.75f, 0.04f), OffWhite);
                Cyl(board, "Ring", new Vector3(0f, 0f, -0.025f), 0.6f, 0.01f, new Color(0.75f, 0.15f, 0.12f), new Vector3(90f, 0f, 0f));
                Cyl(board, "Ring", new Vector3(0f, 0f, -0.03f), 0.42f, 0.01f, OffWhite, new Vector3(90f, 0f, 0f));
                Cyl(board, "Bull", new Vector3(0f, 0f, -0.035f), 0.2f, 0.01f, new Color(0.75f, 0.15f, 0.12f), new Vector3(90f, 0f, 0f));
                for (int h = 0; h < 3; h++)
                    Cyl(board, "Hole", new Vector3(-0.15f + h * 0.14f, 0.12f - h * 0.1f, -0.04f), 0.05f, 0.01f, Rubber, new Vector3(90f, 0f, 0f));
            }
            // Sensor mast with a spinning dish, back-right.
            Vector3 mp = new Vector3(hw - 0.5f, 0.2f, hd - 1.1f);
            Cyl(f, "Mast", mp + new Vector3(0f, 1.6f, 0f), 0.14f, 3.2f, DarkSteel);
            Box(f, "Mast band", mp + new Vector3(0f, 2.3f, 0f), new Vector3(0.2f, 0.25f, 0.2f), team);
            m.dish = Group(f, "Sensor dish", mp + new Vector3(0f, 3.3f, 0f));
            var tilt = Group(m.dish, "Dish tilt", Vector3.zero);
            tilt.localRotation = Quaternion.Euler(-60f, 0f, 0f);
            Cyl(tilt, "Dish", new Vector3(0f, 0f, 0f), 0.9f, 0.05f, OffWhite * 0.9f);
            Cyl(tilt, "Feed", new Vector3(0f, 0.2f, 0f), 0.05f, 0.4f, DarkSteel);
            GlowPart(PrimitiveType.Sphere, f, "Mast light", mp + new Vector3(0f, 3.65f, 0f), Vector3.one * 0.12f, LabKit.RadGlow);

            m.LampPos = new Vector3(-hw + 0.35f, 2.45f, hd - 0.35f);
            m.Tick(0.5f);
            return m;
        }

        public void Tick(float dt)
        {
            time += dt;
            if (rig != null)
            {
                // Imported model: the gun rig sweeps back and forth, the stack lamp blinks, steam rises.
                rig.localRotation = Quaternion.Euler(0f, Mathf.Sin(time * 0.6f) * 50f, 0f);
                bool on = (time % 1.8f) < 0.35f;
                if (stackLamp != null && stackLamp.enabled != on) stackLamp.enabled = on;
                for (int i = 0; i < steam.Length; i++)
                {
                    float t = (time * 0.24f + steamPhase[i]) % 1f;
                    float s = Mathf.Sin(t * Mathf.PI) * (0.5f + 0.3f * steamPhase[i]) * steamScale;
                    steam[i].localPosition = steamHome[i] + new Vector3(t * 0.3f, t * 1.6f, t * 0.12f) * steamScale;
                    steam[i].localScale = new Vector3(s, s * 0.8f, s);
                }
                return;
            }
            table.localRotation = Quaternion.Euler(0f, time * 12f, 0f);
            frame.localRotation = Quaternion.Euler(Mathf.Sin(time * 1.3f) * 6f, 0f, Mathf.Sin(time * 1.7f + 1f) * 8f);
            dish.localRotation = Quaternion.Euler(0f, time * 50f, 0f);
        }
    }
}

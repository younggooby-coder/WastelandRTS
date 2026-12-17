using UnityEngine;
using static Wasteland.ModelKit;

namespace Wasteland
{
    /// <summary>
    /// Armored factory (sized from the footprint): a military vehicle works. An olive-drab armoured hangar with a
    /// curved roof and camo bands, heavy riveted blast doors with hazard stripes (they slide open while training,
    /// showing the tank hull inside), a gantry crane over the front apron, and a raised helipad with an H, a ring
    /// and green corner lights beside it, plus a windsock and ammo crates.
    /// </summary>
    public class ArmoredFactoryModel
    {
        public Vector3 LampPos;
        Transform leftDoor, rightDoor;
        float doorSlide, open;
        Renderer[] padLights = new Renderer[4];
        float time;

        public static ArmoredFactoryModel Build(Transform f, float w, float d, Color team)
        {
            if (ImportedModel.Available("ArmorFactory")) return BuildImported(f, w, d, team);
            var m = new ArmoredFactoryModel();
            float hw = w / 2f, hd = d / 2f;
            Color camo = new Color(0.25f, 0.24f, 0.17f);

            Box(f, "Slab", new Vector3(0f, 0.1f, 0f), new Vector3(w, 0.2f, d), DarkConcrete);

            // Hangar: left part of the footprint, set back for a front apron.
            float padW = Mathf.Min(3.2f, w * 0.34f);
            float x0 = -hw + 0.1f, x1 = hw - padW - 0.3f, z0 = -hd + 1.6f, z1 = hd - 0.1f;
            float hx = (x0 + x1) / 2f, hz = (z0 + z1) / 2f, hwid = x1 - x0, hdep = z1 - z0;
            float wallH = 2.3f, archH = 1.7f, a = hwid / 2f;

            // Side walls, back wall.
            Box(f, "Wall", new Vector3(x0 + 0.15f, 0.2f + wallH / 2f, hz), new Vector3(0.3f, wallH, hdep), Olive);
            Box(f, "Wall", new Vector3(x1 - 0.15f, 0.2f + wallH / 2f, hz), new Vector3(0.3f, wallH, hdep), Olive);
            Box(f, "Back wall", new Vector3(hx, 0.2f + wallH / 2f, z1 - 0.15f), new Vector3(hwid, wallH, 0.3f), Olive * 0.95f);
            Box(f, "Interior", new Vector3(hx, 0.22f, hz), new Vector3(hwid - 0.6f, 0.04f, hdep - 0.4f), Oil * 2f);
            // Buttresses on the sides.
            for (int k = 0; k < 3; k++)
            {
                float zz = z0 + 0.8f + k * (hdep - 1.6f) / 2f;
                Box(f, "Buttress", new Vector3(x0 + 0.1f, 1.0f, zz), new Vector3(0.5f, 1.6f, 0.4f), DarkOlive, new Vector3(0f, 0f, -14f));
            }

            // Curved armoured roof: segments around an elliptical arch, alternating camo bands.
            int segs = 8;
            float baseY = 0.2f + wallH;
            Vector3 prev = new Vector3(x0, baseY, 0f);
            for (int i = 1; i <= segs; i++)
            {
                float t = Mathf.PI * i / segs;
                Vector3 p = new Vector3(hx - Mathf.Cos(t) * a, baseY + Mathf.Sin(t) * archH, 0f);
                Vector3 mid = (prev + p) / 2f;
                Vector3 dir = p - prev;
                float ang = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                Box(f, "Roof", new Vector3(mid.x, mid.y, hz), new Vector3(dir.magnitude + 0.05f, 0.2f, hdep + 0.2f), i % 3 == 0 ? camo : (i % 2 == 0 ? Olive : DarkOlive), new Vector3(0f, 0f, ang));
                if (i == segs / 2 || i == segs / 2 + 1)
                    Box(f, "Roof stripe", new Vector3(mid.x, mid.y + 0.11f, hz), new Vector3(dir.magnitude * 0.9f, 0.03f, 0.6f), team, new Vector3(0f, 0f, ang));
                prev = p;
            }
            // Roof ribs.
            for (int k = 0; k < 4; k++)
            {
                float zz = z0 + 0.3f + k * (hdep - 0.6f) / 3f;
                Vector3 pv = new Vector3(x0, baseY, zz);
                for (int i = 1; i <= segs; i++)
                {
                    float t = Mathf.PI * i / segs;
                    Vector3 p = new Vector3(hx - Mathf.Cos(t) * (a + 0.08f), baseY + Mathf.Sin(t) * (archH + 0.08f), zz);
                    Strut(f, "Rib", pv, p, 0.12f, DarkSteel);
                    pv = p;
                }
            }
            // Arch ends: stepped fill under the curve, front and back.
            foreach (float ez in new[] { z0 + 0.15f, z1 - 0.15f })
            {
                int steps = 5;
                for (int k = 0; k < steps; k++)
                {
                    float yTop = archH * (k + 1) / steps;
                    float half = a * Mathf.Sqrt(Mathf.Max(0f, 1f - (yTop * yTop) / (archH * archH)));
                    if (half < 0.1f) continue;
                    Box(f, "Arch end", new Vector3(hx, baseY + archH * (k + 0.5f) / steps, ez), new Vector3(half * 2f, archH / steps, 0.3f), DarkOlive);
                }
            }
            // A big team-colour stencil on the front arch.
            Box(f, "Stencil", new Vector3(hx, baseY + 0.45f, z0 - 0.02f), new Vector3(1.6f, 0.5f, 0.02f), team);
            Box(f, "Stencil star", new Vector3(hx, baseY + 0.45f, z0 - 0.035f), new Vector3(0.3f, 0.3f, 0.02f), OffWhite, new Vector3(0f, 0f, 45f));

            // Blast door opening with a heavy riveted frame.
            float doorW = Mathf.Min(4.0f, hwid - 1.6f), doorH = Mathf.Min(2.3f, wallH);
            float fz = z0 + 0.15f;
            float sideW = (hwid - doorW) / 2f;
            Box(f, "Front wall", new Vector3(x0 + sideW / 2f, 0.2f + wallH / 2f, fz), new Vector3(sideW, wallH, 0.3f), Olive * 0.92f);
            Box(f, "Front wall", new Vector3(x1 - sideW / 2f, 0.2f + wallH / 2f, fz), new Vector3(sideW, wallH, 0.3f), Olive * 0.92f);
            for (int s = -1; s <= 1; s += 2)
            {
                float px = hx + s * (doorW / 2f + 0.15f);
                Box(f, "Door pillar", new Vector3(px, 0.2f + wallH / 2f + 0.15f, fz - 0.2f), new Vector3(0.35f, wallH + 0.3f, 0.45f), DarkSteel);
                for (int k = 0; k < 4; k++)
                    Part(PrimitiveType.Sphere, f, "Rivet", new Vector3(px, 0.5f + k * 0.55f, fz - 0.44f), Vector3.one * 0.08f, Steel);
            }
            Box(f, "Door lintel", new Vector3(hx, 0.2f + wallH + 0.1f, fz - 0.2f), new Vector3(doorW + 0.7f, 0.35f, 0.45f), DarkSteel);
            for (int k = 0; k < 8; k++)
                Box(f, "Lintel hazard", new Vector3(hx - doorW / 2f + (k + 0.5f) * doorW / 8f, 0.2f + wallH + 0.1f, fz - 0.43f), new Vector3(doorW / 8f, 0.33f, 0.02f), k % 2 == 0 ? Hazard : Rubber);
            // Tank hull being built inside.
            float tz = hz + 0.3f;
            Box(f, "Tank hull", new Vector3(hx, 0.6f, tz), new Vector3(1.5f, 0.5f, 2.4f), Olive * 1.1f);
            Box(f, "Tank glacis", new Vector3(hx, 0.65f, tz - 1.25f), new Vector3(1.5f, 0.3f, 0.4f), Olive, new Vector3(-35f, 0f, 0f));
            for (int s = -1; s <= 1; s += 2)
                Box(f, "Tank track", new Vector3(hx + s * 0.85f, 0.45f, tz), new Vector3(0.32f, 0.5f, 2.5f), Rubber);
            Box(f, "Tank turret", new Vector3(hx, 1.05f, tz + 0.2f), new Vector3(1.0f, 0.4f, 1.1f), Olive * 0.95f);
            Cyl(f, "Tank gun", new Vector3(hx, 1.05f, tz - 0.8f), 0.13f, 1.4f, DarkSteel, new Vector3(90f, 0f, 0f));
            GlowPart(PrimitiveType.Cube, f, "Hangar light", new Vector3(hx, baseY + 0.9f, hz), new Vector3(1.6f, 0.03f, 0.15f), Lamp);
            // Sliding blast door leaves.
            m.doorSlide = Mathf.Min(doorW / 2f - 0.1f, sideW + 0.1f);
            for (int s = -1; s <= 1; s += 2)
            {
                var leaf = Group(f, "Blast door", new Vector3(hx + s * doorW / 4f, 0.2f, fz - 0.55f));
                Box(leaf, "Leaf", new Vector3(0f, doorH / 2f, 0f), new Vector3(doorW / 2f, doorH, 0.25f), Steel * 0.85f);
                Box(leaf, "Leaf plate", new Vector3(0f, doorH * 0.6f, -0.14f), new Vector3(doorW / 2f - 0.3f, doorH * 0.5f, 0.04f), DarkOlive);
                for (int k = 0; k < 4; k++)
                    Box(leaf, "Leaf hazard", new Vector3(-doorW / 4f + (k + 0.5f) * doorW / 8f, 0.25f, -0.14f), new Vector3(doorW / 8f, 0.4f, 0.04f), (k + (s > 0 ? 1 : 0)) % 2 == 0 ? Hazard : Rubber);
                for (int k = 0; k < 3; k++)
                    Part(PrimitiveType.Sphere, leaf, "Rivet", new Vector3(-doorW / 4f + 0.2f + k * (doorW / 2f - 0.4f) / 2f, doorH - 0.15f, -0.14f), Vector3.one * 0.08f, DarkSteel);
                if (s < 0) m.leftDoor = leaf; else m.rightDoor = leaf;
            }
            Box(f, "Door rail", new Vector3(hx, 0.22f, fz - 0.55f), new Vector3(hwid, 0.05f, 0.15f), DarkSteel);

            // Apron with hazard edge and a gantry crane across it.
            float az = -hd + 0.6f;
            for (int k = 0; k < 10; k++)
                Box(f, "Apron hazard", new Vector3(x0 + 0.3f + k * (hwid - 0.6f) / 9f, 0.21f, -hd + 0.2f), new Vector3(0.35f, 0.02f, 0.25f), Hazard, new Vector3(0f, 40f, 0f));
            float gy = 4.4f;
            for (int s = -1; s <= 1; s += 2)
            {
                float gx = s < 0 ? x0 + 0.25f : x1 - 0.25f;
                Strut(f, "Gantry leg", new Vector3(gx, 0.2f, az - 0.35f), new Vector3(gx, gy, az), 0.22f, team * 0.85f);
                Strut(f, "Gantry leg", new Vector3(gx, 0.2f, az + 0.35f), new Vector3(gx, gy, az), 0.22f, team * 0.85f);
                Box(f, "Gantry foot", new Vector3(gx, 0.3f, az), new Vector3(0.4f, 0.2f, 1.0f), DarkSteel);
            }
            Box(f, "Gantry beam", new Vector3(hx, gy, az), new Vector3(hwid - 0.2f, 0.35f, 0.4f), Hazard * 0.9f);
            for (int k = 0; k < 10; k++)
                Box(f, "Beam stripe", new Vector3(x0 + 0.4f + k * (hwid - 0.8f) / 9f, gy, az - 0.21f), new Vector3(0.18f, 0.34f, 0.02f), Rubber, new Vector3(0f, 0f, 40f));
            Box(f, "Trolley", new Vector3(hx + 0.9f, gy - 0.3f, az), new Vector3(0.6f, 0.3f, 0.55f), DarkSteel);
            Strut(f, "Hoist cable", new Vector3(hx + 0.9f, gy - 0.45f, az), new Vector3(hx + 0.9f, 2.0f, az), 0.04f, Rubber);
            Box(f, "Hook block", new Vector3(hx + 0.9f, 1.9f, az), new Vector3(0.3f, 0.3f, 0.2f), Hazard);
            Box(f, "Slung turret", new Vector3(hx + 0.9f, 1.45f, az), new Vector3(0.9f, 0.4f, 0.8f), Olive * 0.9f);

            // Helipad: raised platform, ring, H, green corner lights; windsock and crates beside it.
            float pcx = hw - padW / 2f - 0.1f, pcz = hd - padW / 2f - 0.15f, ph = 0.55f;
            Box(f, "Helipad", new Vector3(pcx, ph / 2f + 0.1f, pcz), new Vector3(padW, ph, padW), DarkSteel);
            Box(f, "Pad top", new Vector3(pcx, ph + 0.11f, pcz), new Vector3(padW - 0.15f, 0.03f, padW - 0.15f), DarkConcrete * 0.9f);
            Cyl(f, "Pad ring", new Vector3(pcx, ph + 0.13f, pcz), padW * 0.82f, 0.02f, Hazard);
            Cyl(f, "Pad ring inner", new Vector3(pcx, ph + 0.14f, pcz), padW * 0.72f, 0.02f, DarkConcrete * 0.9f);
            float hs = padW * 0.22f;
            Box(f, "H", new Vector3(pcx - hs * 0.6f, ph + 0.16f, pcz), new Vector3(0.22f, 0.02f, hs * 2f), OffWhite);
            Box(f, "H", new Vector3(pcx + hs * 0.6f, ph + 0.16f, pcz), new Vector3(0.22f, 0.02f, hs * 2f), OffWhite);
            Box(f, "H", new Vector3(pcx, ph + 0.16f, pcz), new Vector3(hs * 1.2f, 0.02f, 0.22f), OffWhite);
            for (int i = 0; i < 4; i++)
            {
                float lx = pcx + (i % 2 == 0 ? -1f : 1f) * (padW / 2f - 0.15f), lz = pcz + (i < 2 ? -1f : 1f) * (padW / 2f - 0.15f);
                m.padLights[i] = GlowPart(PrimitiveType.Sphere, f, "Pad light", new Vector3(lx, ph + 0.18f, lz), Vector3.one * 0.16f, new Color(0.4f, 1f, 0.45f)).GetComponent<Renderer>();
            }
            Box(f, "Pad stripe", new Vector3(pcx, ph / 2f + 0.1f, pcz - padW / 2f - 0.01f), new Vector3(padW, 0.12f, 0.02f), team);
            for (int k = 0; k < 3; k++)
                Box(f, "Step", new Vector3(pcx - padW / 2f + 0.5f, 0.15f + k * 0.15f, pcz - padW / 2f - 0.2f - (2 - k) * 0.22f), new Vector3(0.7f, 0.1f, 0.25f), Steel);
            Vector3 ws = new Vector3(hw - 0.3f, 0f, pcz - padW / 2f - 0.6f);
            Cyl(f, "Windsock pole", ws + new Vector3(0f, 1.5f, 0f), 0.08f, 2.6f, Steel);
            Part(PrimitiveType.Cylinder, f, "Windsock", ws + new Vector3(-0.35f, 2.65f, 0.1f), new Vector3(0.25f, 0.4f, 0.25f), new Color(0.95f, 0.45f, 0.15f), new Vector3(0f, 20f, 80f));
            for (int k = 0; k < 4; k++)
                Box(f, "Ammo crate", new Vector3(x1 + 0.6f + (k % 2) * 0.6f, 0.4f + (k / 2) * 0.4f, -hd + 0.7f + (k % 2) * 0.1f), new Vector3(0.55f, 0.4f, 0.4f), k == 3 ? camo : Olive * 1.1f);
            for (int k = 0; k < 2; k++)
                Cyl(f, "Fuel drum", new Vector3(hw - 0.5f, 0.6f, -hd + 0.5f + k * 0.5f), 0.42f, 0.8f, k == 0 ? DarkOlive : Rust);

            m.LampPos = new Vector3(x1 - 0.3f, 0.2f + wallH + 0.35f, z0 - 0.1f);
            m.Pose();
            return m;
        }

        /// <summary>
        /// The Blender armor factory (Art/ArmorFactory.blend): the same olive hangar, gantry and helipad, in detail.
        /// The two blast-door leaves slide apart along X while training; the four pad lights blink.
        /// </summary>
        static ArmoredFactoryModel BuildImported(Transform f, float w, float d, Color team)
        {
            var m = new ArmoredFactoryModel();
            float k = Mathf.Min(w / 5f, d / 4f);   // modelled 5 x 4 units; scaled to the footprint
            var root = ImportedModel.Spawn("ArmorFactory", f, k, 180f);
            var a = ImportedModel.FindDeep(root, "AF_DoorL");
            var b = ImportedModel.FindDeep(root, "AF_DoorR");
            var groups = new System.Collections.Generic.List<Transform> { root };
            if (a != null && b != null)
            {
                var ga = ImportedModel.Regroup(a, f, "Blast door A");
                var gb = ImportedModel.Regroup(b, f, "Blast door B");
                // Whichever ends up on the left (smaller x) slides left.
                m.leftDoor = ga.localPosition.x < gb.localPosition.x ? ga : gb;
                m.rightDoor = m.leftDoor == ga ? gb : ga;
                groups.Add(ga);
                groups.Add(gb);
            }
            m.doorSlide = 0.55f * k;
            var keep = new string[4];
            for (int i = 0; i < 4; i++) keep[i] = "AF_PadLight" + (i + 1);
            ImportedModel.Finish("ArmorFactory", team, groups.ToArray(), keep);
            for (int i = 0; i < 4; i++)
            {
                var t = ImportedModel.FindDeep(root, keep[i]);
                m.padLights[i] = t != null ? t.GetComponent<Renderer>() : null;
            }
            m.LampPos = new Vector3(-2.3f, 1.3f, -1.8f) * k;
            if (m.leftDoor != null) m.Pose();
            return m;
        }

        /// <summary>busy: training something; the blast doors slide open. Pad lights pulse.</summary>
        public void Tick(float dt, bool busy)
        {
            time += dt;
            float target = busy ? 1f : 0f;
            if (open != target) { open = Mathf.MoveTowards(open, target, dt / 1.5f); Pose(); }
            bool on = (time % 1.2f) < 0.8f;
            for (int i = 0; i < 4; i++) if (padLights[i] != null && padLights[i].enabled != on) padLights[i].enabled = on;
        }

        public void SetOpen(float t) { open = Mathf.Clamp01(t); Pose(); }

        void Pose()
        {
            if (leftDoor == null) return;
            float s = Mathf.SmoothStep(0f, 1f, open) * doorSlide;
            var p = leftDoor.localPosition; leftDoor.localPosition = new Vector3(BaseX(leftDoor, -1) - s, p.y, p.z);
            p = rightDoor.localPosition; rightDoor.localPosition = new Vector3(BaseX(rightDoor, 1) + s, p.y, p.z);
        }

        float leftBase = float.NaN, rightBase = float.NaN;
        float BaseX(Transform leaf, int side)
        {
            if (side < 0) { if (float.IsNaN(leftBase)) leftBase = leaf.localPosition.x; return leftBase; }
            if (float.IsNaN(rightBase)) rightBase = leaf.localPosition.x;
            return rightBase;
        }
    }
}

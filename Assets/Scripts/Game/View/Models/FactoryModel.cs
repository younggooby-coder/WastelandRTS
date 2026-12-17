using UnityEngine;
using static Wasteland.ModelKit;

namespace Wasteland
{
    /// <summary>
    /// Factory (sized from the footprint): a grimy roadside garage. A corrugated shed with a pitched rusty roof and
    /// two roll-up bays: the left bay has a car lift with a half-built gun truck on it and a ramp out front, and
    /// its door rolls up while the factory is training. A lit sign with a wrench sits over the doors; the yard has
    /// tyre stacks, oil drums, an engine hoist and a workbench.
    /// </summary>
    public class FactoryModel
    {
        public Vector3 LampPos;
        Transform door;
        Transform[] doors;   // the Blender model's roll-up doors (all three open while training)
        float doorTop, doorHeight, open;

        public static FactoryModel Build(Transform f, float w, float d, Color team)
        {
            if (ImportedModel.Available("Factory")) return BuildImported(f, w, d, team);
            if (d < 2.99f)
            {
                // Laid out for 3 tiles of depth: build it at that depth and squash it to fit the footprint.
                var squash = Group(f, "Squash", Vector3.zero);
                squash.localScale = new Vector3(1f, 1f, d / 3f);
                var sm = Build(squash, w, 3f, team);
                sm.LampPos = Vector3.Scale(sm.LampPos, squash.localScale);
                return sm;
            }
            var m = new FactoryModel();
            float hw = w / 2f, hd = d / 2f;
            Color tin = new Color(0.5f, 0.48f, 0.43f), tinDark = new Color(0.4f, 0.38f, 0.34f);
            Color roofRust = new Color(0.48f, 0.3f, 0.18f);

            Box(f, "Slab", new Vector3(0f, 0.1f, 0f), new Vector3(w, 0.2f, d), DarkConcrete);
            Cyl(f, "Oil stain", new Vector3(-hw + 1.6f, 0.205f, -hd + 0.7f), 1.6f, 0.01f, Oil);
            Cyl(f, "Oil stain", new Vector3(hw - 1.2f, 0.205f, 0.2f), 1.1f, 0.01f, Oil);

            // Shed footprint: most of the width, leaving a yard on the right; set back for a front apron.
            float x0 = -hw + 0.1f, x1 = hw - 1.9f, z0 = -hd + 1.3f, z1 = hd - 0.1f;
            float sx = (x0 + x1) / 2f, sz = (z0 + z1) / 2f, sw = x1 - x0, sd = z1 - z0;
            float wallH = 2.8f, floorY = 0.2f;
            Box(f, "Shed floor", new Vector3(sx, floorY + 0.05f, sz), new Vector3(sw, 0.1f, sd), Oil * 2f);
            Box(f, "Back wall", new Vector3(sx, floorY + wallH / 2f, z1 - 0.08f), new Vector3(sw, wallH, 0.16f), tin);
            Box(f, "Side wall", new Vector3(x0 + 0.08f, floorY + wallH / 2f, sz), new Vector3(0.16f, wallH, sd), tinDark);
            Box(f, "Side wall", new Vector3(x1 - 0.08f, floorY + wallH / 2f, sz), new Vector3(0.16f, wallH, sd), tinDark);
            for (int i = 0; i < 6; i++)
                Box(f, "Corrugation", new Vector3(x1 + 0.01f, floorY + wallH / 2f, z0 + 0.4f + i * (sd - 0.8f) / 5f), new Vector3(0.02f, wallH - 0.1f, 0.06f), tin * 0.8f);

            // Front: two bays with roll-up doors.
            float bayW = Mathf.Min(2.3f, (sw - 1.2f) / 2f), doorH = 2.2f;
            float bay1 = x0 + 0.3f + bayW / 2f, bay2 = x1 - 0.3f - bayW / 2f;
            float fz = z0 + 0.08f;
            Box(f, "Front pillar", new Vector3(x0 + 0.15f, floorY + wallH / 2f, fz), new Vector3(0.3f, wallH, 0.16f), tin);
            Box(f, "Front pillar", new Vector3(x1 - 0.15f, floorY + wallH / 2f, fz), new Vector3(0.3f, wallH, 0.16f), tin);
            float midL = bay1 + bayW / 2f, midR = bay2 - bayW / 2f;
            Box(f, "Front pillar", new Vector3((midL + midR) / 2f, floorY + wallH / 2f, fz), new Vector3(midR - midL, wallH, 0.16f), tin);
            Box(f, "Lintel", new Vector3(sx, floorY + doorH + (wallH - doorH) / 2f, fz), new Vector3(sw, wallH - doorH, 0.16f), tin * 0.92f);
            Box(f, "Lintel stripe", new Vector3(sx, floorY + doorH + 0.12f, fz - 0.09f), new Vector3(sw, 0.12f, 0.02f), team);
            foreach (float bx in new[] { bay1, bay2 })
            {
                Cyl(f, "Door drum", new Vector3(bx, floorY + doorH + 0.18f, fz - 0.18f), 0.3f, bayW, DarkSteel, new Vector3(0f, 0f, 90f));
                for (int s = -1; s <= 1; s += 2)
                    for (int k = 0; k < 4; k++)
                        Box(f, "Hazard post", new Vector3(bx + s * (bayW / 2f + 0.05f), floorY + 0.28f + k * 0.55f, fz - 0.1f), new Vector3(0.1f, 0.55f, 0.04f), k % 2 == 0 ? Hazard : DarkSteel);
            }
            // Right bay: closed slatted door.
            Box(f, "Door", new Vector3(bay2, floorY + doorH / 2f, fz - 0.02f), new Vector3(bayW, doorH, 0.06f), Steel);
            for (int k = 0; k < 7; k++)
                Box(f, "Slat", new Vector3(bay2, floorY + 0.2f + k * 0.3f, fz - 0.06f), new Vector3(bayW, 0.04f, 0.02f), DarkSteel);
            Box(f, "Graffiti", new Vector3(bay2 - 0.3f, floorY + 0.8f, fz - 0.07f), new Vector3(0.7f, 0.35f, 0.01f), team * 0.8f, new Vector3(0f, 0f, 8f));
            // Left bay: roll-up door that opens while training (scaled from its top), lift and vehicle behind it.
            m.doorTop = floorY + doorH;
            m.doorHeight = doorH;
            m.door = Group(f, "Roll door", new Vector3(bay1, m.doorTop, fz - 0.02f));
            Box(m.door, "Door", new Vector3(0f, -0.5f, 0f), new Vector3(bayW, 1f, 0.06f), Steel * 0.95f);
            for (int k = 0; k < 6; k++)
                Box(m.door, "Slat", new Vector3(0f, -0.08f - k * 0.16f, -0.04f), new Vector3(bayW, 0.025f, 0.02f), DarkSteel);
            // Car lift with a half-built gun truck.
            float lz = z0 + 1.4f;
            for (int s = -1; s <= 1; s += 2)
            {
                Box(f, "Lift post", new Vector3(bay1 + s * (bayW / 2f - 0.15f), floorY + 1.15f, lz), new Vector3(0.18f, 2.1f, 0.22f), team * 0.75f);
                Box(f, "Lift arm", new Vector3(bay1 + s * (bayW / 2f - 0.45f), floorY + 1.0f, lz), new Vector3(0.6f, 0.08f, 0.14f), DarkSteel);
            }
            Box(f, "Truck chassis", new Vector3(bay1, floorY + 1.15f, lz), new Vector3(0.9f, 0.22f, 1.9f), DarkSteel);
            Box(f, "Truck cab", new Vector3(bay1, floorY + 1.55f, lz - 0.55f), new Vector3(0.85f, 0.55f, 0.6f), Rust);
            for (int s = -1; s <= 1; s += 2)
                Cyl(f, "Truck wheel", new Vector3(bay1 + s * 0.48f, floorY + 1.1f, lz + 0.6f), 0.5f, 0.16f, Rubber, new Vector3(0f, 0f, 90f));
            Box(f, "Work light", new Vector3(bay1, floorY + doorH - 0.1f, lz), new Vector3(0.6f, 0.05f, 0.15f), DarkSteel);
            GlowPart(PrimitiveType.Cube, f, "Work light glow", new Vector3(bay1, floorY + doorH - 0.13f, lz), new Vector3(0.5f, 0.02f, 0.1f), Lamp);
            // Ramp out of the left bay.
            Box(f, "Ramp", new Vector3(bay1, 0.16f, z0 - 0.55f), new Vector3(bayW - 0.1f, 0.08f, 1.15f), Steel * 0.8f, new Vector3(-5f, 0f, 0f));
            for (int k = 0; k < 4; k++)
                Box(f, "Ramp stripe", new Vector3(bay1 - bayW / 2f + 0.35f + k * (bayW - 0.7f) / 3f, 0.215f, z0 - 0.55f), new Vector3(0.14f, 0.02f, 1.1f), Hazard, new Vector3(-5f, 25f, 0f));

            // Pitched roof, rusty, with patches, skylights, vents and a team stripe on the ridge.
            float pitch = 12f, half = sd / 2f + 0.15f;
            float rise = Mathf.Tan(pitch * Mathf.Deg2Rad) * half;
            float ry = floorY + wallH + rise / 2f;
            Box(f, "Roof", new Vector3(sx, ry, sz - half / 2f), new Vector3(sw + 0.3f, 0.08f, half / Mathf.Cos(pitch * Mathf.Deg2Rad)), roofRust, new Vector3(-pitch, 0f, 0f));
            Box(f, "Roof", new Vector3(sx, ry, sz + half / 2f), new Vector3(sw + 0.3f, 0.08f, half / Mathf.Cos(pitch * Mathf.Deg2Rad)), roofRust * 0.9f, new Vector3(pitch, 0f, 0f));
            // Gable ends: stepped fill under the roof slopes.
            for (int s = -1; s <= 1; s += 2)
                for (int k = 0; k < 4; k++)
                {
                    // Each step stays under the roof slope at its top edge.
                    float depth = 2f * half * (1f - (k + 1) / 4f) - 0.05f;
                    if (depth <= 0.05f) continue;
                    Box(f, "Gable", new Vector3(s > 0 ? x1 - 0.08f : x0 + 0.08f, floorY + wallH + rise * (k + 0.5f) / 4f, sz), new Vector3(0.14f, rise / 4f, depth), tinDark * 0.95f);
                }
            Box(f, "Ridge stripe", new Vector3(sx, floorY + wallH + rise + 0.05f, sz), new Vector3(sw + 0.3f, 0.06f, 0.35f), team);
            Box(f, "Roof patch", new Vector3(sx - 1.2f, ry + 0.08f, sz - half * 0.5f), new Vector3(1.0f, 0.04f, 0.8f), Steel * 0.85f, new Vector3(-pitch, 10f, 0f));
            Box(f, "Roof patch", new Vector3(sx + 1.4f, ry + 0.06f, sz + half * 0.45f), new Vector3(0.8f, 0.04f, 0.7f), Rust * 1.15f, new Vector3(pitch, -6f, 0f));
            for (int k = 0; k < 2; k++)
                Box(f, "Skylight", new Vector3(sx - 1.5f + k * 2.4f, ry + 0.06f, sz + half * 0.5f), new Vector3(0.8f, 0.04f, 0.9f), Glass, new Vector3(pitch, 0f, 0f));
            Cyl(f, "Vent", new Vector3(x1 - 0.7f, floorY + wallH + rise + 0.4f, sz + 0.6f), 0.3f, 1.0f, DarkSteel);
            Cyl(f, "Vent cap", new Vector3(x1 - 0.7f, floorY + wallH + rise + 0.95f, sz + 0.6f), 0.45f, 0.08f, DarkSteel);
            Cyl(f, "Exhaust", new Vector3(x0 + 0.8f, floorY + wallH + 0.9f, z1 - 0.5f), 0.22f, 2.2f, Rust);

            // Sign over the doors: team-colour board with a white wrench and a row of bulbs.
            var sign = Group(f, "Sign", new Vector3(sx, floorY + wallH + 0.55f, z0 + 0.05f));
            sign.localRotation = Quaternion.Euler(-8f, 0f, 0f);
            for (int s = -1; s <= 1; s += 2)
                Box(sign, "Sign post", new Vector3(s * 1.2f, -0.3f, 0.12f), new Vector3(0.08f, 0.9f, 0.08f), DarkSteel);
            Box(sign, "Sign board", new Vector3(0f, 0.15f, 0f), new Vector3(2.8f, 0.85f, 0.08f), team * 0.85f);
            Box(sign, "Sign frame", new Vector3(0f, 0.6f, 0f), new Vector3(2.9f, 0.06f, 0.1f), DarkSteel);
            // White wrench at an angle: handle, open-end C-shaped jaw on one end, closed ring on the other.
            var wrench = Group(sign, "Wrench", new Vector3(0f, 0.15f, -0.055f));
            wrench.localRotation = Quaternion.Euler(0f, 0f, 30f);
            wrench.localScale = Vector3.one * 0.8f;
            Box(wrench, "Handle", Vector3.zero, new Vector3(0.95f, 0.11f, 0.02f), OffWhite);
            for (int k = 0; k < 7; k++)
            {
                // C-shaped jaw: ring segments around +X end, leaving the gap (the jaw's mouth) facing outward.
                float ang = (60f + k * 40f) * Mathf.Deg2Rad;
                Vector3 c = new Vector3(0.6f, 0f, 0f) + new Vector3(Mathf.Cos(ang), Mathf.Sin(ang), 0f) * 0.17f;
                Box(wrench, "Jaw", c, new Vector3(0.14f, 0.08f, 0.02f), OffWhite, new Vector3(0f, 0f, ang * Mathf.Rad2Deg + 90f));
            }
            for (int k = 0; k < 8; k++)
            {
                float ang = k * 45f * Mathf.Deg2Rad;
                Vector3 c = new Vector3(-0.55f, 0f, 0f) + new Vector3(Mathf.Cos(ang), Mathf.Sin(ang), 0f) * 0.11f;
                Box(wrench, "Ring", c, new Vector3(0.1f, 0.06f, 0.02f), OffWhite, new Vector3(0f, 0f, ang * Mathf.Rad2Deg + 90f));
            }
            for (int k = 0; k < 7; k++)
                GlowPart(PrimitiveType.Sphere, sign, "Bulb", new Vector3(-1.2f + k * 0.4f, -0.32f, -0.06f), Vector3.one * 0.1f, new Color(1f, 0.78f, 0.35f));

            // Yard: tyre stacks, drums, engine hoist, workbench.
            float yx = (x1 + hw) / 2f;
            for (int s = 0; s < 2; s++)
            {
                Vector3 tp = new Vector3(yx + (s == 0 ? -0.25f : 0.4f), 0f, hd - 0.6f - s * 0.75f);
                for (int k = 0; k < 4 - s; k++)
                {
                    Cyl(f, "Tyre", tp + new Vector3(k % 2 * 0.04f, 0.32f + k * 0.24f, 0f), 0.7f, 0.22f, Rubber);
                    Cyl(f, "Rim", tp + new Vector3(k % 2 * 0.04f, 0.32f + k * 0.24f, 0f), 0.34f, 0.23f, Steel * 0.7f);
                }
            }
            Cyl(f, "Leaning tyre", new Vector3(x1 + 0.25f, 0.55f, hd - 2.0f), 0.7f, 0.22f, Rubber, new Vector3(0f, 0f, 70f));
            Color[] drums = { Rust, Hazard * 0.85f, new Color(0.3f, 0.38f, 0.42f), Rust * 1.1f };
            for (int k = 0; k < 4; k++)
                Cyl(f, "Drum", new Vector3(yx - 0.3f + (k % 2) * 0.5f, 0.6f, -0.1f + (k / 2) * 0.5f), 0.42f, 0.8f, drums[k]);
            // Engine hoist: A-frame, boom, chain and a hanging engine block.
            Vector3 hp = new Vector3(yx, 0f, -hd + 0.75f);
            Strut(f, "Hoist leg", hp + new Vector3(0.45f, 0.2f, 0.3f), hp + new Vector3(0.45f, 1.9f, 0f), 0.08f, team * 0.8f);
            Strut(f, "Hoist leg", hp + new Vector3(0.45f, 0.2f, -0.3f), hp + new Vector3(0.45f, 1.9f, 0f), 0.08f, team * 0.8f);
            Strut(f, "Hoist boom", hp + new Vector3(0.45f, 1.9f, 0f), hp + new Vector3(-0.45f, 1.7f, 0f), 0.08f, team * 0.8f);
            Strut(f, "Chain", hp + new Vector3(-0.45f, 1.7f, 0f), hp + new Vector3(-0.45f, 1.05f, 0f), 0.03f, DarkSteel);
            Box(f, "Engine", hp + new Vector3(-0.45f, 0.82f, 0f), new Vector3(0.45f, 0.4f, 0.55f), DarkSteel * 1.4f);
            // Workbench against the shed's side wall.
            Vector3 wb = new Vector3(x1 + 0.3f, 0f, sz - 0.2f);
            Box(f, "Bench top", wb + new Vector3(0f, 0.95f, 0f), new Vector3(0.5f, 0.07f, 1.4f), Wood * 0.8f);
            for (int s = -1; s <= 1; s += 2)
                Box(f, "Bench leg", wb + new Vector3(0f, 0.58f, s * 0.6f), new Vector3(0.45f, 0.7f, 0.06f), DarkSteel);
            Box(f, "Toolbox", wb + new Vector3(0f, 1.1f, 0.35f), new Vector3(0.3f, 0.22f, 0.45f), new Color(0.7f, 0.18f, 0.14f));
            Box(f, "Vice", wb + new Vector3(0f, 1.05f, -0.4f), new Vector3(0.18f, 0.15f, 0.22f), Steel * 0.8f);

            m.LampPos = new Vector3(x1 - 0.2f, floorY + wallH + 0.25f, z0 - 0.1f);
            m.Pose();
            return m;
        }

        /// <summary>
        /// The Blender factory (Art/Garage.blend): a vehicle depot with three roll-up bays, a flat centre section with
        /// roof clutter and lattice masts. Doors are regrouped at their top hinge so they roll up by scaling.
        /// </summary>
        static FactoryModel BuildImported(Transform f, float w, float d, Color team)
        {
            var m = new FactoryModel();
            float k = Mathf.Min(w / 4f, d / 2f);   // modelled 4 x 2 units; scaled to the footprint
            var root = ImportedModel.Spawn("Factory", f, k, 180f);
            var groups = new System.Collections.Generic.List<Transform> { root };
            var list = new System.Collections.Generic.List<Transform>();
            foreach (var n in new[] { "Door", "Door.001", "Door.002" })
            {
                var t = ImportedModel.FindDeep(root, n);
                if (t == null) continue;
                var g = ImportedModel.Regroup(t, f, "Roll door " + list.Count);
                list.Add(g);
                groups.Add(g);
            }
            m.doors = list.ToArray();
            ImportedModel.Finish("Factory", team, groups.ToArray());
            m.LampPos = new Vector3(1.7f, 1.2f, -0.5f) * k;   // on the side office's roof
            m.Pose();
            return m;
        }

        /// <summary>busy: the factory is training something; the left bay's door rolls up.</summary>
        public void Tick(float dt, bool busy)
        {
            float target = busy ? 1f : 0f;
            if (open == target) return;
            open = Mathf.MoveTowards(open, target, dt / 1.2f);
            Pose();
        }

        /// <summary>For preview pictures: 0 = shut, 1 = rolled up.</summary>
        public void SetOpen(float t) { open = Mathf.Clamp01(t); Pose(); }

        void Pose()
        {
            if (doors != null)
            {
                float k = 1f - 0.85f * Mathf.SmoothStep(0f, 1f, open);
                foreach (var d in doors) d.localScale = new Vector3(1f, k, 1f);
                return;
            }
            float h = doorHeight * (1f - 0.85f * Mathf.SmoothStep(0f, 1f, open));
            door.localScale = new Vector3(1f, h, 1f);
        }
    }
}

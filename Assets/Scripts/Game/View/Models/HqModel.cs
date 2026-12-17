using UnityEngine;
using static Wasteland.ModelKit;

namespace Wasteland
{
    /// <summary>
    /// Command HQ (4x4): an armoured bunker with a hangar door and unloading apron at the front, a watchtower
    /// with a slowly turning radar dish, a radio mast with a blinking tip, floodlights, sandbags and team banners.
    /// </summary>
    public class HqModel
    {
        public Transform Radar;
        public Renderer MastTip;
        public Vector3 LampPos;
        float blink;

        public static HqModel Build(Transform f, float w, float d, Color team)
        {
            if (ImportedModel.Available("CommandHQ")) return BuildImported(f, w, d, team);
            var m = new HqModel();
            float hw = w / 2f, hd = d / 2f;

            // Foundation and apron.
            Box(f, "Foundation", new Vector3(0f, 0.15f, 0f), new Vector3(w, 0.3f, d), DarkConcrete);
            Box(f, "Apron", new Vector3(0f, 0.31f, -hd + 0.8f), new Vector3(3.4f, 0.03f, 1.5f), Oil);
            for (int i = 0; i < 4; i++)
                Box(f, "Chevron", new Vector3(-1.2f + i * 0.8f, 0.335f, -hd + 0.8f), new Vector3(0.18f, 0.02f, 1.3f), Hazard, new Vector3(0f, 35f, 0f));

            // Main bunker block, set back so the apron is in front.
            float bz = 0.55f, bd = d - 1.9f, bw = w - 0.8f, bh = 2.8f;
            float front = bz - bd / 2f;
            Box(f, "Bunker", new Vector3(0f, 0.3f + bh / 2f, bz), new Vector3(bw, bh, bd), Steel);
            float roof = 0.3f + bh;
            // Parapet around the roof.
            Box(f, "Parapet", new Vector3(0f, roof + 0.15f, front + 0.12f), new Vector3(bw, 0.3f, 0.25f), DarkSteel);
            Box(f, "Parapet", new Vector3(0f, roof + 0.15f, bz + bd / 2f - 0.12f), new Vector3(bw, 0.3f, 0.25f), DarkSteel);
            Box(f, "Parapet", new Vector3(-bw / 2f + 0.12f, roof + 0.15f, bz), new Vector3(0.25f, 0.3f, bd), DarkSteel);
            Box(f, "Parapet", new Vector3(bw / 2f - 0.12f, roof + 0.15f, bz), new Vector3(0.25f, 0.3f, bd), DarkSteel);
            // Big team marking on the roof (reads from the RTS camera): a ringed star-burst emblem and an edge stripe.
            Vector3 em = new Vector3(-0.7f, roof + 0.02f, bz - 0.5f);
            Cyl(f, "Emblem ring", em, 2.6f, 0.04f, team);
            Cyl(f, "Emblem field", em + new Vector3(0f, 0.005f, 0f), 2.1f, 0.04f, DarkSteel);
            for (int i = 0; i < 4; i++)
                Box(f, "Emblem ray", em + new Vector3(0f, 0.01f, 0f), new Vector3(1.9f, 0.04f, 0.28f), team, new Vector3(0f, i * 45f, 0f));
            Box(f, "Roof stripe", new Vector3(0f, roof + 0.02f, front + 0.45f), new Vector3(bw - 0.6f, 0.04f, 0.3f), team * 0.85f);

            // Sloped armour plates either side of the door.
            for (int s = -1; s <= 1; s += 2)
                Box(f, "Armour", new Vector3(s * (bw / 2f - 0.85f), 1.0f, front - 0.25f), new Vector3(1.7f, 1.6f, 0.4f), DarkSteel, new Vector3(-22f, 0f, 0f));

            // Hangar door with slats, hazard posts and a team lintel.
            Box(f, "Hangar door", new Vector3(0f, 1.35f, front - 0.03f), new Vector3(3.2f, 2.1f, 0.1f), DarkSteel);
            for (int i = 0; i < 6; i++)
                Box(f, "Slat", new Vector3(0f, 0.45f + i * 0.34f, front - 0.09f), new Vector3(3.2f, 0.06f, 0.04f), Steel * 0.8f);
            for (int s = -1; s <= 1; s += 2)
                for (int i = 0; i < 4; i++)
                    Box(f, "Door post", new Vector3(s * 1.75f, 0.6f + i * 0.6f, front - 0.1f), new Vector3(0.3f, 0.6f, 0.25f), i % 2 == 0 ? Hazard : DarkSteel);
            Box(f, "Lintel", new Vector3(0f, 2.75f, front - 0.12f), new Vector3(3.9f, 0.35f, 0.3f), team);

            // Hanging banners on the facade.
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * (bw / 2f - 0.75f);
                Box(f, "Banner rod", new Vector3(x, roof - 0.12f, front - 0.08f), new Vector3(1.05f, 0.07f, 0.07f), DarkSteel);
                Box(f, "Banner", new Vector3(x, roof - 0.7f, front - 0.06f), new Vector3(0.9f, 1.1f, 0.04f), team);
                Box(f, "Banner mark", new Vector3(x - 0.12f, roof - 0.75f, front - 0.09f), new Vector3(0.1f, 0.42f, 0.02f), OffWhite, new Vector3(0f, 0f, 35f));
                Box(f, "Banner mark", new Vector3(x + 0.12f, roof - 0.75f, front - 0.09f), new Vector3(0.1f, 0.42f, 0.02f), OffWhite, new Vector3(0f, 0f, -35f));
                Box(f, "Banner hem", new Vector3(x, roof - 1.22f, front - 0.07f), new Vector3(0.9f, 0.08f, 0.04f), DarkSteel);
            }

            // Fuel tank on the roof, back-left.
            Cyl(f, "Roof tank", new Vector3(-1.9f, roof + 0.7f, bz + bd / 2f - 1.2f), 1.7f, 1.4f, DarkSteel);
            Cyl(f, "Tank band", new Vector3(-1.9f, roof + 0.9f, bz + bd / 2f - 1.2f), 1.75f, 0.15f, team * 0.8f);
            Cyl(f, "Vent", new Vector3(-0.6f, roof + 0.5f, bz + 0.6f), 0.3f, 1.0f, Steel * 0.8f);
            Box(f, "Vent cap", new Vector3(-0.6f, roof + 1.05f, bz + 0.6f), new Vector3(0.45f, 0.1f, 0.45f), DarkSteel);

            // Watchtower, back-right: the tallest thing in the base.
            Vector3 tp = new Vector3(hw - 1.6f, 0f, hd - 1.6f);
            Box(f, "Tower", new Vector3(tp.x, 3.3f, tp.z), new Vector3(1.9f, 6.0f, 1.9f), Concrete);
            for (int i = 0; i < 9; i++)
                Box(f, "Rung", new Vector3(tp.x - 0.98f, 0.9f + i * 0.55f, tp.z - 0.4f), new Vector3(0.06f, 0.05f, 0.5f), DarkSteel);
            Box(f, "Tower band", new Vector3(tp.x, 4.8f, tp.z), new Vector3(1.95f, 0.25f, 1.95f), team);
            Box(f, "Cab", new Vector3(tp.x, 6.85f, tp.z), new Vector3(2.6f, 1.2f, 2.6f), DarkSteel);
            Box(f, "Windows", new Vector3(tp.x, 6.95f, tp.z), new Vector3(2.66f, 0.45f, 2.66f), Glass);
            Box(f, "Cab band", new Vector3(tp.x, 6.3f, tp.z), new Vector3(2.7f, 0.15f, 2.7f), team);
            Box(f, "Cab roof", new Vector3(tp.x, 7.52f, tp.z), new Vector3(2.9f, 0.15f, 2.9f), Steel);
            Cyl(f, "Radar mast", new Vector3(tp.x, 8.0f, tp.z), 0.22f, 0.9f, DarkSteel);
            m.Radar = Group(f, "Radar", new Vector3(tp.x, 8.45f, tp.z));
            var dishArm = Group(m.Radar, "Dish", new Vector3(0f, 0.35f, 0f));
            dishArm.localRotation = Quaternion.Euler(-65f, 0f, 0f);
            Cyl(dishArm, "Dish", Vector3.zero, 2.0f, 0.08f, Steel * 1.15f);
            Cyl(dishArm, "Dish rim", new Vector3(0f, -0.02f, 0f), 2.1f, 0.04f, team);
            Cyl(dishArm, "Feed", new Vector3(0f, 0.4f, 0f), 0.1f, 0.8f, DarkSteel);
            Box(dishArm, "Feed horn", new Vector3(0f, 0.82f, 0f), new Vector3(0.2f, 0.15f, 0.2f), DarkSteel);
            Box(m.Radar, "Counterweight", new Vector3(0f, 0.1f, 0.45f), new Vector3(0.4f, 0.3f, 0.3f), DarkSteel);

            // Radio mast, back-left corner, with a blinking tip.
            Vector3 mp = new Vector3(-hw + 0.55f, 0f, hd - 0.55f);
            Cyl(f, "Mast", new Vector3(mp.x, 4.6f, mp.z), 0.14f, 8.6f, DarkSteel);
            for (int i = 0; i < 3; i++)
                Box(f, "Mast spar", new Vector3(mp.x, 4.0f + i * 1.6f, mp.z), new Vector3(0.7f - i * 0.15f, 0.06f, 0.06f), Steel);
            m.MastTip = Part(PrimitiveType.Sphere, f, "Mast tip", new Vector3(mp.x, 9.0f, mp.z), Vector3.one * 0.3f, new Color(0.95f, 0.2f, 0.15f)).GetComponent<Renderer>();

            // Floodlights on the front corners, aimed at the apron.
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 p = new Vector3(s * (hw - 0.3f), 0f, -hd + 0.3f);
                Cyl(f, "Flood pole", new Vector3(p.x, 2.0f, p.z), 0.14f, 3.6f, DarkSteel);
                var head = Group(f, "Floodlight", new Vector3(p.x, 3.8f, p.z));
                head.localRotation = Quaternion.Euler(35f, s > 0 ? -45f : 45f, 0f);
                Box(head, "Housing", Vector3.zero, new Vector3(0.7f, 0.4f, 0.3f), DarkSteel);
                Box(head, "Lens", new Vector3(0f, 0f, 0.16f), new Vector3(0.6f, 0.3f, 0.03f), Lamp);
            }

            // Sandbag walls in front of the bunker, either side of the apron.
            for (int s = -1; s <= 1; s += 2)
            {
                for (int layer = 0; layer < 2; layer++)
                {
                    for (int i = 0; i < 3; i++)
                        Part(PrimitiveType.Sphere, f, "Sandbag", new Vector3(s * (1.95f + i * 0.5f + layer * 0.25f), 0.42f + layer * 0.2f, -hd + 0.55f),
                            new Vector3(0.52f, 0.26f, 0.34f), layer == 0 ? Sand : Sand * 0.9f);
                    for (int i = 0; i < 2; i++)
                        Part(PrimitiveType.Sphere, f, "Sandbag", new Vector3(s * 1.75f, 0.42f + layer * 0.2f, -hd + 0.95f + i * 0.45f + layer * 0.2f),
                            new Vector3(0.34f, 0.26f, 0.5f), layer == 0 ? Sand * 0.95f : Sand * 0.88f);
                }
            }

            // Crates by the door.
            Box(f, "Crate", new Vector3(-bw / 2f + 0.5f, 0.6f, front - 0.9f), new Vector3(0.6f, 0.6f, 0.6f), Wood, new Vector3(0f, 12f, 0f));
            Box(f, "Crate", new Vector3(-bw / 2f + 0.55f, 1.1f, front - 0.9f), new Vector3(0.45f, 0.4f, 0.45f), Wood * 0.85f, new Vector3(0f, -8f, 0f));

            m.LampPos = new Vector3(bw / 2f - 0.5f, roof + 0.5f, front + 0.4f);
            return m;
        }

        /// <summary>
        /// The Blender HQ (Art/CommandHQ.blend): a sealed vault bunker on a plinth with round vault doors, an airlock
        /// unloading bay and decontamination arch, and a control tower whose radar dish ("Radar") turns.
        /// </summary>
        static HqModel BuildImported(Transform f, float w, float d, Color team)
        {
            var m = new HqModel();
            float k = Mathf.Min(w, d) / 4f;   // modelled 4 x 4 units; scaled to the footprint
            var root = ImportedModel.Spawn("CommandHQ", f, k, 180f);
            var radar = ImportedModel.FindDeep(root, "Radar");
            if (radar != null) m.Radar = ImportedModel.Regroup(radar, f, "Radar");
            ImportedModel.Finish("CommandHQ", team, m.Radar != null ? new[] { root, m.Radar } : new[] { root }, "MastTip");
            var tip = ImportedModel.FindDeep(root, "MastTip");
            if (tip != null) m.MastTip = tip.GetComponent<Renderer>();
            m.LampPos = new Vector3(1.55f, 1.0f, -1.55f) * k;   // front-right corner of the plinth
            return m;
        }

        public void Tick(float dt)
        {
            if (Radar != null) Radar.Rotate(0f, 30f * dt, 0f, Space.Self);
            if (MastTip != null)
            {
                blink += dt;
                bool on = (blink % 1.4f) < 0.25f;
                if (MastTip.enabled != on) MastTip.enabled = on;
            }
        }
    }
}

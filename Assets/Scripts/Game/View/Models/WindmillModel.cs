using UnityEngine;
using static Wasteland.ModelKit;

namespace Wasteland
{
    /// <summary>
    /// Windmill (sized from the footprint): a scavenged steel lattice tower with welded patch plates and guy wires,
    /// a generator nacelle with a three-blade rotor and team-colour tail vane, a blinking warning light, and a cable
    /// running down the tower to a battery/transformer shack at the base. The rotor spins with gentle gusts.
    /// </summary>
    public class WindmillModel
    {
        public Vector3 LampPos;
        Transform rotor;
        Renderer warning;
        float time;

        public static WindmillModel Build(Transform f, float w, float d, Color team)
        {
            if (ImportedModel.Available("Windmill")) return BuildImported(f, w, d, team);
            var m = new WindmillModel();
            float hw = w / 2f, hd = d / 2f;
            Color rust = Rust, patch = new Color(0.5f, 0.33f, 0.2f);

            Box(f, "Footing", new Vector3(0f, 0.08f, 0f), new Vector3(w, 0.16f, d), DarkConcrete);

            // Lattice tower, set toward the back-right so the shack fits in front.
            Vector3 c = new Vector3(hw * 0.22f, 0f, hd * 0.22f);
            float baseHalf = Mathf.Min(hw, hd) * 0.48f, topHalf = 0.24f, topY = 6.0f;
            var foot = new Vector3[4];
            var head = new Vector3[4];
            int[] sx = { -1, 1, 1, -1 }, sz = { -1, -1, 1, 1 };
            for (int i = 0; i < 4; i++)
            {
                foot[i] = c + new Vector3(sx[i] * baseHalf, 0.16f, sz[i] * baseHalf);
                head[i] = c + new Vector3(sx[i] * topHalf, topY, sz[i] * topHalf);
                Box(f, "Leg foot", foot[i] + new Vector3(0f, 0.12f, 0f), new Vector3(0.32f, 0.24f, 0.32f), DarkConcrete);
                Strut(f, "Leg", foot[i], head[i], 0.13f, Steel);
            }
            float[] levels = { 0.35f, 2.2f, 4.1f, topY - 0.05f };
            for (int l = 0; l < levels.Length; l++)
            {
                float t = (levels[l] - 0.16f) / (topY - 0.16f);
                for (int i = 0; i < 4; i++)
                {
                    Vector3 a = Vector3.Lerp(foot[i], head[i], t), b = Vector3.Lerp(foot[(i + 1) % 4], head[(i + 1) % 4], t);
                    Strut(f, "Ring", a, b, 0.07f, DarkSteel);
                    if (l < levels.Length - 1)
                    {
                        float t2 = (levels[l + 1] - 0.16f) / (topY - 0.16f);
                        Vector3 a2 = Vector3.Lerp(foot[i], head[i], t2), b2 = Vector3.Lerp(foot[(i + 1) % 4], head[(i + 1) % 4], t2);
                        if ((l + i) % 2 == 0) Strut(f, "Brace", a, b2, 0.05f, DarkSteel);
                        else Strut(f, "Brace", b, a2, 0.05f, DarkSteel);
                    }
                }
            }
            // Welded patch plates on a couple of legs, and a team band around the tower.
            for (int i = 0; i < 4; i += 2)
            {
                Vector3 p = Vector3.Lerp(foot[i], head[i], 0.28f + i * 0.1f);
                Box(f, "Patch plate", p, new Vector3(0.3f, 0.55f, 0.3f), i == 0 ? patch : rust, new Vector3(0f, 45f, 0f));
            }
            {
                float t = (3.3f - 0.16f) / (topY - 0.16f);
                for (int i = 0; i < 4; i++)
                {
                    Vector3 a = Vector3.Lerp(foot[i], head[i], t), b = Vector3.Lerp(foot[(i + 1) % 4], head[(i + 1) % 4], t);
                    Strut(f, "Team band", a, b, 0.14f, team);
                }
            }

            // Top platform with railing.
            Box(f, "Platform", c + new Vector3(0f, topY + 0.05f, 0f), new Vector3(1.1f, 0.1f, 1.1f), DarkSteel);
            for (int i = 0; i < 4; i++)
            {
                Vector3 a = c + new Vector3(sx[i] * 0.55f, topY + 0.45f, sz[i] * 0.55f), b = c + new Vector3(sx[(i + 1) % 4] * 0.55f, topY + 0.45f, sz[(i + 1) % 4] * 0.55f);
                Strut(f, "Rail", a, b, 0.04f, Steel);
                Strut(f, "Rail post", a, a - new Vector3(0f, 0.4f, 0f), 0.04f, Steel);
            }

            // Nacelle, turned a little off the camera axis so the rotor reads in 3/4 view.
            var nac = Group(f, "Nacelle", c + new Vector3(0f, topY + 0.55f, 0f));
            nac.localRotation = Quaternion.Euler(0f, -25f, 0f);
            Cyl(nac, "Yaw bearing", new Vector3(0f, -0.3f, 0f), 0.45f, 0.25f, DarkSteel);
            Cyl(nac, "Generator", new Vector3(0f, 0f, 0.1f), 0.62f, 1.4f, Steel * 1.05f, new Vector3(90f, 0f, 0f));
            Cyl(nac, "Generator band", new Vector3(0f, 0f, -0.15f), 0.66f, 0.18f, team, new Vector3(90f, 0f, 0f));
            Box(nac, "Cooling fins", new Vector3(0f, 0.32f, 0.35f), new Vector3(0.36f, 0.1f, 0.6f), DarkSteel);
            Box(nac, "Patch", new Vector3(0.3f, 0.05f, 0.3f), new Vector3(0.06f, 0.35f, 0.4f), patch);
            // Tail boom and vane.
            Strut(nac, "Tail boom", new Vector3(0f, 0f, 0.7f), new Vector3(0f, 0.15f, 2.0f), 0.1f, DarkSteel);
            Box(nac, "Vane", new Vector3(0f, 0.3f, 2.05f), new Vector3(0.05f, 0.9f, 0.85f), team, new Vector3(0f, 0f, 0f));
            Box(nac, "Vane stripe", new Vector3(0f, 0.3f, 2.05f), new Vector3(0.06f, 0.15f, 0.87f), OffWhite);
            // Warning light on top.
            Cyl(nac, "Light base", new Vector3(0f, 0.36f, -0.1f), 0.16f, 0.06f, DarkSteel);
            var wl = GlowPart(PrimitiveType.Sphere, nac, "Warning light", new Vector3(0f, 0.45f, -0.1f), Vector3.one * 0.2f, new Color(1f, 0.2f, 0.15f));
            m.warning = wl.GetComponent<Renderer>();

            // Rotor: hub, nose cone and three long blades with hazard tips.
            m.rotor = Group(nac, "Rotor", new Vector3(0f, 0f, -0.75f));
            Cyl(m.rotor, "Hub", Vector3.zero, 0.42f, 0.25f, DarkSteel, new Vector3(90f, 0f, 0f));
            Part(PrimitiveType.Sphere, m.rotor, "Nose", new Vector3(0f, 0f, -0.15f), new Vector3(0.38f, 0.38f, 0.45f), team);
            float blade = Mathf.Min(1.8f, Mathf.Max(w, d) * 0.55f);
            for (int i = 0; i < 3; i++)
            {
                var arm = Group(m.rotor, "Arm", Vector3.zero);
                arm.localRotation = Quaternion.Euler(0f, 0f, i * 120f);
                var pitch = Group(arm, "Blade pitch", Vector3.zero);
                pitch.localRotation = Quaternion.Euler(0f, 18f, 0f);
                Box(pitch, "Blade root", new Vector3(0f, 0.35f, 0f), new Vector3(0.14f, 0.5f, 0.06f), DarkSteel);
                Box(pitch, "Blade", new Vector3(0f, 0.55f + blade * 0.42f, 0f), new Vector3(0.34f, blade * 0.84f, 0.04f), OffWhite * 0.9f);
                Box(pitch, "Blade tip", new Vector3(0f, 0.55f + blade * 0.9f, 0f), new Vector3(0.3f, blade * 0.14f, 0.045f), new Color(0.75f, 0.2f, 0.15f));
            }

            // Battery / transformer shack, front-left.
            Vector3 sh = new Vector3(-hw + 0.75f, 0f, -hd + 0.65f);
            Box(f, "Shack", sh + new Vector3(0f, 0.6f, 0f), new Vector3(1.2f, 0.9f, 0.95f), new Color(0.52f, 0.5f, 0.46f));
            for (int i = 0; i < 4; i++)
                Box(f, "Corrugation", sh + new Vector3(-0.45f + i * 0.3f, 0.6f, -0.48f), new Vector3(0.05f, 0.88f, 0.02f), new Color(0.42f, 0.4f, 0.37f));
            Box(f, "Shack roof", sh + new Vector3(0f, 1.1f, 0f), new Vector3(1.35f, 0.07f, 1.15f), rust, new Vector3(-8f, 0f, 0f));
            Box(f, "Shack door", sh + new Vector3(0.62f, 0.5f, 0.05f), new Vector3(0.03f, 0.7f, 0.45f), DarkSteel);
            Box(f, "Shack stripe", sh + new Vector3(0f, 0.95f, -0.49f), new Vector3(1.2f, 0.1f, 0.02f), team);
            GlowPart(PrimitiveType.Cube, f, "Charge light", sh + new Vector3(-0.35f, 0.75f, -0.5f), new Vector3(0.12f, 0.08f, 0.02f), new Color(0.4f, 1f, 0.5f));
            for (int i = 0; i < 3; i++)
                Box(f, "Battery", sh + new Vector3(-0.3f + i * 0.3f, 0.28f, -0.68f), new Vector3(0.24f, 0.24f, 0.3f), i == 1 ? Hazard * 0.85f : DarkSteel);
            // Transformer drum with insulators beside the shack.
            Vector3 tr = sh + new Vector3(0.05f, 0f, 0.95f);
            Cyl(f, "Transformer", tr + new Vector3(0f, 0.5f, 0f), 0.55f, 0.8f, Olive);
            for (int i = 0; i < 3; i++)
                Cyl(f, "Insulator", tr + new Vector3(-0.15f + i * 0.15f, 1.0f, 0f), 0.08f, 0.2f, new Color(0.6f, 0.45f, 0.3f));

            // Power cable: from the nacelle down a leg, across the footing, into the shack.
            Vector3 cTop = c + new Vector3(-topHalf + 0.05f, topY - 0.1f, -topHalf + 0.05f);
            Vector3 cLow = foot[0] + new Vector3(0.08f, 0.3f, 0.08f);
            Strut(f, "Cable", cTop, cLow, 0.05f, Rubber);
            Strut(f, "Cable", cLow, new Vector3(cLow.x, 0.2f, cLow.z), 0.05f, Rubber);
            Strut(f, "Cable", new Vector3(cLow.x, 0.2f, cLow.z), sh + new Vector3(0.6f, 0.2f, 0.3f), 0.05f, Rubber);

            // Guy wires from the upper tower to anchors at the footprint corners (not over the shack).
            Vector3 gTop = c + new Vector3(0f, topY * 0.8f, 0f);
            Vector3[] anchors = { new Vector3(hw - 0.15f, 0.18f, -hd + 0.15f), new Vector3(hw - 0.15f, 0.18f, hd - 0.15f), new Vector3(-hw + 0.15f, 0.18f, hd - 0.15f) };
            foreach (var an in anchors)
            {
                Strut(f, "Guy wire", gTop, an, 0.025f, DarkSteel);
                Box(f, "Anchor", an, new Vector3(0.2f, 0.12f, 0.2f), DarkConcrete);
            }

            m.LampPos = sh + new Vector3(0.35f, 1.3f, -0.2f);
            return m;
        }

        /// <summary>
        /// The Blender windmill (Art/Windmill.blend): the same lattice tower, three-blade rotor and battery shack, in
        /// detail. "Rotor" spins about the nacelle axis; the red warning light blinks.
        /// </summary>
        static WindmillModel BuildImported(Transform f, float w, float d, Color team)
        {
            var m = new WindmillModel();
            float k = Mathf.Min(w, d) / 2f;   // modelled 2 x 2 units; scaled to the footprint
            var root = ImportedModel.Spawn("Windmill", f, k, 180f);
            var pivot = ImportedModel.FindDeep(root, "WM_Rotor");
            m.rotor = ImportedModel.Regroup(pivot, f, "Rotor");
            ImportedModel.Finish("Windmill", team, new[] { root, m.rotor }, "WM_Warning");
            var warn = ImportedModel.FindDeep(root, "WM_Warning");
            m.warning = warn != null ? warn.GetComponent<Renderer>() : null;
            m.LampPos = new Vector3(-0.7f, 0.9f, -0.75f) * k;
            return m;
        }

        public void Tick(float dt)
        {
            time += dt;
            float speed = 110f + 35f * Mathf.Sin(time * 0.35f) * Mathf.Sin(time * 0.13f + 1f);
            rotor.Rotate(0f, 0f, speed * dt, Space.Self);
            bool on = (time % 1.6f) < 0.3f;
            if (warning != null && warning.enabled != on) warning.enabled = on;
        }

        /// <summary>For preview pictures.</summary>
        public void SetRotor(float degrees) { rotor.localRotation = Quaternion.Euler(0f, 0f, degrees); }
    }
}

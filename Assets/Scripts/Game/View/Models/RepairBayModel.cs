using UnityEngine;
using static Wasteland.ModelKit;

namespace Wasteland
{
    /// <summary>
    /// Repair bay (sized from the footprint): a hazard-striped service pad with a scissor lift under a welding
    /// gantry, a robot arm, a tool wall with gas bottles and a red cabinet, and a tall beacon mast whose green
    /// emitter sits where EffectsView starts the repair beam ((w*0.35, 3.3, d*0.35) from the centre).
    /// While repairing, the lift rises, the gantry welder flickers and the robot arm swings; idle, they settle.
    /// </summary>
    public class RepairBayModel
    {
        public Vector3 LampPos;
        Transform lift, armYaw, armElbow, trolley;
        Renderer torch, beaconPulse;
        float work, time;

        public static RepairBayModel Build(Transform f, float w, float d, Color team)
        {
            var m = new RepairBayModel();
            float hw = w / 2f, hd = d / 2f;
            Color green = new Color(0.4f, 1f, 0.5f);

            Box(f, "Pad", new Vector3(0f, 0.1f, 0f), new Vector3(w, 0.2f, d), DarkConcrete);
            Box(f, "Bay floor", new Vector3(-0.3f, 0.205f, -0.4f), new Vector3(w * 0.62f, 0.02f, d * 0.62f), Steel * 0.75f);
            // Hazard border along the front and the bay outline.
            for (int k = 0; k < 9; k++)
                Box(f, "Hazard", new Vector3(-hw + 0.35f + k * (w - 0.7f) / 8f, 0.215f, -hd + 0.2f), new Vector3(0.32f, 0.02f, 0.22f), Hazard, new Vector3(0f, 40f, 0f));
            foreach (float s in new[] { -1f, 1f })
                Box(f, "Bay line", new Vector3(-0.3f + s * w * 0.31f, 0.215f, -0.4f), new Vector3(0.1f, 0.02f, d * 0.62f), Hazard);

            // Scissor lift with team-colour runways.
            Box(f, "Lift base", new Vector3(-0.3f, 0.26f, -0.4f), new Vector3(1.7f, 0.1f, 2.4f), DarkSteel);
            m.lift = Group(f, "Lift", new Vector3(-0.3f, 0.3f, -0.4f));
            foreach (float s in new[] { -1f, 1f })
            {
                Box(m.lift, "Runway", new Vector3(s * 0.55f, 0.55f, 0f), new Vector3(0.45f, 0.1f, 2.4f), team * 0.85f);
                Box(m.lift, "Runway lip", new Vector3(s * 0.55f, 0.62f, -1.15f), new Vector3(0.45f, 0.06f, 0.1f), Hazard);
                Box(m.lift, "Scissor", new Vector3(s * 0.55f, 0.27f, 0f), new Vector3(0.06f, 0.08f, 2.1f), Steel, new Vector3(14f, 0f, 0f));
                Box(m.lift, "Scissor", new Vector3(s * 0.55f, 0.27f, 0f), new Vector3(0.06f, 0.08f, 2.1f), Steel, new Vector3(-14f, 0f, 0f));
            }
            Cyl(m.lift, "Ram", new Vector3(0f, 0.25f, 0f), 0.18f, 0.5f, OffWhite * 0.9f);

            // Welding gantry over the lift with a trolley and a hanging torch head.
            foreach (float s in new[] { -1f, 1f })
            {
                Box(f, "Gantry post", new Vector3(-0.3f + s * 1.55f, 1.5f, -0.4f), new Vector3(0.22f, 2.6f, 0.22f), Steel);
                Box(f, "Post stripe", new Vector3(-0.3f + s * 1.55f, 0.55f, -0.4f), new Vector3(0.24f, 0.25f, 0.24f), Hazard);
                Box(f, "Gantry foot", new Vector3(-0.3f + s * 1.55f, 0.28f, -0.4f), new Vector3(0.4f, 0.16f, 0.6f), DarkSteel);
            }
            Box(f, "Gantry beam", new Vector3(-0.3f, 2.85f, -0.4f), new Vector3(3.5f, 0.3f, 0.32f), team);
            Box(f, "Beam band", new Vector3(-0.3f, 3.02f, -0.4f), new Vector3(3.5f, 0.04f, 0.34f), DarkSteel);
            m.trolley = Group(f, "Trolley", new Vector3(-0.3f, 2.6f, -0.4f));
            Box(m.trolley, "Carriage", Vector3.zero, new Vector3(0.45f, 0.22f, 0.45f), DarkSteel);
            Cyl(m.trolley, "Drop arm", new Vector3(0f, -0.45f, 0f), 0.1f, 0.7f, Steel);
            Box(m.trolley, "Torch head", new Vector3(0f, -0.85f, 0f), new Vector3(0.18f, 0.18f, 0.25f), DarkSteel);
            m.torch = GlowPart(PrimitiveType.Sphere, m.trolley, "Torch flame", new Vector3(0f, -1.0f, 0.08f), Vector3.one * 0.14f, new Color(0.75f, 0.9f, 1f)).GetComponent<Renderer>();
            m.torch.enabled = false;

            // Robot arm on the back-left of the pad.
            Vector3 ab = new Vector3(-hw + 0.75f, 0.2f, hd - 0.85f);
            Cyl(f, "Arm base", ab + new Vector3(0f, 0.15f, 0f), 0.6f, 0.3f, DarkSteel);
            m.armYaw = Group(f, "Arm yaw", ab + new Vector3(0f, 0.32f, 0f));
            Cyl(m.armYaw, "Turntable", Vector3.zero, 0.45f, 0.12f, Hazard);
            var shoulder = Group(m.armYaw, "Shoulder", new Vector3(0f, 0.1f, 0f));
            shoulder.localRotation = Quaternion.Euler(-30f, 0f, 0f);
            Box(shoulder, "Upper arm", new Vector3(0f, 0.55f, 0f), new Vector3(0.18f, 1.1f, 0.18f), team);
            m.armElbow = Group(shoulder, "Elbow", new Vector3(0f, 1.1f, 0f));
            m.armElbow.localRotation = Quaternion.Euler(110f, 0f, 0f);
            Cyl(m.armElbow, "Elbow joint", Vector3.zero, 0.2f, 0.22f, DarkSteel, new Vector3(0f, 0f, 90f));
            Box(m.armElbow, "Forearm", new Vector3(0f, 0.45f, 0f), new Vector3(0.14f, 0.9f, 0.14f), OffWhite * 0.85f);
            Box(m.armElbow, "Gripper", new Vector3(0f, 0.95f, 0f), new Vector3(0.22f, 0.12f, 0.1f), DarkSteel);

            // Tool wall at the back: pegboard with tools, red cabinet, gas bottles.
            Box(f, "Tool wall", new Vector3(0.1f, 1.0f, hd - 0.2f), new Vector3(2.0f, 1.6f, 0.12f), Steel * 0.85f);
            for (int k = 0; k < 6; k++)
                Box(f, "Tool", new Vector3(-0.7f + k * 0.3f, 1.1f + (k % 2) * 0.25f, hd - 0.28f), new Vector3(0.05f, 0.4f - (k % 3) * 0.08f, 0.03f), k % 3 == 0 ? Hazard : DarkSteel, new Vector3(0f, 0f, (k % 2 == 0 ? 12f : -8f)));
            Box(f, "Cabinet", new Vector3(1.0f, 0.6f, hd - 0.55f), new Vector3(0.7f, 0.8f, 0.45f), new Color(0.7f, 0.18f, 0.14f));
            for (int k = 0; k < 3; k++)
                Box(f, "Drawer", new Vector3(1.0f, 0.38f + k * 0.22f, hd - 0.785f), new Vector3(0.6f, 0.03f, 0.02f), DarkSteel);
            Cyl(f, "Gas bottle", new Vector3(-0.85f, 0.75f, hd - 0.45f), 0.26f, 1.1f, new Color(0.25f, 0.45f, 0.28f));
            Cyl(f, "Gas bottle", new Vector3(-0.55f, 0.75f, hd - 0.45f), 0.26f, 1.1f, new Color(0.6f, 0.2f, 0.15f));
            Cyl(f, "Hose reel", new Vector3(-0.2f, 0.55f, hd - 0.35f), 0.5f, 0.15f, DarkSteel, new Vector3(90f, 0f, 0f));

            // Spare tyres and a drum by the front-left.
            Cyl(f, "Tyre", new Vector3(-hw + 0.5f, 0.32f, -hd + 0.8f), 0.6f, 0.2f, Rubber);
            Cyl(f, "Tyre", new Vector3(-hw + 0.5f, 0.52f, -hd + 0.8f), 0.6f, 0.2f, Rubber);
            Cyl(f, "Drum", new Vector3(-hw + 1.2f, 0.6f, -hd + 0.75f), 0.42f, 0.8f, Rust);

            // Beacon mast: the repair beam starts at the emitter (w*0.35, 3.3, d*0.35).
            Vector3 bp = new Vector3(w * 0.35f, 0f, d * 0.35f);
            Box(f, "Mast foot", bp + new Vector3(0f, 0.3f, 0f), new Vector3(0.5f, 0.2f, 0.5f), DarkSteel);
            Cyl(f, "Mast", bp + new Vector3(0f, 1.6f, 0f), 0.2f, 2.6f, Steel);
            Box(f, "Mast band", bp + new Vector3(0f, 1.6f, 0f), new Vector3(0.24f, 0.3f, 0.24f), team);
            for (int k = 0; k < 3; k++)
                Strut(f, "Mast brace", bp + new Vector3(Mathf.Cos(k * 2.1f) * 0.55f, 0.2f, Mathf.Sin(k * 2.1f) * 0.55f), bp + new Vector3(0f, 1.5f, 0f), 0.05f, DarkSteel);
            Cyl(f, "Emitter collar", bp + new Vector3(0f, 2.95f, 0f), 0.42f, 0.12f, DarkSteel);
            GlowPart(PrimitiveType.Sphere, f, "Beacon", bp + new Vector3(0f, 3.3f, 0f), Vector3.one * 0.5f, green);
            m.beaconPulse = GlowPart(PrimitiveType.Sphere, f, "Beacon halo", bp + new Vector3(0f, 3.3f, 0f), Vector3.one * 0.62f, new Color(0.4f, 1f, 0.5f, 0.3f)).GetComponent<Renderer>();
            for (int k = 0; k < 4; k++)
                Strut(f, "Cage", bp + new Vector3(Mathf.Cos(k * 1.57f) * 0.3f, 2.98f, Mathf.Sin(k * 1.57f) * 0.3f), bp + new Vector3(0f, 3.7f, 0f), 0.04f, DarkSteel);
            Cyl(f, "Antenna", bp + new Vector3(0f, 4.2f, 0f), 0.05f, 1.0f, DarkSteel);
            GlowPart(PrimitiveType.Sphere, f, "Tip light", bp + new Vector3(0f, 4.72f, 0f), Vector3.one * 0.14f, new Color(1f, 0.25f, 0.2f));

            m.LampPos = new Vector3(hw - 0.35f, 0.55f, -hd + 0.6f);
            Box(f, "Lamp post", new Vector3(hw - 0.35f, 0.35f, -hd + 0.6f), new Vector3(0.12f, 0.3f, 0.12f), DarkSteel);
            m.Pose();
            return m;
        }

        /// <summary>repairing: the bay is healing a unit this tick.</summary>
        public void Tick(float dt, bool repairing)
        {
            time += dt;
            work = Mathf.MoveTowards(work, repairing ? 1f : 0f, dt * 1.2f);
            Pose();
            bool spark = repairing && Mathf.Sin(time * 37f) * Mathf.Sin(time * 13f) > 0.1f;
            if (torch.enabled != spark) torch.enabled = spark;
            bool halo = repairing ? (time % 0.6f) < 0.35f : (time % 2f) < 0.2f;
            if (beaconPulse.enabled != halo) beaconPulse.enabled = halo;
        }

        public void SetWork(float t) { work = Mathf.Clamp01(t); time = 1.3f; Pose(); torch.enabled = t > 0.5f; }

        void Pose()
        {
            float e = Mathf.SmoothStep(0f, 1f, work);
            lift.localPosition = new Vector3(lift.localPosition.x, 0.3f + 0.4f * e, lift.localPosition.z);
            trolley.localPosition = new Vector3(-0.3f + Mathf.Sin(time * 0.9f) * 0.9f * e, 2.6f, -0.4f);
            armYaw.localRotation = Quaternion.Euler(0f, 140f + Mathf.Sin(time * 0.7f) * 50f * e, 0f);
            armElbow.localRotation = Quaternion.Euler(110f - 30f * e + Mathf.Sin(time * 1.3f) * 12f * e, 0f, 0f);
        }
    }
}

using UnityEngine;
using static Wasteland.ModelKit;

namespace Wasteland
{
    /// <summary>
    /// Gas refinery (3x3, on a gas deposit): a pumpjack ("nodding donkey") over the wellhead at the front, storage
    /// tanks and a separator at the back, pipes between, and a flare stack with a flickering flame. The walking
    /// beam rocks, the crank and counterweights turn, and the pitman arm and polished rod follow them.
    /// Speed is set by the view: full when working, slower on low power, a crawl with no power.
    /// </summary>
    public class RefineryModel
    {
        public Vector3 LampPos;
        Transform beam, crank, beamTail, crankPin, headTip, wellTop, pitman, rod, flame;
        float phase, speed, flicker;

        const float BeamSwing = 14f;   // degrees each way

        public static RefineryModel Build(Transform f, float w, float d, Color team)
        {
            var m = new RefineryModel();
            float hw = w / 2f, hd = d / 2f;

            Box(f, "Pad", new Vector3(0f, 0.15f, 0f), new Vector3(w, 0.3f, d), DarkConcrete);
            float pz = -hd + 1.6f;   // pumpjack line
            float wx = -hw + 0.9f;    // wellhead x
            Cyl(f, "Oil stain", new Vector3(wx + 0.2f, 0.305f, pz), 2.2f, 0.01f, Oil);

            // Wellhead.
            Cyl(f, "Casing", new Vector3(wx, 0.65f, pz), 0.45f, 0.7f, Rust);
            Cyl(f, "Flange", new Vector3(wx, 1.0f, pz), 0.65f, 0.12f, DarkSteel);
            Cyl(f, "Stuffing box", new Vector3(wx, 1.15f, pz), 0.25f, 0.2f, Steel);
            m.wellTop = Group(f, "Well top", new Vector3(wx, 1.25f, pz));

            // Samson post (A-frame) holding the walking beam.
            float px = wx + 2.05f, beamY = 3.0f;
            for (int s = -1; s <= 1; s += 2)
            {
                Box(f, "Samson leg", new Vector3(px - 0.25f, 1.65f, pz + s * 0.38f), new Vector3(0.18f, 2.8f, 0.18f), DarkSteel, new Vector3(s * 9f, 0f, -6f));
                Box(f, "Samson leg", new Vector3(px + 0.25f, 1.65f, pz + s * 0.38f), new Vector3(0.18f, 2.8f, 0.18f), DarkSteel, new Vector3(s * 9f, 0f, 6f));
            }
            Box(f, "Saddle", new Vector3(px, beamY - 0.15f, pz), new Vector3(0.4f, 0.2f, 0.5f), Steel);

            // Walking beam with the horse head over the well.
            m.beam = Group(f, "Walking beam", new Vector3(px, beamY, pz));
            float headX = wx - px - 0.15f;  // relative to pivot
            Box(m.beam, "Beam", new Vector3((headX + 1.6f) / 2f, 0.05f, 0f), new Vector3(1.6f - headX, 0.3f, 0.24f), team);
            Box(m.beam, "Horse head", new Vector3(headX, -0.25f, 0f), new Vector3(0.35f, 1.0f, 0.36f), DarkSteel);
            Box(m.beam, "Horse head", new Vector3(headX + 0.2f, 0.12f, 0f), new Vector3(0.45f, 0.35f, 0.34f), DarkSteel, new Vector3(0f, 0f, -30f));
            Box(m.beam, "Equalizer", new Vector3(1.55f, -0.05f, 0f), new Vector3(0.2f, 0.2f, 0.7f), DarkSteel);
            m.headTip = Group(m.beam, "Head tip", new Vector3(wx - px, -0.75f, 0f));
            m.beamTail = Group(m.beam, "Tail", new Vector3(1.55f, -0.1f, 0f));

            // Gearbox, crank with counterweights, motor.
            float cx = px + 1.7f, cy = 1.15f;
            Box(f, "Gearbox", new Vector3(cx, 0.75f, pz), new Vector3(0.6f, 0.9f, 0.5f), Steel);
            Box(f, "Skid", new Vector3(px + 0.8f, 0.35f, pz), new Vector3(3.2f, 0.1f, 1.0f), DarkSteel);
            m.crank = Group(f, "Crank", new Vector3(cx, cy, pz));
            for (int s = -1; s <= 1; s += 2)
            {
                Box(m.crank, "Crank arm", new Vector3(0f, -0.15f, s * 0.36f), new Vector3(0.22f, 1.0f, 0.1f), DarkSteel);
                Box(m.crank, "Counterweight", new Vector3(0f, -0.55f, s * 0.36f), new Vector3(0.75f, 0.4f, 0.14f), Hazard * 0.9f);
            }
            m.crankPin = Group(m.crank, "Pin", new Vector3(0f, 0.32f, 0f));
            Box(f, "Motor", new Vector3(cx + 0.65f, 0.6f, pz + 0.05f), new Vector3(0.55f, 0.5f, 0.55f), team * 0.8f);
            Box(f, "Belt guard", new Vector3(cx + 0.35f, 0.85f, pz + 0.32f), new Vector3(0.7f, 0.4f, 0.06f), DarkSteel);

            // Parts that follow the beam each frame (cube, 1 unit long on Y; stretched by Span).
            m.pitman = Box(f, "Pitman arm", Vector3.zero, Vector3.one, Steel).transform;
            m.rod = Box(f, "Polished rod", Vector3.zero, Vector3.one, OffWhite).transform;

            // Storage tanks at the back.
            float tz = hd - 1.3f;
            for (int i = 0; i < 2; i++)
            {
                float tx = -hw + 1.2f + i * 1.85f;
                Cyl(f, "Tank", new Vector3(tx, 1.4f, tz), 1.65f, 2.2f, Steel * (i == 0 ? 1.05f : 0.95f));
                Cyl(f, "Tank band", new Vector3(tx, 1.75f, tz), 1.7f, 0.22f, team);
                Part(PrimitiveType.Sphere, f, "Tank roof", new Vector3(tx, 2.5f, tz), new Vector3(1.65f, 0.4f, 1.65f), Steel * 0.9f);
                Box(f, "Ladder", new Vector3(tx + 0.84f, 1.4f, tz - 0.1f), new Vector3(0.05f, 2.2f, 0.3f), DarkSteel);
            }

            // Separator column and flare stack, back-right.
            Cyl(f, "Separator", new Vector3(hw - 1.0f, 1.6f, tz + 0.2f), 0.75f, 2.6f, DarkSteel);
            Part(PrimitiveType.Sphere, f, "Separator cap", new Vector3(hw - 1.0f, 2.9f, tz + 0.2f), new Vector3(0.75f, 0.3f, 0.75f), DarkSteel);
            Cyl(f, "Flare stack", new Vector3(hw - 0.45f, 2.8f, hd - 0.45f), 0.24f, 5.0f, Steel);
            Box(f, "Flare band", new Vector3(hw - 0.45f, 4.6f, hd - 0.45f), new Vector3(0.3f, 0.25f, 0.3f), team);
            m.flame = Part(PrimitiveType.Sphere, f, "Flame", new Vector3(hw - 0.45f, 5.55f, hd - 0.45f), new Vector3(0.4f, 0.7f, 0.4f), Flame).transform;

            // Pipes: wellhead -> tanks, tanks -> separator, with a valve wheel.
            Cyl(f, "Pipe", new Vector3(wx - 0.4f, 0.5f, (pz + tz) / 2f), 0.18f, tz - pz, Rust * 1.1f, new Vector3(90f, 0f, 0f));
            Cyl(f, "Pipe", new Vector3(wx - 0.15f, 0.5f, pz), 0.18f, 0.5f, Rust * 1.1f, new Vector3(0f, 0f, 90f));
            Cyl(f, "Pipe", new Vector3(0.1f, 0.45f, tz - 1.05f), 0.18f, w - 1.6f, Rust * 1.1f, new Vector3(0f, 0f, 90f));
            Cyl(f, "Valve wheel", new Vector3(-0.3f, 0.75f, tz - 1.05f), 0.4f, 0.05f, new Color(0.7f, 0.2f, 0.15f));
            Cyl(f, "Valve stem", new Vector3(-0.3f, 0.6f, tz - 1.05f), 0.06f, 0.3f, DarkSteel);
            for (int i = 0; i < 3; i++)
                Cyl(f, "Drum", new Vector3(hw - 0.5f - i * 0.5f, 0.7f, -hd + 0.45f), 0.42f, 0.8f, i == 1 ? Hazard * 0.8f : Rust);

            m.LampPos = new Vector3(hw - 0.4f, 1.3f, 0.2f);
            Box(f, "Lamp post", new Vector3(hw - 0.4f, 0.75f, 0.2f), new Vector3(0.12f, 0.9f, 0.12f), DarkSteel);
            m.Pose();
            return m;
        }

        /// <summary>target: 1 = full speed, 0 = stopped. Eases toward it so the pump spins up and winds down.</summary>
        public void Tick(float dt, float target)
        {
            speed = Mathf.MoveTowards(speed, target, dt * 0.6f);
            if (speed > 0.001f) { phase += dt * speed * Mathf.PI; Pose(); }
            if (flame != null)
            {
                flicker += dt * 9f;
                float k = target > 0.5f ? 1f : 0.55f;
                float s = k * (0.85f + 0.15f * Mathf.Sin(flicker) * Mathf.Sin(flicker * 1.7f));
                flame.localScale = new Vector3(0.4f * s, 0.7f * s * (1f + 0.1f * Mathf.Sin(flicker * 2.3f)), 0.4f * s);
            }
        }

        /// <summary>Sets the pump for preview pictures: 0..1 around one stroke.</summary>
        public void SetStroke(float t) { phase = t * Mathf.PI * 2f; Pose(); }

        void Pose()
        {
            float s = Mathf.Sin(phase);
            beam.localRotation = Quaternion.Euler(0f, 0f, BeamSwing * s);            // tail up when s > 0, head down
            crank.localRotation = Quaternion.Euler(0f, 0f, phase * Mathf.Rad2Deg - 90f);
            Span(pitman, crankPin.position, beamTail.position, 0.12f);
            Span(rod, wellTop.position, headTip.position, 0.07f);
        }
    }
}

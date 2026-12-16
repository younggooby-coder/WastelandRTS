using UnityEngine;
using static Wasteland.ModelKit;

namespace Wasteland
{
    /// <summary>
    /// Gate: a retro-futuristic security checkpoint sized to the building's footprint. Four heavy hydraulic pylons
    /// carry a riveted overhead frame; between each pair a glowing emitter rail projects a see-through force-field
    /// wall in the owner's colour, so the gate is sealed on every side. When the owner's units come near, the fields
    /// sink into their rails (about 0.4 s), the beacons stop flashing amber and turn green, and the scanner head
    /// hanging in the middle swivels to follow the nearest friendly unit. Then everything powers back up.
    /// </summary>
    public class GateModel
    {
        public Vector3 LampPos;

        readonly Transform[] fields = new Transform[4];
        readonly Transform[] scanLines = new Transform[8];
        readonly Renderer[] beacons = new Renderer[4];
        readonly Transform[] pistons = new Transform[4];
        Transform scanner;
        float fieldHeight, fieldBase, pistonBase;
        float open;            // 0 = sealed, 1 = open
        float time;
        Material amber, green, amberDim;

        const float OpenTime = 0.4f;

        public static GateModel Build(Transform f, float w, float d, Color team)
        {
            var m = new GateModel();
            Color glow = Color.Lerp(team, Color.white, 0.35f);
            Color fieldColor = new Color(glow.r, glow.g, glow.b, 0.32f);
            m.amber = Glow(new Color(1f, 0.62f, 0.12f));
            m.amberDim = Visuals.MakeMaterial(new Color(0.35f, 0.24f, 0.1f));
            m.green = Glow(new Color(0.35f, 1f, 0.45f));

            float px = w / 2f - 0.45f, pz = d / 2f - 0.45f;   // pylon centres
            float top = 3.1f;                                 // underside of the overhead frame
            m.fieldBase = 0.42f;
            m.fieldHeight = top - m.fieldBase - 0.05f;

            // Riveted deck with hazard-striped edges and glowing guide strips.
            Box(f, "Deck", new Vector3(0f, 0.09f, 0f), new Vector3(w - 0.1f, 0.18f, d - 0.1f), DarkSteel);
            Box(f, "Deck plate", new Vector3(0f, 0.185f, 0f), new Vector3(w - 1.6f, 0.02f, d - 1.6f), Steel * 0.75f);
            for (int side = 0; side < 4; side++)
            {
                bool alongX = side < 2;
                float sgn = side % 2 == 0 ? -1f : 1f;
                float len = (alongX ? w : d) - 1.9f;
                int n = 7;
                for (int i = 0; i < n; i++)
                {
                    float t = -len / 2f + (i + 0.5f) * len / n;
                    Vector3 p = alongX ? new Vector3(t, 0.19f, sgn * (pz - 0.62f)) : new Vector3(sgn * (px - 0.62f), 0.19f, t);
                    Box(f, "Hazard", p, new Vector3(len / n * 0.55f, 0.02f, 0.28f), Hazard, new Vector3(0f, alongX ? 0f : 90f, 0f));
                }
            }
            GlowPart(PrimitiveType.Cube, f, "Guide strip", new Vector3(0f, 0.2f, 0f), new Vector3(w - 2.6f, 0.015f, 0.1f), glow);
            GlowPart(PrimitiveType.Cube, f, "Guide strip", new Vector3(0f, 0.2f, 0f), new Vector3(0.1f, 0.015f, d - 2.6f), glow);
            Cyl(f, "Centre plate", new Vector3(0f, 0.2f, 0f), 1.0f, 0.03f, DarkSteel);
            GlowPart(PrimitiveType.Cylinder, f, "Centre light", new Vector3(0f, 0.215f, 0f), new Vector3(0.55f, 0.01f, 0.55f), glow);

            var corners = new[] { new Vector3(-px, 0f, -pz), new Vector3(px, 0f, -pz), new Vector3(px, 0f, pz), new Vector3(-px, 0f, pz) };
            m.pistonBase = 1.9f;
            for (int i = 0; i < 4; i++)
            {
                Vector3 c = corners[i];
                float sx = Mathf.Sign(c.x), sz = Mathf.Sign(c.z);
                // Hydraulic pylon: armoured foot, lower housing, chrome piston, upper emitter housing.
                Box(f, "Pylon foot", new Vector3(c.x, 0.3f, c.z), new Vector3(1.0f, 0.6f, 1.0f), DarkSteel);
                Box(f, "Foot stripe", new Vector3(c.x, 0.45f, c.z), new Vector3(1.02f, 0.14f, 1.02f), Hazard);
                Box(f, "Pylon housing", new Vector3(c.x, 1.15f, c.z), new Vector3(0.78f, 1.2f, 0.78f), Steel);
                Box(f, "Rivet band", new Vector3(c.x, 0.7f, c.z), new Vector3(0.8f, 0.06f, 0.8f), DarkSteel);
                Box(f, "Rivet band", new Vector3(c.x, 1.65f, c.z), new Vector3(0.8f, 0.06f, 0.8f), DarkSteel);
                // Outside hydraulic rams.
                Cyl(f, "Ram", new Vector3(c.x + sx * 0.43f, 1.6f, c.z + sz * 0.43f), 0.14f, 2.2f, OffWhite * 0.9f);
                Box(f, "Ram clamp", new Vector3(c.x + sx * 0.4f, 2.55f, c.z + sz * 0.4f), new Vector3(0.24f, 0.14f, 0.24f), DarkSteel);
                m.pistons[i] = Cyl(f, "Piston", new Vector3(c.x, m.pistonBase, c.z), 0.32f, 0.5f, OffWhite).transform;
                Box(f, "Emitter housing", new Vector3(c.x, 2.6f, c.z), new Vector3(0.7f, 0.9f, 0.7f), Steel * 0.9f);
                // Glow strips on the inner faces.
                GlowPart(PrimitiveType.Cube, f, "Pylon glow", new Vector3(c.x - sx * 0.36f, 2.6f, c.z - sz * 0.36f), new Vector3(0.08f, 0.75f, 0.08f), glow);
                GlowPart(PrimitiveType.Cube, f, "Pylon glow", new Vector3(c.x - sx * 0.4f, 1.15f, c.z), new Vector3(0.02f, 0.9f, 0.12f), glow);
                GlowPart(PrimitiveType.Cube, f, "Pylon glow", new Vector3(c.x, 1.15f, c.z - sz * 0.4f), new Vector3(0.12f, 0.9f, 0.02f), glow);
                // Cap and warning beacon.
                Box(f, "Cap", new Vector3(c.x, top + 0.45f, c.z), new Vector3(0.9f, 0.2f, 0.9f), DarkSteel);
                Cyl(f, "Beacon base", new Vector3(c.x, top + 0.6f, c.z), 0.36f, 0.1f, DarkSteel);
                var br = Cyl(f, "Beacon", new Vector3(c.x, top + 0.78f, c.z), 0.3f, 0.28f, Hazard).GetComponent<Renderer>();
                br.sharedMaterial = m.amber;
                br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                m.beacons[i] = br;
            }

            // Overhead frame, emitter rails and force fields, one set per side.
            for (int i = 0; i < 4; i++)
            {
                Vector3 a = corners[i], b = corners[(i + 1) % 4];
                Vector3 mid = (a + b) / 2f;
                Vector3 dir = (b - a).normalized;
                float len = (b - a).magnitude - 0.8f;
                var side = Group(f, "Side", new Vector3(mid.x, 0f, mid.z));
                side.localRotation = Quaternion.Euler(0f, -Mathf.Atan2(dir.z, dir.x) * Mathf.Rad2Deg, 0f);
                // Local +X runs along the side; local -Z points out of the gate (corners wind counter-clockwise).

                // Riveted girder across the top with a team light bar on the outside face.
                Box(side, "Girder", new Vector3(0f, top + 0.2f, 0f), new Vector3(len + 0.4f, 0.42f, 0.5f), Steel);
                Box(side, "Girder band", new Vector3(0f, top + 0.42f, 0f), new Vector3(len + 0.4f, 0.04f, 0.52f), DarkSteel);
                GlowPart(PrimitiveType.Cube, side, "Light bar", new Vector3(0f, top + 0.2f, -0.26f), new Vector3(len * 0.7f, 0.1f, 0.02f), glow);
                for (int r = 0; r < 6; r++)
                {
                    float x = -len / 2f + (r + 0.5f) * len / 6f;
                    if (Mathf.Abs(x) < len * 0.35f) continue;
                    Part(PrimitiveType.Sphere, side, "Rivet", new Vector3(x, top + 0.1f, -0.26f), Vector3.one * 0.09f, DarkSteel);
                    Part(PrimitiveType.Sphere, side, "Rivet", new Vector3(x, top + 0.3f, -0.26f), Vector3.one * 0.09f, DarkSteel);
                }
                // Emitter rail on the deck, and the matching emitter under the girder.
                Box(side, "Rail", new Vector3(0f, 0.3f, 0f), new Vector3(len, 0.24f, 0.36f), DarkSteel);
                GlowPart(PrimitiveType.Cube, side, "Rail glow", new Vector3(0f, 0.42f, 0f), new Vector3(len - 0.1f, 0.02f, 0.1f), glow);
                GlowPart(PrimitiveType.Cube, side, "Head glow", new Vector3(0f, top - 0.02f, 0f), new Vector3(len - 0.1f, 0.03f, 0.1f), glow);

                // The force field: a see-through wall that sinks into the rail when open, with scrolling scan lines.
                var field = Group(side, "Force field", Vector3.zero);
                GlowPart(PrimitiveType.Cube, field, "Field", new Vector3(0f, 0.5f, 0f), new Vector3(len - 0.05f, 1f, 0.03f), fieldColor);
                m.fields[i] = field;
                for (int k = 0; k < 2; k++)
                    m.scanLines[i * 2 + k] = GlowPart(PrimitiveType.Cube, side, "Scan line", Vector3.zero, new Vector3(len - 0.1f, 0.05f, 0.05f), glow).transform;
            }

            // Cross braces over the middle with the scanner head hanging from them.
            float diag = Mathf.Sqrt(px * px + pz * pz) * 2f - 0.9f;
            float diagYaw = Mathf.Atan2(pz, px) * Mathf.Rad2Deg;
            Box(f, "Brace", new Vector3(0f, top + 0.3f, 0f), new Vector3(diag, 0.18f, 0.22f), DarkSteel, new Vector3(0f, diagYaw, 0f));
            Box(f, "Brace", new Vector3(0f, top + 0.3f, 0f), new Vector3(diag, 0.18f, 0.22f), DarkSteel, new Vector3(0f, -diagYaw, 0f));
            Box(f, "Hub", new Vector3(0f, top + 0.3f, 0f), new Vector3(0.6f, 0.3f, 0.6f), Steel);
            Cyl(f, "Scanner mount", new Vector3(0f, top - 0.05f, 0f), 0.14f, 0.5f, DarkSteel);
            m.scanner = Group(f, "Scanner", new Vector3(0f, top - 0.4f, 0f));
            Box(m.scanner, "Pod", Vector3.zero, new Vector3(0.45f, 0.3f, 0.55f), Steel * 1.1f);
            Box(m.scanner, "Pod band", new Vector3(0f, 0f, -0.05f), new Vector3(0.47f, 0.06f, 0.4f), team);
            GlowPart(PrimitiveType.Sphere, m.scanner, "Eye", new Vector3(0f, -0.02f, 0.28f), new Vector3(0.22f, 0.14f, 0.08f), new Color(1f, 0.25f, 0.2f));
            Box(m.scanner, "Antenna", new Vector3(0.15f, 0.25f, -0.15f), new Vector3(0.03f, 0.3f, 0.03f), DarkSteel);

            m.LampPos = new Vector3(px + 0.25f, top + 0.62f, -pz - 0.25f);
            m.Pose();
            return m;
        }

        /// <summary>
        /// Eases the fields down (open) or up (sealed) and runs the idle effects. track: world position of the
        /// nearest friendly unit for the scanner, or null to sweep.
        /// </summary>
        public void Tick(float dt, bool wantOpen, Vector3? track)
        {
            time += dt;
            float target = wantOpen ? 1f : 0f;
            if (open != target) open = Mathf.MoveTowards(open, target, dt / OpenTime);
            Pose();

            // Beacons: amber flash while sealed, steady green while open.
            bool isOpen = open > 0.5f;
            for (int i = 0; i < 4; i++)
            {
                Material want = isOpen ? green : ((time * 2.2f + i * 0.5f) % 1f < 0.5f ? amber : amberDim);
                if (beacons[i].sharedMaterial != want) beacons[i].sharedMaterial = want;
            }

            // Scanner: follow the nearest friendly unit, else sweep slowly.
            Quaternion look;
            if (track.HasValue)
            {
                Vector3 dir = track.Value - scanner.position;
                dir.y = 0f;
                look = dir.sqrMagnitude > 0.01f ? Quaternion.LookRotation(dir) : scanner.rotation;
            }
            else look = scanner.parent.rotation * Quaternion.Euler(0f, Mathf.Sin(time * 0.6f) * 120f, 0f);
            scanner.rotation = Quaternion.RotateTowards(scanner.rotation, look, 240f * dt);
        }

        /// <summary>For preview pictures: 0 = sealed, 1 = open.</summary>
        public void SetOpen(float t)
        {
            open = Mathf.Clamp01(t);
            time = 0.1f;
            Pose();
            for (int i = 0; i < 4; i++) beacons[i].sharedMaterial = open > 0.5f ? green : amber;
        }

        void Pose()
        {
            float k = 1f - Mathf.SmoothStep(0f, 1f, open);        // field height fraction
            float h = Mathf.Max(0.001f, fieldHeight * k);
            bool show = k > 0.01f;
            for (int i = 0; i < 4; i++)
            {
                var fld = fields[i];
                if (fld.gameObject.activeSelf != show) fld.gameObject.SetActive(show);
                fld.localPosition = new Vector3(0f, fieldBase, 0f);
                fld.localScale = new Vector3(1f, h, 1f);
                // The central pistons ride up a little while the field is powered.
                var p = pistons[i].localPosition;
                p.y = pistonBase + 0.12f * k;
                pistons[i].localPosition = p;
            }
            for (int i = 0; i < 8; i++)
            {
                var line = scanLines[i];
                if (line.gameObject.activeSelf != show) line.gameObject.SetActive(show);
                if (!show) continue;
                float frac = (time * 0.45f + (i % 2) * 0.5f + (i / 2) * 0.13f) % 1f;
                line.localPosition = new Vector3(0f, fieldBase + frac * h, 0f);
            }
        }
    }
}

using UnityEngine;
using static Wasteland.ModelKit;

namespace Wasteland
{
    /// <summary>
    /// Attack helicopter: a narrow olive fuselage with a stepped tandem cockpit (gunner in front, pilot behind and
    /// higher), twin engine pods, stub wings with rocket pods and missile rails, a chin gun turret, a long tail boom
    /// with fin, stabiliser and tail rotor, and skids. Team colour on the nose band, fuselage stripe, tail band and
    /// rotor tips. Built around +Z forward, hovering at "alt"; returns the main rotor for UnitView to spin.
    /// </summary>
    public static class HelicopterModel
    {
        public static Transform Build(Transform body, Color team, float alt)
        {
            Color olive = new Color(0.29f, 0.32f, 0.2f), belly = new Color(0.2f, 0.22f, 0.15f);
            Color dark = new Color(0.14f, 0.14f, 0.13f), glass = new Color(0.16f, 0.24f, 0.3f);
            Color metal = new Color(0.42f, 0.4f, 0.37f);
            float y = alt;

            // Fuselage: narrow main body, tapered nose, belly.
            Box(body, "Fuselage", new Vector3(0f, y, 0f), new Vector3(0.52f, 0.58f, 1.5f), olive);
            Box(body, "Belly", new Vector3(0f, y - 0.3f, 0.05f), new Vector3(0.46f, 0.12f, 1.4f), belly);
            Box(body, "Nose", new Vector3(0f, y - 0.05f, 0.95f), new Vector3(0.42f, 0.42f, 0.5f), olive, new Vector3(8f, 0f, 0f));
            Box(body, "Nose tip", new Vector3(0f, y - 0.08f, 1.22f), new Vector3(0.3f, 0.28f, 0.2f), olive * 0.9f);
            Box(body, "Nose band", new Vector3(0f, y - 0.05f, 0.75f), new Vector3(0.44f, 0.44f, 0.1f), team);
            for (int s = -1; s <= 1; s += 2)
                Box(body, "Side stripe", new Vector3(s * 0.265f, y - 0.05f, -0.1f), new Vector3(0.02f, 0.1f, 1.2f), team);

            // Tandem cockpit: gunner low in front, pilot higher behind.
            Box(body, "Gunner canopy", new Vector3(0f, y + 0.33f, 0.7f), new Vector3(0.4f, 0.26f, 0.5f), glass, new Vector3(-12f, 0f, 0f));
            Box(body, "Pilot canopy", new Vector3(0f, y + 0.46f, 0.2f), new Vector3(0.42f, 0.32f, 0.5f), glass, new Vector3(-10f, 0f, 0f));
            Box(body, "Canopy frame", new Vector3(0f, y + 0.5f, 0.45f), new Vector3(0.44f, 0.05f, 0.05f), dark);
            Box(body, "Canopy frame", new Vector3(0f, y + 0.62f, -0.05f), new Vector3(0.44f, 0.05f, 0.05f), dark);

            // Engines and rotor mast.
            for (int s = -1; s <= 1; s += 2)
            {
                Cyl(body, "Engine", new Vector3(s * 0.3f, y + 0.36f, -0.3f), 0.26f, 0.75f, olive * 0.9f, new Vector3(90f, 0f, 0f));
                Cyl(body, "Exhaust", new Vector3(s * 0.34f, y + 0.36f, -0.72f), 0.2f, 0.15f, dark, new Vector3(90f, s * 20f, 0f));
            }
            Box(body, "Engine fairing", new Vector3(0f, y + 0.4f, -0.35f), new Vector3(0.36f, 0.22f, 0.8f), olive);
            Cyl(body, "Mast", new Vector3(0f, y + 0.62f, -0.1f), 0.12f, 0.3f, dark);

            // Stub wings with rocket pods and missile rails.
            Box(body, "Stub wing", new Vector3(0f, y + 0.05f, -0.1f), new Vector3(1.6f, 0.06f, 0.36f), olive * 0.95f);
            for (int s = -1; s <= 1; s += 2)
            {
                float px = s * 0.55f;
                Box(body, "Pylon", new Vector3(px, y - 0.05f, -0.1f), new Vector3(0.06f, 0.14f, 0.2f), dark);
                Cyl(body, "Rocket pod", new Vector3(px, y - 0.2f, -0.05f), 0.24f, 0.6f, belly, new Vector3(90f, 0f, 0f));
                Cyl(body, "Pod face", new Vector3(px, y - 0.2f, 0.26f), 0.2f, 0.02f, dark, new Vector3(90f, 0f, 0f));
                Cyl(body, "Pod band", new Vector3(px, y - 0.2f, 0.12f), 0.25f, 0.05f, team, new Vector3(90f, 0f, 0f));
                float rx = s * 0.8f;
                Box(body, "Missile rail", new Vector3(rx, y - 0.02f, -0.1f), new Vector3(0.05f, 0.05f, 0.45f), dark);
                for (int k = -1; k <= 1; k += 2)
                {
                    Cyl(body, "Missile", new Vector3(rx + k * 0.06f, y - 0.09f, -0.05f), 0.07f, 0.55f, new Color(0.75f, 0.74f, 0.68f), new Vector3(90f, 0f, 0f));
                    Part(PrimitiveType.Sphere, body, "Missile tip", new Vector3(rx + k * 0.06f, y - 0.09f, 0.23f), new Vector3(0.07f, 0.07f, 0.1f), new Color(0.75f, 0.2f, 0.15f));
                }
            }

            // Chin gun turret ("Chin gun": the view turns it toward the target).
            var chin = Group(body, "Chin gun", new Vector3(0f, y - 0.33f, 0.95f));
            Part(PrimitiveType.Sphere, chin, "Chin turret", Vector3.zero, Vector3.one * 0.24f, dark);
            Cyl(chin, "Chin gun barrel", new Vector3(0f, -0.03f, 0.3f), 0.06f, 0.55f, metal, new Vector3(90f, 0f, 0f));
            Group(chin, "Muzzle", new Vector3(0f, -0.03f, 0.58f));
            Box(body, "Sensor", new Vector3(0f, y - 0.15f, 1.33f), new Vector3(0.16f, 0.14f, 0.06f), dark);

            // Tail boom, fin, stabiliser, tail rotor.
            Box(body, "Tail boom", new Vector3(0f, y + 0.12f, -1.25f), new Vector3(0.22f, 0.24f, 1.1f), olive);
            Box(body, "Tail boom", new Vector3(0f, y + 0.16f, -2.0f), new Vector3(0.15f, 0.17f, 0.6f), olive * 0.95f);
            Box(body, "Tail band", new Vector3(0f, y + 0.14f, -1.55f), new Vector3(0.24f, 0.26f, 0.12f), team);
            Box(body, "Fin", new Vector3(0f, y + 0.45f, -2.25f), new Vector3(0.05f, 0.55f, 0.32f), olive * 0.9f, new Vector3(-18f, 0f, 0f));
            Box(body, "Stabiliser", new Vector3(0f, y + 0.15f, -2.05f), new Vector3(0.7f, 0.04f, 0.18f), olive * 0.9f);
            var tail = Group(body, "Tail rotor", new Vector3(0.06f, y + 0.5f, -2.3f));
            Box(tail, "Tail blade", Vector3.zero, new Vector3(0.02f, 0.6f, 0.07f), dark);
            Box(tail, "Tail blade", Vector3.zero, new Vector3(0.02f, 0.07f, 0.6f), dark);

            // Skids.
            for (int s = -1; s <= 1; s += 2)
            {
                Box(body, "Skid", new Vector3(s * 0.36f, y - 0.6f, 0.1f), new Vector3(0.05f, 0.05f, 1.3f), dark);
                Box(body, "Skid strut", new Vector3(s * 0.3f, y - 0.47f, 0.45f), new Vector3(0.04f, 0.28f, 0.04f), dark, new Vector3(0f, 0f, s * 20f));
                Box(body, "Skid strut", new Vector3(s * 0.3f, y - 0.47f, -0.25f), new Vector3(0.04f, 0.28f, 0.04f), dark, new Vector3(0f, 0f, s * 20f));
            }

            // Main rotor: hub and four blades with team tips.
            var rotor = Group(body, "Rotor", new Vector3(0f, y + 0.8f, -0.1f));
            Cyl(rotor, "Hub", Vector3.zero, 0.26f, 0.1f, dark);
            for (int i = 0; i < 4; i++)
            {
                var arm = Group(rotor, "Blade arm", Vector3.zero);
                arm.localRotation = Quaternion.Euler(0f, i * 90f, 0f);
                Box(arm, "Blade", new Vector3(0f, 0f, 0.85f), new Vector3(0.16f, 0.025f, 1.6f), dark);
                Box(arm, "Blade tip", new Vector3(0f, 0.002f, 1.6f), new Vector3(0.165f, 0.027f, 0.12f), team);
            }
            return rotor;
        }
    }
}

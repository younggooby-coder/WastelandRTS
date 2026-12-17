using UnityEngine;
using static Wasteland.ModelKit;

namespace Wasteland
{
    /// <summary>
    /// Detailed models for the combat ground units, built under a unit's body transform (+Z forward).
    /// Hook names the view relies on: "Turret" (gun truck, tank: turned to face the target), "Gatling" (scout bike:
    /// spun while firing). All are direct children of the body.
    /// </summary>
    public static class UnitModels
    {
        static readonly Color Dark = new Color(0.16f, 0.15f, 0.14f);
        static readonly Color Metal = new Color(0.42f, 0.4f, 0.37f);
        static readonly Color Tyre = new Color(0.09f, 0.09f, 0.09f);
        static readonly Color Glass = new Color(0.2f, 0.28f, 0.34f);
        static readonly Color Headlamp = new Color(1f, 0.92f, 0.65f);
        static readonly Color Tail = new Color(0.9f, 0.18f, 0.1f);
        static readonly Color Jerry = new Color(0.33f, 0.37f, 0.22f);

        static void Wheel(Transform t, Vector3 p, float dia, float width, bool knobby = false)
        {
            Cyl(t, "Wheel", p, dia, width, Tyre, new Vector3(0f, 0f, 90f));
            Cyl(t, "Hub", p + new Vector3(Mathf.Sign(p.x) * 0.01f, 0f, 0f), dia * 0.45f, width + 0.02f, Metal, new Vector3(0f, 0f, 90f));
            if (knobby)
                for (int i = 0; i < 6; i++)
                {
                    float a = i * 60f;
                    var q = Quaternion.Euler(a, 0f, 0f);
                    Box(t, "Tread", p + q * new Vector3(0f, dia * 0.5f, 0f), new Vector3(width + 0.02f, 0.05f, 0.1f), Tyre * 1.4f, new Vector3(a, 0f, 0f));
                }
        }

        // ---------------- Gun truck ----------------

        /// <summary>A war car: armour-plated sedan with a push bar, roll cage and a twin-gun roof turret ("Turret").</summary>
        public static void GunTruck(Transform body, Color team)
        {
            if (ImportedModel.Available("GunCar")) { GunCar(body, team); return; }
            for (int i = 0; i < 4; i++)
            {
                float x = i % 2 == 0 ? -0.53f : 0.53f, z = i < 2 ? 0.68f : -0.68f;
                Wheel(body, new Vector3(x, 0.3f, z), 0.62f, 0.16f);
                Box(body, "Mudguard", new Vector3(x * 0.98f, 0.62f, z), new Vector3(0.2f, 0.05f, 0.7f), Dark);
            }
            // Body.
            Box(body, "Lower body", new Vector3(0f, 0.52f, 0f), new Vector3(1.05f, 0.34f, 2.1f), team);
            Box(body, "Rocker", new Vector3(0f, 0.38f, 0f), new Vector3(1.08f, 0.08f, 1.3f), Dark);
            Box(body, "Hood", new Vector3(0f, 0.72f, 0.72f), new Vector3(1.0f, 0.08f, 0.62f), team);
            Box(body, "Hood scoop", new Vector3(0f, 0.8f, 0.7f), new Vector3(0.36f, 0.1f, 0.34f), Dark);
            Box(body, "Trunk", new Vector3(0f, 0.72f, -0.82f), new Vector3(1.0f, 0.08f, 0.42f), team);
            // Cabin with armour: slatted windscreen, bolted side plates.
            Box(body, "Cabin", new Vector3(0f, 0.92f, -0.08f), new Vector3(0.9f, 0.34f, 0.82f), Glass);
            var ws = Group(body, "Windscreen", new Vector3(0f, 0.9f, 0.43f));
            ws.localRotation = Quaternion.Euler(-40f, 0f, 0f);
            Box(ws, "Glass", Vector3.zero, new Vector3(0.88f, 0.4f, 0.03f), Glass);
            for (int k = 0; k < 4; k++)
                Box(ws, "Slat", new Vector3(0f, -0.15f + k * 0.1f, 0.02f), new Vector3(0.88f, 0.04f, 0.02f), Metal);
            for (int s = -1; s <= 1; s += 2)
            {
                Box(body, "Side plate", new Vector3(s * 0.465f, 0.9f, -0.08f), new Vector3(0.03f, 0.3f, 0.7f), Metal * 0.9f);
                Box(body, "Vision slit", new Vector3(s * 0.48f, 0.95f, 0.05f), new Vector3(0.01f, 0.04f, 0.35f), Dark);
                for (int r = 0; r < 3; r++)
                    Part(PrimitiveType.Sphere, body, "Rivet", new Vector3(s * 0.485f, 0.8f, -0.35f + r * 0.27f), Vector3.one * 0.04f, Dark);
                Cyl(body, "Exhaust", new Vector3(s * 0.56f, 0.42f, -0.6f), 0.07f, 0.5f, Metal, new Vector3(90f, 0f, 0f));
            }
            Box(body, "Rear window", new Vector3(0f, 0.9f, -0.58f), new Vector3(0.88f, 0.36f, 0.04f), Metal * 0.85f, new Vector3(40f, 0f, 0f));
            Box(body, "Roof", new Vector3(0f, 1.1f, -0.08f), new Vector3(0.94f, 0.06f, 0.84f), team * 0.9f);
            // Roll cage over the roof.
            for (int s = -1; s <= 1; s += 2)
                Strut(body, "Roll bar", new Vector3(s * 0.43f, 1.12f, 0.3f), new Vector3(s * 0.4f, 1.12f, -0.5f), 0.04f, Dark);
            // Front: push bar, caged headlights, grille. Rear: spare tyre, jerry cans, tail lights.
            Box(body, "Grille", new Vector3(0f, 0.56f, 1.06f), new Vector3(0.5f, 0.14f, 0.03f), Dark);
            for (int s = -1; s <= 1; s += 2)
            {
                Box(body, "Headlight", new Vector3(s * 0.36f, 0.6f, 1.06f), new Vector3(0.2f, 0.08f, 0.03f), Headlamp);
                Box(body, "Lamp cage", new Vector3(s * 0.36f, 0.6f, 1.09f), new Vector3(0.22f, 0.02f, 0.02f), Dark);
                Box(body, "Tail light", new Vector3(s * 0.38f, 0.6f, -1.06f), new Vector3(0.2f, 0.08f, 0.03f), Tail);
                Strut(body, "Push bar", new Vector3(s * 0.5f, 0.35f, 1.12f), new Vector3(s * 0.15f, 0.62f, 1.25f), 0.06f, Metal);
            }
            Box(body, "Push bar", new Vector3(0f, 0.38f, 1.2f), new Vector3(1.12f, 0.1f, 0.08f), Metal);
            Box(body, "Rear bumper", new Vector3(0f, 0.4f, -1.1f), new Vector3(1.12f, 0.1f, 0.08f), Metal);
            Cyl(body, "Spare tyre", new Vector3(0f, 0.86f, -0.85f), 0.5f, 0.14f, Tyre);
            Box(body, "Jerry can", new Vector3(-0.38f, 0.88f, -0.92f), new Vector3(0.18f, 0.24f, 0.12f), Jerry);
            Box(body, "Jerry can", new Vector3(0.38f, 0.88f, -0.92f), new Vector3(0.18f, 0.24f, 0.12f), Jerry);
            Box(body, "Door stripe", new Vector3(0f, 0.55f, 0f), new Vector3(1.07f, 0.07f, 1.0f), Hazard * 0.85f);

            // Roof turret: ring fixed, the rest turns.
            Cyl(body, "Turret ring", new Vector3(0f, 1.16f, -0.1f), 0.58f, 0.08f, Metal);
            var turret = Group(body, "Turret", new Vector3(0f, 1.2f, -0.1f));
            Cyl(turret, "Housing", new Vector3(0f, 0.06f, 0f), 0.48f, 0.14f, team * 0.8f);
            Box(turret, "Gun block", new Vector3(0f, 0.2f, 0.05f), new Vector3(0.34f, 0.18f, 0.42f), Metal);
            Box(turret, "Shield", new Vector3(0f, 0.24f, 0.27f), new Vector3(0.36f, 0.3f, 0.04f), Metal * 0.9f);
            for (int s = -1; s <= 1; s += 2)
                Box(turret, "Shield wing", new Vector3(s * 0.25f, 0.24f, 0.22f), new Vector3(0.18f, 0.28f, 0.04f), Metal * 0.85f, new Vector3(0f, -s * 30f, 0f));
            Box(turret, "Shield stripe", new Vector3(0f, 0.36f, 0.295f), new Vector3(0.36f, 0.05f, 0.01f), team);
            for (int s = -1; s <= 1; s += 2)
            {
                Cyl(turret, "Barrel", new Vector3(s * 0.08f, 0.22f, 0.6f), 0.07f, 0.66f, Dark, new Vector3(90f, 0f, 0f));
                Cyl(turret, "Muzzle ring", new Vector3(s * 0.08f, 0.22f, 0.94f), 0.1f, 0.08f, Dark, new Vector3(90f, 0f, 0f));
            }
            Group(turret, "Muzzle", new Vector3(0f, 0.22f, 0.98f));   // between the twin barrel tips
            Box(turret, "Ammo box", new Vector3(0.26f, 0.15f, -0.05f), new Vector3(0.14f, 0.16f, 0.22f), Jerry);
            Box(turret, "Handles", new Vector3(0f, 0.2f, -0.2f), new Vector3(0.3f, 0.04f, 0.04f), Dark);
        }

        /// <summary>
        /// The Blender gun car (Art/GunTruck.blend): a scrap-armoured fastback with a roof Gatling. Its "Turret" turns
        /// to the target, the barrel cluster ("Gatling") spins while firing, and "Muzzle" sits at the barrel tips.
        /// </summary>
        static void GunCar(Transform body, Color team)
        {
            var root = ImportedModel.Spawn("GunCar", body, 0.5f, 90f);
            var pivot = ImportedModel.FindDeep(root, "Turret");
            var barrels = ImportedModel.FindDeep(root, "Barrels");
            var ring = ImportedModel.FindDeep(root, "Muzzle");
            if (ring != null) ring.name = "Muzzle ring";
            var turret = ImportedModel.Regroup(pivot, body, "Turret");
            var gatling = ImportedModel.Regroup(barrels, turret, "Gatling");
            ImportedModel.Finish("GunCar", team, new[] { root, turret, gatling });
            // Muzzle: at the front of the barrel cluster, on its spin axis.
            var merged = gatling.Find("Merged");
            float front = merged != null ? merged.GetComponent<MeshFilter>().sharedMesh.bounds.max.z : 0.6f;
            var muzzle = new GameObject("Muzzle").transform;
            muzzle.SetParent(turret, false);
            muzzle.position = gatling.TransformPoint(new Vector3(0f, 0f, front + 0.05f));
        }

        /// <summary>
        /// The Blender tank (Art/Tank.blend): a scrap-armoured SUV on tracks with a spiked plough and a riveted roof
        /// turret with a stubby cannon. "Turret" turns to the target (it clears everything on the hull all the way
        /// round); "Muzzle" is at the muzzle brake.
        /// </summary>
        static void ImportedTank(Transform body, Color team)
        {
            var root = ImportedModel.Spawn("Tank", body, 1f, 0f);
            var pivot = ImportedModel.FindDeep(root, "TK_TurretTmp") ?? ImportedModel.FindDeep(root, "Turret");
            var muzzle = ImportedModel.FindDeep(root, "TK_MuzzleTmp") ?? ImportedModel.FindDeep(root, "Muzzle");
            if (muzzle != null) muzzle.name = "Muzzle";
            var turret = ImportedModel.Regroup(pivot, body, "Turret");
            ImportedModel.Finish("Tank", team, new[] { root, turret });
        }

        // ---------------- Bikes ----------------

        /// <summary>A rugged dirt bike: knobby tyres, long-travel forks, armoured tank and fairing, side bags.</summary>
        static void DirtBike(Transform body, Color team)
        {
            Wheel(body, new Vector3(0f, 0.32f, 0.62f), 0.64f, 0.13f, true);
            Wheel(body, new Vector3(0f, 0.32f, -0.6f), 0.64f, 0.15f, true);
            Box(body, "Frame", new Vector3(0f, 0.5f, 0f), new Vector3(0.26f, 0.18f, 1.05f), Dark);
            Box(body, "Engine", new Vector3(0f, 0.42f, -0.05f), new Vector3(0.36f, 0.28f, 0.45f), Metal * 0.8f);
            for (int k = 0; k < 3; k++)
                Box(body, "Cooling fin", new Vector3(0f, 0.36f + k * 0.08f, 0.19f), new Vector3(0.4f, 0.02f, 0.08f), Metal);
            Box(body, "Fuel tank", new Vector3(0f, 0.72f, 0.2f), new Vector3(0.36f, 0.2f, 0.46f), team);
            Box(body, "Tank stripe", new Vector3(0f, 0.83f, 0.2f), new Vector3(0.1f, 0.02f, 0.46f), Hazard);
            Box(body, "Fairing", new Vector3(0f, 0.82f, 0.52f), new Vector3(0.42f, 0.3f, 0.12f), team * 0.8f, new Vector3(-25f, 0f, 0f));
            Box(body, "Headlight", new Vector3(0f, 0.82f, 0.6f), new Vector3(0.16f, 0.1f, 0.03f), Headlamp, new Vector3(-25f, 0f, 0f));
            for (int s = -1; s <= 1; s += 2)
            {
                Box(body, "Fork", new Vector3(s * 0.11f, 0.56f, 0.6f), new Vector3(0.06f, 0.55f, 0.06f), OffWhite * 0.8f, new Vector3(20f, 0f, 0f));
                Box(body, "Shock", new Vector3(s * 0.1f, 0.55f, -0.42f), new Vector3(0.05f, 0.35f, 0.05f), Hazard * 0.8f, new Vector3(-30f, 0f, 0f));
                Box(body, "Side bag", new Vector3(s * 0.2f, 0.6f, -0.5f), new Vector3(0.12f, 0.2f, 0.3f), Jerry * 0.9f);
            }
            Box(body, "Handlebars", new Vector3(0f, 0.93f, 0.4f), new Vector3(0.62f, 0.05f, 0.05f), Dark);
            Box(body, "Seat", new Vector3(0f, 0.68f, -0.25f), new Vector3(0.28f, 0.08f, 0.42f), Dark);
            Box(body, "Rear fender", new Vector3(0f, 0.64f, -0.66f), new Vector3(0.24f, 0.05f, 0.42f), team * 0.8f, new Vector3(-12f, 0f, 0f));
            Box(body, "Plate", new Vector3(0f, 0.6f, -0.88f), new Vector3(0.18f, 0.12f, 0.02f), OffWhite);
            Cyl(body, "Exhaust", new Vector3(0.21f, 0.5f, -0.45f), 0.09f, 0.5f, Metal, new Vector3(80f, 0f, 0f));
        }

        /// <summary>An armoured rider leaning into the bars: shoulder pads, backpack with a whip antenna and pennant, goggles.</summary>
        static void Rider(Transform body, Color team, Color armour, Color visor, float z)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                Box(body, "Thigh", new Vector3(0.17f * s, 0.66f, z - 0.1f), new Vector3(0.14f, 0.15f, 0.4f), team * 0.8f);
                Box(body, "Shin", new Vector3(0.21f * s, 0.48f, z + 0.08f), new Vector3(0.13f, 0.3f, 0.14f), Dark * 1.5f);
                Box(body, "Knee pad", new Vector3(0.22f * s, 0.62f, z + 0.12f), new Vector3(0.12f, 0.12f, 0.06f), armour);
                Part(PrimitiveType.Sphere, body, "Shoulder pad", new Vector3(0.29f * s, 1.25f, z - 0.1f), new Vector3(0.27f, 0.2f, 0.3f), team);
                Box(body, "Arm", new Vector3(0.25f * s, 1.06f, z + 0.14f), new Vector3(0.11f, 0.11f, 0.42f), team * 0.8f, new Vector3(35f, 0f, 0f));
                Box(body, "Glove", new Vector3(0.27f * s, 0.95f, z + 0.36f), new Vector3(0.1f, 0.08f, 0.1f), Dark);
            }
            Box(body, "Torso", new Vector3(0f, 1.04f, z - 0.15f), new Vector3(0.42f, 0.42f, 0.3f), team, new Vector3(20f, 0f, 0f));
            Box(body, "Chest plate", new Vector3(0f, 1.08f, z), new Vector3(0.34f, 0.28f, 0.06f), armour, new Vector3(20f, 0f, 0f));
            Box(body, "Ammo belt", new Vector3(0f, 1.06f, z + 0.035f), new Vector3(0.36f, 0.05f, 0.02f), Hazard * 0.8f, new Vector3(20f, 0f, 35f));
            Box(body, "Backpack", new Vector3(0f, 1.12f, z - 0.36f), new Vector3(0.36f, 0.34f, 0.18f), Dark, new Vector3(20f, 0f, 0f));
            Strut(body, "Antenna", new Vector3(0.12f, 1.25f, z - 0.42f), new Vector3(0.15f, 1.75f, z - 0.58f), 0.03f, Dark);
            Part(PrimitiveType.Sphere, body, "Helmet", new Vector3(0f, 1.42f, z - 0.02f), new Vector3(0.28f, 0.29f, 0.31f), armour);
            Box(body, "Helmet ridge", new Vector3(0f, 1.55f, z - 0.03f), new Vector3(0.05f, 0.05f, 0.3f), team);
            Box(body, "Goggles", new Vector3(0f, 1.43f, z + 0.13f), new Vector3(0.22f, 0.07f, 0.05f), visor);
        }

        /// <summary>Scout bike: dirt bike, rider, and a six-barrel Gatling under the front ("Gatling", spun by the view).</summary>
        public static void ScoutBike(Transform body, Color team)
        {
            // Built at a natural size, then scaled down so the bike stays smaller than the trucks (sim radius 0.5).
            const float k = 0.7f;
            var frame = Group(body, "Frame", Vector3.zero);
            frame.localScale = Vector3.one * k;
            DirtBike(frame, team);
            // The Gatling is a direct child of the body (the view finds and spins it), scaled to match.
            var gatling = Group(body, "Gatling", new Vector3(0f, 0.58f, 0.86f) * k);
            gatling.localScale = Vector3.one * k;
            Cyl(gatling, "Housing", new Vector3(0f, 0f, -0.06f), 0.2f, 0.22f, Dark, new Vector3(90f, 0f, 0f));
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f;
                Cyl(gatling, "Barrel", new Vector3(Mathf.Cos(a) * 0.055f, Mathf.Sin(a) * 0.055f, 0.26f), 0.035f, 0.52f, Metal * 0.7f, new Vector3(90f, 0f, 0f));
            }
            Cyl(gatling, "Barrel clamp", new Vector3(0f, 0f, 0.2f), 0.17f, 0.03f, Dark, new Vector3(90f, 0f, 0f));
            Cyl(gatling, "Muzzle ring", new Vector3(0f, 0f, 0.48f), 0.17f, 0.03f, Dark, new Vector3(90f, 0f, 0f));
            Group(gatling, "Muzzle", new Vector3(0f, 0f, 0.53f));   // on the spin axis at the barrel tips
            Box(frame, "Gun mount", new Vector3(0f, 0.6f, 0.72f), new Vector3(0.1f, 0.14f, 0.16f), Dark);
            Box(frame, "Ammo box", new Vector3(0.21f, 0.52f, 0.58f), new Vector3(0.13f, 0.18f, 0.24f), Jerry);
            Strut(frame, "Ammo feed", new Vector3(0.18f, 0.56f, 0.66f), new Vector3(0.05f, 0.6f, 0.8f), 0.05f, Hazard * 0.8f);
            Rider(frame, team, new Color(0.42f, 0.4f, 0.37f), new Color(0.95f, 0.22f, 0.15f), 0f);
        }

        /// <summary>
        /// Flame bike: an armoured trike-bike in white and team colour with glowing strips, twin hazard-banded fuel
        /// tanks feeding a flamethrower low under the nose (with a pilot flame), spiked wheel guards and a heat shield.
        /// </summary>
        public static void FlameBike(Transform body, Color team)
        {
            // Scaled down so the trike stays smaller than the trucks (sim radius 0.6).
            var frame = Group(body, "Frame", Vector3.zero);
            frame.localScale = Vector3.one * 0.8f;
            Color white = new Color(0.78f, 0.78f, 0.75f);
            Color glow = new Color(0.35f, 0.9f, 1f);
            Color fuel = new Color(0.78f, 0.3f, 0.12f);

            for (int i = 0; i < 2; i++)
            {
                float z = i == 0 ? 0.66f : -0.62f;
                Wheel(frame, new Vector3(0f, 0.34f, z), 0.68f, 0.16f, true);
                GlowPart(PrimitiveType.Cylinder, frame, "Hub light", new Vector3(0f, 0.34f, z), new Vector3(0.2f, 0.09f, 0.2f), glow).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                Box(frame, "Wheel guard", new Vector3(0f, 0.72f, z), new Vector3(0.26f, 0.05f, 0.5f), team * 0.8f, new Vector3(i == 0 ? -10f : 10f, 0f, 0f));
                for (int k = -1; k <= 1; k += 2)
                    Box(frame, "Guard spike", new Vector3(0f, 0.76f, z + k * 0.24f), new Vector3(0.04f, 0.12f, 0.04f), Metal, new Vector3(k * 40f, 0f, 0f));
            }
            Box(frame, "Chassis", new Vector3(0f, 0.52f, 0f), new Vector3(0.42f, 0.26f, 1.2f), white);
            for (int s = -1; s <= 1; s += 2)
            {
                Box(frame, "Side armour", new Vector3(s * 0.25f, 0.56f, 0.05f), new Vector3(0.07f, 0.3f, 0.95f), team);
                GlowPart(PrimitiveType.Cube, frame, "Light strip", new Vector3(s * 0.29f, 0.6f, 0.05f), new Vector3(0.02f, 0.04f, 0.8f), glow);
            }
            Box(frame, "Nose fairing", new Vector3(0f, 0.74f, 0.56f), new Vector3(0.46f, 0.3f, 0.42f), team, new Vector3(-15f, 0f, 0f));
            Box(frame, "Heat shield", new Vector3(0f, 0.6f, 0.86f), new Vector3(0.34f, 0.16f, 0.05f), Metal * 0.8f, new Vector3(-30f, 0f, 0f));
            Box(frame, "Windscreen", new Vector3(0f, 0.95f, 0.47f), new Vector3(0.36f, 0.18f, 0.04f), Glass, new Vector3(-35f, 0f, 0f));
            Box(frame, "Handlebars", new Vector3(0f, 0.93f, 0.36f), new Vector3(0.62f, 0.05f, 0.05f), Dark);
            Box(frame, "Seat", new Vector3(0f, 0.72f, -0.22f), new Vector3(0.3f, 0.08f, 0.45f), Dark);
            // Fuel tanks with hazard bands, gauges, and a feed line forward.
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * 0.15f;
                Cyl(frame, "Fuel tank", new Vector3(x, 0.82f, -0.58f), 0.2f, 0.48f, fuel, new Vector3(90f, 0f, 0f));
                Cyl(frame, "Tank band", new Vector3(x, 0.82f, -0.5f), 0.21f, 0.05f, Hazard, new Vector3(90f, 0f, 0f));
                Cyl(frame, "Tank cap", new Vector3(x, 0.82f, -0.83f), 0.12f, 0.04f, Metal, new Vector3(90f, 0f, 0f));
                Cyl(frame, "Gauge", new Vector3(x, 0.93f, -0.62f), 0.07f, 0.03f, OffWhite);
            }
            Box(frame, "Tank strap", new Vector3(0f, 0.82f, -0.66f), new Vector3(0.44f, 0.04f, 0.05f), Dark);
            Box(frame, "Fuel line", new Vector3(0.16f, 0.48f, 0.1f), new Vector3(0.05f, 0.05f, 1.1f), fuel);
            Strut(frame, "Fuel line", new Vector3(0.16f, 0.48f, 0.65f), new Vector3(0.05f, 0.56f, 0.88f), 0.05f, fuel);
            // Flamethrower low under the nose: barrel, flared tip, pilot flame.
            Cyl(frame, "Flamer barrel", new Vector3(0f, 0.56f, 0.98f), 0.12f, 0.52f, Metal, new Vector3(90f, 0f, 0f));
            Cyl(frame, "Barrel band", new Vector3(0f, 0.56f, 0.9f), 0.15f, 0.05f, Dark, new Vector3(90f, 0f, 0f));
            Cyl(frame, "Flamer tip", new Vector3(0f, 0.56f, 1.24f), 0.2f, 0.1f, Dark, new Vector3(90f, 0f, 0f));
            Group(frame, "Muzzle", new Vector3(0f, 0.56f, 1.34f));   // where the flame jet starts
            GlowPart(PrimitiveType.Sphere, frame, "Pilot flame", new Vector3(0f, 0.53f, 1.32f), new Vector3(0.09f, 0.07f, 0.11f), new Color(1f, 0.6f, 0.15f));
            Rider(frame, team, white, glow, -0.05f);
        }

        // ---------------- Tank ----------------

        /// <summary>
        /// Tank: a heavy armoured war-truck: six big wheels under riveted skirts, a ram, an armoured cab, tool racks,
        /// and a big turret on a riser over the rear deck ("Turret": cannon with muzzle brake, smoke launchers,
        /// commander's cupola with a machine gun, antenna).
        /// </summary>
        public static void Tank(Transform body, Color team)
        {
            if (ImportedModel.Available("Tank")) { ImportedTank(body, team); return; }
            const float S = 1.1f;   // the old model's scale
            TankHull(body, team, true);
            BuildCannonTurret(body, team, S);
        }

        static readonly Color TrackLink = new Color(0.12f, 0.115f, 0.11f);

        /// <summary>
        /// One caterpillar track along a side (x = its centre): a belt of links round a front drive sprocket and a rear
        /// idler, five road wheels on the ground run, two return rollers under the top run, cleats on every link.
        /// </summary>
        static void Track(Transform hull, float x)
        {
            const float W = 0.28f, endZ = 1.08f, endY = 0.36f, endDia = 0.7f;
            float side = Mathf.Sign(x);
            var euler = new Vector3(0f, 0f, 90f);
            // Belt: ground run, top run and the two wrapped ends.
            Box(hull, "Track ground run", new Vector3(x, 0.04f, 0f), new Vector3(W, 0.08f, endZ * 2f), TrackLink);
            Box(hull, "Track top run", new Vector3(x, 0.68f, 0f), new Vector3(W, 0.07f, endZ * 2f), TrackLink);
            Cyl(hull, "Track front", new Vector3(x, endY, endZ), endDia, W, TrackLink, euler);
            Cyl(hull, "Track rear", new Vector3(x, endY, -endZ), endDia, W, TrackLink, euler);
            // Cleats across the links, top and bottom, and round the ends.
            for (int i = 0; i <= 14; i++)
            {
                float z = -endZ + i * (endZ * 2f / 14f);
                Box(hull, "Cleat", new Vector3(x, -0.005f, z), new Vector3(W + 0.02f, 0.03f, 0.05f), TrackLink * 1.5f);
                Box(hull, "Cleat", new Vector3(x, 0.725f, z), new Vector3(W + 0.02f, 0.03f, 0.05f), TrackLink * 1.5f);
            }
            for (int end = -1; end <= 1; end += 2)
                for (int k = 1; k < 6; k++)
                {
                    float a = -90f + k * 30f; // round the outside of the end, from bottom to top
                    var dir = new Vector3(0f, Mathf.Sin(a * Mathf.Deg2Rad), Mathf.Cos(a * Mathf.Deg2Rad) * end);
                    var at = new Vector3(x, endY, endZ * end) + dir * (endDia * 0.5f + 0.005f);
                    Box(hull, "Cleat", at, new Vector3(W + 0.02f, 0.03f, 0.05f), TrackLink * 1.5f, new Vector3(-a * end, 0f, 0f));
                }
            // Wheels on the outer face of the belt: sprocket (toothed) in front, idler behind, road wheels between.
            float face = x + side * (W * 0.5f + 0.01f);
            Cyl(hull, "Drive sprocket", new Vector3(face, endY, endZ), 0.5f, 0.05f, Metal, euler);
            for (int t = 0; t < 8; t++)
            {
                float a = t * 45f;
                var q = Quaternion.Euler(a, 0f, 0f);
                Box(hull, "Sprocket tooth", new Vector3(face, endY, endZ) + q * new Vector3(0f, 0.27f, 0f), new Vector3(0.05f, 0.08f, 0.06f), Metal * 0.8f, new Vector3(a, 0f, 0f));
            }
            Cyl(hull, "Idler", new Vector3(face, endY, -endZ), 0.48f, 0.05f, Metal * 0.9f, euler);
            for (int i = 0; i < 5; i++)
            {
                float z = -0.76f + i * 0.38f;
                Cyl(hull, "Road wheel", new Vector3(face, 0.26f, z), 0.4f, 0.05f, Metal * 0.85f, euler);
                Cyl(hull, "Road wheel hub", new Vector3(face + side * 0.03f, 0.26f, z), 0.14f, 0.03f, Dark, euler);
            }
            for (int i = 0; i < 2; i++)
                Cyl(hull, "Return roller", new Vector3(face, 0.58f, -0.4f + i * 0.8f), 0.14f, 0.05f, Dark, euler);
        }

        /// <summary>The tank's armoured war-truck hull (scaled 1.1), up to and including the turret riser.</summary>
        static Transform TankHull(Transform body, Color team, bool jerryCans)
        {
            const float S = 1.1f;
            var hull = Group(body, "Hull", Vector3.zero);
            hull.localScale = Vector3.one * S;
            for (int s = -1; s <= 1; s += 2) Track(hull, s * 0.72f);
            Box(hull, "Hull", new Vector3(0f, 0.72f, 0f), new Vector3(1.3f, 0.5f, 2.4f), team);
            Box(hull, "Belly", new Vector3(0f, 0.48f, 0f), new Vector3(1.1f, 0.12f, 2.2f), Dark);
            for (int s = -1; s <= 1; s += 2)
            {
                Box(hull, "Fender", new Vector3(s * 0.74f, 0.87f, 0f), new Vector3(0.26f, 0.1f, 2.4f), team * 0.8f);
                // A short skirt over the top run, so the tracks and road wheels show underneath.
                Box(hull, "Skirt", new Vector3(s * 0.88f, 0.76f, 0f), new Vector3(0.04f, 0.14f, 2.2f), team * 0.7f);
                for (int r = 0; r < 5; r++)
                    Part(PrimitiveType.Sphere, hull, "Rivet", new Vector3(s * 0.905f, 0.76f, -0.9f + r * 0.45f), Vector3.one * 0.05f, Dark);
                Box(hull, "Tool rack", new Vector3(s * 0.66f, 1.02f, -0.75f), new Vector3(0.06f, 0.18f, 0.7f), Dark);
                Box(hull, "Shovel", new Vector3(s * 0.7f, 1.06f, -0.8f), new Vector3(0.03f, 0.06f, 0.6f), Wood);
                Cyl(hull, "Exhaust stack", new Vector3(s * 0.55f, 1.35f, -1.05f), 0.1f, 0.6f, Metal * 0.8f);
                Box(hull, "Headlight", new Vector3(s * 0.45f, 1.1f, 1.18f), new Vector3(0.14f, 0.1f, 0.04f), Headlamp);
            }
            // Front: hood, sloped glacis with grille slits, spiked ram.
            Box(hull, "Hood", new Vector3(0f, 1.02f, 0.88f), new Vector3(1.2f, 0.14f, 0.66f), team);
            Box(hull, "Glacis", new Vector3(0f, 0.82f, 1.22f), new Vector3(1.26f, 0.42f, 0.08f), Metal, new Vector3(-30f, 0f, 0f));
            for (int i = 0; i < 3; i++)
                Box(hull, "Grille slit", new Vector3(0f, 0.74f + i * 0.09f, 1.27f), new Vector3(0.7f, 0.03f, 0.03f), Dark, new Vector3(-30f, 0f, 0f));
            Box(hull, "Ram", new Vector3(0f, 0.52f, 1.33f), new Vector3(1.5f, 0.18f, 0.14f), Metal);
            for (int i = 0; i < 4; i++)
                Box(hull, "Ram spike", new Vector3(-0.6f + i * 0.4f, 0.52f, 1.45f), new Vector3(0.06f, 0.06f, 0.18f), Metal * 1.2f);
            Box(hull, "Hazard", new Vector3(0f, 0.64f, 1.34f), new Vector3(1.5f, 0.05f, 0.12f), Hazard);
            // Armoured cab.
            Box(hull, "Cab", new Vector3(0f, 1.28f, 0.33f), new Vector3(1.15f, 0.5f, 0.6f), team);
            Box(hull, "Vision slit", new Vector3(0f, 1.36f, 0.635f), new Vector3(0.9f, 0.07f, 0.03f), Dark);
            Box(hull, "Cab roof", new Vector3(0f, 1.55f, 0.3f), new Vector3(1.1f, 0.05f, 0.56f), team * 0.8f);
            Box(hull, "Periscope", new Vector3(-0.3f, 1.62f, 0.45f), new Vector3(0.14f, 0.1f, 0.1f), Dark);
            // Rear deck: jerry cans and a spare wheel; the turret riser.
            Box(hull, "Rear deck", new Vector3(0f, 1.05f, -0.62f), new Vector3(1.3f, 0.18f, 1.1f), team * 0.8f);
            if (jerryCans)
                for (int i = 0; i < 3; i++)
                    Box(hull, "Jerry can", new Vector3(-0.35f + i * 0.35f, 0.82f, -1.25f), new Vector3(0.22f, 0.3f, 0.12f), Jerry);
            Cyl(hull, "Turret ring", new Vector3(0f, 1.18f, -0.55f), 1.0f, 0.12f, Metal);
            Cyl(hull, "Turret riser", new Vector3(0f, 1.3f, -0.55f), 0.8f, 0.24f, Metal * 0.8f);
            return hull;
        }

        static void BuildCannonTurret(Transform body, Color team, float S)
        {
            // Turret (direct child of the body so the view can turn it; positions scaled to match the hull).
            var turret = Group(body, "Turret", new Vector3(0f, 1.42f * S, -0.55f * S));
            var t = Group(turret, "Turret body", Vector3.zero);
            t.localScale = Vector3.one * S;
            Box(t, "Turret", new Vector3(0f, 0.2f, 0f), new Vector3(0.95f, 0.42f, 1.05f), team * 0.85f);
            Box(t, "Turret cheek", new Vector3(0f, 0.2f, 0.5f), new Vector3(0.8f, 0.36f, 0.2f), team * 0.8f, new Vector3(-20f, 0f, 0f));
            Box(t, "Bustle", new Vector3(0f, 0.2f, -0.62f), new Vector3(0.8f, 0.3f, 0.25f), team * 0.75f);
            Box(t, "Turret stripe", new Vector3(0f, 0.3f, 0f), new Vector3(0.97f, 0.08f, 0.9f), Hazard * 0.85f);
            Box(t, "Mantlet", new Vector3(0f, 0.22f, 0.6f), new Vector3(0.5f, 0.32f, 0.14f), Metal, new Vector3(15f, 0f, 0f));
            Cyl(t, "Barrel", new Vector3(0f, 0.28f, 1.35f), 0.17f, 1.6f, Metal, new Vector3(90f, 0f, 0f));
            Cyl(t, "Barrel sleeve", new Vector3(0f, 0.28f, 0.85f), 0.22f, 0.4f, Metal * 0.85f, new Vector3(90f, 0f, 0f));
            Box(t, "Muzzle brake", new Vector3(0f, 0.28f, 2.15f), new Vector3(0.28f, 0.18f, 0.22f), Dark);
            Group(t, "Muzzle", new Vector3(0f, 0.28f, 2.27f));
            for (int s = -1; s <= 1; s += 2)
                for (int k = 0; k < 2; k++)
                    Cyl(t, "Smoke launcher", new Vector3(s * 0.5f, 0.32f + k * 0.1f, 0.35f), 0.08f, 0.2f, Dark, new Vector3(60f, s * 30f, 0f));
            // Commander's cupola with a machine gun, hatch and antenna.
            Cyl(t, "Cupola", new Vector3(0.24f, 0.47f, -0.15f), 0.34f, 0.14f, team * 0.8f);
            Cyl(t, "Hatch", new Vector3(0.24f, 0.55f, -0.15f), 0.3f, 0.03f, Dark);
            Cyl(t, "Cupola gun", new Vector3(0.24f, 0.6f, 0.15f), 0.05f, 0.5f, Dark, new Vector3(90f, 0f, 0f));
            Strut(t, "Antenna", new Vector3(-0.35f, 0.4f, -0.5f), new Vector3(-0.4f, 1.4f, -0.7f), 0.025f, Dark);
            Box(t, "Antenna pennant", new Vector3(-0.4f, 1.32f, -0.78f), new Vector3(0.02f, 0.1f, 0.16f), team);
        }

        // ---------------- Mechanic ----------------

        static readonly Color RepairGreen = new Color(0.35f, 0.85f, 0.4f);

        /// <summary>
        /// Mechanic: a small armoured service truck. Team cab with a slatted windscreen, green-cross emblems, an amber
        /// beacon ("Beacon light", flashed by the view), a rear deck with toolboxes, spare wheel, jerry cans and gas
        /// bottles, and a welding arm on a turntable ("Turret", turned toward the unit it repairs) with a glowing green
        /// torch; "Muzzle" sits at the torch tip, where the repair beam starts.
        /// </summary>
        public static void Mechanic(Transform body, Color team)
        {
            for (int i = 0; i < 4; i++)
            {
                float x = i % 2 == 0 ? -0.42f : 0.42f, z = i < 2 ? 0.55f : -0.55f;
                Wheel(body, new Vector3(x, 0.25f, z), 0.5f, 0.14f);
                Box(body, "Mudguard", new Vector3(x * 0.98f, 0.52f, z), new Vector3(0.16f, 0.04f, 0.56f), Dark);
            }
            Box(body, "Chassis", new Vector3(0f, 0.38f, 0f), new Vector3(0.78f, 0.14f, 1.7f), Dark);
            // Cab.
            Box(body, "Cab", new Vector3(0f, 0.72f, 0.48f), new Vector3(0.82f, 0.56f, 0.6f), team);
            Box(body, "Cab roof", new Vector3(0f, 1.02f, 0.46f), new Vector3(0.84f, 0.05f, 0.56f), team * 0.85f);
            var ws = Group(body, "Windscreen", new Vector3(0f, 0.84f, 0.79f));
            ws.localRotation = Quaternion.Euler(-15f, 0f, 0f);
            Box(ws, "Glass", Vector3.zero, new Vector3(0.7f, 0.24f, 0.03f), Glass);
            for (int k = 0; k < 3; k++)
                Box(ws, "Slat", new Vector3(0f, -0.08f + k * 0.08f, 0.02f), new Vector3(0.7f, 0.03f, 0.02f), Metal);
            Box(body, "Grille", new Vector3(0f, 0.55f, 0.79f), new Vector3(0.5f, 0.16f, 0.03f), Dark);
            for (int s = -1; s <= 1; s += 2)
            {
                Box(body, "Headlight", new Vector3(s * 0.3f, 0.6f, 0.8f), new Vector3(0.14f, 0.07f, 0.03f), Headlamp);
                // Door emblem: white plate with a green cross.
                Box(body, "Emblem", new Vector3(s * 0.415f, 0.72f, 0.45f), new Vector3(0.02f, 0.26f, 0.26f), OffWhite);
                Box(body, "Cross", new Vector3(s * 0.425f, 0.72f, 0.45f), new Vector3(0.02f, 0.2f, 0.06f), RepairGreen);
                Box(body, "Cross", new Vector3(s * 0.425f, 0.72f, 0.45f), new Vector3(0.02f, 0.06f, 0.2f), RepairGreen);
                Strut(body, "Push bar", new Vector3(s * 0.38f, 0.3f, 0.86f), new Vector3(s * 0.12f, 0.6f, 0.92f), 0.05f, Metal);
            }
            Box(body, "Bumper", new Vector3(0f, 0.34f, 0.88f), new Vector3(0.9f, 0.08f, 0.08f), Metal);
            // Roof: emblem plate and the amber beacon.
            Box(body, "Roof plate", new Vector3(0f, 1.05f, 0.42f), new Vector3(0.4f, 0.02f, 0.4f), OffWhite);
            Box(body, "Roof cross", new Vector3(0f, 1.065f, 0.42f), new Vector3(0.3f, 0.02f, 0.09f), RepairGreen);
            Box(body, "Roof cross", new Vector3(0f, 1.065f, 0.42f), new Vector3(0.09f, 0.02f, 0.3f), RepairGreen);
            Cyl(body, "Beacon base", new Vector3(-0.28f, 1.07f, 0.66f), 0.14f, 0.05f, Dark);
            var beacon = GlowPart(PrimitiveType.Cylinder, body, "Beacon light", new Vector3(-0.28f, 1.15f, 0.66f), new Vector3(0.12f, 0.06f, 0.12f), new Color(1f, 0.62f, 0.12f));
            beacon.name = "Beacon light";
            // Rear deck.
            Box(body, "Deck", new Vector3(0f, 0.5f, -0.38f), new Vector3(0.86f, 0.1f, 0.96f), team * 0.75f);
            Box(body, "Deck stripe", new Vector3(0f, 0.5f, -0.87f), new Vector3(0.86f, 0.1f, 0.02f), Hazard);
            for (int s = -1; s <= 1; s += 2)
            {
                Box(body, "Toolbox", new Vector3(s * 0.32f, 0.65f, -0.5f), new Vector3(0.2f, 0.2f, 0.55f), new Color(0.7f, 0.18f, 0.14f));
                Box(body, "Toolbox lid", new Vector3(s * 0.32f, 0.76f, -0.5f), new Vector3(0.21f, 0.02f, 0.56f), Dark);
            }
            Cyl(body, "Spare wheel", new Vector3(0f, 0.72f, -0.84f), 0.44f, 0.12f, Tyre, new Vector3(90f, 0f, 0f));
            Cyl(body, "Spare hub", new Vector3(0f, 0.72f, -0.9f), 0.2f, 0.02f, Metal, new Vector3(90f, 0f, 0f));
            Box(body, "Jerry can", new Vector3(0.3f, 0.66f, -0.12f), new Vector3(0.12f, 0.22f, 0.16f), Jerry);
            Cyl(body, "Gas bottle", new Vector3(-0.3f, 0.75f, -0.12f), 0.12f, 0.4f, new Color(0.25f, 0.45f, 0.28f));
            // Welding arm on a turntable (turns toward the repair target).
            var arm = Group(body, "Turret", new Vector3(0f, 0.58f, -0.3f));
            Cyl(arm, "Turntable", new Vector3(0f, 0.03f, 0f), 0.3f, 0.08f, Hazard);
            Box(arm, "Arm base", new Vector3(0f, 0.12f, 0f), new Vector3(0.18f, 0.14f, 0.18f), Dark);
            var shoulder = Group(arm, "Shoulder", new Vector3(0f, 0.18f, 0f));
            shoulder.localRotation = Quaternion.Euler(30f, 0f, 0f);
            Box(shoulder, "Upper arm", new Vector3(0f, 0.32f, 0f), new Vector3(0.1f, 0.64f, 0.1f), team);
            var elbow = Group(shoulder, "Elbow", new Vector3(0f, 0.64f, 0f));
            elbow.localRotation = Quaternion.Euler(75f, 0f, 0f);
            Cyl(elbow, "Elbow joint", Vector3.zero, 0.12f, 0.14f, Dark, new Vector3(0f, 0f, 90f));
            Box(elbow, "Forearm", new Vector3(0f, 0.22f, 0f), new Vector3(0.08f, 0.44f, 0.08f), OffWhite * 0.85f);
            Cyl(elbow, "Torch", new Vector3(0f, 0.5f, 0f), 0.07f, 0.14f, Metal);
            GlowPart(PrimitiveType.Sphere, elbow, "Torch tip", new Vector3(0f, 0.6f, 0f), Vector3.one * 0.11f, RepairGreen);
            Group(elbow, "Muzzle", new Vector3(0f, 0.62f, 0f));
        }

        // ---------------- Flame units ----------------

        static readonly Color Napalm = new Color(0.78f, 0.32f, 0.1f);
        static readonly Color Scorch = new Color(0.1f, 0.09f, 0.08f);
        static readonly Color PilotFlame = new Color(1f, 0.6f, 0.15f);

        /// <summary>
        /// Flame tank: the tank's war-truck hull with scorched plating, two big hazard-banded napalm tanks across the
        /// rear deck with hoses to the turret ring, and a squat turret ("Turret") carrying a stubby flame projector with a
        /// wide nozzle, a heat shield and a pilot flame; "Muzzle" at the nozzle mouth.
        /// </summary>
        public static void FlameTank(Transform body, Color team)
        {
            const float S = 1.1f;
            var hull = TankHull(body, team, false);
            // Scorched plating on the hull sides and glacis.
            for (int s = -1; s <= 1; s += 2)
            {
                Box(hull, "Scorch", new Vector3(s * 0.66f, 0.8f, 0.6f), new Vector3(0.01f, 0.3f, 0.5f), Scorch);
                Box(hull, "Scorch", new Vector3(s * 0.66f, 0.75f, -0.5f), new Vector3(0.01f, 0.22f, 0.35f), Scorch);
            }
            Box(hull, "Glacis scorch", new Vector3(0.2f, 0.86f, 1.26f), new Vector3(0.5f, 0.25f, 0.01f), Scorch, new Vector3(-30f, 0f, 0f));
            // Napalm tanks across the back of the rear deck, with hoses to the turret ring.
            for (int k = 0; k < 2; k++)
            {
                float x = k == 0 ? -0.32f : 0.32f;
                Cyl(hull, "Napalm tank", new Vector3(x, 1.3f, -1.05f), 0.42f, 0.55f, Napalm, new Vector3(0f, 0f, 90f));
                Cyl(hull, "Tank band", new Vector3(x - 0.12f, 1.3f, -1.05f), 0.44f, 0.06f, Hazard, new Vector3(0f, 0f, 90f));
                Cyl(hull, "Tank band", new Vector3(x + 0.12f, 1.3f, -1.05f), 0.44f, 0.06f, Hazard, new Vector3(0f, 0f, 90f));
                Cyl(hull, "Tank cap", new Vector3(x, 1.53f, -1.05f), 0.12f, 0.06f, Metal);
                Strut(hull, "Hose", new Vector3(x, 1.3f, -0.84f), new Vector3(x * 0.6f, 1.2f, -0.6f), 0.06f, Rubber);
            }
            Box(hull, "Tank cradle", new Vector3(0f, 1.12f, -1.05f), new Vector3(1.2f, 0.06f, 0.5f), Dark);

            // Squat flame turret.
            var turret = Group(body, "Turret", new Vector3(0f, 1.42f * S, -0.55f * S));
            var t = Group(turret, "Turret body", Vector3.zero);
            t.localScale = Vector3.one * S;
            Box(t, "Turret", new Vector3(0f, 0.17f, 0f), new Vector3(0.9f, 0.36f, 0.9f), team * 0.85f);
            Box(t, "Turret cheek", new Vector3(0f, 0.17f, 0.45f), new Vector3(0.75f, 0.3f, 0.18f), team * 0.8f, new Vector3(-25f, 0f, 0f));
            Box(t, "Turret stripe", new Vector3(0f, 0.36f, 0f), new Vector3(0.92f, 0.03f, 0.3f), Hazard * 0.85f);
            Box(t, "Turret scorch", new Vector3(0.2f, 0.35f, 0.25f), new Vector3(0.3f, 0.02f, 0.3f), Scorch);
            Cyl(t, "Hatch", new Vector3(-0.22f, 0.37f, -0.15f), 0.3f, 0.04f, Dark);
            Box(t, "Heat shield", new Vector3(0f, 0.2f, 0.62f), new Vector3(0.6f, 0.42f, 0.06f), Metal * 0.8f, new Vector3(-10f, 0f, 0f));
            Cyl(t, "Projector", new Vector3(0f, 0.18f, 0.9f), 0.3f, 0.6f, Metal, new Vector3(90f, 0f, 0f));
            Cyl(t, "Projector band", new Vector3(0f, 0.18f, 0.8f), 0.34f, 0.06f, Dark, new Vector3(90f, 0f, 0f));
            Cyl(t, "Nozzle", new Vector3(0f, 0.18f, 1.23f), 0.42f, 0.12f, Dark, new Vector3(90f, 0f, 0f));
            Cyl(t, "Nozzle mouth", new Vector3(0f, 0.18f, 1.3f), 0.28f, 0.02f, Scorch, new Vector3(90f, 0f, 0f));
            GlowPart(PrimitiveType.Sphere, t, "Pilot flame", new Vector3(0f, 0.06f, 1.32f), new Vector3(0.1f, 0.08f, 0.12f), PilotFlame);
            Group(t, "Muzzle", new Vector3(0f, 0.18f, 1.33f));
            Strut(t, "Feed line", new Vector3(0.3f, 0.1f, -0.3f), new Vector3(0.12f, 0.12f, 0.65f), 0.07f, Napalm * 0.8f);
        }

        /// <summary>
        /// Flame car: a battered muscle car - long hood with a blower, windscreen and side windows, roof, trunk, wheel
        /// arches and bumpers - with a flamethrower bolted to the roof on a swivel mount ("Turret", "Muzzle" at the
        /// nozzle), fed by a hazard-banded napalm tank on a roof rack behind it. Scorch marks down the flanks.
        /// </summary>
        public static void FlameCar(Transform body, Color team)
        {
            for (int i = 0; i < 4; i++)
            {
                float x = i % 2 == 0 ? -0.5f : 0.5f, z = i < 2 ? 0.66f : -0.66f;
                Wheel(body, new Vector3(x, 0.3f, z), 0.6f, 0.18f);
                Box(body, "Wheel arch", new Vector3(x * 1.02f, 0.62f, z), new Vector3(0.16f, 0.08f, 0.72f), team * 0.75f);
            }
            // Body: low and long, a hood out front, trunk behind.
            Box(body, "Lower body", new Vector3(0f, 0.5f, 0f), new Vector3(1.0f, 0.3f, 2.1f), team);
            Box(body, "Sill", new Vector3(0f, 0.36f, 0f), new Vector3(1.02f, 0.06f, 1.2f), Dark);
            Box(body, "Hood", new Vector3(0f, 0.68f, 0.68f), new Vector3(0.96f, 0.07f, 0.72f), team);
            Box(body, "Blower", new Vector3(0f, 0.78f, 0.62f), new Vector3(0.3f, 0.14f, 0.26f), Metal);
            Box(body, "Blower scoop", new Vector3(0f, 0.88f, 0.64f), new Vector3(0.26f, 0.06f, 0.18f), Dark);
            Box(body, "Trunk", new Vector3(0f, 0.68f, -0.82f), new Vector3(0.96f, 0.07f, 0.46f), team);
            Box(body, "Racing stripe", new Vector3(0f, 0.72f, 0.68f), new Vector3(0.16f, 0.01f, 0.72f), Hazard * 0.85f);
            // Cabin: slanted windscreen, side windows, rear window, roof.
            Box(body, "Cabin", new Vector3(0f, 0.86f, -0.1f), new Vector3(0.86f, 0.32f, 0.8f), Glass);
            Box(body, "Windscreen", new Vector3(0f, 0.86f, 0.4f), new Vector3(0.84f, 0.38f, 0.03f), Glass, new Vector3(-45f, 0f, 0f));
            Box(body, "Rear window", new Vector3(0f, 0.86f, -0.6f), new Vector3(0.84f, 0.36f, 0.03f), Glass, new Vector3(45f, 0f, 0f));
            for (int s = -1; s <= 1; s += 2)
            {
                Box(body, "Pillar", new Vector3(s * 0.43f, 0.86f, 0.28f), new Vector3(0.04f, 0.32f, 0.04f), team * 0.8f);
                Box(body, "Pillar", new Vector3(s * 0.43f, 0.86f, -0.48f), new Vector3(0.04f, 0.32f, 0.04f), team * 0.8f);
                Box(body, "Door line", new Vector3(s * 0.505f, 0.52f, 0.05f), new Vector3(0.01f, 0.24f, 0.02f), Dark);
                Box(body, "Scorch", new Vector3(s * 0.505f, 0.5f, -0.35f), new Vector3(0.01f, 0.2f, 0.45f), Scorch);
                Box(body, "Headlight", new Vector3(s * 0.33f, 0.58f, 1.06f), new Vector3(0.18f, 0.08f, 0.03f), Headlamp);
                Box(body, "Tail light", new Vector3(s * 0.35f, 0.58f, -1.06f), new Vector3(0.2f, 0.06f, 0.03f), Tail);
                Cyl(body, "Side pipe", new Vector3(s * 0.54f, 0.36f, -0.1f), 0.08f, 0.9f, Metal, new Vector3(90f, 0f, 0f));
            }
            Box(body, "Roof", new Vector3(0f, 1.04f, -0.1f), new Vector3(0.9f, 0.05f, 0.82f), team * 0.9f);
            Box(body, "Grille", new Vector3(0f, 0.54f, 1.06f), new Vector3(0.44f, 0.12f, 0.03f), Dark);
            Box(body, "Front bumper", new Vector3(0f, 0.4f, 1.1f), new Vector3(1.0f, 0.08f, 0.08f), Metal);
            Box(body, "Rear bumper", new Vector3(0f, 0.4f, -1.1f), new Vector3(1.0f, 0.08f, 0.08f), Metal);

            // Roof rack with the napalm tank, hosed to the flamethrower mount.
            for (int s = -1; s <= 1; s += 2)
                Strut(body, "Rack rail", new Vector3(s * 0.38f, 1.09f, 0.1f), new Vector3(s * 0.38f, 1.09f, -0.5f), 0.035f, Dark);
            Cyl(body, "Napalm tank", new Vector3(0f, 1.2f, -0.36f), 0.26f, 0.7f, Napalm, new Vector3(0f, 0f, 90f));
            Cyl(body, "Tank band", new Vector3(-0.2f, 1.2f, -0.36f), 0.28f, 0.05f, Hazard, new Vector3(0f, 0f, 90f));
            Cyl(body, "Tank band", new Vector3(0.2f, 1.2f, -0.36f), 0.28f, 0.05f, Hazard, new Vector3(0f, 0f, 90f));
            Strut(body, "Feed hose", new Vector3(0.12f, 1.2f, -0.24f), new Vector3(0.06f, 1.14f, 0.05f), 0.045f, Napalm * 0.8f);

            // The flamethrower on a swivel mount on the front of the roof.
            Cyl(body, "Turret ring", new Vector3(0f, 1.08f, 0.08f), 0.32f, 0.05f, Metal);
            var turret = Group(body, "Turret", new Vector3(0f, 1.1f, 0.08f));
            Box(turret, "Mount", new Vector3(0f, 0.08f, 0f), new Vector3(0.22f, 0.12f, 0.22f), Dark);
            Box(turret, "Heat shield", new Vector3(0f, 0.17f, 0.16f), new Vector3(0.3f, 0.18f, 0.03f), Metal * 0.85f, new Vector3(-12f, 0f, 0f));
            Cyl(turret, "Flamer body", new Vector3(0f, 0.16f, 0.12f), 0.14f, 0.46f, Metal, new Vector3(90f, 0f, 0f));
            Cyl(turret, "Flamer barrel", new Vector3(0f, 0.16f, 0.5f), 0.09f, 0.4f, Metal * 0.9f, new Vector3(90f, 0f, 0f));
            Cyl(turret, "Flamer nozzle", new Vector3(0f, 0.16f, 0.72f), 0.16f, 0.07f, Dark, new Vector3(90f, 0f, 0f));
            GlowPart(PrimitiveType.Sphere, turret, "Pilot flame", new Vector3(0f, 0.1f, 0.76f), new Vector3(0.06f, 0.05f, 0.08f), PilotFlame);
            Group(turret, "Muzzle", new Vector3(0f, 0.16f, 0.77f));
        }
    }
}

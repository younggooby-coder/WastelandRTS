using UnityEngine;
using static Wasteland.ModelKit;

namespace Wasteland
{
    /// <summary>
    /// Gatling tower (sized from the footprint): a sandbagged scrap-metal bunker with patchwork armour and hazard
    /// stripes, a braced tower and railed platform, and a rotating turret ("Turret", pivot at 3.1 m, the shot origin
    /// height EffectsView uses) with a six-barrel gatling that spins while firing, ammo box and belt, gun shield and a
    /// searchlight that points where the gun does.
    /// </summary>
    public class GatlingTowerModel
    {
        public Transform Turret;
        public Vector3 LampPos;
        Transform barrels;
        float spin;

        public const float TurretHeight = 3.1f;

        public static GatlingTowerModel Build(Transform f, float w, float d, Color team)
        {
            var m = new GatlingTowerModel();
            float hw = w / 2f, hd = d / 2f;

            // Bunker base with patchwork armour, a firing slit and a hazard band.
            Box(f, "Footing", new Vector3(0f, 0.08f, 0f), new Vector3(w, 0.16f, d), DarkConcrete);
            Box(f, "Bunker", new Vector3(0f, 0.75f, 0f), new Vector3(w - 0.7f, 1.2f, d - 0.7f), Concrete * 0.9f);
            Box(f, "Hazard band", new Vector3(0f, 1.2f, 0f), new Vector3(w - 0.66f, 0.14f, d - 0.66f), Hazard);
            Box(f, "Bunker roof", new Vector3(0f, 1.38f, 0f), new Vector3(w - 0.6f, 0.06f, d - 0.6f), DarkSteel * 1.2f);
            for (int k = 0; k < 8; k++)
                Box(f, "Band stripe", new Vector3(-hw + 0.5f + k * (w - 1f) / 7f, 1.2f, -hd + 0.32f), new Vector3(0.12f, 0.15f, 0.02f), DarkSteel, new Vector3(0f, 0f, 40f));
            Box(f, "Firing slit", new Vector3(0f, 0.95f, -hd + 0.34f), new Vector3(w * 0.5f, 0.12f, 0.03f), Rubber);
            Color[] plates = { Rust, Steel * 0.85f, new Color(0.5f, 0.33f, 0.2f), DarkSteel * 1.4f };
            for (int s = 0; s < 4; s++)
            {
                float a = s * 90f;
                var q = Quaternion.Euler(0f, a, 0f);
                for (int k = -1; k <= 1; k += 2)
                {
                    Vector3 p = q * new Vector3(k * w * 0.2f, 0.65f, -(hd - 0.33f));
                    Box(f, "Armour plate", p, new Vector3(w * 0.35f, 0.75f, 0.06f), plates[(s + k + 4) % 4], new Vector3(-8f, a + k * 4f, k * 3f));
                }
            }
            // Sandbags around the base.
            for (int s = 0; s < 4; s++)
            {
                var q = Quaternion.Euler(0f, s * 90f, 0f);
                for (int layer = 0; layer < 2; layer++)
                    for (int k = 0; k < 4; k++)
                    {
                        Vector3 p = q * new Vector3(-hw * 0.75f + k * hw * 0.5f + layer * 0.2f, 0.3f + layer * 0.2f, -(hd - 0.15f));
                        Part(PrimitiveType.Sphere, f, "Sandbag", p, new Vector3(0.5f, 0.24f, 0.32f), layer == 0 ? Sand : Sand * 0.9f, new Vector3(0f, s * 90f, 0f));
                    }
            }

            // Tower: four legs from the bunker roof to the platform, with cross braces.
            float py = 2.55f, leg = Mathf.Min(hw, hd) * 0.55f;
            for (int i = 0; i < 4; i++)
            {
                float sx = i % 2 == 0 ? -1f : 1f, sz = i < 2 ? -1f : 1f;
                Vector3 a = new Vector3(sx * leg, 1.35f, sz * leg), b = new Vector3(sx * leg * 0.8f, py, sz * leg * 0.8f);
                Strut(f, "Leg", a, b, 0.14f, DarkSteel);
            }
            for (int i = 0; i < 4; i++)
            {
                var q = Quaternion.Euler(0f, i * 90f, 0f);
                Strut(f, "Brace", q * new Vector3(-leg, 1.4f, -leg), q * new Vector3(leg * 0.8f, py - 0.1f, -leg * 0.8f), 0.05f, Steel);
            }
            // Platform with armour skirt and railing.
            float ps = leg * 2f + 0.5f;
            Box(f, "Platform", new Vector3(0f, py, 0f), new Vector3(ps, 0.12f, ps), DarkSteel);
            for (int i = 0; i < 4; i++)
            {
                var q = Quaternion.Euler(0f, i * 90f, 0f);
                Box(f, "Skirt", q * new Vector3(0f, py - 0.15f, -ps / 2f), new Vector3(ps, 0.3f, 0.05f), i % 2 == 0 ? team * 0.85f : Steel * 0.8f, new Vector3(0f, i * 90f, 0f));
                Strut(f, "Rail", q * new Vector3(-ps / 2f, py + 0.45f, -ps / 2f), q * new Vector3(ps / 2f, py + 0.45f, -ps / 2f), 0.04f, Steel);
                Strut(f, "Rail post", q * new Vector3(-ps / 2f, py, -ps / 2f), q * new Vector3(-ps / 2f, py + 0.45f, -ps / 2f), 0.04f, Steel);
            }

            // Turret.
            m.Turret = Group(f, "Turret", new Vector3(0f, TurretHeight, 0f));
            Cyl(m.Turret, "Turret ring", new Vector3(0f, -0.38f, 0f), 0.9f, 0.1f, Steel);
            Box(m.Turret, "Housing", new Vector3(0f, 0f, -0.1f), new Vector3(0.85f, 0.6f, 0.9f), team * 0.85f);
            Box(m.Turret, "Housing stripe", new Vector3(0f, 0.31f, -0.1f), new Vector3(0.6f, 0.03f, 0.9f), Hazard);
            Box(m.Turret, "Gun shield", new Vector3(0f, 0.05f, 0.42f), new Vector3(1.0f, 0.65f, 0.06f), Steel * 0.85f, new Vector3(-10f, 0f, 0f));
            for (int s = -1; s <= 1; s += 2)
                Box(m.Turret, "Shield wing", new Vector3(s * 0.6f, 0.05f, 0.32f), new Vector3(0.3f, 0.6f, 0.05f), Steel * 0.8f, new Vector3(0f, -s * 35f, 0f));
            Cyl(m.Turret, "Gun housing", new Vector3(0f, -0.02f, 0.6f), 0.3f, 0.4f, DarkSteel, new Vector3(90f, 0f, 0f));
            m.barrels = Group(m.Turret, "Barrels", new Vector3(0f, -0.02f, 0.75f));
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f;
                Cyl(m.barrels, "Barrel", new Vector3(Mathf.Cos(a) * 0.09f, Mathf.Sin(a) * 0.09f, 0.45f), 0.06f, 0.9f, Steel * 0.75f, new Vector3(90f, 0f, 0f));
            }
            Cyl(m.barrels, "Barrel clamp", new Vector3(0f, 0f, 0.35f), 0.28f, 0.05f, DarkSteel, new Vector3(90f, 0f, 0f));
            Cyl(m.barrels, "Muzzle ring", new Vector3(0f, 0f, 0.88f), 0.28f, 0.05f, DarkSteel, new Vector3(90f, 0f, 0f));
            Group(m.Turret, "Muzzle", new Vector3(0f, -0.02f, 1.68f));
            // Ammo box and belt, searchlight.
            Box(m.Turret, "Ammo box", new Vector3(0.55f, -0.1f, 0.05f), new Vector3(0.28f, 0.35f, 0.45f), Olive);
            Strut(m.Turret, "Ammo belt", new Vector3(0.45f, 0.0f, 0.25f), new Vector3(0.12f, -0.02f, 0.55f), 0.07f, Hazard * 0.85f);
            Box(m.Turret, "Light arm", new Vector3(-0.55f, 0.35f, 0.05f), new Vector3(0.06f, 0.3f, 0.06f), DarkSteel);
            Cyl(m.Turret, "Searchlight", new Vector3(-0.55f, 0.55f, 0.15f), 0.3f, 0.35f, DarkSteel, new Vector3(90f, 0f, 0f));
            GlowPart(PrimitiveType.Cylinder, m.Turret, "Searchlight lens", new Vector3(-0.55f, 0.55f, 0.33f), new Vector3(0.25f, 0.01f, 0.25f), Lamp)
                .transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            m.LampPos = new Vector3(hw - 0.35f, 1.55f, -hd + 0.35f);
            return m;
        }

        /// <summary>Spins the barrels up while firing and lets them wind down.</summary>
        public void Tick(float dt, bool firing)
        {
            spin = Mathf.MoveTowards(spin, firing ? 1440f : 0f, 2400f * dt);
            if (spin > 0f) barrels.Rotate(0f, 0f, spin * dt, Space.Self);
        }
    }

    /// <summary>
    /// Mechanic depot (sized from the footprint; sits on a sulfur site): an open-front service shed with a sloped roof,
    /// a vehicle lift with a service truck on it, an engine hoist, tyre racks, a workbench and gas bottles, and a big
    /// wrench sign on the roof. Welding sparks flicker inside while it's complete.
    /// </summary>
    public class MechanicDepotModel
    {
        public Vector3 LampPos;
        Renderer[] sparks = new Renderer[3];
        Renderer torch;
        float time;

        public static MechanicDepotModel Build(Transform f, float w, float d, Color team)
        {
            var m = new MechanicDepotModel();
            float hw = w / 2f, hd = d / 2f;
            Color tin = new Color(0.5f, 0.48f, 0.43f);

            Box(f, "Slab", new Vector3(0f, 0.1f, 0f), new Vector3(w, 0.2f, d), DarkConcrete);
            Box(f, "Shed floor", new Vector3(0f, 0.21f, 0.4f), new Vector3(w - 0.4f, 0.02f, d - 1.2f), Oil * 2f);
            for (int k = 0; k < 8; k++)
                Box(f, "Front hazard", new Vector3(-hw + 0.45f + k * (w - 0.9f) / 7f, 0.22f, -hd + 0.75f), new Vector3(0.3f, 0.02f, 0.2f), Hazard, new Vector3(0f, 40f, 0f));

            // Open-front shed: back and side walls, corner posts, sloped roof.
            float wallH = 2.6f, z1 = hd - 0.15f, z0 = -hd + 0.9f;
            Box(f, "Back wall", new Vector3(0f, 0.2f + wallH / 2f, z1), new Vector3(w - 0.2f, wallH, 0.15f), tin);
            for (int s = -1; s <= 1; s += 2)
            {
                Box(f, "Side wall", new Vector3(s * (hw - 0.17f), 0.2f + wallH / 2f, (z0 + z1) / 2f + 0.4f), new Vector3(0.15f, wallH, z1 - z0 - 0.8f), tin * 0.9f);
                Box(f, "Front post", new Vector3(s * (hw - 0.17f), 0.2f + (wallH + 0.3f) / 2f, z0), new Vector3(0.22f, wallH + 0.3f, 0.22f), DarkSteel);
                Box(f, "Post hazard", new Vector3(s * (hw - 0.17f), 0.6f, z0), new Vector3(0.24f, 0.3f, 0.24f), Hazard);
            }
            for (int i = 0; i < 6; i++)
                Box(f, "Corrugation", new Vector3(-hw + 0.5f + i * (w - 1f) / 5f, 0.2f + wallH / 2f, z1 - 0.09f), new Vector3(0.05f, wallH - 0.1f, 0.02f), tin * 0.8f);
            // The roof covers only the back half, so the lift and workshop show from the RTS camera; a gantry beam spans the front.
            float rz0 = z0 + 1.4f, roofLen = z1 - rz0 + 0.3f;
            Box(f, "Roof", new Vector3(0f, 0.2f + wallH + 0.1f, (rz0 + z1) / 2f + 0.15f), new Vector3(w + 0.1f, 0.08f, roofLen), Rust * 1.05f, new Vector3(-6f, 0f, 0f));
            Box(f, "Skylight", new Vector3(-0.8f, 0.2f + wallH + 0.15f, (rz0 + z1) / 2f + 0.1f), new Vector3(1.0f, 0.04f, 0.7f), Glass, new Vector3(-6f, 0f, 0f));
            Box(f, "Front beam", new Vector3(0f, 0.2f + wallH + 0.15f, z0), new Vector3(w - 0.1f, 0.25f, 0.25f), DarkSteel);
            Box(f, "Front beam stripe", new Vector3(0f, 0.2f + wallH + 0.15f, z0 - 0.13f), new Vector3(w - 0.1f, 0.12f, 0.02f), team);
            for (int s2 = -1; s2 <= 1; s2 += 2)
                Box(f, "Side beam", new Vector3(s2 * (hw - 0.17f), 0.2f + wallH + 0.15f, (z0 + rz0) / 2f), new Vector3(0.2f, 0.2f, rz0 - z0), DarkSteel);

            // Big wrench sign on the roof.
            var sign = Group(f, "Sign", new Vector3(0f, wallH + 0.95f, rz0 + 0.1f));
            sign.localRotation = Quaternion.Euler(-10f, 0f, 0f);
            for (int s = -1; s <= 1; s += 2)
                Box(sign, "Sign post", new Vector3(s * 0.9f, -0.45f, 0.08f), new Vector3(0.08f, 0.7f, 0.08f), DarkSteel);
            Box(sign, "Sign board", Vector3.zero, new Vector3(2.4f, 0.8f, 0.08f), team * 0.85f);
            Box(sign, "Sign frame", new Vector3(0f, 0.42f, 0f), new Vector3(2.5f, 0.05f, 0.1f), DarkSteel);
            var wr = Group(sign, "Wrench", new Vector3(0f, 0f, -0.055f));
            wr.localRotation = Quaternion.Euler(0f, 0f, -25f);
            wr.localScale = Vector3.one * 0.8f;
            Box(wr, "Handle", Vector3.zero, new Vector3(1.4f, 0.13f, 0.02f), OffWhite);
            for (int k = 0; k < 7; k++)
            {
                float ang = (60f + k * 40f) * Mathf.Deg2Rad;
                Box(wr, "Jaw", new Vector3(0.82f, 0f, 0f) + new Vector3(Mathf.Cos(ang), Mathf.Sin(ang), 0f) * 0.2f, new Vector3(0.16f, 0.09f, 0.02f), OffWhite, new Vector3(0f, 0f, ang * Mathf.Rad2Deg + 90f));
                float ang2 = (240f + k * 40f) * Mathf.Deg2Rad;
                Box(wr, "Jaw", new Vector3(-0.82f, 0f, 0f) + new Vector3(Mathf.Cos(ang2), Mathf.Sin(ang2), 0f) * 0.2f, new Vector3(0.16f, 0.09f, 0.02f), OffWhite, new Vector3(0f, 0f, ang2 * Mathf.Rad2Deg + 90f));
            }

            // Vehicle lift with a service truck on it.
            float lx = -0.6f, lz = 0.6f;
            for (int s = -1; s <= 1; s += 2)
            {
                Box(f, "Lift post", new Vector3(lx + s * 1.0f, 1.2f, lz), new Vector3(0.18f, 2.0f, 0.22f), team * 0.75f);
                Box(f, "Lift arm", new Vector3(lx + s * 0.7f, 0.95f, lz), new Vector3(0.6f, 0.08f, 0.14f), DarkSteel);
            }
            Box(f, "Truck chassis", new Vector3(lx, 1.1f, lz), new Vector3(0.8f, 0.2f, 1.7f), DarkSteel);
            Box(f, "Truck cab", new Vector3(lx, 1.45f, lz - 0.5f), new Vector3(0.78f, 0.5f, 0.55f), OffWhite * 0.85f);
            Box(f, "Truck bed", new Vector3(lx, 1.32f, lz + 0.35f), new Vector3(0.82f, 0.25f, 0.9f), Rust);
            for (int s = -1; s <= 1; s += 2)
                Cyl(f, "Truck wheel", new Vector3(lx + s * 0.44f, 1.05f, lz + 0.55f), 0.45f, 0.14f, Rubber, new Vector3(0f, 0f, 90f));
            // Welder at work on it: torch and sparks.
            Box(f, "Welder cart", new Vector3(lx + 1.1f, 0.5f, lz - 0.8f), new Vector3(0.4f, 0.55f, 0.3f), new Color(0.6f, 0.2f, 0.15f));
            Strut(f, "Welding lead", new Vector3(lx + 1.1f, 0.75f, lz - 0.8f), new Vector3(lx + 0.45f, 1.05f, lz - 0.6f), 0.03f, Rubber);
            m.torch = GlowPart(PrimitiveType.Sphere, f, "Torch glow", new Vector3(lx + 0.42f, 1.05f, lz - 0.6f), Vector3.one * 0.12f, new Color(0.75f, 0.9f, 1f)).GetComponent<Renderer>();
            for (int i = 0; i < 3; i++)
                m.sparks[i] = GlowPart(PrimitiveType.Cube, f, "Spark", new Vector3(lx + 0.42f + (i - 1) * 0.1f, 1.0f - i * 0.12f, lz - 0.66f - i * 0.05f),
                    Vector3.one * 0.05f, new Color(1f, 0.8f, 0.35f)).GetComponent<Renderer>();

            // Engine hoist, tyre rack, workbench, gas bottles.
            Vector3 hp = new Vector3(hw - 0.85f, 0.2f, 0.9f);
            Strut(f, "Hoist leg", hp + new Vector3(0.3f, 0f, 0.3f), hp + new Vector3(0.3f, 1.8f, 0f), 0.08f, team * 0.8f);
            Strut(f, "Hoist leg", hp + new Vector3(0.3f, 0f, -0.3f), hp + new Vector3(0.3f, 1.8f, 0f), 0.08f, team * 0.8f);
            Strut(f, "Hoist boom", hp + new Vector3(0.3f, 1.8f, 0f), hp + new Vector3(-0.45f, 1.6f, 0f), 0.08f, team * 0.8f);
            Strut(f, "Chain", hp + new Vector3(-0.45f, 1.6f, 0f), hp + new Vector3(-0.45f, 1.0f, 0f), 0.03f, DarkSteel);
            Box(f, "Engine", hp + new Vector3(-0.45f, 0.8f, 0f), new Vector3(0.4f, 0.38f, 0.5f), DarkSteel * 1.4f);
            Vector3 tr = new Vector3(-hw + 0.45f, 0.2f, z1 - 0.55f);
            Box(f, "Tyre rack", tr + new Vector3(0f, 0.6f, 0f), new Vector3(0.5f, 1.2f, 0.06f), DarkSteel);
            Box(f, "Rack bar", tr + new Vector3(0f, 0.85f, -0.35f), new Vector3(0.5f, 0.05f, 0.7f), DarkSteel);
            for (int k = 0; k < 4; k++)
                Cyl(f, "Racked tyre", tr + new Vector3(0f, 0.55f, -0.12f - k * 0.18f), 0.6f, 0.16f, Rubber, new Vector3(90f, 0f, 0f));
            Vector3 wb = new Vector3(0.9f, 0.2f, z1 - 0.4f);
            Box(f, "Bench top", wb + new Vector3(0f, 0.8f, 0f), new Vector3(1.4f, 0.07f, 0.5f), Wood * 0.8f);
            for (int s = -1; s <= 1; s += 2)
                Box(f, "Bench leg", wb + new Vector3(s * 0.6f, 0.4f, 0f), new Vector3(0.06f, 0.8f, 0.45f), DarkSteel);
            Box(f, "Toolbox", wb + new Vector3(-0.35f, 0.95f, 0f), new Vector3(0.45f, 0.22f, 0.3f), new Color(0.7f, 0.18f, 0.14f));
            Box(f, "Vice", wb + new Vector3(0.45f, 0.9f, 0f), new Vector3(0.16f, 0.14f, 0.2f), Steel * 0.8f);
            Box(f, "Pegboard", wb + new Vector3(0f, 1.5f, 0.2f), new Vector3(1.3f, 0.8f, 0.04f), Wood * 0.6f);
            for (int k = 0; k < 5; k++)
                Box(f, "Tool", wb + new Vector3(-0.5f + k * 0.25f, 1.5f, 0.16f), new Vector3(0.04f, 0.4f, 0.02f), k % 2 == 0 ? Steel : Hazard, new Vector3(0f, 0f, k % 2 == 0 ? 10f : -8f));
            Cyl(f, "Gas bottle", new Vector3(-hw + 0.5f, 0.75f, 0.2f), 0.24f, 1.1f, new Color(0.25f, 0.45f, 0.28f));
            Cyl(f, "Gas bottle", new Vector3(-hw + 0.5f, 0.75f, -0.1f), 0.24f, 1.1f, new Color(0.6f, 0.2f, 0.15f));
            // Drums and a spare wheel outside the front.
            Cyl(f, "Drum", new Vector3(hw - 0.4f, 0.6f, -hd + 0.4f), 0.42f, 0.8f, Rust);
            Cyl(f, "Drum", new Vector3(hw - 0.9f, 0.6f, -hd + 0.35f), 0.42f, 0.8f, Hazard * 0.8f);

            m.LampPos = new Vector3(-hw + 0.3f, wallH + 0.5f, z0 - 0.1f);
            return m;
        }

        /// <summary>Welding flicker (call while the depot is complete).</summary>
        public void Tick(float dt)
        {
            time += dt;
            bool on = Mathf.Sin(time * 31f) * Mathf.Sin(time * 7.3f) > -0.1f && (time % 3f) < 2.2f;
            if (torch.enabled != on) torch.enabled = on;
            for (int i = 0; i < sparks.Length; i++)
            {
                bool s = on && Mathf.Sin(time * (23f + i * 9f) + i) > 0.2f;
                if (sparks[i].enabled != s) sparks[i].enabled = s;
            }
        }
    }
}

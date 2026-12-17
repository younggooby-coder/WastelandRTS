using System.Collections.Generic;
using UnityEngine;
using static Wasteland.ModelKit;

namespace Wasteland
{
    /// <summary>
    /// Labs modelled in Blender (Art/FireLab.blend, Art/GunLab.blend, Art/NitrousLab.blend), with their moving parts
    /// driven here: each part is a named object in the model whose origin is its pivot. Used in place of the
    /// code-built Fire, Gun and Nitrous labs when the model is in Assets/Resources/Models.
    /// </summary>
    public class ImportedLabModel
    {
        public Vector3 LampPos;
        public Vector3? BeamOrigin;   // Repair Hub: where the repair beam leaves the spire, in the building's space
        float time;

        // Moving parts.
        readonly List<Transform> spinners = new List<Transform>();
        readonly List<Vector3> spinAxis = new List<Vector3>();
        readonly List<float> spinSpeed = new List<float>();
        readonly List<Transform> swingers = new List<Transform>();
        readonly List<Vector3> swingAmp = new List<Vector3>();   // degrees about x, y, z
        readonly List<float> swingFreq = new List<float>();
        readonly List<Renderer> blinkers = new List<Renderer>();
        readonly List<float> blinkPeriod = new List<float>(), blinkOn = new List<float>(), blinkPhase = new List<float>();
        readonly List<Transform> flickers = new List<Transform>();
        readonly List<Vector3> flickerBase = new List<Vector3>();
        readonly List<float> flickerAmount = new List<float>();
        readonly List<Transform> puffs = new List<Transform>();
        readonly List<Vector3> puffHome = new List<Vector3>();
        readonly List<float> puffPhase = new List<float>();
        readonly List<float> puffSize = new List<float>();
        readonly List<Vector3> puffDrift = new List<Vector3>();
        float scale = 1f;

        Transform root, f;
        readonly List<Transform> groups = new List<Transform>();

        static readonly Color Steam = new Color(0.92f, 0.92f, 0.88f, 0.34f);
        static readonly Color ColdVapour = new Color(0.82f, 0.93f, 1f, 0.36f);
        static readonly Color GunSmoke = new Color(0.55f, 0.53f, 0.5f, 0.32f);
        static readonly Color FurnaceSmoke = new Color(0.32f, 0.3f, 0.28f, 0.4f);

        ImportedLabModel(string key, Transform f, float k)
        {
            this.f = f;
            scale = k;
            root = ImportedModel.Spawn(key, f, k, 180f);
            groups.Add(root);
        }

        Transform Group(string name, string label)
        {
            var t = ImportedModel.FindDeep(root, name);
            if (t == null) return null;
            var g = ImportedModel.Regroup(t, f, label);
            groups.Add(g);
            return g;
        }

        /// <summary>A named spot in the model (an empty or an object's origin), in the building's space.</summary>
        Vector3? Spot(string name)
        {
            var t = ImportedModel.FindDeep(root, name);
            return t != null ? f.InverseTransformPoint(t.position) : (Vector3?)null;
        }

        void Spin(Transform g, Vector3 axis, float degPerSec)
        {
            if (g == null) return;
            spinners.Add(g); spinAxis.Add(axis); spinSpeed.Add(degPerSec);
        }

        void Swing(Transform g, Vector3 amplitudeDeg, float freq)
        {
            if (g == null) return;
            swingers.Add(g); swingAmp.Add(amplitudeDeg); swingFreq.Add(freq);
        }

        void Blink(string name, float period, float onFraction, float phase = 0f)
        {
            var t = ImportedModel.FindDeep(f, name);
            var r = t != null ? t.GetComponent<Renderer>() : null;
            if (r == null) return;
            blinkers.Add(r); blinkPeriod.Add(period); blinkOn.Add(onFraction); blinkPhase.Add(phase);
        }

        void Flicker(Transform g, float amount)
        {
            if (g == null) return;
            flickers.Add(g); flickerBase.Add(g.localScale); flickerAmount.Add(amount);
        }

        void Smoke(Vector3? at, int count, float size, Color color, Vector3 drift)
        {
            if (at == null) return;
            for (int i = 0; i < count; i++)
            {
                puffs.Add(GlowPart(PrimitiveType.Sphere, f, "Smoke", at.Value, Vector3.one * 0.2f, color).transform);
                puffHome.Add(at.Value); puffPhase.Add((i / (float)count + puffs.Count * 0.137f) % 1f);
                puffSize.Add(size); puffDrift.Add(drift);
            }
        }

        void Finish(string key, Color team, params string[] keep)
        {
            ImportedModel.Finish(key, team, groups.ToArray(), keep);
        }

        /// <summary>Fire Lab: modelled 2 x 2 units. Furnace flames flicker and smoke, the test gun swings, the
        /// hanging cylinder sways, the roof beacons blink.</summary>
        public static ImportedLabModel FireLab(Transform f, float w, float d, Color team)
        {
            float k = Mathf.Min(w, d) / 2f;
            var m = new ImportedLabModel("FireLab", f, k);
            var flames = new List<Transform>();
            for (int i = 1; i <= 4; i++) { var g = m.Group("FL_Flame" + i, "Flame" + i); if (g != null) flames.Add(g); }
            var gun = m.Group("FL_Gun", "Gun");
            var hook = m.Group("FL_Hook", "Hook");
            var smoke = m.Spot("FL_Smoke");
            var lamp = m.Spot("FL_Lamp");
            m.Finish("FireLab", team, "FL_BeaconAmber", "FL_BeaconRed");
            foreach (var g in flames) m.Flicker(g, 0.3f);
            m.Swing(gun, new Vector3(0f, 28f, 0f), 0.45f);
            m.Swing(hook, new Vector3(5f, 0f, 4f), 0.7f);
            m.Blink("FL_BeaconAmber", 1.4f, 0.45f);
            m.Blink("FL_BeaconRed", 1.4f, 0.45f, 0.7f);
            m.Smoke(smoke, 4, 0.55f, FurnaceSmoke, new Vector3(0.25f, 1.7f, 0.1f));
            m.LampPos = lamp ?? new Vector3(-0.7f, 0.5f, -0.9f) * k;
            m.Tick(0.5f);
            return m;
        }

        /// <summary>Gun Lab: modelled 2 x 2 units. The machine gun swings and fires (muzzle flash, smoke out of the
        /// range), the lathe sparks, the ammo drum sways, the scope turns, the beacon blinks.</summary>
        public static ImportedLabModel GunLab(Transform f, float w, float d, Color team)
        {
            float k = Mathf.Min(w, d) / 2f;
            var m = new ImportedLabModel("GunLab", f, k);
            var gun = m.Group("GL_Gun", "Gun");
            var hook = m.Group("GL_Hook", "Hook");
            var scope = m.Group("GL_Scope", "Scope");
            var s1 = m.Spot("GL_Smoke1");
            var s2 = m.Spot("GL_Smoke2");
            var beacon = m.Spot("GL_Beacon");
            m.Finish("GunLab", team, "GL_Flash", "GL_Sparks", "GL_Beacon");
            m.Swing(gun, new Vector3(0f, 14f, 0f), 0.5f);
            m.Swing(hook, new Vector3(5f, 0f, 4f), 0.65f);
            m.Swing(scope, new Vector3(0f, 70f, 0f), 0.12f);
            m.Blink("GL_Flash", 0.16f, 0.4f);
            m.Blink("GL_Sparks", 0.23f, 0.6f);
            m.Blink("GL_Beacon", 1.5f, 0.4f);
            m.Smoke(s1, 3, 0.35f, GunSmoke, new Vector3(0.1f, 1.0f, -0.35f));
            m.Smoke(s2, 2, 0.3f, GunSmoke, new Vector3(0.15f, 1.1f, 0.1f));
            m.LampPos = beacon ?? new Vector3(-0.77f, 1.54f, 0.55f) * k;
            m.Tick(0.5f);
            return m;
        }

        /// <summary>Nitrous Lab: modelled 2 x 2 units. The turbine fan and the anemometer spin, the nitrous sphere
        /// pulses, the beacon blinks, cold vapour vents from the stacks, the outlet pipe and the still.</summary>
        public static ImportedLabModel NitrousLab(Transform f, float w, float d, Color team)
        {
            float k = Mathf.Min(w, d) / 2f;
            var m = new ImportedLabModel("NitrousLab", f, k);
            var fan = m.Group("NL_Fan", "Fan");
            var vane = m.Group("NL_Vane", "Vane");
            var sphere = m.Group("NL_Sphere", "Sphere");
            var vents = new List<Vector3?>();
            for (int i = 1; i <= 4; i++) vents.Add(m.Spot("NL_Vent" + i));
            var beacon = m.Spot("NL_Beacon");
            m.Finish("NitrousLab", team, "NL_Beacon");
            // The engine lies along Blender's Y axis: the building's Z here.
            m.Spin(fan, Vector3.forward, 260f);
            m.Spin(vane, Vector3.up, 140f);
            m.Flicker(sphere, 0.06f);
            m.Blink("NL_Beacon", 1.2f, 0.35f);
            for (int i = 0; i < vents.Count; i++)
            {
                // The front-left outlet (vent 3) blows forward, along the ground; the rest rise.
                Vector3 drift = i == 2 ? new Vector3(-0.1f, 0.35f, -0.9f) : new Vector3(0.1f, 1.1f, 0.05f);
                m.Smoke(vents[i], 3, i == 2 ? 0.4f : 0.3f, ColdVapour, drift);
            }
            m.LampPos = beacon ?? new Vector3(-0.13f, 1.1f, 0.5f) * k;
            m.Tick(0.5f);
            return m;
        }

        /// <summary>Run &amp; Gun Lab: modelled 2 x 2 units. A patched-up nuclear plant: the gun rig on the test range
        /// sweeps, the stack's warning lamp blinks, steam rises from the cooling tower and the dome vent.</summary>
        public static ImportedLabModel RunGunLab(Transform f, float w, float d, Color team)
        {
            float k = Mathf.Min(w, d) / 2f;
            var m = new ImportedLabModel("RunGunLab", f, k);
            var rig = m.Group("RG_Rig", "Rig");
            var s1 = m.Spot("RG_Steam1");
            var s2 = m.Spot("RG_Steam2");
            var lamp = m.Spot("RG_Lamp");
            m.Finish("RunGunLab", team, "RG2_StackLamp");
            m.Swing(rig, new Vector3(0f, 50f, 0f), 0.1f);
            m.Blink("RG2_StackLamp", 1.8f, 0.35f);
            m.Smoke(s1, 4, 0.5f, Steam, new Vector3(0.3f, 1.8f, 0.12f));
            m.Smoke(s2, 3, 0.3f, Steam, new Vector3(0.15f, 1.2f, 0.05f));
            m.LampPos = lamp ?? new Vector3(-0.88f, 1.08f, 0.88f) * k;
            m.Tick(0.5f);
            return m;
        }

        /// <summary>Defense Lab: modelled 2 x 2 units. The roof dish turns, the AC fan spins, the airlock light blinks,
        /// sparks fly at the stack, smoke rises from the stack, the vent and the scorched flame chamber.</summary>
        public static ImportedLabModel DefenseLab(Transform f, float w, float d, Color team)
        {
            float k = Mathf.Min(w, d) / 2f;
            var m = new ImportedLabModel("DefenseLab", f, k);
            var dish = m.Group("DL_Dish", "Dish");
            var fan = m.Group("DL_Fan", "Fan");
            var s1 = m.Spot("DL_Smoke1");
            var s2 = m.Spot("DL_Smoke2");
            var s3 = m.Spot("DL_Smoke3");
            var lamp = m.Spot("DL_Lamp");
            m.Finish("DefenseLab", team, "DL_DoorLight", "DL_Sparks");
            m.Swing(dish, new Vector3(0f, 60f, 0f), 0.05f);
            m.Spin(fan, Vector3.up, 420f);
            m.Blink("DL_DoorLight", 1.6f, 0.4f);
            m.Blink("DL_Sparks", 0.27f, 0.5f);
            m.Smoke(s1, 3, 0.35f, FurnaceSmoke, new Vector3(0.2f, 1.3f, 0.1f));
            m.Smoke(s2, 2, 0.25f, Steam, new Vector3(0.1f, 1.0f, 0.05f));
            m.Smoke(s3, 3, 0.3f, FurnaceSmoke, new Vector3(0.15f, 1.1f, 0f));
            m.LampPos = lamp ?? new Vector3(-0.28f, 0.38f, -0.66f) * k;
            m.Tick(0.5f);
            return m;
        }

        /// <summary>Mech Depot: modelled 2 x 2 units. The uplink tower's rings spin and its dish turns, the robot arms
        /// in the glass hall swivel and weld (sparks), the AC fan spins, the door light blinks, the stacks steam.</summary>
        public static ImportedLabModel MechDepot(Transform f, float w, float d, Color team)
        {
            float k = Mathf.Min(w, d) / 2f;
            var m = new ImportedLabModel("MechDepot", f, k);
            var dish = m.Group("MD_Dish", "Dish");
            var rings = m.Group("MD_Rings", "Rings");
            var arm1 = m.Group("MD_Arm1", "Arm1");
            var arm2 = m.Group("MD_Arm2", "Arm2");
            var fan = m.Group("MD_Fan", "Fan");
            var s1 = m.Spot("MD_Steam1");
            var s2 = m.Spot("MD_Steam2");
            var lamp = m.Spot("MD_Lamp");
            m.Finish("MechDepot", team, "MD_Sparks", "MD_DoorLight");
            m.Swing(dish, new Vector3(0f, 70f, 0f), 0.06f);
            m.Spin(rings, Vector3.up, 90f);
            m.Swing(arm1, new Vector3(0f, 40f, 0f), 0.25f);
            m.Swing(arm2, new Vector3(0f, 35f, 0f), 0.31f);
            m.Spin(fan, Vector3.up, 420f);
            m.Blink("MD_Sparks", 0.21f, 0.55f);
            m.Blink("MD_DoorLight", 1.5f, 0.4f);
            m.Smoke(s1, 2, 0.25f, Steam, new Vector3(0.1f, 1.0f, 0.05f));
            m.Smoke(s2, 2, 0.25f, Steam, new Vector3(0.1f, 1.0f, 0.05f));
            m.LampPos = lamp ?? new Vector3(-0.4f, 0.5f, -0.7f) * k;
            m.Tick(0.5f);
            return m;
        }

        /// <summary>Repair Hub (the Repair Bay): modelled 3 x 3 units. The coil rings on the emitter spire spin, the
        /// nanite tanks pulse, a status light blinks, the exhaust stacks smoke; the repair beam leaves the spire's tip.</summary>
        public static ImportedLabModel RepairHub(Transform f, float w, float d, Color team)
        {
            float k = Mathf.Min(w, d) / 3f;
            var m = new ImportedLabModel("RepairHub", f, k);
            var rings = m.Group("RH_Rings", "Rings");
            var t1 = m.Group("RH_Tank1", "Tank1");
            var t2 = m.Group("RH_Tank2", "Tank2");
            var s1 = m.Spot("RH_Smoke1");
            var s2 = m.Spot("RH_Smoke2");
            var lamp = m.Spot("RH_Lamp");
            m.BeamOrigin = m.Spot("RH_Emitter");
            m.Finish("RepairHub", team, "RH_Light");
            m.Spin(rings, Vector3.up, 120f);
            m.Flicker(t1, 0.05f);
            m.Flicker(t2, 0.05f);
            m.Blink("RH_Light", 1.1f, 0.5f);
            m.Smoke(s1, 3, 0.35f, FurnaceSmoke, new Vector3(0.2f, 1.3f, 0.1f));
            m.Smoke(s2, 3, 0.35f, FurnaceSmoke, new Vector3(0.2f, 1.3f, 0.1f));
            m.LampPos = lamp ?? new Vector3(0f, 0.6f, -1.1f) * k;
            m.Tick(0.5f);
            return m;
        }

        public void Tick(float dt)
        {
            time += dt;
            for (int i = 0; i < spinners.Count; i++)
                if (spinSpeed[i] != 0f) spinners[i].localRotation = Quaternion.AngleAxis(time * spinSpeed[i], spinAxis[i]);
            for (int i = 0; i < swingers.Count; i++)
            {
                float s = Mathf.Sin(time * swingFreq[i] * Mathf.PI * 2f + i), c = Mathf.Cos(time * swingFreq[i] * 1.3f * Mathf.PI * 2f + i);
                swingers[i].localRotation = Quaternion.Euler(swingAmp[i].x * c, swingAmp[i].y * s, swingAmp[i].z * s);
            }
            for (int i = 0; i < blinkers.Count; i++)
            {
                bool on = ((time + blinkPhase[i]) % blinkPeriod[i]) < blinkPeriod[i] * blinkOn[i];
                if (blinkers[i].enabled != on) blinkers[i].enabled = on;
            }
            for (int i = 0; i < flickers.Count; i++)
            {
                float n = Mathf.PerlinNoise(time * 6f, i * 3.7f) - 0.5f;
                float p = 1f + flickerAmount[i] * (n * 2f + 0.3f * Mathf.Sin(time * 3f + i));
                flickers[i].localScale = new Vector3(flickerBase[i].x * (1f + (p - 1f) * 0.5f), flickerBase[i].y * p, flickerBase[i].z * (1f + (p - 1f) * 0.5f));
            }
            for (int i = 0; i < puffs.Count; i++)
            {
                float t = (time * 0.3f + puffPhase[i]) % 1f;
                float s = Mathf.Sin(t * Mathf.PI) * puffSize[i] * scale * (0.6f + 0.6f * t);
                puffs[i].localPosition = puffHome[i] + puffDrift[i] * (t * scale);
                puffs[i].localScale = new Vector3(s, s * 0.8f, s);
            }
        }
    }
}

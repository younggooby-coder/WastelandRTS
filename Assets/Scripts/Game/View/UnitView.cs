using UnityEngine;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// What you see of one simulation unit. It only reads the unit, smoothing its movement between ticks;
    /// it never changes it.
    /// </summary>
    public class UnitView : MonoBehaviour
    {
        public SimUnit Unit { get; private set; }

        SimDriver driver;
        GameObject selectionRing;
        GameObject engagedRing;
        GameObject cargo;
        Renderer cargoRenderer;
        ResourceType shownCargo;
        Transform body;
        Transform rotor;   // helicopters
        Transform gatling; // scout bikes
        Transform turret;  // gun trucks and tanks: turned to face the target
        Transform chinGun; // helicopters
        Renderer beacon;   // mechanics: flashing amber light
        Transform muzzle;  // barrel tip of the turret / chin gun (an empty "Muzzle" child that turns with it)
        float gatlingSpeed;

        public static UnitView Create(SimUnit unit, SimDriver driver, Transform parent)
        {
            var root = new GameObject(unit.Type.Name + " #" + unit.Id + " (P" + unit.Owner + ")");
            root.transform.SetParent(parent, false);
            var view = root.AddComponent<UnitView>();
            view.Unit = unit;
            view.driver = driver;
            view.Build();
            view.Snap();
            return view;
        }

        void Build()
        {
            body = new GameObject("Body").transform;
            body.SetParent(transform, false);
            BuildBody(body, Unit.Type, Unit.Owner, out cargo, out rotor);
            if (cargo != null) cargoRenderer = cargo.GetComponent<Renderer>();
            gatling = body.Find("Gatling");
            turret = body.Find("Turret");
            chinGun = body.Find("Chin gun");
            var beaconT = body.Find("Beacon light");
            if (beaconT != null) beacon = beaconT.GetComponent<Renderer>();
            muzzle = FindChild(body, "Muzzle");   // gun truck / tank turret, helicopter chin gun, bike Gatling or flamer nozzle

            float ring = Unit.Type.Radius.ToFloat() * 2f + 0.9f;
            selectionRing = Visuals.Shape(PrimitiveType.Cylinder, transform, "Selection ring", new Vector3(0f, 0.03f, 0f),
                new Vector3(ring, 0.01f, ring), new Color(0.45f, 0.95f, 0.4f));
            selectionRing.SetActive(false);

            // Red ring while holding on attack-move because an enemy is in range (Phase 3 makes them fire).
            engagedRing = Visuals.Shape(PrimitiveType.Cylinder, transform, "Engaged ring", new Vector3(0f, 0.02f, 0f),
                new Vector3(ring + 0.5f, 0.01f, ring + 0.5f), new Color(0.95f, 0.3f, 0.25f));
            engagedRing.SetActive(false);
        }

        /// <summary>Builds a unit type's model (in its owner's colour) under the given transform. Used by live
        /// units and by the HUD's portraits, which need a picture of units nobody has built yet.</summary>
        public static void BuildBody(Transform body, UnitArchetype type, int owner, out GameObject cargo, out Transform rotor)
        {
            cargo = null;
            rotor = null;
            Color team = Visuals.PlayerColor(owner);
            Color dark = new Color(0.16f, 0.15f, 0.14f);
            Color metal = new Color(0.42f, 0.4f, 0.37f);

            if (type.IsWorker)
            {
                // Scavenger: a little dump truck - cab up front, six wheels, a ribbed tipper bed; the heap in the bed
                // shows what it's carrying.
                Color glass = new Color(0.22f, 0.32f, 0.4f);
                Visuals.Shape(PrimitiveType.Cube, body, "Chassis", new Vector3(0f, 0.42f, 0f), new Vector3(0.8f, 0.14f, 1.6f), dark);
                float[] axles = { 0.55f, -0.3f, -0.6f };
                foreach (float z in axles)
                    for (int i = 0; i < 2; i++)
                    {
                        float x = i == 0 ? -0.42f : 0.42f;
                        Visuals.Shape(PrimitiveType.Cylinder, body, "Wheel", new Vector3(x, 0.26f, z), new Vector3(0.46f, 0.1f, 0.46f), dark)
                            .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                        Visuals.Shape(PrimitiveType.Cylinder, body, "Hub", new Vector3(x * 1.03f, 0.26f, z), new Vector3(0.18f, 0.1f, 0.18f), metal)
                            .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                    }
                // Cab.
                Visuals.Shape(PrimitiveType.Cube, body, "Cab", new Vector3(0f, 0.8f, 0.55f), new Vector3(0.86f, 0.58f, 0.5f), team);
                Visuals.Shape(PrimitiveType.Cube, body, "Windshield", new Vector3(0f, 0.92f, 0.805f), new Vector3(0.72f, 0.24f, 0.03f), glass);
                Visuals.Shape(PrimitiveType.Cube, body, "Side window", new Vector3(-0.435f, 0.92f, 0.6f), new Vector3(0.02f, 0.2f, 0.28f), glass);
                Visuals.Shape(PrimitiveType.Cube, body, "Side window", new Vector3(0.435f, 0.92f, 0.6f), new Vector3(0.02f, 0.2f, 0.28f), glass);
                Visuals.Shape(PrimitiveType.Cube, body, "Grille", new Vector3(0f, 0.62f, 0.805f), new Vector3(0.6f, 0.2f, 0.03f), dark);
                Visuals.Shape(PrimitiveType.Cube, body, "Bumper", new Vector3(0f, 0.42f, 0.86f), new Vector3(0.92f, 0.1f, 0.08f), metal);
                Visuals.Shape(PrimitiveType.Cube, body, "Roof light", new Vector3(0f, 1.11f, 0.6f), new Vector3(0.3f, 0.05f, 0.08f), new Color(1f, 0.7f, 0.2f));
                Visuals.Shape(PrimitiveType.Cylinder, body, "Exhaust stack", new Vector3(0.38f, 1.02f, 0.3f), new Vector3(0.07f, 0.3f, 0.07f), metal);
                // Tipper bed: floor, ribbed sides, a tall headboard over the cab, tailgate.
                Color bed = team * 0.8f;
                Visuals.Shape(PrimitiveType.Cube, body, "Bed floor", new Vector3(0f, 0.6f, -0.27f), new Vector3(0.9f, 0.06f, 1.05f), bed);
                Visuals.Shape(PrimitiveType.Cube, body, "Bed side", new Vector3(-0.43f, 0.8f, -0.27f), new Vector3(0.05f, 0.36f, 1.05f), bed);
                Visuals.Shape(PrimitiveType.Cube, body, "Bed side", new Vector3(0.43f, 0.8f, -0.27f), new Vector3(0.05f, 0.36f, 1.05f), bed);
                Visuals.Shape(PrimitiveType.Cube, body, "Headboard", new Vector3(0f, 0.92f, 0.25f), new Vector3(0.9f, 0.6f, 0.06f), bed);
                Visuals.Shape(PrimitiveType.Cube, body, "Tailgate", new Vector3(0f, 0.78f, -0.79f), new Vector3(0.9f, 0.32f, 0.05f), team * 0.7f);
                foreach (float z in new[] { -0.62f, -0.27f, 0.08f })
                    for (int i = 0; i < 2; i++)
                        Visuals.Shape(PrimitiveType.Cube, body, "Rib", new Vector3(i == 0 ? -0.465f : 0.465f, 0.8f, z), new Vector3(0.03f, 0.38f, 0.05f), metal);
                cargo = Visuals.Shape(PrimitiveType.Cube, body, "Cargo", new Vector3(0f, 0.82f, -0.29f), new Vector3(0.78f, 0.32f, 0.92f), metal);
                cargo.SetActive(false);
            }
            else if (type.Key == "scout_bike")
            {
                // An armoured trooper on a dirt bike with a six-barrel Gatling under the front (see Models/UnitModels).
                UnitModels.ScoutBike(body, team);
            }
            else if (type.Key == "flame_bike")
            {
                // Armoured trike-bike with twin fuel tanks feeding a flamethrower low under the nose.
                UnitModels.FlameBike(body, team);
            }
            else if (type.Key == "mechanic")
            {
                // Armoured service truck with a welding arm ("Turret") whose green torch tip is the "Muzzle".
                UnitModels.Mechanic(body, team);
            }
            else if (type.Key == "flame_tank")
            {
                // Heavy war-truck with a flame projector turret ("Turret", "Muzzle" at the nozzle) and napalm tanks.
                UnitModels.FlameTank(body, team);
            }
            else if (type.Key == "flame_car")
            {
                // Armoured dune buggy with a pintle flamethrower on a small turret ("Turret", "Muzzle" at the nozzle).
                UnitModels.FlameCar(body, team);
            }
            else if (type.Key == "tank")
            {
                // Heavy armoured war-truck with a big turret on a riser ("Turret" turns toward the target).
                UnitModels.Tank(body, team);
            }
            else if (type.Flying)
            {
                // Helicopter: an attack gunship at rooftop height with a spinning rotor; a dark disc on the ground marks where it is.
                const float alt = FlyHeight;
                Visuals.Shape(PrimitiveType.Cylinder, body, "Ground marker", new Vector3(0f, 0.02f, 0f), new Vector3(1.2f, 0.005f, 1.2f), new Color(0f, 0f, 0f, 0.5f));
                rotor = HelicopterModel.Build(body, team, alt);  // attack gunship, see Models/HelicopterModel
            }
            else
            {
                // Gun truck: an armour-plated war car with a twin-gun roof turret ("Turret").
                UnitModels.GunTruck(body, team);
            }
        }

        public void SetSelected(bool selected) => selectionRing.SetActive(selected);

        /// <summary>Where the unit appears to be (aircraft fly above their ground position), for clicking it.</summary>
        public Vector3 PickPoint => transform.position + (Unit.Type.Flying ? Vector3.up * FlyHeight : Vector3.zero);
        public const float FlyHeight = 3.2f;
        float lift; // aircraft: how far above their usual height they're drawn right now, to clear hills

        /// <summary>Jumps straight to the unit's current position (used when the view is created).</summary>
        public void Snap()
        {
            transform.position = Visuals.ToWorld(Unit.Position);
            if (Unit.Type.Flying)
            {
                lift = TerrainShape.FlyerLift(transform.position.x, transform.position.z);
                transform.position += Vector3.up * lift;
            }
            body.rotation = Facing();
        }

        void LateUpdate()
        {
            // Enemies are only drawn while the local player can see them.
            var world = driver.World;
            bool shown = Unit.Owner == driver.LocalPlayer || world == null || world.Setup.Scenario != Scenario.Sandbox ||
                         world.IsVisible(driver.LocalPlayer, Unit.Position);
            if (body.gameObject.activeSelf != shown) body.gameObject.SetActive(shown);

            Vector3 from = Visuals.ToWorld(Unit.PreviousPosition);
            Vector3 to = Visuals.ToWorld(Unit.Position);
            var p = Vector3.Lerp(from, to, driver.Alpha);
            if (Unit.Type.Flying)
            {
                // Aircraft climb smoothly over hills (and drop back down past them).
                lift = Mathf.MoveTowards(lift, TerrainShape.FlyerLift(p.x, p.z), 7f * Time.deltaTime);
                p.y = lift;
            }
            transform.position = p;
            body.rotation = Quaternion.RotateTowards(body.rotation, Facing(), 540f * Time.deltaTime);
            if (rotor != null) rotor.Rotate(0f, 1080f * Time.deltaTime, 0f, Space.Self);
            if (gatling != null)
            {
                // Spins up while it has a target in range, winds down after.
                bool firing = Unit.TargetId != 0 && !Unit.Chasing;
                gatlingSpeed = Mathf.MoveTowards(gatlingSpeed, firing ? 1440f : 0f, 2400f * Time.deltaTime);
                gatling.Rotate(0f, 0f, gatlingSpeed * Time.deltaTime, Space.Self);
            }
            if (turret != null) Aim(turret, world, 180f);
            if (chinGun != null) Aim(chinGun, world, 240f);
            if (beacon != null)
            {
                bool lit = ((Time.time + Unit.Id * 0.37f) % 0.8f) < 0.4f;
                if (beacon.enabled != lit) beacon.enabled = lit;
            }
            bool engaged = Unit.Engaged && shown;
            if (engagedRing.activeSelf != engaged) engagedRing.SetActive(engaged);

            if (cargo != null)
            {
                bool carrying = Unit.Cargo > 0 && Unit.CargoType != null;
                if (cargo.activeSelf != carrying) cargo.SetActive(carrying);
                if (carrying && shownCargo != Unit.CargoType)
                {
                    shownCargo = Unit.CargoType;
                    cargoRenderer.sharedMaterial = Visuals.MakeMaterial(new Color(shownCargo.R, shownCargo.G, shownCargo.B));
                }
            }
        }

        /// <summary>
        /// World-space tip of the unit's gun, for shot effects: gun truck and tank turret, helicopter chin gun,
        /// scout bike Gatling (barrel tips) and flame bike nozzle. False for units without one (the scavenger).
        /// </summary>
        public bool TryGetMuzzle(out Vector3 worldPos)
        {
            if (muzzle == null) { worldPos = default(Vector3); return false; }
            worldPos = muzzle.position;
            return true;
        }

        static Transform FindChild(Transform t, string name)
        {
            if (t == null) return null;
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                var found = FindChild(t.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>
        /// Turns a gun (yaw only, relative to the body) toward the unit's current target, read from the sim;
        /// with no target it drifts back to straight ahead.
        /// </summary>
        void Aim(Transform gun, SimWorld world, float degreesPerSecond)
        {
            Quaternion want = Quaternion.identity;
            int id = Unit.AimId != 0 ? Unit.AimId : Unit.TargetId; // AimId: also tracks the best target while driving
            if (id != 0 && world != null)
            {
                bool found = false;
                Vector3 target = Vector3.zero;
                if (world.TryGetUnit(id, out var u)) { target = Visuals.ToWorld(u.Position); found = true; }
                else if (world.TryGetBuilding(id, out var b)) { target = Visuals.ToWorld(b.Center); found = true; }
                if (found)
                {
                    Vector3 dir = target - gun.position;
                    dir.y = 0f;
                    if (dir.sqrMagnitude > 0.01f)
                    {
                        Quaternion local = Quaternion.Inverse(body.rotation) * Quaternion.LookRotation(dir);
                        want = Quaternion.Euler(0f, local.eulerAngles.y, 0f);
                    }
                }
            }
            gun.localRotation = Quaternion.RotateTowards(gun.localRotation, want, degreesPerSecond * Time.deltaTime);
        }

        Quaternion Facing()
        {
            var f = new Vector3(Unit.Facing.X.ToFloat(), 0f, Unit.Facing.Y.ToFloat());
            return f.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(f) : body.rotation;
        }
    }
}

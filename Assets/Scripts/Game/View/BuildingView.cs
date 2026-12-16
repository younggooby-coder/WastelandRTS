using UnityEngine;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// Greybox building. Under construction it shows a scaffold frame that rises with progress. When finished
    /// it shows the building in its owner's colour, with a status light: green when the network has full power,
    /// amber when it's short, red when there's none or the building isn't connected to a depository.
    /// Detailed models (HQ, refinery, gate, windmill, factories) live in View/Models and animate from here.
    /// </summary>
    public class BuildingView : MonoBehaviour
    {
        public SimBuilding Building { get; private set; }

        SimWorld world;
        Transform finished, scaffold, turret;
        Renderer statusLight;
        GameObject selectionFrame;
        Material green, amber, red;
        float width, depth;
        bool spotted;   // enemy buildings stay drawn once seen (you remember where they were)
        HqModel hq;
        RefineryModel refinery;
        GateModel gate;
        WindmillModel windmill;
        FactoryModel factory;
        ArmoredFactoryModel armored;
        RepairBayModel repairBay;
        GatlingTowerModel gatlingTower;
        MechanicDepotModel mechanicDepot;
        NitrousPlantModel nitrousPlant;
        RunGunLabModel runGunLab;
        bool gateOpen;
        Vector3? gateTrack;

        static readonly Color Steel = new Color(0.38f, 0.37f, 0.35f);
        static readonly Color DarkSteel = new Color(0.22f, 0.21f, 0.2f);
        static readonly Color Wood = new Color(0.55f, 0.45f, 0.3f);
        static readonly Color Select = new Color(0.45f, 0.95f, 0.4f);

        public static BuildingView Create(SimBuilding b, SimWorld world, Transform parent)
        {
            var go = new GameObject(b.Type.Name + " #" + b.Id + " (P" + b.Owner + ")");
            go.transform.SetParent(parent, false);
            var view = go.AddComponent<BuildingView>();
            view.Building = b;
            view.world = world;
            view.Build();
            view.Refresh();
            return view;
        }

        void Build()
        {
            float tile = MapGrid.TileSize.ToFloat();
            width = Building.Width * tile;
            depth = Building.Height * tile;
            transform.position = new Vector3(Building.X * tile + width / 2f, 0f, Building.Y * tile + depth / 2f);

            green = Visuals.MakeMaterial(new Color(0.3f, 0.9f, 0.35f));
            amber = Visuals.MakeMaterial(new Color(0.95f, 0.7f, 0.2f));
            red = Visuals.MakeMaterial(new Color(0.95f, 0.25f, 0.2f));

            finished = new GameObject("Finished").transform;
            finished.SetParent(transform, false);
            BuildShape(Building.Type.Key, Visuals.PlayerColor(Building.Owner));

            scaffold = new GameObject("Scaffold").transform;
            scaffold.SetParent(transform, false);
            float w = width - 0.4f, d = depth - 0.4f;
            Visuals.Shape(PrimitiveType.Cube, scaffold, "Slab", new Vector3(0f, 0.1f, 0f), new Vector3(w, 0.2f, d), Steel);
            foreach (var corner in new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(-1, 1), new Vector2(1, 1) })
                Visuals.Shape(PrimitiveType.Cube, scaffold, "Post", new Vector3(corner.x * w / 2f, 1.5f, corner.y * d / 2f), new Vector3(0.2f, 3f, 0.2f), Wood);
            Visuals.Shape(PrimitiveType.Cube, scaffold, "Beam", new Vector3(0f, 3f, -d / 2f), new Vector3(w, 0.15f, 0.15f), Wood);
            Visuals.Shape(PrimitiveType.Cube, scaffold, "Beam", new Vector3(0f, 3f, d / 2f), new Vector3(w, 0.15f, 0.15f), Wood);

            // Selection: a thin frame around the footprint.
            selectionFrame = new GameObject("Selection");
            selectionFrame.transform.SetParent(transform, false);
            float t = 0.15f, fw = width + 0.4f, fd = depth + 0.4f;
            Visuals.Shape(PrimitiveType.Cube, selectionFrame.transform, "Edge", new Vector3(0f, 0.05f, -fd / 2f), new Vector3(fw, 0.05f, t), Select);
            Visuals.Shape(PrimitiveType.Cube, selectionFrame.transform, "Edge", new Vector3(0f, 0.05f, fd / 2f), new Vector3(fw, 0.05f, t), Select);
            Visuals.Shape(PrimitiveType.Cube, selectionFrame.transform, "Edge", new Vector3(-fw / 2f, 0.05f, 0f), new Vector3(t, 0.05f, fd), Select);
            Visuals.Shape(PrimitiveType.Cube, selectionFrame.transform, "Edge", new Vector3(fw / 2f, 0.05f, 0f), new Vector3(t, 0.05f, fd), Select);
            selectionFrame.SetActive(false);
        }

        /// <summary>Per-type greybox shapes. Unknown types (added in the data file later) get a plain block.</summary>
        void BuildShape(string key, Color team)
        {
            float w = width - 0.4f, d = depth - 0.4f;
            Transform f = finished;
            float lightHeight = 3f;
            Vector3? lampPos = null;
            switch (key)
            {
                case "command_hq":
                    hq = HqModel.Build(f, w, d, team);
                    lampPos = hq.LampPos;
                    break;
                case "gate":
                    gate = GateModel.Build(f, w, d, team);
                    lampPos = gate.LampPos;
                    break;
                case "windmill":
                    windmill = WindmillModel.Build(f, w, d, team);
                    lampPos = windmill.LampPos;
                    break;
                case "refinery":
                    refinery = RefineryModel.Build(f, w, d, team);
                    lampPos = refinery.LampPos;
                    break;
                case "factory":
                    factory = FactoryModel.Build(f, w, d, team);
                    lampPos = factory.LampPos;
                    break;
                case "armored_factory":
                    armored = ArmoredFactoryModel.Build(f, w, d, team);
                    lampPos = armored.LampPos;
                    break;
                case "damage_upgrade":
                    // A munitions works: squat forge with a smokestack and a stack of shells.
                    Visuals.Shape(PrimitiveType.Cube, f, "Forge", new Vector3(0f, 1.2f, 0f), new Vector3(w, 2.4f, d), Steel);
                    Visuals.Shape(PrimitiveType.Cylinder, f, "Smokestack", new Vector3(w * 0.3f, 3.2f, d * 0.25f), new Vector3(0.6f, 2f, 0.6f), DarkSteel);
                    Visuals.Shape(PrimitiveType.Cube, f, "Stripe", new Vector3(0f, 2.45f, 0f), new Vector3(w * 0.9f, 0.1f, d * 0.25f), team);
                    for (int i = 0; i < 3; i++)
                        Visuals.Shape(PrimitiveType.Cylinder, f, "Shell", new Vector3(-w * 0.3f + i * 0.45f, 2.75f, -d * 0.2f), new Vector3(0.3f, 0.3f, 0.3f), new Color(0.75f, 0.55f, 0.25f));
                    lightHeight = 2.8f;
                    break;
                case "range_upgrade":
                    // An optics lab: a low block with a tall mast and a rangefinder dish.
                    Visuals.Shape(PrimitiveType.Cube, f, "Lab", new Vector3(0f, 1f, 0f), new Vector3(w, 2f, d), Steel);
                    Visuals.Shape(PrimitiveType.Cylinder, f, "Mast", new Vector3(0f, 3.5f, 0f), new Vector3(0.25f, 1.6f, 0.25f), DarkSteel);
                    Visuals.Shape(PrimitiveType.Cylinder, f, "Dish", new Vector3(0f, 5.2f, -0.2f), new Vector3(1.6f, 0.08f, 1.6f), team)
                        .transform.localRotation = Quaternion.Euler(60f, 0f, 0f);
                    Visuals.Shape(PrimitiveType.Cube, f, "Stripe", new Vector3(0f, 2.05f, 0f), new Vector3(w * 0.9f, 0.1f, d * 0.25f), team * 0.8f);
                    lightHeight = 2.4f;
                    break;
                case "gatling_tower":
                    // Fortified scrap-metal tower; the turret pivot stays at 3.1 m (EffectsView's shot height).
                    gatlingTower = GatlingTowerModel.Build(f, w, d, team);
                    turret = gatlingTower.Turret;
                    lampPos = gatlingTower.LampPos;
                    break;
                case "nitrous_plant":
                    nitrousPlant = NitrousPlantModel.Build(f, w, d, team);
                    lampPos = nitrousPlant.LampPos;
                    break;
                case "runngun_lab":
                    runGunLab = RunGunLabModel.Build(f, w, d, team);
                    lampPos = runGunLab.LampPos;
                    break;
                case "mechanic_depot":
                    mechanicDepot = MechanicDepotModel.Build(f, w, d, team);
                    lampPos = mechanicDepot.LampPos;
                    break;
                case "repair_bay":
                    // The beacon's emitter stays at BeamOrigin (w*0.35, 3.3, d*0.35), where EffectsView starts the beam.
                    repairBay = RepairBayModel.Build(f, w, d, team);
                    lampPos = repairBay.LampPos;
                    break;
                default:
                    Visuals.Shape(PrimitiveType.Cube, f, "Block", new Vector3(0f, 1.5f, 0f), new Vector3(w, 3f, d), team * 0.7f);
                    lightHeight = 3.3f;
                    break;
            }
            var lamp = Visuals.Shape(PrimitiveType.Sphere, f, "Status light", lampPos ?? new Vector3(w / 2f - 0.4f, lightHeight, -d / 2f + 0.4f), Vector3.one * 0.45f, Color.white);
            statusLight = lamp.GetComponent<Renderer>();
        }

        public void SetSelected(bool selected) => selectionFrame.SetActive(selected);

        public enum Status { Building, Powered, LowPower, NoPower, NoDepository }

        /// <summary>The state the status light shows (also used by the HUD).</summary>
        public Status CurrentStatus
        {
            get
            {
                if (!Building.IsComplete) return Status.Building;
                var net = world.NetworkOf(Building);
                bool needsDepository = Building.Type.Trains.Count > 0 || Building.Type.Produces != null ||
                                       Building.Type.UpgradeDamage > Fix.Zero || Building.Type.UpgradeRange > Fix.Zero;
                if (needsDepository && (net == null || net.Depositories.Count == 0)) return Status.NoDepository;
                if (Building.Type.PowerDemand <= 0 && Building.Type.DropOff.Count == 0) return Status.Powered;
                Fix ratio = net != null ? net.PowerRatio : Fix.Zero;
                if (ratio >= Fix.One) return Status.Powered;
                return ratio > Fix.Zero ? Status.LowPower : Status.NoPower;
            }
        }

        /// <summary>Called by WorldView with the local player each frame.</summary>
        public void Refresh(int localPlayer)
        {
            if (Building.Owner != localPlayer && world.Setup.Scenario == Scenario.Sandbox && !spotted)
            {
                spotted = world.IsVisible(localPlayer, Building.Center);
                bool hide = !spotted;
                if (finished.gameObject.activeSelf == hide || scaffold.gameObject.activeSelf == hide)
                {
                    finished.gameObject.SetActive(false);
                    scaffold.gameObject.SetActive(false);
                }
                if (hide) return;
            }
            Refresh();
        }

        public void Refresh()
        {
            bool done = Building.IsComplete;
            if (finished.gameObject.activeSelf != done) finished.gameObject.SetActive(done);
            if (scaffold.gameObject.activeSelf == done) scaffold.gameObject.SetActive(!done);
            if (!done)
            {
                float f = Building.BuildFraction.ToFloat();
                scaffold.localScale = new Vector3(1f, Mathf.Lerp(0.15f, 1f, f), 1f);
                return;
            }

            var status = CurrentStatus;
            statusLight.sharedMaterial = status == Status.Powered ? green : status == Status.LowPower ? amber : red;

            if (hq != null) hq.Tick(Time.deltaTime);
            if (windmill != null) windmill.Tick(Time.deltaTime);
            if (factory != null) factory.Tick(Time.deltaTime, Building.Queue.Count > 0 && Building.HeadPaid);
            if (gatlingTower != null) gatlingTower.Tick(Time.deltaTime, Building.TargetId != 0);
            if (mechanicDepot != null) mechanicDepot.Tick(Time.deltaTime);
            if (nitrousPlant != null) nitrousPlant.Tick(Time.deltaTime);
            if (runGunLab != null) runGunLab.Tick(Time.deltaTime);
            if (repairBay != null) repairBay.Tick(Time.deltaTime, Building.TargetId != 0);
            if (armored != null) armored.Tick(Time.deltaTime, Building.Queue.Count > 0 && Building.HeadPaid);
            if (refinery != null)
                refinery.Tick(Time.deltaTime, status == Status.Powered ? 1f : status == Status.LowPower ? 0.5f : 0.15f);
            if (gate != null)
            {
                if ((Time.frameCount + Building.Id) % 5 == 0) gateOpen = FriendlyUnitAtGate(out gateTrack);
                gate.Tick(Time.deltaTime, gateOpen, gateTrack);
            }
            if (turret != null && Building.TargetId != 0)
            {
                Vector3 target;
                if (world.TryGetUnit(Building.TargetId, out var u)) target = Visuals.ToWorld(u.Position);
                else if (world.TryGetBuilding(Building.TargetId, out var tb)) target = Visuals.ToWorld(tb.Center);
                else return;
                Vector3 dir = target - turret.position;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f)
                    turret.rotation = Quaternion.RotateTowards(turret.rotation, Quaternion.LookRotation(dir), 360f * Time.deltaTime);
            }
        }

        /// <summary>
        /// Gates open for the owner's ground units on or within 1.5 tiles of the footprint (read-only, no allocations).
        /// nearest: the closest such unit within 4 tiles of the centre, for the scanner head to follow (null if none).
        /// </summary>
        bool FriendlyUnitAtGate(out Vector3? nearest)
        {
            nearest = null;
            float tile = MapGrid.TileSize.ToFloat(), pad = 1.5f * tile;
            float minX = Building.X * tile - pad, maxX = (Building.X + Building.Width) * tile + pad;
            float minZ = Building.Y * tile - pad, maxZ = (Building.Y + Building.Height) * tile + pad;
            float cx = (Building.X + Building.Width / 2f) * tile, cz = (Building.Y + Building.Height / 2f) * tile;
            float best = 16f * tile * tile;
            bool open = false;
            var units = world.Units;
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                if (u.Owner != Building.Owner || u.Type.Flying || !u.IsAlive) continue;
                float x = u.Position.X.ToFloat(), z = u.Position.Y.ToFloat();
                if (x >= minX && x <= maxX && z >= minZ && z <= maxZ) open = true;
                float d2 = (x - cx) * (x - cx) + (z - cz) * (z - cz);
                if (d2 < best) { best = d2; nearest = new Vector3(x, 0f, z); }
            }
            return open;
        }

        /// <summary>Where a repair beam starts (the beacon), in world space.</summary>
        public Vector3 BeamOrigin => transform.position + new Vector3((width - 0.4f) * 0.35f, 3.3f, (depth - 0.4f) * 0.35f);
    }
}

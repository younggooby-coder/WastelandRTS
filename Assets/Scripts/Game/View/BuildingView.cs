using UnityEngine;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// Greybox building. Under construction it shows an iron-girder blueprint that goes up with progress. When finished
    /// it shows the building in its owner's colour, with a status light: green when the network has full power,
    /// amber when it's short, red when there's none or the building isn't connected to a depository.
    /// Detailed models (HQ, refinery, gate, windmill, factories) live in View/Models and animate from here.
    /// </summary>
    public class BuildingView : MonoBehaviour
    {
        public SimBuilding Building { get; private set; }

        SimWorld world;
        Transform finished, scaffold, turret;
        BlueprintModel blueprint;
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
        BallisticsLabModel ballisticsLab;
        NapalmWorksModel napalmWorks;
        ImportedLabModel importedLab;   // a lab modelled in Blender (Fire, Gun, Nitrous)
        ResistancesLabModel resistancesLab;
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
            float bx = Building.X * tile + width / 2f, bz = Building.Y * tile + depth / 2f;
            transform.position = new Vector3(bx, TerrainShape.HeightAt(bx, bz), bz); // mesa tops are raised

            green = Visuals.MakeMaterial(new Color(0.3f, 0.9f, 0.35f));
            amber = Visuals.MakeMaterial(new Color(0.95f, 0.7f, 0.2f));
            red = Visuals.MakeMaterial(new Color(0.95f, 0.25f, 0.2f));

            finished = new GameObject("Finished").transform;
            finished.SetParent(transform, false);
            BuildShape(Building.Type.Key, Visuals.PlayerColor(Building.Owner));

            // Construction: an iron-girder blueprint that goes up piece by piece (View/Models/BlueprintModel).
            blueprint = BlueprintModel.Build(transform, width - 0.4f, depth - 0.4f, Visuals.PlayerColor(Building.Owner));
            scaffold = blueprint.Root;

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
                case "ballistics_lab":
                    if (ImportedModel.Available("GunLab")) { importedLab = ImportedLabModel.GunLab(f, w, d, team); lampPos = importedLab.LampPos; break; }
                    ballisticsLab = BallisticsLabModel.Build(f, w, d, team);
                    lampPos = ballisticsLab.LampPos;
                    break;
                case "napalm_works":
                    if (ImportedModel.Available("FireLab")) { importedLab = ImportedLabModel.FireLab(f, w, d, team); lampPos = importedLab.LampPos; break; }
                    napalmWorks = NapalmWorksModel.Build(f, w, d, team);
                    lampPos = napalmWorks.LampPos;
                    break;
                case "resistances_lab":
                    if (ImportedModel.Available("DefenseLab")) { importedLab = ImportedLabModel.DefenseLab(f, w, d, team); lampPos = importedLab.LampPos; break; }
                    resistancesLab = ResistancesLabModel.Build(f, w, d, team);
                    lampPos = resistancesLab.LampPos;
                    break;
                case "gatling_tower":
                    // Fortified scrap-metal tower; the turret pivot stays at 3.1 m (EffectsView's shot height).
                    gatlingTower = GatlingTowerModel.Build(f, w, d, team);
                    turret = gatlingTower.Turret;
                    lampPos = gatlingTower.LampPos;
                    break;
                case "nitrous_plant":
                    if (ImportedModel.Available("NitrousLab")) { importedLab = ImportedLabModel.NitrousLab(f, w, d, team); lampPos = importedLab.LampPos; break; }
                    nitrousPlant = NitrousPlantModel.Build(f, w, d, team);
                    lampPos = nitrousPlant.LampPos;
                    break;
                case "runngun_lab":
                    if (ImportedModel.Available("RunGunLab")) { importedLab = ImportedLabModel.RunGunLab(f, w, d, team); lampPos = importedLab.LampPos; break; }
                    runGunLab = RunGunLabModel.Build(f, w, d, team);
                    lampPos = runGunLab.LampPos;
                    break;
                case "mechanic_depot":
                    if (ImportedModel.Available("MechDepot")) { importedLab = ImportedLabModel.MechDepot(f, w, d, team); lampPos = importedLab.LampPos; break; }
                    mechanicDepot = MechanicDepotModel.Build(f, w, d, team);
                    lampPos = mechanicDepot.LampPos;
                    break;
                case "repair_bay":
                    if (ImportedModel.Available("RepairHub"))
                    {
                        importedLab = ImportedLabModel.RepairHub(f, w, d, team);
                        lampPos = importedLab.LampPos;
                        beamLocal = importedLab.BeamOrigin;
                        break;
                    }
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
                bool needsDepository = Building.Type.Trains.Count > 0 || Building.Type.Produces != null;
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
                spotted = !FogView.ShowFog || world.IsVisible(localPlayer, Building.Center); // fog switched off: everything shows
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
                blueprint.SetProgress(f);
                blueprint.Tick(Time.deltaTime);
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
            if (ballisticsLab != null) ballisticsLab.Tick(Time.deltaTime);
            if (napalmWorks != null) napalmWorks.Tick(Time.deltaTime);
            if (importedLab != null) importedLab.Tick(Time.deltaTime);
            if (resistancesLab != null) resistancesLab.Tick(Time.deltaTime);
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
        public Vector3 BeamOrigin => transform.position + (beamLocal ?? new Vector3((width - 0.4f) * 0.35f, 3.3f, (depth - 0.4f) * 0.35f));
        Vector3? beamLocal;   // a Blender model's emitter (the Repair Hub's spire tip), in the building's space
    }
}

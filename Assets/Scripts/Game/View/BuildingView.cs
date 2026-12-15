using UnityEngine;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// Greybox building. Under construction it shows a scaffold frame that rises with progress. When finished
    /// it shows the building in its owner's colour, with a status light: green when the network has full power,
    /// amber when it's short, red when there's none or the building isn't connected to a depository.
    /// Windmill blades turn when there's wind (i.e. once it's built).
    /// </summary>
    public class BuildingView : MonoBehaviour
    {
        public SimBuilding Building { get; private set; }

        SimWorld world;
        Transform finished, scaffold, blades;
        Renderer statusLight;
        GameObject selectionFrame;
        Material green, amber, red;
        float width, depth;
        bool spotted;   // enemy buildings stay drawn once seen (you remember where they were)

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
            switch (key)
            {
                case "depository":
                    Visuals.Shape(PrimitiveType.Cube, f, "Hall", new Vector3(0f, 1.5f, 0f), new Vector3(w, 3f, d), Steel);
                    Visuals.Shape(PrimitiveType.Cube, f, "Roof stripe", new Vector3(0f, 3.05f, 0f), new Vector3(w * 0.9f, 0.1f, d * 0.3f), team);
                    Visuals.Shape(PrimitiveType.Cylinder, f, "Silo", new Vector3(w * 0.3f, 2.5f, d * 0.25f), new Vector3(1.6f, 2.5f, 1.6f), DarkSteel);
                    Visuals.Shape(PrimitiveType.Cylinder, f, "Silo", new Vector3(-w * 0.3f, 2.2f, d * 0.25f), new Vector3(1.4f, 2.2f, 1.4f), DarkSteel);
                    Visuals.Shape(PrimitiveType.Cube, f, "Bay door", new Vector3(0f, 1f, -d / 2f - 0.01f), new Vector3(w * 0.45f, 2f, 0.1f), DarkSteel);
                    lightHeight = 5.2f;
                    break;
                case "windmill":
                    Visuals.Shape(PrimitiveType.Cube, f, "Base", new Vector3(0f, 0.25f, 0f), new Vector3(w, 0.5f, d), Steel);
                    Visuals.Shape(PrimitiveType.Cylinder, f, "Mast", new Vector3(0f, 3.5f, 0f), new Vector3(0.35f, 3.5f, 0.35f), DarkSteel);
                    Visuals.Shape(PrimitiveType.Cube, f, "Tail", new Vector3(0f, 7f, 0.9f), new Vector3(0.08f, 0.6f, 1.2f), team);
                    blades = new GameObject("Blades").transform;
                    blades.SetParent(f, false);
                    blades.localPosition = new Vector3(0f, 7f, -0.35f);
                    for (int i = 0; i < 3; i++)
                    {
                        var arm = new GameObject("Arm").transform;
                        arm.SetParent(blades, false);
                        arm.localRotation = Quaternion.Euler(0f, 0f, i * 120f);
                        Visuals.Shape(PrimitiveType.Cube, arm, "Blade", new Vector3(0f, 1.3f, 0f), new Vector3(0.35f, 2.6f, 0.05f), Steel * 1.2f);
                    }
                    lightHeight = 1f;
                    break;
                case "refinery":
                    Visuals.Shape(PrimitiveType.Cube, f, "Pad", new Vector3(0f, 0.2f, 0f), new Vector3(w, 0.4f, d), Steel);
                    Visuals.Shape(PrimitiveType.Cylinder, f, "Tank", new Vector3(-w * 0.2f, 1.6f, 0f), new Vector3(2.2f, 1.4f, 2.2f), team * 0.85f);
                    Visuals.Shape(PrimitiveType.Cylinder, f, "Column", new Vector3(w * 0.28f, 3f, -d * 0.2f), new Vector3(0.7f, 3f, 0.7f), DarkSteel);
                    Visuals.Shape(PrimitiveType.Cylinder, f, "Flare stack", new Vector3(w * 0.3f, 3.5f, d * 0.3f), new Vector3(0.25f, 3.5f, 0.25f), Steel);
                    lightHeight = 3.4f;
                    break;
                case "garage":
                    Visuals.Shape(PrimitiveType.Cube, f, "Shed", new Vector3(0f, 1.75f, 0f), new Vector3(w, 3.5f, d), Steel);
                    Visuals.Shape(PrimitiveType.Cube, f, "Roof", new Vector3(0f, 3.6f, 0f), new Vector3(w + 0.2f, 0.25f, d + 0.2f), team * 0.8f);
                    Visuals.Shape(PrimitiveType.Cube, f, "Door", new Vector3(0f, 1.3f, -d / 2f - 0.01f), new Vector3(w * 0.6f, 2.6f, 0.1f), DarkSteel);
                    Visuals.Shape(PrimitiveType.Cube, f, "Stripe", new Vector3(0f, 2.8f, -d / 2f - 0.02f), new Vector3(w * 0.6f, 0.2f, 0.05f), team);
                    lightHeight = 4f;
                    break;
                default:
                    Visuals.Shape(PrimitiveType.Cube, f, "Block", new Vector3(0f, 1.5f, 0f), new Vector3(w, 3f, d), team * 0.7f);
                    lightHeight = 3.3f;
                    break;
            }
            var lamp = Visuals.Shape(PrimitiveType.Sphere, f, "Status light", new Vector3(w / 2f - 0.4f, lightHeight, -d / 2f + 0.4f), Vector3.one * 0.45f, Color.white);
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

            if (blades != null) blades.Rotate(0f, 0f, 120f * Time.deltaTime, Space.Self);
        }
    }
}

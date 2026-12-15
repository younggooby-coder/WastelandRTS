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
            Color team = Visuals.PlayerColor(Unit.Owner);
            Color dark = new Color(0.16f, 0.15f, 0.14f);
            Color metal = new Color(0.42f, 0.4f, 0.37f);

            body = new GameObject("Body").transform;
            body.SetParent(transform, false);

            if (Unit.Type.IsWorker)
            {
                // Scavenger: a small flatbed with a crane arm; the load on the bed shows what it's carrying.
                Visuals.Shape(PrimitiveType.Cube, body, "Chassis", new Vector3(0f, 0.45f, 0f), new Vector3(0.95f, 0.35f, 1.5f), team);
                Visuals.Shape(PrimitiveType.Cube, body, "Cab", new Vector3(0f, 0.85f, 0.45f), new Vector3(0.85f, 0.45f, 0.55f), team * 0.8f);
                Visuals.Shape(PrimitiveType.Cube, body, "Crane", new Vector3(0.3f, 1.05f, -0.35f), new Vector3(0.12f, 0.12f, 0.9f), metal)
                    .transform.localRotation = Quaternion.Euler(-25f, 0f, 0f);
                for (int i = 0; i < 4; i++)
                {
                    float x = i % 2 == 0 ? -0.45f : 0.45f, z = i < 2 ? 0.5f : -0.5f;
                    Visuals.Shape(PrimitiveType.Cylinder, body, "Wheel", new Vector3(x, 0.28f, z), new Vector3(0.5f, 0.08f, 0.5f), dark)
                        .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                }
                cargo = Visuals.Shape(PrimitiveType.Cube, body, "Cargo", new Vector3(0f, 0.85f, -0.35f), new Vector3(0.7f, 0.4f, 0.7f), metal);
                cargoRenderer = cargo.GetComponent<Renderer>();
                cargo.SetActive(false);
            }
            else if (Unit.Type.Key == "scout_bike")
            {
                Visuals.Shape(PrimitiveType.Cube, body, "Frame", new Vector3(0f, 0.45f, 0f), new Vector3(0.35f, 0.35f, 1.3f), team);
                Visuals.Shape(PrimitiveType.Cylinder, body, "Front wheel", new Vector3(0f, 0.3f, 0.55f), new Vector3(0.6f, 0.08f, 0.6f), dark)
                    .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                Visuals.Shape(PrimitiveType.Cylinder, body, "Back wheel", new Vector3(0f, 0.3f, -0.55f), new Vector3(0.6f, 0.08f, 0.6f), dark)
                    .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                Visuals.Shape(PrimitiveType.Cube, body, "Rider", new Vector3(0f, 0.85f, -0.1f), new Vector3(0.3f, 0.5f, 0.3f), metal);
            }
            else
            {
                Visuals.Shape(PrimitiveType.Cube, body, "Chassis", new Vector3(0f, 0.55f, 0f), new Vector3(1.3f, 0.5f, 2.2f), team);
                Visuals.Shape(PrimitiveType.Cube, body, "Cab", new Vector3(0f, 1.05f, 0.55f), new Vector3(1.15f, 0.5f, 0.8f), team * 0.8f);
                Visuals.Shape(PrimitiveType.Cube, body, "Gun mount", new Vector3(0f, 1.0f, -0.45f), new Vector3(0.5f, 0.4f, 0.5f), metal);
                Visuals.Shape(PrimitiveType.Cylinder, body, "Barrel", new Vector3(0f, 1.1f, 0.15f), new Vector3(0.12f, 0.55f, 0.12f), dark)
                    .transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                for (int i = 0; i < 4; i++)
                {
                    float x = i % 2 == 0 ? -0.62f : 0.62f, z = i < 2 ? 0.7f : -0.7f;
                    Visuals.Shape(PrimitiveType.Cylinder, body, "Wheel", new Vector3(x, 0.35f, z), new Vector3(0.7f, 0.1f, 0.7f), dark)
                        .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                }
            }

            float ring = Unit.Type.Radius.ToFloat() * 2f + 0.9f;
            selectionRing = Visuals.Shape(PrimitiveType.Cylinder, transform, "Selection ring", new Vector3(0f, 0.03f, 0f),
                new Vector3(ring, 0.01f, ring), new Color(0.45f, 0.95f, 0.4f));
            selectionRing.SetActive(false);

            // Red ring while holding on attack-move because an enemy is in range (Phase 3 makes them fire).
            engagedRing = Visuals.Shape(PrimitiveType.Cylinder, transform, "Engaged ring", new Vector3(0f, 0.02f, 0f),
                new Vector3(ring + 0.5f, 0.01f, ring + 0.5f), new Color(0.95f, 0.3f, 0.25f));
            engagedRing.SetActive(false);
        }

        public void SetSelected(bool selected) => selectionRing.SetActive(selected);

        /// <summary>Jumps straight to the unit's current position (used when the view is created).</summary>
        public void Snap()
        {
            transform.position = Visuals.ToWorld(Unit.Position);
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
            transform.position = Vector3.Lerp(from, to, driver.Alpha);
            body.rotation = Quaternion.RotateTowards(body.rotation, Facing(), 540f * Time.deltaTime);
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

        Quaternion Facing()
        {
            var f = new Vector3(Unit.Facing.X.ToFloat(), 0f, Unit.Facing.Y.ToFloat());
            return f.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(f) : body.rotation;
        }
    }
}

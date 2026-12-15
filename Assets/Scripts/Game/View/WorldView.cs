using System.Collections.Generic;
using UnityEngine;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// Builds the greybox wasteland from the simulation's map (ground, old streets, ruined buildings) and keeps
    /// a view for every unit, resource node and building, plus the pipes. Views only read the simulation.
    /// Random numbers here are for looks only and never affect the game.
    /// </summary>
    public class WorldView : MonoBehaviour
    {
        public SimDriver driver;

        readonly Dictionary<int, UnitView> views = new Dictionary<int, UnitView>();
        readonly Dictionary<int, NodeView> nodeViews = new Dictionary<int, NodeView>();
        readonly Dictionary<int, BuildingView> buildingViews = new Dictionary<int, BuildingView>();
        readonly List<int> stale = new List<int>();
        Transform mapRoot, unitRoot, nodeRoot, buildingRoot;
        PipeView pipes;

        public IEnumerable<UnitView> Views => views.Values;
        public IEnumerable<BuildingView> BuildingViews => buildingViews.Values;
        public bool TryGetView(int unitId, out UnitView view) => views.TryGetValue(unitId, out view);
        public bool TryGetBuildingView(int id, out BuildingView view) => buildingViews.TryGetValue(id, out view);
        public bool TryGetNodeView(int id, out NodeView view) => nodeViews.TryGetValue(id, out view);

        static readonly Color Dust = new Color(0.47f, 0.41f, 0.32f);
        static readonly Color Ash = new Color(0.36f, 0.33f, 0.29f);
        static readonly Color Asphalt = new Color(0.22f, 0.21f, 0.2f);
        static readonly Color[] Concrete =
        {
            new Color(0.52f, 0.5f, 0.46f), new Color(0.44f, 0.42f, 0.4f),
            new Color(0.5f, 0.43f, 0.36f), new Color(0.38f, 0.37f, 0.36f)
        };
        static readonly Color[] Rust =
        {
            new Color(0.45f, 0.24f, 0.13f), new Color(0.36f, 0.27f, 0.2f),
            new Color(0.3f, 0.32f, 0.3f), new Color(0.5f, 0.36f, 0.2f)
        };

        void Awake()
        {
            if (driver == null) driver = GetComponent<SimDriver>();
            driver.WorldChanged += Rebuild;
            if (driver.World != null) Rebuild(driver.World);
        }

        void OnDestroy()
        {
            if (driver != null) driver.WorldChanged -= Rebuild;
        }

        void Rebuild(SimWorld world)
        {
            if (mapRoot != null) Destroy(mapRoot.gameObject);
            if (unitRoot != null) Destroy(unitRoot.gameObject);
            if (nodeRoot != null) Destroy(nodeRoot.gameObject);
            if (buildingRoot != null) Destroy(buildingRoot.gameObject);
            if (pipes != null) pipes.Destroy();
            views.Clear();
            nodeViews.Clear();
            buildingViews.Clear();

            mapRoot = new GameObject("Map").transform;
            unitRoot = new GameObject("Units").transform;
            nodeRoot = new GameObject("Resources").transform;
            buildingRoot = new GameObject("Buildings").transform;
            pipes = new PipeView();
            BuildMap(world.Map);
            SyncUnits();
            SyncNodes();
            SyncBuildings();
        }

        void LateUpdate()
        {
            if (driver.World == null) return;
            SyncUnits();
            SyncNodes();
            SyncBuildings();
            pipes.Sync(driver.World, driver.LocalPlayer);
        }

        void SyncNodes()
        {
            var world = driver.World;
            foreach (var node in world.Nodes)
            {
                if (!nodeViews.TryGetValue(node.Id, out var view))
                {
                    view = NodeView.Create(node, world.Map, nodeRoot);
                    nodeViews.Add(node.Id, view);
                }
                view.Refresh();
            }
            if (nodeViews.Count == world.Nodes.Count) return;
            stale.Clear();
            foreach (var id in nodeViews.Keys) if (!world.TryGetNode(id, out _)) stale.Add(id);
            foreach (var id in stale)
            {
                Destroy(nodeViews[id].gameObject);
                nodeViews.Remove(id);
            }
        }

        void SyncBuildings()
        {
            var world = driver.World;
            foreach (var b in world.Buildings)
            {
                if (!buildingViews.TryGetValue(b.Id, out var view))
                {
                    view = BuildingView.Create(b, world, buildingRoot);
                    buildingViews.Add(b.Id, view);
                }
                view.Refresh(driver.LocalPlayer);
            }
            if (buildingViews.Count == world.Buildings.Count) return;
            stale.Clear();
            foreach (var id in buildingViews.Keys) if (!world.TryGetBuilding(id, out _)) stale.Add(id);
            foreach (var id in stale)
            {
                Destroy(buildingViews[id].gameObject);
                buildingViews.Remove(id);
            }
        }

        /// <summary>Creates views for new units and removes views whose unit is gone.</summary>
        void SyncUnits()
        {
            var world = driver.World;
            if (world == null) return;

            foreach (var unit in world.Units)
                if (!views.ContainsKey(unit.Id))
                    views.Add(unit.Id, UnitView.Create(unit, driver, unitRoot));

            if (views.Count == world.Units.Count) return;
            stale.Clear();
            foreach (var id in views.Keys)
                if (!world.TryGetUnit(id, out _)) stale.Add(id);
            foreach (var id in stale)
            {
                Destroy(views[id].gameObject);
                views.Remove(id);
            }
        }

        // ---------- Map ----------

        void BuildMap(MapGrid map)
        {
            var rng = new System.Random(map.Seed); // visual variety only
            float tile = MapGrid.TileSize.ToFloat();
            float w = map.WorldWidth.ToFloat(), h = map.WorldHeight.ToFloat();

            // Ground (top surface at y = 0) with a skirt so the edge doesn't look paper thin.
            Visuals.Shape(PrimitiveType.Cube, mapRoot, "Ground", new Vector3(w / 2f, -1f, h / 2f), new Vector3(w + 40f, 2f, h + 40f), Dust);

            // Ash and scorch patches.
            for (int i = 0; i < 40; i++)
            {
                float size = 6f + (float)rng.NextDouble() * 22f;
                var p = new Vector3((float)rng.NextDouble() * w, 0.005f + i * 0.0004f, (float)rng.NextDouble() * h);
                var patch = Visuals.Shape(PrimitiveType.Cylinder, mapRoot, "Ash", p, new Vector3(size, 0.005f, size * (0.6f + (float)rng.NextDouble() * 0.8f)), Ash);
                patch.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 180f, 0f);
            }

            // Old streets through the city: cracked asphalt on the lines between city lots.
            float lot = MapGrid.LotSize * tile;
            float cityHalf = w * 0.3f + lot;
            float cx = w / 2f, cz = h / 2f;
            for (float s = lot; s < w; s += lot)
            {
                if (Mathf.Abs(s - cx) < cityHalf)
                    Visuals.Shape(PrimitiveType.Cube, mapRoot, "Street NS", new Vector3(s + tile, 0.01f, cz), new Vector3(tile * 2f, 0.02f, cityHalf * 2f), Asphalt);
                if (Mathf.Abs(s - cz) < cityHalf)
                    Visuals.Shape(PrimitiveType.Cube, mapRoot, "Street EW", new Vector3(cx, 0.012f, s + tile), new Vector3(cityHalf * 2f, 0.02f, tile * 2f), Asphalt);
            }

            // Ruined buildings. Wrecks and gas deposits are resource nodes, drawn by NodeView.
            foreach (var ruin in map.Ruins)
                if (ruin.Kind == RuinKind.Building) BuildRuin(ruin, tile, rng);

            // Start areas: a faint pad in each player's colour.
            for (int i = 0; i < map.StartPositions.Count; i++)
            {
                Visuals.Shape(PrimitiveType.Cylinder, mapRoot, "Start P" + i, Visuals.ToWorld(map.StartPositions[i], 0.02f),
                    new Vector3(18f, 0.01f, 18f), Color.Lerp(Dust, Visuals.PlayerColor(i), 0.35f));
            }

            StaticBatchingUtility.Combine(mapRoot.gameObject);
        }

        void BuildRuin(Ruin r, float tile, System.Random rng)
        {
            Color color = Concrete[r.Variant % Concrete.Length];
            float sx = r.W * tile, sz = r.H * tile;
            var center = new Vector3(r.X * tile + sx / 2f, 0f, r.Y * tile + sz / 2f);
            float height = r.Floors * 3f;

            var root = new GameObject("Ruin").transform;
            root.SetParent(mapRoot, false);
            root.position = center;

            // Main shell, slightly inset from its tiles so the blocked area reads clearly.
            Visuals.Shape(PrimitiveType.Cube, root, "Shell", new Vector3(0f, height / 2f, 0f), new Vector3(sx - 0.4f, height, sz - 0.4f), color);

            // A broken upper storey on one side, so the roofline isn't flat.
            if (r.Floors > 1 && rng.NextDouble() < 0.7)
            {
                float part = 0.35f + (float)rng.NextDouble() * 0.4f;
                float extra = 1.5f + (float)rng.NextDouble() * 3f;
                Visuals.Shape(PrimitiveType.Cube, root, "Broken floor",
                    new Vector3((1f - part) * sx * 0.5f * (rng.NextDouble() < 0.5 ? -1f : 1f), height + extra / 2f, 0f),
                    new Vector3((sx - 0.4f) * part, extra, (sz - 0.4f) * (0.5f + (float)rng.NextDouble() * 0.4f)), color * 0.92f);
            }

            // Rubble heaped against the walls.
            int rubble = 2 + rng.Next(4);
            for (int i = 0; i < rubble; i++)
            {
                float size = 0.6f + (float)rng.NextDouble() * 1.4f;
                var p = new Vector3(((float)rng.NextDouble() - 0.5f) * sx, size * 0.3f, ((float)rng.NextDouble() - 0.5f) * sz);
                var chunk = Visuals.Shape(PrimitiveType.Cube, root, "Rubble", p, new Vector3(size, size * 0.6f, size * 0.8f), color * 0.8f);
                chunk.transform.rotation = Quaternion.Euler((float)rng.NextDouble() * 30f, (float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 30f);
            }
        }
    }
}

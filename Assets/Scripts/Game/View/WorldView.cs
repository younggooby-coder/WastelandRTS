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
            ruinsUnderFog.Clear();
            fogStamp = -1;
            fogNodeCount = -1;
            buildingViews.Clear();

            mapRoot = new GameObject("Map").transform;
            unitRoot = new GameObject("Units").transform;
            nodeRoot = new GameObject("Resources").transform;
            buildingRoot = new GameObject("Buildings").transform;
            pipes = new PipeView();
            BuildMap(world.Map);
            ClutterView.Create(world, mapRoot, () => driver.LocalPlayer); // dead trees, rocks...: looks only, hidden under fog till explored
            SyncUnits();
            SyncNodes();
            SyncBuildings();
        }

        GameObject terrainObject;
        int terrainShape = -1;

        void LateUpdate()
        {
            if (driver.World == null) return;
            // A steep road cut through a hill: rebuild the terrain mesh to the new shape.
            TerrainShape.Ensure(driver.World.Map);
            if (terrainObject != null && TerrainShape.Version != terrainShape)
            {
                Destroy(terrainObject);
                BuildTerrain(driver.World.Map, new System.Random(driver.World.Map.Seed));
            }
            SyncUnits();
            SyncNodes();
            SyncBuildings();
            pipes.Sync(driver.World, driver.LocalPlayer);
            UpdateFogHiding(driver.World);
        }

        // ---------- True fog of war ----------
        // Unexplored ground is solid black, but ruined buildings stand taller than the fog sheet and resource
        // spots would give the map away, so each is hidden until the local player has explored any tile it covers
        // (then it stays, as remembered terrain). Units and buildings hide themselves by what's visible now.

        class FogHidden { public GameObject Go; public int X, Y, W, H; }
        readonly List<FogHidden> ruinsUnderFog = new List<FogHidden>();
        int fogStamp = -1, fogPlayer = -1;
        bool fogWasOn;

        void UpdateFogHiding(SimWorld world)
        {
            bool fogOn = FogView.ShowFog && world.Setup.Scenario == Scenario.Sandbox;
            bool nodesChanged = nodeViews.Count != fogNodeCount;
            if (world.VisionStamp == fogStamp && driver.LocalPlayer == fogPlayer && fogOn == fogWasOn && !nodesChanged) return;
            fogStamp = world.VisionStamp;
            fogPlayer = driver.LocalPlayer;
            fogWasOn = fogOn;
            fogNodeCount = nodeViews.Count;
            int me = driver.LocalPlayer;
            foreach (var h in ruinsUnderFog)
            {
                if (h.Go == null) continue;
                bool show = !fogOn || Explored(world, me, h.X, h.Y, h.W, h.H);
                if (h.Go.activeSelf != show) h.Go.SetActive(show);
            }
            foreach (var view in nodeViews.Values)
            {
                if (view == null) continue;
                var n = view.Node;
                bool show = !fogOn || Explored(world, me, n.X, n.Y, n.Width, n.Height);
                if (view.gameObject.activeSelf != show) view.gameObject.SetActive(show);
            }
        }

        int fogNodeCount = -1;

        static bool Explored(SimWorld world, int player, int x, int y, int w, int h)
        {
            for (int i = x; i < x + w; i++)
                for (int j = y; j < y + h; j++)
                    if (world.Map.InBounds(i, j) && world.IsExplored(player, i, j)) return true;
            return false;
        }

        void SyncNodes()
        {
            var world = driver.World;
            foreach (var node in world.Nodes)
            {
                if (!nodeViews.TryGetValue(node.Id, out var view))
                {
                    view = NodeView.Create(node, world.Map, nodeRoot);
                    if (node.Type.Key == "ruin") view.gameObject.AddComponent<XRayOccluderMark>(); // units behind ruins show through
                    // Strategic sites have low ground pieces (stains, the oil pool, the sludge): lift them just above the map's
                    // ash patches and old streets (which reach ~2 cm) so those can never cover part of a site.
                    if (node.Type.Key == "gas_deposit" || node.Type.Key == "sulfur_site" || node.Type.Key == "radioactive_site")
                        view.transform.position += Vector3.up * 0.07f;   // (above ground clutter too, which sits 5 cm up)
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
                    view.gameObject.AddComponent<XRayOccluderMark>(); // units behind it show through as silhouettes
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
                {
                    var uv = UnitView.Create(unit, driver, unitRoot);
                    var xray = uv.gameObject.AddComponent<XRayUnit>(); // silhouette when hidden behind a building
                    xray.Model = uv.transform.Find("Body");
                    xray.Owner = unit.Owner;
                    xray.LocalPlayer = driver.LocalPlayer;
                    views.Add(unit.Id, uv);
                }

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

            TerrainShape.Ensure(map);
            bool hills = !TerrainShape.IsFlat;

            // Ground (top surface at y = 0) with a skirt so the edge doesn't look paper thin. With hills, the terrain
            // mesh is the surface and this only shows round the edge, a hair lower so the two never flicker.
            Visuals.Shape(PrimitiveType.Cube, mapRoot, "Ground", new Vector3(w / 2f, hills ? -1.05f : -1f, h / 2f), new Vector3(w + 40f, 2f, h + 40f), Dust);
            TerrainCollider = null;
            if (hills) BuildTerrain(map, rng);

            // Ash and scorch patches.
            for (int i = 0; i < 40; i++)
            {
                float size = 6f + (float)rng.NextDouble() * 22f;
                var p = new Vector3((float)rng.NextDouble() * w, 0.005f + i * 0.0004f, (float)rng.NextDouble() * h);
                if (hills && NearHill(map, p, size * 0.6f + tile)) continue; // only on the valley floor
                if (hills && TerrainShape.HeightAt(p.x, p.z) > 0.01f) continue;  // and not on mesas or ramps
                var patch = Visuals.Shape(PrimitiveType.Cylinder, mapRoot, "Ash", p, new Vector3(size, 0.005f, size * (0.6f + (float)rng.NextDouble() * 0.8f)), Ash);
                patch.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 180f, 0f);
            }

            // Old streets through the city: cracked asphalt on the lines between city lots (the Ruins map only).
            float lot = hills ? float.MaxValue : MapGrid.LotSize * tile;
            float cityHalf = w * 0.3f + lot;
            float cx = w / 2f, cz = h / 2f;
            for (float s = lot; s < w; s += lot)
            {
                if (Mathf.Abs(s - cx) < cityHalf)
                    Visuals.Shape(PrimitiveType.Cube, mapRoot, "Street NS", new Vector3(s + tile, 0.01f, cz), new Vector3(tile * 2f, 0.02f, cityHalf * 2f), Asphalt);
                if (Mathf.Abs(s - cz) < cityHalf)
                    Visuals.Shape(PrimitiveType.Cube, mapRoot, "Street EW", new Vector3(cx, 0.012f, s + tile), new Vector3(cityHalf * 2f, 0.02f, tile * 2f), Asphalt);
            }

            // Ruined buildings, wrecks and gas deposits are all resource nodes now, drawn by NodeView.

            // Start areas: a faint pad in each player's colour.
            for (int i = 0; i < map.StartPositions.Count; i++)
            {
                Visuals.Shape(PrimitiveType.Cylinder, mapRoot, "Start P" + i, Visuals.ToWorld(map.StartPositions[i], 0.02f),
                    new Vector3(18f, 0.01f, 18f), Color.Lerp(Dust, Visuals.PlayerColor(i), 0.35f));
            }

            StaticBatchingUtility.Combine(mapRoot.gameObject);
        }

        static bool NearHill(MapGrid map, Vector3 p, float radius)
        {
            float tile = MapGrid.TileSize.ToFloat();
            for (float dz = -radius; dz <= radius; dz += tile)
                for (float dx = -radius; dx <= radius; dx += tile)
                    if (map.IsHill(Mathf.FloorToInt((p.x + dx) / tile), Mathf.FloorToInt((p.z + dz) / tile))) return true;
            return false;
        }

        /// <summary>The terrain under the mouse (hills), for clicks; null on flat maps.</summary>
        public static MeshCollider TerrainCollider { get; private set; }

        static readonly Color HillLow = new Color(0.4f, 0.31f, 0.23f);
        static readonly Color HillHigh = new Color(0.66f, 0.55f, 0.42f);

        /// <summary>
        /// The hills: one mesh over the whole map with a corner at every tile corner (heights from TerrainShape),
        /// coloured by a small texture - one pixel per tile, dusty valley floor, darker rock low on the hills,
        /// paler sun-bleached tops - smoothed by bilinear filtering and shaded by the light on the slopes.
        /// </summary>
        void BuildTerrain(MapGrid map, System.Random rng)
        {
            float tile = MapGrid.TileSize.ToFloat();
            int cols = TerrainShape.Columns, rows = TerrainShape.Rows;
            var verts = new Vector3[cols * rows];
            var uvs = new Vector2[cols * rows];
            for (int vy = 0; vy < rows; vy++)
                for (int vx = 0; vx < cols; vx++)
                {
                    int i = vy * cols + vx;
                    verts[i] = new Vector3(vx * tile, TerrainShape.CornerHeight(vx, vy), vy * tile);
                    uvs[i] = new Vector2(vx / (float)(cols - 1), vy / (float)(rows - 1));
                }
            var tris = new int[(cols - 1) * (rows - 1) * 6];
            int t = 0;
            for (int vy = 0; vy < rows - 1; vy++)
                for (int vx = 0; vx < cols - 1; vx++)
                {
                    int a = vy * cols + vx, b = a + 1, c = a + cols, d = c + 1;
                    tris[t++] = a; tris[t++] = c; tris[t++] = b;
                    tris[t++] = b; tris[t++] = c; tris[t++] = d;
                }
            var mesh = new Mesh { name = "Terrain", indexFormat = verts.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            var tex = new Texture2D(map.Width, map.Height, TextureFormat.RGBA32, true) { filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[map.Width * map.Height];
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                {
                    // Coloured by how high the ground actually is here (the first hill tiles along a valley edge
                    // can still be flat), blending from the dusty floor into rock and up to pale tops.
                    float hAvg = (TerrainShape.CornerHeight(x, y) + TerrainShape.CornerHeight(x + 1, y) +
                                  TerrainShape.CornerHeight(x, y + 1) + TerrainShape.CornerHeight(x + 1, y + 1)) / 4f;
                    float top = MapGrid.MaxElevation * TerrainShape.LevelHeight;
                    float jitter = (float)rng.NextDouble() * 0.06f - 0.03f;
                    Color rock = Color.Lerp(HillLow, HillHigh, Mathf.Clamp01(hAvg / top));
                    Color c = Color.Lerp(Dust, rock, Mathf.Clamp01(hAvg / 1.5f));
                    px[y * map.Width + x] = new Color(c.r + jitter, c.g + jitter, c.b + jitter * 0.8f);
                }
            tex.SetPixels(px);
            tex.Apply(true);

            var go = new GameObject("Terrain");
            go.transform.SetParent(mapRoot, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mat = new Material(Visuals.MakeMaterial(Color.white)) { mainTexture = tex };
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            TerrainCollider = go.AddComponent<MeshCollider>();
            TerrainCollider.sharedMesh = mesh;
            terrainObject = go;
            terrainShape = TerrainShape.Version;
        }

    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// Map clutter: dead trees, wrecked cars, poles, signs, junk, rocks, craters, ash, bones... Purely for looks:
    /// it isn't part of the game state, never blocks units, buildings or sight, and is laid out from the map's seed
    /// so every player sees the same. Each map type has its own mix (see Recipes). Anything a player puts down over
    /// it - a building, or a pipe, road or wall (as soon as it's placed, not when it's finished) - clears the
    /// clutter on those tiles.
    /// </summary>
    public sealed class ClutterView : MonoBehaviour
    {
        enum Shape { Area, Single, Line }
        enum Near { Anywhere, Ruins, Open }

        /// <summary>One kind of clutter and how much of it a map type gets.</summary>
        sealed class Recipe
        {
            public string Name;
            public Shape Shape;
            public Func<Transform, float, float, int, Transform> Area;    // parent, radius, density, seed
            public Func<Transform, int, Transform> Single;                 // parent, seed
            public Func<Transform, float, int, Transform> Line;            // parent, length (along +Z), seed
            public float RadiusMin = 2f, RadiusMax = 4f;                   // world units (Area; Single uses RadiusMin as its footprint)
            public float LengthMin = 10f, LengthMax = 20f;                 // world units (Line)
            public float DensityMin = 0.3f, DensityMax = 0.9f;
            public float Ruins, Valleys, Mesas;                            // spots per 1000 open tiles on each map type
            public Near Near = Near.Anywhere;
        }

        static readonly List<Recipe> Recipes = new List<Recipe>();

        static void Add(Recipe r) => Recipes.Add(r);

        static ClutterView()
        {
            // ---- Dead forest ----
            Add(new Recipe { Name = "Dead trees", Shape = Shape.Area, Area = (p, r, d, s) => ClutterModels.TreeCluster(p, r, d, s),
                             RadiusMin = 3f, RadiusMax = 6f, DensityMin = 0.35f, DensityMax = 1f, Ruins = 1.6f, Valleys = 4.5f, Mesas = 1.4f, Near = Near.Open });
            RegisterMore();
        }

        /// <summary>The other clutter kinds (props and landscape) register here.</summary>
        static void RegisterMore()
        {
            ClutterCatalog.Register(
                (name, ruins, valleys, mesas, rmin, rmax, dmin, dmax, area, near) =>
                    Add(new Recipe { Name = name, Shape = Shape.Area, Area = area, RadiusMin = rmin, RadiusMax = rmax, DensityMin = dmin, DensityMax = dmax,
                                     Ruins = ruins, Valleys = valleys, Mesas = mesas, Near = (Near)near }),
                (name, ruins, valleys, mesas, footprint, single, near) =>
                    Add(new Recipe { Name = name, Shape = Shape.Single, Single = single, RadiusMin = footprint, RadiusMax = footprint,
                                     Ruins = ruins, Valleys = valleys, Mesas = mesas, Near = (Near)near }),
                (name, ruins, valleys, mesas, lmin, lmax, width, line, near) =>
                    Add(new Recipe { Name = name, Shape = Shape.Line, Line = line, LengthMin = lmin, LengthMax = lmax, RadiusMin = width,
                                     Ruins = ruins, Valleys = valleys, Mesas = mesas, Near = (Near)near }));
        }

        SimWorld world;
        readonly Dictionary<int, List<GameObject>> byTile = new Dictionary<int, List<GameObject>>(); // tile -> clutter pieces standing on it
        bool[] taken;            // tiles a clutter spot already uses (so spots don't pile on top of each other)
        int seenPipeVersion = -1, seenBuildings = -1, seenJobs = -1;
        float nextCheck;
        GameObject atmosphere;

        // Fog of war: each spot stays hidden until the local player has explored a tile it covers (then it stays, like ruins).
        sealed class Spot { public GameObject Go; public int[] Tiles; public bool Shown; }
        readonly List<Spot> spots = new List<Spot>();
        Func<int> localPlayer;
        int fogStamp = -1, fogPlayer = -1;
        bool fogWasOn;

        public static ClutterView Create(SimWorld world, Transform parent, Func<int> localPlayer = null)
        {
            var go = new GameObject("Clutter");
            go.transform.SetParent(parent, false);
            var view = go.AddComponent<ClutterView>();
            view.world = world;
            view.localPlayer = localPlayer;
            view.Build();
            return view;
        }

        void OnDestroy()
        {
            if (atmosphere != null) Destroy(atmosphere);
        }

        // ---------- Layout ----------

        void Build()
        {
            var map = world.Map;
            taken = new bool[map.Width * map.Height];
            var rng = new System.Random(world.Setup.Seed * 7919 + 1234567);
            ClutterCatalog.MapSeed = world.Setup.Seed;
            int open = 0;
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                    if (Free(x, y)) open++;

            var ruins = new List<Ruin>();
            foreach (var r in map.Ruins) if (r.Kind == RuinKind.Building) ruins.Add(r);

            MapType type = world.Setup.MapType;
            int spot = 0;
            foreach (var recipe in Recipes)
            {
                float rate = type == MapType.Valleys ? recipe.Valleys : type == MapType.Mesas ? recipe.Mesas : recipe.Ruins;
                // Rates are per 1000 open tiles; the fractional part is a chance of one more.
                float want = rate * open / 1000f;
                int count = (int)want + (rng.NextDouble() < want - (int)want ? 1 : 0);
                for (int i = 0; i < count; i++)
                    for (int attempt = 0; attempt < 60; attempt++)
                        if (TryPlace(recipe, rng, ruins, spot++, attempt >= 30 ? 0.6f : 1f)) break; // narrow valleys: smaller clumps fit
            }

            // Static clutter never moves: batch it into a few draw calls (animated pieces opt out by living under an
            // "Animated" child, which TryPlace keeps out of the batch).
            foreach (Transform child in transform)
                if (child.GetComponentInChildren<MonoBehaviour>(true) == null) StaticBatchingUtility.Combine(child.gameObject);

            try { atmosphere = WastelandAtmosphereHook.Create(transform, map.Width * MapGrid.TileSize.ToFloat(), map.Height * MapGrid.TileSize.ToFloat(), world.Setup.Seed); }
            catch (Exception e) { Debug.LogWarning("Atmosphere: " + e.Message); }
        }

        /// <summary>Open, flat, untouched ground: no ruin, hill, steep road, resource, building or line, and clear of every base.</summary>
        bool Free(int x, int y)
        {
            var map = world.Map;
            if (!map.InBounds(x, y) || x < 1 || y < 1 || x >= map.Width - 1 || y >= map.Height - 1) return false;
            if (map.IsBlocked(x, y) || map.IsHill(x, y) || map.IsCut(x, y)) return false;
            if (world.NodeAt(x, y) != null || world.BuildingIdAt(x, y) != 0) return false;
            if (world.PipeOwnerAt(x, y) >= 0 || world.RoadOwnerAt(x, y) >= 0 || world.WallOwnerAt(x, y) >= 0) return false;
            float tile = MapGrid.TileSize.ToFloat();
            foreach (var start in map.StartPositions)
            {
                map.WorldToTile(start, out int sx, out int sy);
                if (Math.Abs(x - sx) <= 13 && Math.Abs(y - sy) <= 13) return false; // bases stay tidy
            }
            return true;
        }

        bool TryPlace(Recipe recipe, System.Random rng, List<Ruin> ruins, int index, float shrink)
        {
            var map = world.Map;
            float tile = MapGrid.TileSize.ToFloat();
            float radius = Mathf.Lerp(recipe.RadiusMin, recipe.RadiusMax, (float)rng.NextDouble());
            float length = Mathf.Lerp(recipe.LengthMin, recipe.LengthMax, (float)rng.NextDouble());
            if (recipe.Shape == Shape.Area) radius = Mathf.Max(1.5f, radius * shrink);
            else if (recipe.Shape == Shape.Line) length = Mathf.Max(8f, length * shrink);
            float angle = (float)rng.NextDouble() * 360f;

            // Pick a centre tile: beside a ruin for 'Ruins' kinds, anywhere otherwise.
            int cx, cy;
            if (recipe.Near == Near.Ruins && ruins.Count > 0)
            {
                var r = ruins[rng.Next(ruins.Count)];
                int pad = 1 + Mathf.CeilToInt(radius / tile);
                int side = rng.Next(4);
                cx = side == 0 ? r.X - pad : side == 1 ? r.X + r.W + pad - 1 : r.X + rng.Next(Math.Max(1, r.W));
                cy = side == 2 ? r.Y - pad : side == 3 ? r.Y + r.H + pad - 1 : r.Y + rng.Next(Math.Max(1, r.H));
            }
            else { cx = rng.Next(2, map.Width - 2); cy = rng.Next(2, map.Height - 2); }

            // The tiles it would cover: a disc (Area, Single) or a strip (Line). All must be free, on one floor level.
            var tiles = new List<int>();
            if (recipe.Shape == Shape.Line)
            {
                float rad = angle * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Sin(rad), Mathf.Cos(rad));
                // Line builders lay their piece centred on the origin, along +Z: cover -length/2 .. +length/2.
                int steps = Mathf.CeilToInt(length / (tile * 0.5f));
                int half = Mathf.Max(0, Mathf.CeilToInt(recipe.RadiusMin / tile) - 1);
                for (int s = 0; s <= steps; s++)
                {
                    float d = s * tile * 0.5f - length / 2f;
                    int tx = cx + Mathf.RoundToInt(dir.x * d / tile), ty = cy + Mathf.RoundToInt(dir.y * d / tile);
                    for (int ox = -half; ox <= half; ox++) for (int oy = -half; oy <= half; oy++) AddTile(tiles, tx + ox, ty + oy);
                }
            }
            else
            {
                int rt = Mathf.CeilToInt(radius / tile);
                for (int oy = -rt; oy <= rt; oy++)
                    for (int ox = -rt; ox <= rt; ox++)
                        if (ox * ox + oy * oy <= rt * rt) AddTile(tiles, cx + ox, cy + oy);
            }
            int floor = map.FloorAt(cx, cy);
            foreach (int t in tiles)
            {
                int x = t % map.Width, y = t / map.Width;
                if (t < 0 || !Free(x, y) || taken[t] || map.FloorAt(x, y) != floor) return false;
            }
            foreach (int t in tiles) taken[t] = true;

            // Build it.
            float px = (cx + 0.5f) * tile, pz = (cy + 0.5f) * tile;
            var holder = new GameObject(recipe.Name + " " + index).transform;
            holder.SetParent(transform, false);
            // A few centimetres up: the flat ground pieces (ash, scorch, dust patches) sit clear of the map's old streets and
            // ground decals, which otherwise flicker through them as the camera moves.
            holder.position = new Vector3(px, TerrainShape.HeightAt(px, pz) + 0.05f, pz);
            holder.rotation = Quaternion.Euler(0f, angle, 0f);
            int seed = world.Setup.Seed * 31 + index * 7919 + 17;
            float density = Mathf.Lerp(recipe.DensityMin, recipe.DensityMax, (float)rng.NextDouble());
            try
            {
                if (recipe.Shape == Shape.Area) recipe.Area(holder, radius, density, seed);
                else if (recipe.Shape == Shape.Single) recipe.Single(holder, seed);
                else recipe.Line(holder, length, seed);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Clutter '" + recipe.Name + "' failed: " + e.Message);
                Destroy(holder.gameObject);
                return true; // don't keep retrying a broken builder
            }

            spots.Add(new Spot { Go = holder.gameObject, Tiles = tiles.ToArray(), Shown = true });

            // Index every piece by the tile it stands on, so placing something there can clear it.
            var pieces = new List<Transform>();
            CollectPieces(holder, pieces);
            foreach (var piece in pieces)
            {
                Vector3 p = piece.position;
                int tx = Mathf.FloorToInt(p.x / tile), ty = Mathf.FloorToInt(p.z / tile);
                if (!map.InBounds(tx, ty)) continue;
                int key = ty * map.Width + tx;
                if (!byTile.TryGetValue(key, out var list)) byTile[key] = list = new List<GameObject>();
                list.Add(piece.gameObject);
            }
            return true;
        }

        void AddTile(List<int> tiles, int x, int y)
        {
            var map = world.Map;
            tiles.Add(map.InBounds(x, y) ? y * map.Width + x : -1);
        }

        /// <summary>The removable pieces of a spot: its direct children (a tree, a car, a rock...), or, for a builder that
        /// returned a single group, that group's children.</summary>
        static void CollectPieces(Transform holder, List<Transform> pieces)
        {
            foreach (Transform child in holder)
            {
                if (child.childCount > 0 && child.GetComponent<Renderer>() == null && holder.childCount == 1)
                    foreach (Transform piece in child) pieces.Add(piece);
                else pieces.Add(child);
            }
        }

        // ---------- Clearing ----------

        void LateUpdate()
        {
            if (world == null) return;
            UpdateFog();
            int buildingCount = world.Buildings.Count, jobs = world.PipeJobs.Count;
            if (world.PipeVersion == seenPipeVersion && buildingCount == seenBuildings && jobs == seenJobs && Time.unscaledTime < nextCheck) return;
            seenPipeVersion = world.PipeVersion;
            seenBuildings = buildingCount;
            seenJobs = jobs;
            nextCheck = Time.unscaledTime + 0.5f;
            if (byTile.Count == 0) return;

            var map = world.Map;
            foreach (var b in world.Buildings)
                for (int x = b.X; x < b.X + b.Width; x++)
                    for (int y = b.Y; y < b.Y + b.Height; y++)
                        Clear(y * map.Width + x);
            foreach (var job in world.PipeJobs)
                foreach (int t in job.Tiles) Clear(t);
            // Finished lines (their jobs are gone): check only tiles that still have clutter.
            List<int> hit = null;
            foreach (var kv in byTile)
            {
                int x = kv.Key % map.Width, y = kv.Key / map.Width;
                if (world.PipeOwnerAt(x, y) >= 0 || world.RoadOwnerAt(x, y) >= 0 || world.WallOwnerAt(x, y) >= 0)
                    (hit ?? (hit = new List<int>())).Add(kv.Key);
            }
            if (hit != null) foreach (int t in hit) Clear(t);
        }

        void UpdateFog()
        {
            if (localPlayer == null) return;
            bool fogOn = FogView.ShowFog && world.Setup.Scenario == Scenario.Sandbox;
            int me = localPlayer();
            if (world.VisionStamp == fogStamp && me == fogPlayer && fogOn == fogWasOn) return;
            fogStamp = world.VisionStamp; fogPlayer = me; fogWasOn = fogOn;
            var map = world.Map;
            foreach (var spot in spots)
            {
                bool show = !fogOn;
                if (!show)
                    foreach (int t in spot.Tiles)
                        if (t >= 0 && world.IsExplored(me, t % map.Width, t / map.Width)) { show = true; break; }
                if (show != spot.Shown && spot.Go != null) { spot.Go.SetActive(show); spot.Shown = show; }
            }
        }

        void Clear(int tile)
        {
            if (!byTile.TryGetValue(tile, out var list)) return;
            foreach (var go in list) if (go != null) go.SetActive(false);
            byTile.Remove(tile);
        }
    }
}

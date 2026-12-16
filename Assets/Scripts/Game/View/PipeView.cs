using System.Collections.Generic;
using UnityEngine;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// Draws every pipe tile as a pipe sunk nearly flush with the ground (units drive over it): a flat steel cover
    /// plate with a stripe at each tile, half-buried runs to neighbouring pipes and buildings, flanges at tile edges.
    /// Pipe that's ordered but not yet laid shows as orange survey stakes. Redrawn only when the simulation says pipes or networks changed.
    /// </summary>
    public class PipeView
    {
        readonly Transform root;
        readonly List<GameObject> pieces = new List<GameObject>();
        int pipeVersion = -1, networkVersion = -1;

        static readonly Color Steel = new Color(0.42f, 0.41f, 0.38f);
        static readonly Color Planned = new Color(0.95f, 0.55f, 0.15f);

        public PipeView()
        {
            root = new GameObject("Pipes").transform;
        }

        public void Destroy()
        {
            if (root != null) Object.Destroy(root.gameObject);
        }

        int drawnFor = -1, exploredCheck;

        public void Sync(SimWorld world, int localPlayer)
        {
            // Enemy pipes show on explored ground; re-check that now and then as the map is explored.
            bool exploreTick = world.Setup.Scenario == Scenario.Sandbox && ++exploredCheck % 60 == 0;
            if (world.PipeVersion == pipeVersion && world.NetworkVersion == networkVersion && localPlayer == drawnFor && !exploreTick) return;
            pipeVersion = world.PipeVersion;
            networkVersion = world.NetworkVersion;
            drawnFor = localPlayer;

            foreach (var p in pieces) Object.Destroy(p);
            pieces.Clear();

            var map = world.Map;
            float tile = MapGrid.TileSize.ToFloat();
            for (int y = 0; y < map.Height; y++)
            {
                for (int x = 0; x < map.Width; x++)
                {
                    DrawRoadAndWall(world, localPlayer, x, y, tile);
                    int owner = world.PipeOwnerAt(x, y);
                    if (owner < 0) continue;
                    if (owner != localPlayer && world.Setup.Scenario == Scenario.Sandbox && !world.IsExplored(localPlayer, x, y)) continue;
                    if (world.BuildingIdAt(x, y) != 0) continue; // the pipe under a standing building is hidden by it
                    var center = new Vector3((x + 0.5f) * tile, 0f, (y + 0.5f) * tile);

                    if (!world.PipeDoneAt(x, y))
                    {
                        Add(Visuals.Shape(PrimitiveType.Cube, root, "Planned pipe", center + Vector3.up * 0.25f, new Vector3(0.15f, 0.5f, 0.15f), Planned));
                        continue;
                    }

                    DrawPipeTile(center, tile, Joins(world, owner, x + 1, y), Joins(world, owner, x, y + 1),
                                 IsOwnBuilding(world, owner, x - 1, y), IsOwnBuilding(world, owner, x, y - 1));
                }
            }
        }

        static readonly Color Dark = new Color(0.2f, 0.19f, 0.18f);

        /// <summary>
        /// One finished pipe tile: a flat steel cover plate (stripe across it) at the tile centre, and half-buried runs
        /// east / north to the next pipe or building (each joint drawn once), plus stubs into buildings west / south.
        /// </summary>
        void DrawPipeTile(Vector3 center, float tile, bool east, bool north, bool westBuilding, bool southBuilding)
        {
            Add(Visuals.Shape(PrimitiveType.Cube, root, "Cover plate", center + Vector3.up * 0.03f, new Vector3(0.95f, 0.06f, 0.95f), Steel));
            Add(Visuals.Shape(PrimitiveType.Cube, root, "Stripe", center + Vector3.up * 0.065f, new Vector3(0.97f, 0.02f, 0.2f), NeutralStripe));
            Add(Visuals.Shape(PrimitiveType.Cylinder, root, "Hatch", center + Vector3.up * 0.075f, new Vector3(0.38f, 0.012f, 0.38f), Dark));
            if (east) Run(center, new Vector3(1f, 0f, 0f), tile);
            if (north) Run(center, new Vector3(0f, 0f, 1f), tile);
            if (westBuilding) Run(center, new Vector3(-1f, 0f, 0f), tile);
            if (southBuilding) Run(center, new Vector3(0f, 0f, -1f), tile);
        }

        /// <summary>A sunken pipe from a tile centre to the next one (only its top 0.18 shows), flanged at the tile edge.</summary>
        void Run(Vector3 center, Vector3 dir, float tile)
        {
            var rot = dir.x != 0f ? Quaternion.Euler(0f, 0f, 90f) : Quaternion.Euler(90f, 0f, 0f);
            var seg = Visuals.Shape(PrimitiveType.Cylinder, root, "Pipe", center + dir * (tile / 2f) + Vector3.up * -0.02f, new Vector3(0.4f, tile / 2f, 0.4f), Steel * 0.92f);
            seg.transform.rotation = rot;
            Add(seg);
            var flange = Visuals.Shape(PrimitiveType.Cylinder, root, "Flange", center + dir * (tile / 2f) + Vector3.up * -0.01f, new Vector3(0.5f, 0.06f, 0.5f), Dark);
            flange.transform.rotation = rot;
            Add(flange);
        }

        void Add(GameObject go) => pieces.Add(go);

        static readonly Color Concrete = new Color(0.55f, 0.53f, 0.48f);
        static readonly Color ConcreteDark = new Color(0.42f, 0.4f, 0.37f);

        /// <summary>
        /// A road tile is a gravel dirt path joined to its neighbours (see RoadMeshes); a wall tile is a concrete
        /// block, its cap joined to neighbouring wall tiles so a line reads as one wall. Being laid: survey stakes.
        /// Shown once explored, like pipes (or always, while it's yours being laid).
        /// </summary>
        void DrawRoadAndWall(SimWorld world, int localPlayer, int x, int y, float tile)
        {
            bool fog = world.Setup.Scenario == Scenario.Sandbox;
            var center = new Vector3((x + 0.5f) * tile, 0f, (y + 0.5f) * tile);

            int roadOwner = world.RoadOwnerAt(x, y);
            if (roadOwner >= 0 && (roadOwner == localPlayer || !fog || world.IsExplored(localPlayer, x, y)))
            {
                if (!world.RoadDoneAt(x, y))
                {
                    if (roadOwner == localPlayer)
                    {
                        Add(Visuals.Shape(PrimitiveType.Cube, root, "Planned road", center + Vector3.up * 0.04f, new Vector3(tile * 0.8f, 0.04f, tile * 0.8f), Planned * 0.7f));
                        Add(Visuals.Shape(PrimitiveType.Cube, root, "Survey stake", center + new Vector3(-tile * 0.35f, 0.25f, -tile * 0.35f), new Vector3(0.1f, 0.5f, 0.1f), Planned));
                        Add(Visuals.Shape(PrimitiveType.Cube, root, "Survey stake", center + new Vector3(tile * 0.35f, 0.25f, tile * 0.35f), new Vector3(0.1f, 0.5f, 0.1f), Planned));
                    }
                }
                else
                {
                    // A gravel dirt path: ragged packed-dirt base, wheel ruts and pebbles, joined to neighbouring road
                    // tiles. Meshes are shared (RoadMeshes), so a tile is four cheap renderers.
                    int mask = (world.RoadDoneAt(x + 1, y) ? RoadMeshes.E : 0) | (world.RoadDoneAt(x, y + 1) ? RoadMeshes.N : 0)
                             | (world.RoadDoneAt(x - 1, y) ? RoadMeshes.W : 0) | (world.RoadDoneAt(x, y - 1) ? RoadMeshes.S : 0);
                    int variant = RoadMeshes.VariantOf(x, y);
                    float yaw = RoadMeshes.RotationOf(x, y);
                    Add(RoadMeshes.MeshObject(root, "Road", RoadMeshes.Base(mask, variant, tile), Visuals.MakeMaterial(RoadMeshes.Dirt), center, 0f));
                    Add(RoadMeshes.MeshObject(root, "Ruts", RoadMeshes.Ruts(mask, variant, tile), Visuals.MakeMaterial(RoadMeshes.Rut), center, 0f));
                    Add(RoadMeshes.MeshObject(root, "Pebbles", RoadMeshes.Pebbles(variant, 0, tile), Visuals.MakeMaterial(RoadMeshes.PebbleGrey), center, yaw));
                    Add(RoadMeshes.MeshObject(root, "Pebbles", RoadMeshes.Pebbles(variant, 1, tile), Visuals.MakeMaterial(RoadMeshes.PebbleBrown), center, yaw + 90f));
                }
            }

            int wallOwner = world.WallOwnerAt(x, y);
            if (wallOwner >= 0 && (wallOwner == localPlayer || !fog || world.IsExplored(localPlayer, x, y)))
            {
                if (!world.WallDoneAt(x, y))
                {
                    if (wallOwner == localPlayer)
                        Add(Visuals.Shape(PrimitiveType.Cube, root, "Planned wall", center + Vector3.up * 0.4f, new Vector3(0.2f, 0.8f, 0.2f), Planned));
                }
                else
                {
                    Add(Visuals.Shape(PrimitiveType.Cube, root, "Wall", center + Vector3.up * 0.9f, new Vector3(tile * 0.7f, 1.8f, tile * 0.7f), Concrete));
                    Add(Visuals.Shape(PrimitiveType.Cube, root, "Wall cap", center + Vector3.up * 1.85f, new Vector3(tile * 0.78f, 0.12f, tile * 0.78f), ConcreteDark));
                    // Fill the gap to neighbouring wall tiles east and north (west and south come from the neighbour).
                    if (world.WallDoneAt(x + 1, y))
                        Add(Visuals.Shape(PrimitiveType.Cube, root, "Wall", center + new Vector3(tile / 2f, 0.85f, 0f), new Vector3(tile * 0.4f, 1.7f, tile * 0.6f), Concrete));
                    if (world.WallDoneAt(x, y + 1))
                        Add(Visuals.Shape(PrimitiveType.Cube, root, "Wall", center + new Vector3(0f, 0.85f, tile / 2f), new Vector3(tile * 0.6f, 1.7f, tile * 0.4f), Concrete));
                }
            }
        }

        static readonly Color NeutralStripe = new Color(0.78f, 0.7f, 0.45f);

        // Finished pipes are neutral: they join any finished pipe and any building next to them.
        static bool Joins(SimWorld world, int owner, int x, int y) => world.PipeDoneAt(x, y) || IsOwnBuilding(world, owner, x, y);

        static bool IsOwnBuilding(SimWorld world, int owner, int x, int y) => world.BuildingIdAt(x, y) != 0;
    }
}

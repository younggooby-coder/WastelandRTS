using System.Collections.Generic;
using UnityEngine;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// Draws every pipe tile as a short length of pipe on the ground, joined to neighbouring pipes and buildings of
    /// the same owner. Finished pipe is steel with a stripe in the owner's colour; pipe that's ordered but not yet
    /// laid shows as orange survey stakes. Redrawn only when the simulation says pipes or networks changed.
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
                    int owner = world.PipeOwnerAt(x, y);
                    if (owner < 0) continue;
                    if (owner != localPlayer && world.Setup.Scenario == Scenario.Sandbox && !world.IsExplored(localPlayer, x, y)) continue;
                    var center = new Vector3((x + 0.5f) * tile, 0f, (y + 0.5f) * tile);

                    if (!world.PipeDoneAt(x, y))
                    {
                        Add(Visuals.Shape(PrimitiveType.Cube, root, "Planned pipe", center + Vector3.up * 0.25f, new Vector3(0.15f, 0.5f, 0.15f), Planned));
                        continue;
                    }

                    Color stripe = Visuals.PlayerColor(owner);
                    Add(Visuals.Shape(PrimitiveType.Cylinder, root, "Pipe joint", center + Vector3.up * 0.3f, new Vector3(0.6f, 0.3f, 0.6f), Steel));
                    Add(Visuals.Shape(PrimitiveType.Cylinder, root, "Stripe", center + Vector3.up * 0.62f, new Vector3(0.62f, 0.03f, 0.62f), stripe));

                    // Join east and north (each joint is drawn once); west and south come from the neighbour.
                    if (Joins(world, owner, x + 1, y))
                    {
                        var seg = Visuals.Shape(PrimitiveType.Cylinder, root, "Pipe", center + new Vector3(tile / 2f, 0.3f, 0f), new Vector3(0.35f, tile / 2f, 0.35f), Steel);
                        seg.transform.rotation = Quaternion.Euler(0f, 0f, 90f);
                        Add(seg);
                    }
                    if (Joins(world, owner, x, y + 1))
                    {
                        var seg = Visuals.Shape(PrimitiveType.Cylinder, root, "Pipe", center + new Vector3(0f, 0.3f, tile / 2f), new Vector3(0.35f, tile / 2f, 0.35f), Steel);
                        seg.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                        Add(seg);
                    }
                    // A stub into a neighbouring building on the west or south side.
                    if (IsOwnBuilding(world, owner, x - 1, y))
                    {
                        var seg = Visuals.Shape(PrimitiveType.Cylinder, root, "Pipe", center + new Vector3(-tile / 2f, 0.3f, 0f), new Vector3(0.35f, tile / 2f, 0.35f), Steel);
                        seg.transform.rotation = Quaternion.Euler(0f, 0f, 90f);
                        Add(seg);
                    }
                    if (IsOwnBuilding(world, owner, x, y - 1))
                    {
                        var seg = Visuals.Shape(PrimitiveType.Cylinder, root, "Pipe", center + new Vector3(0f, 0.3f, -tile / 2f), new Vector3(0.35f, tile / 2f, 0.35f), Steel);
                        seg.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                        Add(seg);
                    }
                }
            }
        }

        void Add(GameObject go) => pieces.Add(go);

        static bool Joins(SimWorld world, int owner, int x, int y) =>
            (world.PipeOwnerAt(x, y) == owner && world.PipeDoneAt(x, y)) || IsOwnBuilding(world, owner, x, y);

        static bool IsOwnBuilding(SimWorld world, int owner, int x, int y)
        {
            int id = world.BuildingIdAt(x, y);
            return id != 0 && world.TryGetBuilding(id, out var b) && b.Owner == owner;
        }
    }
}

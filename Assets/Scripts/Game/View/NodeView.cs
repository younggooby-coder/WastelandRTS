using UnityEngine;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// A resource node on the map. Wrecks shrink and sink as they're emptied, so a worked-out field is readable
    /// at a glance. Gas deposits are a stained pad with a rusted wellhead, and the wellhead hides once a
    /// refinery is built on top.
    /// </summary>
    public class NodeView : MonoBehaviour
    {
        public ResourceNode Node { get; private set; }

        Transform body;
        GameObject wellhead;
        GameObject selectionRing;

        static readonly Color[] Rust =
        {
            new Color(0.45f, 0.24f, 0.13f), new Color(0.36f, 0.27f, 0.2f),
            new Color(0.3f, 0.32f, 0.3f), new Color(0.5f, 0.36f, 0.2f)
        };
        static readonly Color Oil = new Color(0.12f, 0.13f, 0.11f);
        static readonly Color GasGreen = new Color(0.35f, 0.62f, 0.32f);

        public static NodeView Create(ResourceNode node, MapGrid map, Transform parent)
        {
            var go = new GameObject(node.Type.Name + " #" + node.Id);
            go.transform.SetParent(parent, false);
            var view = go.AddComponent<NodeView>();
            view.Node = node;
            view.Build(map);
            return view;
        }

        void Build(MapGrid map)
        {
            float tile = MapGrid.TileSize.ToFloat();
            transform.position = new Vector3((Node.X + Node.Width / 2f) * tile, 0f, (Node.Y + Node.Height / 2f) * tile);
            var rng = new System.Random(Node.Id * 7919);

            body = new GameObject("Body").transform;
            body.SetParent(transform, false);

            if (Node.Type.HarvestedByWorkers && !Node.Type.Blocks)
            {
                // Salvage: a low heap of twisted scrap where something was destroyed.
                for (int i = 0; i < 7; i++)
                {
                    float a = (float)rng.NextDouble() * Mathf.PI * 2f, d = (float)rng.NextDouble() * 0.6f;
                    float sz = 0.3f + (float)rng.NextDouble() * 0.35f;
                    var piece = Visuals.Shape(PrimitiveType.Cube, body, "Scrap", new Vector3(Mathf.Cos(a) * d, sz * 0.3f, Mathf.Sin(a) * d),
                        new Vector3(sz, sz * 0.5f, sz * 0.8f), Rust[i % Rust.Length] * 0.9f);
                    piece.transform.rotation = Quaternion.Euler((float)rng.NextDouble() * 40f, (float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 40f);
                }
            }
            else if (Node.Type.HarvestedByWorkers)
            {
                // A wrecked car or truck, tipped at a random angle.
                Color color = Rust[Node.Id % Rust.Length];
                body.localRotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, rng.NextDouble() < 0.2 ? 18f : 0f);
                Visuals.Shape(PrimitiveType.Cube, body, "Body", new Vector3(0f, 0.45f, 0f), new Vector3(1.6f, 0.6f, 2.6f), color);
                Visuals.Shape(PrimitiveType.Cube, body, "Cabin", new Vector3(0f, 0.95f, -0.2f), new Vector3(1.4f, 0.45f, 1.2f), color * 0.75f);
            }
            else
            {
                // A strategic gas deposit: dark stained ground, a ring of green markers, and an old wellhead.
                float w = Node.Width * tile, h = Node.Height * tile;
                Visuals.Shape(PrimitiveType.Cylinder, body, "Stain", new Vector3(0f, 0.015f, 0f), new Vector3(w * 1.1f, 0.01f, h * 1.1f), Oil);
                for (int i = 0; i < 4; i++)
                {
                    float a = i * Mathf.PI / 2f + Mathf.PI / 4f;
                    Visuals.Shape(PrimitiveType.Cube, body, "Marker", new Vector3(Mathf.Cos(a) * w * 0.55f, 0.3f, Mathf.Sin(a) * h * 0.55f),
                        new Vector3(0.25f, 0.6f, 0.25f), GasGreen);
                }
                wellhead = new GameObject("Wellhead");
                wellhead.transform.SetParent(body, false);
                Visuals.Shape(PrimitiveType.Cylinder, wellhead.transform, "Pipe", new Vector3(0f, 0.6f, 0f), new Vector3(0.5f, 0.6f, 0.5f), Rust[0]);
                Visuals.Shape(PrimitiveType.Cube, wellhead.transform, "Valve", new Vector3(0f, 1.25f, 0f), new Vector3(0.9f, 0.2f, 0.2f), Rust[1]);
            }

            // Selection: a yellow ring around the footprint (not scaled with the shrinking wreck).
            float size = Mathf.Max(Node.Width, Node.Height) * tile * 1.5f + 0.8f;
            selectionRing = Visuals.Shape(PrimitiveType.Cylinder, transform, "Selection ring", new Vector3(0f, 0.04f, 0f),
                new Vector3(size, 0.01f, size), new Color(0.95f, 0.8f, 0.35f));
            selectionRing.SetActive(false);
        }

        public void SetSelected(bool selected) => selectionRing.SetActive(selected);

        /// <summary>Called every frame by WorldView.</summary>
        public void Refresh()
        {
            if (Node.Type.HarvestedByWorkers)
            {
                float left = Node.Max > 0 ? Node.Amount / (float)Node.Max : 1f;
                float s = Mathf.Lerp(0.55f, 1f, left);
                body.localScale = new Vector3(s, Mathf.Lerp(0.35f, 1f, left), s);
            }
            else if (wellhead != null && wellhead.activeSelf != (Node.OccupiedBy == 0))
            {
                wellhead.SetActive(Node.OccupiedBy == 0);
            }
        }
    }
}

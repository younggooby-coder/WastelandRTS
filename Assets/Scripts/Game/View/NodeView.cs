using UnityEngine;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// A resource node on the map. Wrecks come in size tiers and many kinds, and lose pieces in steps as they're
    /// emptied, so a worked-out field is readable at a glance. Sulfur sites and gas deposits (SiteModels) keep their
    /// ground staining but hide their detail once a building stands on them.
    /// </summary>
    public class NodeView : MonoBehaviour
    {
        public ResourceNode Node { get; private set; }

        Transform body;
        GameObject wellhead;
        GameObject selectionRing;
        ScrapPile pile;
        SiteModel site;
        bool salvage;

        static readonly Color[] Rust =
        {
            new Color(0.45f, 0.24f, 0.13f), new Color(0.36f, 0.27f, 0.2f),
            new Color(0.3f, 0.32f, 0.3f), new Color(0.5f, 0.36f, 0.2f)
        };

        public static NodeView Create(ResourceNode node, MapGrid map, Transform parent)
        {
            var go = new GameObject(node.Type.Name + " #" + node.Id);
            go.transform.SetParent(parent, false);
            var view = go.AddComponent<NodeView>();
            view.Node = node;
            view.Build(map);
            return view;
        }

        // Gas deposits, sulfur and radioactive sites are drawn at the size they were designed for (3 tiles) and scaled down to
        // their footprint (1 tile now), a little over so they still read on the map.
        const float SiteW = 3f;
        void ShrinkToFootprint()
        {
            float k = Mathf.Max(Node.Width, Node.Height) / SiteW * 1.3f;
            if (k < 1f) body.localScale = new Vector3(k, k, k);
        }

        void Build(MapGrid map)
        {
            float tile = MapGrid.TileSize.ToFloat();
            float px = (Node.X + Node.Width / 2f) * tile, pz = (Node.Y + Node.Height / 2f) * tile;
            TerrainShape.Ensure(map);
            transform.position = new Vector3(px, TerrainShape.HeightAt(px, pz), pz); // up on a mesa if it's on one
            var rng = new System.Random(Node.Id * 7919);

            body = new GameObject("Body").transform;
            body.SetParent(transform, false);

            if (Node.Type.Key == "ruin")
            {
                // A ruined building: a broken shell as tall as its standing storeys, stripped in steps (see RuinModels).
                body.localPosition = Vector3.zero;
                var r = Node.RuinIndex >= 0 && Node.RuinIndex < map.Ruins.Count ? map.Ruins[Node.RuinIndex]
                      : new Ruin { X = Node.X, Y = Node.Y, W = Node.Width, H = Node.Height, Floors = 2 };
                pile = RuinModels.Build(body, r, tile, Node.Id * 7919 + r.X * 31 + r.Y * 17);
            }
            else if (Node.Type.HarvestedByWorkers && !Node.Type.Blocks)
            {
                // Salvage: a heap of wreckage where something was destroyed; sized by how much it holds (see Refresh).
                salvage = true;
                body.localRotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                pile = ScrapModels.BuildSalvage(body, Node.Id * 7919 + 17);
            }
            else if (Node.Type.HarvestedByWorkers)
            {
                // Scrap: a wreck picked by size tier (from its starting amount) and a stable per-node seed,
                // so a field reads as a junkyard and big piles look big. See ScrapModels.
                // A 3-tile wreck is a school bus lying along its long side; 1-tile wrecks face any way.
                bool bus = Node.Width * Node.Height > 1;
                body.localRotation = Quaternion.Euler(0f, bus ? (Node.Width > Node.Height ? 90f : 0f) : (float)rng.NextDouble() * 360f, 0f);
                pile = ScrapModels.BuildWreck(body, Node.Id * 7919 + Node.X * 131 + Node.Y * 977, Node.Max, bus);
            }
            else if (Node.Type.Key == "radioactive_site")
            {
                // A contaminated waste dump (detail hidden once a building stands on it). See SiteModels.
                site = SiteModel.RadioactiveSite(body, SiteW * tile, SiteW * tile, Node.Id * 7919 + Node.X * 31 + Node.Y * 17);
                ShrinkToFootprint();
                wellhead = site.Detail;
            }
            else if (Node.Resource == null)
            {
                // A steaming sulfur field (detail hidden once an upgrade building stands on it). See SiteModels.
                site = SiteModel.SulfurSite(body, SiteW * tile, SiteW * tile, Node.Id * 7919 + Node.X * 31 + Node.Y * 17);
                ShrinkToFootprint();
                wellhead = site.Detail;
            }
            else
            {
                // A natural gas seep with bubbles and gas wisps (detail hidden once a refinery stands on it).
                site = SiteModel.GasDeposit(body, SiteW * tile, SiteW * tile, Node.Id * 7919 + Node.X * 31 + Node.Y * 17);
                ShrinkToFootprint();
                wellhead = site.Detail;
            }

            // Selection: a yellow ring around the footprint (not scaled with the shrinking wreck).
            float size = Mathf.Max(Node.Width, Node.Height) * tile * 1.5f + 0.8f;
            selectionRing = Visuals.Ring(transform, "Selection ring", new Vector3(0f, 0.09f, 0f), size, 0.2f, new Color(0.95f, 0.8f, 0.35f));
            selectionRing.SetActive(false);
        }

        public void SetSelected(bool selected) => selectionRing.SetActive(selected);

        /// <summary>Called every frame by WorldView.</summary>
        public void Refresh()
        {
            if (pile != null)
            {
                // Stripped in steps: pieces come off at 75%, 50% and 25% left (only touches objects when the step changes).
                float left = Node.Max > 0 ? Node.Amount / (float)Node.Max : 1f;
                pile.Show(body, left, salvage ? ScrapModels.SalvageSize(Node.Max) : 1f);
            }
            else if (wellhead != null)
            {
                bool free = Node.OccupiedBy == 0;
                if (wellhead.activeSelf != free) wellhead.SetActive(free);
                if (free && site != null) site.Tick(Time.deltaTime);
            }
        }
    }
}

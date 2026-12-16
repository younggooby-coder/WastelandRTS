using System.Collections.Generic;
using UnityEngine;

namespace Wasteland
{
    /// <summary>
    /// Shared meshes for gravel dirt roads. A road tile is drawn with four renderers: a packed-dirt base with ragged
    /// edges, faint wheel ruts along its directions, and two pebble scatters (grey and brown). Base and rut meshes are
    /// built once per (connection mask, variant) and pebble meshes once per variant, then shared by every tile,
    /// so redraws allocate no meshes. Tile-local coordinates, centred on the tile, Y up.
    /// </summary>
    public static class RoadMeshes
    {
        public const int Variants = 4;
        public const int E = 1, N = 2, W = 4, S = 8;

        static readonly Dictionary<int, Mesh> bases = new Dictionary<int, Mesh>();
        static readonly Dictionary<int, Mesh> ruts = new Dictionary<int, Mesh>();
        static readonly Dictionary<int, Mesh> pebbles = new Dictionary<int, Mesh>();

        public static readonly Color Dirt = new Color(0.58f, 0.48f, 0.35f);
        public static readonly Color Rut = new Color(0.44f, 0.36f, 0.26f);
        public static readonly Color PebbleGrey = new Color(0.52f, 0.51f, 0.48f);
        public static readonly Color PebbleBrown = new Color(0.4f, 0.32f, 0.24f);

        static float Hash(int a, int b, int c)
        {
            unchecked
            {
                uint h = (uint)(a * 73856093) ^ (uint)(b * 19349663) ^ (uint)(c * 83492791);
                h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
                return (h & 0xffff) / 65535f;
            }
        }

        /// <summary>Packed dirt: a grid of small cells kept where they fall inside the road shape, with ragged edges.</summary>
        public static Mesh Base(int mask, int variant, float tile)
        {
            int key = mask * 16 + variant;
            Mesh m;
            if (bases.TryGetValue(key, out m) && m != null) return m;
            const int G = 10;
            float cell = tile / G, half = tile / 2f;
            float hw = tile * 0.36f;                       // half-width of the path
            var verts = new List<Vector3>();
            var tris = new List<int>();
            for (int j = 0; j <= G; j++)
                for (int i = 0; i <= G; i++)
                    verts.Add(new Vector3(-half + i * cell, 0.025f + Hash(i, j, variant + 7) * 0.012f, -half + j * cell));
            for (int j = 0; j < G; j++)
                for (int i = 0; i < G; i++)
                {
                    float u = -half + (i + 0.5f) * cell, v = -half + (j + 0.5f) * cell;
                    float w = hw + (Hash(i, j, variant) - 0.5f) * cell * 1.6f;   // ragged edge
                    bool inside;
                    if (mask == 0) inside = u * u + v * v <= w * w * 1.3f;
                    else
                    {
                        inside = Mathf.Abs(u) <= w && Mathf.Abs(v) <= w;
                        // Arms run to the tile edge; keep the last cell row whole so neighbours meet cleanly.
                        bool edgeRow = i == 0 || j == 0 || i == G - 1 || j == G - 1;
                        float wArm = edgeRow ? hw : w;
                        if ((mask & E) != 0 && u > 0f && Mathf.Abs(v) <= wArm) inside = true;
                        if ((mask & W) != 0 && u < 0f && Mathf.Abs(v) <= wArm) inside = true;
                        if ((mask & N) != 0 && v > 0f && Mathf.Abs(u) <= wArm) inside = true;
                        if ((mask & S) != 0 && v < 0f && Mathf.Abs(u) <= wArm) inside = true;
                    }
                    if (!inside) continue;
                    int a = j * (G + 1) + i;
                    tris.Add(a); tris.Add(a + G + 1); tris.Add(a + 1);
                    tris.Add(a + 1); tris.Add(a + G + 1); tris.Add(a + G + 2);
                }
            m = new Mesh { name = "Road base " + key };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            bases[key] = m;
            return m;
        }

        /// <summary>Two faint wheel ruts along each direction the road runs (both axes for a crossing).</summary>
        public static Mesh Ruts(int mask, int variant, float tile)
        {
            int key = mask * 16 + variant;
            Mesh m;
            if (ruts.TryGetValue(key, out m) && m != null) return m;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            float half = tile / 2f, off = tile * 0.15f, rw = tile * 0.035f, y = 0.042f;
            float wob = (Hash(variant, 3, 9) - 0.5f) * tile * 0.03f;
            System.Action<Vector3, Vector3, Vector3> strip = (a, b, side) =>
            {
                int i0 = verts.Count;
                verts.Add(a - side); verts.Add(a + side); verts.Add(b - side); verts.Add(b + side);
                tris.Add(i0); tris.Add(i0 + 1); tris.Add(i0 + 2);
                tris.Add(i0 + 1); tris.Add(i0 + 3); tris.Add(i0 + 2);
            };
            bool ew = (mask & (E | W)) != 0 || mask == 0, ns = (mask & (N | S)) != 0;
            if (ew)
            {
                float x0 = (mask & W) != 0 ? -half : -off * 1.5f, x1 = (mask & E) != 0 ? half : off * 1.5f;
                for (int s = -1; s <= 1; s += 2)
                    strip(new Vector3(x0, y, s * off + wob), new Vector3(x1, y, s * off - wob), new Vector3(0f, 0f, rw));
            }
            if (ns)
            {
                float z0 = (mask & S) != 0 ? -half : -off * 1.5f, z1 = (mask & N) != 0 ? half : off * 1.5f;
                for (int s = -1; s <= 1; s += 2)
                    strip(new Vector3(s * off - wob, y, z0), new Vector3(s * off + wob, y, z1), new Vector3(-rw, 0f, 0f));
            }
            m = new Mesh { name = "Road ruts " + key };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            ruts[key] = m;
            return m;
        }

        /// <summary>A scatter of small low-poly pebbles over the middle of a tile (one colour per mesh).</summary>
        public static Mesh Pebbles(int variant, int colourSet, float tile)
        {
            int key = variant * 4 + colourSet;
            Mesh m;
            if (pebbles.TryGetValue(key, out m) && m != null) return m;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            int n = colourSet == 0 ? 11 : 8;
            for (int p = 0; p < n; p++)
            {
                float u = (Hash(p, variant, colourSet + 11) - 0.5f) * tile * 0.8f;
                float v = (Hash(p, variant, colourSet + 23) - 0.5f) * tile * 0.8f;
                float r = tile * (0.025f + Hash(p, variant, colourSet + 37) * 0.04f);
                float hgt = r * (0.5f + Hash(p, variant, 51) * 0.4f);
                float rot = Hash(p, variant, 67) * Mathf.PI;
                Vector3 c = new Vector3(u, 0.03f, v);
                int i0 = verts.Count;
                verts.Add(c + new Vector3(0f, hgt, 0f));                                // top
                for (int k = 0; k < 5; k++)                                             // ring of five
                {
                    float a = rot + k * Mathf.PI * 0.4f;
                    float rr = r * (0.75f + Hash(p, k, variant + 81) * 0.5f);
                    verts.Add(c + new Vector3(Mathf.Cos(a) * rr, hgt * 0.2f, Mathf.Sin(a) * rr));
                }
                for (int k = 0; k < 5; k++)
                {
                    tris.Add(i0); tris.Add(i0 + 1 + (k + 1) % 5); tris.Add(i0 + 1 + k);
                }
            }
            m = new Mesh { name = "Road pebbles " + key };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            pebbles[key] = m;
            return m;
        }

        /// <summary>Picks a stable variant and pebble rotation for a tile.</summary>
        public static int VariantOf(int x, int y) => (int)(Hash(x, y, 101) * Variants) % Variants;
        public static float RotationOf(int x, int y) => (int)(Hash(x, y, 202) * 4f) * 90f;

        public static GameObject MeshObject(Transform parent, string name, Mesh mesh, Material mat, Vector3 pos, float yaw)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            if (yaw != 0f) go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }
    }
}

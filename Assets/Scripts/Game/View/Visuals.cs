using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>Placeholder-geometry helpers and the conversions between simulation and Unity coordinates.</summary>
    public static class Visuals
    {
        // Sim X -> Unity x, sim Y -> Unity z. Ground is at y = 0.
        /// <summary>A simulation point in the world, on the ground (mesa tops, ramps and steep roads are raised:
        /// see TerrainShape), plus y.</summary>
        public static Vector3 ToWorld(FixVec2 p, float y = 0f)
        {
            float x = p.X.ToFloat(), z = p.Y.ToFloat();
            return new Vector3(x, y + TerrainShape.HeightAt(x, z), z);
        }

        /// <summary>
        /// Converts a point from the screen (a click) into the simulation. This is only safe because the result is
        /// put into a command, which carries the exact fixed-point value to every machine.
        /// </summary>
        public static FixVec2 ToSim(Vector3 p) => new FixVec2(Fix.FromFloatUnsafe(p.x), Fix.FromFloatUnsafe(p.z));

        /// <summary>One colour per player slot (24): the first two are the original teal and rust; the rest are
        /// spread out so neighbours in the lobby list never look alike.</summary>
        public static readonly Color[] PlayerColors =
        {
            new Color(0.25f, 0.62f, 0.72f), // 1 teal
            new Color(0.82f, 0.36f, 0.2f),  // 2 rust orange
            new Color(0.55f, 0.72f, 0.25f), // 3 moss green
            new Color(0.62f, 0.38f, 0.75f), // 4 violet
            new Color(0.88f, 0.75f, 0.25f), // 5 mustard
            new Color(0.75f, 0.25f, 0.38f), // 6 crimson
            new Color(0.3f, 0.42f, 0.82f),  // 7 cobalt
            new Color(0.85f, 0.85f, 0.82f), // 8 bone white
            new Color(0.2f, 0.7f, 0.5f),    // 9 jade
            new Color(0.9f, 0.55f, 0.65f),  // 10 pink
            new Color(0.5f, 0.35f, 0.22f),  // 11 brown
            new Color(0.45f, 0.82f, 0.88f), // 12 sky
            new Color(0.35f, 0.35f, 0.38f), // 13 charcoal
            new Color(0.95f, 0.6f, 0.2f),   // 14 amber
            new Color(0.4f, 0.55f, 0.35f),  // 15 olive drab
            new Color(0.82f, 0.45f, 0.9f),  // 16 orchid
            new Color(0.65f, 0.65f, 0.3f),  // 17 khaki
            new Color(0.2f, 0.45f, 0.55f),  // 18 deep teal
            new Color(0.95f, 0.35f, 0.3f),  // 19 signal red
            new Color(0.6f, 0.75f, 0.95f),  // 20 pale blue
            new Color(0.45f, 0.25f, 0.5f),  // 21 plum
            new Color(0.75f, 0.9f, 0.45f),  // 22 lime
            new Color(0.7f, 0.55f, 0.45f),  // 23 sand
            new Color(0.3f, 0.3f, 0.6f)     // 24 indigo
        };

        public static Color PlayerColor(int player) => PlayerColors[Mathf.Clamp(player, 0, PlayerColors.Length - 1)];

        static readonly Dictionary<Color, Material> materials = new Dictionary<Color, Material>();
        static Shader litShader;
        static Material template;

        /// <summary>
        /// A lit material in this colour (cached per colour). Copied from Resources/Materials/WastelandLit: a saved
        /// material is what makes Unity include URP's Lit shader in builds. Looking the shader up by name alone
        /// works in the editor, but a build strips shaders no asset uses, and everything drew invisible.
        /// </summary>
        public static Material MakeMaterial(Color color)
        {
            if (materials.TryGetValue(color, out var cached) && cached != null) return cached;

            if (template == null) template = Resources.Load<Material>("Materials/WastelandLit");
            if (template != null)
            {
                var copy = new Material(template) { color = color };
                if (copy.HasProperty("_BaseColor")) copy.SetColor("_BaseColor", color);
                materials[color] = copy;
                return copy;
            }

            if (litShader == null)
            {
                bool urp = GraphicsSettings.currentRenderPipeline != null;
                litShader = Shader.Find(urp ? "Universal Render Pipeline/Lit" : "Standard");
                if (litShader == null) litShader = Shader.Find("Universal Render Pipeline/Simple Lit");
                if (litShader == null) litShader = Shader.Find("Diffuse");
            }

            var mat = new Material(litShader) { color = color };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.1f);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.1f);
            materials[color] = mat;
            return mat;
        }

        static readonly System.Collections.Generic.Dictionary<int, Mesh> ringMeshes = new System.Collections.Generic.Dictionary<int, Mesh>();

        /// <summary>
        /// A flat, hollow ring lying on the ground (selection marker): outer diameter 'diameter' world units, the band
        /// 'band' world units wide. Built from a shared annulus mesh, so it's as cheap as the old solid disc.
        /// </summary>
        public static GameObject Ring(Transform parent, string name, Vector3 localPosition, float diameter, float band, Color color)
        {
            float inner = Mathf.Clamp01(1f - 2f * band / Mathf.Max(0.01f, diameter));
            int key = Mathf.RoundToInt(inner * 1000f);
            if (!ringMeshes.TryGetValue(key, out var mesh) || mesh == null)
            {
                const int Segments = 48;
                var verts = new Vector3[Segments * 2];
                var normals = new Vector3[Segments * 2];
                var tris = new int[Segments * 6];
                for (int i = 0; i < Segments; i++)
                {
                    float a = i * Mathf.PI * 2f / Segments;
                    var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    verts[i * 2] = dir * 0.5f;              // outer edge (unit diameter: scale sets the size)
                    verts[i * 2 + 1] = dir * 0.5f * inner;  // inner edge
                    normals[i * 2] = normals[i * 2 + 1] = Vector3.up;
                    int n = (i + 1) % Segments;
                    tris[i * 6] = i * 2; tris[i * 6 + 1] = n * 2 + 1; tris[i * 6 + 2] = n * 2;
                    tris[i * 6 + 3] = i * 2; tris[i * 6 + 4] = i * 2 + 1; tris[i * 6 + 5] = n * 2 + 1;
                }
                mesh = new Mesh { name = "Ring " + key, vertices = verts, normals = normals, triangles = tris };
                mesh.RecalculateBounds();
                ringMeshes[key] = mesh;
            }
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = new Vector3(diameter, 1f, diameter);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = MakeMaterial(color);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        /// <summary>A coloured primitive with its collider removed (the game never uses Unity physics for rules).</summary>
        public static GameObject Shape(PrimitiveType type, Transform parent, string name, Vector3 localPosition, Vector3 scale, Color color)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = MakeMaterial(color);
            return go;
        }
    }
}

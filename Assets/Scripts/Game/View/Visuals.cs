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
        public static Vector3 ToWorld(FixVec2 p, float y = 0f) => new Vector3(p.X.ToFloat(), y, p.Y.ToFloat());

        /// <summary>
        /// Converts a point from the screen (a click) into the simulation. This is only safe because the result is
        /// put into a command, which carries the exact fixed-point value to every machine.
        /// </summary>
        public static FixVec2 ToSim(Vector3 p) => new FixVec2(Fix.FromFloatUnsafe(p.x), Fix.FromFloatUnsafe(p.z));

        public static readonly Color[] PlayerColors =
        {
            new Color(0.25f, 0.62f, 0.72f), // player 0: teal
            new Color(0.82f, 0.36f, 0.2f)   // player 1: rust orange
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

using UnityEngine;

namespace Wasteland
{
    /// <summary>
    /// Shared helpers and palette for the code-built models. Parts are plain Unity primitives with a shared,
    /// per-colour material (Visuals.MakeMaterial) and no collider. Works in edit mode too (for preview renders).
    /// </summary>
    public static class ModelKit
    {
        public static readonly Color Steel = new Color(0.38f, 0.37f, 0.35f);
        public static readonly Color DarkSteel = new Color(0.22f, 0.21f, 0.2f);
        public static readonly Color Concrete = new Color(0.5f, 0.48f, 0.44f);
        public static readonly Color DarkConcrete = new Color(0.36f, 0.35f, 0.33f);
        public static readonly Color Sand = new Color(0.6f, 0.53f, 0.38f);
        public static readonly Color Hazard = new Color(0.85f, 0.66f, 0.15f);
        public static readonly Color Lamp = new Color(1f, 0.93f, 0.62f);
        public static readonly Color Glass = new Color(0.1f, 0.13f, 0.15f);
        public static readonly Color Oil = new Color(0.1f, 0.1f, 0.09f);
        public static readonly Color Rubber = new Color(0.08f, 0.08f, 0.08f);
        public static readonly Color Olive = new Color(0.3f, 0.33f, 0.2f);
        public static readonly Color DarkOlive = new Color(0.2f, 0.22f, 0.14f);
        public static readonly Color Rust = new Color(0.45f, 0.24f, 0.13f);
        public static readonly Color Wood = new Color(0.55f, 0.45f, 0.3f);
        public static readonly Color Flame = new Color(1f, 0.55f, 0.15f);
        public static readonly Color OffWhite = new Color(0.82f, 0.8f, 0.74f);

        static readonly System.Collections.Generic.Dictionary<Color, Material> glowMaterials = new System.Collections.Generic.Dictionary<Color, Material>();
        static Shader glowShader;

        /// <summary>
        /// An unlit, self-lit material for glowing strips, lamps and force fields (alpha below 1 = see-through).
        /// Same shader as the combat tracers (Sprites/Default, falling back to URP Unlit), so no new shader is added.
        /// Cached per colour, so every gate of a team shares one.
        /// </summary>
        public static Material Glow(Color color)
        {
            Material m;
            if (glowMaterials.TryGetValue(color, out m) && m != null) return m;
            if (glowShader == null) glowShader = Shader.Find("Sprites/Default");
            if (glowShader == null) glowShader = Shader.Find("Universal Render Pipeline/Unlit");
            m = new Material(glowShader) { color = color };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            glowMaterials[color] = m;
            return m;
        }

        /// <summary>A primitive with a glow material.</summary>
        public static GameObject GlowPart(PrimitiveType type, Transform parent, string name, Vector3 pos, Vector3 scale, Color color)
        {
            var go = Part(type, parent, name, pos, scale, color);
            go.GetComponent<Renderer>().sharedMaterial = Glow(color);
            go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        public static GameObject Part(PrimitiveType type, Transform parent, string name, Vector3 pos, Vector3 scale, Color color)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col != null)
            {
                if (Application.isPlaying) Object.Destroy(col);
                else Object.DestroyImmediate(col);
            }
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = Visuals.MakeMaterial(color);
            return go;
        }

        public static GameObject Part(PrimitiveType type, Transform parent, string name, Vector3 pos, Vector3 scale, Color color, Vector3 euler)
        {
            var go = Part(type, parent, name, pos, scale, color);
            go.transform.localRotation = Quaternion.Euler(euler);
            return go;
        }

        public static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 scale, Color color)
            => Part(PrimitiveType.Cube, parent, name, pos, scale, color);

        public static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 scale, Color color, Vector3 euler)
            => Part(PrimitiveType.Cube, parent, name, pos, scale, color, euler);

        /// <summary>A cylinder by real height (Unity's cylinder is 2 units tall at scale 1).</summary>
        public static GameObject Cyl(Transform parent, string name, Vector3 pos, float diameter, float height, Color color)
            => Part(PrimitiveType.Cylinder, parent, name, pos, new Vector3(diameter, height / 2f, diameter), color);

        public static GameObject Cyl(Transform parent, string name, Vector3 pos, float diameter, float height, Color color, Vector3 euler)
            => Part(PrimitiveType.Cylinder, parent, name, pos, new Vector3(diameter, height / 2f, diameter), color, euler);

        public static Transform Group(Transform parent, string name, Vector3 pos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = pos;
            return t;
        }

        /// <summary>Stretches a part (made 1 unit long along its local Y) between two world points.</summary>
        public static void Span(Transform part, Vector3 a, Vector3 b, float thickness)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            part.position = (a + b) * 0.5f;
            if (len > 0.0001f) part.up = d / len;
            part.localScale = new Vector3(thickness, len, thickness);
        }

        /// <summary>A square beam between two points in the parent's local space (for lattices, cables, guy wires).</summary>
        public static GameObject Strut(Transform parent, string name, Vector3 a, Vector3 b, float thickness, Color color)
        {
            Vector3 d = b - a;
            var go = Part(PrimitiveType.Cube, parent, name, (a + b) * 0.5f, new Vector3(thickness, d.magnitude, thickness), color);
            if (d.sqrMagnitude > 0.000001f) go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, d.normalized);
            return go;
        }

        /// <summary>A striped bar along local +X from x0 to x1, alternating two colours.</summary>
        public static void StripedBar(Transform parent, float x0, float x1, int segments, Vector3 size, Color a, Color b)
        {
            float seg = (x1 - x0) / segments;
            for (int i = 0; i < segments; i++)
                Box(parent, "Stripe", new Vector3(x0 + seg * (i + 0.5f), 0f, 0f), new Vector3(seg, size.y, size.z), i % 2 == 0 ? a : b);
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// Little icons for the resources, drawn in code (so there are no image files to manage) in each resource's
    /// colour with a dark outline: scrap is a cog (salvaged machine parts), gas is a jerry can. A resource with
    /// no drawing of its own gets a rounded chip in its colour.
    /// </summary>
    public static class ResourceIcons
    {
        const int Size = 48;
        static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();

        public static Texture2D Get(ResourceType r)
        {
            if (cache.TryGetValue(r.Key, out var tex)) return tex;
            System.Func<float, float, int> shape;
            switch (r.Key)
            {
                case "scrap": shape = Cog; break;
                case "gas": shape = JerryCan; break;
                default: shape = Chip; break;
            }
            tex = Draw(shape, new Color(r.R, r.G, r.B));
            cache[r.Key] = tex;
            return tex;
        }

        // Shapes work in -1..1 (y up). They return 0 outside, 1 for the body, 2 for a darker detail on the body.

        /// <summary>An eight-toothed cog with a hole through the middle.</summary>
        static int Cog(float x, float y)
        {
            float d = Mathf.Sqrt(x * x + y * y);
            float a = Mathf.Atan2(y, x);
            float tooth = Mathf.Cos(8f * a);
            float outer = tooth > 0.15f ? 0.95f : 0.74f;
            if (d > outer || d < 0.3f) return 0;
            return d < 0.44f ? 2 : 1; // a darker rim around the axle hole
        }

        /// <summary>A jerry can: body with an embossed X, a three-bar handle on top and a spout at the corner.</summary>
        static int JerryCan(float x, float y)
        {
            // Body: a rounded rectangle.
            if (RoundedBox(x, y + 0.12f, 0.62f, 0.78f, 0.16f))
            {
                // The X pressed into the side.
                bool inPanel = Mathf.Abs(x) < 0.44f && Mathf.Abs(y + 0.12f) < 0.6f;
                bool onX = Mathf.Abs(x - (y + 0.12f) * 0.73f) < 0.075f || Mathf.Abs(x + (y + 0.12f) * 0.73f) < 0.075f;
                return inPanel && onX ? 2 : 1;
            }
            // Handle block on top, with a hole to hold it by.
            if (x > -0.5f && x < 0.12f && y > 0.62f && y < 0.95f)
                return x > -0.4f && x < 0.02f && y > 0.7f && y < 0.86f ? 0 : 1;
            // Spout, angled up and out.
            float sx = x - 0.4f, sy = y - 0.72f;
            float ux = sx * 0.8f + sy * 0.6f, uy = -sx * 0.6f + sy * 0.8f;
            if (Mathf.Abs(ux) < 0.11f && uy > -0.12f && uy < 0.24f) return 1;
            return 0;
        }

        static int Chip(float x, float y) => RoundedBox(x, y, 0.75f, 0.75f, 0.3f) ? 1 : 0;

        static bool RoundedBox(float x, float y, float hw, float hh, float r)
        {
            float qx = Mathf.Abs(x) - (hw - r), qy = Mathf.Abs(y) - (hh - r);
            float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) < r;
        }

        /// <summary>Renders a shape with 4x4 supersampling: an outline (the shape grown slightly) in dark brown,
        /// the body shaded from light at the top to the base colour at the bottom, details darker.</summary>
        static Texture2D Draw(System.Func<float, float, int> shape, Color baseColor)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, true) { filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[Size * Size];
            var outline = new Color(0.08f, 0.06f, 0.05f);
            const int S = 4;
            const float grow = 0.86f; // sampling the shape at a smaller scale makes it bigger: that's the outline
            for (int py = 0; py < Size; py++)
                for (int pxi = 0; pxi < Size; pxi++)
                {
                    float r = 0f, g = 0f, b = 0f, a = 0f;
                    for (int sy = 0; sy < S; sy++)
                        for (int sx = 0; sx < S; sx++)
                        {
                            float x = ((pxi + (sx + 0.5f) / S) / Size) * 2f - 1f;
                            float y = ((py + (sy + 0.5f) / S) / Size) * 2f - 1f;
                            x *= 1.04f; y *= 1.04f;
                            int v = shape(x, y);
                            Color c;
                            if (v == 0)
                            {
                                if (shape(x * grow, y * grow) == 0) continue;
                                c = outline;
                            }
                            else
                            {
                                float light = Mathf.Lerp(0.82f, 1.25f, (y + 1f) * 0.5f);
                                c = baseColor * light;
                                if (v == 2) c = Color.Lerp(baseColor * 0.45f, outline, 0.3f);
                            }
                            r += c.r; g += c.g; b += c.b; a += 1f;
                        }
                    const float n = S * S;
                    px[py * Size + pxi] = a > 0f ? new Color(r / a, g / a, b / a, a / n) : new Color(0f, 0f, 0f, 0f);
                }
            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }
    }
}

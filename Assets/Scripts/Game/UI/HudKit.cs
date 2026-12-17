using System.Collections.Generic;
using UnityEngine;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// The HUD's shared look: palette, scale, rounded panels and cards, bars, key caps, chips, cost rows and the
    /// tooltip card. Every in-game panel draws through this so they all match.
    ///
    /// Scale: layouts are designed for a 1080-pixel-tall screen and multiplied by <see cref="S"/> (bigger on big
    /// screens, a little smaller on small ones). Use <see cref="U"/> for every size. Fonts are sized (not stretched),
    /// so text stays sharp.
    /// </summary>
    public static class HudKit
    {
        // ---------- Scale ----------

        /// <summary>UI scale for this frame (1 at 1080p).</summary>
        public static float S { get; private set; } = 1f;

        /// <summary>Extra scale the player could set later (options menu); 1 = default.</summary>
        public static float UserScale = 1f;

        /// <summary>Call at the start of every OnGUI that draws HUD (cheap; idempotent).</summary>
        public static void Begin()
        {
            float s = Mathf.Clamp(Screen.height / 1080f, 0.75f, 2.2f) * UserScale;
            if (!Mathf.Approximately(s, S)) { S = s; styles.Clear(); }
        }

        /// <summary>A size in 1080p pixels, scaled to the screen and rounded to whole pixels.</summary>
        public static float U(float v) => Mathf.Round(v * S);
        public static int F(float size) => Mathf.Max(8, Mathf.RoundToInt(size * S));

        // ---------- Palette ----------

        public static readonly Color PanelFill = new Color(0.075f, 0.072f, 0.066f, 0.93f);
        public static readonly Color PanelEdge = new Color(0.33f, 0.30f, 0.24f, 0.95f);
        public static readonly Color Raised = new Color(0.13f, 0.125f, 0.11f, 0.97f);
        public static readonly Color RaisedHover = new Color(0.19f, 0.175f, 0.145f, 0.98f);
        public static readonly Color Sunken = new Color(0.04f, 0.04f, 0.035f, 0.9f);
        public static readonly Color Accent = new Color(0.98f, 0.72f, 0.26f);
        public static readonly Color AccentDim = new Color(0.62f, 0.48f, 0.22f);
        public static readonly Color Text = new Color(0.94f, 0.92f, 0.87f);
        public static readonly Color TextDim = new Color(0.68f, 0.65f, 0.58f);
        public static readonly Color TextFaint = new Color(0.48f, 0.46f, 0.41f);
        public static readonly Color Good = new Color(0.48f, 0.87f, 0.43f);
        public static readonly Color Bad = new Color(1f, 0.42f, 0.34f);
        public static readonly Color Warn = new Color(1f, 0.74f, 0.3f);
        public static readonly Color Info = new Color(0.48f, 0.78f, 0.98f);

        public static string Hex(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);

        // ---------- Textures ----------

        static readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();
        static readonly Dictionary<string, GUIStyle> slices = new Dictionary<string, GUIStyle>();

        /// <summary>
        /// A rounded rectangle (antialiased), filled, with an optional edge, as a 9-slice style. 'radius' and 'edge'
        /// are in texture pixels; the texture is drawn 1:1 at the corners so they stay crisp.
        /// </summary>
        static GUIStyle Rounded(int radius, Color fill, Color edge, float edgeWidth)
        {
            string key = radius + "/" + fill + "/" + edge + "/" + edgeWidth;
            GUIStyle st;
            if (slices.TryGetValue(key, out st) && st.normal.background != null) return st;
            int size = radius * 2 + 4;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var px = new Color[size * size];
            float r = radius;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    // Distance to the rounded-rect boundary (negative inside).
                    float cx = Mathf.Clamp(x + 0.5f, r, size - r), cy = Mathf.Clamp(y + 0.5f, r, size - r);
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy)) - r;
                    if (x + 0.5f > r && x + 0.5f < size - r) d = Mathf.Max(-Mathf.Min(y + 0.5f, size - y - 0.5f), d);
                    if (y + 0.5f > r && y + 0.5f < size - r) d = Mathf.Max(-Mathf.Min(x + 0.5f, size - x - 0.5f), d);
                    float cover = Mathf.Clamp01(0.5f - d);
                    float inEdge = edgeWidth > 0f ? Mathf.Clamp01(d + edgeWidth + 0.5f) : 0f;
                    var c = Color.Lerp(fill, edge, inEdge);
                    c.a *= cover;
                    px[y * size + x] = c;
                }
            tex.SetPixels(px);
            tex.Apply();
            st = new GUIStyle { border = new RectOffset(radius + 1, radius + 1, radius + 1, radius + 1) };
            st.normal.background = tex;
            slices[key] = st;
            return st;
        }

        static void Draw(GUIStyle st, Rect r)
        {
            if (Event.current.type == EventType.Repaint) st.Draw(r, false, false, false, false);
        }

        /// <summary>A plain filled rectangle (tinted white texture).</summary>
        public static void Fill(Rect r, Color c)
        {
            if (Event.current.type != EventType.Repaint) return;
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        /// <summary>A rounded filled rectangle with an optional edge colour.</summary>
        public static void Round(Rect r, Color fill, Color? edge = null, int radius = 6)
        {
            int rad = Mathf.Max(2, Mathf.RoundToInt(radius * S));
            Draw(Rounded(rad, fill, edge ?? fill, edge.HasValue ? Mathf.Max(1f, S) : 0f), r);
        }

        // ---------- Building blocks ----------

        /// <summary>A HUD panel: soft shadow, dark rounded body, thin edge, and an amber accent line along the top.</summary>
        public static void Panel(Rect r, bool accent = true)
        {
            Round(new Rect(r.x - U(3), r.y - U(1), r.width + U(6), r.height + U(7)), new Color(0f, 0f, 0f, 0.35f), null, 10);
            Round(r, PanelFill, PanelEdge, 8);
            if (accent) Fill(new Rect(r.x + U(10), r.y + 1f, r.width - U(20), Mathf.Max(1f, U(2))), new Color(Accent.r, Accent.g, Accent.b, 0.75f));
        }

        /// <summary>A card (tile) background: raised, brighter on hover, amber edge when hovered or selected.</summary>
        public static void Card(Rect r, bool hover, bool selected, bool enabled = true)
        {
            Color fill = !enabled ? new Color(0.09f, 0.085f, 0.08f, 0.95f) : hover ? RaisedHover : Raised;
            Color edge = selected ? Accent : hover && enabled ? new Color(0.85f, 0.68f, 0.35f) : new Color(0.27f, 0.25f, 0.21f);
            Round(r, fill, edge, 6);
        }

        /// <summary>A rounded progress bar, 0..1.</summary>
        public static void Bar(Rect r, float f, Color fill, Color? back = null)
        {
            int rad = Mathf.Max(2, Mathf.RoundToInt(r.height / 2f / Mathf.Max(0.01f, S)));
            Round(r, back ?? new Color(0f, 0f, 0f, 0.65f), null, rad);
            f = Mathf.Clamp01(f);
            if (f <= 0f) return;
            float w = Mathf.Max(r.height, r.width * f);
            Round(new Rect(r.x, r.y, w, r.height), fill, null, rad);
            // A faint highlight along the top half for a little depth.
            Fill(new Rect(r.x + r.height / 2f, r.y + 1f, Mathf.Max(0f, w - r.height), Mathf.Max(1f, r.height * 0.3f)), new Color(1f, 1f, 1f, 0.18f));
        }

        public static Color HealthColor(float f) => f > 0.6f ? Good : f > 0.3f ? Warn : Bad;

        /// <summary>A small key cap ("A", "Q", "F1") in a corner, for hotkeys.</summary>
        public static void KeyCap(Rect at, string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            var st = Style(11, true, Text, TextAnchor.MiddleCenter);
            float w = Mathf.Max(at.height, st.CalcSize(new GUIContent(key)).x + U(8));
            var r = new Rect(at.x, at.y, w, at.height);
            Round(r, new Color(0.05f, 0.05f, 0.045f, 0.92f), new Color(Accent.r, Accent.g, Accent.b, 0.85f), 4);
            GUI.Label(r, key, Style(11, true, Accent, TextAnchor.MiddleCenter));
        }

        /// <summary>A rounded label chip ("Uses 4 power"). Returns its width.</summary>
        public static float Chip(float x, float y, float h, string text, Color color, bool alignRight = false)
        {
            var st = Style(11, true, color, TextAnchor.MiddleCenter);
            float w = st.CalcSize(new GUIContent(text)).x + U(14);
            var r = new Rect(alignRight ? x - w : x, y, w, h);
            Round(r, new Color(color.r * 0.18f, color.g * 0.18f, color.b * 0.18f, 0.92f), new Color(color.r, color.g, color.b, 0.55f), 10);
            GUI.Label(r, text, st);
            return w;
        }

        /// <summary>A small upper-case section heading with a faint rule after it.</summary>
        public static void Section(Rect r, string text, string extra = null)
        {
            var st = Style(10.5f, true, AccentDim, TextAnchor.MiddleLeft);
            string t = text.ToUpperInvariant();
            float w = st.CalcSize(new GUIContent(t)).x;
            GUI.Label(new Rect(r.x, r.y, w + 2f, r.height), t, st);
            float x = r.x + w + U(6);
            if (!string.IsNullOrEmpty(extra))
            {
                var es = Style(10.5f, false, TextFaint, TextAnchor.MiddleLeft);
                float ew = es.CalcSize(new GUIContent(extra)).x;
                GUI.Label(new Rect(x, r.y, ew + 2f, r.height), extra, es);
                x += ew + U(6);
            }
            if (r.xMax - x > U(8)) Fill(new Rect(x, r.y + r.height / 2f, r.xMax - x, 1f), new Color(PanelEdge.r, PanelEdge.g, PanelEdge.b, 0.5f));
        }

        /// <summary>
        /// A cost as resource icons and amounts ("[icon] 50  [icon] 20"). Amounts the network can't cover now are red.
        /// stock == null: no affordability colouring. Returns the width used.
        /// </summary>
        public static float CostRow(float x, float y, float h, GameData data, ResourceCost cost, System.Func<int, int> stock, bool center = false, float centerWidth = 0f)
        {
            var st = Style(12, true, Text, TextAnchor.MiddleLeft);
            float icon = h, gap = U(6), total = 0f;
            // Measure first (for centring).
            foreach (var r in data.Resources)
                if (cost[r.Index] > 0) total += icon + U(2) + st.CalcSize(new GUIContent(cost[r.Index].ToString())).x + gap;
            if (total == 0f)
            {
                var fs = Style(12, true, TextDim, center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft);
                GUI.Label(new Rect(center ? x : x, y, center ? centerWidth : U(40), h), "free", fs);
                return U(30);
            }
            total -= gap;
            float cx = center ? x + (centerWidth - total) / 2f : x;
            foreach (var r in data.Resources)
            {
                int amount = cost[r.Index];
                if (amount <= 0) continue;
                GUI.DrawTexture(new Rect(cx, y, icon, icon), ResourceIcons.Get(r), ScaleMode.ScaleToFit);
                cx += icon + U(2);
                bool short_ = stock != null && stock(r.Index) < amount;
                var ns = Style(12, true, short_ ? Bad : Text, TextAnchor.MiddleLeft);
                string s = amount.ToString();
                float w = ns.CalcSize(new GUIContent(s)).x;
                GUI.Label(new Rect(cx, y, w + 2f, h), s, ns);
                cx += w + gap;
            }
            return total;
        }

        /// <summary>A darkening strip across the bottom of a card for a readable caption.</summary>
        public static void Caption(Rect card, string text, float height, float fontSize = 11.5f)
        {
            var strip = new Rect(card.x + 1f, card.yMax - height - 1f, card.width - 2f, height);
            Fill(strip, new Color(0f, 0f, 0f, 0.55f));
            var st = Style(fontSize, true, Text, TextAnchor.MiddleCenter);
            var content = new GUIContent(text);
            // Shrink long names to fit rather than clipping them.
            float size = fontSize;
            while (size > 8f && st.CalcSize(content).x > strip.width - U(4)) { size -= 0.5f; st = Style(size, true, Text, TextAnchor.MiddleCenter); }
            GUI.Label(strip, content, st);
        }

        /// <summary>The tooltip card: above 'panel' (or below it), following the mouse horizontally.</summary>
        public static void Tooltip(Rect panel, bool below = false)
        {
            if (string.IsNullOrEmpty(GUI.tooltip)) return;
            // Only the panel the mouse is over shows it (GUI.tooltip is shared by every HUD drawn this frame).
            if (!panel.Contains(Event.current.mousePosition)) return;
            var st = Style(12.5f, false, Text, TextAnchor.UpperLeft, true);
            st.padding = new RectOffset((int)U(12), (int)U(12), (int)U(9), (int)U(10));
            var content = new GUIContent(GUI.tooltip);
            float tw = Mathf.Min(U(380), st.CalcSize(content).x + 2f), th = st.CalcHeight(content, tw);
            var r = new Rect(Mathf.Clamp(Event.current.mousePosition.x - tw / 2f, U(6), Screen.width - tw - U(6)), below ? panel.yMax + U(10) : panel.y - th - U(10), tw, th);
            Round(new Rect(r.x - U(2), r.y, r.width + U(4), r.height + U(4)), new Color(0f, 0f, 0f, 0.4f), null, 8);
            Round(r, new Color(0.06f, 0.058f, 0.052f, 0.97f), new Color(Accent.r, Accent.g, Accent.b, 0.7f), 7);
            GUI.Label(r, content, st);
        }

        // ---------- Text styles ----------

        static readonly Dictionary<string, GUIStyle> styles = new Dictionary<string, GUIStyle>();

        /// <summary>A label style (cached): size in 1080p points, bold or not, colour, alignment, wrapping.</summary>
        public static GUIStyle Style(float size, bool bold, Color color, TextAnchor align = TextAnchor.MiddleLeft, bool wrap = false)
        {
            string key = size + (bold ? "b" : "") + color + align + wrap;
            GUIStyle st;
            if (styles.TryGetValue(key, out st)) return st;
            st = new GUIStyle(GUI.skin.label)
            {
                fontSize = F(size), fontStyle = bold ? FontStyle.Bold : FontStyle.Normal, alignment = align,
                wordWrap = wrap, richText = true, clipping = TextClipping.Overflow, padding = new RectOffset(0, 0, 0, 0), margin = new RectOffset(0, 0, 0, 0)
            };
            st.normal.textColor = color;
            styles[key] = st;
            return st;
        }

        /// <summary>The letter of a hotkey tag ("[Q] " -> "Q").</summary>
        public static string KeyLetter(UnityEngine.InputSystem.Key key) => ControlScheme.Tag(key).Trim().Trim('[', ']');
    }
}

using UnityEngine;
using Wasteland.Sim;
using static Wasteland.ModelKit;

namespace Wasteland
{
    /// <summary>
    /// Ruined buildings (salvageable resource nodes): broken concrete shells sized to the ruin's footprint and as tall
    /// as its standing storeys, in four kinds picked by the ruin's Variant: apartment block, storefront, warehouse and
    /// office. Window bands are blown out, facades scorched, the top storey broken into jagged chunks with exposed
    /// rebar and a slab hanging off, and rubble spills out at the base.
    /// Pieces sit in four layers that are stripped as scavengers work (see ScrapPile.Show): below 75% the broken top
    /// comes down, below 50% the middle storeys, below 25% the ground floor, leaving a low rubble footprint.
    /// </summary>
    public static class RuinModels
    {
        static readonly Color[] ConcreteTones =
        {
            new Color(0.52f, 0.5f, 0.46f), new Color(0.44f, 0.42f, 0.4f), new Color(0.5f, 0.43f, 0.36f), new Color(0.4f, 0.4f, 0.4f)
        };
        static readonly Color Brick = new Color(0.5f, 0.3f, 0.24f);
        static readonly Color Tin = new Color(0.46f, 0.44f, 0.4f);
        static readonly Color Hole = new Color(0.07f, 0.07f, 0.07f);
        static readonly Color OfficeGlass = new Color(0.17f, 0.22f, 0.26f);
        static readonly Color Scorch = new Color(0.09f, 0.08f, 0.07f);
        static readonly Color Rebar = new Color(0.42f, 0.24f, 0.14f);
        static readonly Color Awning = new Color(0.55f, 0.22f, 0.18f);
        static readonly Color SignFaded = new Color(0.62f, 0.55f, 0.3f);

        class Ctx
        {
            public Transform[] L = new Transform[4];
            public System.Random rng;
            public float sx, sz;      // shell size
            public int kind;          // 0 apartment, 1 storefront, 2 warehouse, 3 office
            public Color wall;
            public float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        }

        public static ScrapPile Build(Transform body, Ruin r, float tile, int seed)
        {
            var pile = new ScrapPile { KeepScale = true };
            var c = new Ctx { rng = new System.Random(seed) };
            for (int i = 0; i < 4; i++)
            {
                var g = new GameObject("Layer " + i);
                g.transform.SetParent(body, false);
                pile.Layers[i] = g;
                c.L[i] = g.transform;
            }
            c.kind = r.Variant & 3;
            int floors = Mathf.Clamp(r.Floors, 1, 5);
            c.sx = r.W * tile - 0.4f;
            c.sz = r.H * tile - 0.4f;
            c.wall = c.kind == 1 ? Brick : c.kind == 2 ? Tin : ConcreteTones[(r.Variant + r.X + r.Y) & 3];
            pile.Variant = c.kind == 0 ? "Apartment block" : c.kind == 1 ? "Storefront" : c.kind == 2 ? "Warehouse" : "Office";
            float fh = c.kind == 2 ? 3.4f : 3f;

            RubbleFootprint(c);

            for (int k = 0; k < floors; k++)
            {
                int layer = k == 0 ? 1 : 2;
                float y0 = k * fh;
                bool top = k == floors - 1;
                if (!top)
                {
                    Storey(c, c.L[layer], k, y0, fh, true);
                    // The highest storey left at each step gets a broken crown (hidden inside the storey above until then).
                    if (k == 0) Crown(c, c.L[layer], y0 + fh);
                }
                else
                {
                    // The top storey: a jagged lower part stays with its storey, the broken upper part goes first.
                    float lower = fh * 0.45f;
                    Storey(c, c.L[layer], k, y0, lower, false);
                    Crown(c, c.L[layer], y0 + lower);
                    BrokenTop(c, c.L[3], y0 + lower, fh - lower, floors);
                }
            }
            if (floors == 1)
            {
                // Single-storey ruins: some leaning wall slabs and a spill heap make the middle step visible.
                for (int i = 0; i < 2; i++)
                    Box(c.L[2], "Leaning slab", new Vector3(c.R(-0.3f, 0.3f) * c.sx, 1.6f, (i == 0 ? -1f : 1f) * (c.sz / 2f + 0.15f)),
                        new Vector3(c.sx * 0.35f, 2.2f, 0.25f), c.wall * 0.9f, new Vector3((i == 0 ? -1f : 1f) * 18f, c.R(-10f, 10f), 0f));
            }
            return pile;
        }

        /// <summary>The low heap left at the end (layer 0), plus rubble spilling out of the walls.</summary>
        static void RubbleFootprint(Ctx c)
        {
            var L0 = c.L[0];
            Part(PrimitiveType.Sphere, L0, "Rubble mound", new Vector3(0f, -0.2f, 0f), new Vector3(c.sx * 1.02f, 2.2f, c.sz * 1.02f), c.wall * 0.8f);
            Part(PrimitiveType.Sphere, L0, "Rubble mound", new Vector3(c.R(-0.2f, 0.2f) * c.sx, 0.1f, c.R(-0.2f, 0.2f) * c.sz), new Vector3(c.sx * 0.55f, 1.8f, c.sz * 0.5f), c.wall * 0.7f);
            int chunks = 4 + Mathf.Min(10, (int)((c.sx + c.sz) / 2.5f));
            for (int i = 0; i < chunks; i++)
            {
                float s = c.R(0.5f, 1.3f);
                Box(L0, "Chunk", new Vector3(c.R(-0.45f, 0.45f) * c.sx, s * 0.3f + 0.2f, c.R(-0.45f, 0.45f) * c.sz), new Vector3(s, s * 0.5f, s * 0.8f),
                    c.wall * c.R(0.7f, 1f), new Vector3(c.R(-25f, 25f), c.R(0f, 360f), c.R(-25f, 25f)));
            }
            for (int i = 0; i < 3; i++)
            {
                Vector3 a = new Vector3(c.R(-0.35f, 0.35f) * c.sx, 0.5f, c.R(-0.35f, 0.35f) * c.sz);
                Strut(L0, "Rebar", a, a + new Vector3(c.R(-0.5f, 0.5f), c.R(0.6f, 1.2f), c.R(-0.5f, 0.5f)), 0.05f, Rebar);
            }
            // Spill heaps against the outside of the walls (most on the front).
            int heaps = 2 + Mathf.Min(3, (int)(c.sx / 5f));
            for (int i = 0; i < heaps; i++)
            {
                bool front = i < heaps - 1;
                Vector3 p = front ? new Vector3(c.R(-0.4f, 0.4f) * c.sx, 0f, -c.sz / 2f - 0.2f)
                                  : new Vector3(c.sx / 2f + 0.2f, 0f, c.R(-0.4f, 0.4f) * c.sz);
                float s = c.R(1.0f, 1.8f);
                Part(PrimitiveType.Sphere, L0, "Spill heap", p, new Vector3(s, s * 0.5f, s * 0.7f), c.wall * 0.72f);
                for (int k = 0; k < 3; k++)
                {
                    float q = c.R(0.35f, 0.7f);
                    Box(L0, "Spill chunk", p + new Vector3(c.R(-0.5f, 0.5f), q * 0.3f + 0.1f, c.R(-0.4f, 0.4f)), new Vector3(q, q * 0.5f, q * 0.8f), c.wall * c.R(0.75f, 0.95f),
                        new Vector3(c.R(-25f, 25f), c.R(0f, 360f), c.R(-25f, 25f)));
                }
            }
        }

        /// <summary>One storey: a solid core (blocks sight), blown-out window bands, facade pillars and the kind's details.</summary>
        static void Storey(Ctx c, Transform t, int k, float y0, float h, bool full)
        {
            Color wall = c.wall * (k % 2 == 0 ? 1f : 0.94f);
            Box(t, "Storey", new Vector3(0f, y0 + h / 2f, 0f), new Vector3(c.sx - 0.3f, h, c.sz - 0.3f), wall);
            if (full) Box(t, "Floor slab", new Vector3(0f, y0 + h - 0.08f, 0f), new Vector3(c.sx - 0.1f, 0.16f, c.sz - 0.1f), wall * 0.82f);

            bool ground = k == 0;
            float bandH = c.kind == 3 ? Mathf.Min(1.6f, h * 0.55f) : Mathf.Min(1.1f, h * 0.4f);
            float bandY = y0 + Mathf.Min(h * 0.55f, 1.6f);
            Color glass = c.kind == 3 ? OfficeGlass : Hole;
            if (h >= 1.2f)
            {
                // Window bands on all four faces, pillars on the front and left faces.
                for (int f = 0; f < 4; f++)
                {
                    bool alongX = f < 2;
                    float len = (alongX ? c.sx : c.sz) - 0.6f;
                    float off = (f % 2 == 0 ? -1f : 1f) * ((alongX ? c.sz : c.sx) / 2f - 0.15f + 0.02f);
                    if (ground && f == 0 && (c.kind == 1 || c.kind == 2)) continue;   // storefront / warehouse fronts get their own
                    Vector3 p = alongX ? new Vector3(0f, bandY, off) : new Vector3(off, bandY, 0f);
                    Box(t, "Windows", p, alongX ? new Vector3(len, bandH, 0.06f) : new Vector3(0.06f, bandH, len), glass);
                    if (f == 0 || f == 2)
                    {
                        int n = Mathf.Clamp(Mathf.RoundToInt(len / (c.kind == 3 ? 1.6f : 3f)), 1, 6);
                        for (int i = 1; i < n; i++)
                        {
                            float q = -len / 2f + i * len / n;
                            Vector3 pp = alongX ? new Vector3(q, bandY, off + 0.02f * Mathf.Sign(off)) : new Vector3(off + 0.02f * Mathf.Sign(off), bandY, q);
                            Box(t, "Pillar", pp, alongX ? new Vector3(c.kind == 3 ? 0.12f : 0.4f, bandH + 0.1f, 0.1f) : new Vector3(0.1f, bandH + 0.1f, c.kind == 3 ? 0.12f : 0.4f), wall * 1.05f);
                        }
                    }
                }
            }
            // Scorch marks above some windows on the front.
            if (c.rng.NextDouble() < 0.6 && h >= 1.2f)
                Box(t, "Scorch", new Vector3(c.R(-0.3f, 0.3f) * c.sx, bandY + bandH * 0.5f + 0.3f, -c.sz / 2f + 0.12f), new Vector3(c.R(0.8f, 1.8f), 0.9f, 0.04f), Scorch);

            switch (c.kind)
            {
                case 0:   // apartment balconies on the front
                    if (!ground && h >= 1.2f)
                    {
                        int n = Mathf.Max(1, Mathf.RoundToInt(c.sx / 4f));
                        for (int i = 0; i < n; i++)
                        {
                            float x = -c.sx / 2f + (i + 0.5f) * c.sx / n;
                            bool broken = c.rng.NextDouble() < 0.35;
                            Box(t, "Balcony", new Vector3(x, y0 + 0.1f, -c.sz / 2f - 0.25f), new Vector3(1.3f, 0.12f, 0.6f), wall * 0.85f,
                                broken ? new Vector3(-25f, 0f, c.R(-10f, 10f)) : Vector3.zero);
                            if (!broken) Box(t, "Railing", new Vector3(x, y0 + 0.4f, -c.sz / 2f - 0.53f), new Vector3(1.3f, 0.5f, 0.05f), Rebar);
                        }
                    }
                    break;
                case 1:   // storefront: shop window, sagging awning, faded sign
                    if (ground)
                    {
                        Box(t, "Shop window", new Vector3(0f, y0 + 1.2f, -c.sz / 2f + 0.13f), new Vector3(c.sx * 0.7f, 1.9f, 0.06f), Hole);
                        Box(t, "Awning", new Vector3(0f, y0 + 2.3f, -c.sz / 2f - 0.35f), new Vector3(c.sx * 0.75f, 0.06f, 0.9f), Awning, new Vector3(22f, 0f, c.R(-6f, 6f)));
                        for (int i = 0; i < 4; i++)
                            Box(t, "Awning stripe", new Vector3(-c.sx * 0.3f + i * c.sx * 0.2f, y0 + 2.33f, -c.sz / 2f - 0.35f), new Vector3(c.sx * 0.08f, 0.065f, 0.9f), new Color(0.75f, 0.7f, 0.6f), new Vector3(22f, 0f, 0f));
                        if (h > 2.6f)
                            Box(t, "Shop sign", new Vector3(0f, y0 + 2.75f, -c.sz / 2f + 0.1f), new Vector3(c.sx * 0.5f, 0.45f, 0.08f), SignFaded, new Vector3(0f, 0f, c.R(-4f, 4f)));
                    }
                    break;
                case 2:   // warehouse: roller doors on the ground floor
                    if (ground)
                    {
                        int n = Mathf.Max(1, Mathf.RoundToInt(c.sx / 5f));
                        for (int i = 0; i < n; i++)
                        {
                            float x = -c.sx / 2f + (i + 0.5f) * c.sx / n;
                            bool torn = i % 2 == 1;
                            Box(t, "Roller door", new Vector3(x, y0 + 1.3f, -c.sz / 2f + 0.12f), new Vector3(2.4f, 2.6f, 0.06f), torn ? Hole : Steel * 0.9f);
                            if (torn) Box(t, "Torn door", new Vector3(x, y0 + 2.3f, -c.sz / 2f + 0.06f), new Vector3(2.4f, 0.6f, 0.06f), Rust, new Vector3(-20f, 0f, 6f));
                        }
                    }
                    break;
            }
        }

        /// <summary>Jagged leftovers on a storey's top: rebar, slab chunks and a low broken wall stub.</summary>
        static void Crown(Ctx c, Transform t, float y)
        {
            for (int i = 0; i < 4; i++)
            {
                Vector3 a = new Vector3(c.R(-0.42f, 0.42f) * c.sx, y, c.R(-0.42f, 0.42f) * c.sz);
                Strut(t, "Rebar", a, a + new Vector3(c.R(-0.4f, 0.4f), c.R(0.5f, 1.1f), c.R(-0.4f, 0.4f)), 0.05f, Rebar);
            }
            for (int i = 0; i < 3; i++)
            {
                float s = c.R(0.6f, 1.2f);
                Box(t, "Slab chunk", new Vector3(c.R(-0.35f, 0.35f) * c.sx, y + s * 0.2f, c.R(-0.35f, 0.35f) * c.sz), new Vector3(s, s * 0.35f, s * 0.8f),
                    c.wall * c.R(0.75f, 0.95f), new Vector3(c.R(-20f, 20f), c.R(0f, 360f), c.R(-20f, 20f)));
            }
            float side = c.rng.NextDouble() < 0.5 ? -1f : 1f;
            Box(t, "Wall stub", new Vector3(side * (c.sx / 2f - 0.3f), y + 0.45f, c.R(-0.2f, 0.2f) * c.sz), new Vector3(0.3f, 0.9f, c.sz * c.R(0.3f, 0.6f)), c.wall * 0.95f);
        }

        /// <summary>The broken upper part of the top storey: jagged chunks, rebar, a hanging slab, roof clutter.</summary>
        static void BrokenTop(Ctx c, Transform t, float y0, float h, int floors)
        {
            int chunks = 2 + c.rng.Next(2);
            float x = -c.sx / 2f + 0.15f;
            float total = c.sx - 0.3f;
            for (int i = 0; i < chunks; i++)
            {
                float wPart = i == chunks - 1 ? (c.sx / 2f - 0.15f) - x : total * c.R(0.2f, 0.45f);
                if (wPart < 0.4f) break;
                float hh = h * c.R(0.35f, 1.0f) + (c.kind == 2 ? 0f : c.R(0f, 0.8f));
                float zd = (c.sz - 0.3f) * c.R(0.55f, 1f);
                float zoff = ((c.sz - 0.3f) - zd) / 2f * (c.rng.NextDouble() < 0.5 ? -1f : 1f);
                Box(t, "Broken wall", new Vector3(x + wPart / 2f, y0 + hh / 2f, zoff), new Vector3(wPart, hh, zd), c.wall * c.R(0.88f, 1f));
                // Exposed rebar out of the broken top.
                for (int k = 0; k < 2; k++)
                {
                    Vector3 a = new Vector3(x + wPart * c.R(0.15f, 0.85f), y0 + hh, zoff + zd * c.R(-0.4f, 0.4f));
                    Strut(t, "Rebar", a, a + new Vector3(c.R(-0.4f, 0.4f), c.R(0.6f, 1.4f), c.R(-0.4f, 0.4f)), 0.05f, Rebar);
                }
                x += wPart;
            }
            // A slab hanging off one side.
            float side = c.rng.NextDouble() < 0.5 ? -1f : 1f;
            Box(t, "Hanging slab", new Vector3(side * c.sx * 0.3f, y0 - 0.4f, -c.sz / 2f - 0.1f), new Vector3(c.sx * 0.35f, 0.18f, Mathf.Min(2.5f, c.sz * 0.45f)),
                c.wall * 0.8f, new Vector3(-35f, 0f, side * 8f));

            switch (c.kind)
            {
                case 2:   // warehouse: exposed roof trusses and a couple of fallen roof sheets
                {
                    int n = Mathf.Max(2, Mathf.RoundToInt(c.sz / 3f));
                    for (int i = 0; i < n; i++)
                    {
                        float z = -c.sz / 2f + (i + 0.5f) * c.sz / n;
                        Strut(t, "Truss", new Vector3(-c.sx / 2f + 0.2f, y0 + h * 0.7f, z), new Vector3(c.sx / 2f - 0.2f, y0 + h * 0.7f + c.R(-0.3f, 0.3f), z), 0.14f, Rust);
                    }
                    for (int i = 0; i < 2; i++)
                        Box(t, "Roof sheet", new Vector3(c.R(-0.3f, 0.3f) * c.sx, y0 + h * 0.6f, c.R(-0.3f, 0.3f) * c.sz), new Vector3(2.2f, 0.06f, 1.6f), Tin * 0.85f,
                            new Vector3(c.R(-25f, 25f), c.R(0f, 360f), c.R(-25f, 25f)));
                    break;
                }
                case 3:   // office: rooftop plant and a toppled antenna
                {
                    Box(t, "AC unit", new Vector3(c.sx * 0.2f, y0 + 0.45f, c.sz * 0.15f), new Vector3(1.2f, 0.9f, 0.9f), Steel);
                    Cyl(t, "Water tank", new Vector3(-c.sx * 0.25f, y0 + 0.7f, c.sz * 0.2f), 1.2f, 1.4f, Rust);
                    Strut(t, "Antenna", new Vector3(0f, y0 + 0.2f, 0f), new Vector3(c.sx * 0.3f, y0 + 1.6f, -c.sz * 0.2f), 0.08f, DarkSteel);
                    break;
                }
                default:
                    if (floors >= 3)
                        Box(t, "Stair core", new Vector3(c.sx * c.R(-0.25f, 0.25f), y0 + h * 0.7f, c.sz * 0.2f), new Vector3(1.6f, h * 1.4f, 1.6f), c.wall * 0.92f);
                    break;
            }
            // Scorch over the broken edge.
            Box(t, "Scorch", new Vector3(c.R(-0.3f, 0.3f) * c.sx, y0 + 0.2f, -c.sz / 2f + 0.12f), new Vector3(c.R(1.0f, 2.0f), 0.8f, 0.04f), Scorch);
        }
    }
}

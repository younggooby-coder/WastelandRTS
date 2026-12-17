using System.Collections.Generic;
using UnityEngine;
using static Wasteland.ModelKit;

namespace Wasteland
{
    /// <summary>
    /// Construction site / blueprint shown while a building is going up: a dirt-and-concrete pad with the footprint
    /// and column grid chalked out in the owner's colour, owner-coloured base plates where each column will stand,
    /// and a rusty iron I-beam frame that assembles with progress: corner column stubs at 0, then the columns rise,
    /// the mid and top ring girders slide in, X cross-braces go up on every wall and the roof girders close it off.
    /// A small jib crane (owner-coloured arm) swings a slung girder, a welding spark flickers at the member being
    /// fitted, and a stack of spare girders on the pad gets used up as the frame grows.
    /// Bays (columns per side) are derived from the footprint, so 2x2 to 5x5 tiles all read sensibly.
    /// </summary>
    public sealed class BlueprintModel
    {
        static readonly Color Iron = new Color(0.3f, 0.19f, 0.13f);       // rusty dark iron (webs, columns)
        static readonly Color IronDark = new Color(0.2f, 0.15f, 0.12f);   // flanges, a shade darker
        static readonly Color Plate = new Color(0.4f, 0.27f, 0.18f);      // riveted cap plates
        static readonly Color Dirt = new Color(0.42f, 0.37f, 0.3f);       // packed dirt / rough concrete pad
        static readonly Color Spark = new Color(1f, 0.92f, 0.6f);

        const float H = 3.2f;          // frame height (jib tops out at ~3.65)
        const float Inset = 0.35f;     // column centre lines in from the footprint edge
        const float Stub = 0.3f;       // corner column stubs at 0 progress

        // A member grows along its local +Y from its start point; children span y 0..1 so scaling Y reveals it.
        struct Piece
        {
            public Transform T;
            public Vector3 A, Dir;     // start and axis in Root space (for the spark)
            public float Len, Min;     // full length; fraction shown before its window opens (stubs)
            public float T0, T1;       // progress window over which it grows
        }

        // Plain show/hide items (cap plates, the spare girders that get used up).
        struct Toggle
        {
            public GameObject Go;
            public float At;
            public bool ShowAbove;     // true: appears at At; false: disappears at At
        }

        public Transform Root { get; private set; }

        Piece[] pieces;
        Toggle[] toggles;
        Transform jib, chain, spark;
        Renderer sparkRenderer;
        float jibYaw, time, progress = -1f, seed;
        bool sparkOn;

        public static BlueprintModel Build(Transform parent, float width, float depth, Color owner)
        {
            var m = new BlueprintModel();
            var root = Group(parent, "Blueprint", Vector3.zero);
            m.Root = root;
            m.seed = Random.value * 10f;
            var pieces = new List<Piece>(48);
            var toggles = new List<Toggle>(8);

            float hw = width / 2f, hd = depth / 2f;
            int nx = Mathf.Clamp(Mathf.RoundToInt(width / 3.6f), 1, 4);
            int nz = Mathf.Clamp(Mathf.RoundToInt(depth / 3.6f), 1, 4);
            float x0 = -hw + Inset, x1 = hw - Inset, z0 = -hd + Inset, z1 = hd - Inset;
            float bx = (x1 - x0) / nx, bz = (z1 - z0) / nz;
            Color chalk = Color.Lerp(owner, Color.white, 0.25f);

            // Pad and layout marks (always visible: this is what "blueprint" reads as from far away).
            Box(root, "Pad", new Vector3(0f, 0.04f, 0f), new Vector3(width, 0.08f, depth), Dirt);
            const float ly = 0.088f, lt = 0.1f, lh = 0.015f;
            Box(root, "Layout line", new Vector3(0f, ly, z0), new Vector3(x1 - x0 + lt, lh, lt), chalk);
            Box(root, "Layout line", new Vector3(0f, ly, z1), new Vector3(x1 - x0 + lt, lh, lt), chalk);
            Box(root, "Layout line", new Vector3(x0, ly, 0f), new Vector3(lt, lh, z1 - z0 + lt), chalk);
            Box(root, "Layout line", new Vector3(x1, ly, 0f), new Vector3(lt, lh, z1 - z0 + lt), chalk);
            for (int i = 1; i < nx; i++)
                Box(root, "Grid line", new Vector3(x0 + i * bx, ly - 0.002f, 0f), new Vector3(lt * 0.6f, lh, z1 - z0), chalk * 0.85f);
            for (int j = 1; j < nz; j++)
                Box(root, "Grid line", new Vector3(0f, ly - 0.002f, z0 + j * bz), new Vector3(x1 - x0, lh, lt * 0.6f), chalk * 0.85f);

            // Perimeter columns: corners first (shown as stubs from the start), then the in-between ones.
            int rank = 0, inner = 2 * (nx + nz) - 4;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i <= nx; i++)
                {
                    for (int j = 0; j <= nz; j++)
                    {
                        bool edgeX = i == 0 || i == nx, edgeZ = j == 0 || j == nz;
                        if (!edgeX && !edgeZ) continue;
                        bool corner = edgeX && edgeZ;
                        if (corner != (pass == 0)) continue;
                        var p = new Vector3(x0 + i * bx, 0.08f, z0 + j * bz);
                        Box(root, "Base plate", p + new Vector3(0f, 0.02f, 0f), new Vector3(0.42f, 0.04f, 0.42f), owner);
                        // Flanges parallel to the wall they stand in.
                        Vector3 zDir = edgeZ ? Vector3.forward : Vector3.right;
                        float t0 = corner ? rank * 0.02f : 0.06f + 0.06f * rank / Mathf.Max(1, inner);
                        pieces.Add(Member(root, "Column", p, Vector3.up, H - 0.08f, zDir, 0, corner ? Stub / H : 0f, t0, t0 + 0.3f));
                        rank++;
                    }
                }
                if (pass == 0) rank = 0;
            }

            // Ring girders: mid level, then top level; each wall's girder slides out from one corner.
            float[] levels = { H * 0.5f, H - 0.12f };
            for (int l = 0; l < 2; l++)
            {
                float y = levels[l], w0 = l == 0 ? 0.3f : 0.45f;
                for (int s = 0; s < 4; s++)
                {
                    float a0 = w0 + s * 0.04f, a1 = a0 + 0.08f;
                    switch (s)
                    {
                        case 0: pieces.Add(Member(root, "Girder", new Vector3(x0, y, z0), Vector3.right, x1 - x0, Vector3.up, 1, 0f, a0, a1)); break;
                        case 1: pieces.Add(Member(root, "Girder", new Vector3(x1, y, z0), Vector3.forward, z1 - z0, Vector3.up, 1, 0f, a0, a1)); break;
                        case 2: pieces.Add(Member(root, "Girder", new Vector3(x1, y, z1), Vector3.left, x1 - x0, Vector3.up, 1, 0f, a0, a1)); break;
                        default: pieces.Add(Member(root, "Girder", new Vector3(x0, y, z1), Vector3.back, z1 - z0, Vector3.up, 1, 0f, a0, a1)); break;
                    }
                }
            }

            // Riveted cap plates on the top corners, once the top ring is in.
            for (int c = 0; c < 4; c++)
            {
                var cp = new Vector3((c & 1) == 0 ? x0 : x1, H + 0.015f, (c & 2) == 0 ? z0 : z1);
                var plate = Box(root, "Cap plate", cp, new Vector3(0.5f, 0.03f, 0.5f), Plate);
                toggles.Add(new Toggle { Go = plate, At = 0.6f + c * 0.01f, ShowAbove = true });
            }

            // X cross-bracing: one bay per wall (different bays on opposite walls), strapped on the outer face.
            float yb = 0.15f, yt = H - 0.2f;
            for (int s = 0; s < 4; s++)
            {
                bool alongX = s % 2 == 0;
                int bays = alongX ? nx : nz, bay = s < 2 ? 0 : bays - 1;
                float bl = alongX ? bx : bz;
                Vector3 n, origin, run;
                switch (s)
                {
                    case 0: n = Vector3.back; origin = new Vector3(x0 + bay * bx, 0f, z0); run = Vector3.right; break;
                    case 1: n = Vector3.right; origin = new Vector3(x1, 0f, z0 + bay * bz); run = Vector3.forward; break;
                    case 2: n = Vector3.forward; origin = new Vector3(x0 + bay * bx, 0f, z1); run = Vector3.right; break;
                    default: n = Vector3.left; origin = new Vector3(x0, 0f, z0 + bay * bz); run = Vector3.forward; break;
                }
                float a0 = 0.6f + s * 0.06f;
                for (int k = 0; k < 2; k++)
                {
                    Vector3 off = n * (0.16f + k * 0.03f);
                    Vector3 a = origin + off + run * (k == 0 ? 0.1f : bl - 0.1f) + Vector3.up * yb;
                    Vector3 b = origin + off + run * (k == 0 ? bl - 0.1f : 0.1f) + Vector3.up * yt;
                    Vector3 d = b - a;
                    float s0 = a0 + k * 0.03f;
                    pieces.Add(Member(root, "Brace", a, d.normalized, d.magnitude, n, 2, 0f, s0, s0 + 0.06f));
                }
            }

            // Roof girders across the interior grid lines (one down the middle for single-bay sites).
            float yr = H - 0.12f;
            int roofCount = (nx - 1) + (nz - 1);
            float rStep = roofCount > 0 ? 0.18f / roofCount : 0.18f;
            int r = 0;
            for (int i = 1; i < nx; i++, r++)
                pieces.Add(Member(root, "Roof girder", new Vector3(x0 + i * bx, yr, z0), Vector3.forward, z1 - z0, Vector3.up, 1, 0f, 0.8f + r * rStep, 0.82f + (r + 1) * rStep));
            for (int j = 1; j < nz; j++, r++)
                pieces.Add(Member(root, "Roof girder", new Vector3(x0, yr, z0 + j * bz), Vector3.right, x1 - x0, Vector3.up, 1, 0f, 0.8f + r * rStep, 0.82f + (r + 1) * rStep));
            if (roofCount == 0)
                pieces.Add(Member(root, "Roof girder", new Vector3(x0, yr, 0f), Vector3.right, x1 - x0, Vector3.up, 1, 0f, 0.8f, 1f));

            // Spare girders stacked on the pad, front-left; used up as the frame goes in.
            float sl = Mathf.Min(1.8f, (x1 - x0) * 0.45f), sx = x0 + 0.4f + sl / 2f, sz = z0 + 0.55f;
            Box(root, "Spare girder", new Vector3(sx, 0.16f, sz), new Vector3(sl, 0.16f, 0.2f), Iron);
            Box(root, "Spare girder", new Vector3(sx, 0.16f, sz + 0.24f), new Vector3(sl, 0.16f, 0.2f), IronDark);
            var top = Box(root, "Spare girder", new Vector3(sx + 0.1f, 0.32f, sz + 0.12f), new Vector3(sl * 0.9f, 0.16f, 0.2f), Iron, new Vector3(0f, 6f, 0f));
            toggles.Add(new Toggle { Go = top, At = 0.5f, ShowAbove = false });

            // Jib crane in the back-right corner: pole, owner-coloured arm, a chain with a slung girder.
            var jp = new Vector3(x1 - 0.45f, 0f, z1 - 0.45f);
            Box(root, "Jib pole", new Vector3(jp.x, (H + 0.5f) / 2f, jp.z), new Vector3(0.18f, H + 0.5f, 0.18f), IronDark);
            float arm = Mathf.Clamp(Mathf.Min(width, depth) * 0.3f, 1.1f, 2.2f);
            m.jib = Group(root, "Jib", new Vector3(jp.x, H + 0.45f, jp.z));
            m.jibYaw = Mathf.Atan2(-jp.x, -jp.z) * Mathf.Rad2Deg;
            m.jib.localRotation = Quaternion.Euler(0f, m.jibYaw, 0f);
            Box(m.jib, "Jib arm", new Vector3(0f, 0f, arm / 2f - 0.2f), new Vector3(0.16f, 0.16f, arm + 0.4f), owner);
            m.chain = Group(m.jib, "Chain", new Vector3(0f, -0.08f, arm - 0.1f));
            Box(m.chain, "Chain", new Vector3(0f, -0.5f, 0f), new Vector3(0.04f, 1f, 0.04f), IronDark);
            Box(m.chain, "Slung girder", new Vector3(0f, -1.06f, 0f), new Vector3(0.9f, 0.12f, 0.14f), Iron);

            // Welding spark: an unlit glow cube that sits at the tip of whatever is being fitted.
            var sp = GlowPart(PrimitiveType.Cube, root, "Weld spark", new Vector3(x0, Stub, z0), Vector3.one * 0.12f, Spark);
            m.spark = sp.transform;
            m.sparkRenderer = sp.GetComponent<Renderer>();

            m.pieces = pieces.ToArray();
            m.toggles = toggles.ToArray();
            m.SetProgress(0f);
            return m;
        }

        /// <summary>
        /// A member from a (Root space) along axis for len, grown by its group's Y scale.
        /// kind 0: I-beam column (web + two flanges). kind 1: girder (web + top flange). kind 2: flat brace strap.
        /// zDir: which way the web's depth faces (world up for girders, so the flange lies flat on top).
        /// </summary>
        static Piece Member(Transform root, string name, Vector3 a, Vector3 axis, float len, Vector3 zDir, int kind, float min, float t0, float t1)
        {
            var g = Group(root, name, a);
            g.localRotation = Quaternion.LookRotation(zDir, axis);
            Vector3 c = new Vector3(0f, 0.5f, 0f);
            switch (kind)
            {
                case 0:
                    Box(g, "Web", c, new Vector3(0.06f, 1f, 0.22f), Iron);
                    Box(g, "Flange", c + new Vector3(0f, 0f, 0.1f), new Vector3(0.24f, 1f, 0.05f), IronDark);
                    Box(g, "Flange", c - new Vector3(0f, 0f, 0.1f), new Vector3(0.24f, 1f, 0.05f), IronDark);
                    break;
                case 1:
                    Box(g, "Web", c + new Vector3(0f, 0f, -0.02f), new Vector3(0.06f, 1f, 0.2f), Iron);
                    Box(g, "Flange", c + new Vector3(0f, 0f, 0.095f), new Vector3(0.22f, 1f, 0.05f), IronDark);
                    break;
                default:
                    Box(g, "Strap", c, new Vector3(0.1f, 1f, 0.03f), Iron);
                    break;
            }
            return new Piece { T = g, A = a, Dir = axis, Len = len, Min = min, T0 = t0, T1 = t1 };
        }

        /// <summary>0..1 construction progress. Cheap to call every frame (does nothing if the value is unchanged).</summary>
        public void SetProgress(float fraction)
        {
            float f = Mathf.Clamp01(fraction);
            if (Mathf.Abs(f - progress) < 0.0005f) return;
            progress = f;

            float bestT0 = -1f;
            for (int i = 0; i < pieces.Length; i++)
            {
                ref var p = ref pieces[i];
                float k = Mathf.Clamp01((f - p.T0) / (p.T1 - p.T0));
                float grow = p.Min + (1f - p.Min) * k;
                bool show = grow > 0.001f;
                var go = p.T.gameObject;
                if (go.activeSelf != show) go.SetActive(show);
                if (!show) continue;
                p.T.localScale = new Vector3(1f, p.Len * grow, 1f);
                if (k > 0f && k < 1f && p.T0 > bestT0)
                {
                    bestT0 = p.T0;
                    spark.localPosition = p.A + p.Dir * (p.Len * grow);
                }
            }
            for (int i = 0; i < toggles.Length; i++)
            {
                bool show = toggles[i].ShowAbove ? f >= toggles[i].At : f < toggles[i].At;
                if (toggles[i].Go.activeSelf != show) toggles[i].Go.SetActive(show);
            }
            sparkOn = f < 0.999f;
        }

        /// <summary>Swings the jib and its slung girder, and flickers the welding spark. No allocations.</summary>
        public void Tick(float dt)
        {
            time += dt;
            jib.localRotation = Quaternion.Euler(0f, jibYaw + Mathf.Sin(time * 0.35f) * 25f, 0f);
            chain.localRotation = Quaternion.Euler(Mathf.Sin(time * 1.7f) * 5f, Mathf.Sin(time * 0.9f) * 20f, Mathf.Cos(time * 1.3f) * 4f);

            float n = Mathf.PerlinNoise(time * 18f, seed);
            bool on = sparkOn && n > 0.42f;
            if (sparkRenderer.enabled != on) sparkRenderer.enabled = on;
            if (on) spark.localScale = Vector3.one * (0.06f + 0.14f * n);
        }
    }
}

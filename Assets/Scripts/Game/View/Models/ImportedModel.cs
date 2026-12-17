using System.Collections.Generic;
using UnityEngine;

namespace Wasteland
{
    /// <summary>
    /// Models made in Blender (Assets/Resources/Models/*.fbx, sources in Art/*.blend), used in place of the code-built
    /// ones when present. The Blender material names decide how parts are drawn: "TeamPaint" takes the owner's colour,
    /// lamp/lit-glass materials glow, everything else gets the game's shared material in the Blender colour.
    /// Blender files have hundreds of small parts, so static parts are merged into one mesh per moving group
    /// (built once per model and group, then shared by every copy).
    /// </summary>
    public static class ImportedModel
    {
        static readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>();
        static readonly Dictionary<string, Merged> merged = new Dictionary<string, Merged>();

        class Merged { public Mesh Mesh; public string[] Names; public Color[] Colors; }

        static readonly HashSet<string> glowNames = new HashSet<string>
        {
            "GlassLit", "LampAmber", "LampRed", "LampGlow", "Headlight", "Taillight", "Amber", "RadGlow", "RadGlowCrack",
        };

        // Glow materials whose Blender base colour is dark (their brightness comes from emission): the colour to glow in.
        static readonly Dictionary<string, Color> glowColors = new Dictionary<string, Color>
        {
            { "RadGlow", new Color(0.55f, 1f, 0.22f) }, { "RadGlowCrack", new Color(0.36f, 0.66f, 0.14f) },
        };

        // Blender colours come out a little bright next to the code-built models; this brings them in line.
        const float Shade = 0.85f;

        public static bool Available(string name) => Prefab(name) != null;

        static GameObject Prefab(string name)
        {
            GameObject p;
            if (!prefabs.TryGetValue(name, out p))
            {
                p = Resources.Load<GameObject>("Models/" + name);
                prefabs[name] = p;
            }
            return p;
        }

        /// <summary>
        /// A copy of the model under 'parent', turned 'yaw' degrees and scaled. Blender files are modelled +X forward
        /// (vehicles) or -Y front (buildings); the FBX import maps those to -X and +Z, hence the yaw.
        /// </summary>
        public static Transform Spawn(string name, Transform parent, float scale, float yaw)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.localRotation = Quaternion.Euler(0f, yaw, 0f);
            root.localScale = Vector3.one * scale;
            var inst = Object.Instantiate(Prefab(name), root, false);
            inst.name = "Model";
            return root;
        }

        public static Transform FindDeep(Transform t, string name)
        {
            if (t == null) return null;
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                var f = FindDeep(t.GetChild(i), name);
                if (f != null) return f;
            }
            return null;
        }

        /// <summary>
        /// Replaces an imported pivot (whose axes come from Blender) with a clean group under 'parent' at the same place,
        /// facing the parent's way, and moves the pivot's children into it. The game turns and scales these groups.
        /// </summary>
        public static Transform Regroup(Transform pivot, Transform parent, string name)
        {
            var g = new GameObject(name).transform;
            g.SetParent(parent, false);
            g.position = pivot.position;
            g.localRotation = Quaternion.identity;
            var kids = new List<Transform>();
            for (int i = 0; i < pivot.childCount; i++) kids.Add(pivot.GetChild(i));
            foreach (var k in kids) k.SetParent(g, true);
            if (pivot.GetComponent<Renderer>() != null) pivot.SetParent(g, true);
            else pivot.name += " (imported pivot)";   // left empty; renamed so lookups find the new group
            return g;
        }

        public static Material Remap(string matName, Color color, Color team, bool linear = false)
        {
            if (linear) color = color.gamma;   // the FBX holds Blender's linear colours; Unity reads them as sRGB
            if (matName.StartsWith("TeamPaint")) return Visuals.MakeMaterial(team);
            if (matName.StartsWith("TeamDark")) return Visuals.MakeMaterial(new Color(team.r * 0.62f, team.g * 0.62f, team.b * 0.62f));   // a shaded team colour (panel seams, lower body)
            string baseName = matName.Split(' ', '.')[0];
            Color gc;
            if (glowColors.TryGetValue(baseName, out gc)) return ModelKit.Glow(gc);
            // Glow keeps a see-through glass's alpha (the Mech Depot's glass hall), but never fades out completely.
            if (glowNames.Contains(baseName)) return ModelKit.Glow(new Color(color.r, color.g, color.b, color.a < 0.95f ? Mathf.Max(color.a, 0.45f) : 1f));
            return Visuals.MakeMaterial(new Color(color.r * Shade, color.g * Shade, color.b * Shade, 1f));
        }

        static Color ColorOf(Material m)
        {
            if (m == null) return Color.grey;
            return m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.color;
        }

        /// <summary>
        /// Merges the static parts under each group (not counting parts inside another of the groups, or named in
        /// 'keep') into one mesh with a submesh per material, and gives every remaining part game materials.
        /// 'key' names the model so merged meshes are built once and shared.
        /// </summary>
        public static void Finish(string key, Color team, Transform[] groups, params string[] keep)
        {
            Finish(key, team, groups, false, keep);
        }

        /// <summary>As above; 'linear' converts the Blender colours from linear to sRGB so they match the Blender renders.</summary>
        public static void Finish(string key, Color team, Transform[] groups, bool linear, params string[] keep)
        {
            var groupSet = new HashSet<Transform>(groups);
            var keepSet = new HashSet<string>(keep);
            foreach (var g in groups)
            {
                var parts = new List<MeshRenderer>();
                foreach (var r in g.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (keepSet.Contains(r.name) || OwnedByOther(r.transform, g, groupSet)) continue;
                    if (r.GetComponent<MeshFilter>() == null || r.GetComponent<MeshFilter>().sharedMesh == null) continue;
                    parts.Add(r);
                }
                if (parts.Count == 0) continue;
                // Merging reads the meshes; if the import doesn't allow that (Read/Write off), leave the parts as they are.
                bool readable = true;
                foreach (var r in parts) if (!r.GetComponent<MeshFilter>().sharedMesh.isReadable) { readable = false; break; }
                if (!readable)
                {
                    Debug.LogWarning("ImportedModel: " + key + " meshes aren't readable (turn on Read/Write in the FBX import settings); not merging.");
                    continue;
                }

                string mkey = key + "/" + g.name + "/" + (Prefab(key) != null ? Prefab(key).GetHashCode() : 0);   // rebuilt if the model is re-imported
                Merged mg;
                if (!merged.TryGetValue(mkey, out mg) || mg.Mesh == null)
                {
                    mg = Build(g, parts);
                    merged[mkey] = mg;
                }
                var go = new GameObject("Merged");
                go.transform.SetParent(g, false);
                go.AddComponent<MeshFilter>().sharedMesh = mg.Mesh;
                var mr = go.AddComponent<MeshRenderer>();
                var mats = new Material[mg.Names.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = Remap(mg.Names[i], mg.Colors[i], team, linear);
                mr.sharedMaterials = mats;
                foreach (var r in parts)
                {
                    r.enabled = false;
                    var mf = r.GetComponent<MeshFilter>();
                    Kill(r);
                    Kill(mf);
                }
            }
            // Whatever wasn't merged (kept parts) still needs game materials.
            foreach (var g in groups)
                foreach (var r in g.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (r.name == "Merged") continue;
                    var src = r.sharedMaterials;
                    var mats = new Material[src.Length];
                    for (int i = 0; i < src.Length; i++)
                        mats[i] = src[i] == null ? Visuals.MakeMaterial(Color.grey) : Remap(src[i].name, ColorOf(src[i]), team, linear);
                    r.sharedMaterials = mats;
                }
        }

        static bool OwnedByOther(Transform t, Transform group, HashSet<Transform> groups)
        {
            for (var p = t; p != null && p != group; p = p.parent)
                if (groups.Contains(p)) return true;
            return false;
        }

        static Merged Build(Transform g, List<MeshRenderer> parts)
        {
            var byMat = new Dictionary<string, List<CombineInstance>>();
            var colors = new Dictionary<string, Color>();
            var order = new List<string>();
            Matrix4x4 toGroup = g.worldToLocalMatrix;
            foreach (var r in parts)
            {
                var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                var mats = r.sharedMaterials;
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    var m = s < mats.Length ? mats[s] : null;
                    string name = m != null ? m.name : "Default";
                    if (!byMat.ContainsKey(name))
                    {
                        byMat[name] = new List<CombineInstance>();
                        colors[name] = ColorOf(m);
                        order.Add(name);
                    }
                    byMat[name].Add(new CombineInstance { mesh = mesh, subMeshIndex = s, transform = toGroup * r.transform.localToWorldMatrix });
                }
            }
            var pieces = new CombineInstance[order.Count];
            for (int i = 0; i < order.Count; i++)
            {
                var piece = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                piece.CombineMeshes(byMat[order[i]].ToArray(), true, true);
                pieces[i] = new CombineInstance { mesh = piece, transform = Matrix4x4.identity };
            }
            var result = new Mesh { name = g.name + " merged", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            result.CombineMeshes(pieces, false, false);
            result.RecalculateBounds();
            foreach (var p in pieces) Kill(p.mesh);
            var cols = new Color[order.Count];
            for (int i = 0; i < cols.Length; i++) cols[i] = colors[order[i]];
            return new Merged { Mesh = result, Names = order.ToArray(), Colors = cols };
        }

        static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}

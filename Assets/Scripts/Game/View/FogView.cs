using UnityEngine;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// Fog of war for the local player: a dark sheet just above the ground, see-through where your units and
    /// buildings can see now, dimmed where you've been before, and near-black where you've never looked.
    /// Redrawn only when the simulation recalculates vision. (Enemy units and buildings hide themselves.)
    /// </summary>
    public class FogView : MonoBehaviour
    {
        public SimDriver driver;

        /// <summary>The debug panel can switch the overlay off (the rules still use vision).</summary>
        public static bool ShowFog = true;

        const float Height = 1.4f;
        const byte Unexplored = 255, Remembered = 120; // never seen: solid black

        Texture2D texture;
        Color32[] pixels;
        GameObject sheet;
        int drawnStamp = -1, drawnPlayer = -1;

        void Start()
        {
            driver.WorldChanged += Build;
            if (driver.World != null) Build(driver.World);
        }

        void OnDestroy()
        {
            if (driver != null) driver.WorldChanged -= Build;
        }

        void Build(SimWorld world)
        {
            if (sheet != null) Destroy(sheet);
            var map = world.Map;
            texture = new Texture2D(map.Width, map.Height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            pixels = new Color32[map.Width * map.Height];

            float w = map.WorldWidth.ToFloat(), h = map.WorldHeight.ToFloat();
            TerrainShape.Ensure(map);
            if (TerrainShape.IsFlat)
            {
                sheet = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Destroy(sheet.GetComponent<Collider>());
                sheet.transform.position = new Vector3(w / 2f, Height, h / 2f);
                sheet.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // face up; texture x = map x, texture y = map y
                sheet.transform.localScale = new Vector3(w, h, 1f);
            }
            else sheet = DrapedSheet(map); // over hills: the same sheet, following the ground
            sheet.name = "Fog of war";

            var shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            var mat = new Material(shader) { mainTexture = texture, color = Color.white };
            var r = sheet.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            drawnStamp = -1;
        }

        /// <summary>A fog sheet that follows the terrain, Height above it, at the same resolution as the terrain mesh.</summary>
        static GameObject DrapedSheet(MapGrid map)
        {
            float tile = MapGrid.TileSize.ToFloat();
            int cols = TerrainShape.Columns, rows = TerrainShape.Rows;
            var verts = new Vector3[cols * rows];
            var uvs = new Vector2[cols * rows];
            for (int vy = 0; vy < rows; vy++)
                for (int vx = 0; vx < cols; vx++)
                {
                    int i = vy * cols + vx;
                    verts[i] = new Vector3(vx * tile, TerrainShape.CornerHeight(vx, vy) + Height, vy * tile);
                    uvs[i] = new Vector2(vx / (float)(cols - 1), vy / (float)(rows - 1));
                }
            var tris = new int[(cols - 1) * (rows - 1) * 6];
            int t = 0;
            for (int vy = 0; vy < rows - 1; vy++)
                for (int vx = 0; vx < cols - 1; vx++)
                {
                    int a = vy * cols + vx, b = a + 1, c = a + cols, d = c + 1;
                    tris[t++] = a; tris[t++] = c; tris[t++] = b;
                    tris[t++] = b; tris[t++] = c; tris[t++] = d;
                }
            var mesh = new Mesh { name = "Fog", indexFormat = verts.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            var go = new GameObject("Fog of war");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>();
            return go;
        }

        int shapeDrawn = -1;

        void LateUpdate()
        {
            var world = driver.World;
            if (world == null || sheet == null) return;
            // A steep road changed the ground's shape: re-drape the sheet over it.
            TerrainShape.Ensure(world.Map);
            if (shapeDrawn < 0) shapeDrawn = TerrainShape.Version;
            if (TerrainShape.Version != shapeDrawn && !TerrainShape.IsFlat && sheet.GetComponent<MeshFilter>() != null)
            {
                shapeDrawn = TerrainShape.Version;
                var fresh = DrapedSheet(world.Map);
                var old = sheet.GetComponent<MeshFilter>().sharedMesh;
                sheet.GetComponent<MeshFilter>().sharedMesh = fresh.GetComponent<MeshFilter>().sharedMesh;
                Destroy(fresh);
                if (old != null) Destroy(old);
            }

            bool show = ShowFog && world.Setup.Scenario == Scenario.Sandbox;
            if (sheet.activeSelf != show) sheet.SetActive(show);
            if (!show) return;
            if (world.VisionStamp == drawnStamp && driver.LocalPlayer == drawnPlayer) return;
            drawnStamp = world.VisionStamp;
            drawnPlayer = driver.LocalPlayer;

            var map = world.Map;
            int p = driver.LocalPlayer;
            for (int y = 0; y < map.Height; y++)
            {
                for (int x = 0; x < map.Width; x++)
                {
                    byte a = world.IsVisible(p, x, y) ? (byte)0 : world.IsExplored(p, x, y) ? Remembered : Unexplored;
                    pixels[y * map.Width + x] = new Color32(14, 12, 10, a);
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false);
        }
    }
}

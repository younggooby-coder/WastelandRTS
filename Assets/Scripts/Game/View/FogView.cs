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
        const byte Unexplored = 225, Remembered = 120;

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

            sheet = GameObject.CreatePrimitive(PrimitiveType.Quad);
            sheet.name = "Fog of war";
            Destroy(sheet.GetComponent<Collider>());
            float w = map.WorldWidth.ToFloat(), h = map.WorldHeight.ToFloat();
            sheet.transform.position = new Vector3(w / 2f, Height, h / 2f);
            sheet.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // face up; texture x = map x, texture y = map y
            sheet.transform.localScale = new Vector3(w, h, 1f);

            var shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            var mat = new Material(shader) { mainTexture = texture, color = Color.white };
            var r = sheet.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            drawnStamp = -1;
        }

        void LateUpdate()
        {
            var world = driver.World;
            if (world == null || sheet == null) return;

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

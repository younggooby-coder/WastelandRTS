using UnityEngine;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// Builds the Phase 0 sandbox when you press Play: the simulation driver, the wasteland map,
    /// both players' units, the camera, selection and the debug panel. Nothing needs setting up by hand.
    /// </summary>
    public class GameBootstrap : MonoBehaviour
    {
        [Tooltip("Map seed. 0 = a different map every time you press Play.")]
        public int seed = 0;

        [Tooltip("Sandbox map size in tiles. 0 = use [map] sandbox_size from the data file.")]
        public int mapTiles = 0;

        SimDriver driver;
        RtsCamera rtsCamera;
        GameData data;

        public GameData Data => data;

        void Awake()
        {
            Application.targetFrameRate = 120;

            data = GameDataLoader.Load();
            if (data == null)
            {
                // Nothing can run without the numbers; the HUD shows what's wrong with the file.
                gameObject.AddComponent<DataErrorScreen>();
                enabled = false;
                return;
            }

            driver = gameObject.AddComponent<SimDriver>();
            var worldView = gameObject.AddComponent<WorldView>();
            worldView.driver = driver;

            var cam = SetupCamera();
            SetupAtmosphere(cam);

            var selection = gameObject.AddComponent<SelectionController>();
            selection.driver = driver;
            selection.worldView = worldView;
            selection.cam = cam;
            selection.rtsCamera = rtsCamera;

            var hud = gameObject.AddComponent<DebugHUD>();
            hud.driver = driver;
            hud.selection = selection;
            hud.bootstrap = this;

            gameObject.AddComponent<FogView>().driver = driver;
            gameObject.AddComponent<EffectsView>().driver = driver;

            var economyHud = gameObject.AddComponent<EconomyHUD>();
            economyHud.driver = driver;
            economyHud.selection = selection;
            economyHud.worldView = worldView;
            economyHud.cam = cam;

            driver.WorldChanged += OnWorldChanged;
            StartNewMatch(seed);
        }

        public void StartNewMatch(int matchSeed, Scenario scenario = Scenario.Sandbox)
        {
            if (matchSeed == 0) matchSeed = Random.Range(1, 1000000);
            int size = mapTiles > 0 ? Mathf.Clamp(mapTiles, 64, 256) : data.Map.SandboxSize;
            var setup = scenario == Scenario.CityCrossing ? MatchSetup.CityCrossing(matchSeed) : MatchSetup.Sandbox(matchSeed, size);
            driver.LocalPlayer = 0;
            driver.StartMatch(setup, data);
        }

        /// <summary>
        /// The Phase 1 gate, live: 200 units ordered from one corner to the other through the city.
        /// The debug panel reports the time, how many arrived and the lowest frame rate seen.
        /// </summary>
        public void StartCityCrossing()
        {
            StartNewMatch(0, Scenario.CityCrossing);
            driver.Issue(CityCrossingTest.CreateOrder(driver.World));
            rtsCamera.LookAt(new Vector3(driver.World.Map.WorldWidth.ToFloat() * 0.35f, 0f, driver.World.Map.WorldHeight.ToFloat() * 0.35f));
            rtsCamera.ZoomTo(rtsCamera.maxDistance * 0.8f);
        }

        void OnWorldChanged(SimWorld world)
        {
            var map = world.Map;
            rtsCamera.boundsMin = Vector2.zero;
            rtsCamera.boundsMax = new Vector2(map.WorldWidth.ToFloat(), map.WorldHeight.ToFloat());
            rtsCamera.home = Visuals.ToWorld(map.StartPositions[Mathf.Clamp(driver.LocalPlayer, 0, map.StartPositions.Count - 1)]);
            rtsCamera.LookAt(rtsCamera.home);
        }

        Camera SetupCamera()
        {
            var cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = go.AddComponent<Camera>();
            }
            cam.fieldOfView = 40f;
            cam.nearClipPlane = 0.5f;
            cam.farClipPlane = 600f;
            rtsCamera = cam.GetComponent<RtsCamera>();
            if (rtsCamera == null) rtsCamera = cam.gameObject.AddComponent<RtsCamera>();
            return cam;
        }

        /// <summary>Dusty, low-sun fallout light. Placeholder until there's real art direction.</summary>
        static void SetupAtmosphere(Camera cam)
        {
            var haze = new Color(0.63f, 0.56f, 0.45f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = haze;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = haze;
            RenderSettings.fogStartDistance = 90f;
            RenderSettings.fogEndDistance = 320f;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.45f, 0.42f, 0.38f);

            Light sun = null;
            foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.type == LightType.Directional) { sun = light; break; }
            if (sun == null)
            {
                sun = new GameObject("Sun").AddComponent<Light>();
                sun.type = LightType.Directional;
            }
            sun.color = new Color(1f, 0.86f, 0.68f);
            sun.intensity = 1.25f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(38f, -35f, 0f);
        }
    }

    /// <summary>Shown instead of the game when GameData.txt can't be read.</summary>
    public class DataErrorScreen : MonoBehaviour
    {
        void OnGUI()
        {
            var style = new GUIStyle(GUI.skin.label) { fontSize = 16, wordWrap = true };
            style.normal.textColor = new Color(1f, 0.55f, 0.45f);
            GUI.Label(new Rect(40f, 40f, Screen.width - 80f, 200f),
                "The game data file has a problem, so the match can't start:\n\n" + GameDataLoader.LastError +
                "\n\nFix it in Assets/Resources/Data/GameData.txt and press Play again.", style);
        }
    }
}

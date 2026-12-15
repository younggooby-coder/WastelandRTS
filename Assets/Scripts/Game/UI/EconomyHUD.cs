using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using Wasteland.Sim;

namespace Wasteland
{
    /// <summary>
    /// The player's view of their economy:
    ///  - Top bar: every resource from the data file (stored across all networks, plus income per minute),
    ///    power for the network around the depository, and workers (idle ones flagged; F jumps to one).
    ///  - Bottom panel: what's selected and what it can do. Workers list the buildings they can build and pipe,
    ///    with hotkeys and costs; a building shows its status, its network's stores and power, and its
    ///    training queue.
    ///  - Over each building: a construction or training progress bar.
    /// Every number shown comes from the simulation, and every cost from the data file.
    /// </summary>
    public class EconomyHUD : MonoBehaviour
    {
        public SimDriver driver;
        public SelectionController selection;
        public WorldView worldView;
        public Camera cam;

        static Rect topBar, bottomPanel;

        /// <summary>True if a screen point (Input System coordinates, y up) is over this HUD.</summary>
        public static bool ContainsScreenPoint(Vector2 p)
        {
            var gui = new Vector2(p.x, Screen.height - p.y);
            return topBar.Contains(gui) || bottomPanel.Contains(gui);
        }

        GUIStyle label, bold, small, button, center;

        // Income: delivered totals sampled once a second for the last minute.
        readonly Queue<int[]> history = new Queue<int[]>();
        float sampleTimer;
        int[] perMinute = new int[0];
        int idleCursor = -1;
        float lastIdleClick = -10f;

        void Update()
        {
            var world = driver.World;
            if (world == null) return;

            sampleTimer += Time.unscaledDeltaTime;
            if (sampleTimer >= 1f)
            {
                sampleTimer = 0f;
                var p = world.Players[driver.LocalPlayer];
                history.Enqueue((int[])p.Gathered.Clone());
                while (history.Count > 61) history.Dequeue();
                var oldest = history.Peek();
                float minutes = Mathf.Max(1f, history.Count - 1) / 60f;
                perMinute = new int[p.Gathered.Length];
                for (int r = 0; r < perMinute.Length; r++) perMinute[r] = Mathf.RoundToInt((p.Gathered[r] - oldest[r]) / minutes);
            }

            var k = Keyboard.current;
            if (k != null && k.fKey.wasPressedThisFrame) SelectNextIdleWorker(true);
        }

        /// <summary>Selects the next idle worker (cycling through them), and optionally jumps the camera to it.</summary>
        void SelectNextIdleWorker(bool look)
        {
            var idle = new List<SimUnit>();
            foreach (var u in driver.World.Units) if (u.Owner == driver.LocalPlayer && u.IsWorker && !u.HasOrders) idle.Add(u);
            if (idle.Count == 0) return;
            idleCursor = (idleCursor + 1) % idle.Count;
            selection.SelectOnlyAndLook(idle[idleCursor].Id, look);
        }

        /// <summary>Idle-worker button: click selects the next idle worker; double-click also jumps the camera to it.</summary>
        void IdleWorkerClicked()
        {
            bool doubleClick = Time.unscaledTime - lastIdleClick < 0.35f;
            lastIdleClick = Time.unscaledTime;
            if (doubleClick)
            {
                // Second click of a double-click: look at the worker the first click selected.
                foreach (int id in selection.Selected)
                    if (worldView.TryGetView(id, out var view)) { selection.SelectOnlyAndLook(id, true); return; }
            }
            SelectNextIdleWorker(false);
        }

        // ---------- Drawing ----------

        void OnGUI()
        {
            var world = driver.World;
            if (world == null) return;
            MakeStyles();

            DrawWorldBars(world);
            DrawHealthBars(world);
            DrawPowerWarnings(world);
            DrawTopBar(world);
            DrawBottomPanel(world);
            DrawMatchResult(world);
        }

        Texture2D bolt;

        /// <summary>
        /// A lightning bolt over each of your buildings that's short of power: amber when its network has some
        /// power but not enough (it works slower), flashing red when there's none (it has stopped).
        /// </summary>
        void DrawPowerWarnings(SimWorld world)
        {
            if (bolt == null) bolt = MakeBolt(24, 32);
            bool flashOn = Mathf.Repeat(Time.unscaledTime, 0.8f) < 0.5f;
            foreach (var view in worldView.BuildingViews)
            {
                var b = view.Building;
                if (b.Owner != driver.LocalPlayer || !b.IsComplete) continue;
                var status = view.CurrentStatus;
                if (status != BuildingView.Status.LowPower && status != BuildingView.Status.NoPower) continue;

                Vector3 s = cam.WorldToScreenPoint(view.transform.position + Vector3.up * 8f);
                if (s.z <= 0f) continue;
                bool none = status == BuildingView.Status.NoPower;
                if (none && !flashOn) continue;
                var r = new Rect(s.x - 12f, Screen.height - s.y - 16f, 24f, 32f);
                GUI.color = none ? new Color(1f, 0.3f, 0.25f) : new Color(1f, 0.78f, 0.2f);
                GUI.DrawTexture(r, bolt);
                GUI.color = Color.white;
            }
        }

        /// <summary>A lightning bolt drawn into a small texture (white with a dark outline; tinted when drawn).</summary>
        static Texture2D MakeBolt(int w, int h)
        {
            var poly = new[]
            {
                new Vector2(0.62f, 0.98f), new Vector2(0.18f, 0.44f), new Vector2(0.47f, 0.44f), new Vector2(0.34f, 0.02f),
                new Vector2(0.84f, 0.58f), new Vector2(0.55f, 0.58f), new Vector2(0.74f, 0.98f)
            };
            bool Inside(float x, float y)
            {
                bool inside = false;
                for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
                {
                    if ((poly[i].y > y) != (poly[j].y > y) &&
                        x < (poly[j].x - poly[i].x) * (y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                        inside = !inside;
                }
                return inside;
            }

            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float fx = (x + 0.5f) / w, fy = (y + 0.5f) / h;
                    if (Inside(fx, fy)) { pixels[y * w + x] = new Color32(255, 255, 255, 255); continue; }
                    // Outline: any neighbour inside.
                    bool edge = false;
                    for (int dy = -1; dy <= 1 && !edge; dy++)
                        for (int dx = -1; dx <= 1 && !edge; dx++)
                            edge = Inside((x + dx + 0.5f) / w, (y + dy + 0.5f) / h);
                    pixels[y * w + x] = edge ? new Color32(20, 16, 10, 255) : new Color32(0, 0, 0, 0);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false);
            return tex;
        }

        /// <summary>Health over damaged or selected units and buildings the local player can see.</summary>
        void DrawHealthBars(SimWorld world)
        {
            int me = driver.LocalPlayer;
            bool fog = world.Setup.Scenario == Scenario.Sandbox;
            var selectedSet = new HashSet<int>(selection.Selected);
            foreach (var view in worldView.Views)
            {
                var u = view.Unit;
                bool selectedUnit = selectedSet.Contains(u.Id);
                if (u.Hp >= u.Type.Hp && !selectedUnit) continue;
                if (fog && u.Owner != me && !world.IsVisible(me, u.Position)) continue;
                HealthBar(view.transform.position + Vector3.up * 2.4f, (u.Hp / u.Type.Hp).ToFloat(), 34f, u.Owner == me);
            }
            var selectedBuildings = new HashSet<int>(selection.SelectedBuildings);
            foreach (var view in worldView.BuildingViews)
            {
                var b = view.Building;
                if (!b.IsComplete || (b.Hp >= b.Type.Hp && !selectedBuildings.Contains(b.Id))) continue;
                if (fog && b.Owner != me && !world.IsVisible(me, b.Center)) continue;
                HealthBar(view.transform.position + Vector3.up * 6.5f, (b.Hp / b.Type.Hp).ToFloat(), 70f, b.Owner == me);
            }
        }

        void HealthBar(Vector3 worldPos, float fraction, float width, bool mine)
        {
            Vector3 s = cam.WorldToScreenPoint(worldPos);
            if (s.z <= 0f) return;
            var r = new Rect(s.x - width / 2f, Screen.height - s.y, width, 6f);
            GUI.color = new Color(0f, 0f, 0f, 0.75f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            fraction = Mathf.Clamp01(fraction);
            GUI.color = mine ? Color.Lerp(new Color(0.95f, 0.3f, 0.2f), new Color(0.4f, 0.9f, 0.35f), fraction) : new Color(0.95f, 0.35f, 0.25f);
            GUI.DrawTexture(new Rect(r.x + 1f, r.y + 1f, (r.width - 2f) * fraction, r.height - 2f), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        void DrawMatchResult(SimWorld world)
        {
            if (world.Winner < 0) return;
            bool won = world.Winner == driver.LocalPlayer;
            var r = new Rect((Screen.width - 420f) / 2f, Screen.height * 0.3f, 420f, 120f);
            Box(r);
            var big = new GUIStyle(bold) { fontSize = 36, alignment = TextAnchor.MiddleCenter };
            big.normal.textColor = won ? new Color(0.55f, 0.95f, 0.5f) : new Color(1f, 0.4f, 0.3f);
            GUI.Label(new Rect(r.x, r.y + 10f, r.width, 50f), won ? "VICTORY" : "DEFEAT", big);
            GUI.Label(new Rect(r.x, r.y + 60f, r.width, 24f),
                      won ? "The enemy's last depository is destroyed." : "Your last depository was destroyed.", center);
            GUI.Label(new Rect(r.x, r.y + 84f, r.width, 24f), "Start a new match from the debug panel (F1).", center);
        }

        void DrawTopBar(SimWorld world)
        {
            var data = world.Data;
            int player = driver.LocalPlayer;
            float width = 330f + data.Resources.Count * 170f;
            topBar = new Rect((Screen.width - width) / 2f, 6f, width, 34f);
            Box(topBar);

            float x = topBar.x + 12f;
            foreach (var r in data.Resources)
            {
                var color = new Color(r.R, r.G, r.B);
                Swatch(new Rect(x, topBar.y + 11f, 12f, 12f), color);
                int rate = r.Index < perMinute.Length ? perMinute[r.Index] : 0;
                GUI.Label(new Rect(x + 18f, topBar.y + 6f, 150f, 24f),
                          r.Name + " " + world.TotalStock(player, r.Index) + "  <size=11>(+" + rate + "/min)</size>", bold);
                x += 170f;
            }

            // Power of the network around the first depository (the home base).
            var home = HomeNetwork(world);
            string power = home == null ? "no network" : home.Supply + " / " + home.Demand;
            Color pc = home == null || home.PowerRatio == Fix.Zero ? new Color(1f, 0.35f, 0.3f)
                     : home.PowerRatio < Fix.One ? new Color(1f, 0.75f, 0.3f) : new Color(0.6f, 0.95f, 0.55f);
            var pstyle = new GUIStyle(bold);
            pstyle.normal.textColor = pc;
            GUI.Label(new Rect(x, topBar.y + 6f, 110f, 24f), "Power " + power, pstyle);
            x += 110f;

            int workers = 0, idle = 0;
            foreach (var u in world.Units)
            {
                if (u.Owner != player || !u.IsWorker) continue;
                workers++;
                if (!u.HasOrders) idle++;
            }
            var wstyle = new GUIStyle(bold);
            wstyle.normal.textColor = label.normal.textColor;
            GUI.Label(new Rect(x, topBar.y + 6f, 90f, 24f), "Workers " + workers, wstyle);
            if (idle > 0)
            {
                // Idle-worker button: click to select one, double-click (or F) to also jump to it.
                var ibtn = new GUIStyle(button) { fontStyle = FontStyle.Bold, fontSize = 12 };
                ibtn.normal.textColor = new Color(1f, 0.8f, 0.35f);
                if (GUI.Button(new Rect(x + 90f, topBar.y + 5f, 110f, 24f), new GUIContent(idle + " idle (F)", "Click: select an idle worker. Double-click: jump to it."), ibtn))
                    IdleWorkerClicked();
            }
        }

        PowerNetwork HomeNetwork(SimWorld world)
        {
            foreach (var b in world.Buildings)
                if (b.Owner == driver.LocalPlayer && b.IsComplete && b.Store != null) return world.NetworkOf(b);
            return null;
        }

        void DrawBottomPanel(SimWorld world)
        {
            bottomPanel = new Rect((Screen.width - 620f) / 2f, Screen.height - 168f, 620f, 160f);
            Box(bottomPanel);
            var area = new Rect(bottomPanel.x + 12f, bottomPanel.y + 8f, bottomPanel.width - 24f, bottomPanel.height - 16f);
            GUILayout.BeginArea(area);

            if (selection.SelectedCount > 0) UnitsPanel(world);
            else if (selection.SelectedBuildingCount > 0) BuildingPanel(world);
            else if (selection.SelectedNode != 0) NodePanel(world);
            else
            {
                GUILayout.Label("Nothing selected", bold);
                GUILayout.Label("Click or drag to select units, click a building to select it.\n" +
                                "Workers gather scrap from wrecks and build: windmills (power), refineries (gas, on deposits), " +
                                "garages (vehicles). Pipes join buildings into a network that shares power and the resources " +
                                "stored in its depositories.", small);
            }
            GUILayout.EndArea();
        }

        void UnitsPanel(SimWorld world)
        {
            var counts = new SortedDictionary<string, int>();
            int carrying = 0;
            foreach (int id in selection.Selected)
            {
                if (!world.TryGetUnit(id, out var u)) continue;
                counts.TryGetValue(u.Type.Name, out int n);
                counts[u.Type.Name] = n + 1;
                if (u.Cargo > 0) carrying++;
            }
            var sb = new StringBuilder();
            foreach (var kv in counts) sb.Append(kv.Value).Append(' ').Append(kv.Key).Append("   ");
            GUILayout.Label(sb.ToString(), bold);

            var workers = selection.Workers();
            if (workers.Count > 0) CargoSummary(world, workers);
            if (workers.Count > 0)
            {
                GUILayout.Label("Right-click a wreck to gather, your depository to unload" + (carrying > 0 ? " (" + carrying + " carrying a load)" : "") +
                                ", or your unfinished building or pipe to help build. New buildings come with the shortest pipe to your network (Alt: none).", small);
                GUILayout.BeginHorizontal();
                foreach (var b in world.Data.Buildings)
                {
                    if (!b.Buildable) continue;
                    bool afford = world.CanPayForConstruction(driver.LocalPlayer, b.Cost);
                    GUI.enabled = afford;
                    string key = b.Hotkey.Length > 0 ? "[" + b.Hotkey + "] " : "";
                    if (GUILayout.Button(key + b.Name + "\n" + CostText(world.Data, b.Cost) + "\n" + PowerText(b), button, GUILayout.Height(52f))) selection.BeginPlacement(b);
                }
                GUI.enabled = true;
                if (GUILayout.Button("[P] Pipe\n" + CostText(world.Data, world.Data.Pipes.CostPerTile) + " /tile\ncarries power", button, GUILayout.Height(52f))) selection.BeginPipe();
                GUILayout.EndHorizontal();
            }

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("[A] Attack-move", button)) selection.BeginAttackMove();
            if (GUILayout.Button("[S] Stop", button)) selection.StopSelected();
            GUILayout.EndHorizontal();
        }

        /// <summary>What the selected workers are carrying: one worker gets a bar, a group gets totals.</summary>
        void CargoSummary(SimWorld world, List<int> workers)
        {
            if (workers.Count == 1 && world.TryGetUnit(workers[0], out var w))
            {
                var r = w.CargoType ?? FirstHarvested(w);
                int capacity = Capacity(w, r);
                GUILayout.BeginHorizontal();
                GUILayout.Label(w.Cargo > 0 ? "Carrying " + w.Cargo + " / " + capacity + " " + r.Key : "Carrying nothing", label, GUILayout.Width(190f));
                var bar = GUILayoutUtility.GetRect(200f, 12f, GUILayout.Width(200f));
                bar.y += 5f;
                Swatch(bar, new Color(0f, 0f, 0f, 0.6f));
                if (r != null && capacity > 0)
                    Swatch(new Rect(bar.x + 1f, bar.y + 1f, (bar.width - 2f) * Mathf.Clamp01(w.Cargo / (float)capacity), bar.height - 2f), new Color(r.R, r.G, r.B));
                GUILayout.EndHorizontal();
                return;
            }

            var totals = new int[world.Data.Resources.Count];
            int loaded = 0, full = 0;
            foreach (int id in workers)
            {
                if (!world.TryGetUnit(id, out var u) || u.Cargo <= 0 || u.CargoType == null) continue;
                totals[u.CargoType.Index] += u.Cargo;
                loaded++;
                if (u.Cargo >= Capacity(u, u.CargoType)) full++;
            }
            if (loaded == 0) { GUILayout.Label("Carrying nothing", label); return; }
            var sb = new StringBuilder("Carrying ");
            bool first = true;
            foreach (var r in world.Data.Resources)
            {
                if (totals[r.Index] == 0) continue;
                if (!first) sb.Append(", ");
                sb.Append(totals[r.Index]).Append(' ').Append(r.Key);
                first = false;
            }
            sb.Append("  (").Append(loaded).Append(" of ").Append(workers.Count).Append(" loaded");
            if (full > 0) sb.Append(", ").Append(full).Append(" full");
            sb.Append(")");
            GUILayout.Label(sb.ToString(), label);
        }

        /// <summary>A full load of this resource for this worker (the carry of the source it comes from).</summary>
        public static int Capacity(SimUnit worker, ResourceType resource)
        {
            int best = 0;
            foreach (var src in worker.Type.Harvests)
                if (resource == null || src.Resource == resource) best = Mathf.Max(best, src.Carry);
            return best;
        }

        static ResourceType FirstHarvested(SimUnit worker) =>
            worker.Type.Harvests.Count > 0 ? worker.Type.Harvests[0].Resource : null;

        void BuildingPanel(SimWorld world)
        {
            SimBuilding b = null;
            int count = 0;
            foreach (int id in selection.SelectedBuildings)
                if (world.TryGetBuilding(id, out var found)) { if (b == null) b = found; count++; }
            if (b == null) return;

            GUILayout.Label(b.Type.Name + (count > 1 ? "  (x" + count + ")" : "") + "     <size=12>" + PowerText(b.Type) + "</size>", bold);
            GUILayout.Label(StatusText(world, b), small);

            var net = world.NetworkOf(b);
            if (net != null && b.IsComplete)
            {
                var sb = new StringBuilder("Network: ");
                if (net.Depositories.Count == 0) sb.Append("no depository - nothing stored, nothing can be bought here. ");
                else
                    foreach (var r in world.Data.Resources) sb.Append(r.Name).Append(' ').Append(net.Stock(r.Index)).Append("   ");
                sb.Append("Power ").Append(net.Supply).Append(" / ").Append(net.Demand);
                sb.Append("   (").Append(net.Buildings.Count).Append(net.Buildings.Count == 1 ? " building)" : " buildings)");
                GUILayout.Label(sb.ToString(), small);
            }

            if (!b.IsComplete || b.Type.Trains.Count == 0) return;

            GUILayout.BeginHorizontal();
            for (int i = 0; i < b.Type.Trains.Count && i < 5; i++)
            {
                var t = b.Type.Trains[i];
                GUI.enabled = net != null && net.CanAfford(t.Cost) && b.Queue.Count < SimWorld.MaxQueue;
                string key = "[" + "QWERT"[i] + "] ";
                if (GUILayout.Button(key + t.Name + "\n" + CostText(world.Data, t.Cost) + "  " + t.TrainTime.ToFloat().ToString("0") + "s",
                                     button, GUILayout.Height(40f)))
                    selection.TrainSlot(i);
            }
            GUI.enabled = b.Queue.Count > 0;
            if (GUILayout.Button("[Backspace]\ncancel last", button, GUILayout.Height(40f))) selection.CancelLastTraining();
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            if (b.Queue.Count > 0)
            {
                var sb = new StringBuilder("Queue: ");
                for (int i = 0; i < b.Queue.Count; i++)
                {
                    sb.Append(b.Queue[i].Name);
                    if (i == 0) sb.Append(" (").Append(Mathf.RoundToInt(100f * (b.TrainProgress / b.Queue[0].TrainTime).ToFloat())).Append("%)");
                    if (i < b.Queue.Count - 1) sb.Append(", ");
                }
                GUILayout.Label(sb.ToString(), small);
            }
            GUILayout.Label(b.HasRally ? (b.RallyNodeId != 0 ? "Rally: new workers gather from the marked wreck." : "Rally point set.") +
                            " Right-click to change." : "Right-click to set a rally point (on a wreck: new workers gather there).", small);
        }

        /// <summary>A wreck or gas deposit: what it holds, how much is left, and who's working it.</summary>
        void NodePanel(SimWorld world)
        {
            if (!world.TryGetNode(selection.SelectedNode, out var node)) return;
            var r = node.Resource;
            GUILayout.Label(node.Type.Name, bold);

            if (node.Endless)
            {
                GUILayout.Label(r.Name + ": never runs out. A strategic point.", label);
                string who = "No refinery on it yet: build one here with workers to tap it.";
                if (node.OccupiedBy != 0 && world.TryGetBuilding(node.OccupiedBy, out var ex))
                {
                    bool mine = ex.Owner == driver.LocalPlayer;
                    who = (mine ? "Your " : "Enemy ") + ex.Type.Name.ToLowerInvariant() + " is on it" +
                          (ex.IsComplete ? ", producing " + (ex.Type.ProductionRate.ToFloat() * 60f).ToString("0") + " " + r.Name.ToLowerInvariant() + " per minute at full power."
                                         : " (under construction).");
                }
                GUILayout.Label(who, small);
                return;
            }

            float left = node.Max > 0 ? node.Amount / (float)node.Max : 0f;
            GUILayout.Label(r.Name + " left: " + node.Amount + " / " + node.Max, label);
            var bar = GUILayoutUtility.GetRect(300f, 12f, GUILayout.Width(300f));
            Swatch(bar, new Color(0f, 0f, 0f, 0.6f));
            Swatch(new Rect(bar.x + 1f, bar.y + 1f, (bar.width - 2f) * left, bar.height - 2f), new Color(r.R, r.G, r.B));

            int workers = 0;
            foreach (var u in world.Units)
                if (u.CurrentOrder != null && u.CurrentOrder.Type == OrderType.Gather && u.CurrentOrder.TargetId == node.Id) workers++;
            int trips = node.Type.Carry > 0 ? (node.Amount + node.Type.Carry - 1) / node.Type.Carry : 0;
            GUILayout.Label((workers == 0 ? "Nobody is gathering here." : workers + (workers == 1 ? " worker is" : " workers are") + " gathering here.") +
                            " About " + trips + (trips == 1 ? " trip" : " trips") + " left (" + node.Type.Carry + " per load). Select workers and right-click it to gather.", small);
        }

        string StatusText(SimWorld world, SimBuilding b)
        {
            if (!b.IsComplete)
                return "Under construction: " + Mathf.RoundToInt(100f * b.BuildFraction.ToFloat()) + "%. Right-click it with workers to help.";
            if (!worldView.TryGetBuildingView(b.Id, out var view)) return "";
            int pct = Mathf.RoundToInt(100f * world.PowerFraction(b).ToFloat());
            switch (view.CurrentStatus)
            {
                case BuildingView.Status.NoDepository:
                    return "Not piped to a depository: it can't " + (b.Type.Produces != null ? "deliver its " + b.Type.Produces.Name.ToLowerInvariant() : "pay for anything") + ". Lay pipe to your network.";
                case BuildingView.Status.NoPower:
                    return b.Type.DropOff.Count > 0 ? "No power: workers unload slowly here. Build or pipe in a windmill."
                                                    : "No power: stopped. Build or pipe in a windmill.";
                case BuildingView.Status.LowPower:
                    return "Low power: working at " + pct + "% speed. Add a windmill to this network.";
                default:
                    if (b.Type.Produces != null)
                        return "Working: " + (b.Type.ProductionRate.ToFloat() * 60f).ToString("0") + " " + b.Type.Produces.Name.ToLowerInvariant() + " per minute into the network.";
                    if (b.Type.PowerSupply > 0) return "Supplying " + b.Type.PowerSupply + " power to its network.";
                    return "Working at full power.";
            }
        }

        /// <summary>Progress bars over buildings being constructed or training, and loads over selected workers.</summary>
        void DrawWorldBars(SimWorld world)
        {
            foreach (int id in selection.Selected)
            {
                if (!world.TryGetUnit(id, out var u) || !u.IsWorker || u.Cargo <= 0 || u.CargoType == null) continue;
                if (!worldView.TryGetView(id, out var uv)) continue;
                Vector3 p = cam.WorldToScreenPoint(uv.transform.position + Vector3.up * 2.2f);
                if (p.z <= 0f) continue;
                var r = u.CargoType;
                var tag = new Rect(p.x - 22f, Screen.height - p.y - 9f, 44f, 16f);
                GUI.color = new Color(0f, 0f, 0f, 0.65f);
                GUI.DrawTexture(tag, Texture2D.whiteTexture);
                GUI.color = Color.white;
                var tagStyle = new GUIStyle(center) { fontSize = 11, fontStyle = FontStyle.Bold };
                tagStyle.normal.textColor = new Color(r.R, r.G, r.B);
                GUI.Label(tag, u.Cargo + "/" + Capacity(u, r), tagStyle);
            }

            foreach (var view in worldView.BuildingViews)
            {
                var b = view.Building;
                float fraction;
                Color color;
                if (!b.IsComplete) { fraction = b.BuildFraction.ToFloat(); color = new Color(0.95f, 0.75f, 0.3f); }
                else if (b.Queue.Count > 0) { fraction = (b.TrainProgress / b.Queue[0].TrainTime).ToFloat(); color = new Color(0.45f, 0.85f, 0.95f); }
                else continue;

                Vector3 s = cam.WorldToScreenPoint(view.transform.position + Vector3.up * 5.5f);
                if (s.z <= 0f) continue;
                var r = new Rect(s.x - 30f, Screen.height - s.y, 60f, 7f);
                GUI.color = new Color(0f, 0f, 0f, 0.7f);
                GUI.DrawTexture(r, Texture2D.whiteTexture);
                GUI.color = color;
                GUI.DrawTexture(new Rect(r.x + 1f, r.y + 1f, (r.width - 2f) * Mathf.Clamp01(fraction), r.height - 2f), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
        }

        // ---------- Helpers ----------

        /// <summary>"Makes 10 power" / "Uses 4 power" / "No power needed" for a building type.</summary>
        public static string PowerText(BuildingArchetype b)
        {
            if (b.PowerSupply > 0 && b.PowerDemand > 0) return "Makes " + b.PowerSupply + ", uses " + b.PowerDemand + " power";
            if (b.PowerSupply > 0) return "Makes " + b.PowerSupply + " power";
            if (b.PowerDemand > 0) return "Uses " + b.PowerDemand + " power";
            return "No power needed";
        }

        /// <summary>"90 scrap, 25 gas" from a cost (resource names from the data file).</summary>
        public static string CostText(GameData data, ResourceCost cost)
        {
            var sb = new StringBuilder();
            foreach (var r in data.Resources)
            {
                if (cost[r.Index] == 0) continue;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(cost[r.Index]).Append(' ').Append(r.Key);
            }
            return sb.Length == 0 ? "free" : sb.ToString();
        }

        void Box(Rect r)
        {
            GUI.color = new Color(0f, 0f, 0f, 0.72f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        static void Swatch(Rect r, Color c)
        {
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        void MakeStyles()
        {
            if (label != null) return;
            label = new GUIStyle(GUI.skin.label) { fontSize = 13, richText = true };
            label.normal.textColor = new Color(0.9f, 0.88f, 0.82f);
            bold = new GUIStyle(label) { fontStyle = FontStyle.Bold };
            small = new GUIStyle(label) { fontSize = 11, wordWrap = true };
            small.normal.textColor = new Color(0.8f, 0.78f, 0.72f);
            button = new GUIStyle(GUI.skin.button) { fontSize = 11, wordWrap = true };
            center = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter };
        }
    }
}

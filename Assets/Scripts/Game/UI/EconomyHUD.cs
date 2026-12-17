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

        static Rect topBar, bottomPanel, buildPanel;

        /// <summary>True if a screen point (Input System coordinates, y up) is over this HUD.</summary>
        public static bool ContainsScreenPoint(Vector2 p)
        {
            var gui = new Vector2(p.x, Screen.height - p.y);
            return topBar.Contains(gui) || bottomPanel.Contains(gui) || buildPanel.Contains(gui);
        }

        GUIStyle label, bold, small, button, center;
        GUIStyle tileStyle, tileName, tileCost, unitNameStyle, hotkeyStyle, orderButton, tooltipStyle, sectionStyle;

        // Income: delivered totals sampled once a second for the last minute.
        readonly Queue<int[]> history = new Queue<int[]>();
        float sampleTimer;
        int[] perMinute = new int[0];
        int idleCursor = -1;
        float lastIdleClick = -10f;

        void Start()
        {
            // The minimap console's rail: the idle-worker button (anything else can add its own the same way).
            MinimapHUD.AddButton(new MinimapHUD.HudButton
            {
                Id = "idle", Label = "IDLE", Hotkey = "F", Order = 10,
                Tooltip = "<b>Idle workers</b>\nClick: select the next idle scavenger. Double-click: jump to it.",
                OnClick = IdleWorkerClicked,
                IsEnabled = () => IdleCount() > 0,
                Alert = () => IdleCount() > 0,   // blinks yellow while anyone is idle
                Badge = () => { int n = IdleCount(); return n > 0 ? n.ToString() : null; },
            });
        }

        int IdleCount()
        {
            var world = driver != null ? driver.World : null;
            if (world == null) return 0;
            int n = 0;
            foreach (var u in world.Units) if (u.Owner == driver.LocalPlayer && u.IsWorker && !u.HasOrders) n++;
            return n;
        }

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
            // F: attack when combat units are selected (SelectionController), otherwise the next idle worker.
            if (k != null && !ChatHUD.IsTyping && k.fKey.wasPressedThisFrame && !selection.HasArmedSelected) SelectNextIdleWorker(true);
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
            HudKit.Begin();
            MakeStyles();

            DrawWorldBars(world);
            DrawHealthBars(world);
            DrawPowerWarnings(world);
            DrawTopBar(world);
            DrawBottomPanel(world);
            DrawEliminations(world);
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
            // Holding Alt shows every bar you can see, friend and enemy, even at full health.
            bool showAll = Keyboard.current != null && Keyboard.current.altKey.isPressed;
            var selectedSet = new HashSet<int>(selection.Selected);
            foreach (var view in worldView.Views)
            {
                var u = view.Unit;
                bool selectedUnit = selectedSet.Contains(u.Id) || u.Id == selection.InspectedEnemy; // clicked enemies show theirs too
                if (u.Hp >= u.Type.Hp && !selectedUnit && !showAll) continue;
                if (fog && u.Owner != me && !world.IsVisible(me, u.Position)) continue;
                HealthBar(view.PickPoint + Vector3.up * 2.4f, (u.Hp / u.Type.Hp).ToFloat(), 34f, world.AreAllies(u.Owner, me));
            }
            var selectedBuildings = new HashSet<int>(selection.SelectedBuildings);
            foreach (var view in worldView.BuildingViews)
            {
                var b = view.Building;
                bool picked = selectedBuildings.Contains(b.Id) || b.Id == selection.InspectedEnemy;
                // Blueprints are never at full health, so: an enemy's always shows (it's a target), yours when picked or with Alt.
                if (b.IsComplete ? (b.Hp >= b.Type.Hp && !picked && !showAll)
                                 : (world.AreAllies(b.Owner, me) && !picked && !showAll)) continue;
                if (fog && b.Owner != me && !world.IsVisible(me, b.Center)) continue;
                HealthBar(view.transform.position + Vector3.up * 6.5f, (b.Hp / b.Type.Hp).ToFloat(), 70f, world.AreAllies(b.Owner, me));
            }
            if (showAll && Event.current.type == EventType.Repaint) LineHealthBars(world, me, fog);
        }

        static readonly Color LineBarColor = new Color(1f, 0.85f, 0.2f);

        /// <summary>
        /// Holding Alt: a small yellow bar over every finished pipe and wall tile on screen that you've explored
        /// (pipes and walls are neutral, so it doesn't matter whose they are).
        /// </summary>
        void LineHealthBars(SimWorld world, int me, bool fog)
        {
            var map = world.Map;
            float tile = MapGrid.TileSize.ToFloat();
            float pipeMax = world.Data.Combat.PipeHp, wallMax = world.Data.Walls.Hp;
            if (pipeMax <= 0f && wallMax <= 0f) return;
            // Only the tiles the camera can see: the ground under the four screen corners, plus a margin.
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            var ground = new Plane(Vector3.up, Vector3.zero);
            foreach (var corner in new[] { new Vector3(0f, 0f), new Vector3(Screen.width, 0f), new Vector3(0f, Screen.height), new Vector3(Screen.width, Screen.height) })
            {
                var ray = cam.ScreenPointToRay(corner);
                Vector3 p = ground.Raycast(ray, out float d) && d < 3000f ? ray.GetPoint(d) : ray.GetPoint(600f);
                minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x); minZ = Mathf.Min(minZ, p.z); maxZ = Mathf.Max(maxZ, p.z);
            }
            int x0 = Mathf.Max(0, Mathf.FloorToInt(minX / tile) - 2), x1 = Mathf.Min(map.Width - 1, Mathf.CeilToInt(maxX / tile) + 2);
            int y0 = Mathf.Max(0, Mathf.FloorToInt(minZ / tile) - 2), y1 = Mathf.Min(map.Height - 1, Mathf.CeilToInt(maxZ / tile) + 4);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float hp, max;
                    if (world.WallDoneAt(x, y)) { hp = world.WallHpAt(x, y).ToFloat(); max = wallMax; }
                    else if (world.PipeDoneAt(x, y) && world.BuildingIdAt(x, y) == 0) { hp = world.PipeHpAt(x, y).ToFloat(); max = pipeMax; }
                    else continue;
                    if (max <= 0f || (fog && !world.IsExplored(me, x, y))) continue;
                    float cx = (x + 0.5f) * tile, cz = (y + 0.5f) * tile;
                    bool wall = world.WallDoneAt(x, y);
                    HealthBar(new Vector3(cx, TerrainShape.HeightAt(cx, cz) + (wall ? 2.4f : 0.7f), cz), hp / max, 18f, true, LineBarColor);
                }
        }

        void HealthBar(Vector3 worldPos, float fraction, float width, bool mine, Color? fill = null)
        {
            Vector3 s = cam.WorldToScreenPoint(worldPos);
            if (s.z <= 0f || s.x < -width || s.x > Screen.width + width || s.y < -10f || s.y > Screen.height + 10f) return;
            var r = new Rect(s.x - width / 2f, Screen.height - s.y, width, fill.HasValue ? 5f : 6f);
            GUI.color = new Color(0f, 0f, 0f, 0.75f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            fraction = Mathf.Clamp01(fraction);
            GUI.color = fill ?? (mine ? Color.Lerp(new Color(0.95f, 0.3f, 0.2f), new Color(0.4f, 0.9f, 0.35f), fraction) : new Color(0.95f, 0.35f, 0.25f));
            GUI.DrawTexture(new Rect(r.x + 1f, r.y + 1f, (r.width - 2f) * fraction, r.height - 2f), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        // ---------- Eliminations ----------

        SimWorld eliminationWorld;
        bool[] knownOut;
        readonly List<KeyValuePair<string, float>> eliminationBanners = new List<KeyValuePair<string, float>>();
        const float EliminationBannerSeconds = 5f;

        /// <summary>
        /// When a player is knocked out (their last building destroyed) or resigns: a banner across the top for a few
        /// seconds, in their colour, and a low horn. Your own elimination says so plainly.
        /// </summary>
        void DrawEliminations(SimWorld world)
        {
            if (world != eliminationWorld || knownOut == null || knownOut.Length != world.PlayerCount)
            {
                eliminationWorld = world;
                knownOut = (bool[])world.Defeated.Clone(); // whoever was already out when we started watching
                eliminationBanners.Clear();
            }
            if (Event.current.type == EventType.Layout)
            {
                bool any = false;
                for (int p = 0; p < world.PlayerCount; p++)
                {
                    if (knownOut[p] || !world.Defeated[p]) continue;
                    knownOut[p] = true;
                    any = true;
                    string who = "<color=#" + ColorUtility.ToHtmlStringRGB(Visuals.PlayerColor(p)) + ">" + PlayerNames.Of(p) + "</color>";
                    string text = p == driver.LocalPlayer
                        ? (world.Resigned[p] ? "You resigned." : "<color=#ff8a70>You have been eliminated.</color>")
                        : who + (world.Resigned[p] ? " resigned." : " has been eliminated!");
                    eliminationBanners.Add(new KeyValuePair<string, float>(text, Time.unscaledTime));
                }
                if (any) GameAudio.PlayEliminated();
                eliminationBanners.RemoveAll(e => Time.unscaledTime - e.Value > EliminationBannerSeconds);
            }
            var style = new GUIStyle(center) { fontSize = 22, fontStyle = FontStyle.Bold, richText = true };
            float y = Screen.height * 0.24f;
            foreach (var e in eliminationBanners)
            {
                float age = Time.unscaledTime - e.Value;
                float alpha = age < 0.25f ? age / 0.25f : age > EliminationBannerSeconds - 1f ? EliminationBannerSeconds - age : 1f;
                var r = new Rect(0f, y, Screen.width, 34f);
                GUI.color = new Color(0f, 0f, 0f, 0.55f * alpha);
                var size = style.CalcSize(new GUIContent(e.Key));
                GUI.DrawTexture(new Rect((Screen.width - size.x) / 2f - 18f, y - 2f, size.x + 36f, 36f), Texture2D.whiteTexture);
                GUI.color = new Color(1f, 1f, 1f, alpha);
                GUI.Label(r, e.Key, style);
                GUI.color = Color.white;
                y += 40f;
            }
        }

        void DrawMatchResult(SimWorld world)
        {
            int me = driver.LocalPlayer;
            if (world.Winner < 0 && me >= 0 && me < world.PlayerCount && world.Defeated[me])
            {
                // Knocked out while teammates fight on: say so, and keep watching.
                GUI.Label(new Rect(0f, Screen.height * 0.18f, Screen.width, 30f),
                          world.Resigned[me] ? "<color=#ff9a80><b>You resigned</b></color> - watching. Esc for the menu."
                                             : "<color=#ff9a80><b>You've been eliminated</b></color> - your team fights on.", center);
                return;
            }
            if (world.Winner < 0) return;
            bool won = world.HasWon(driver.LocalPlayer);
            var r = new Rect((Screen.width - 420f) / 2f, Screen.height * 0.3f, 420f, 150f);
            Box(r);
            var big = new GUIStyle(bold) { fontSize = 36, alignment = TextAnchor.MiddleCenter };
            big.normal.textColor = won ? new Color(0.55f, 0.95f, 0.5f) : new Color(1f, 0.4f, 0.3f);
            GUI.Label(new Rect(r.x, r.y + 10f, r.width, 50f), won ? "VICTORY" : "DEFEAT", big);
            GUI.Label(new Rect(r.x, r.y + 60f, r.width, 24f),
                      won ? "Every enemy building is destroyed." : "Your side has no buildings left.", center);
            bool online = driver.Net != null || OnlineService.Instance?.State == OnlineService.Phase.Playing;
            if (GUI.Button(new Rect(r.x + 110f, r.y + 96f, 200f, 36f), online ? "Back to lobby" : "Main menu", button)) GameBootstrap.BackToMenu();
        }

        void DrawTopBar(SimWorld world)
        {
            var data = world.Data;
            int player = driver.LocalPlayer;
            int sections = data.Resources.Count + 2;              // each resource, power, workers: all the same width
            float secW = U(236), pad = U(8), h = U(56);
            float width = pad * 2f + sections * secW;
            topBar = new Rect(Mathf.Round((Screen.width - width) / 2f), U(8), width, h);
            HudKit.Panel(topBar);
            float x = topBar.x + pad, cy = topBar.y + U(4), segH = h - U(8);
            var subSt = HudKit.Style(11.5f, true, HudKit.TextDim);

            // Resources: an icon badge in the resource's colour, the amount, and income (plus what's left after the queue).
            foreach (var r in data.Resources)
            {
                var seg = new Rect(x, cy, secW, segH);
                int rate = r.Index < perMinute.Length ? perMinute[r.Index] : 0;
                int stock = world.TotalStock(player, r.Index);
                int queued = world.QueuedCost(player, r.Index);
                string sub = "<color=" + HudKit.Hex(rate > 0 ? HudKit.Good : HudKit.TextFaint) + ">+" + rate + " / min</color>";
                if (queued > 0) sub += "  <color=" + HudKit.Hex(stock - queued < 0 ? HudKit.Bad : HudKit.TextDim) + ">\u2192 " + (stock - queued) + "</color>";
                float tx = SectionHead(seg, ResourceIcons.Get(r), new Color(r.R, r.G, r.B), false, stock.ToString(), HudKit.Text, r.Name.ToUpperInvariant(),
                                       subSt.CalcSize(new GUIContent(sub)).x, 0f);
                GUI.Label(new Rect(tx, seg.y + U(28), U(200), U(18)), sub, subSt);
                GUI.Label(seg, new GUIContent("", "<b>" + r.Name + "</b>: " + stock + " stored across your networks.\nIncome over the last minute: " + rate + " per minute." +
                                              (queued > 0 ? "\nAfter the arrow: what's left once everything queued has started (" + queued + " " + r.Key + " still to pay)." : "")));
                x += secW;
                Divider(x, cy, segH);
            }

            // Power of the network around the first depository (the home base): numbers and a load meter. While a
            // building is being placed, the meter previews the load once it's finished.
            {
                var seg = new Rect(x, cy, secW, segH);
                var home = HomeNetwork(world);
                int demand = home != null ? home.Demand : 0, supply = home != null ? home.Supply : 0;
                Color pc = PowerColor(demand, supply, home != null);
                var placing = selection.CurrentMode == SelectionController.Mode.PlaceBuilding ? selection.Placing : null;
                bool preview = placing != null && home != null && (placing.PowerDemand > 0 || placing.PowerSupply > 0);
                int pDemand = demand + (preview ? placing.PowerDemand : 0), pSupply = supply + (preview ? placing.PowerSupply : 0);
                Color ppc = PowerColor(pDemand, pSupply, true);
                if (bolt == null) bolt = MakeBolt(24, 32);
                string val = home == null ? "-" : demand + " / " + supply;
                string label = preview ? "\u2192 " + pDemand + " / " + pSupply : "POWER";
                float barW = U(130);
                float tx = SectionHead(seg, bolt, pc, false, val, pc, label, barW, 0f, preview ? ppc : (Color?)null);
                var bar = new Rect(tx, seg.y + U(33), barW, U(8));
                float load = supply <= 0 ? (demand > 0 ? 1f : 0f) : Mathf.Clamp01(demand / (float)supply);
                float pLoad = pSupply <= 0 ? (pDemand > 0 ? 1f : 0f) : Mathf.Clamp01(pDemand / (float)pSupply);
                int rad = Mathf.Max(2, Mathf.RoundToInt(bar.height / 2f / HudKit.S));
                if (!preview) HudKit.Bar(bar, load, pc);
                else
                {
                    // Solid: now. Faded: the change the building will make (up for a user, down for a windmill).
                    bool blink = Mathf.Repeat(Time.unscaledTime, 0.8f) < 0.5f;
                    var ghost = new Color(ppc.r, ppc.g, ppc.b, blink ? 0.65f : 0.4f);
                    if (pLoad >= load)
                    {
                        HudKit.Bar(bar, pLoad, ghost);
                        if (load > 0f) HudKit.Round(new Rect(bar.x, bar.y, Mathf.Max(bar.height, bar.width * load), bar.height), pc, null, rad);
                    }
                    else
                    {
                        HudKit.Bar(bar, load, new Color(pc.r, pc.g, pc.b, 0.35f));
                        if (pLoad > 0f) HudKit.Round(new Rect(bar.x, bar.y, Mathf.Max(bar.height, bar.width * pLoad), bar.height), ppc, null, rad);
                    }
                    HudKit.Fill(new Rect(bar.x + bar.width * pLoad - 1f, bar.y - U(3), Mathf.Max(1f, U(2)), bar.height + U(6)), ppc);
                }
                string tip = home == null ? "<b>Power</b>\nNo network yet." :
                             "<b>Power</b>: your base network uses " + demand + " of the " + supply + " its windmills make." +
                             (demand > supply ? "\n<color=" + HudKit.Hex(HudKit.Warn) + ">Short of power: everything on it runs slower. Build a windmill.</color>" : "") +
                             (preview ? "\nWith the " + placing.Name + " you're placing: " + pDemand + " / " + pSupply + "." : "");
                GUI.Label(seg, new GUIContent("", tip));
                x += secW;
                Divider(x, cy, segH);
            }

            // Workers: how many, and an idle button that calls for attention.
            {
                var seg = new Rect(x, cy, secW, segH);
                int workers = 0, idle = 0;
                UnitArchetype workerType = null;
                foreach (var u in world.Units)
                {
                    if (u.Owner != player || !u.IsWorker) continue;
                    workers++;
                    workerType = workerType ?? u.Type;
                    if (!u.HasOrders) idle++;
                }
                if (workerType == null) foreach (var t in data.Units) if (t.IsWorker) { workerType = t; break; }
                string sub = idle == 0 ? "<color=" + HudKit.Hex(HudKit.Good) + ">all busy</color>" : "<color=" + HudKit.Hex(HudKit.Warn) + ">" + idle + " idle</color>";
                float btnW = idle > 0 ? U(62) : 0f;
                float tx = SectionHead(seg, workerType != null ? UnitPortraits.Get(workerType, player) : null, HudKit.Accent, true, workers.ToString(), HudKit.Text,
                                       "WORKERS", subSt.CalcSize(new GUIContent(sub)).x, btnW);
                GUI.Label(new Rect(tx, seg.y + U(28), U(120), U(18)), sub, subSt);
                if (idle > 0)
                {
                    // Idle-worker button (blinks): click to select one, double-click (or F) to also jump to it.
                    var ib = new Rect(lastSectionEnd + U(10), seg.y + (segH - U(30)) / 2f, btnW, U(30));
                    bool on = Mathf.Repeat(Time.unscaledTime, 1f) < 0.5f;
                    if (on) HudKit.Round(new Rect(ib.x - U(2), ib.y - U(2), ib.width + U(4), ib.height + U(4)), new Color(1f, 0.82f, 0.2f, 0.35f), null, 10);
                    HudKit.Round(ib, Hover(ib) ? new Color(0.36f, 0.27f, 0.08f, 0.97f) : new Color(0.26f, 0.19f, 0.06f, 0.96f), on ? new Color(1f, 0.85f, 0.25f) : HudKit.AccentDim, 8);
                    GUI.Label(ib, "IDLE  <size=" + HudKit.F(10) + "><color=" + HudKit.Hex(HudKit.AccentDim) + ">F</color></size>", HudKit.Style(12.5f, true, HudKit.Accent, TextAnchor.MiddleCenter));
                    if (Hit(ib, "Click: select an idle worker. Double-click: jump to it.")) IdleWorkerClicked();
                }
            }
            HudKit.Tooltip(topBar, true);
        }

        float lastSectionEnd;

        /// <summary>
        /// One top-bar section's head, centred in its slot: a round badge, then the value (big) with a small label after
        /// it on the first line. subWidth is how wide the second line will be (text or meter), extraWidth anything drawn
        /// after the text (the idle button). Returns where the text column starts; lastSectionEnd is where it ends.
        /// </summary>
        float SectionHead(Rect seg, Texture icon, Color tint, bool photo, string value, Color valueColor, string label,
                          float subWidth, float extraWidth, Color? labelColor = null)
        {
            var vs = HudKit.Style(21, true, valueColor);
            var ls = HudKit.Style(10.5f, true, labelColor ?? HudKit.TextFaint);
            float vw = vs.CalcSize(new GUIContent(value)).x, lw = ls.CalcSize(new GUIContent(label)).x;
            float badge = U(38), gap = U(10);
            float textW = Mathf.Max(vw + U(7) + lw, subWidth);
            float total = badge + gap + textW + (extraWidth > 0f ? U(10) + extraWidth : 0f);
            float x0 = Mathf.Round(seg.x + (seg.width - total) / 2f);
            IconBadge(new Rect(x0, seg.y + (seg.height - badge) / 2f, badge, badge), icon, tint, photo);
            float tx = x0 + badge + gap;
            GUI.Label(new Rect(tx, seg.y + U(2), vw + 2f, U(26)), value, vs);
            GUI.Label(new Rect(tx + vw + U(7), seg.y + U(8), lw + 2f, U(18)), label, ls);
            lastSectionEnd = tx + textW;
            return tx;
        }

        static Color PowerColor(int demand, int supply, bool hasNetwork) =>
            !hasNetwork || (supply <= 0 && demand > 0) ? HudKit.Bad : demand > supply ? HudKit.Warn : HudKit.Good;

        /// <summary>A round badge with a picture: the resource, power or worker icon in the top bar.</summary>
        static void IconBadge(Rect r, Texture tex, Color tint, bool photo = false)
        {
            HudKit.Round(r, new Color(tint.r * 0.22f, tint.g * 0.22f, tint.b * 0.22f, 0.95f), new Color(tint.r, tint.g, tint.b, 0.7f), Mathf.RoundToInt(r.height / 2f / HudKit.S));
            if (tex == null) return;
            float inset = photo ? U(3) : U(7);
            GUI.DrawTexture(new Rect(r.x + inset, r.y + inset, r.width - 2f * inset, r.height - 2f * inset), tex, photo ? ScaleMode.ScaleAndCrop : ScaleMode.ScaleToFit);
        }

        static void Divider(float x, float y, float h) =>
            HudKit.Fill(new Rect(x, y + U(8), 1f, h - U(16)), new Color(HudKit.PanelEdge.r, HudKit.PanelEdge.g, HudKit.PanelEdge.b, 0.7f));

        PowerNetwork HomeNetwork(SimWorld world)
        {
            foreach (var b in world.Buildings)
                if (b.Owner == driver.LocalPlayer && b.IsComplete && b.Store != null) return world.NetworkOf(b);
            return null;
        }

        void DrawBottomPanel(SimWorld world)
        {
            bool any = selection.SelectedCount > 0 || selection.SelectedBuildingCount > 0 || selection.SelectedNode != 0 ||
                       selection.InspectedEnemy != 0 || selection.SelectedPipe >= 0;
            buildPanel = Rect.zero;   // only drawn for scavengers (see WorkerTray)
            if (Event.current.type == EventType.Repaint && selection.Workers().Count == 0) lastWorkerSelection = 0;
            if (!any) { bottomPanel = Rect.zero; return; } // nothing selected: no panel at all
            if (selection.SelectedCount == 0 && selection.SelectedBuildingCount == 0 && selection.SelectedNode == 0 &&
                selection.InspectedEnemy == 0) { PipePanel(world); return; }

            if (selection.SelectedCount > 0 && selection.Workers().Count > 0) { WorkerTray(world); return; }
            if (selection.SelectedCount > 0) { ArmyPanel(world); return; }

            if (selection.SelectedBuildingCount > 0 && FirstSelectedBuilding(world, out var trainer, out int trainers) &&
                trainer.IsComplete && trainer.Type.Trains.Count > 0) { FactoryPanel(world, trainer, trainers); return; }

            // Wide enough for its contents, but never under the minimap.
            float maxWidth = Screen.width - 2f * MinimapHUD.ReservedWidth - U(20);
            float width = Mathf.Clamp(U(900), U(560), Mathf.Max(U(560), maxWidth));
            float height = U(190);
            PlaceBottom(width, height);
            var area = new Rect(bottomPanel.x + U(18), bottomPanel.y + U(14), bottomPanel.width - U(36), bottomPanel.height - U(24));
            GUILayout.BeginArea(area);
            if (selection.SelectedBuildingCount > 0) BuildingPanel(world);
            else if (selection.SelectedNode != 0) NodePanel(world);
            else EnemyPanel(world);
            GUILayout.EndArea();
        }


        // ---------- Factories: build tiles and the queue as pictures ----------

        bool FirstSelectedBuilding(SimWorld world, out SimBuilding first, out int count)
        {
            first = null;
            count = 0;
            foreach (int id in selection.SelectedBuildings)
                if (world.TryGetBuilding(id, out var b)) { if (first == null) first = b; count++; }
            return first != null;
        }

        // Sizes are 1080p pixels scaled to the screen (see HudKit).
        static float U(float v) => HudKit.U(v);
        static float TileGap => U(6);
        static float TrayPad => U(14);
        static float ArmyTile => U(52);

        void FactoryPanel(SimWorld world, SimBuilding b, int count)
        {
            int me = driver.LocalPlayer;
            var net = world.NetworkOf(b);
            bool hasHq = net != null && net.Depositories.Count > 0;
            bool cheat = world.Players[me].CheatFree;
            System.Func<int, int> stock = i => cheat ? int.MaxValue : net != null ? net.Stock(i) : 0;
            int trains = Mathf.Min(b.Type.Trains.Count, 5);
            int researches = b.Owner == me ? b.Type.Researches.Count : 0; // research sits beside the units (Steep roads at the HQ)
            int cards = Mathf.Max(2, trains + researches);
            float pad = TrayPad, card = U(92), gap = U(10), costH = U(18), headerH = U(48), sectionH = U(18), footH = U(24);
            float qSmall = U(44), qGap = U(6);
            float buildW = cards * card + (cards - 1) * gap;
            float slotsW = (SimWorld.MaxQueue - 1) * (qSmall + qGap) - qGap;
            float queueW = card + U(14) + Mathf.Max(U(230), slotsW);
            float width = Mathf.Max(pad * 2f + buildW + U(30) + queueW, U(760));
            float height = pad + headerH + U(14) + sectionH + U(6) + card + U(6) + costH + U(12) + footH + U(10);
            var panel = PlaceBottom(width, height);
            float x0 = panel.x + pad, y = panel.y + pad, inner = width - 2f * pad;

            // Header: the building's picture, name, health; power and network state on the right.
            BuildingHeader(world, b, count, net, hasHq, new Rect(x0, y, inner, headerH));
            y += headerH + U(7);
            HudKit.Fill(new Rect(x0, y, inner, 1f), new Color(HudKit.PanelEdge.r, HudKit.PanelEdge.g, HudKit.PanelEdge.b, 0.6f));
            y += U(7);

            // Produce: one card per unit, its cost underneath (red where the network is short).
            float qx = x0 + buildW + U(30);
            HudKit.Section(new Rect(x0, y, buildW, sectionH), "Produce", hasHq ? null : "needs a Command HQ on this network");
            HudKit.Section(new Rect(qx, y, panel.xMax - pad - qx, sectionH), "Queue", b.Queue.Count + " / " + SimWorld.MaxQueue);
            y += sectionH + U(6);
            for (int i = 0; i < trains; i++)
            {
                var t = b.Type.Trains[i];
                var r = new Rect(x0 + i * (card + gap), y, card, card);
                bool unlocked = t.Requires == null || world.HasFinished(me, t.Requires);
                bool can = hasHq && unlocked && b.Queue.Count < SimWorld.MaxQueue;
                string tip = "<b>" + t.Name + "</b>   " + CostText(world.Data, t.Cost) + "   " + t.TrainTime.ToFloat().ToString("0") + " s\n" +
                             (unlocked ? "" : "<color=#ff9a80>Needs a " + t.Requires.Name + " first (built on a sulfur site).</color>\n") +
                             (t.HealRate > Fix.Zero ? "Mends the most damaged friendly unit within " + Mathf.RoundToInt(t.HealRange.ToFloat() / 2f) +
                                                      " tiles, " + Mathf.RoundToInt(t.HealRate.ToFloat()) + " hp/s - even while moving.\n" : "") +
                             "Health " + Mathf.RoundToInt(t.Hp.ToFloat()) + (t.HasWeapon ? "  ·  " + t.WeaponType + " weapon" : "  ·  unarmed") +
                             (t.Flying ? "  ·  flying" : "") + "\nPaid for when it starts, so you can queue more than you can afford.";
                int queued = 0;
                foreach (var q in b.Queue) if (q == t) queued++;
                PictureCard(r, UnitPortraits.Get(t, me), HudKit.KeyLetter(ControlScheme.TrainKeys[i]), t.Name, can, false, null, false,
                            unlocked ? null : "Needs\n" + t.Requires.Name);
                if (queued > 0) HudKit.Chip(r.xMax - U(5), r.y + U(5), U(18), "x" + queued, HudKit.Info, true);
                if (Hit(r, tip) && can) selection.TrainSlot(i);
                HudKit.CostRow(r.x, r.yMax + U(6), costH, world.Data, t.Cost, stock, true, card);
            }
            for (int i = 0; i < researches; i++)
                ResearchTile(world, b, b.Type.Researches[i], new Rect(x0 + (trains + i) * (card + gap), y, card, card), net);

            // Queue: the unit in production large, with progress and time left; the next slots small (click to cancel).
            var head = new Rect(qx, y, card, card);
            float ix = head.xMax + U(14), iw = panel.xMax - pad - ix;
            if (b.Queue.Count == 0)
            {
                HudKit.Round(head, HudKit.Sunken, new Color(0.25f, 0.23f, 0.2f), 6);
                GUI.Label(head, "IDLE", HudKit.Style(12, true, HudKit.TextFaint, TextAnchor.MiddleCenter));
                GUI.Label(new Rect(ix, y + U(2), iw, U(40)), "Nothing in production.\nClick a unit, or press its key.", HudKit.Style(12.5f, false, HudKit.TextDim, TextAnchor.UpperLeft, true));
            }
            else
            {
                var h = b.Queue[0];
                PictureCard(head, UnitPortraits.Get(h, me), "", h.Name, true, true);
                if (Hit(head, "<b>" + h.Name + "</b>\nClick to cancel" + (b.HeadPaid ? " (refunded)." : "."))) selection.CancelTraining(b.Id, 0);
                // Name on the left, progress on the right of the same line, the bar under them (the small queue slots sit below).
                GUI.Label(new Rect(ix, y, iw, U(22)), h.Name, HudKit.Style(15, true, HudKit.Text));
                var bar = new Rect(ix, y + U(26), iw, U(10));
                if (b.HeadPaid)
                {
                    float f = Mathf.Clamp01((b.TrainProgress / h.TrainTime).ToFloat());
                    HudKit.Bar(bar, f, HudKit.Info);
                    float left = Mathf.Max(0f, (h.TrainTime - b.TrainProgress).ToFloat());
                    bool slow = net != null && net.PowerRatio < Fix.One;
                    GUI.Label(new Rect(ix, y + U(2), iw, U(20)),
                              (slow ? "<color=" + HudKit.Hex(HudKit.Warn) + ">low power</color>   " : "") + Mathf.RoundToInt(f * 100f) + "%  ·  " + Mathf.CeilToInt(left) + " s left",
                              HudKit.Style(12.5f, true, HudKit.TextDim, TextAnchor.MiddleRight));
                }
                else
                {
                    HudKit.Bar(bar, 0f, HudKit.Info);
                    GUI.Label(new Rect(ix, y + U(2), iw, U(20)), "Waiting for " + Shortfall(world, net, h.Cost), HudKit.Style(12.5f, true, HudKit.Warn, TextAnchor.MiddleRight));
                }
            }
            for (int i = 1; i < SimWorld.MaxQueue; i++)
            {
                var r = new Rect(ix + (i - 1) * (qSmall + qGap), y + card - qSmall, qSmall, qSmall);
                if (i < b.Queue.Count)
                {
                    var q = b.Queue[i];
                    HudKit.Card(r, Hover(r), false);
                    var tex = UnitPortraits.Get(q, me);
                    if (tex != null) GUI.DrawTexture(new Rect(r.x + U(2), r.y + U(2), r.width - U(4), r.height - U(4)), tex, ScaleMode.ScaleAndCrop);
                    if (Hit(r, "<b>" + q.Name + "</b>\nClick to cancel.")) selection.CancelTraining(b.Id, i);
                }
                else
                {
                    HudKit.Round(r, HudKit.Sunken, new Color(0.2f, 0.19f, 0.16f), 5);
                    GUI.Label(r, (i + 1).ToString(), HudKit.Style(11, true, HudKit.TextFaint, TextAnchor.MiddleCenter));
                }
            }
            y += card + U(6) + costH + U(12);

            // Footer: anything wrong first, otherwise the rally hint; JOIN GROUP on the right.
            string foot = !hasHq ? "<color=" + HudKit.Hex(HudKit.Bad) + ">Not on a network with a Command HQ: nothing can be bought here.</color>"
                        : b.HasRally ? (b.RallyNodeId != 0 ? "Rally: new workers gather from the marked wreck." : "Rally point set.") + " Right-click to move it."
                        : "Right-click the ground to set a rally point.";
            float groupW = b.Owner == me ? AutoGroupRow(b, panel.xMax - pad, y) : 0f;
            GUI.Label(new Rect(x0, y, inner - groupW - U(10), footH), foot, HudKit.Style(12, false, HudKit.TextDim));
            DrawTooltip();
        }

        /// <summary>A building panel's header: picture, name (and count), health bar and numbers; power and HQ chips on the right.</summary>
        void BuildingHeader(SimWorld world, SimBuilding b, int count, PowerNetwork net, bool hasHq, Rect r)
        {
            var icon = new Rect(r.x, r.y, r.height, r.height);
            HudKit.Round(icon, HudKit.Sunken, HudKit.PanelEdge, 6);
            var bt = UnitPortraits.Get(b.Type, b.Owner, world);
            if (bt != null) GUI.DrawTexture(new Rect(icon.x + U(2), icon.y + U(2), icon.width - U(4), icon.height - U(4)), bt, ScaleMode.ScaleAndCrop);
            float tx = icon.xMax + U(12);
            var titleSt = HudKit.Style(19, true, HudKit.Text);
            float titleW = titleSt.CalcSize(new GUIContent(b.Type.Name)).x;
            GUI.Label(new Rect(tx, r.y - U(2), titleW + 4f, U(26)), b.Type.Name, titleSt);
            if (count > 1) HudKit.Chip(tx + titleW + U(8), r.y + U(2), U(18), "x" + count, HudKit.TextDim);
            float hp = Mathf.Clamp01(b.Hp.ToFloat() / Mathf.Max(0.001f, b.Type.Hp.ToFloat()));
            var hb = new Rect(tx, r.y + U(30), U(200), U(10));
            HudKit.Bar(hb, hp, HudKit.HealthColor(hp));
            GUI.Label(new Rect(hb.xMax + U(8), hb.y - U(4), U(140), U(18)),
                      Mathf.CeilToInt(b.Hp.ToFloat()) + " / " + Mathf.RoundToInt(b.Type.Hp.ToFloat()) + "  <color=" + HudKit.Hex(HudKit.TextFaint) + ">armor " + b.Type.Armor.ToFloat().ToString("0.#") + "</color>",
                      HudKit.Style(12, false, HudKit.TextDim));
            float cx = r.xMax;
            bool usesPower = b.Type.PowerDemand > 0 || b.Type.PowerSupply > 0;
            Color pc = net == null || net.PowerRatio == Fix.Zero ? HudKit.Bad : net.PowerRatio < Fix.One ? HudKit.Warn : HudKit.Good;
            string chip = usesPower ? PowerText(b.Type) + (net != null ? "   ·   network " + net.Demand + " / " + net.Supply : "") : "No power needed";
            cx -= HudKit.Chip(cx, r.y + U(2), U(22), chip, usesPower ? pc : HudKit.TextDim, true) + U(6);
            if (!hasHq && b.IsComplete) HudKit.Chip(cx, r.y + U(2), U(22), "No Command HQ", HudKit.Bad, true);
        }

        /// <summary>
        /// "JOIN GROUP  - 1 2 ... 9" along the right of the footer: new units from this building go straight into
        /// that control group (Alt+number does the same). Returns the width used.
        /// </summary>
        float AutoGroupRow(SimBuilding b, float right, float y)
        {
            float cell = U(22), gap = U(3);
            int current = selection.AutoGroupOf(b.Id);
            float x = right - 10f * (cell + gap) + gap;
            var labelSt = HudKit.Style(10.5f, true, HudKit.AccentDim, TextAnchor.MiddleRight);
            GUI.Label(new Rect(x - U(96), y, U(90), cell), "JOIN GROUP", labelSt);
            for (int n = 0; n <= 9; n++)
            {
                var r = new Rect(x + n * (cell + gap), y, cell, cell);
                bool on = current == n;
                bool hover = Hover(r);
                HudKit.Round(r, on ? HudKit.Accent : hover ? HudKit.RaisedHover : HudKit.Raised, on ? HudKit.Accent : new Color(0.27f, 0.25f, 0.21f), 4);
                GUI.Label(r, n == 0 ? "-" : n.ToString(), HudKit.Style(12, true, on ? new Color(0.1f, 0.08f, 0.04f) : HudKit.Text, TextAnchor.MiddleCenter));
                string tip = n == 0 ? "<b>Don't auto-join</b>\nNew units from here aren't put in a control group."
                                    : "<b>Join group " + n + "</b>\nEvery unit this building makes goes straight into control group " + n +
                                      " (press " + n + " to select them).\nShortcut: Alt+" + n + " with the building selected.";
                if (Hit(r, tip)) selection.SetAutoGroup(n);
            }
            return right - (x - U(100));
        }

        /// <summary>
        /// A research as a build tile: click to start it (paid now); while it runs the tile fills up and a click cancels
        /// it (refunded); once done it shows a tick. The tooltip says what it does and what it costs.
        /// </summary>
        void ResearchTile(SimWorld world, SimBuilding b, ResearchType r, Rect rect, PowerNetwork net)
        {
            int me = driver.LocalPlayer;
            bool done = world.HasResearched(me, r);
            bool here = b.Researching == r;
            var elsewhere = world.ResearchingAt(me, r);
            bool afford = net != null && (world.Players[me].CheatFree || net.CanAfford(r.Cost));
            bool can = !done && (here || (elsewhere == null && b.Researching == null && afford));
            string tip = "<b>Research: " + r.Name + "</b>   " + CostText(world.Data, r.Cost) + "   " + r.Time.ToFloat().ToString("0") + " s\n" + r.Description +
                         (done ? "\n<color=#8fe08a>Researched.</color>"
                          : here ? "\nClick to cancel (refunded)."
                          : elsewhere != null ? "\n<color=#ffb84d>Already being researched at another building.</color>"
                          : !afford ? "\n<color=#ffb84d>Not enough resources on this network.</color>" : "\nPaid when it starts.");
            bool hover = Hover(rect);
            HudKit.Card(rect, hover && can, here, can || done);
            var inner = new Rect(rect.x + U(3), rect.y + U(3), rect.width - U(6), rect.height - U(6));
            // A simple picture: a road climbing a slope.
            GUI.color = new Color(1f, 1f, 1f, can || done ? 1f : 0.45f);
            var slope = new Rect(inner.x + U(8), inner.y + inner.height * 0.28f, inner.width - U(16), inner.height * 0.45f);
            for (int k = 0; k < 6; k++)
                HudKit.Fill(new Rect(slope.x + k * slope.width / 6f, slope.yMax - (k + 1) * slope.height / 6f, slope.width / 6f + 1f, (k + 1) * slope.height / 6f), new Color(0.42f, 0.34f, 0.24f));
            for (int k = 0; k < 6; k++)
                HudKit.Fill(new Rect(slope.x + k * slope.width / 6f, slope.yMax - (k + 1) * slope.height / 6f - U(3), slope.width / 6f + 1f, U(3)), new Color(0.75f, 0.62f, 0.4f));
            GUI.color = Color.white;
            if (done) HudKit.Chip(inner.x + U(2), inner.y + U(2), U(18), "DONE", HudKit.Good);
            else HudKit.Chip(inner.x + U(2), inner.y + U(2), U(18), "RESEARCH", HudKit.Info);
            if (here)
            {
                float f = Mathf.Clamp01((b.ResearchProgress / r.Time).ToFloat());
                HudKit.Bar(new Rect(inner.x + U(4), inner.yMax - U(30), inner.width - U(8), U(7)), f, HudKit.Info);
            }
            HudKit.Caption(rect, r.Name, U(20));
            if (!done) HudKit.CostRow(rect.x, rect.yMax + U(6), U(18), world.Data, r.Cost, i => world.Players[me].CheatFree ? int.MaxValue : net != null ? net.Stock(i) : 0, true, rect.width);
            if (Hit(rect, tip) && can) driver.Issue(SimCommand.Research(me, b.Id, here ? null : r));
        }

        // ---------- Shared pieces of the panels ----------

        static bool Hover(Rect r) => r.Contains(Event.current.mousePosition);

        /// <summary>An invisible click area carrying a tooltip; plays the click sound when clicked.</summary>
        static bool Hit(Rect r, string tip)
        {
            bool clicked = GUI.Button(r, new GUIContent("", tip), GUIStyle.none);
            if (clicked) GameAudio.PlayUi(UiSound.Click);
            return clicked;
        }

        /// <summary>Lays out and draws the bottom panel: centred, but kept clear of the minimap console.</summary>
        Rect PlaceBottom(float width, float height)
        {
            float x = (Screen.width - width) / 2f;
            x = Mathf.Min(x, Screen.width - MinimapHUD.ReservedWidth - width - U(6));
            x = Mathf.Max(buildPanel.width > 0f ? buildPanel.xMax + U(8) : U(8), x);   // and clear of the build menu
            bottomPanel = new Rect(Mathf.Round(x), Screen.height - height - U(10), width, height);
            HudKit.Panel(bottomPanel);
            return bottomPanel;
        }

        /// <summary>
        /// A picture card: the picture, a hotkey cap top-left, an optional site badge top-right, the name in a strip
        /// along the bottom. Dimmed when it can't be used; lockText explains why over the picture.
        /// </summary>
        void PictureCard(Rect r, Texture tex, string hotkey, string name, bool available, bool selected,
                         Texture badge = null, bool wantsBadge = false, string lockText = null)
        {
            HudKit.Card(r, Hover(r) && available, selected, available);
            var inner = new Rect(r.x + U(3), r.y + U(3), r.width - U(6), r.height - U(6));
            GUI.color = new Color(1f, 1f, 1f, available ? 1f : 0.35f);
            if (tex != null) GUI.DrawTexture(inner, tex, ScaleMode.ScaleAndCrop);
            GUI.color = Color.white;
            if (lockText != null)
            {
                HudKit.Fill(inner, new Color(0f, 0f, 0f, 0.4f));
                GUI.Label(new Rect(inner.x + U(4), inner.y + inner.height * 0.22f, inner.width - U(8), inner.height * 0.5f), lockText,
                          HudKit.Style(10.5f, true, HudKit.Warn, TextAnchor.MiddleCenter, true));
            }
            if (!string.IsNullOrEmpty(hotkey)) HudKit.KeyCap(new Rect(r.x + U(5), r.y + U(5), 0f, U(19)), hotkey);
            if (wantsBadge)
            {
                // Top-right corner: a picture of the site this building has to stand on (gas, sulfur, radioactive).
                float bs = U(26);
                var br = new Rect(r.xMax - bs - U(5), r.y + U(5), bs, bs);
                HudKit.Round(new Rect(br.x - 1f, br.y - 1f, bs + 2f, bs + 2f), new Color(0.03f, 0.03f, 0.03f, 0.95f), HudKit.AccentDim, 4);
                if (badge != null) GUI.DrawTexture(br, badge, ScaleMode.ScaleAndCrop);
            }
            HudKit.Caption(r, name, U(21));
        }

        /// <summary>A command button: key cap on the left, label beside it.</summary>
        bool OrderButton(Rect r, string key, string label, string tip, bool active = false)
        {
            bool hover = Hover(r);
            HudKit.Round(r, active ? new Color(0.28f, 0.21f, 0.09f, 0.97f) : hover ? HudKit.RaisedHover : HudKit.Raised,
                         active ? HudKit.Accent : hover ? new Color(0.85f, 0.68f, 0.35f) : new Color(0.27f, 0.25f, 0.21f), 6);
            HudKit.KeyCap(new Rect(r.x + U(8), r.y + (r.height - U(20)) / 2f, 0f, U(20)), key);
            GUI.Label(new Rect(r.x + U(38), r.y, r.width - U(42), r.height), label, HudKit.Style(13, true, HudKit.Text));
            return Hit(r, tip);
        }

        /// <summary>A unit type as a small picture button (kept for older callers).</summary>
        bool TypeTile(Rect r, UnitArchetype type, string hotkey, string tip, bool enabled)
        {
            PictureCard(r, UnitPortraits.Get(type, driver.LocalPlayer), hotkey, type.Name, enabled, false);
            return Hit(r, tip) && enabled;
        }

        // ---------- Pipe ----------

        /// <summary>One pipe, road or wall tile: its health, or that it's still being laid, and what it does.</summary>
        void PipePanel(SimWorld world)
        {
            int w = world.Map.Width, tx = selection.SelectedPipe % w, ty = selection.SelectedPipe / w;
            var kind = selection.SelectedTileKind;
            bool done = kind == LineKind.Road ? world.RoadDoneAt(tx, ty) : kind == LineKind.Wall ? world.WallDoneAt(tx, ty) : world.PipeDoneAt(tx, ty);
            float width = U(460), height = U(104);
            PlaceBottom(width, height);
            GUILayout.BeginArea(new Rect(bottomPanel.x + TrayPad + U(4), bottomPanel.y + TrayPad, width - 2f * TrayPad - U(8), height - 2f * TrayPad));
            string name = kind == LineKind.Road ? "Road" : kind == LineKind.Wall ? "Wall" : "Pipe";
            GUILayout.Label(name + (done ? "   <color=#a8a8a0>neutral</color>" : ""), bold);
            if (done)
            {
                if (kind == LineKind.Road) HealthLine(world.RoadHpAt(tx, ty), Fix.FromInt(world.Data.Roads.Hp), "");
                else if (kind == LineKind.Wall) HealthLine(world.WallHpAt(tx, ty), Fix.FromInt(world.Data.Walls.Hp), "   armor " + world.Data.Walls.Armor.ToFloat().ToString("0"));
                else HealthLine(world.PipeHpAt(tx, ty), Fix.FromInt(world.Data.Combat.PipeHp), "");
            }
            else GUILayout.Label("<color=#e0b060>Being laid</color> - a scavenger is working on it.", label);
            GUILayout.Label(kind == LineKind.Road ? "Ground units move faster on it. Anyone can use it; attack it with F to tear it up."
                          : kind == LineKind.Wall ? "Blocks ground units. Belongs to nobody; attack it with F to knock it down."
                          : "Joins the buildings of whoever it touches into one network. Anyone can use it; attack it with F to cut it.", small);
            GUILayout.EndArea();
        }

        // ---------- Unit portraits ----------

        /// <summary>The selected units, grouped by type (as the old "2 Gun Truck" text was), then by id.</summary>
        List<SimUnit> SelectedUnits(SimWorld world)
        {
            var list = new List<SimUnit>();
            foreach (int id in selection.Selected) if (world.TryGetUnit(id, out var u)) list.Add(u);
            list.Sort((a, b) => { int c = string.CompareOrdinal(a.Type.Name, b.Type.Name); return c != 0 ? c : a.Id.CompareTo(b.Id); });
            return list;
        }

        /// <summary>Rows of small unit pictures; the last tile becomes "+N" when they don't all fit.</summary>
        void PortraitStrip(Rect area, List<SimUnit> units, float tile, int maxRows)
        {
            float g = U(4);
            int perRow = Mathf.Max(1, Mathf.FloorToInt((area.width + g) / (tile + g)));
            int slots = perRow * maxRows;
            for (int i = 0; i < units.Count && i < slots; i++)
            {
                var r = new Rect(area.x + (i % perRow) * (tile + g), area.y + (i / perRow) * (tile + g), tile, tile);
                if (i == slots - 1 && units.Count > slots)
                {
                    HudKit.Round(r, HudKit.Sunken, HudKit.PanelEdge, 5);
                    GUI.Label(r, "+" + (units.Count - slots + 1), HudKit.Style(13, true, HudKit.Text, TextAnchor.MiddleCenter));
                    break;
                }
                PortraitTile(r, units[i]);
            }
        }

        static int PortraitRows(int count, float width, float tile, int maxRows)
        {
            float g = U(4);
            int perRow = Mathf.Max(1, Mathf.FloorToInt((width + g) / (tile + g)));
            return Mathf.Clamp((count + perRow - 1) / perRow, 1, maxRows);
        }

        float lastPortraitClick;
        int lastPortraitId;

        /// <summary>One unit: its picture, a health bar along the bottom, and an H when it's holding position.
        /// Click selects just that unit; double-click also jumps the camera to it.</summary>
        void PortraitTile(Rect r, SimUnit u)
        {
            worldView.TryGetView(u.Id, out var view);
            var tex = UnitPortraits.Get(view);
            float hp = Mathf.Clamp01(u.Hp.ToFloat() / Mathf.Max(0.001f, u.Type.Hp.ToFloat()));
            HudKit.Card(r, Hover(r), false);
            var inner = new Rect(r.x + U(2), r.y + U(2), r.width - U(4), r.height - U(4));
            if (tex != null) GUI.DrawTexture(inner, tex, ScaleMode.ScaleAndCrop);
            else GUI.Label(inner, u.Type.Name.Substring(0, Mathf.Min(3, u.Type.Name.Length)), HudKit.Style(11, true, HudKit.Text, TextAnchor.MiddleCenter));
            HudKit.Bar(new Rect(inner.x + U(2), inner.yMax - U(6), inner.width - U(4), U(5)), hp, HudKit.HealthColor(hp));
            if (u.Holding) HudKit.KeyCap(new Rect(inner.x + U(2), inner.y + U(2), 0f, U(15)), "H");
            if (u.Cargo > 0 && u.CargoType != null)
                HudKit.Round(new Rect(inner.xMax - U(9), inner.y + U(3), U(7), U(7)), new Color(u.CargoType.R, u.CargoType.G, u.CargoType.B), null, 3);
            string tip = u.Type.Name + "  " + Mathf.CeilToInt(u.Hp.ToFloat()) + " / " + Mathf.RoundToInt(u.Type.Hp.ToFloat()) + (u.Holding ? "  (holding position)" : "");
            if (Hit(r, tip))
            {
                bool dbl = lastPortraitId == u.Id && Time.unscaledTime - lastPortraitClick < 0.35f;
                lastPortraitId = u.Id;
                lastPortraitClick = Time.unscaledTime;
                selection.SelectOnlyAndLook(u.Id, dbl);
            }
        }

        void DrawTooltip() => HudKit.Tooltip(bottomPanel);

        // ---------- Worker tray: a slim header, small build tiles, and the order buttons ----------

        const int TrayColumns = 6;

        // Build-menu tabs, in a fixed order (like an RTS command card: things never move around). Basic: production,
        // economy, lines and defences. Strategic: everything that goes on a site (Gas Pump and the labs). "~pipe" etc. are the
        // line tools. A buildable building not listed here goes at the end of Basic.
        static readonly string[] BuildTabNames = { "Basic", "Strategic" };
        static readonly string[][] BuildTabOrder =
        {
            new[] { "factory", "armored_factory", "repair_bay", "windmill", "command_hq", "gatling_tower", "~pipe", "~road", "~wall", "gate" },
            new[] { "refinery", "mechanic_depot", "ballistics_lab", "napalm_works", "resistances_lab", "nitrous_plant", "runngun_lab" }
        };
        int buildTab;
        int lastWorkerSelection;   // which scavengers the build menu was last shown for (a fresh selection opens on Basic)
        BuildingArchetype tabFollowedPlacing;
        LineKind? tabFollowedLine;

        /// <summary>One build tile: a building, or a line tool (pipe, road, wall).</summary>
        struct BuildEntry { public BuildingArchetype Building; public LineKind Line; }

        static string LineKey(LineKind l) => l == LineKind.Road ? "~road" : l == LineKind.Wall ? "~wall" : "~pipe";

        static int TabOf(string key)
        {
            for (int t = 0; t < BuildTabOrder.Length; t++) if (System.Array.IndexOf(BuildTabOrder[t], key) >= 0) return t;
            return 0;
        }
        static int TabOf(LineKind line) => TabOf(LineKey(line));
        static int TabOf(BuildingArchetype b) => TabOf(b.Key);

        /// <summary>The tiles on one tab, in the tab's fixed order (unlisted buildings at the end of Basic).</summary>
        static void TabTiles(SimWorld world, int tab, List<BuildEntry> tiles)
        {
            tiles.Clear();
            foreach (var key in BuildTabOrder[tab])
            {
                if (key.StartsWith("~"))
                {
                    tiles.Add(new BuildEntry { Line = key == "~road" ? LineKind.Road : key == "~wall" ? LineKind.Wall : LineKind.Pipe });
                    continue;
                }
                var b = world.Data.Buildings.Find(x => x.Key == key);
                if (b != null && b.Buildable) tiles.Add(new BuildEntry { Building = b });
            }
            if (tab == 0)
                foreach (var b in world.Data.Buildings)
                    if (b.Buildable && TabOf(b) == 0 && System.Array.IndexOf(BuildTabOrder[0], b.Key) < 0 && System.Array.IndexOf(BuildTabOrder[1], b.Key) < 0)
                        tiles.Add(new BuildEntry { Building = b });
        }

        readonly List<BuildEntry> tabTiles = new List<BuildEntry>();

        /// <summary>Scavengers selected: the build menu in the bottom-left corner, and the same unit panel as fighting
        /// units in the middle (with their cargo and a Repair order).</summary>
        void WorkerTray(SimWorld world)
        {
            BuildMenu(world);
            ArmyPanel(world, true);
        }

        /// <summary>The scavengers' build menu: tabs and small build cards, in the bottom-left corner.</summary>
        void BuildMenu(SimWorld world)
        {
            // A newly selected scavenger (or group) always opens on the Basic tab.
            int sel = 17;
            foreach (int id in selection.Workers()) sel = sel * 31 + id;
            if (sel != lastWorkerSelection) { lastWorkerSelection = sel; buildTab = 0; }

            // A hotkey (or anything else) starting a placement or line flips to the tab that holds it.
            var mode = selection.CurrentMode;
            if (mode == SelectionController.Mode.PlaceBuilding && selection.Placing != null)
            {
                if (selection.Placing != tabFollowedPlacing) { buildTab = TabOf(selection.Placing); tabFollowedPlacing = selection.Placing; }
            }
            else tabFollowedPlacing = null;
            bool laying = mode == SelectionController.Mode.PipeStart || mode == SelectionController.Mode.PipeEnd;
            if (laying)
            {
                if (tabFollowedLine != selection.Laying) { buildTab = TabOf(selection.Laying); tabFollowedLine = selection.Laying; }
            }
            else tabFollowedLine = null;

            // Size the panel for the fullest tab so it doesn't jump around when switching.
            int most = 1;
            for (int t = 0; t < BuildTabOrder.Length; t++) { TabTiles(world, t, tabTiles); most = Mathf.Max(most, tabTiles.Count); }
            TabTiles(world, buildTab, tabTiles);
            int tiles = tabTiles.Count;
            int me = driver.LocalPlayer;
            float pad = U(12), card = U(74), gap = U(6), costH = U(16), tabH = U(26);
            int cols = Mathf.Min(TrayColumns, most), rows = (most + cols - 1) / cols;
            float rowH = card + U(4) + costH + U(6);
            float gridW = cols * card + (cols - 1) * gap;
            float width = pad * 2f + gridW;
            float height = pad + tabH + U(8) + rows * rowH + U(2);
            buildPanel = new Rect(U(8), Screen.height - height - U(10), width, height);
            HudKit.Panel(buildPanel);
            var panel = buildPanel;
            float x0 = panel.x + pad, y = panel.y + pad;

            // Tabs: pill buttons.
            float tabW = U(120);
            for (int t = 0; t < BuildTabNames.Length; t++)
            {
                var tr = new Rect(x0 + t * (tabW + U(6)), y, tabW, tabH);
                bool on = t == buildTab;
                bool hover = Hover(tr);
                HudKit.Round(tr, on ? new Color(0.3f, 0.22f, 0.09f, 0.97f) : hover ? HudKit.RaisedHover : HudKit.Raised,
                             on ? HudKit.Accent : new Color(0.27f, 0.25f, 0.21f), 13);
                TabTiles(world, t, tabTiles);
                GUI.Label(tr, BuildTabNames[t] + "  <color=" + HudKit.Hex(on ? HudKit.AccentDim : HudKit.TextFaint) + ">" + tabTiles.Count + "</color>",
                          HudKit.Style(13, true, on ? HudKit.Accent : HudKit.TextDim, TextAnchor.MiddleCenter));
                if (Hit(tr, "") && !on) buildTab = t;
            }
            TabTiles(world, buildTab, tabTiles);
            GUI.Label(new Rect(x0, y, gridW, tabH), "BUILD", HudKit.Style(10.5f, true, HudKit.AccentDim, TextAnchor.MiddleRight));
            y += tabH + U(8);

            // Build cards: picture, hotkey, site badge and name; cost underneath (red where you're short).
            System.Func<int, int> stock = i => world.Players[me].CheatFree ? int.MaxValue : world.TotalStock(me, i);
            for (int i = 0; i < tiles; i++)
            {
                var r = new Rect(x0 + (i % cols) * (card + gap), y + (i / cols) * rowH, card, card);
                if (tabTiles[i].Building != null)
                {
                    var b = tabTiles[i].Building;
                    bool unlocked = b.Requires == null || world.HasFinished(me, b.Requires);
                    string grants = "";
                    foreach (var up in b.Grants) grants += "\n<color=#c8ff6a>Gives its network's units " + up.Name + ": " + up.Description + ".</color>";
                    if (grants.Length > 0) grants += "\nNew units get it as they roll out; older ones pick it up at a Command HQ or Repair Bay on the same network.";
                    if (b.BuiltOn != null) grants += "\nBuilt on a " + b.BuiltOn.Name.ToLowerInvariant() + ".";
                    string tip = "<b>" + b.Name + "</b>   " + CostText(world.Data, b.Cost) + "\n" +
                                 (unlocked ? PowerText(b) : "<color=#ff9a80>Needs a " + b.Requires.Name.ToLowerInvariant() + " first.</color>") + grants +
                                 (b.Gate ? "\nNo pipe needed. Paid from the scavenger's load (a full load covers it)."
                                         : "\nPaid for once its pipe is laid. Hold Alt while placing for no pipe.");
                    bool selected = mode == SelectionController.Mode.PlaceBuilding && selection.Placing == b;
                    PictureCard(r, UnitPortraits.Get(b, me, world), ControlScheme.BuildingHotkeys ? b.Hotkey : "", b.Name, unlocked, selected,
                                b.BuiltOn != null ? UnitPortraits.GetSite(b.BuiltOn) : null, b.BuiltOn != null, unlocked ? null : "Needs\n" + b.Requires.Name);
                    if (Hit(r, tip) && unlocked) selection.BeginPlacement(b);
                    HudKit.CostRow(r.x, r.yMax + U(4), costH, world.Data, b.Cost, stock, true, card);
                }
                else
                {
                    // Lines: pipe, road, wall - click where it starts, then where it ends.
                    var line = tabTiles[i].Line;
                    var per = world.LineCost(line, 1);
                    string cost = line == LineKind.Wall ? world.WallTileCost + " scrap / tile" : per.IsFree ? "free" : CostText(world.Data, per) + " / tile";
                    string key = line == LineKind.Road ? "O" : line == LineKind.Wall ? "L" : "P";
                    string name = line == LineKind.Road ? "Road" : line == LineKind.Wall ? "Wall" : "Pipe";
                    string what = line == LineKind.Road ? "Ground units move " + Mathf.RoundToInt((world.Data.Roads.Speed.ToFloat() - 1f) * 100f) + "% faster on it. Neutral once laid."
                                : line == LineKind.Wall ? "Blocks ground units (aircraft fly over). Paid from the scavengers' own loads: they fetch scrap if they have none. Neutral once built; attack it with F."
                                : "Joins buildings into a network that shares power and stored resources. Neutral once laid.";
                    what += line == LineKind.Pipe
                        ? "\nClick where it starts, then where it ends: it finds the shortest way round anything in the way. Hold Ctrl for a plain L-shape."
                        : "\nClick where it starts, then where it ends: it runs straight or at 45 degrees. Hold Ctrl for an L-shape.";
                    PictureCard(r, UnitPortraits.GetLine((int)line), key, name, true, laying && selection.Laying == line);
                    if (Hit(r, "<b>" + name + "</b>   " + cost + "\n" + what)) selection.BeginLine(line);
                    GUI.Label(new Rect(r.x - U(6), r.yMax + U(4), card + U(12), costH), cost, HudKit.Style(11, true, HudKit.TextDim, TextAnchor.MiddleCenter));
                }
            }

            HudKit.Tooltip(buildPanel);
        }

        /// <summary>Selected units: their pictures, stats when it's just one, upgrades, and the order buttons. Scavengers
        /// ('workers') also get their cargo and a Repair order.</summary>
        void ArmyPanel(SimWorld world, bool workers = false)
        {
            var units = SelectedUnits(world);
            bool single = units.Count == 1;
            var mode = selection.CurrentMode;
            float pad = TrayPad, tile = ArmyTile, btnH = U(36);
            float maxWidth = Mathf.Max(U(560), Screen.width - 2f * MinimapHUD.ReservedWidth - U(20));
            float width = single ? Mathf.Min(U(680), maxWidth) : Mathf.Clamp(units.Count * (tile + U(4)) + 2f * pad, U(600), Mathf.Min(U(920), maxWidth));
            float inner = width - 2f * pad;
            int rows = PortraitRows(units.Count, inner, tile, 2);
            float topH = single ? U(118) : rows * (tile + U(4));
            float cargoH = workers ? U(30) : 0f;
            float height = pad + cargoH + topH + U(10) + btnH + pad;
            var panel = PlaceBottom(width, height);
            float x0 = panel.x + pad, y = panel.y + pad;

            if (workers)
            {
                // Cargo: what the selected scavengers carry against what they can hold.
                int cargo = 0, capacity = 0;
                ResourceType kind = null;
                foreach (int id in selection.Workers())
                    if (world.TryGetUnit(id, out var w))
                    {
                        var r = w.CargoType ?? FirstHarvested(w);
                        kind = kind ?? r;
                        cargo += w.Cargo;
                        capacity += Capacity(w, r);
                    }
                GUI.Label(new Rect(x0, y, U(62), U(18)), "CARGO", HudKit.Style(10.5f, true, HudKit.AccentDim, TextAnchor.MiddleLeft));
                if (kind != null) GUI.DrawTexture(new Rect(x0 + U(62), y, U(18), U(18)), ResourceIcons.Get(kind), ScaleMode.ScaleToFit);
                string what = cargo + " / " + capacity + (kind != null ? " " + kind.Key : "");
                GUI.Label(new Rect(x0 + U(86), y, U(170), U(18)), what, HudKit.Style(13.5f, true, HudKit.Text, TextAnchor.MiddleLeft));
                HudKit.Bar(new Rect(x0 + U(260), y + U(6), inner - U(260), U(7)), capacity > 0 ? cargo / (float)capacity : 0f,
                           kind != null ? new Color(kind.R, kind.G, kind.B) : HudKit.TextDim);
                y += cargoH;
            }

            if (single)
            {
                // One unit: a big picture with its name and stats beside it.
                float big = U(84);
                PortraitTile(new Rect(x0, y, big, big), units[0]);
                GUILayout.BeginArea(new Rect(x0 + big + U(14), y - U(2), inner - big - U(14), topH + U(4)));
                GUILayout.Label(units[0].Type.Name, HudKit.Style(18, true, HudKit.Text));
                UnitStats(world, units[0]);
                GUILayout.EndArea();
            }
            else
            {
                GUI.Label(new Rect(x0, y - U(2), inner, U(16)), "", small);
                PortraitStrip(new Rect(x0, y, inner, topH), units, tile, 2);
            }
            y += topH + U(10);

            // Attack only when something selected is armed (scavengers aren't); Repair when scavengers are selected.
            bool armed = units.Exists(u => u.Type.HasWeapon);
            var o = new List<(string key, string label, string tip, bool on, System.Action act)>
            {
                (HudKit.KeyLetter(ControlScheme.AttackMove), "Attack-move", "<b>Attack-move</b>\nMove, fighting anything met on the way.", mode == SelectionController.Mode.AttackMove, selection.BeginAttackMove),
            };
            if (armed) o.Add(("F", "Attack", "<b>Attack</b>\nClick a target (anything, even neutral pipe and walls).", mode == SelectionController.Mode.Attack, selection.BeginAttack));
            o.Add((HudKit.KeyLetter(ControlScheme.Hold), "Hold", "<b>Hold position</b>\nStay put; fight only what comes in range.", false, selection.HoldSelected));
            o.Add((HudKit.KeyLetter(ControlScheme.Stop), "Stop", "<b>Stop</b>\nDrop every order.", false, selection.StopSelected));
            if (workers) o.Add((HudKit.KeyLetter(ControlScheme.Repair), "Repair", "<b>Repair</b>\nClick a damaged building (or pipe) to fix it.", mode == SelectionController.Mode.Repair, selection.BeginRepair));
            float bw = (inner - (o.Count - 1) * U(8)) / o.Count;
            for (int i = 0; i < o.Count; i++)
                if (OrderButton(new Rect(x0 + i * (bw + U(8)), y, bw, btnH), o[i].key, o[i].label, o[i].tip, o[i].on)) o[i].act();
            DrawTooltip();
        }

        /// <summary>What the selected workers are carrying: one worker gets a bar, a group gets totals.</summary>
        void CargoSummary(SimWorld world, List<int> workers)
        {
            if (workers.Count == 1 && world.TryGetUnit(workers[0], out var w))
            {
                var r = w.CargoType ?? FirstHarvested(w);
                int capacity = Capacity(w, r);
                GUILayout.BeginHorizontal();
                GUILayout.Label(w.Cargo > 0 ? "Carrying " + w.Cargo + " / " + capacity + " " + r.Key : "Carrying nothing", label, GUILayout.Width(U(200)));
                var bar = GUILayoutUtility.GetRect(U(200), U(12), GUILayout.Width(U(200)));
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
            if (!b.IsComplete) HealthLine(b.Hp, b.Type.Hp, "   blueprint - gains health as it's built");
            else HealthLine(b.Hp, b.Type.Hp, "   armor " + b.Type.Armor.ToFloat().ToString("0.#") +
                                         (b.Hp < b.Type.Hp ? "   - damaged: select scavengers, " + ControlScheme.Tag(ControlScheme.Repair).Trim() + " and click it to repair" : ""));
            GUILayout.Label(StatusText(world, b), small);
            if (b.IsComplete && b.Owner == driver.LocalPlayer && b.Type.Researches.Count > 0) ResearchRow(world, b);
            if (selection.HasCancellableSite)
            {
                int dumped = b.Dumped != null ? b.Dumped[world.Data.Resource("scrap").Index] : 0;
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("[C] Cancel construction", button, GUILayout.Width(U(190)), GUILayout.Height(U(28)))) { GameAudio.PlayUi(UiSound.Click); selection.CancelConstruction(); }
                GUILayout.Label("Everything put into it" + (dumped > 0 ? " (" + dumped + " scrap dumped in by scavengers, plus the network's share)" : "") +
                                " goes back to the network if it's connected, otherwise it's dropped on the ground.", small);
                GUILayout.EndHorizontal();
            }

            var net = world.NetworkOf(b);
            if (net != null && b.IsComplete)
            {
                var sb = new StringBuilder("Network: ");
                if (net.Depositories.Count == 0) sb.Append("no Command HQ - nothing stored, nothing can be bought here, upgrades don't reach your units. ");
                else
                    foreach (var r in world.Data.Resources) sb.Append(r.Name).Append(' ').Append(net.Stock(r.Index)).Append("   ");
                sb.Append("Power ").Append(net.Demand).Append(" / ").Append(net.Supply);
                sb.Append("   (").Append(net.Buildings.Count).Append(net.Buildings.Count == 1 ? " building)" : " buildings)");
                GUILayout.Label(sb.ToString(), small);
                if (b.Owner == driver.LocalPlayer) AllyPanel(world, b, net);
            }

            if (!b.IsComplete || b.Type.Trains.Count == 0) return;

            GUILayout.BeginHorizontal();
            for (int i = 0; i < b.Type.Trains.Count && i < 5; i++)
            {
                var t = b.Type.Trains[i];
                // Queue freely: a unit is paid for when it starts, so it's fine to queue more than you can afford now.
                GUI.enabled = net != null && net.Depositories.Count > 0 && b.Queue.Count < SimWorld.MaxQueue;
                string key = ControlScheme.Tag(ControlScheme.TrainKeys[i]);
                if (GUILayout.Button(key + t.Name + "\n" + CostText(world.Data, t.Cost) + "  " + t.TrainTime.ToFloat().ToString("0") + "s",
                                     button, GUILayout.Height(U(44))))
                    selection.TrainSlot(i);
            }
            GUI.enabled = b.Queue.Count > 0;
            if (GUILayout.Button("[Backspace]\ncancel last", button, GUILayout.Height(U(44)))) selection.CancelLastTraining();
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            if (b.Queue.Count > 0)
            {
                var sb = new StringBuilder("Queue: ");
                for (int i = 0; i < b.Queue.Count; i++)
                {
                    sb.Append(b.Queue[i].Name);
                    if (i == 0)
                    {
                        if (b.HeadPaid) sb.Append(" (").Append(Mathf.RoundToInt(100f * (b.TrainProgress / b.Queue[0].TrainTime).ToFloat())).Append("%)");
                        else sb.Append(" <color=#ffb84d>(waiting for ").Append(Shortfall(world, net, b.Queue[0].Cost)).Append(")</color>");
                    }
                    if (i < b.Queue.Count - 1) sb.Append(", ");
                }
                GUILayout.Label(sb.ToString(), small);
            }
            GUILayout.Label(b.HasRally ? (b.RallyNodeId != 0 ? "Rally: new workers gather from the marked wreck." : "Rally point set.") +
                            " Right-click to change." : "Right-click to set a rally point (on a wreck: new workers gather there).", small);
        }

        /// <summary>What a network is short of to pay this cost, e.g. "12 scrap", or "a depository" if it has none.</summary>
        static string Shortfall(SimWorld world, PowerNetwork net, ResourceCost cost)
        {
            if (net == null || net.Depositories.Count == 0) return "a Command HQ";
            var sb = new StringBuilder();
            foreach (var r in world.Data.Resources)
            {
                int missing = cost[r.Index] - net.Stock(r.Index);
                if (missing <= 0) continue;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(missing).Append(' ').Append(r.Key);
            }
            return sb.Length > 0 ? sb.ToString() : "power";
        }

        /// <summary>An enemy unit you clicked: what it is, its health and its stats, including its owner's upgrades.</summary>
        void EnemyPanel(SimWorld world)
        {
            if (!world.TryGetUnit(selection.InspectedEnemy, out var u)) return;
            bool ally = world.AreAllies(u.Owner, driver.LocalPlayer);
            GUILayout.Label((ally ? "<color=#8fe08a>Ally</color> " : "<color=#ff7a66>Enemy</color> ") + u.Type.Name + "   <size=11>(" + PlayerNames.Of(u.Owner) + ")</size>", bold);
            UnitStats(world, u);
        }

        /// <summary>"Health 450 / 600" with a bar, and an optional note after it.</summary>
        void HealthLine(Fix current, Fix maximum, string note)
        {
            float hp = Mathf.Max(0f, current.ToFloat()), max = maximum.ToFloat();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Health " + Mathf.CeilToInt(hp) + " / " + Mathf.RoundToInt(max), label, GUILayout.Width(U(150)));
            var bar = GUILayoutUtility.GetRect(U(240), U(12), GUILayout.Width(U(240)));
            bar.y += U(6);
            float f = max > 0f ? hp / max : 0f;
            HudKit.Bar(bar, f, HudKit.HealthColor(f));
            if (note.Length > 0) GUILayout.Label(note, small);
            GUILayout.EndHorizontal();
        }

        /// <summary>Health bar and stat lines for one unit (yours or an enemy's).</summary>
        void UnitStats(SimWorld world, SimUnit u)
        {
            var t = u.Type;
            HealthLine(u.Hp, t.Hp, "");

            var sb = new StringBuilder();
            sb.Append("Armor ").Append(t.Armor.ToFloat().ToString("0.#")).Append(" (").Append(t.ArmorClass).Append(")");
            foreach (var kv in t.Resist) sb.Append("  ·  resists ").Append(kv.Key).Append(' ').Append(Mathf.RoundToInt(kv.Value.ToFloat() * 100f)).Append('%');
            if (t.Flying) sb.Append("  ·  flying");
            sb.Append("  ·  speed ").Append(t.Speed.ToFloat().ToString("0.#"));
            GUILayout.Label(sb.ToString(), small);
            if (u.UpgradeLevels != null)
            {
                var ups = new StringBuilder("<color=#c8ff6a>Upgrades:");
                bool first = true;
                foreach (var up in world.Data.Upgrades)
                {
                    int lv = SimWorld.LevelOf(u, up);
                    if (lv == 0) continue;
                    ups.Append(first ? " " : ", ").Append(up.Name).Append(up.Stackable ? " +" + lv : "");
                    first = false;
                }
                GUILayout.Label(ups.Append("</color>").ToString(), small);
            }

            if (t.HasWeapon)
            {
                Fix dmgBonus = world.DamageBonus(u), rangeBonus = world.RangeBonus(u);
                float dmg = t.WeaponDamage.ToFloat() * (1f + dmgBonus.ToFloat());
                float range = (t.WeaponRange + rangeBonus).ToFloat() / MapGrid.TileSize.ToFloat();
                var w = new StringBuilder("Weapon: ").Append(dmg.ToString("0.#")).Append(' ').Append(t.WeaponType).Append(" damage every ")
                    .Append(t.WeaponCooldown.ToFloat().ToString("0.##")).Append(" s, range ").Append(range.ToString("0.#")).Append(" tiles");
                bool bonusLine = false;
                foreach (var kv in t.BonusVs)
                {
                    w.Append(bonusLine ? ", " : "  ·  vs ").Append(kv.Key).Append(" x").Append(kv.Value.ToFloat().ToString("0.##"));
                    bonusLine = true;
                }
                GUILayout.Label(w.ToString(), small);
                if (dmgBonus > Fix.Zero || rangeBonus > Fix.Zero)
                {
                    var up = new StringBuilder("<color=#9fd8ff>Upgrades:");
                    if (dmgBonus > Fix.Zero) up.Append(" damage +").Append(Mathf.RoundToInt(dmgBonus.ToFloat() * 100f)).Append('%');
                    if (rangeBonus > Fix.Zero) up.Append(" range +").Append((rangeBonus.ToFloat() / MapGrid.TileSize.ToFloat()).ToString("0.#")).Append(" tiles");
                    GUILayout.Label(up.Append(" (included above)</color>").ToString(), small);
                }
            }
            else GUILayout.Label("Unarmed.", small);
        }

        /// <summary>The building's research: a button to start each one, progress (with Cancel) while it runs, a tick once done.</summary>
        void ResearchRow(SimWorld world, SimBuilding b)
        {
            int me = driver.LocalPlayer;
            var net = world.NetworkOf(b);
            foreach (var r in b.Type.Researches)
            {
                GUILayout.BeginHorizontal();
                if (world.HasResearched(me, r))
                    GUILayout.Label("<color=#8fe08a>Researched: " + r.Name + "</color>  <size=11>" + r.Description + "</size>", small);
                else if (b.Researching == r)
                {
                    float f = Mathf.Clamp01((b.ResearchProgress / r.Time).ToFloat());
                    GUILayout.Label("Researching " + r.Name + "  " + Mathf.RoundToInt(f * 100f) + "%  <size=11>(" +
                                    Mathf.CeilToInt((r.Time - b.ResearchProgress).ToFloat()) + " s left)</size>", small, GUILayout.Width(U(340)));
                    if (GUILayout.Button("Cancel (refund)", button, GUILayout.Width(U(140)), GUILayout.Height(U(26))))
                    {
                        GameAudio.PlayUi(UiSound.Click);
                        driver.Issue(SimCommand.Research(me, b.Id, null));
                    }
                }
                else
                {
                    var elsewhere = world.ResearchingAt(me, r);
                    bool afford = net != null && (world.Players[me].CheatFree || net.CanAfford(r.Cost));
                    GUI.enabled = elsewhere == null && b.Researching == null && afford;
                    string label = "Research " + r.Name + "  (" + CostText(world.Data, r.Cost) + ", " + r.Time.ToFloat().ToString("0") + " s)";
                    if (GUILayout.Button(new GUIContent(label, r.Description), button, GUILayout.Height(U(28))))
                    {
                        GameAudio.PlayUi(UiSound.Click);
                        driver.Issue(SimCommand.Research(me, b.Id, r));
                    }
                    GUI.enabled = true;
                    string why = elsewhere != null ? "already being researched elsewhere" : b.Researching != null ? "busy with other research" :
                                 !afford ? "not enough resources on this network" : r.Description;
                    GUILayout.Label("<size=11>" + why + "</size>", small);
                }
                GUILayout.EndHorizontal();
            }
        }

        static readonly int[] SendAmounts = { 25, 100 };

        /// <summary>
        /// Teammates whose networks are piped to this one: they share upgrades, and resources can be sent to them.
        /// </summary>
        void AllyPanel(SimWorld world, SimBuilding b, PowerNetwork net)
        {
            if (net.Allies.Count == 0 || net.Depositories.Count == 0) return;
            var done = new HashSet<int>();
            foreach (var ally in net.Allies)
            {
                if (!done.Add(ally.Owner)) continue;
                bool canReceive = false;
                foreach (var other in world.LinkedNetworksOf(net, ally.Owner)) if (other.Depositories.Count > 0) { canReceive = true; break; }
                GUILayout.BeginHorizontal();
                GUILayout.Label("<color=#" + ColorUtility.ToHtmlStringRGB(Visuals.PlayerColor(ally.Owner)) + ">Piped to " + PlayerNames.Of(ally.Owner) +
                                "</color>  <size=11>(upgrades shared" + (canReceive ? ")" : "; their side has no Command HQ to receive)") + "</size>",
                                small, GUILayout.Width(U(340)));
                if (canReceive)
                    foreach (var r in world.Data.Resources)
                        foreach (int amount in SendAmounts)
                        {
                            GUI.enabled = net.Stock(r.Index) > 0;
                            if (GUILayout.Button("Send " + amount + " " + r.Name.ToLowerInvariant(), button, GUILayout.Height(U(26))))
                            {
                                GameAudio.PlayUi(UiSound.Click);
                                driver.Issue(SimCommand.SendResources(driver.LocalPlayer, b.Id, ally.Owner, r.Index, amount));
                            }
                            GUI.enabled = true;
                        }
                GUILayout.EndHorizontal();
            }
        }

        /// <summary>A wreck or gas deposit: what it holds, how much is left, and who's working it.</summary>
        void NodePanel(SimWorld world)
        {
            if (!world.TryGetNode(selection.SelectedNode, out var node)) return;
            var r = node.Resource;
            GUILayout.Label(node.Type.Name, bold);

            if (r == null)
            {
                // A strategic site that yields nothing itself (a sulfur site): say what can go on it.
                var names = new List<string>();
                foreach (var t in world.Data.Buildings) if (t.BuiltOn == node.Type) names.Add(t.Name.ToLowerInvariant());
                GUILayout.Label("A strategic site. Workers can build on it: " + string.Join(" or ", names.ToArray()) + ".", label);
                string on = "Nothing on it yet.";
                if (node.OccupiedBy != 0 && world.TryGetBuilding(node.OccupiedBy, out var occ))
                    on = (occ.Owner == driver.LocalPlayer ? "Your " : "Enemy ") + occ.Type.Name.ToLowerInvariant() + " is on it" +
                         (occ.IsComplete ? "." : " (under construction).");
                GUILayout.Label(on, small);
                return;
            }

            if (node.Endless)
            {
                GUILayout.Label(r.Name + ": never runs out. A strategic point.", label);
                string who = "No Gas Pump on it yet: build one here with workers to tap it.";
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
            var bar = GUILayoutUtility.GetRect(U(320), U(12), GUILayout.Width(U(320)));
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
            {
                if (b.Type.Gate && !b.Paid) return "Paid with scrap from the building scavenger's load - it fills up first if it's short.";
                int dumpedIn = b.Dumped != null ? b.Dumped[world.Data.Resource("scrap").Index] : 0;
                if (!b.Paid && dumpedIn > 0)
                    return "Not paid for yet: scavengers have dumped in " + dumpedIn + " of " + CostText(world.Data, b.Type.Cost) +
                           "; the network pays the rest when work starts.";
                if (!b.Paid && b.PipeJobId != 0 && world.FindPipeJobById(b.PipeJobId) != null)
                    return "Waiting for its pipe to be laid; it's paid for after that. Right-click it with workers to help.";
                if (!b.Paid)
                    return "Not paid for yet: " + CostText(world.Data, b.Type.Cost) + " when a scavenger starts on it - it dumps its load in first, the network pays the rest. Right-click it with scavengers.";
                return "Under construction: " + Mathf.RoundToInt(100f * b.BuildFraction.ToFloat()) + "%. Right-click it with workers to help.";
            }
            if (b.Type.Gate) return b.Paid ? "Your units drive through it; nobody else's can. Needs no pipe or power."
                                           : "Paid with scrap from the building scavenger's load - it fills up first if it's short.";
            if (!worldView.TryGetBuildingView(b.Id, out var view)) return "";
            int pct = Mathf.RoundToInt(100f * world.PowerFraction(b).ToFloat());
            switch (view.CurrentStatus)
            {
                case BuildingView.Status.NoDepository:
                    if (b.Type.UpgradeDamage > Fix.Zero || b.Type.UpgradeRange > Fix.Zero)
                        return "Not piped to a Command HQ: its upgrade isn't reaching your units. Lay pipe to your network.";
                    return "Not piped to a Command HQ: it can't " + (b.Type.Produces != null ? "deliver its " + b.Type.Produces.Name.ToLowerInvariant() : "pay for anything") + ". Lay pipe to your network.";
                case BuildingView.Status.NoPower:
                    return b.Type.DropOff.Count > 0 ? "No power: workers unload slowly here. Build or pipe in a windmill."
                                                    : "No power: stopped. Build or pipe in a windmill.";
                case BuildingView.Status.LowPower:
                    return "Low power: working at " + pct + "% speed. Add a windmill to this network.";
                default:
                    if (b.Type.Produces != null)
                        return "Working: " + (b.Type.ProductionRate.ToFloat() * 60f).ToString("0") + " " + b.Type.Produces.Name.ToLowerInvariant() + " per minute into the network.";
                    if (b.Type.PowerSupply > 0) return "Supplying " + b.Type.PowerSupply + " power to its network.";
                    if (b.Type.HasWeapon)
                    {
                        Fix tdmg = world.TowerDamageBonus(b), trng = world.TowerRangeBonus(b), tres = world.TowerResist(b);
                        string ups = tdmg > Fix.Zero || trng > Fix.Zero || tres > Fix.Zero
                            ? "  <color=#c8ff6a>Network upgrades: " + (tdmg > Fix.Zero ? "+" + Mathf.RoundToInt(tdmg.ToFloat() * 100f) + "% damage " : "") +
                              (trng > Fix.Zero ? "+" + (trng.ToFloat() / MapGrid.TileSize.ToFloat()).ToString("0.#") + " tiles range " : "") +
                              (tres > Fix.Zero ? "takes " + Mathf.RoundToInt(tres.ToFloat() * 100f) + "% less damage" : "") + "</color>" : "";
                        return "Guarding: " + (b.Type.WeaponDamage.ToFloat() * (1f + tdmg.ToFloat())).ToString("0.#") + " " + b.Type.WeaponType + " damage every " +
                               b.Type.WeaponCooldown.ToFloat().ToString("0.##") + " s at anything within " +
                               ((b.Type.WeaponRange + trng).ToFloat() / MapGrid.TileSize.ToFloat()).ToString("0.#") + " tiles" +
                               (b.TargetId != 0 ? " - firing now." : ".") + ups;
                    }
                    if (b.Type.HealRate > Fix.Zero)
                        return "Repairing " + b.Type.HealRate.ToFloat().ToString("0.#") + " hp a second: the most damaged of your units standing still within " +
                               (b.Type.HealRange.ToFloat() / MapGrid.TileSize.ToFloat()).ToString("0.#") + " tiles" + (b.TargetId != 0 ? " - repairing now." : ".");
                    if (b.Type.Grants.Count > 0)
                    {
                        var net = world.NetworkOf(b);
                        var gsb = new StringBuilder("Working: its network hands out ");
                        for (int i = 0; i < b.Type.Grants.Count; i++)
                        {
                            var up = b.Type.Grants[i];
                            int lv = net != null && net.UpgradeLevels != null ? net.UpgradeLevels[up.Index] : 0;
                            gsb.Append(i > 0 ? ", " : "").Append(up.Name).Append(up.Stackable ? " +" + lv : "").Append(" (").Append(up.Description).Append(')');
                        }
                        return gsb.Append(". New units roll out with it; older ones pick it up at a Command HQ or Repair Bay on this network.").ToString();
                    }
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

            int me = driver.LocalPlayer;
            bool fog = world.Setup.Scenario == Scenario.Sandbox;
            foreach (var view in worldView.BuildingViews)
            {
                var b = view.Building;
                // Enemy buildings: construction only while you can see it; what they're training, never.
                bool mine = b.Owner == me;
                if (!mine && fog && !world.IsVisible(me, b.Center)) continue;
                float fraction;
                Color color;
                if (!b.IsComplete) { fraction = b.BuildFraction.ToFloat(); color = new Color(0.95f, 0.75f, 0.3f); }
                else if (b.Queue.Count > 0 && mine) { fraction = (b.TrainProgress / b.Queue[0].TrainTime).ToFloat(); color = new Color(0.45f, 0.85f, 0.95f); }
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

        void Box(Rect r) => HudKit.Panel(r);

        static void Swatch(Rect r, Color c)
        {
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        float stylesScale;

        void MakeStyles()
        {
            if (label != null && stylesScale == HudKit.S) return;
            stylesScale = HudKit.S;
            label = new GUIStyle(GUI.skin.label) { fontSize = HudKit.F(13.5f), richText = true };
            label.normal.textColor = new Color(0.9f, 0.88f, 0.82f);
            bold = new GUIStyle(label) { fontStyle = FontStyle.Bold };
            small = new GUIStyle(label) { fontSize = HudKit.F(12), wordWrap = true };
            small.normal.textColor = new Color(0.8f, 0.78f, 0.72f);
            button = new GUIStyle(GUI.skin.button) { fontSize = HudKit.F(12), wordWrap = true, richText = true };
            center = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter };

            tileStyle = new GUIStyle(GUI.skin.button);
            tileStyle.normal.background = Flat(new Color(0.16f, 0.15f, 0.13f, 0.95f), new Color(0.38f, 0.35f, 0.28f));
            tileStyle.hover.background = Flat(new Color(0.26f, 0.24f, 0.19f, 0.98f), new Color(0.8f, 0.7f, 0.42f));
            tileStyle.active.background = Flat(new Color(0.34f, 0.31f, 0.22f, 1f), new Color(0.95f, 0.85f, 0.5f));
            tileStyle.border = new RectOffset(2, 2, 2, 2);
            tileName = new GUIStyle(label) { fontSize = HudKit.F(11), fontStyle = FontStyle.Bold, wordWrap = true, alignment = TextAnchor.MiddleCenter };
            tileCost = new GUIStyle(label) { fontSize = HudKit.F(10.5f), alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Clip };
            tileCost.normal.textColor = new Color(0.85f, 0.75f, 0.5f);
            unitNameStyle = new GUIStyle(tileCost);
            unitNameStyle.normal.textColor = new Color(0.86f, 0.84f, 0.78f);
            hotkeyStyle = new GUIStyle(label) { fontSize = HudKit.F(10.5f), fontStyle = FontStyle.Bold };
            hotkeyStyle.normal.textColor = new Color(1f, 0.85f, 0.35f);
            orderButton = new GUIStyle(tileStyle) { fontSize = HudKit.F(12), richText = true, alignment = TextAnchor.MiddleCenter };
            orderButton.normal.textColor = orderButton.hover.textColor = orderButton.active.textColor = new Color(0.9f, 0.88f, 0.82f);
            tooltipStyle = new GUIStyle(small) { padding = new RectOffset(8, 8, 6, 6) };
            sectionStyle = new GUIStyle(label) { fontSize = HudKit.F(10.5f), fontStyle = FontStyle.Bold };
            sectionStyle.normal.textColor = new Color(0.72f, 0.66f, 0.52f);
        }

        /// <summary>A 1-pixel-bordered flat texture for the tiles (9-sliced with a 2px border).</summary>
        static Texture2D Flat(Color fill, Color edge)
        {
            var t = new Texture2D(6, 6) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int x = 0; x < 6; x++)
                for (int y = 0; y < 6; y++)
                    t.SetPixel(x, y, x == 0 || y == 0 || x == 5 || y == 5 ? edge : fill);
            t.Apply();
            return t;
        }
    }
}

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
        GUIStyle tileStyle, tileName, tileCost, unitNameStyle, hotkeyStyle, orderButton, tooltipStyle, sectionStyle;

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
            // Holding Alt shows every bar you can see, friend and enemy, even at full health.
            bool showAll = Keyboard.current != null && Keyboard.current.altKey.isPressed;
            var selectedSet = new HashSet<int>(selection.Selected);
            foreach (var view in worldView.Views)
            {
                var u = view.Unit;
                bool selectedUnit = selectedSet.Contains(u.Id) || u.Id == selection.InspectedEnemy; // clicked enemies show theirs too
                if (u.Hp >= u.Type.Hp && !selectedUnit && !showAll) continue;
                if (fog && u.Owner != me && !world.IsVisible(me, u.Position)) continue;
                HealthBar(view.PickPoint + Vector3.up * 2.4f, (u.Hp / u.Type.Hp).ToFloat(), 34f, u.Owner == me);
            }
            var selectedBuildings = new HashSet<int>(selection.SelectedBuildings);
            foreach (var view in worldView.BuildingViews)
            {
                var b = view.Building;
                bool picked = selectedBuildings.Contains(b.Id) || b.Id == selection.InspectedEnemy;
                if (!b.IsComplete || (b.Hp >= b.Type.Hp && !picked && !showAll)) continue;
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
            var r = new Rect((Screen.width - 420f) / 2f, Screen.height * 0.3f, 420f, 150f);
            Box(r);
            var big = new GUIStyle(bold) { fontSize = 36, alignment = TextAnchor.MiddleCenter };
            big.normal.textColor = won ? new Color(0.55f, 0.95f, 0.5f) : new Color(1f, 0.4f, 0.3f);
            GUI.Label(new Rect(r.x, r.y + 10f, r.width, 50f), won ? "VICTORY" : "DEFEAT", big);
            GUI.Label(new Rect(r.x, r.y + 60f, r.width, 24f),
                      won ? "Every enemy building is destroyed." : "Every one of your buildings was destroyed.", center);
            bool online = driver.Net != null || OnlineService.Instance?.State == OnlineService.Phase.Playing;
            if (GUI.Button(new Rect(r.x + 110f, r.y + 96f, 200f, 36f), online ? "Back to lobby" : "Main menu", button)) GameBootstrap.BackToMenu();
        }

        void DrawTopBar(SimWorld world)
        {
            var data = world.Data;
            int player = driver.LocalPlayer;
            float width = 330f + data.Resources.Count * 230f;
            topBar = new Rect((Screen.width - width) / 2f, 6f, width, 34f);
            Box(topBar);

            float x = topBar.x + 12f;
            foreach (var r in data.Resources)
            {
                var color = new Color(r.R, r.G, r.B);
                GUI.DrawTexture(new Rect(x - 2f, topBar.y + 6f, 22f, 22f), ResourceIcons.Get(r));
                int rate = r.Index < perMinute.Length ? perMinute[r.Index] : 0;
                int stock = world.TotalStock(player, r.Index);
                int queued = world.QueuedCost(player, r.Index);
                // After the queue: what's left once every queued (not yet started) unit has been paid for.
                string after = queued > 0
                    ? "  <size=12><color=" + (stock - queued < 0 ? "#ff6b5a" : "#c8bfa8") + ">\u2192 " + (stock - queued) + "</color></size>"
                    : "";
                GUI.Label(new Rect(x + 24f, topBar.y + 6f, 204f, 24f),
                          new GUIContent(r.Name + " " + stock + after + "  <size=11>(+" + rate + "/min)</size>",
                                         queued > 0 ? "After the arrow: what's left once everything queued has started (" + queued + " " + r.Key + " still to pay)." : ""),
                          bold);
                x += 230f;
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
            bool any = selection.SelectedCount > 0 || selection.SelectedBuildingCount > 0 || selection.SelectedNode != 0 ||
                       selection.InspectedEnemy != 0 || selection.SelectedPipe >= 0;
            if (!any) { bottomPanel = Rect.zero; return; } // nothing selected: no panel at all
            if (selection.SelectedCount == 0 && selection.SelectedBuildingCount == 0 && selection.SelectedNode == 0 &&
                selection.InspectedEnemy == 0) { PipePanel(world); return; }

            if (selection.SelectedCount > 0 && selection.Workers().Count > 0) { WorkerTray(world); return; }
            if (selection.SelectedCount > 0) { ArmyPanel(world); return; }

            if (selection.SelectedBuildingCount > 0 && FirstSelectedBuilding(world, out var trainer, out int trainers) &&
                trainer.IsComplete && trainer.Type.Trains.Count > 0) { FactoryPanel(world, trainer, trainers); return; }

            // Wide enough for its contents, but never under the minimap.
            float maxWidth = Screen.width - 2f * (MinimapHUD.Size + 24f);
            float width = Mathf.Clamp(820f, 520f, Mathf.Max(520f, maxWidth));
            float height = 160f;
            bottomPanel = new Rect((Screen.width - width) / 2f, Screen.height - height - 8f, width, height);
            Box(bottomPanel);
            var area = new Rect(bottomPanel.x + 12f, bottomPanel.y + 8f, bottomPanel.width - 24f, bottomPanel.height - 16f);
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

        const float BuildTile = 56f, QueueSmall = 34f;

        void FactoryPanel(SimWorld world, SimBuilding b, int count)
        {
            var net = world.NetworkOf(b);
            bool hasHq = net != null && net.Depositories.Count > 0;
            int trains = Mathf.Min(b.Type.Trains.Count, 5);
            float buildW = Mathf.Max(2, trains) * (BuildTile + TileGap) - TileGap;
            const float queueW = 230f;
            // Header pieces, measured so the health readout and the power readout never overlap.
            string title = b.Type.Name + (count > 1 ? "  <size=11>(x" + count + ")</size>" : "");
            string hpText = Mathf.CeilToInt(b.Hp.ToFloat()) + " / " + Mathf.RoundToInt(b.Type.Hp.ToFloat());
            string powerText = "<size=11>" + PowerText(b.Type) + "</size>";
            float titleW = bold.CalcSize(new GUIContent(title)).x;
            float hpTextW = small.CalcSize(new GUIContent(hpText)).x;
            float powerW = small.CalcSize(new GUIContent(powerText)).x;
            const float barW = 110f;
            float headerW = titleW + 12f + barW + 6f + hpTextW + 16f + powerW;
            float width = Mathf.Max(TrayPad * 2f + buildW + 20f + queueW, TrayPad * 2f + headerW);
            float height = TrayPad + 22f + 18f + BuildTile + 16f + 18f + TrayPad;
            bottomPanel = new Rect((Screen.width - width) / 2f, Screen.height - height - 8f, width, height);
            Box(bottomPanel);
            Swatch(new Rect(bottomPanel.x, bottomPanel.y, bottomPanel.width, 2f), new Color(0.55f, 0.5f, 0.38f, 0.9f));
            float x0 = bottomPanel.x + TrayPad, y = bottomPanel.y + TrayPad;

            // Header: name, a compact health bar, power use.
            GUI.Label(new Rect(x0, y, titleW + 4f, 22f), title, bold);
            float hp = Mathf.Clamp01(b.Hp.ToFloat() / Mathf.Max(0.001f, b.Type.Hp.ToFloat()));
            var hbar = new Rect(x0 + titleW + 12f, y + 7f, barW, 8f);
            Swatch(hbar, new Color(0f, 0f, 0f, 0.6f));
            Swatch(new Rect(hbar.x + 1f, hbar.y + 1f, (hbar.width - 2f) * hp, hbar.height - 2f), Color.Lerp(new Color(0.9f, 0.3f, 0.25f), new Color(0.45f, 0.85f, 0.4f), hp));
            GUI.Label(new Rect(hbar.xMax + 6f, y + 1f, hpTextW + 4f, 20f), hpText, small);
            GUI.Label(new Rect(bottomPanel.xMax - TrayPad - powerW - 2f, y + 1f, powerW + 2f, 20f), powerText, small);
            y += 24f;

            // Build: one picture per unit this building makes.
            GUI.Label(new Rect(x0, y, buildW, 16f), "BUILD", sectionStyle);
            float qx = x0 + buildW + 20f;
            GUI.Label(new Rect(qx, y, queueW, 16f), "QUEUE  <color=#8a8270>" + b.Queue.Count + " / " + SimWorld.MaxQueue + "</color>", sectionStyle);
            y += 18f;
            for (int i = 0; i < trains; i++)
            {
                var t = b.Type.Trains[i];
                var r = new Rect(x0 + i * (BuildTile + TileGap), y, BuildTile, BuildTile);
                bool unlocked = t.Requires == null || world.HasFinished(driver.LocalPlayer, t.Requires);
                bool can = hasHq && unlocked && b.Queue.Count < SimWorld.MaxQueue;
                string tip = "<b>" + t.Name + "</b>   " + CostText(world.Data, t.Cost) + "   " + t.TrainTime.ToFloat().ToString("0") + " s\n" +
                             (unlocked ? "" : "<color=#ff9a80>Needs a " + t.Requires.Name + " first (built on an iron site).</color>\n") +
                             (t.HealRate > Fix.Zero ? "Mends the most damaged friendly unit within " + Mathf.RoundToInt(t.HealRange.ToFloat() / 2f) +
                                                      " tiles, " + Mathf.RoundToInt(t.HealRate.ToFloat()) + " hp/s - even while moving.\n" : "") +
                             "Health " + Mathf.RoundToInt(t.Hp.ToFloat()) + (t.HasWeapon ? "  ·  " + t.WeaponType + " weapon" : "  ·  unarmed") +
                             (t.Flying ? "  ·  flying" : "") + "\nPaid for when it starts, so you can queue more than you can afford.";
                if (TypeTile(r, t, ControlScheme.Tag(ControlScheme.TrainKeys[i]).Trim().Trim('[', ']'), tip, can)) selection.TrainSlot(i);
                GUI.Label(new Rect(r.x - 6f, r.yMax + 1f, r.width + 12f, 14f), t.Name, unitNameStyle); // cost is in the tooltip
            }

            // Queue: the unit in progress large with its progress bar, the rest small. Click one to cancel it.
            if (b.Queue.Count == 0)
            {
                Swatch(new Rect(qx, y, BuildTile, BuildTile), new Color(0.1f, 0.09f, 0.08f, 0.9f));
                GUI.Label(new Rect(qx + BuildTile + 8f, y + 4f, queueW - BuildTile - 8f, 40f), "Empty. Click a unit on the left to build it.", small);
            }
            else
            {
                var head = b.Queue[0];
                string cancelTip = "\nClick to cancel" + (b.HeadPaid ? " (refunded)." : ".");
                if (TypeTile(new Rect(qx, y, BuildTile, BuildTile), head, "", "<b>" + head.Name + "</b>" + cancelTip, true)) selection.CancelTraining(b.Id, 0);
                float bx = qx + BuildTile + 8f, bw = queueW - BuildTile - 8f;
                var bar = new Rect(bx, y + 2f, bw, 10f);
                Swatch(bar, new Color(0f, 0f, 0f, 0.6f));
                if (b.HeadPaid)
                {
                    float f = Mathf.Clamp01((b.TrainProgress / head.TrainTime).ToFloat());
                    Swatch(new Rect(bar.x + 1f, bar.y + 1f, (bar.width - 2f) * f, bar.height - 2f), new Color(0.55f, 0.72f, 0.9f));
                }
                else GUI.Label(new Rect(bx, bar.yMax, bw, 16f), "<color=#ffb84d>Waiting for " + Shortfall(world, net, head.Cost) + "</color>", tileCost);
                for (int i = 1; i < b.Queue.Count; i++)
                {
                    var r = new Rect(bx + (i - 1) * (QueueSmall + 3f), y + BuildTile - QueueSmall, QueueSmall, QueueSmall);
                    if (TypeTile(r, b.Queue[i], "", "<b>" + b.Queue[i].Name + "</b>\nClick to cancel.", true)) selection.CancelTraining(b.Id, i);
                }
            }
            y += BuildTile + 16f;

            // Footer: anything wrong first, otherwise the rally hint.
            string foot = !hasHq ? "<color=#ff8a70>Not on a network with a Command HQ: nothing can be bought here.</color>"
                        : b.HasRally ? (b.RallyNodeId != 0 ? "Rally: new workers gather from the marked wreck." : "Rally point set.") + " Right-click to move it."
                        : "Right-click the ground to set a rally point.";
            GUI.Label(new Rect(x0, y, width - 2f * TrayPad, 18f), foot, small);
            DrawTooltip();
        }

        /// <summary>A picture of a unit type (in your colour) as a button, with an optional hotkey in the corner.</summary>
        /// <summary>A build tile: the item's picture (its name if the picture isn't ready), hotkey in the corner, name
        /// underneath. The cost is in the tooltip.</summary>
        bool PicTile_(Rect r, Texture tex, string hotkey, string name, string tip, bool enabled)
        {
            GUI.enabled = enabled;
            bool clicked = GUI.Button(r, new GUIContent("", tip), tileStyle);
            if (clicked) GameAudio.PlayUi(UiSound.Click);
            GUI.enabled = true;
            var inner = new Rect(r.x + 2f, r.y + 2f, r.width - 4f, r.height - 4f);
            GUI.color = new Color(1f, 1f, 1f, enabled ? 1f : 0.4f);
            if (tex != null) GUI.DrawTexture(inner, tex, ScaleMode.ScaleAndCrop);
            else GUI.Label(inner, name, center);
            if (hotkey.Length > 0) GUI.Label(new Rect(inner.x + 2f, inner.y, 16f, 14f), hotkey, hotkeyStyle);
            GUI.Label(new Rect(r.x - 8f, r.yMax + 1f, r.width + 16f, 14f), name, unitNameStyle);
            GUI.color = Color.white;
            return clicked;
        }

        bool TypeTile(Rect r, UnitArchetype type, string hotkey, string tip, bool enabled)
        {
            GUI.enabled = enabled;
            bool clicked = GUI.Button(r, new GUIContent("", tip), tileStyle);
            if (clicked) GameAudio.PlayUi(UiSound.Click);
            GUI.enabled = true;
            var inner = new Rect(r.x + 2f, r.y + 2f, r.width - 4f, r.height - 4f);
            var tex = UnitPortraits.Get(type, driver.LocalPlayer);
            GUI.color = new Color(1f, 1f, 1f, enabled ? 1f : 0.4f);
            if (tex != null) GUI.DrawTexture(inner, tex, ScaleMode.ScaleAndCrop);
            else GUI.Label(inner, type.Name, center);
            if (hotkey.Length > 0) GUI.Label(new Rect(inner.x + 2f, inner.y, 16f, 14f), hotkey, hotkeyStyle);
            GUI.color = Color.white;
            return clicked;
        }

        // ---------- Pipe ----------

        /// <summary>One pipe, road or wall tile: its health, or that it's still being laid, and what it does.</summary>
        void PipePanel(SimWorld world)
        {
            int w = world.Map.Width, tx = selection.SelectedPipe % w, ty = selection.SelectedPipe / w;
            var kind = selection.SelectedTileKind;
            bool done = kind == LineKind.Road ? world.RoadDoneAt(tx, ty) : kind == LineKind.Wall ? world.WallDoneAt(tx, ty) : world.PipeDoneAt(tx, ty);
            float width = 420f, height = 86f;
            bottomPanel = new Rect((Screen.width - width) / 2f, Screen.height - height - 8f, width, height);
            Box(bottomPanel);
            Swatch(new Rect(bottomPanel.x, bottomPanel.y, bottomPanel.width, 2f), new Color(0.55f, 0.5f, 0.38f, 0.9f));
            GUILayout.BeginArea(new Rect(bottomPanel.x + TrayPad + 4f, bottomPanel.y + TrayPad, width - 2f * TrayPad - 8f, height - 2f * TrayPad));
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
            int perRow = Mathf.Max(1, Mathf.FloorToInt((area.width + 3f) / (tile + 3f)));
            int slots = perRow * maxRows;
            for (int i = 0; i < units.Count && i < slots; i++)
            {
                var r = new Rect(area.x + (i % perRow) * (tile + 3f), area.y + (i / perRow) * (tile + 3f), tile, tile);
                if (i == slots - 1 && units.Count > slots)
                {
                    Swatch(r, new Color(0.13f, 0.12f, 0.11f, 0.95f));
                    GUI.Label(r, "+" + (units.Count - slots + 1), center);
                    break;
                }
                PortraitTile(r, units[i]);
            }
        }

        static int PortraitRows(int count, float width, float tile, int maxRows)
        {
            int perRow = Mathf.Max(1, Mathf.FloorToInt((width + 3f) / (tile + 3f)));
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
            var tip = new GUIContent("", u.Type.Name + "  " + Mathf.CeilToInt(u.Hp.ToFloat()) + " / " + Mathf.RoundToInt(u.Type.Hp.ToFloat()) +
                                         (u.Holding ? "  (holding position)" : ""));
            if (GUI.Button(r, tip, tileStyle))
            {
                bool dbl = lastPortraitId == u.Id && Time.unscaledTime - lastPortraitClick < 0.35f;
                lastPortraitId = u.Id;
                lastPortraitClick = Time.unscaledTime;
                selection.SelectOnlyAndLook(u.Id, dbl);
            }
            var inner = new Rect(r.x + 2f, r.y + 2f, r.width - 4f, r.height - 4f);
            if (tex != null) GUI.DrawTexture(inner, tex, ScaleMode.ScaleAndCrop);
            else GUI.Label(inner, u.Type.Name.Substring(0, Mathf.Min(3, u.Type.Name.Length)), center);
            var bar = new Rect(inner.x, inner.yMax - 4f, inner.width, 4f);
            Swatch(bar, new Color(0f, 0f, 0f, 0.7f));
            Swatch(new Rect(bar.x, bar.y, bar.width * hp, bar.height), Color.Lerp(new Color(0.9f, 0.3f, 0.25f), new Color(0.45f, 0.85f, 0.4f), hp));
            if (u.Holding) GUI.Label(new Rect(inner.x + 2f, inner.y, 14f, 14f), "H", hotkeyStyle);
            if (u.Cargo > 0 && u.CargoType != null)
                Swatch(new Rect(inner.xMax - 7f, inner.y + 3f, 5f, 5f), new Color(u.CargoType.R, u.CargoType.G, u.CargoType.B));
        }

        void DrawTooltip()
        {
            if (string.IsNullOrEmpty(GUI.tooltip)) return;
            var content = new GUIContent(GUI.tooltip);
            float tw = Mathf.Min(300f, tooltipStyle.CalcSize(content).x + 4f), th = tooltipStyle.CalcHeight(content, tw);
            var tr = new Rect(Mathf.Clamp(Event.current.mousePosition.x - tw / 2f, 4f, Screen.width - tw - 4f), bottomPanel.y - th - 6f, tw, th);
            Box(tr);
            GUI.Label(tr, content, tooltipStyle);
        }

        // ---------- Worker tray: a slim header, small build tiles, and the order buttons ----------

        const int TrayColumns = 5;
        const float TileW = 78f, TileH = 52f, TileGap = 4f, TrayPad = 8f, HeaderTile = 34f, ArmyTile = 46f;
        const float PicTile = 58f, PicName = 15f;   // the scavenger's build menu: a picture, its name underneath

        // Build-menu tabs. Buildings go in the tab named by their "category" in GameData.txt; the lines are fixed:
        // pipe and road under Economy, wall under Defense. Military is first and the default.
        static readonly string[] BuildTabs = { "military", "economy", "defense" };
        static readonly string[] BuildTabNames = { "Military", "Economy", "Defense" };
        int buildTab;
        BuildingArchetype tabFollowedPlacing;
        LineKind? tabFollowedLine;
        const float TabH = 20f;

        static int TabOf(LineKind line) => line == LineKind.Wall ? 2 : 1;   // wall: Defense; pipe, road: Economy
        static int TabOf(BuildingArchetype b) { int i = System.Array.IndexOf(BuildTabs, b.Category); return i < 0 ? 1 : i; }

        /// <summary>The tiles on one tab: buildings (in data order), then that tab's lines.</summary>
        static void TabTiles(SimWorld world, int tab, List<BuildingArchetype> items, List<LineKind> lines)
        {
            items.Clear(); lines.Clear();
            foreach (var b in world.Data.Buildings) if (b.Buildable && TabOf(b) == tab) items.Add(b);
            for (int l = 0; l < 3; l++) if (TabOf((LineKind)l) == tab) lines.Add((LineKind)l);
        }

        readonly List<BuildingArchetype> tabItems = new List<BuildingArchetype>();
        readonly List<LineKind> tabLines = new List<LineKind>();

        void WorkerTray(SimWorld world)
        {
            // A hotkey (or anything else) starting a placement or line flips to the tab that holds it.
            var mode = selection.CurrentMode;
            if (mode == SelectionController.Mode.PlaceBuilding && selection.Placing != null)
            {
                if (selection.Placing != tabFollowedPlacing) { buildTab = TabOf(selection.Placing); tabFollowedPlacing = selection.Placing; }
            }
            else tabFollowedPlacing = null;
            if (mode == SelectionController.Mode.PipeStart || mode == SelectionController.Mode.PipeEnd)
            {
                if (tabFollowedLine != selection.Laying) { buildTab = TabOf(selection.Laying); tabFollowedLine = selection.Laying; }
            }
            else tabFollowedLine = null;

            // Size the panel for the fullest tab so it doesn't jump around when switching.
            int most = 1;
            for (int t = 0; t < BuildTabs.Length; t++) { TabTiles(world, t, tabItems, tabLines); most = Mathf.Max(most, tabItems.Count + tabLines.Count); }
            TabTiles(world, buildTab, tabItems, tabLines);
            var items = tabItems;
            int tiles = items.Count + tabLines.Count;
            int cols = Mathf.Min(TrayColumns, most), rows = (most + cols - 1) / cols;
            float cellW = PicTile + 16f;                 // room for the name under each picture
            float gridW = cols * cellW + (cols - 1) * TileGap;
            float width = Mathf.Max(gridW, 404f) + 2f * TrayPad;
            float height = TrayPad + HeaderTile + 6f + TabH + 4f + rows * (PicTile + PicName + TileGap) + 2f + 24f + TrayPad;
            bottomPanel = new Rect((Screen.width - width) / 2f, Screen.height - height - 8f, width, height);
            Box(bottomPanel);
            Swatch(new Rect(bottomPanel.x, bottomPanel.y, bottomPanel.width, 2f), new Color(0.55f, 0.5f, 0.38f, 0.9f));

            float x0 = bottomPanel.x + TrayPad, y = bottomPanel.y + TrayPad, inner = width - 2f * TrayPad;

            // Header: the selected units as pictures, and their cargo as a thin bar.
            var workers = selection.Workers();
            var units = SelectedUnits(world);
            PortraitStrip(new Rect(x0, y, inner * 0.62f, HeaderTile), units, HeaderTile, 1);
            int cargo = 0, capacity = 0;
            ResourceType kind = null;
            foreach (int id in workers)
                if (world.TryGetUnit(id, out var w))
                {
                    var r = w.CargoType ?? FirstHarvested(w);
                    kind = kind ?? r;
                    cargo += w.Cargo;
                    capacity += Capacity(w, r);
                }
            var bar = new Rect(x0 + inner * 0.65f, y + HeaderTile / 2f - 4f, inner * 0.35f - 56f, 8f);
            Swatch(bar, new Color(0f, 0f, 0f, 0.6f));
            if (kind != null && capacity > 0)
                Swatch(new Rect(bar.x + 1f, bar.y + 1f, (bar.width - 2f) * Mathf.Clamp01(cargo / (float)capacity), bar.height - 2f), new Color(kind.R, kind.G, kind.B));
            GUI.Label(new Rect(bar.xMax + 6f, bar.y - 6f, 50f, 20f), cargo + "/" + capacity, small);
            y += HeaderTile + 6f;

            // Tabs.
            float tabW = (inner - (BuildTabs.Length - 1) * TileGap) / BuildTabs.Length;
            for (int t = 0; t < BuildTabs.Length; t++)
            {
                var tr = new Rect(x0 + t * (tabW + TileGap), y, tabW, TabH);
                bool on = t == buildTab;
                if (on) Swatch(tr, new Color(0.55f, 0.5f, 0.38f, 0.55f));
                GUI.color = on ? Color.white : new Color(1f, 1f, 1f, 0.6f);
                if (GUI.Button(tr, BuildTabNames[t], orderButton) && !on) { buildTab = t; GameAudio.PlayUi(UiSound.Click); }
                GUI.color = Color.white;
                if (on) Swatch(new Rect(tr.x, tr.yMax - 2f, tr.width, 2f), new Color(0.95f, 0.82f, 0.45f));
            }
            y += TabH + 4f;

            // Build tiles.
            float gx = x0 + (inner - gridW) / 2f;
            for (int i = 0; i < tiles; i++)
            {
                var cell = new Rect(gx + (i % cols) * (cellW + TileGap), y + (i / cols) * (PicTile + PicName + TileGap), cellW, PicTile + PicName);
                var r = new Rect(cell.x + (cellW - PicTile) / 2f, cell.y, PicTile, PicTile);
                if (i < items.Count)
                {
                    var b = items[i];
                    bool unlocked = b.Requires == null || world.HasFinished(driver.LocalPlayer, b.Requires);
                    string grants = "";
                    foreach (var up in b.Grants) grants += "\n<color=#c8ff6a>Gives its network's units " + up.Name + ": " + up.Description + ".</color>";
                    if (grants.Length > 0) grants += "\nNew units get it as they roll out; older ones pick it up at a Command HQ or Repair bay on the same network.";
                    if (b.BuiltOn != null) grants += "\nBuilt on a " + b.BuiltOn.Name.ToLowerInvariant() + ".";
                    string tip = "<b>" + b.Name + "</b>   " + CostText(world.Data, b.Cost) + "\n" +
                                 (unlocked ? PowerText(b) : "<color=#ff9a80>Needs a " + b.Requires.Name.ToLowerInvariant() + " first.</color>") + grants +
                                 (b.Gate ? "\nNo pipe needed. Paid from the scavenger's load (a full load covers it)."
                                         : "\nPaid for once its pipe is laid. Hold Alt while placing for no pipe.");
                    if (PicTile_(r, UnitPortraits.Get(b, driver.LocalPlayer, world), ControlScheme.BuildingHotkeys ? b.Hotkey : "", b.Name, tip, unlocked))
                        selection.BeginPlacement(b);
                }
                else
                {
                    // Lines: pipe, road, wall - click where it starts, then where it ends.
                    var line = tabLines[i - items.Count];
                    var per = world.LineCost(line, 1);
                    string cost = line == LineKind.Wall ? world.WallTileCost + " scrap/tile" : per.IsFree ? "free" : CostText(world.Data, per) + "/tile";
                    string key = line == LineKind.Road ? "O" : line == LineKind.Wall ? "L" : "P";
                    string name = line == LineKind.Road ? "Road" : line == LineKind.Wall ? "Wall" : "Pipe";
                    string what = line == LineKind.Road ? "Ground units move " + Mathf.RoundToInt((world.Data.Roads.Speed.ToFloat() - 1f) * 100f) + "% faster on it. Neutral once laid."
                                : line == LineKind.Wall ? "Blocks ground units (aircraft fly over). Paid from the scavengers' own loads: they fetch scrap if they have none. Neutral once built; attack it with F."
                                : "Joins buildings into a network that shares power and stored resources. Neutral once laid.";
                    if (PicTile_(r, UnitPortraits.GetLine((int)line), key, name, "<b>" + name + "</b>   " + cost + "\n" + what, true)) selection.BeginLine(line);
                }
            }
            y += rows * (PicTile + PicName + TileGap) + 2f;

            // Orders.
            string[] names = { ControlScheme.Tag(ControlScheme.AttackMove) + "Attack-move", ControlScheme.Tag(ControlScheme.Hold) + "Hold",
                               ControlScheme.Tag(ControlScheme.Stop) + "Stop", ControlScheme.Tag(ControlScheme.Repair) + "Repair" };
            float bw = (inner - 3f * TileGap) / 4f;
            for (int i = 0; i < 4; i++)
            {
                var r = new Rect(x0 + i * (bw + TileGap), y, bw, 24f);
                if (!GUI.Button(r, names[i], orderButton)) continue;
                GameAudio.PlayUi(UiSound.Click);
                if (i == 0) selection.BeginAttackMove();
                else if (i == 1) selection.HoldSelected();
                else if (i == 2) selection.StopSelected();
                else selection.BeginRepair();
            }

            DrawTooltip();
        }

        /// <summary>One build tile: hotkey in the corner, the name, and the cost along the bottom.</summary>
        bool Tile(Rect r, string hotkey, string name, string cost, string tip, bool enabled)
        {
            GUI.enabled = enabled;
            bool clicked = GUI.Button(r, new GUIContent("", tip), tileStyle);
            if (clicked) GameAudio.PlayUi(UiSound.Click);
            GUI.enabled = true;
            float a = enabled ? 1f : 0.4f;
            GUI.color = new Color(1f, 1f, 1f, a);
            if (hotkey.Length > 0) GUI.Label(new Rect(r.x + 4f, r.y + 2f, 20f, 14f), hotkey, hotkeyStyle);
            GUI.Label(new Rect(r.x + 2f, r.y + 10f, r.width - 4f, 28f), name, tileName);
            GUI.Label(new Rect(r.x + 2f, r.yMax - 16f, r.width - 4f, 14f), cost, tileCost);
            GUI.color = Color.white;
            return clicked;
        }

        /// <summary>Selected fighting units: their pictures, stats when it's just one, upgrades, and the order buttons.</summary>
        void ArmyPanel(SimWorld world)
        {
            var units = SelectedUnits(world);
            bool single = units.Count == 1;
            bool upgrades = false; // upgrades are per unit now: a single unit's panel lists them

            float maxWidth = Screen.width - 2f * (MinimapHUD.Size + 24f);
            float width = single ? Mathf.Min(620f, maxWidth) : Mathf.Clamp(units.Count * (ArmyTile + 3f) + 2f * TrayPad, 404f + 2f * TrayPad, Mathf.Min(820f, maxWidth));
            float inner = width - 2f * TrayPad;
            int rows = PortraitRows(units.Count, inner, ArmyTile, 2);
            float statsH = single ? 82f : 0f;
            float height = TrayPad + rows * (ArmyTile + 3f) + 4f + statsH + (upgrades ? 18f : 0f) + 26f + TrayPad;
            bottomPanel = new Rect((Screen.width - width) / 2f, Screen.height - height - 8f, width, height);
            Box(bottomPanel);
            Swatch(new Rect(bottomPanel.x, bottomPanel.y, bottomPanel.width, 2f), new Color(0.55f, 0.5f, 0.38f, 0.9f));

            float x0 = bottomPanel.x + TrayPad, y = bottomPanel.y + TrayPad;
            if (single)
            {
                // One unit: its picture with the name and stats beside it.
                PortraitTile(new Rect(x0, y, ArmyTile, ArmyTile), units[0]);
                GUILayout.BeginArea(new Rect(x0 + ArmyTile + 10f, y - 2f, inner - ArmyTile - 10f, ArmyTile + statsH));
                GUILayout.Label(units[0].Type.Name, bold);
                UnitStats(world, units[0]);
                GUILayout.EndArea();
            }
            else PortraitStrip(new Rect(x0, y, inner, rows * (ArmyTile + 3f)), units, ArmyTile, 2);
            y += rows * (ArmyTile + 3f) + 4f + statsH;

            if (upgrades)
            {
                GUI.Label(new Rect(x0, y, inner, 18f), "", small);
                y += 18f;
            }

            string[] names = { ControlScheme.Tag(ControlScheme.AttackMove) + "Attack-move", "[F] Attack", ControlScheme.Tag(ControlScheme.Hold) + "Hold",
                               ControlScheme.Tag(ControlScheme.Stop) + "Stop" };
            float bw = (inner - 3f * TileGap) / 4f;
            for (int i = 0; i < 4; i++)
            {
                if (!GUI.Button(new Rect(x0 + i * (bw + TileGap), y, bw, 24f), names[i], orderButton)) continue;
                if (i == 0) selection.BeginAttackMove();
                else if (i == 1) selection.BeginAttack();
                else if (i == 2) selection.HoldSelected();
                else selection.StopSelected();
            }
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
            if (b.IsComplete) HealthLine(b.Hp, b.Type.Hp, "   armor " + b.Type.Armor.ToFloat().ToString("0.#") +
                                         (b.Hp < b.Type.Hp ? "   - damaged: select scavengers, " + ControlScheme.Tag(ControlScheme.Repair).Trim() + " and click it to repair" : ""));
            GUILayout.Label(StatusText(world, b), small);
            if (selection.HasCancellableSite)
            {
                int dumped = b.Dumped != null ? b.Dumped[world.Data.Resource("scrap").Index] : 0;
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("[C] Cancel construction", button, GUILayout.Width(170f), GUILayout.Height(24f))) { GameAudio.PlayUi(UiSound.Click); selection.CancelConstruction(); }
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
                sb.Append("Power ").Append(net.Supply).Append(" / ").Append(net.Demand);
                sb.Append("   (").Append(net.Buildings.Count).Append(net.Buildings.Count == 1 ? " building)" : " buildings)");
                GUILayout.Label(sb.ToString(), small);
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
            GUILayout.Label("<color=#ff7a66>Enemy</color> " + u.Type.Name + "   <size=11>(player " + u.Owner + ")</size>", bold);
            UnitStats(world, u);
        }

        /// <summary>"Health 450 / 600" with a bar, and an optional note after it.</summary>
        void HealthLine(Fix current, Fix maximum, string note)
        {
            float hp = Mathf.Max(0f, current.ToFloat()), max = maximum.ToFloat();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Health " + Mathf.CeilToInt(hp) + " / " + Mathf.RoundToInt(max), label, GUILayout.Width(140f));
            var bar = GUILayoutUtility.GetRect(220f, 12f, GUILayout.Width(220f));
            bar.y += 5f;
            Swatch(bar, new Color(0f, 0f, 0f, 0.6f));
            float f = max > 0f ? hp / max : 0f;
            Swatch(new Rect(bar.x + 1f, bar.y + 1f, (bar.width - 2f) * f, bar.height - 2f), Color.Lerp(new Color(0.9f, 0.3f, 0.25f), new Color(0.45f, 0.85f, 0.4f), f));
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

        /// <summary>A wreck or gas deposit: what it holds, how much is left, and who's working it.</summary>
        void NodePanel(SimWorld world)
        {
            if (!world.TryGetNode(selection.SelectedNode, out var node)) return;
            var r = node.Resource;
            GUILayout.Label(node.Type.Name, bold);

            if (r == null)
            {
                // A strategic site that yields nothing itself (an iron site): say what can go on it.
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
                        return gsb.Append(". New units roll out with it; older ones pick it up at a Command HQ or Repair bay on this network.").ToString();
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
            button = new GUIStyle(GUI.skin.button) { fontSize = 11, wordWrap = true, richText = true };
            center = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter };

            tileStyle = new GUIStyle(GUI.skin.button);
            tileStyle.normal.background = Flat(new Color(0.16f, 0.15f, 0.13f, 0.95f), new Color(0.38f, 0.35f, 0.28f));
            tileStyle.hover.background = Flat(new Color(0.26f, 0.24f, 0.19f, 0.98f), new Color(0.8f, 0.7f, 0.42f));
            tileStyle.active.background = Flat(new Color(0.34f, 0.31f, 0.22f, 1f), new Color(0.95f, 0.85f, 0.5f));
            tileStyle.border = new RectOffset(2, 2, 2, 2);
            tileName = new GUIStyle(label) { fontSize = 11, fontStyle = FontStyle.Bold, wordWrap = true, alignment = TextAnchor.MiddleCenter };
            tileCost = new GUIStyle(label) { fontSize = 10, alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Clip };
            tileCost.normal.textColor = new Color(0.85f, 0.75f, 0.5f);
            unitNameStyle = new GUIStyle(tileCost);
            unitNameStyle.normal.textColor = new Color(0.86f, 0.84f, 0.78f);
            hotkeyStyle = new GUIStyle(label) { fontSize = 10, fontStyle = FontStyle.Bold };
            hotkeyStyle.normal.textColor = new Color(1f, 0.85f, 0.35f);
            orderButton = new GUIStyle(tileStyle) { fontSize = 11, richText = true, alignment = TextAnchor.MiddleCenter };
            orderButton.normal.textColor = orderButton.hover.textColor = orderButton.active.textColor = new Color(0.9f, 0.88f, 0.82f);
            tooltipStyle = new GUIStyle(small) { padding = new RectOffset(8, 8, 6, 6) };
            sectionStyle = new GUIStyle(label) { fontSize = 10, fontStyle = FontStyle.Bold };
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

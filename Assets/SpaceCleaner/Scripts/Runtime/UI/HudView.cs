using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Prototype HUD drawn with Unity's immediate-mode GUI: no fonts, prefabs or UI packages to set up.
    /// Layout is authored for 1920×1080 and scaled to the screen. A proper UI arrives in M8.
    /// </summary>
    public sealed class HudView : MonoBehaviour
    {
        private const float RefHeight = 1080f;

        [SerializeField] private GameRoot root;
        [SerializeField, Tooltip("Seconds the controls hint stays on screen after start.")]
        private float controlsHintSeconds = 90f;

        private GUIStyle _label;
        private GUIStyle _labelBig;
        private GUIStyle _labelCenter;
        private GUIStyle _box;
        private GUIStyle _button;
        private GUIStyle _toggle;
        private GUIStyle _titleStyle;
        private Texture2D _white;
        private float _startTime;
        private bool _confirmNewGame;
        private float _fps;
        private int _shopTab;
        private string _journalSelected;
        private Vector2 _journalListScroll;
        private Vector2 _journalTextScroll;
        private Vector2 _endingScroll;
        private List<KeyValuePair<string, int>> _carriedSummary;
        private int _carriedSummaryFrame = -1;
        private object _endingScrollFor;

        public void Setup(GameRoot gameRoot) => root = gameRoot;

        private HudCanvas _canvas;

        /// <summary>A11: the uGUI in-game HUD (null in the IMGUI fallback).</summary>
        public HudCanvas Canvas => _canvas;

        private void Start()
        {
            _startTime = Time.unscaledTime;
            _white = Texture2D.whiteTexture;
            if (root != null)
            {
                _canvas = HudCanvas.Create(root, transform);
            }
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt > 0f)
            {
                _fps = Mathf.Lerp(_fps, 1f / dt, 0.05f);
            }

            if (root != null && root.TitleOpen)
            {
                _startTime = Time.unscaledTime; // the controls hint starts counting when the game does
            }

            if (root != null && !root.IsPaused && !root.TitleOpen)
            {
                _confirmNewGame = false;
            }
        }

        private void OnGUI()
        {
            if (root == null || root.Session == null)
            {
                return;
            }

            EnsureStyles();
            float scale = Screen.height / RefHeight;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            float width = Screen.width / scale;
            var s = root.Session;

            if (root.TitleOpen)
            {
                if (root.SettingsOpen)
                {
                    DrawSettings(width, true);
                }
                else
                {
                    DrawTitleScreen(width);
                    DrawMessages(width); // M11: "the save could not be loaded" must be seen before choosing
                }

                GUI.matrix = Matrix4x4.identity;
                return;
            }

            // A11: the in-game HUD (status, reticle/prompts, slots, tool status, messages, oxygen vignette,
            // context hints) is drawn by the uGUI HudCanvas; the IMGUI path stays as a fallback only.
            if (_canvas == null)
            {
                DrawOxygenVignette(s, width);
                DrawStatusPanel(s);
                DrawCrosshairAndPrompt(width);
                DrawMessages(width);
                bool modalLegacy = root.ShopOpen || root.NavigationOpen || root.IsPaused || root.JournalOpen || root.EndingOpen;
                if (!modalLegacy && !root.IsTraveling)
                {
                    DrawHotbar(s, width);
                    DrawToolStatus(s, width);
                }

                if (Time.unscaledTime - _startTime < controlsHintSeconds && !modalLegacy)
                {
                    GUI.Label(new Rect(20, RefHeight - 100, width - 40, 90), UiText.Controls, _label);
                }
            }

            DrawAutopilot(width);

            if (root.ShopOpen)
            {
                DrawShop(s, width);
            }

            if (root.NavigationOpen)
            {
                DrawNavigation(s, width);
            }

            if (root.InventoryOpen)
            {
                DrawInventory(s, width);
            }

            if (root.JournalOpen)
            {
                DrawJournal(s, width);
            }

            if (root.EndingOpen)
            {
                DrawEnding(s, width);
            }

            if (root.IsPaused)
            {
                if (root.SettingsOpen)
                {
                    DrawSettings(width, false);
                }
                else
                {
                    DrawPauseMenu(width);
                }
            }

            if (root.DebugOpen)
            {
                DrawDebug(s);
            }

            GUI.matrix = Matrix4x4.identity;
        }

        private void DrawStatusPanel(GameSession s)
        {
            bool drones = s.DroneCount > 0;
            int hazardSector = root.CurrentSector;
            var hazardDef = s.GetSectorHazards(hazardSector);
            bool radiation = s.RadiationDose > 0 || (hazardDef != null && hazardDef.RadiationPerSecond > 0);
            bool storms = hazardDef != null && hazardDef.HasStorms;
            var story = root.Story;
            bool journal = story != null && s.Story.Delivered.Count > 0;
            var panel = new Rect(20, 20, 470, 262 + (drones ? 30 : 0) + (radiation ? 36 : 0) + (storms ? 30 : 0) + (journal ? 30 : 0));
            GUI.Box(panel, GUIContent.none, _box);

            Color oxygenColor;
            switch (s.Oxygen.Status)
            {
                case OxygenStatus.Critical:
                case OxygenStatus.Depleted:
                    oxygenColor = Blink() ? new Color(1f, 0.2f, 0.2f) : new Color(0.6f, 0.1f, 0.1f);
                    break;
                case OxygenStatus.Warning:
                    oxygenColor = new Color(1f, 0.7f, 0.15f);
                    break;
                default:
                    oxygenColor = new Color(0.35f, 0.8f, 1f);
                    break;
            }

            // A8: header accent, icons for the four core resources (colour is never the only cue).
            GUI.DrawTexture(new Rect(panel.x + 14, panel.y + 2, 90, 3), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, UiTheme.Orange, 0f, 1.5f);
            Bar(new Rect(72, 35, 403, 28), (float)s.Oxygen.Fraction, oxygenColor, UiText.Oxygen(s.Oxygen.Current), UiTheme.IconOxygen);
            float cargo = s.Inventory.CapacityUnits > 0 ? (float)s.Inventory.UsedUnits / s.Inventory.CapacityUnits : 0f;
            Bar(new Rect(72, 72, 403, 28), cargo, s.Inventory.IsFull ? UiTheme.Orange : UiTheme.Green,
                UiText.Cargo(s.Inventory.UsedUnits, s.Inventory.CapacityUnits, s.CargoSpeedFactor), UiTheme.IconCargo);

            GUI.DrawTexture(new Rect(38, 112, 24, 24), UiTheme.IconCredits, ScaleMode.ScaleToFit, true, 0f, UiTheme.Yellow, 0f, 0f);
            GUI.Label(new Rect(72, 110, 403, 28), UiText.Credits(s.Wallet.Credits), _label);
            GUI.DrawTexture(new Rect(38, 142, 24, 24), UiTheme.IconFuel, ScaleMode.ScaleToFit, true, 0f, UiTheme.Cyan, 0f, 0f);
            GUI.Label(new Rect(72, 140, 403, 28), UiText.Fuel(s.Wallet.Fuel, s.Balance.FuelReturnTarget), _label);
            // M4: cleaning and wrecks of the sector the player is in (or where the capsule is parked).
            int sector = root.CurrentSector >= 0 ? root.CurrentSector : root.CapsulePlace >= 0 ? root.CapsulePlace : 0;
            var (_, wreckCount) = s.GetSectorWrecks(sector);
            GUI.Label(new Rect(35, 170, 440, 28), UiText.SectorCleaned(s.GetSectorName(sector), s.GetSectorCleanedFraction(sector)), _label);
            GUI.Label(new Rect(35, 200, 440, 28), UiText.Wrecks(s.DestroyedWreckCountIn(sector), wreckCount), _label);
            float y = 235f;
            if (drones)
            {
                GUI.Label(new Rect(35, y - 5, 440, 28), UiText.DroneStatus(s.BusyDroneCount, s.DroneCount, s.DronesCanWork, root.IsTraveling, s.DroneDeliveredUnits), _label);
                y += 30f;
            }

            if (radiation)
            {
                var radColor = s.RadiationWarning ? (Blink() ? new Color(0.9f, 1f, 0.2f) : new Color(0.5f, 0.6f, 0.1f)) : new Color(0.55f, 0.9f, 0.3f);
                Bar(new Rect(72, y - 3, 403, 28), (float)s.RadiationDose, radColor, UiText.Radiation(s.RadiationDose), UiTheme.IconRadiation);
                y += 36f;
            }

            if (storms)
            {
                var storm = s.GetStormState(hazardSector);
                GUI.color = storm.Phase == StormPhase.Active ? new Color(1f, 0.45f, 0.3f) : storm.Phase == StormPhase.Warning ? new Color(1f, 0.8f, 0.3f) : Color.white;
                GUI.Label(new Rect(35, y - 5, 440, 28), UiText.StormStatus(storm), _label);
                GUI.color = Color.white;
                y += 30f;
            }

            if (journal)
            {
                bool pending = story.PendingChoice != null;
                int unread = story.UnreadCount;
                GUI.color = pending || unread > 0 ? (Blink() ? new Color(1f, 0.85f, 0.35f) : new Color(1f, 0.7f, 0.2f)) : new Color(0.75f, 0.75f, 0.75f);
                GUI.Label(new Rect(35, y - 5, 440, 28), UiText.JournalStatus(unread, pending), _label);
                GUI.color = Color.white;
                y += 30f;
            }

            var zone = root.CurrentOxygenZone;
            if (zone != null)
            {
                GUI.color = new Color(0.5f, 0.9f, 1f);
                GUI.Label(new Rect(35, y, 440, 28), UiText.InZone(zone.Label), _label);
                GUI.color = Color.white;
            }
        }

        private void DrawCrosshairAndPrompt(float width)
        {
            float cx = width * 0.5f, cy = RefHeight * 0.5f;
            var target = root.Interactor != null ? root.Interactor.Target : null;
            // A8: reticle - quiet when idle, orange and slightly larger on an interactive target.
            GUI.color = target != null ? UiTheme.Orange : new Color(1f, 1f, 1f, 0.75f);
            float size = target != null ? 34f : 26f;
            GUI.DrawTexture(new Rect(cx - size * 0.5f, cy - size * 0.5f, size, size), target != null ? UiTheme.ReticleActive : UiTheme.Reticle);
            if (target != null)
            {
                GUI.DrawTexture(new Rect(cx - 3, cy - 3, 6, 6), UiTheme.Knob);
            }

            GUI.color = Color.white;

            if (target != null)
            {
                // M11: an attachment point in the aim shows its own prompt (and the cut bar) in this place; the
                // debris floating behind it gets the line below instead of being drawn over it.
                var point = root.Tools != null ? root.Tools.AimedPoint : null;
                bool pointPrompt = point != null && !root.Session.IsPointCut(point.WreckId, point.PointIndex);
                Shadowed(new Rect(cx - 400, pointPrompt ? cy + 108 : cy + 30, 800, 36), target.GetPrompt(root), _labelCenter);
            }
        }

        /// <summary>Tool slots 1–3 at the bottom centre; tools not bought yet are greyed out.</summary>
        private void DrawHotbar(GameSession s, float width)
        {
            var bar = GameSession.Hotbar;
            const float slotW = 170f, slotH = 54f, gap = 10f;
            float total = bar.Length * slotW + (bar.Length - 1) * gap;
            float x = width * 0.5f - total * 0.5f, y = RefHeight - 160f;
            for (int i = 0; i < bar.Length; i++)
            {
                var tool = bar[i];
                var r = new Rect(x + i * (slotW + gap), y, slotW, slotH);
                bool owned = s.OwnsTool(tool);
                bool selected = s.SelectedTool == tool;
                // A8: themed slots, the selected one in safety orange with a raised look.
                GUI.color = Color.white;
                GUI.DrawTexture(selected ? new Rect(r.x, r.y - 6, r.width, r.height) : r, selected ? UiTheme.SlotSelected : UiTheme.Slot,
                    ScaleMode.StretchToFill, true, 0f, Color.white, Vector4.zero, new Vector4(8, 8, 8, 8));
                if (selected)
                {
                    r.y -= 6;
                }

                GUI.color = selected ? UiTheme.Orange * 0.4f + Color.white * 0.6f : owned ? UiTheme.Text : new Color(1f, 1f, 1f, 0.4f);
                string text = UiText.HotbarSlot(i + 1, tool) + (owned ? string.Empty : "  (" + UiText.ToolLocked + ")");
                GUI.Label(new Rect(r.x + 10, r.y, r.width - 12, r.height), text, _labelCenter);
            }

            GUI.color = Color.white;
        }

        /// <summary>Cutter: prompt and progress for the aimed attachment point. Magnet: what it is pulling.</summary>
        private void DrawToolStatus(GameSession s, float width)
        {
            var tools = root.Tools;
            if (tools == null)
            {
                return;
            }

            float cx = width * 0.5f, cy = RefHeight * 0.5f;
            var point = tools.AimedPoint;
            if (point != null && !s.IsPointCut(point.WreckId, point.PointIndex))
            {
                string prompt = s.SelectedTool == ToolKind.Cutter ? UiText.CutterCutPrompt
                    : s.OwnsTool(ToolKind.Cutter) ? UiText.CutterTakePrompt : UiText.CutterBuyPrompt;
                Shadowed(new Rect(cx - 400, cy + 30, 800, 36), prompt, _labelCenter);

                double progress = s.GetCutProgress(point.WreckId, point.PointIndex);
                if (s.SelectedTool == ToolKind.Cutter && progress > 0)
                {
                    double left = (1.0 - progress) * s.CutSecondsFor(point.WreckId);
                    Bar(new Rect(cx - 220, cy + 72, 440, 28), (float)progress, new Color(1f, 0.55f, 0.15f), UiText.CutProgress(progress, left));
                }
            }

            if (tools.IsMagnetActive)
            {
                GUI.color = new Color(0.5f, 0.85f, 1f, 0.8f);
                float ring = 46f + 6f * Mathf.Sin(Time.unscaledTime * 10f);
                GUI.DrawTexture(new Rect(cx - ring * 0.5f, cy - 1, ring, 2), _white);
                GUI.DrawTexture(new Rect(cx - 1, cy - ring * 0.5f, 2, ring), _white);
                GUI.color = Color.white;
                Shadowed(new Rect(cx - 400, cy + 110, 800, 34), UiText.MagnetStatus(tools.PulledCount), _labelCenter);
            }
        }

        private void DrawMessages(float width)
        {
            var msgs = root.Messages;
            float y = 30f;
            for (int i = 0; i < msgs.Count; i++)
            {
                GUI.color = msgs[i].Important ? new Color(1f, 0.85f, 0.4f) : Color.white;
                Shadowed(new Rect(width * 0.5f - 500, y, 1000, 34), msgs[i].Text, _labelCenter);
                y += 34f;
            }

            GUI.color = Color.white;
        }

        private void DrawOxygenVignette(GameSession s, float width)
        {
            if (s.Oxygen.Status != OxygenStatus.Critical || root.PlayerInOxygenZone)
            {
                return;
            }

            float pulse = 0.25f + 0.2f * Mathf.Sin(Time.unscaledTime * 6f);
            GUI.color = new Color(1f, 0f, 0f, pulse);
            const float t = 60f;
            GUI.DrawTexture(new Rect(0, 0, width, t), _white);
            GUI.DrawTexture(new Rect(0, RefHeight - t, width, t), _white);
            GUI.DrawTexture(new Rect(0, t, t, RefHeight - 2 * t), _white);
            GUI.DrawTexture(new Rect(width - t, t, t, RefHeight - 2 * t), _white);
            GUI.color = Color.white;
        }

        private void DrawInventory(GameSession s, float width)
        {
            var rect = new Rect(width * 0.5f - 300, 230, 600, 520);
            GUI.Box(rect, GUIContent.none, _box);
            GUILayout.BeginArea(new Rect(rect.x + 25, rect.y + 20, rect.width - 50, rect.height - 40));
            GUILayout.Label(UiText.InventoryTitle + "   " + UiText.Cargo(s.Inventory.UsedUnits, s.Inventory.CapacityUnits, s.CargoSpeedFactor), _labelBig);
            // M11: built once per frame, not for each of the several IMGUI events of the frame.
            if (_carriedSummaryFrame != Time.frameCount || _carriedSummary == null)
            {
                _carriedSummary = root.GetCarriedSummary();
                _carriedSummaryFrame = Time.frameCount;
            }

            var summary = _carriedSummary;
            if (summary.Count == 0)
            {
                GUILayout.Label(UiText.InventoryEmpty, _label);
            }

            foreach (var kv in summary)
            {
                GUILayout.Label("• " + kv.Key + " × " + kv.Value, _label);
            }

            GUILayout.Space(12);
            var owned = new System.Collections.Generic.List<string>();
            foreach (var tool in GameSession.Hotbar)
            {
                if (s.OwnsTool(tool))
                {
                    owned.Add(UiText.ToolName(tool));
                }
            }

            GUILayout.Label(UiText.ToolsTitle + ": " + string.Join(", ", owned), _label);
            GUILayout.Space(12);
            GUILayout.Label(UiText.UpgradesTitle, _labelBig);
            if (s.Upgrades.Owned.Count == 0)
            {
                GUILayout.Label(UiText.NoUpgrades, _label);
            }

            foreach (string id in s.Upgrades.Owned)
            {
                var def = s.Balance.FindUpgrade(id);
                GUILayout.Label("✓ " + (def != null ? def.DisplayName : id), _label);
            }

            var next = s.NextAvailableUpgrade();
            if (next != null)
            {
                GUILayout.Label(UiText.NextUpgradeHint(next.DisplayName, next.CostCredits), _label);
            }

            GUILayout.EndArea();
        }

        private void DrawAutopilot(float width)
        {
            if (!root.IsTraveling)
            {
                return;
            }

            var r = new Rect(width * 0.5f - 330, RefHeight - 190, 660, 34);
            Bar(r, root.TravelProgress, new Color(0.3f, 0.75f, 1f), UiText.AutopilotStatus(root.PlaceName(root.TravelTarget), root.TravelSecondsLeft));
        }

        private void DrawShop(GameSession s, float width)
        {
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(0, 0, width, RefHeight), _white);
            GUI.color = Color.white;

            var rect = new Rect(width * 0.5f - 480, 200, 960, 640);
            GUI.Box(rect, GUIContent.none, _box);
            GUILayout.BeginArea(new Rect(rect.x + 30, rect.y + 20, rect.width - 60, rect.height - 40));
            GUILayout.BeginHorizontal();
            GUILayout.Label(UiText.ShopTitle, _labelBig);
            GUILayout.FlexibleSpace();
            GUILayout.Label(UiText.Credits(s.Wallet.Credits), _labelBig);
            GUILayout.EndHorizontal();
            GUILayout.Space(8);

            GUILayout.BeginHorizontal();
            if (GUILayout.Toggle(_shopTab == 0, UiText.ShopTabSuit, _button, GUILayout.Height(44), GUILayout.Width(200)))
            {
                SetShopTab(0);
            }

            if (GUILayout.Toggle(_shopTab == 1, UiText.ShopTabTools, _button, GUILayout.Height(44), GUILayout.Width(200)))
            {
                SetShopTab(1);
            }

            if (GUILayout.Toggle(_shopTab == 2, UiText.ShopTabDrones, _button, GUILayout.Height(44), GUILayout.Width(200)))
            {
                SetShopTab(2);
            }

            if (GUILayout.Toggle(_shopTab == 3, UiText.ShopTabProtection, _button, GUILayout.Height(44), GUILayout.Width(200)))
            {
                SetShopTab(3);
            }

            GUILayout.EndHorizontal();
            GUILayout.Space(10);

            var branches = _shopTab == 1 ? GameSession.ToolShopBranches
                : _shopTab == 2 ? GameSession.DroneShopBranches
                : _shopTab == 3 ? GameSession.ProtectionShopBranches
                : GameSession.ShopBranches;
            foreach (var branch in branches)
            {
                bool toolsTab = IsTierBranch(branch);
                var offer = s.GetShopOffer(branch);
                GUILayout.BeginVertical(_box);
                GUILayout.BeginHorizontal();
                GUILayout.Label(UiText.BranchName(branch) + "   " + UiText.ShopLevel(offer.OwnedLevels, offer.TotalLevels), _labelBig);
                GUILayout.FlexibleSpace();
                string now = toolsTab ? UiText.ToolTierEffect(branch, CurrentTier(s, branch), s.Balance) : UiText.BranchEffect(branch, CurrentValue(s, branch));
                GUILayout.Label(UiText.ShopNow(now), _label, GUILayout.Width(380));
                GUILayout.EndHorizontal();

                GUILayout.BeginHorizontal();
                if (offer.IsComplete)
                {
                    GUILayout.Label(UiText.ShopMaxLevel, _label);
                }
                else
                {
                    var next = offer.Next;
                    double value = branch == UpgradeEffectKind.JetpackSpeedPercent ? next.EffectValue / 100.0 : next.EffectValue;
                    string effect = toolsTab ? UiText.ToolTierEffect(branch, (int)next.EffectValue, s.Balance) : UiText.BranchEffect(branch, value);
                    string line = next.DisplayName + " → " + effect;
                    if (!offer.Affordable)
                    {
                        line += "  (" + UiText.ShopNotEnough + ")";
                    }

                    GUILayout.Label(line, _label);
                    GUILayout.FlexibleSpace();
                    GUI.enabled = offer.Available && offer.Affordable;
                    if (GUILayout.Button(UiText.ShopBuy(next.CostCredits), _button, GUILayout.Width(280), GUILayout.Height(48)))
                    {
                        root.TryBuyBranch(branch);
                    }

                    GUI.enabled = true;
                }

                GUILayout.EndHorizontal();
                GUILayout.EndVertical();
                GUILayout.Space(10);
            }

            GUILayout.FlexibleSpace();
            DrawReturnHome(s);
            if (GUILayout.Button(UiText.ShopClose, _button, GUILayout.Height(52)))
            {
                root.SetShopOpen(false);
            }

            GUILayout.EndArea();
        }

        /// <summary>
        /// Switches the shop tab. The tabs have different numbers of rows, so the GUI pass is restarted
        /// (otherwise IMGUI reports a layout mismatch for the rest of this event).
        /// </summary>
        private void SetShopTab(int tab)
        {
            if (_shopTab != tab)
            {
                _shopTab = tab;
                GUIUtility.ExitGUI();
            }
        }

        /// <summary>M7: "return to Earth" row at the bottom of the ship terminal.</summary>
        private void DrawReturnHome(GameSession s)
        {
            var story = root.Story;
            if (story == null)
            {
                return;
            }

            GUILayout.BeginHorizontal(_box);
            if (story.CanReturnHome)
            {
                GUILayout.Label(UiText.ReturnHomeHint, _label);
                GUILayout.FlexibleSpace();
                GUI.color = new Color(0.6f, 1f, 0.6f);
                if (GUILayout.Button(UiText.ReturnHomeButton, _button, GUILayout.Width(380), GUILayout.Height(48)))
                {
                    root.ReturnHome();
                    GUI.color = Color.white;
                    GUIUtility.ExitGUI(); // the ending screen replaces this window: restart the GUI pass
                }

                GUI.color = Color.white;
            }
            else
            {
                GUILayout.Label(UiText.ReturnHomeLocked(s.Wallet.Fuel, s.Balance.FuelReturnTarget), _label);
            }

            GUILayout.EndHorizontal();
            GUILayout.Space(8);
        }

        /// <summary>M7: journal window (J): message list on the left, the text and answers on the right.</summary>
        private void DrawJournal(GameSession s, float width)
        {
            var story = root.Story;
            if (story == null)
            {
                return;
            }

            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(new Rect(0, 0, width, RefHeight), _white);
            GUI.color = Color.white;
            var rect = new Rect(width * 0.5f - 640, 120, 1280, 840);
            GUI.Box(rect, GUIContent.none, _box);
            GUILayout.BeginArea(new Rect(rect.x + 30, rect.y + 20, rect.width - 60, rect.height - 40));
            GUILayout.BeginHorizontal();
            GUILayout.Label(UiText.JournalTitle, _labelBig);
            GUILayout.FlexibleSpace();
            GUILayout.Label(UiText.SecretsProgress(story.SecretsFound, story.SecretsTotal), _label, GUILayout.Width(320));
            GUILayout.EndHorizontal();
            GUILayout.Space(8);

            var delivered = s.Story.Delivered;
            if (delivered.Count == 0)
            {
                GUILayout.Label(UiText.JournalEmpty, _label);
            }
            else
            {
                // Default selection: the message waiting for an answer, else the newest one.
                if (_journalSelected == null || !s.Story.IsDelivered(_journalSelected))
                {
                    var pending = story.PendingChoice;
                    _journalSelected = pending != null ? pending.Id : delivered[delivered.Count - 1];
                }

                GUILayout.BeginHorizontal();
                _journalListScroll = GUILayout.BeginScrollView(_journalListScroll, GUILayout.Width(440), GUILayout.Height(660));
                for (int i = delivered.Count - 1; i >= 0; i--)
                {
                    var m = story.Database.FindMessage(delivered[i]);
                    if (m == null)
                    {
                        continue;
                    }

                    bool unread = !s.Story.Read.Contains(m.Id);
                    bool waiting = m.HasChoice && !s.Story.Choices.ContainsKey(m.Id);
                    GUI.color = waiting ? new Color(1f, 0.8f, 0.3f) : unread ? Color.white : new Color(0.7f, 0.7f, 0.7f);
                    if (GUILayout.Toggle(_journalSelected == m.Id, UiText.JournalEntry(m, unread || waiting), _button, GUILayout.Height(44)))
                    {
                        if (_journalSelected != m.Id)
                        {
                            _journalTextScroll = Vector2.zero;
                            _journalSelected = m.Id;
                            GUI.color = Color.white;
                            GUIUtility.ExitGUI(); // the right pane changes its controls: restart the GUI pass
                        }
                    }
                }

                GUI.color = Color.white;
                GUILayout.EndScrollView();
                GUILayout.Space(16);
                GUILayout.BeginVertical(_box, GUILayout.Height(660));
                DrawJournalMessage(story, s.Story, story.Database.FindMessage(_journalSelected));
                GUILayout.EndVertical();
                GUILayout.EndHorizontal();
            }

            GUILayout.FlexibleSpace();
            if (GUILayout.Button(UiText.JournalClose, _button, GUILayout.Height(52)))
            {
                root.SetJournalOpen(false);
            }

            GUILayout.EndArea();
        }

        private void DrawJournalMessage(StoryDirector story, StoryState state, StoryMessage m)
        {
            if (m == null)
            {
                return;
            }

            // Reading happens on open; answers are recorded by Choose.
            if (!m.HasChoice)
            {
                root.MarkStoryRead(m.Id);
            }

            if (!string.IsNullOrEmpty(m.Title))
            {
                GUILayout.Label(m.Title, _labelBig);
            }

            GUI.color = new Color(0.6f, 0.85f, 1f);
            GUILayout.Label(UiText.JournalFrom(m), _label);
            GUI.color = Color.white;
            GUILayout.Space(6);
            _journalTextScroll = GUILayout.BeginScrollView(_journalTextScroll, GUILayout.ExpandHeight(true));
            GUILayout.Label(m.Text, _label);
            GUILayout.EndScrollView();
            if (!m.HasChoice)
            {
                return;
            }

            GUILayout.Space(8);
            if (state.Choices.TryGetValue(m.Id, out string chosen))
            {
                var option = m.Options.Find(o => o.Id == chosen);
                GUI.color = new Color(0.6f, 1f, 0.6f);
                GUILayout.Label(UiText.JournalChosen(option != null ? option.Text : chosen), _label);
                GUI.color = Color.white;
                return;
            }

            GUILayout.Label(UiText.JournalAnswer + "  (" + UiText.JournalChoiceFinal + ")", _label);
            foreach (var option in m.Options)
            {
                if (GUILayout.Button(option.Text, _button, GUILayout.MinHeight(46)))
                {
                    root.ChooseStoryOption(m.Id, option.Id);
                }
            }
        }

        /// <summary>M7: the ending screen after "return to Earth".</summary>
        private void DrawEnding(GameSession s, float width)
        {
            var ending = root.ShownEnding;
            var story = root.Story;
            GUI.color = new Color(0f, 0f, 0.02f, 0.92f);
            GUI.DrawTexture(new Rect(0, 0, width, RefHeight), _white);
            GUI.color = Color.white;
            var rect = new Rect(width * 0.5f - 560, 110, 1120, 860);
            GUILayout.BeginArea(rect);
            GUI.color = new Color(1f, 0.85f, 0.45f);
            GUILayout.Label(UiText.EndingTitle, _labelCenter);
            GUI.color = Color.white;
            GUILayout.Label(ending.Title, _labelBig);
            GUILayout.Space(12);
            // M11: own scroll position, starting at the top for every ending (it used to share the journal's).
            if (!ReferenceEquals(_endingScrollFor, ending))
            {
                _endingScrollFor = ending;
                _endingScroll = Vector2.zero;
            }

            _endingScroll = GUILayout.BeginScrollView(_endingScroll, GUILayout.Height(430));
            GUILayout.Label(ending.Text, _label);
            GUILayout.EndScrollView();
            GUILayout.Space(16);
            int seen = s.Story.EndingsSeen.Count + (s.Story.EndingsSeen.Contains(ending.Id) ? 0 : 1);
            GUI.color = new Color(0.75f, 0.85f, 1f);
            GUILayout.Label(UiText.EndingStats(s, story.SecretsFound, story.SecretsTotal, seen, story.Database.Endings.Count), _label);
            GUI.color = Color.white;
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(UiText.EndingContinue, _button, GUILayout.Height(56)))
            {
                root.CloseEnding();
            }

            GUILayout.EndArea();
        }

        /// <summary>Flight map of the pilot console: the ship and every sector, open or with its requirement.</summary>
        private void DrawNavigation(GameSession s, float width)
        {
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(0, 0, width, RefHeight), _white);
            GUI.color = Color.white;

            float height = Mathf.Min(RefHeight - 120f, 250f + 118f * (s.SectorCount + 1));
            var rect = new Rect(width * 0.5f - 520, (RefHeight - height) * 0.5f, 1040, height);
            GUI.Box(rect, GUIContent.none, _box);
            GUILayout.BeginArea(new Rect(rect.x + 30, rect.y + 20, rect.width - 60, rect.height - 40));
            GUILayout.Label(UiText.NavigationTitle, _labelBig);
            GUILayout.Space(8);

            NavigationRow(GameRoot.ShipDestination, UiText.ShipName, UiText.NavigationShipNote, null, new Color(0.75f, 0.85f, 1f));
            for (int k = 0; k < s.SectorCount; k++)
            {
                string info = UiText.NavigationSector(s.GetSectorName(k), s.GetSectorCleanedFraction(k), s.GetSectorTotalUnits(k));
                string locked = s.IsSectorUnlocked(k)
                    ? null
                    : UiText.NavigationLocked(s.GetSectorName(k - 1), s.GetUnlockFraction(k), s.GetSectorCleanedFraction(k - 1));
                var layout = s.GetSectorLayout(k);
                var tint = layout != null ? new Color(layout.Definition.TintR, layout.Definition.TintG, layout.Definition.TintB) : new Color(1f, 0.8f, 0.5f);
                NavigationRow(k, s.GetSectorName(k), info, locked, tint);
            }

            GUILayout.FlexibleSpace();
            GUILayout.Label(UiText.NavigationTotal(s.CleanedFraction), _label);
            if (GUILayout.Button(UiText.NavigationClose, _button, GUILayout.Height(52)))
            {
                root.SetNavigationOpen(false);
            }

            GUILayout.EndArea();
        }

        private void NavigationRow(int target, string name, string info, string locked, Color tint)
        {
            GUILayout.BeginVertical(_box);
            GUILayout.BeginHorizontal();
            GUI.color = locked == null ? tint : new Color(0.6f, 0.6f, 0.65f);
            GUILayout.Label("● " + name, _labelBig);
            GUI.color = Color.white;
            GUILayout.FlexibleSpace();
            if (root.CapsulePlace == target)
            {
                GUILayout.Label(UiText.NavigationHere, _label, GUILayout.Width(300));
            }
            else
            {
                GUILayout.Label(UiText.NavigationDistance(root.DistanceTo(target)), _label, GUILayout.Width(110));
                GUI.enabled = root.CanFlyTo(target);
                if (GUILayout.Button(UiText.NavigationFly(root.EstimateTravelSeconds(target)), _button, GUILayout.Width(260), GUILayout.Height(46)))
                {
                    root.StartAutopilotTo(target);
                    GUI.enabled = true;
                    // M11: the capsule place changed inside this event, so this row and the "here" row now
                    // have other controls than in the Layout pass: restart the GUI pass ("Getting control N's position…").
                    GUIUtility.ExitGUI();
                }

                GUI.enabled = true;
            }

            GUILayout.EndHorizontal();
            GUILayout.Label(locked ?? info, _label);
            GUILayout.EndVertical();
            GUILayout.Space(6);
        }

        private static int CurrentTier(GameSession s, UpgradeEffectKind branch)
            => branch == UpgradeEffectKind.MagnetTier ? s.MagnetTier
                : branch == UpgradeEffectKind.CutterTier ? s.CutterTier
                : branch == UpgradeEffectKind.DroneTier ? s.DroneTier
                : branch == UpgradeEffectKind.RadiationShieldTier ? s.RadiationShieldTier
                : branch == UpgradeEffectKind.ArmorTier ? s.ArmorTier
                : branch == UpgradeEffectKind.FlashlightTier ? s.FlashlightTier : 0;

        private static bool IsTierBranch(UpgradeEffectKind branch)
            => branch == UpgradeEffectKind.MagnetTier || branch == UpgradeEffectKind.CutterTier || branch == UpgradeEffectKind.DroneTier
               || branch == UpgradeEffectKind.RadiationShieldTier || branch == UpgradeEffectKind.ArmorTier || branch == UpgradeEffectKind.FlashlightTier;

        private static double CurrentValue(GameSession s, UpgradeEffectKind branch)
        {
            switch (branch)
            {
                case UpgradeEffectKind.InventoryCapacity: return s.Inventory.CapacityUnits;
                case UpgradeEffectKind.OxygenCapacity: return s.Oxygen.Capacity;
                case UpgradeEffectKind.JetpackSpeedPercent: return s.JetpackSpeedMultiplier;
                case UpgradeEffectKind.DroneCount: return s.DroneCount;
                default: return 0;
            }
        }

        private void DrawPauseMenu(float width)
        {
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(new Rect(0, 0, width, RefHeight), _white);
            GUI.color = Color.white;

            var rect = new Rect(width * 0.5f - 280, 230, 560, 580);
            GUI.Box(rect, GUIContent.none, _box);
            GUILayout.BeginArea(new Rect(rect.x + 30, rect.y + 25, rect.width - 60, rect.height - 50));
            GUILayout.Label(UiText.Paused, _labelBig);
            GUILayout.Space(10);
            if (GUILayout.Button(UiText.Resume, _button, GUILayout.Height(54)))
            {
                root.SetPaused(false);
            }

            if (GUILayout.Button(UiText.SaveGame, _button, GUILayout.Height(54)))
            {
                root.SaveNow(announce: true);
            }

            if (GUILayout.Button(UiText.TitleSettings, _button, GUILayout.Height(54)))
            {
                root.SetSettingsOpen(true);
            }

            if (GUILayout.Button(_confirmNewGame ? UiText.ConfirmNewGame : UiText.NewGame, _button, GUILayout.Height(54)))
            {
                if (_confirmNewGame)
                {
                    _confirmNewGame = false;
                    root.StartNewGame();
                }
                else
                {
                    _confirmNewGame = true;
                }
            }

            if (GUILayout.Button(UiText.Quit, _button, GUILayout.Height(54)))
            {
                root.QuitGame();
            }

            GUILayout.Space(14);
            GUILayout.Label(UiText.Controls, _label);
            GUILayout.EndArea();
            GUI.Label(new Rect(width * 0.5f - 280, 820, 560, 30), UiText.Title, _labelCenter);
        }

        /// <summary>M8: title screen over the frozen world (the Earth and the capsule stay visible behind it).</summary>
        private void DrawTitleScreen(float width)
        {
            // A8: the world stays visible behind a top/bottom gradient instead of a flat dim.
            GUI.color = new Color(0f, 0.01f, 0.03f, 0.35f);
            GUI.DrawTexture(new Rect(0, 0, width, RefHeight), _white);
            GUI.color = new Color(0.01f, 0.015f, 0.03f, 0.85f);
            GUI.DrawTexture(new Rect(0, RefHeight * 0.55f, width, RefHeight * 0.45f), UiTheme.Gradient, ScaleMode.StretchToFill);
            GUI.color = Color.white;

            // Two-tone logo after the approved art board: SPACE in off-white, CLEANER in safety orange.
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.Label(new Rect(4, 134, width, 110), "SPACE", _titleStyle);
            GUI.Label(new Rect(4, 224, width, 110), "CLEANER", _titleStyle);
            GUI.color = UiTheme.Text;
            GUI.Label(new Rect(0, 130, width, 110), "SPACE", _titleStyle);
            GUI.color = UiTheme.Orange;
            GUI.Label(new Rect(0, 220, width, 110), "CLEANER", _titleStyle);
            GUI.DrawTexture(new Rect(width * 0.5f - 160, 334, 320, 3), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, UiTheme.Orange, 0f, 1.5f);
            GUI.color = new Color(0.85f, 0.88f, 0.92f);
            Shadowed(new Rect(0, 342, width, 40), UiText.TitleTagline, _labelCenter);
            GUI.color = Color.white;

            var area = new Rect(width * 0.5f - 240, 410, 480, 420);
            GUILayout.BeginArea(area);
            if (root.LoadedFromSave && GUILayout.Button(UiText.TitleContinue, _button, GUILayout.Height(60)))
            {
                root.CloseTitle();
            }

            string newGame = root.LoadedFromSave ? (_confirmNewGame ? UiText.ConfirmNewGame : UiText.NewGame) : UiText.TitleNewGame;
            if (GUILayout.Button(newGame, _button, GUILayout.Height(60)))
            {
                if (!root.LoadedFromSave)
                {
                    root.CloseTitle();
                }
                else if (_confirmNewGame)
                {
                    _confirmNewGame = false;
                    root.StartNewGame();
                }
                else
                {
                    _confirmNewGame = true;
                }
            }

            if (GUILayout.Button(UiText.TitleSettings, _button, GUILayout.Height(60)))
            {
                _confirmNewGame = false;
                root.SetSettingsOpen(true);
            }

            if (GUILayout.Button(UiText.Quit, _button, GUILayout.Height(60)))
            {
                root.QuitGame();
            }

            GUILayout.EndArea();
            GUI.color = new Color(1f, 1f, 1f, 0.5f);
            GUI.Label(new Rect(20, RefHeight - 44, width - 40, 34), UiText.Title + "   v" + Application.version, _label);
            GUI.color = Color.white;
        }

        /// <summary>M8: settings window (volumes, mouse, field of view, fullscreen, language).</summary>
        private void DrawSettings(float width, bool fromTitle)
        {
            GUI.color = new Color(0f, 0f, 0f, fromTitle ? 0.75f : 0.6f);
            GUI.DrawTexture(new Rect(0, 0, width, RefHeight), _white);
            GUI.color = Color.white;

            var rect = new Rect(width * 0.5f - 420, 140, 840, 800);
            GUI.Box(rect, GUIContent.none, _box);
            GUILayout.BeginArea(new Rect(rect.x + 30, rect.y + 20, rect.width - 60, rect.height - 40));
            GUILayout.Label(UiText.SettingsTitle, _labelBig);
            GUILayout.Space(10);

            GameSettings.MasterVolume = SliderRow(UiText.SettingsMaster, GameSettings.MasterVolume, 0f, 1f, UiText.SettingsValuePercent(GameSettings.MasterVolume));
            GameSettings.MusicVolume = SliderRow(UiText.SettingsMusic, GameSettings.MusicVolume, 0f, 1f, UiText.SettingsValuePercent(GameSettings.MusicVolume));
            GameSettings.EffectsVolume = SliderRow(UiText.SettingsEffects, GameSettings.EffectsVolume, 0f, 1f, UiText.SettingsValuePercent(GameSettings.EffectsVolume));
            GameSettings.MouseScale = SliderRow(UiText.SettingsMouse, GameSettings.MouseScale, GameSettings.MinMouseScale, GameSettings.MaxMouseScale, UiText.SettingsValueScale(GameSettings.MouseScale));
            GameSettings.FieldOfView = Mathf.Round(SliderRow(UiText.SettingsFov, GameSettings.FieldOfView, GameSettings.MinFov, GameSettings.MaxFov, UiText.SettingsValueDegrees(GameSettings.FieldOfView)));

            GUILayout.Space(6);
            GameSettings.InvertY = GUILayout.Toggle(GameSettings.InvertY, "  " + UiText.SettingsInvertY, _toggle, GUILayout.Height(40));
            bool full = GUILayout.Toggle(Screen.fullScreen, "  " + UiText.SettingsFullscreen, _toggle, GUILayout.Height(40));
            if (full != Screen.fullScreen)
            {
                Screen.fullScreen = full;
            }

            GUILayout.Space(10);
            GUILayout.BeginHorizontal();
            GUILayout.Label(UiText.SettingsLanguage, _label, GUILayout.Width(320));
            foreach (GameLanguage language in new[] { GameLanguage.Russian, GameLanguage.English })
            {
                if (GUILayout.Toggle(GameSettings.Language == language, UiText.LanguageName(language), _button, GUILayout.Height(44), GUILayout.Width(200)))
                {
                    GameSettings.Language = language;
                }
            }

            GUILayout.EndHorizontal();

            // A9: graphics presets (visual quality only; gameplay ranges are unchanged).
            GUILayout.Space(10);
            GUILayout.BeginHorizontal();
            GUILayout.Label(UiText.SettingsGraphics, _label, GUILayout.Width(320));
            foreach (GraphicsQuality q in new[] { GraphicsQuality.Low, GraphicsQuality.Medium, GraphicsQuality.High, GraphicsQuality.Ultra })
            {
                if (GUILayout.Toggle(GameSettings.Graphics == q, UiText.GraphicsName(q), _button, GUILayout.Height(44), GUILayout.Width(118)))
                {
                    GameSettings.Graphics = q;
                }
            }

            GUILayout.EndHorizontal();
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(UiText.SettingsReset, _button, GUILayout.Height(52), GUILayout.Width(320)))
            {
                GameSettings.ResetAll();
            }

            GUILayout.FlexibleSpace();
            if (GUILayout.Button(UiText.SettingsBack, _button, GUILayout.Height(52), GUILayout.Width(320)))
            {
                root.SetSettingsOpen(false);
            }

            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private float SliderRow(string label, float value, float min, float max, string shown)
        {
            GUILayout.BeginHorizontal(GUILayout.Height(46));
            GUILayout.Label(label, _label, GUILayout.Width(320));
            GUILayout.BeginVertical();
            GUILayout.Space(16);
            float v = GUILayout.HorizontalSlider(value, min, max, GUILayout.Width(300));
            GUILayout.EndVertical();
            GUILayout.Space(20);
            GUILayout.Label(shown, _label, GUILayout.Width(110));
            GUILayout.EndHorizontal();
            return v;
        }

        private void DrawDebug(GameSession s)
        {
            var rect = new Rect(20, 260, 470, 800);
            GUI.Box(rect, GUIContent.none, _box);
            GUILayout.BeginArea(new Rect(rect.x + 20, rect.y + 15, rect.width - 40, rect.height - 30));
            GUILayout.Label("ОТЛАДКА (только редактор / dev-сборка)", _label);
            GUILayout.Label("FPS ≈ " + Mathf.RoundToInt(_fps) + "   Видимого мусора: " + (root.Field != null ? root.Field.VisibleCount : 0), _label);
            if (root.Perf != null)
            {
                GUILayout.Label(root.Perf.Describe(), _label);
            }

            bool ok = s.CheckInvariants(out string problem);
            GUILayout.Label("Инварианты: " + (ok ? "OK" : "ОШИБКА: " + problem), _label);
            GUILayout.Label("Мир/груз/у дронов/сожжено/на обломках: " + s.Ledger.WorldUnits + " / " + s.Ledger.CarriedUnits + " / " + s.Ledger.HauledUnits
                            + " / " + s.Ledger.RecycledUnits + " / " + s.Ledger.AttachedUnits, _label);
            GUILayout.Label("Обломков на месте: " + (root.Wrecks != null ? root.Wrecks.VisibleCount : 0) + "   Инструмент: " + UiText.ToolName(s.SelectedTool), _label);
            GUILayout.Label("Капсула: " + root.PlaceName(root.CapsulePlace) + "   Режим: " + (root.Player != null ? root.Player.Mode.ToString() : "-"), _label);
            var st = root.Streamer;
            if (st != null)
            {
                GUILayout.Label("Стриминг: чанков " + st.LoadedChunkCount + ", объектов " + st.ActivePieceCount + ", в пуле " + st.PooledCount
                    + ", дальних " + st.FarInstanceCount + ", страниц учёта " + s.Ledger.TouchedPageCount, _label);
            }
            if (GUILayout.Button("Кислород: полный", _button))
            {
                s.Oxygen.FillToMax();
            }

            if (GUILayout.Button("Кислород: 10 секунд", _button))
            {
                s.Oxygen.SetCurrent(10);
            }

            if (GUILayout.Button("+50 кредитов (отладка)", _button))
            {
                s.Wallet.TryAdd(ResourceKind.Credits, 50);
            }

            if (GUILayout.Button("+500 кредитов (отладка)", _button))
            {
                s.Wallet.TryAdd(ResourceKind.Credits, 500);
            }

            if (GUILayout.Button("+50 000 кредитов (отладка)", _button))
            {
                s.Wallet.TryAdd(ResourceKind.Credits, 50_000);
            }

            if (GUILayout.Button("Открыть все сектора (до перезапуска)", _button))
            {
                root.DebugUnlockAllSectors();
            }

            if (GUILayout.Button("Топливо до Земли: заполнить (финал)", _button))
            {
                long missing = s.Balance.FuelReturnTarget - s.Wallet.Fuel;
                if (missing > 0)
                {
                    s.Wallet.TryAdd(ResourceKind.Fuel, missing);
                }
            }

            if (GUILayout.Button("Сохранить сейчас", _button))
            {
                root.SaveNow(announce: true);
            }

            GUILayout.Label("Файл сохранения: " + root.SavePath, _label);
            GUILayout.EndArea();
        }

        private void Bar(Rect r, float fraction, Color color, string text, Texture2D icon = null)
        {
            UiTheme.Bar(r, fraction, color, icon);
            GUI.color = Color.white;
            Shadowed(new Rect(r.x + 12, r.y - 1, r.width - 14, r.height), text, _label);
        }

        private void Shadowed(Rect r, string text, GUIStyle style)
        {
            var c = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.8f * c.a);
            GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), text, style);
            GUI.color = c;
            GUI.Label(r, text, style);
        }

        private static bool Blink() => Mathf.Repeat(Time.unscaledTime, 0.6f) < 0.3f;

        private void EnsureStyles()
        {
            if (_label != null)
            {
                return;
            }

            // A8: styles come from the UiTheme design system (font, palette, 9-slice panels, button states).
            _label = UiTheme.Label(GUI.skin.label, 22);
            _labelBig = UiTheme.Label(GUI.skin.label, 30, bold: true);
            _labelCenter = UiTheme.Label(GUI.skin.label, 24);
            _labelCenter.alignment = TextAnchor.MiddleCenter;
            _box = UiTheme.Box(GUI.skin.box);
            _button = UiTheme.Button(GUI.skin.button, 22);
            _toggle = UiTheme.Toggle(GUI.skin.toggle, 22);
            _titleStyle = UiTheme.Label(GUI.skin.label, 92, bold: true);
            _titleStyle.alignment = TextAnchor.MiddleCenter;
            _titleStyle.wordWrap = false;
            UiTheme.ThemeSkin(GUI.skin);
        }
    }
}

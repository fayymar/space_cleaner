using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Prototype HUD drawn with Unity's immediate-mode GUI: no fonts, prefabs or UI packages to set up.
    /// Layout is authored for 1920×1080 and scaled to the screen. A proper UI arrives in M8.
    /// </summary>
    public sealed partial class HudView : MonoBehaviour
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
        private GUIStyle _dialogTitle;
        private GUIStyle _dialogBody;
        private GUIStyle _buttonWrap;
        private GUIStyle _labelBold;
        private GUIStyle _labelCenterSmall;
        private GUIStyle _labelSmallShop;
        private GUIStyle _labelBigOneLine;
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

        private void OnDestroy()
        {
            if (_dropdownId != 0)
            {
                PopupOpen = false;
            }
        }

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
                StrategicMapScreen.Create(root, transform); // M12
                TechTreeScreen.Create(root, transform);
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

            TickPdaData(); // M16: the catalogue model is refreshed on the real clock, independent of drawing

            if (_closePopupRequested || (_dropdown != 0 && (root == null || !root.SettingsOpen || _settingsTab != GraphicsTab)))
            {
                _closePopupRequested = false;
                _dropdown = 0; // Esc, or the settings were closed
            }

            // display settings: kept / rolled back / safe mode restored after a monitor change
            var display = DisplayManager.Instance;
            if (display != null && root != null)
            {
                string notice = display.TakeNotice();
                if (notice != null)
                {
                    root.PostMessage(notice, important: true, seconds: 6f);
                }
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

            if (!root.CreditsOpen)
            {
                _creditsItems = null; // re-read the shipped list on the next open
            }

            if (root.TitleOpen)
            {
                if (root.SettingsOpen)
                {
                    DrawSettings(width, true);
                }
                else if (root.CreditsOpen)
                {
                    DrawCredits(width, true);
                }
                else if (root.ControlsOpen)
                {
                    DrawControls(width, true);
                }
                else
                {
                    DrawTitleScreen(width);
                    DrawMessages(width); // M11: "the save could not be loaded" must be seen before choosing
                    if (root.NewGameConfirmOpen)
                    {
                        DrawNewGameDialog(width);
                    }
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

                // A12: no permanent controls text any more (context hints + pause menu → Controls).
            }

            if (root.IntroOpen)
            {
                DrawIntro(width); // owner requirement 4: nothing else is drawn over the intro cards
                GUI.matrix = Matrix4x4.identity;
                return;
            }

            DrawAutopilot(width);

            if (root.ShopOpen)
            {
                DrawShop(s, width);
            }

            if (root.EquipmentOpen)
            {
                DrawEquipment(s, width); // M13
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

            if (root.PdaOpen)
            {
                DrawPda(s, width); // M16
            }
            else
            {
                _pdaOpenedAt = -1f;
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
                else if (root.CreditsOpen)
                {
                    DrawCredits(width, false);
                }
                else if (root.ControlsOpen)
                {
                    DrawControls(width, false);
                }
                else
                {
                    DrawPauseMenu(width);
                    if (root.NewGameConfirmOpen)
                    {
                        DrawNewGameDialog(width);
                    }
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
                GUILayout.Label("✓ " + (def != null ? def.DisplayName : UiText.UnknownEntry), _label);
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

            float shopW = Mathf.Min(1260f, width - 60f); // M13: seven tabs
            var rect = new Rect(width * 0.5f - shopW * 0.5f, 110, shopW, 840); // room for the "not enough credits" lines under each offer
            GUI.Box(rect, GUIContent.none, _box);
            GUILayout.BeginArea(new Rect(rect.x + 30, rect.y + 20, rect.width - 60, rect.height - 40));
            GUILayout.BeginHorizontal();
            GUILayout.Label(UiText.ShopTitle, _labelBig);
            GUILayout.FlexibleSpace();
            GUILayout.Label(UiText.Credits(s.Wallet.Credits), _labelBig);
            GUILayout.EndHorizontal();
            GUILayout.Space(8);

            // tab indices stay stable (0 suit, 1 tools, 2 drones, 3 protection, 4 science; M13: 5 logistics, 6 industry);
            // the display order groups them by progression
            GUILayout.BeginHorizontal();
            float tabW = (rect.width - 60f - 6f * 6f) / 7f;
            foreach (int tab in ShopTabOrder)
            {
                if (GUILayout.Toggle(_shopTab == tab, ShopTabName(tab), _button, GUILayout.Height(44), GUILayout.Width(tabW)))
                {
                    SetShopTab(tab);
                }
            }

            GUILayout.EndHorizontal();
            GUILayout.Space(10);

            var branches = _shopTab == 4 ? GameSession.ScannerShopBranches
                : _shopTab == 1 ? ToolsTab
                : _shopTab == 2 ? DronesTab
                : _shopTab == 3 ? GameSession.ProtectionShopBranches
                : _shopTab == 5 ? GameSession.LogisticsShopBranches
                : _shopTab == 6 ? GameSession.IndustryShopBranches
                : GameSession.ShopBranches;
            _shopScroll = GUILayout.BeginScrollView(_shopScroll, GUILayout.Height(560));
            foreach (var branch in branches)
            {
                bool toolsTab = IsTierBranch(branch);
                var offer = s.GetShopOffer(branch);
                if (offer.TotalLevels == 0)
                {
                    continue; // a branch this config does not sell (older or edited configs)
                }
                GUILayout.BeginVertical(_box);
                GUILayout.BeginHorizontal();
                _labelBigOneLine ??= new GUIStyle(_labelBig) { wordWrap = false, clipping = TextClipping.Overflow };
                GUILayout.Label(UiText.BranchName(branch) + "   " + UiText.ShopLevel(offer.OwnedLevels, offer.TotalLevels), _labelBigOneLine); // one line at any resolution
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
                    string reason = offer.ResearchNeeded != null ? UiText.ShopResearchNeeded(offer.ResearchNeeded.DisplayName)
                        : !offer.Affordable ? UiText.ShopNotEnough : null;

                    // the reason goes on its own line under the offer: it never runs under the Buy button
                    GUILayout.BeginVertical(GUILayout.MaxWidth(700));
                    GUILayout.Label(line, _label, GUILayout.MaxWidth(700));
                    if (reason != null)
                    {
                        GUI.color = UiTheme.Orange;
                        GUILayout.Label(reason, _labelSmallShop, GUILayout.MaxWidth(700));
                        GUI.color = Color.white;
                    }

                    GUILayout.EndVertical();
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

            GUILayout.EndScrollView();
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
        /// <summary>M12: shop tab (0 suit … 4 scanner and lab); the capture driver opens each.</summary>
        public int ShopTab
        {
            get => _shopTab;
            set => _shopTab = Mathf.Clamp(value, 0, 6);
        }

        private static readonly int[] ShopTabOrder = { 0, 1, 5, 2, 6, 3, 4 };
        private static readonly UpgradeEffectKind[] ToolsTab = Concat(GameSession.ToolShopBranches, GameSession.EquipmentToolShopBranches);
        private static readonly UpgradeEffectKind[] DronesTab = Concat(GameSession.DroneShopBranches, GameSession.SpecialDroneShopBranches);

        private static UpgradeEffectKind[] Concat(UpgradeEffectKind[] a, UpgradeEffectKind[] b)
        {
            var r = new UpgradeEffectKind[a.Length + b.Length];
            a.CopyTo(r, 0);
            b.CopyTo(r, a.Length);
            return r;
        }
        private Vector2 _shopScroll;

        private static string ShopTabName(int tab)
        {
            switch (tab)
            {
                case 1: return UiText.ShopTabTools;
                case 2: return UiText.ShopTabDrones;
                case 3: return UiText.ShopTabProtection;
                case 4: return UiText.ShopTabScanner;
                case 5: return UiText.ShopTabLogistics;
                case 6: return UiText.ShopTabIndustry;
                default: return UiText.ShopTabSuit;
            }
        }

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
                    _journalEntry ??= new GUIStyle(_button) { fontSize = 19, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip, padding = new RectOffset(14, 10, 4, 4) };
                    string entry = Ellipsize(UiText.JournalEntry(m, unread || waiting), _journalEntry, 380f); // full title on the right
                    if (GUILayout.Toggle(_journalSelected == m.Id, entry, _journalEntry, GUILayout.Height(44)))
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

            // M12: one allowed destination. From a sector: the ship. From the ship: the sector chosen on the strategic table.
            const float height = 470f;
            var rect = new Rect(width * 0.5f - 520, (RefHeight - height) * 0.5f, 1040, height);
            GUI.Box(rect, GUIContent.none, _box);
            GUILayout.BeginArea(new Rect(rect.x + 30, rect.y + 20, rect.width - 60, rect.height - 40));
            GUILayout.Label(UiText.AutopilotTitle, _labelBig);
            GUILayout.Space(4);
            bool atShip = s.CapsuleLocation == CapsuleLocation.MotherShip;
            GUI.color = new Color(0.6f, 0.85f, 1f);
            GUILayout.Label(atShip ? UiText.AutopilotRuleShip : UiText.AutopilotRuleSector, _label);
            GUI.color = Color.white;
            GUILayout.Space(10);

            int target = s.NextFlightTarget;
            if (target == -2)
            {
                GUILayout.BeginVertical(_box);
                GUI.color = new Color(1f, 0.73f, 0.39f);
                GUILayout.Label(UiText.FlightRefused(s.CheckFlight(s.DestinationSector)), _label);
                GUI.color = Color.white;
                GUILayout.EndVertical();
            }
            else if (target == GameRoot.ShipDestination)
            {
                NavigationRow(GameRoot.ShipDestination, UiText.ShipName, UiText.NavigationShipNote, null, new Color(0.75f, 0.85f, 1f));
            }
            else
            {
                string info = UiText.NavigationSector(s.GetSectorName(target), s.GetSectorCleanedFraction(target), s.GetSectorTotalUnits(target));
                var layout = s.GetSectorLayout(target);
                var tint = layout != null ? new Color(layout.Definition.TintR, layout.Definition.TintG, layout.Definition.TintB) : new Color(1f, 0.8f, 0.5f);
                NavigationRow(target, s.GetSectorName(target), info, null, tint);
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
                : branch == UpgradeEffectKind.FlashlightTier ? s.FlashlightTier
                : branch == UpgradeEffectKind.WinchTier ? s.WinchTier
                : branch == UpgradeEffectKind.GravityTier ? s.GravityTier
                : branch == UpgradeEffectKind.NetTier ? s.NetTier
                : branch == UpgradeEffectKind.ShredderTier ? s.ShredderTier
                : branch == UpgradeEffectKind.ContainerTier ? s.ContainerTier
                : branch == UpgradeEffectKind.CompactorTier ? s.CompactorTier
                : branch == UpgradeEffectKind.BeaconTier ? s.BeaconTier
                : branch == UpgradeEffectKind.StationTier ? s.StationTier
                : branch == UpgradeEffectKind.VesselTier ? s.VesselTier : 0;

        private static bool IsTierBranch(UpgradeEffectKind branch)
            => branch == UpgradeEffectKind.MagnetTier || branch == UpgradeEffectKind.CutterTier || branch == UpgradeEffectKind.DroneTier
               || branch == UpgradeEffectKind.RadiationShieldTier || branch == UpgradeEffectKind.ArmorTier || branch == UpgradeEffectKind.FlashlightTier
               || (EquipmentDefaults.IsEquipmentEffect(branch) && branch != UpgradeEffectKind.BeaconCount && branch != UpgradeEffectKind.HaulerDroneCount
                   && branch != UpgradeEffectKind.DismantlerDroneCount);

        private static double CurrentValue(GameSession s, UpgradeEffectKind branch)
        {
            switch (branch)
            {
                case UpgradeEffectKind.InventoryCapacity: return s.Inventory.CapacityUnits;
                case UpgradeEffectKind.OxygenCapacity: return s.Oxygen.Capacity;
                case UpgradeEffectKind.JetpackSpeedPercent: return s.JetpackSpeedMultiplier;
                case UpgradeEffectKind.DroneCount: return s.DroneCount;
                case UpgradeEffectKind.BeaconCount: return s.BeaconCount;
                case UpgradeEffectKind.HaulerDroneCount: return s.HaulerCount;
                case UpgradeEffectKind.DismantlerDroneCount: return s.DismantlerCount;
                default: return 0;
            }
        }

        private void DrawPauseMenu(float width)
        {
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(new Rect(0, 0, width, RefHeight), _white);
            GUI.color = Color.white;

            // A12: the long controls text moved to its own "Controls" page; the buttons stay inactive behind a dialog.
            bool dialog = root.NewGameConfirmOpen;
            var rect = new Rect(width * 0.5f - 280, 180, 560, 560); // seven entries + header (Credits added; was 200/500)
            GUI.Box(rect, GUIContent.none, _box);
            GUILayout.BeginArea(new Rect(rect.x + 30, rect.y + 25, rect.width - 60, rect.height - 50));
            // Art V1 (board 14): centred cyan "// PAUSED //" header with an amber rule
            _pauseHeader ??= new GUIStyle(_labelBig) { alignment = TextAnchor.MiddleCenter, wordWrap = false };
            GUI.color = UiTheme.Cyan;
            GUILayout.Label("//  " + UiText.Paused + "  //", _pauseHeader);
            GUI.color = Color.white;
            var rule = GUILayoutUtility.GetRect(10, 3, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                GUI.DrawTexture(new Rect(rule.center.x - 70f, rule.y + 1, 140f, 2f), _white, ScaleMode.StretchToFill, true, 0f, UiTheme.Orange, 0f, 0f);
            }

            GUILayout.Space(10);
            GUI.enabled = !dialog;
            if (MenuButton(UiText.Resume, "menu_play", 54))
            {
                root.SetPaused(false);
            }

            if (MenuButton(UiText.SaveGame, "menu_save", 54))
            {
                root.SaveNow(announce: true);
            }

            if (MenuButton(UiText.TitleSettings, "menu_settings", 54))
            {
                root.SetSettingsOpen(true);
            }

            if (MenuButton(UiText.PauseControls, "menu_controls", 54))
            {
                root.SetControlsOpen(true);
            }

            if (MenuButton(UiText.MenuCredits, "pda_catalog", 54))
            {
                root.SetCreditsOpen(true);
            }

            if (MenuButton(UiText.TitleNewGame, "menu_new", 54))
            {
                root.RequestNewGame();
            }

            if (MenuButton(UiText.Quit, "menu_quit", 54))
            {
                root.QuitGame();
            }

            GUI.enabled = true;
            GUILayout.EndArea();
            GUI.color = new Color(1f, 1f, 1f, 0.5f);
            GUI.Label(new Rect(width * 0.5f - 280, rect.yMax + 10, 560, 30), UiText.Title, _labelCenter);
            GUI.color = Color.white;
        }

        /// <summary>
        /// A12: adaptive confirmation dialog. The old version put the whole question into the label of a 480 px
        /// button whose style did not wrap ("Really delete the save? Click again." ran past both edges). Now:
        /// a centred window whose height follows the wrapped title and body, real paddings, two buttons side by
        /// side (stacked when they do not fit), Esc cancels. Nothing is deleted before "Start new game".
        /// </summary>
        private void DrawNewGameDialog(float width)
        {
            DrawDialog(width, UiText.NewGameDialogTitle, UiText.NewGameDialogBody, UiText.DialogCancel, UiText.DialogConfirmNewGame,
                out bool cancel, out bool confirm);
            if (cancel)
            {
                root.CancelNewGame();
            }
            else if (confirm)
            {
                root.ConfirmNewGame();
            }
        }

        /// <summary>Last dialog rect (tests / screenshots check it lies inside the screen).</summary>
        public Rect LastDialogRect { get; private set; }

        public static DialogLayout LayoutDialog(float screenWidth, float screenHeight, float titleH, float bodyH, float cancelW, float confirmW)
        {
            var l = new DialogLayout();
            float w = Mathf.Min(720f, screenWidth - 80f);
            float inner = w - 2f * DialogLayout.Pad;
            float half = (inner - DialogLayout.Gap) * 0.5f;
            l.SideBySide = cancelW <= half && confirmW <= half;
            float buttonsH = l.SideBySide ? DialogLayout.ButtonH : DialogLayout.ButtonH * 2f + DialogLayout.Gap;
            float h = DialogLayout.Pad + titleH + 14f + bodyH + 30f + buttonsH + 12f + 26f + DialogLayout.Pad * 0.6f;
            h = Mathf.Min(h, screenHeight - 40f);
            l.Rect = new Rect((screenWidth - w) * 0.5f, (screenHeight - h) * 0.5f, w, h);
            l.Inner = inner;
            return l;
        }

        public struct DialogLayout
        {
            public const float Pad = 36f;
            public const float Gap = 16f;
            public const float ButtonH = 56f;
            public Rect Rect;
            public float Inner;
            public bool SideBySide;
        }

        private void DrawDialog(float width, string title, string body, string cancelText, string confirmText, out bool cancel, out bool confirm)
        {
            cancel = confirm = false;
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(0, 0, width, RefHeight), _white);
            GUI.color = Color.white;

            float probeInner = Mathf.Min(720f, width - 80f) - 2f * DialogLayout.Pad;
            float titleH = _dialogTitle.CalcHeight(new GUIContent(title), probeInner);
            float bodyH = _dialogBody.CalcHeight(new GUIContent(body), probeInner);
            float cancelW = _buttonWrap.CalcSize(new GUIContent(cancelText)).x + 40f;
            float confirmW = _buttonWrap.CalcSize(new GUIContent(confirmText)).x + 40f;
            var l = LayoutDialog(width, RefHeight, titleH, bodyH, cancelW, confirmW);
            LastDialogRect = l.Rect;
            // Art V1: a confirmation must not show the menu behind it through the hologram glass (inset: chamfers stay clean)
            GUI.DrawTexture(new Rect(l.Rect.x + 10f, l.Rect.y + 10f, l.Rect.width - 20f, l.Rect.height - 20f), _white, ScaleMode.StretchToFill, true, 0f,
                new Color(0.01f, 0.03f, 0.045f, 0.92f), 0f, 0f);
            GUI.Box(l.Rect, GUIContent.none, _box);
            GUI.DrawTexture(new Rect(l.Rect.x + 22, l.Rect.y + 2, 90, 3), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, UiTheme.Orange, 0f, 1.5f);
            float x = l.Rect.x + DialogLayout.Pad;
            float y = l.Rect.y + DialogLayout.Pad;
            GUI.Label(new Rect(x, y, l.Inner, titleH), title, _dialogTitle);
            y += titleH + 14f;
            GUI.Label(new Rect(x, y, l.Inner, bodyH), body, _dialogBody);
            y += bodyH + 30f;
            if (l.SideBySide)
            {
                float bw = (l.Inner - DialogLayout.Gap) * 0.5f;
                cancel = GUI.Button(new Rect(x, y, bw, DialogLayout.ButtonH), cancelText, _buttonWrap);
                confirm = GUI.Button(new Rect(x + bw + DialogLayout.Gap, y, bw, DialogLayout.ButtonH), confirmText, _buttonWrap);
                y += DialogLayout.ButtonH;
            }
            else
            {
                cancel = GUI.Button(new Rect(x, y, l.Inner, DialogLayout.ButtonH), cancelText, _buttonWrap);
                y += DialogLayout.ButtonH + DialogLayout.Gap;
                confirm = GUI.Button(new Rect(x, y, l.Inner, DialogLayout.ButtonH), confirmText, _buttonWrap);
                y += DialogLayout.ButtonH;
            }

            GUI.color = new Color(1f, 1f, 1f, 0.55f);
            GUI.Label(new Rect(x, y + 10f, l.Inner, 26f), UiText.DialogEscHint, _labelCenterSmall);
            GUI.color = Color.white;
        }

        /// <summary>A12: the full controls list (pause menu and title screen → Controls; also a settings tab).</summary>
        private void DrawControls(float width, bool fromTitle)
        {
            GUI.color = new Color(0f, 0f, 0f, fromTitle ? 0.75f : 0.6f);
            GUI.DrawTexture(new Rect(0, 0, width, RefHeight), _white);
            GUI.color = Color.white;
            var rect = new Rect(width * 0.5f - 420, 140, 840, 800);
            GUI.Box(rect, GUIContent.none, _box);
            GUILayout.BeginArea(new Rect(rect.x + 30, rect.y + 20, rect.width - 60, rect.height - 40));
            GUILayout.Label(UiText.ControlsTitle, _labelBig);
            GUILayout.Space(10);
            DrawControlsTable(rect.width - 60);
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(UiText.SettingsBack, _button, GUILayout.Height(52), GUILayout.Width(320)))
            {
                root.SetControlsOpen(false);
            }

            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private void DrawControlsTable(float width)
        {
            const float keyW = 200f;
            foreach (var row in UiText.ControlsTable)
            {
                float h = Mathf.Max(34f, _label.CalcHeight(new GUIContent(row[1]), width - keyW - 20f));
                GUILayout.BeginHorizontal(GUILayout.Height(h));
                GUI.color = UiTheme.Orange;
                GUILayout.Label(InputBindings.RewriteKeyColumn(row[0]), _labelBold, GUILayout.Width(keyW), GUILayout.Height(h)); // M16: rebound keys
                GUI.color = Color.white;
                GUILayout.Label(row[1], _label, GUILayout.Width(width - keyW - 20f), GUILayout.Height(h));
                GUILayout.EndHorizontal();
            }
        }

        private GUIStyle _menuButton, _pauseHeader;

        /// <summary>
        /// Art V1 wave B (board 14): a menu entry: hologram plate, line icon (cyan, white on hover, dimmed when disabled)
        /// and a left-aligned caption. Same height and click behaviour as the plain button it replaces.
        /// </summary>
        private bool MenuButton(string text, string icon, float height)
        {
            var r = GUILayoutUtility.GetRect(new GUIContent(text), _menuButton, GUILayout.Height(height), GUILayout.ExpandWidth(true));
            bool clicked = GUI.Button(r, text, _menuButton);
            if (Event.current.type == EventType.Repaint)
            {
                var tex = UiTheme.UiIcon(icon);
                if (tex != null)
                {
                    bool hot = GUI.enabled && r.Contains(Event.current.mousePosition);
                    var c = hot ? Color.white : UiTheme.Cyan;
                    c.a = GUI.enabled ? 1f : 0.4f;
                    GUI.DrawTexture(new Rect(r.x + 22f, r.y + (r.height - 28f) * 0.5f, 28f, 28f), tex, ScaleMode.ScaleToFit, true, 0f, c * GUI.color, 0f, 0f);
                }
            }

            return clicked;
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
            // Art V1 wave F: the wordmark lines come from the replaceable brand file (the name is provisional)
            string top = GameBrand.WordmarkTop, bottom = GameBrand.WordmarkBottom;
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.Label(new Rect(4, 134, width, 110), top, _titleStyle);
            GUI.Label(new Rect(4, 224, width, 110), bottom, _titleStyle);
            GUI.color = UiTheme.Text;
            GUI.Label(new Rect(0, 130, width, 110), top, _titleStyle);
            GUI.color = UiTheme.Orange;
            GUI.Label(new Rect(0, 220, width, 110), bottom, _titleStyle);
            GUI.DrawTexture(new Rect(width * 0.5f - 160, 334, 320, 3), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, UiTheme.Orange, 0f, 1.5f);
            GUI.color = new Color(0.85f, 0.88f, 0.92f);
            Shadowed(new Rect(0, 342, width, 40), UiText.TitleTagline, _labelCenter);
            GUI.color = Color.white;

            var area = new Rect(width * 0.5f - 240, 410, 480, 480);
            GUILayout.BeginArea(area);
            GUI.enabled = !root.NewGameConfirmOpen; // A12: the dialog owns the input while open
            if (root.LoadedFromSave && MenuButton(UiText.TitleContinue, "menu_play", 60))
            {
                root.CloseTitle();
            }

            if (MenuButton(UiText.TitleNewGame, "menu_new", 60))
            {
                root.RequestNewGame();
            }

            if (MenuButton(UiText.TitleSettings, "menu_settings", 60))
            {
                root.SetSettingsOpen(true);
            }

            if (MenuButton(UiText.PauseControls, "menu_controls", 60))
            {
                root.SetControlsOpen(true);
            }

            if (MenuButton(UiText.MenuCredits, "pda_catalog", 60))
            {
                root.SetCreditsOpen(true);
            }

            if (MenuButton(UiText.Quit, "menu_quit", 60))
            {
                root.QuitGame();
            }

            GUI.enabled = true;
            GUILayout.EndArea();
            GUI.color = new Color(1f, 1f, 1f, 0.5f);
            GUI.Label(new Rect(20, RefHeight - 44, width - 40, 34), UiText.Title + " · v" + Application.version, _label);
            GUI.color = Color.white;
        }

        /// <summary>M8: settings window (volumes, mouse, field of view, fullscreen, language).</summary>
        private void DrawSettings(float width, bool fromTitle)
        {
            GUI.color = new Color(0f, 0f, 0f, fromTitle ? 0.75f : 0.6f);
            GUI.DrawTexture(new Rect(0, 0, width, RefHeight), _white);
            GUI.color = Color.white;

            var rect = new Rect(width * 0.5f - 440, 110, 880, 860);
            var dm = DisplayManager.Instance;
            bool confirmOpen = dm != null && dm.Pending;
            if (_settingsTab == GraphicsTab && !confirmOpen)
            {
                HandleDropdownInput(); // the open list takes the clicks before the controls under it
            }
            else
            {
                _dropdown = 0;
            }

            GUI.Box(rect, GUIContent.none, _box);
            _settingsOrigin = new Vector2(rect.x + 30, rect.y + 20);
            GUILayout.BeginArea(new Rect(rect.x + 30, rect.y + 20, rect.width - 60, rect.height - 40));
            GUI.enabled = !confirmOpen;
            GUILayout.Label(UiText.SettingsTitle, _labelBig);
            GUILayout.Space(6);

            // A12: tabs — general (sound, mouse, language), graphics (display, FPS, quality), interface (helmet HUD,
            // debris highlight), controls, scanner. Indices stay stable for the capture driver; the order on screen differs.
            GUILayout.BeginHorizontal();
            int[] order = { 0, GraphicsTab, 1, 2, 3 };
            string[] tabs = { UiText.SettingsTabGeneral, UiText.SettingsTabGraphics, UiText.SettingsTabInterface, UiText.SettingsTabControls, UiText.SettingsScanner };
            for (int i = 0; i < tabs.Length; i++)
            {
                if (GUILayout.Toggle(_settingsTab == order[i], tabs[i], _button, GUILayout.Height(44), GUILayout.Width(158)))
                {
                    _settingsTab = order[i];
                }
            }

            GUILayout.EndHorizontal();
            GUILayout.Space(12);
            if (_settingsTab == GraphicsTab)
            {
                DrawGraphicsSettings(dm);
                DrawSettingsFooter(graphicsReset: true);
                DrawDropdownPopup();
                GUI.enabled = true;
                if (confirmOpen)
                {
                    DrawDisplayConfirm(width, dm);
                }

                return;
            }

            if (_settingsTab == 1)
            {
                DrawInterfaceSettings();
                DrawSettingsFooter();
                return;
            }

            if (_settingsTab == 2)
            {
                DrawRebindTable(rect.width - 60); // M16: the controls tab rebinds keys (it has its own footer)
                return;
            }

            if (InputBindings.IsRebinding)
            {
                InputBindings.CancelRebind(); // left the controls tab while waiting for a key
            }

            if (_settingsTab == 3)
            {
                DrawScannerSettings();
                DrawSettingsFooter();
                return;
            }

            GameSettings.MasterVolume = SliderRow(UiText.SettingsMaster, GameSettings.MasterVolume, 0f, 1f, UiText.SettingsValuePercent(GameSettings.MasterVolume));
            GameSettings.MusicVolume = SliderRow(UiText.SettingsMusic, GameSettings.MusicVolume, 0f, 1f, UiText.SettingsValuePercent(GameSettings.MusicVolume));
            GameSettings.EffectsVolume = SliderRow(UiText.SettingsEffects, GameSettings.EffectsVolume, 0f, 1f, UiText.SettingsValuePercent(GameSettings.EffectsVolume));
            GameSettings.AmbienceVolume = SliderRow(UiText.SettingsAmbience, GameSettings.AmbienceVolume, 0f, 1f, UiText.SettingsValuePercent(GameSettings.AmbienceVolume)); // M17
            GameSettings.VoiceVolume = SliderRow(UiText.SettingsVoice, GameSettings.VoiceVolume, 0f, 1f, UiText.SettingsValuePercent(GameSettings.VoiceVolume));
            GameSettings.UiVolume = SliderRow(UiText.SettingsUiVolume, GameSettings.UiVolume, 0f, 1f, UiText.SettingsValuePercent(GameSettings.UiVolume));
            GameSettings.MouseScale = SliderRow(UiText.SettingsMouse, GameSettings.MouseScale, GameSettings.MinMouseScale, GameSettings.MaxMouseScale, UiText.SettingsValueScale(GameSettings.MouseScale));
            GameSettings.FieldOfView = Mathf.Round(SliderRow(UiText.SettingsFov, GameSettings.FieldOfView, GameSettings.MinFov, GameSettings.MaxFov, UiText.SettingsValueDegrees(GameSettings.FieldOfView)));

            GUILayout.Space(6);
            GameSettings.InvertY = Check(GameSettings.InvertY, UiText.SettingsInvertY);
            // the fullscreen switch moved to the Graphics tab (display mode with confirmation)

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
            DrawSettingsFooter();
        }

        /// <summary>A9 graphics presets (visual quality only; gameplay ranges are unchanged). Now on the Graphics tab.</summary>
        private void DrawQualityRow()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(UiText.SettingsGraphics, _label, GUILayout.Width(RowLabelW), GUILayout.Height(44));
            foreach (GraphicsQuality q in new[] { GraphicsQuality.Low, GraphicsQuality.Medium, GraphicsQuality.High, GraphicsQuality.Ultra })
            {
                if (GUILayout.Toggle(GameSettings.Graphics == q, UiText.GraphicsName(q), _button, GUILayout.Height(44), GUILayout.Width(136)))
                {
                    GameSettings.Graphics = q;
                }
            }

            GUILayout.EndHorizontal();
        }

        private int _settingsTab;

        /// <summary>Settings tab index for the Display & graphics tab (shown second, after General).</summary>
        public const int GraphicsTab = 4;

        /// <summary>Settings tab (0 general, 1 interface, 2 controls, 3 scanner, 4 graphics); the capture driver opens each.</summary>
        public int SettingsTab
        {
            get => _settingsTab;
            set
            {
                _settingsTab = Mathf.Clamp(value, 0, GraphicsTab);
                _dropdown = 0;
            }
        }

        private void DrawSettingsFooter(bool graphicsReset = false)
        {
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(graphicsReset ? UiText.DisplayResetGraphics : UiText.SettingsReset, _button, GUILayout.Height(52), GUILayout.Width(320)))
            {
                if (graphicsReset)
                {
                    _dropdown = 0;
                    _stagedDirty = false;
                    DisplayManager.Instance?.ResetToDefaults();
                }
                else
                {
                    GameSettings.ResetAll();
                }
            }

            GUILayout.FlexibleSpace();
            if (GUILayout.Button(UiText.SettingsBack, _button, GUILayout.Height(52), GUILayout.Width(320)))
            {
                root.SetSettingsOpen(false);
            }

            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        /// <summary>A12: helmet HUD and debris highlight settings (stored in PlayerPrefs, applied live).</summary>
        private void DrawInterfaceSettings()
        {
            GameSettings.HudScale = SliderRow(UiText.SettingsHudScale, GameSettings.HudScale, GameSettings.MinHudScale, GameSettings.MaxHudScale, UiText.SettingsValuePercent(GameSettings.HudScale));
            GameSettings.HudOpacity = SliderRow(UiText.SettingsHudOpacity, GameSettings.HudOpacity, GameSettings.MinHudOpacity, 1f, UiText.SettingsValuePercent(GameSettings.HudOpacity));
            GameSettings.HudGlow = SliderRow(UiText.SettingsHudGlow, GameSettings.HudGlow, 0f, 1f, UiText.SettingsValuePercent(GameSettings.HudGlow));
            GUILayout.Space(4);
            GameSettings.HudAnimations = Check(GameSettings.HudAnimations, UiText.SettingsHudAnimations);
            GameSettings.HudHints = Check(GameSettings.HudHints, UiText.SettingsHudHints);
            GameSettings.HudHidden = Check(GameSettings.HudHidden, UiText.SettingsHudHidden);
            GUILayout.BeginHorizontal();
            GUILayout.Label(UiText.SettingsHandMotion, _label, GUILayout.Width(300), GUILayout.Height(42));
            for (int level = 0; level <= 3; level++)
            {
                if (GUILayout.Toggle(GameSettings.HandMotion == level, UiText.HandMotionName(level), _button, GUILayout.Height(42), GUILayout.Width(124)))
                {
                    GameSettings.HandMotion = level;
                }
            }

            GUILayout.EndHorizontal();
            GUILayout.Space(14);
            GameSettings.DebrisHighlight = Check(GameSettings.DebrisHighlight, UiText.SettingsHighlight);
            GUI.enabled = GameSettings.DebrisHighlight;
            GameSettings.DebrisHighlightIntensity = SliderRow(UiText.SettingsHighlightIntensity, GameSettings.DebrisHighlightIntensity, 0f, 1f,
                UiText.SettingsValuePercent(GameSettings.DebrisHighlightIntensity));
            GameSettings.DebrisHighlightRange = Mathf.Round(SliderRow(UiText.SettingsHighlightRange, GameSettings.DebrisHighlightRange,
                GameSettings.MinHighlightRange, GameSettings.MaxHighlightRange, UiText.SettingsValueMetres(GameSettings.DebrisHighlightRange)) / 5f) * 5f;
            GUI.enabled = true;

            // M14.1 Orbital Compass (critical warnings stay on even with every marker type off)
            GUILayout.Space(14);
            GUILayout.Label(UiText.SettingsCompassTitle, _label, GUILayout.Height(30));
            GameSettings.CompassEnabled = Check(GameSettings.CompassEnabled, UiText.SettingsCompass);
            GUI.enabled = GameSettings.CompassEnabled;
            GameSettings.CompassScale = SliderRow(UiText.SettingsCompassScale, GameSettings.CompassScale, GameSettings.MinHudScale, GameSettings.MaxHudScale, UiText.SettingsValuePercent(GameSettings.CompassScale));
            GameSettings.CompassOpacity = SliderRow(UiText.SettingsCompassOpacity, GameSettings.CompassOpacity, GameSettings.MinHudOpacity, 1f, UiText.SettingsValuePercent(GameSettings.CompassOpacity));
            GameSettings.CompassRange = Mathf.Round(SliderRow(UiText.SettingsCompassRange, GameSettings.CompassRange, GameSettings.MinCompassRange, GameSettings.MaxCompassRange,
                UiText.SettingsValueMetres(GameSettings.CompassRange)) / 50f) * 50f;
            GameSettings.CompassClusters = Check(GameSettings.CompassClusters, UiText.SettingsCompassClusters);
            GameSettings.CompassEquipment = Check(GameSettings.CompassEquipment, UiText.SettingsCompassEquipment);
            GameSettings.CompassDistances = Check(GameSettings.CompassDistances, UiText.SettingsCompassDistances);
            GUI.enabled = true;
        }

        /// <summary>M12: scanner and F-key settings (stored in PlayerPrefs, applied live).</summary>
        private void DrawScannerSettings()
        {
            GameSettings.LongPressSeconds = Mathf.Round(SliderRow(UiText.SettingsLongPress, GameSettings.LongPressSeconds, GameSettings.MinLongPress, GameSettings.MaxLongPress,
                UiText.SettingsValueSeconds(GameSettings.LongPressSeconds)) * 20f) / 20f;
            GameSettings.ScanEffectIntensity = SliderRow(UiText.SettingsScanFx, GameSettings.ScanEffectIntensity, 0f, 1f, UiText.SettingsValuePercent(GameSettings.ScanEffectIntensity));
            GameSettings.ScannerVolume = SliderRow(UiText.SettingsScanVolume, GameSettings.ScannerVolume, 0f, 1f, UiText.SettingsValuePercent(GameSettings.ScannerVolume));
            GUILayout.Space(6);
            GameSettings.ScanDebrisMarkers = Check(GameSettings.ScanDebrisMarkers, UiText.SettingsScanDebris);
            GameSettings.ReducedFlashes = Check(GameSettings.ReducedFlashes, UiText.SettingsReducedFlashes);
        }

        // ------------------------------------------------------------------ Display & graphics tab

        /// <summary>True while a settings drop-down list is open: Esc closes the list, not the settings.</summary>
        public static bool PopupOpen { get; private set; }

        private static bool _closePopupRequested;

        public static void RequestClosePopup() => _closePopupRequested = true;

        private const float DropRowH = 40f;
        private const int DropMaxRows = 9;
        private const float RowLabelW = 250f;
        private const float DropW = 560f;

        private Vector2 _settingsOrigin;
        private bool _stagedDirty;
        private DisplayChoice _staged;
        private int _dropdownId; // 0 none, 1 resolution, 2 refresh rate, 3 FPS limit

        private int _dropdown
        {
            get => _dropdownId;
            set
            {
                _dropdownId = value;
                PopupOpen = value != 0;
            }
        }
        private readonly Rect[] _dropAnchors = new Rect[4];
        private float _dropScroll;
        private readonly List<string> _dropItems = new List<string>();
        private int _dropSelected;
        private System.Action<int> _dropPick;
        private GUIStyle _labelSmall;
        private GUIStyle _dropButton;
        private GUIStyle _dropItem;
        private GUIStyle _buttonMode;
        private string _dropArrow;

        /// <summary>Open drop-down (0 none, 1 resolution, 2 refresh rate, 3 FPS limit) — capture driver and tests.</summary>
        public int OpenDropdownId => _dropdown;

        /// <summary>Items of the open drop-down list (tests check them against the system list).</summary>
        public IReadOnlyList<string> DropdownItems => _dropItems;

        /// <summary>The screen setup chosen in the tab but not applied yet.</summary>
        public DisplayChoice StagedDisplay => _staged;

        /// <summary>Capture driver / tests: open a drop-down as if its button was clicked.</summary>
        public void OpenGraphicsDropdown(int id)
        {
            var dm = DisplayManager.Instance;
            if (dm == null)
            {
                return;
            }

            _settingsTab = GraphicsTab;
            if (!_stagedDirty)
            {
                _staged = dm.Pending ? dm.Confirmation.Candidate : dm.Confirmed;
            }

            if (id == 1)
            {
                OpenResolutionList(dm);
            }
            else if (id == 2)
            {
                OpenRefreshList(dm);
            }
            else if (id == 3)
            {
                OpenFpsList(dm);
            }
        }

        private void EnsureGraphicsStyles()
        {
            if (_labelSmall != null)
            {
                return;
            }

            _labelSmall = UiTheme.Label(GUI.skin.label, 18);
            _labelSmall.wordWrap = true;
            _dropButton = new GUIStyle(_button) { alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Clip };
            _dropButton.padding.left = 18;
            _dropItem = new GUIStyle(_label) { alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Clip };
            _buttonMode = new GUIStyle(_button) { fontSize = 19 }; // "Полноэкранный" fits three buttons in a row
            var font = UiTheme.Regular;
            _dropArrow = font != null && font.HasCharacter('▼') ? "▼" : "v";
        }

        private void DrawGraphicsSettings(DisplayManager dm)
        {
            EnsureGraphicsStyles();
            bool enabled = GUI.enabled;
            var dim = new Color(1f, 1f, 1f, 0.62f);
            if (dm == null)
            {
                DrawQualityRow();
                return;
            }

            if (!_stagedDirty || dm.Pending)
            {
                _staged = dm.Pending ? dm.Confirmation.Candidate : dm.Confirmed;
                _stagedDirty = false;
            }

            // display mode
            GUILayout.BeginHorizontal();
            GUILayout.Label(UiText.DisplayModeLabel, _label, GUILayout.Width(RowLabelW), GUILayout.Height(44));
            foreach (DisplayWindowMode mode in new[] { DisplayWindowMode.ExclusiveFullscreen, DisplayWindowMode.Borderless, DisplayWindowMode.Windowed })
            {
                bool on = GUILayout.Toggle(_staged.Mode == mode, UiText.DisplayModeName(mode), _buttonMode, GUILayout.Height(44), GUILayout.Width(184));
                if (on && _staged.Mode != mode)
                {
                    StageMode(dm, mode);
                }
            }

            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Space(RowLabelW + 4f);
            GUI.color = dim;
            GUILayout.Label(UiText.DisplayModeHint(_staged.Mode), _labelSmall);
            GUI.color = Color.white;
            GUILayout.EndHorizontal();
            GUILayout.Space(4);

            // resolution
            GUILayout.BeginHorizontal();
            GUILayout.Label(UiText.DisplayResolution, _label, GUILayout.Width(RowLabelW), GUILayout.Height(44));
            if (DropButton(1, DisplayRules.SizeLabel(_staged.Width, _staged.Height)))
            {
                OpenResolutionList(dm);
            }

            GUILayout.EndHorizontal();
            GUILayout.Space(6);

            // refresh rate (exclusive fullscreen only)
            bool selectable = DisplayRules.RefreshSelectable(_staged.Mode);
            var rates = selectable ? dm.RatesFor(_staged.Width, _staged.Height) : null;
            GUILayout.BeginHorizontal();
            GUILayout.Label(UiText.DisplayRefresh, _label, GUILayout.Width(RowLabelW), GUILayout.Height(44));
            GUI.enabled = enabled && selectable && rates.Count > 0;
            string shownRate = selectable ? (rates.Count > 0 ? UiText.HzValue(_staged.Hz) : "—") : UiText.HzValue(dm.DesktopHz);
            if (DropButton(2, shownRate))
            {
                OpenRefreshList(dm);
            }

            GUI.enabled = enabled;
            GUILayout.EndHorizontal();
            if (!selectable || rates.Count == 0)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Space(RowLabelW + 4f);
                GUI.color = dim;
                GUILayout.Label(selectable ? UiText.DisplayNoRates : UiText.DisplayRefreshLocked(dm.DesktopHz), _labelSmall);
                GUI.color = Color.white;
                GUILayout.EndHorizontal();
            }

            // apply (opens the 15 s confirmation)
            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            GUILayout.Space(RowLabelW + 4f);
            bool differs = _stagedDirty && !_staged.Equals(dm.Confirmed);
            GUI.enabled = enabled && differs;
            if (GUILayout.Button(UiText.DisplayApply, _button, GUILayout.Height(44), GUILayout.Width(200)))
            {
                _dropdown = 0;
                _stagedDirty = false;
                dm.RequestApply(_staged);
            }

            GUI.enabled = enabled;
            GUILayout.Space(14);
            GUI.color = dim;
            GUILayout.Label(UiText.DisplayCurrent(dm.Confirmed) + (Application.isEditor ? "\n" + UiText.DisplayEditorNote : string.Empty), _labelSmall, GUILayout.Width(DropW - 214f));
            GUI.color = Color.white;
            GUILayout.EndHorizontal();

            // frame pacing (applied and saved at once: no risk for the picture)
            GUILayout.Space(16);
            GUILayout.BeginHorizontal();
            GUILayout.Label(UiText.DisplayFpsCap, _label, GUILayout.Width(RowLabelW), GUILayout.Height(44));
            if (DropButton(3, UiText.FpsCapName(dm.FpsCap)))
            {
                OpenFpsList(dm);
            }

            GUILayout.EndHorizontal();
            GUILayout.Space(4);
            bool vsync = Check(dm.VSync, UiText.DisplayVSync);
            if (vsync != dm.VSync)
            {
                dm.SetVSync(vsync);
            }

            double hz = dm.Current.Hz > 1 ? dm.Current.Hz : dm.DesktopHz;
            GUI.color = dim;
            GUILayout.Label(UiText.FrameSummary(dm.VSync, dm.FpsCap, hz, dm.Limit), _labelSmall);
            GUI.color = Color.white;
            GUILayout.Space(12);
            DrawQualityRow();
        }

        private void StageMode(DisplayManager dm, DisplayWindowMode mode)
        {
            _staged.Mode = mode;
            _stagedDirty = true;
            var sizes = dm.SizesFor(mode);
            if (!sizes.Contains((_staged.Width, _staged.Height)) && sizes.Count > 0)
            {
                // the desktop size when it is offered, otherwise the largest one that is
                int i = sizes.IndexOf((dm.DesktopWidth, dm.DesktopHeight));
                var pick = sizes[i >= 0 ? i : 0];
                _staged.Width = pick.Width;
                _staged.Height = pick.Height;
            }

            StageRefresh(dm);
        }

        private void StageRefresh(DisplayManager dm)
        {
            if (DisplayRules.RefreshSelectable(_staged.Mode)
                && DisplayRules.TryPickRefresh(dm.Modes, _staged.Width, _staged.Height, _staged.Hz > 1 ? _staged.Hz : dm.DesktopHz, out var rate))
            {
                _staged.RefreshNumerator = rate.RefreshNumerator;
                _staged.RefreshDenominator = rate.RefreshDenominator;
            }
        }

        private void OpenResolutionList(DisplayManager dm)
        {
            var sizes = dm.SizesFor(_staged.Mode);
            var labels = new List<string>(sizes.Count);
            foreach (var s in sizes)
            {
                labels.Add(DisplayRules.SizeLabel(s.Width, s.Height));
            }

            OpenDropdown(1, labels, sizes.IndexOf((_staged.Width, _staged.Height)), i =>
            {
                _staged.Width = sizes[i].Width;
                _staged.Height = sizes[i].Height;
                _stagedDirty = true;
                StageRefresh(dm);
            });
        }

        private void OpenRefreshList(DisplayManager dm)
        {
            if (!DisplayRules.RefreshSelectable(_staged.Mode))
            {
                return;
            }

            var rates = dm.RatesFor(_staged.Width, _staged.Height);
            var labels = new List<string>(rates.Count);
            int selected = -1;
            for (int i = 0; i < rates.Count; i++)
            {
                labels.Add(UiText.HzValue(rates[i].Hz));
                if (System.Math.Abs(rates[i].Hz - _staged.Hz) < 0.5)
                {
                    selected = i;
                }
            }

            OpenDropdown(2, labels, selected, i =>
            {
                _staged.RefreshNumerator = rates[i].RefreshNumerator;
                _staged.RefreshDenominator = rates[i].RefreshDenominator;
                _stagedDirty = true;
            });
        }

        private void OpenFpsList(DisplayManager dm)
        {
            var labels = new List<string>();
            foreach (int cap in DisplayRules.FpsCaps)
            {
                labels.Add(UiText.FpsCapName(cap));
            }

            OpenDropdown(3, labels, System.Array.IndexOf(DisplayRules.FpsCaps, dm.FpsCap), i => dm.SetFpsCap(DisplayRules.FpsCaps[i]));
        }

        private bool DropButton(int id, string text)
        {
            bool clicked = GUILayout.Button(text, _dropButton, GUILayout.Height(44), GUILayout.Width(DropW));
            var r = GUILayoutUtility.GetLastRect();
            if (Event.current.type == EventType.Repaint)
            {
                _dropAnchors[id] = new Rect(r.x + _settingsOrigin.x, r.y + _settingsOrigin.y, r.width, r.height);
                GUI.color = new Color(1f, 1f, 1f, GUI.enabled ? 0.9f : 0.4f);
                GUI.Label(new Rect(r.xMax - 40f, r.y, 30f, r.height), _dropArrow, _dropItem);
                GUI.color = Color.white;
            }

            return clicked && GUI.enabled;
        }

        private void OpenDropdown(int id, List<string> items, int selected, System.Action<int> pick)
        {
            if (items.Count == 0)
            {
                return;
            }

            _dropdown = id;
            _dropItems.Clear();
            _dropItems.AddRange(items);
            _dropSelected = selected;
            _dropPick = pick;
            int rows = Mathf.Min(DropMaxRows, items.Count);
            _dropScroll = Mathf.Clamp((selected - rows / 2) * DropRowH, 0f, MaxDropScroll());
            root?.PlaySound(SfxKind.Click, 0.6f);
        }

        private float MaxDropScroll() => Mathf.Max(0f, (_dropItems.Count - DropMaxRows) * DropRowH);

        private Rect DropListRect()
        {
            var a = _dropAnchors[Mathf.Clamp(_dropdown, 0, 3)];
            int rows = Mathf.Min(DropMaxRows, _dropItems.Count);
            float h = rows * DropRowH + 8f;
            float y = a.yMax + 2f;
            if (y + h > RefHeight - 10f)
            {
                y = a.y - h - 2f; // not enough room below: open upwards
            }

            return new Rect(a.x, y, a.width, h);
        }

        private void HandleDropdownInput()
        {
            if (_closePopupRequested)
            {
                _closePopupRequested = false;
                _dropdown = 0;
            }

            if (_dropdown == 0)
            {
                return;
            }

            var e = Event.current;
            var list = DropListRect();
            if (e.type == EventType.MouseDown)
            {
                if (list.Contains(e.mousePosition))
                {
                    int i = Mathf.FloorToInt((e.mousePosition.y - list.y - 4f + _dropScroll) / DropRowH);
                    if (i >= 0 && i < _dropItems.Count)
                    {
                        var pick = _dropPick;
                        _dropdown = 0;
                        pick?.Invoke(i);
                        root?.PlaySound(SfxKind.Click, 0.6f);
                    }
                }
                else
                {
                    _dropdown = 0;
                }

                e.Use();
            }
            else if (e.type == EventType.ScrollWheel)
            {
                _dropScroll = Mathf.Clamp(_dropScroll + Mathf.Sign(e.delta.y) * DropRowH * 2f, 0f, MaxDropScroll());
                e.Use();
            }
        }

        private void DrawDropdownPopup()
        {
            if (_dropdown == 0 || Event.current.type != EventType.Repaint)
            {
                return;
            }

            var list = DropListRect();
            GUI.color = new Color(0.02f, 0.035f, 0.06f, 0.97f);
            GUI.DrawTexture(list, _white);
            GUI.color = Color.white;
            GUI.Box(list, GUIContent.none, _box);
            GUI.BeginClip(new Rect(list.x, list.y + 4f, list.width, list.height - 8f));
            Vector2 mouse = Event.current.mousePosition;
            float clipH = list.height - 8f;
            for (int i = 0; i < _dropItems.Count; i++)
            {
                float y = i * DropRowH - _dropScroll;
                if (y < -DropRowH || y > clipH)
                {
                    continue;
                }

                var row = new Rect(6f, y, list.width - 12f, DropRowH - 2f);
                if (i == _dropSelected)
                {
                    GUI.DrawTexture(row, _white, ScaleMode.StretchToFill, true, 0f, new Color(UiTheme.Orange.r, UiTheme.Orange.g, UiTheme.Orange.b, 0.22f), 0f, 0f);
                    GUI.DrawTexture(new Rect(row.x, row.y + 6f, 3f, row.height - 12f), _white, ScaleMode.StretchToFill, true, 0f, UiTheme.Orange, 0f, 0f);
                }
                else if (row.Contains(mouse))
                {
                    GUI.DrawTexture(row, _white, ScaleMode.StretchToFill, true, 0f, new Color(1f, 1f, 1f, 0.08f), 0f, 0f);
                }

                GUI.Label(new Rect(row.x + 16f, row.y, row.width - 24f, row.height), _dropItems[i], _dropItem);
            }

            GUI.EndClip();
            if (_dropItems.Count > DropMaxRows)
            {
                // scroll position
                float track = list.height - 16f;
                float thumb = track * DropMaxRows / _dropItems.Count;
                float t = MaxDropScroll() > 0f ? _dropScroll / MaxDropScroll() : 0f;
                GUI.DrawTexture(new Rect(list.xMax - 7f, list.y + 8f + (track - thumb) * t, 3f, thumb), _white, ScaleMode.StretchToFill, true, 0f,
                    new Color(1f, 1f, 1f, 0.45f), 0f, 0f);
            }
        }

        private void DrawDisplayConfirm(float width, DisplayManager dm)
        {
            var c = dm.Confirmation;
            DrawDialog(width, UiText.DisplayConfirmTitle, UiText.DisplayConfirmBody(c.Candidate, c.ShownSeconds), UiText.DisplayConfirmCancel,
                UiText.DisplayConfirmKeep, out bool cancel, out bool keep);
            // countdown bar along the bottom edge of the dialog
            var r = LastDialogRect;
            float f = Mathf.Clamp01((float)(c.SecondsLeft / DisplayRules.ConfirmSeconds));
            GUI.DrawTexture(new Rect(r.x + 22f, r.yMax - 10f, (r.width - 44f) * f, 3f), _white, ScaleMode.StretchToFill, true, 0f, UiTheme.Orange, 0f, 1.5f);
            if (cancel)
            {
                dm.Revert();
            }
            else if (keep)
            {
                dm.Keep();
            }
        }

        private float SliderRow(string label, float value, float min, float max, string shown)
        {
            // A12: the label column wraps and the row grows with it (long English labels used to overlap the next row)
            const float labelW = 360f;
            float h = Mathf.Max(46f, _label.CalcHeight(new GUIContent(label), labelW) + 10f);
            GUILayout.BeginHorizontal(GUILayout.Height(h));
            GUILayout.Label(label, _label, GUILayout.Width(labelW), GUILayout.Height(h));
            GUILayout.BeginVertical();
            GUILayout.Space(h * 0.5f - 7f);
            float v = GUILayout.HorizontalSlider(value, min, max, GUILayout.Width(300));
            GUILayout.EndVertical();
            GUILayout.Space(20);
            GUILayout.Label(shown, _label, GUILayout.Width(110), GUILayout.Height(h));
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

            if (GUILayout.Button("+500 000 кредитов и все исследования (отладка M13)", _button))
            {
                s.Wallet.TryAdd(ResourceKind.Credits, 500_000);
                s.DebugCompleteAllResearch();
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
            // a thin dark outline plus a soft drop shadow: readable over bright cabin walls and the lit Earth
            var c = GUI.color;
            GUI.color = new Color(0f, 0.01f, 0.03f, 0.55f * c.a);
            GUI.Label(new Rect(r.x - 1, r.y, r.width, r.height), text, style);
            GUI.Label(new Rect(r.x + 1, r.y, r.width, r.height), text, style);
            GUI.Label(new Rect(r.x, r.y - 1, r.width, r.height), text, style);
            GUI.Label(new Rect(r.x, r.y + 1, r.width, r.height), text, style);
            GUI.color = new Color(0f, 0f, 0f, 0.7f * c.a);
            GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), text, style);
            GUI.color = c;
            GUI.Label(r, text, style);
        }

        private GUIStyle _journalEntry;

        /// <summary>Shortens a one-line label with «…» so it fits <paramref name="maxWidth"/> instead of being cut mid-word.</summary>
        public static string Ellipsize(string text, GUIStyle style, float maxWidth)
        {
            if (string.IsNullOrEmpty(text) || style.CalcSize(new GUIContent(text)).x <= maxWidth)
            {
                return text;
            }

            int lo = 0, hi = text.Length;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (style.CalcSize(new GUIContent(text.Substring(0, mid).TrimEnd() + "…")).x <= maxWidth)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid - 1;
                }
            }

            return text.Substring(0, lo).TrimEnd() + "…";
        }

        private static bool Blink() => Mathf.Repeat(Time.unscaledTime, 0.6f) < 0.3f;

        /// <summary>
        /// M15.1 themed check box row: the whole row is clickable, the box is a fixed square (see
        /// <see cref="UiTheme.DrawCheckBox"/>), hover is shown, and Space/Enter toggles the hovered row.
        /// Returns the new value; the caller writes it to the setting (GameSettings persists only real changes).
        /// </summary>
        private bool Check(bool value, string text)
        {
            bool result = GUILayout.Toggle(value, text, _toggle, GUILayout.Height(40));
            var row = GUILayoutUtility.GetLastRect();
            var e = Event.current;
            bool hover = row.Contains(e.mousePosition);
            if (hover && e.type == EventType.KeyDown && (e.keyCode == KeyCode.Space || e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
            {
                result = !value;
                e.Use();
            }

            if (e.type == EventType.Repaint)
            {
                UiTheme.DrawCheckBox(row, result, hover);
            }

            return result;
        }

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
            // A12 dialog typography: wrapped title and body, wrapping buttons
            _dialogTitle = UiTheme.Label(GUI.skin.label, 30, bold: true);
            _dialogTitle.wordWrap = true;
            _dialogTitle.alignment = TextAnchor.UpperLeft;
            _dialogBody = UiTheme.Label(GUI.skin.label, 22);
            _dialogBody.wordWrap = true;
            _dialogBody.alignment = TextAnchor.UpperLeft;
            _buttonWrap = new GUIStyle(_button) { wordWrap = true };
            // Art V1 wave B (board 14): title/pause entries are left aligned with a line icon in front
            _menuButton = new GUIStyle(_button) { alignment = TextAnchor.MiddleLeft, padding = new RectOffset(66, 14, 4, 4) };
            _labelBold = UiTheme.Label(GUI.skin.label, 22, bold: true);
            _labelSmallShop = UiTheme.Label(GUI.skin.label, 18);
            _labelCenterSmall = UiTheme.Label(GUI.skin.label, 18);
            _labelCenterSmall.alignment = TextAnchor.MiddleCenter;
            UiTheme.ThemeSkin(GUI.skin);
        }
    }
}

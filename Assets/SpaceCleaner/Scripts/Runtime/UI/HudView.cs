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
        private Texture2D _white;
        private float _startTime;
        private bool _confirmNewGame;
        private float _fps;

        public void Setup(GameRoot gameRoot) => root = gameRoot;

        private void Start()
        {
            _startTime = Time.unscaledTime;
            _white = Texture2D.whiteTexture;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt > 0f)
            {
                _fps = Mathf.Lerp(_fps, 1f / dt, 0.05f);
            }

            if (root != null && !root.IsPaused)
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

            DrawOxygenVignette(s, width);
            DrawStatusPanel(s);
            DrawCrosshairAndPrompt(width);
            DrawMessages(width);
            DrawAutopilot(width);

            if (Time.unscaledTime - _startTime < controlsHintSeconds && !root.IsPaused && !root.ShopOpen)
            {
                GUI.Label(new Rect(20, RefHeight - 100, width - 40, 90), UiText.Controls, _label);
            }

            if (root.ShopOpen)
            {
                DrawShop(s, width);
            }

            if (root.InventoryOpen)
            {
                DrawInventory(s, width);
            }

            if (root.IsPaused)
            {
                DrawPauseMenu(width);
            }

            if (root.DebugOpen)
            {
                DrawDebug(s);
            }

            GUI.matrix = Matrix4x4.identity;
        }

        private void DrawStatusPanel(GameSession s)
        {
            var panel = new Rect(20, 20, 470, 230);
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

            Bar(new Rect(35, 35, 440, 28), (float)s.Oxygen.Fraction, oxygenColor, UiText.Oxygen(s.Oxygen.Current));
            float cargo = s.Inventory.CapacityUnits > 0 ? (float)s.Inventory.UsedUnits / s.Inventory.CapacityUnits : 0f;
            Bar(new Rect(35, 72, 440, 28), cargo, s.Inventory.IsFull ? new Color(1f, 0.55f, 0.2f) : new Color(0.55f, 0.85f, 0.45f),
                UiText.Cargo(s.Inventory.UsedUnits, s.Inventory.CapacityUnits));

            GUI.Label(new Rect(35, 110, 440, 28), UiText.Credits(s.Wallet.Credits), _label);
            GUI.Label(new Rect(35, 140, 440, 28), UiText.Fuel(s.Wallet.Fuel, s.Balance.FuelReturnTarget), _label);
            GUI.Label(new Rect(35, 170, 440, 28), UiText.Cleaned(s.CleanedFraction), _label);
            var zone = root.CurrentOxygenZone;
            if (zone != null)
            {
                GUI.color = new Color(0.5f, 0.9f, 1f);
                GUI.Label(new Rect(35, 205, 440, 28), UiText.InZone(zone.Label), _label);
                GUI.color = Color.white;
            }
        }

        private void DrawCrosshairAndPrompt(float width)
        {
            float cx = width * 0.5f, cy = RefHeight * 0.5f;
            var target = root.Interactor != null ? root.Interactor.Target : null;
            GUI.color = target != null ? new Color(1f, 0.85f, 0.3f) : new Color(1f, 1f, 1f, 0.7f);
            float size = target != null ? 10f : 6f;
            GUI.DrawTexture(new Rect(cx - size * 0.5f, cy - size * 0.5f, size, size), _white);
            GUI.color = Color.white;

            if (target != null)
            {
                Shadowed(new Rect(cx - 400, cy + 30, 800, 36), target.GetPrompt(root), _labelCenter);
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
            var rect = new Rect(width * 0.5f - 300, 260, 600, 440);
            GUI.Box(rect, GUIContent.none, _box);
            GUILayout.BeginArea(new Rect(rect.x + 25, rect.y + 20, rect.width - 50, rect.height - 40));
            GUILayout.Label(UiText.InventoryTitle + "   " + UiText.Cargo(s.Inventory.UsedUnits, s.Inventory.CapacityUnits), _labelBig);
            var summary = root.GetCarriedSummary();
            if (summary.Count == 0)
            {
                GUILayout.Label(UiText.InventoryEmpty, _label);
            }

            foreach (var kv in summary)
            {
                GUILayout.Label("• " + kv.Key + " × " + kv.Value, _label);
            }

            GUILayout.Space(16);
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
            Bar(r, root.TravelProgress, new Color(0.3f, 0.75f, 1f), UiText.AutopilotStatus(root.TravelDestination, root.TravelSecondsLeft));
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
            GUILayout.Space(12);

            foreach (var branch in GameSession.ShopBranches)
            {
                var offer = s.GetShopOffer(branch);
                GUILayout.BeginVertical(_box);
                GUILayout.BeginHorizontal();
                GUILayout.Label(UiText.BranchName(branch) + "   " + UiText.ShopLevel(offer.OwnedLevels, offer.TotalLevels), _labelBig);
                GUILayout.FlexibleSpace();
                GUILayout.Label("сейчас: " + UiText.BranchEffect(branch, CurrentValue(s, branch)), _label, GUILayout.Width(330));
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
                    string line = next.DisplayName + " → " + UiText.BranchEffect(branch, value);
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
            if (GUILayout.Button(UiText.ShopClose, _button, GUILayout.Height(52)))
            {
                root.SetShopOpen(false);
            }

            GUILayout.EndArea();
        }

        private static double CurrentValue(GameSession s, UpgradeEffectKind branch)
        {
            switch (branch)
            {
                case UpgradeEffectKind.InventoryCapacity: return s.Inventory.CapacityUnits;
                case UpgradeEffectKind.OxygenCapacity: return s.Oxygen.Capacity;
                case UpgradeEffectKind.JetpackSpeedPercent: return s.JetpackSpeedMultiplier;
                default: return 0;
            }
        }

        private void DrawPauseMenu(float width)
        {
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(new Rect(0, 0, width, RefHeight), _white);
            GUI.color = Color.white;

            var rect = new Rect(width * 0.5f - 280, 250, 560, 520);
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
            GUI.Label(new Rect(width * 0.5f - 280, 780, 560, 30), UiText.Title, _labelCenter);
        }

        private void DrawDebug(GameSession s)
        {
            var rect = new Rect(20, 270, 470, 500);
            GUI.Box(rect, GUIContent.none, _box);
            GUILayout.BeginArea(new Rect(rect.x + 20, rect.y + 15, rect.width - 40, rect.height - 30));
            GUILayout.Label("ОТЛАДКА (только редактор / dev-сборка)", _label);
            GUILayout.Label("FPS ≈ " + Mathf.RoundToInt(_fps) + "   Видимого мусора: " + (root.Field != null ? root.Field.VisibleCount : 0), _label);
            bool ok = s.CheckInvariants(out string problem);
            GUILayout.Label("Инварианты: " + (ok ? "OK" : "ОШИБКА: " + problem), _label);
            GUILayout.Label("Мир/груз/сожжено: " + s.Ledger.WorldUnits + " / " + s.Ledger.CarriedUnits + " / " + s.Ledger.RecycledUnits, _label);
            GUILayout.Label("Капсула: " + UiText.LocationName(s.CapsuleLocation) + "   Режим: " + (root.Player != null ? root.Player.Mode.ToString() : "-"), _label);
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

            if (GUILayout.Button("Сохранить сейчас", _button))
            {
                root.SaveNow(announce: true);
            }

            GUILayout.Label("Файл сохранения: " + root.SavePath, _label);
            GUILayout.EndArea();
        }

        private void Bar(Rect r, float fraction, Color color, string text)
        {
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(r, _white);
            GUI.color = color;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width * Mathf.Clamp01(fraction), r.height), _white);
            GUI.color = Color.white;
            Shadowed(new Rect(r.x + 10, r.y, r.width - 10, r.height), text, _label);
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

            _label = new GUIStyle(GUI.skin.label) { fontSize = 22, wordWrap = true };
            _label.normal.textColor = Color.white;
            _labelBig = new GUIStyle(_label) { fontSize = 30, fontStyle = FontStyle.Bold };
            _labelCenter = new GUIStyle(_label) { alignment = TextAnchor.MiddleCenter, fontSize = 24 };
            _box = new GUIStyle(GUI.skin.box);
            _button = new GUIStyle(GUI.skin.button) { fontSize = 22 };
        }
    }
}

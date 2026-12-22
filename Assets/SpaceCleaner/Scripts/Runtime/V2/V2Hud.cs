using System.Collections.Generic;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// V2 scanner and the modal screens (title, pause, ship shop terminal, extended statistics on Tab, the result screen), drawn
    /// with the existing hologram theme (UiTheme) at a 1920x1080 reference scale. V2.2: the in-game HUD is the approved V1 HUD
    /// (<see cref="V2HudCanvas"/>); this class only draws modals and the scanner's world markers. Every purchase goes through
    /// V2Root.TryBuy (Core rules).
    /// </summary>
    public sealed class V2Hud : MonoBehaviour
    {
        private const float RefH = 1080f;
        private const float ScanCooldown = 5f;
        private const float ScanShow = 12f;
        private const float ScanRadius = 90f;

        private V2Root _root;
        private GUIStyle _label, _small, _big, _title, _button, _box, _center, _tab;
        private V2ShopCategory _tab0 = V2ShopCategory.Tools;
        private Vector2 _scroll;
        private static float _scanCd;
        private float _scanLeft;
        private readonly List<int> _scanMarks = new List<int>();

        /// <summary>Scanner pulses fired (the wrist computer lifts on each).</summary>
        public static int ScanPulses { get; private set; }

        public static bool ScanReady => _scanCd <= 0f;

        public void Setup(V2Root root) => _root = root;

        public IReadOnlyList<int> ScanMarks => _scanMarks;

        /// <summary>QA captures only: allows a pulse right away.</summary>
        public void ResetScanCooldown() => _scanCd = 0f;

        private void Update()
        {
            if (_root == null || _root.Game == null)
            {
                return;
            }

            _scanCd -= Time.deltaTime;
            bool wasShowing = _scanLeft > 0f;
            _scanLeft -= Time.deltaTime;
            if (wasShowing && _scanLeft <= 0f)
            {
                EndScan(); // the highlight ends with the scan
            }
            else if (_scanLeft > 0f && _root.SelectedTool != _scanTool)
            {
                SelectForTool(); // another tool in hand: highlight what that tool can take
            }
            var f = _root.Input != null ? _root.Input.Frame : default;
            if ((f.TrackPressed || f.FlashlightPressed) && !_root.IsModalOpen)
            {
                Scan();
            }
        }

        /// <summary>
        /// Scanner pulse (F): marks rare finds nearby for a few seconds; it never reveals anything beyond these markers. After 95 %
        /// the remaining objects are marked by the HUD anyway (V2Remaining).
        /// </summary>
        public void Scan()
        {
            if (_scanCd > 0f)
            {
                _root.Play(SfxKind.Denied, 0.4f);
                return;
            }

            _scanCd = ScanCooldown;
            _scanLeft = ScanShow;
            ScanPulses++;
            _scanMarks.Clear();
            var g = _root.Game;
            var p = _root.Player.Head.position;
            // V2.3 (measured: a 90 m sweep of ~40,000 objects per pulse cost 57 ms frames): the rare finds come from their own
            // list of 750 IDs, never from a sweep of the field
            if (_rareIds == null)
            {
                var list = new List<int>(800);
                for (int id = 0; id < _root.Field.Count; id++)
                {
                    if (g.Specs[id].Rare != V2Rare.None)
                    {
                        list.Add(id);
                    }
                }

                _rareIds = list.ToArray();
            }

            foreach (int id in _rareIds)
            {
                if (_scanMarks.Count < 64 && g.Ledger.IsInField(id) && (_root.PositionOf(id) - p).sqrMagnitude <= ScanRadius * ScanRadius)
                {
                    _scanMarks.Add(id);
                }
            }

            SelectForTool();
            _root.Play(SfxKind.ScanPulse);
            if (_scanMarks.Count > 0)
            {
                _root.Play(SfxKind.ScanPing, 0.7f);
            }
        }

        // ------------------------------------------------------------------ V2.3: tool-aware scanner highlight

        private const int MaxFarMarks = 120;
        private const float FarMarkRadius = 60f;
        private readonly List<int> _scanFit = new List<int>();
        private readonly List<int> _scanFar = new List<int>();
        private int[] _rareIds;
        private int[] _farIds = new int[4096];
        private float[] _farKeys = new float[4096];
        private int _farN;
        private V2Tool _scanTool;

        /// <summary>Objects the scanner highlights for the tool in hand (near tier tinted, far ones marked); empty after the scan.</summary>
        public IReadOnlyList<int> ScanFit => _scanFit;

        /// <summary>Seconds the current scan still shows (0 when none).</summary>
        public float ScanShowing => Mathf.Max(0f, _scanLeft);

        /// <summary>
        /// Keeps the objects the selected tool can take — size and power (max size), material (the magnet only metal), the
        /// grabber's minimum size and the ledger state — via the shared V2ToolRules. Re-run when the player switches tools.
        /// </summary>
        private void SelectForTool()
        {
            _scanTool = _root.SelectedTool;
            _scanFit.Clear();
            _scanFar.Clear();
            var reach = _root.ReachOf(_scanTool);
            var ledger = _root.Game.Ledger;
            var specs = _root.Game.Specs;
            var field = _root.Field;
            V2Space.ToField(_root.Player.Head.position, out float fx, out float fy, out float fz);
            float near2 = V2FieldView.NearRadius * V2FieldView.NearRadius;
            _farN = 0;
            // one bounded query per pulse or tool switch (never per frame): the near tier is tinted, the nearest far ones get a dot
            field.QuerySphere(fx, fy, fz, FarMarkRadius, id =>
            {
                if (specs[id].Rare != V2Rare.None || !V2ToolRules.CanTake(reach, ledger, id))
                {
                    return; // rare finds keep their own markers
                }

                float dx = field.X[id] - fx, dy = field.Y[id] - fy, dz = field.Z[id] - fz;
                float d2 = dx * dx + dy * dy + dz * dz;
                if (d2 <= near2)
                {
                    _scanFit.Add(id);
                }
                else
                {
                    if (_farN == _farIds.Length)
                    {
                        System.Array.Resize(ref _farIds, _farN * 2);
                        System.Array.Resize(ref _farKeys, _farN * 2);
                    }

                    _farIds[_farN] = id;
                    _farKeys[_farN] = d2;
                    _farN++;
                }
            });
            System.Array.Sort(_farKeys, _farIds, 0, _farN); // precomputed keys: no position lookups inside the sort
            for (int i = 0; i < _farN && i < MaxFarMarks; i++)
            {
                _scanFar.Add(_farIds[i]);
                _scanFit.Add(_farIds[i]);
            }

            _root.FieldView?.SetScanHighlight(_scanFit);
        }

        private void EndScan()
        {
            _scanFit.Clear();
            _scanFar.Clear();
            _root.FieldView?.ClearScanHighlight();
        }

        private void Styles()
        {
            if (_label != null)
            {
                return;
            }

            UiTheme.Ensure();
            var skin = GUI.skin;
            _label = UiTheme.Label(skin.label, 22);
            _small = UiTheme.Label(skin.label, 18);
            _small.normal.textColor = UiTheme.TextMuted;
            _big = UiTheme.Label(skin.label, 34, true);
            _title = UiTheme.Label(skin.label, 46, true);
            _title.alignment = TextAnchor.MiddleCenter;
            _center = UiTheme.Label(skin.label, 20);
            _center.alignment = TextAnchor.MiddleCenter;
            _button = UiTheme.Button(skin.button, 22);
            _tab = UiTheme.Button(skin.button, 21);
            _box = UiTheme.Box(skin.box);
        }

        private void OnGUI()
        {
            if (_root == null || _root.Game == null)
            {
                return;
            }

            Styles();
            float scale = Screen.height / RefH;
            float w = Screen.width / scale;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            if (_root.CutsceneRunning)
            {
                return;
            }

            if (!_root.IsModalOpen && !GameSettings.HudHidden)
            {
                DrawScanMarkers(w);
            }

            if (_root.ShopOpen)
            {
                DrawShop(w);
            }

            if (_root.StatsOpen)
            {
                DrawStats(w);
            }

            if (_root.Paused)
            {
                DrawPause(w);
            }

            if (_root.TitleOpen)
            {
                DrawTitle(w);
            }

            if (_root.ResultOpen)
            {
                DrawResult(w);
            }
        }

        // ------------------------------------------------------------------ scanner markers

        private void DrawScanMarkers(float w)
        {
            var cam = _root.ViewCamera;
            if (cam == null || _scanLeft <= 0f)
            {
                return;
            }

            float scale = Screen.height / RefH;
            var me = cam.transform.position;
            var g = _root.Game;
            // V2.3: far objects the tool in hand can take (the near ones are tinted in the world); a quiet dot, fading with the scan
            var dot = new Color(0.45f, 0.9f, 1f, Mathf.Clamp01(_scanLeft / 2f) * 0.85f);
            foreach (int piece in _scanFar)
            {
                if (!g.Ledger.IsInField(piece))
                {
                    continue;
                }

                var sp = cam.WorldToScreenPoint(_root.PositionOf(piece));
                if (sp.z < 0f)
                {
                    continue;
                }

                float x = sp.x / scale, y = (Screen.height - sp.y) / scale;
                if (x < 0 || x > w || y < 0 || y > RefH)
                {
                    continue;
                }

                var old = GUI.color;
                GUI.color = dot;
                GUI.Label(new Rect(x - 12, y - 14, 24, 28), "●", _center);
                GUI.color = old;
            }

            foreach (int piece in _scanMarks)
            {
                if (!g.Ledger.IsInField(piece))
                {
                    continue;
                }

                var rare = g.Ledger.RareOf(piece);
                var pos = _root.PositionOf(piece);
                bool close = (pos - me).sqrMagnitude < 25f * 25f;
                string label = close ? "◆ " + V2Text.RareName(rare) : "◆";
                Marker(cam, scale, w, pos, label, RareColor(rare), close);
            }
        }

        public static Color RareColor(V2Rare r)
        {
            switch (r)
            {
                case V2Rare.ValuablesContainer: return new Color(1f, 0.78f, 0.25f);
                case V2Rare.FlightRecorder: return new Color(1f, 0.5f, 0.2f);
                case V2Rare.ComputeModule: return new Color(0.3f, 0.85f, 1f);
                default: return new Color(1f, 0.4f, 0.95f);
            }
        }

        private void Marker(Camera cam, float scale, float w, Vector3 world, string label, Color color, bool showDistance)
        {
            var sp = cam.WorldToScreenPoint(world);
            if (sp.z < 0f)
            {
                return;
            }

            float x = sp.x / scale, y = (Screen.height - sp.y) / scale;
            if (x < 0 || x > w || y < 0 || y > RefH)
            {
                return;
            }

            float dist = Vector3.Distance(cam.transform.position, world);
            var old = GUI.color;
            GUI.color = color;
            GUI.Label(new Rect(x - 120, y - 14, 240, 48), showDistance ? label + "\n" + dist.ToString("0") + (UiText.En ? " m" : " м") : label, _center);
            GUI.color = old;
        }

        // ------------------------------------------------------------------ shop

        private static readonly V2ShopCategory[] Tabs = { V2ShopCategory.Tools, V2ShopCategory.Gear, V2ShopCategory.Furnace, V2ShopCategory.Equipment, V2ShopCategory.Automation };

        private void DrawShop(float w)
        {
            var g = _root.Game;
            var r = new Rect(w * 0.5f - 660, 70, 1320, RefH - 140);
            GUI.Box(r, GUIContent.none, _box);
            GUI.Label(new Rect(r.x + 24, r.y + 14, 700, 44), V2Text.ShopTitle, _big);
            GUI.Label(new Rect(r.x + 760, r.y + 22, 540, 32), V2Text.CreditsLabel + ": <color=#F5BD37><b>" + V2Text.N(g.Wallet.WholeCredits) + "</b></color>", _label);
            for (int i = 0; i < Tabs.Length; i++)
            {
                var c = Tabs[i];
                if (GUI.Toggle(new Rect(r.x + 24 + i * 254, r.y + 70, 246, 46), _tab0 == c, V2Text.Category(c), _tab) && _tab0 != c)
                {
                    _tab0 = c;
                    _scroll = Vector2.zero;
                }
            }

            var list = new Rect(r.x + 24, r.y + 130, r.width - 48, r.height - 250);
            int rows = 0;
            foreach (var it in g.Catalog.Items)
            {
                if (it.Category == _tab0)
                {
                    rows++;
                }
            }

            _scroll = GUI.BeginScrollView(list, _scroll, new Rect(0, 0, list.width - 24, rows * 86));
            int row = 0;
            foreach (var it in g.Catalog.Items)
            {
                if (it.Category != _tab0)
                {
                    continue;
                }

                DrawItem(new Rect(0, row * 86, list.width - 24, 80), it);
                row++;
            }

            GUI.EndScrollView();

            // return home: shown in the terminal, enabled only by both victory conditions
            var bottom = new Rect(r.x + 24, r.yMax - 110, r.width - 48, 90);
            if (g.Endgame.State == V2EndState.Ready)
            {
                if (GUI.Button(new Rect(bottom.x, bottom.y, 520, 64), V2Text.ReturnHome, _button))
                {
                    _root.TryLaunchHome();
                }
            }
            else
            {
                GUI.Label(new Rect(bottom.x, bottom.y + 16, 900, 32), V2Text.NotReady(g.Ledger.RemainingOriginals, g.Tank.Fraction), _small);
            }

            if (GUI.Button(new Rect(r.xMax - 284, bottom.y, 260, 64), V2Text.Close, _button))
            {
                _root.SetShopOpen(false);
            }
        }

        private void DrawItem(Rect r, V2ShopItem it)
        {
            var g = _root.Game;
            int level = g.Shop.LevelOf(it.Id);
            GUI.Box(r, GUIContent.none, _box);
            string name = UiText.En ? it.NameEn : it.NameRu;
            GUI.Label(new Rect(r.x + 16, r.y + 8, 460, 30), "<b>" + name + "</b>", _label);
            GUI.Label(new Rect(r.x + 16, r.y + 42, 460, 26), V2Text.Level(level, it.MaxLevel), _small);
            string now = level > 0 ? Effect(it, level - 1) : StartEffect(it), next = level < it.MaxLevel ? Effect(it, level) : null;
            GUI.Label(new Rect(r.x + 480, r.y + 10, 440, 60), V2Text.ShopNow + ": " + (now ?? "—") + (next != null ? "\n" + V2Text.ShopNext + ": <color=#73DB80>" + next + "</color>" : ""), _small);
            long price = g.Catalog.NextPriceCents(it, g.Shop);
            var buy = new Rect(r.xMax - 300, r.y + 12, 284, 56);
            if (price < 0)
            {
                GUI.Label(buy, V2Text.MaxLevel, _center);
                return;
            }

            if (!g.Catalog.PrerequisiteMet(it, g.Shop))
            {
                var req = g.Catalog.Find(it.RequiresItem);
                GUI.Label(buy, V2Text.NeedsItem(req != null ? (UiText.En ? req.NameEn : req.NameRu) : it.RequiresItem), _center);
                return;
            }

            bool afford = g.Wallet.CreditsCents >= price;
            GUI.enabled = afford;
            if (GUI.Button(buy, V2Text.Buy + "  " + V2Text.Credits(price), _button))
            {
                _root.TryBuy(it.Id);
            }

            GUI.enabled = true;
            if (!afford)
            {
                GUI.Label(new Rect(buy.x - 4, buy.yMax - 2, buy.width + 8, 20), "<color=#E7A04D>" + V2Text.NeedCredits(price - g.Wallet.CreditsCents) + "</color>", _small);
            }
        }

        /// <summary>The value before the first purchase of a line (start stats), so "now" is never empty.</summary>
        private static string StartEffect(V2ShopItem it)
        {
            var start = V2StatBlock.Start();
            string s = null;
            foreach (var e in it.Effects[0])
            {
                string line = V2Text.StatLine(e.Stat, start[e.Stat]);
                if (line != null)
                {
                    s = s == null ? line : s + ", " + line;
                }
            }

            return s;
        }

        private static string Effect(V2ShopItem it, int levelIndex)
        {
            if (levelIndex < 0 || levelIndex >= it.Effects.Count)
            {
                return null;
            }

            string s = null;
            foreach (var e in it.Effects[levelIndex])
            {
                string line = V2Text.StatLine(e.Stat, e.Value);
                if (line != null)
                {
                    s = s == null ? line : s + ", " + line;
                }
            }

            return s;
        }

        // ------------------------------------------------------------------ extended statistics (Tab)

        private void DrawStats(float w)
        {
            var g = _root.Game;
            var r = new Rect(w * 0.5f - 480, 90, 960, 880);
            GUI.Box(r, GUIContent.none, _box);
            GUI.Label(new Rect(r.x, r.y + 18, r.width, 56), V2Text.StatsTitle, _title);
            float y = r.y + 96;
            Line(r, ref y, V2Text.PlayTime, V2Text.Duration(g.PlaySeconds));
            Line(r, ref y, V2Text.ProgressLabel, V2Text.Progress(g.Ledger.BurnedOriginals, g.Ledger.OriginalCount));
            Line(r, ref y, V2Text.CreditsLabel + V2Text.PerMinute, V2Text.N((long)g.Meter.CreditsPerMinute(g.PlaySeconds)));
            Line(r, ref y, V2Text.IdsPerMinute, V2Text.N((long)g.Meter.IdsPerMinute(g.PlaySeconds)));
            int all = Mathf.Max(1, g.ManualOriginalsBurned + g.AutomatedOriginalsBurned);
            Line(r, ref y, V2Text.ManualShare, (g.ManualOriginalsBurned * 100 / all) + " % / " + (g.AutomatedOriginalsBurned * 100 / all) + " %");
            int h = Mathf.Min(V2Game.HourBuckets - 1, (int)(g.PlaySeconds / 3600));
            int hourAll = Mathf.Max(1, g.ManualByHour[h] + g.AutomatedByHour[h]);
            Line(r, ref y, V2Text.Automation + " (" + (h + 1) + (UiText.En ? " h" : " ч") + ")", (g.AutomatedByHour[h] * 100 / hourAll) + " %");
            Line(r, ref y, V2Text.Drones, _root.Fleet.CollectorCount + " / " + _root.Fleet.TransporterCount + " / " + _root.Fleet.HeavyCount);
            Line(r, ref y, V2Text.Buoys, (_root.Buoys.Owned - _root.Buoys.Unplaced) + " / " + _root.Buoys.Owned);
            Line(r, ref y, V2Text.FurnaceYield, "×" + (g.FurnaceStats.CreditYieldBp / 10000.0).ToString("0.0#"));
            Line(r, ref y, V2Text.FuelLabel, V2Text.Fuel(g.Tank.ContentMilli) + " / " + V2Text.Fuel(g.Tank.CapacityMilli));
            Line(r, ref y, V2Text.Earned, V2Text.Credits(g.Wallet.TotalEarnedCents));
            Line(r, ref y, V2Text.Spent, V2Text.Credits(g.Wallet.TotalSpentCents));
            Line(r, ref y, V2Text.RareIncome, V2Text.Credits(g.RareBonusPaidCents));
            Line(r, ref y, V2Text.OverflowIncome, V2Text.Credits(g.OverflowCreditsCents));
            if (GUI.Button(new Rect(r.xMax - 300, r.yMax - 84, 260, 60), V2Text.Close, _button))
            {
                _root.SetStatsOpen(false);
            }
        }

        // ------------------------------------------------------------------ menus

        private void DrawTitle(float w)
        {
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(0, 0, w, RefH), Texture2D.whiteTexture);
            GUI.color = old;
            GUI.Label(new Rect(0, 240, w, 80), V2Text.Title, _title);
            float x = w * 0.5f - 200;
            if (GUI.Button(new Rect(x, 420, 400, 64), V2Text.Continue, _button))
            {
                _root.CloseTitle();
            }

            if (GUI.Button(new Rect(x, 500, 400, 56), V2Text.Language, _button))
            {
                GameSettings.Language = UiText.En ? GameLanguage.Russian : GameLanguage.English;
                GameSettings.Save();
            }

            if (GUI.Button(new Rect(x, 572, 400, 56), _newGameArmed ? V2Text.NewGameConfirm : V2Text.NewGame, _button))
            {
                if (_newGameArmed)
                {
                    _newGameArmed = false;
                    _root.StartFreshRun();
                    _root.CloseTitle();
                }
                else
                {
                    _newGameArmed = true; // a second press confirms: never lose a run by one click
                }
            }

            if (GUI.Button(new Rect(x, 644, 400, 56), UiText.CreditsTitle, _button))
            {
                _creditsOpen = true;
            }

            if (GUI.Button(new Rect(x, 716, 400, 56), V2Text.Quit, _button))
            {
                _root.Quit();
            }

            DrawCredits(w);
        }

        private bool _newGameArmed;

        // ------------------------------------------------------------------ V2.3: credits (CC BY attribution of every shipped work)

        private bool _creditsOpen;
        private Vector2 _creditsScroll;
        private List<CreditsCatalog.Item> _creditsItems;

        /// <summary>The credits panel is open (title or pause).</summary>
        public bool CreditsOpen => _creditsOpen;

        /// <summary>Entries the credits panel lists (tests).</summary>
        public int CreditsEntryCount => _creditsItems?.Count ?? 0;

        public void OpenCredits()
        {
            _creditsOpen = true;
            _creditsItems ??= CreditsCatalog.Shipped(CreditsCatalog.ShippedOverlay()); // the list does not depend on drawing
        }

        private void DrawCredits(float w)
        {
            if (!_creditsOpen)
            {
                return;
            }

            _creditsItems ??= CreditsCatalog.Shipped(CreditsCatalog.ShippedOverlay());
            var r = new Rect(w * 0.5f - 560, 70, 1120, RefH - 140);
            GUI.Box(r, GUIContent.none, _box);
            GUI.Label(new Rect(r.x + 24, r.y + 14, 900, 44), UiText.CreditsTitle, _big);
            var list = new Rect(r.x + 24, r.y + 70, r.width - 48, r.height - 170);
            _creditsScroll = GUI.BeginScrollView(list, _creditsScroll, new Rect(0, 0, list.width - 24, 60 + _creditsItems.Count * 58));
            GUI.Label(new Rect(0, 0, list.width - 30, 50), "<b>" + GameBrand.Name + "</b>  v" + Application.version, _label);
            float y = 56;
            foreach (var it in _creditsItems)
            {
                GUI.Label(new Rect(0, y, list.width - 30, 28), "<b>" + it.Title + "</b> — " + it.Author + " · " + it.Licence, _label);
                GUI.Label(new Rect(0, y + 26, list.width - 30, 26), it.Url, _small);
                y += 58;
            }

            GUI.EndScrollView();
            if (GUI.Button(new Rect(r.xMax - 284, r.yMax - 84, 260, 60), V2Text.Close, _button))
            {
                _creditsOpen = false;
            }
        }

        private void DrawPause(float w)
        {
            var r = new Rect(w * 0.5f - 260, 300, 520, 420);
            GUI.Box(r, GUIContent.none, _box);
            GUI.Label(new Rect(r.x, r.y + 20, r.width, 60), V2Text.Paused, _title);
            if (GUI.Button(new Rect(r.x + 60, r.y + 110, 400, 60), V2Text.Resume, _button))
            {
                _root.SetPaused(false);
            }

            if (GUI.Button(new Rect(r.x + 60, r.y + 186, 400, 56), V2Text.Language, _button))
            {
                GameSettings.Language = UiText.En ? GameLanguage.Russian : GameLanguage.English;
                GameSettings.Save();
            }

            if (GUI.Button(new Rect(r.x + 60, r.y + 258, 400, 60), V2Text.SaveAndQuit, _button))
            {
                _root.Quit();
            }

            if (GUI.Button(new Rect(r.x + 60, r.y + 330, 400, 52), UiText.CreditsTitle, _button))
            {
                _creditsOpen = true;
            }

            DrawCredits(w);
        }

        private void DrawResult(float w)
        {
            var res = _root.Result;
            if (res == null)
            {
                return;
            }

            var r = new Rect(w * 0.5f - 480, 40, 960, 1000);
            GUI.Box(r, GUIContent.none, _box);
            GUI.Label(new Rect(r.x, r.y + 24, r.width, 64), V2Text.ResultTitle, _title);
            float y = r.y + 110;
            Line(r, ref y, V2Text.PlayTime, V2Text.Duration(res.PlaySeconds));
            Line(r, ref y, V2Text.Processed, V2Text.N(res.IdsBurned) + " / " + V2Text.N(_root.Game.Ledger.OriginalCount));
            Line(r, ref y, V2Text.FuelProduced, V2Text.FuelFull);
            Line(r, ref y, V2Text.Earned, V2Text.Credits(res.CreditsEarnedCents));
            Line(r, ref y, V2Text.Spent, V2Text.Credits(res.CreditsSpentCents));
            Line(r, ref y, V2Text.RareFound, res.RareBurned + " / " + res.RareCount);
            Line(r, ref y, V2Text.RareIncome, V2Text.Credits(res.RareBonusCents));
            Line(r, ref y, V2Text.OverflowIncome, V2Text.Credits(res.OverflowCreditsCents));
            Line(r, ref y, V2Text.DroneCount, (_root.Fleet.CollectorCount + _root.Fleet.TransporterCount + _root.Fleet.HeavyCount).ToString());
            Line(r, ref y, V2Text.Purchases, res.Purchases.ToString());
            int all = Mathf.Max(1, res.ManualOriginals + res.AutomatedOriginals);
            Line(r, ref y, V2Text.ManualShare, (res.ManualOriginals * 100 / all) + " % / " + (res.AutomatedOriginals * 100 / all) + " %");
            double minutes = System.Math.Max(1.0 / 60.0, res.PlaySeconds / 60.0);
            Line(r, ref y, V2Text.IdsPerMinute, (res.IdsBurned / minutes).ToString("0.0") + "   " + V2Text.CreditsLabel + V2Text.PerMinute + ": " + (V2Units.CentsToCredits(res.CreditsEarnedCents) / minutes).ToString("0"));
            if (GUI.Button(new Rect(r.x + 60, r.yMax - 100, 520, 64), V2Text.NewRun, _button))
            {
                _root.StartNextRun();
            }

            if (GUI.Button(new Rect(r.xMax - 340, r.yMax - 100, 280, 64), V2Text.Quit, _button))
            {
                _root.Quit();
            }
        }

        private void Line(Rect r, ref float y, string a, string b)
        {
            GUI.Label(new Rect(r.x + 60, y, 460, 34), a, _label);
            GUI.Label(new Rect(r.x + 520, y, 400, 34), "<b>" + b + "</b>", _label);
            y += 46;
        }
    }
}

using System.Collections.Generic;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// V2 HUD, scanner markers, shop terminal, title/pause and the result screen. Drawn with the existing hologram theme
    /// (UiTheme) at a 1920x1080 reference scale. Reads the V2 state; every purchase goes through V2Root.TryBuy (Core rules).
    /// </summary>
    public sealed class V2Hud : MonoBehaviour
    {
        private const float RefH = 1080f;
        private const float ScanCooldown = 5f;
        private const float ScanShow = 12f;
        private const float ScanRadius = 90f;

        private V2Root _root;
        private GUIStyle _label, _small, _big, _title, _button, _box, _center, _prompt, _tab;
        private V2ShopCategory _tab0 = V2ShopCategory.Tools;
        private Vector2 _scroll;
        private float _scanCd;
        private float _scanLeft;
        private readonly List<int> _scanMarks = new List<int>();
        private bool _hideHud;

        public void Setup(V2Root root) => _root = root;

        public IReadOnlyList<int> ScanMarks => _scanMarks;

        /// <summary>QA captures only: allows a pulse right away.</summary>
        public void ResetScanCooldown() => _scanCd = 0f;

        // cached HUD strings (rebuilt only when the value changes)
        private int _cBurned = -1;
        private long _cIdsMin = -1, _cWallet = -1, _cCpm = -1;
        private bool _cEn;
        private string _sProgress, _sIdsMin, _sWallet, _sCpm;

        private void Update()
        {
            if (_root == null || _root.Game == null)
            {
                return;
            }

            _scanCd -= Time.deltaTime;
            _scanLeft -= Time.deltaTime;
            var f = _root.Input != null ? _root.Input.Frame : default;
            if (f.HideHudPressed)
            {
                _hideHud = !_hideHud;
            }

            if (f.TrackPressed && !_root.IsModalOpen)
            {
                Scan();
            }
        }

        /// <summary>
        /// Scanner pulse: marks rare finds nearby; in the last percent of the cleanup it also marks the nearest remaining
        /// objects anywhere (search help for the last IDs). It never reveals anything beyond these markers.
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
            _scanMarks.Clear();
            var g = _root.Game;
            var p = _root.Player.Head.position;
            V2Space.ToField(p, out float fx, out float fy, out float fz);
            _root.Field.QuerySphere(fx, fy, fz, ScanRadius, id =>
            {
                if (g.Specs[id].Rare != V2Rare.None && g.Ledger.IsInField(id) && _scanMarks.Count < 64)
                {
                    _scanMarks.Add(id);
                }
            });
            foreach (int loose in _root.LooseVisible)
            {
                if (g.Ledger.RareOf(loose) != V2Rare.None && (_root.PositionOf(loose) - p).sqrMagnitude < ScanRadius * ScanRadius && _scanMarks.Count < 64)
                {
                    _scanMarks.Add(loose);
                }
            }

            if (g.Ledger.RemainingOriginals <= g.Ledger.OriginalCount / 100)
            {
                AddNearestRemaining(p, 24);
            }

            _root.Play(SfxKind.ScanPulse);
            if (_scanMarks.Count > 0)
            {
                _root.Play(SfxKind.ScanPing, 0.7f);
            }
        }

        private void AddNearestRemaining(Vector3 p, int count)
        {
            var g = _root.Game;
            var best = new List<KeyValuePair<float, int>>();
            for (int piece = 0; piece < g.Ledger.PieceCount; piece++)
            {
                if (!g.Ledger.IsInField(piece))
                {
                    continue;
                }

                best.Add(new KeyValuePair<float, int>((_root.PositionOf(piece) - p).sqrMagnitude, piece));
            }

            best.Sort((a, b) => a.Key.CompareTo(b.Key));
            for (int i = 0; i < best.Count && i < count; i++)
            {
                if (!_scanMarks.Contains(best[i].Value))
                {
                    _scanMarks.Add(best[i].Value);
                }
            }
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
            _center = UiTheme.Label(skin.label, 22);
            _center.alignment = TextAnchor.MiddleCenter;
            _prompt = UiTheme.Label(skin.label, 22, true);
            _prompt.alignment = TextAnchor.UpperCenter;
            _button = UiTheme.Button(skin.button, 22);
            _tab = UiTheme.Button(skin.button, 22);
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

            if (!_hideHud && !_root.TitleOpen && !_root.ResultOpen)
            {
                DrawHud(w);
            }

            if (_root.ShopOpen)
            {
                DrawShop(w);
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

        // ------------------------------------------------------------------ HUD

        private void DrawHud(float w)
        {
            var g = _root.Game;
            var led = g.Ledger;
            double t = g.PlaySeconds;

            // top centre: cleanup progress (source IDs, never rounded up to 100 % before the end)
            int burned = led.BurnedOriginals, total = led.OriginalCount;
            var top = new Rect(w * 0.5f - 330, 18, 660, 78);
            GUI.Box(top, GUIContent.none, _box);
            // V2.1 (M8): the per-frame HUD strings are rebuilt only when their value changes (they were the main GC source)
            if (burned != _cBurned || UiText.En != _cEn)
            {
                _cBurned = burned;
                double pct = total > 0 ? burned * 100.0 / total : 0;
                string pctText = burned < total ? (System.Math.Floor(pct * 10) / 10).ToString("0.0") : "100";
                _sProgress = V2Text.Cleared + ": <b>" + V2Text.N(burned) + " / " + V2Text.N(total) + "</b>  (" + pctText + " %) — " + V2Text.Remaining + " " + V2Text.N(total - burned);
            }

            GUI.Label(new Rect(top.x + 18, top.y + 6, 640, 32), _sProgress, _label);
            Bar(new Rect(top.x + 18, top.y + 40, 624, 10), (float)(burned / (double)total), UiTheme.Cyan);
            long idsMin = (long)g.Meter.IdsPerMinute(t);
            if (idsMin != _cIdsMin || UiText.En != _cEn)
            {
                _cIdsMin = idsMin;
                _sIdsMin = V2Text.N(idsMin) + " " + V2Text.IdsPerMinute;
            }

            GUI.Label(new Rect(top.x + 18, top.y + 52, 624, 24), _sIdsMin, _small);

            // top left: credits and fuel
            var left = new Rect(18, 18, 420, 176);
            GUI.Box(left, GUIContent.none, _box);
            GUI.Label(new Rect(left.x + 16, left.y + 8, 400, 26), V2Text.CreditsLabel, _small);
            long wallet = g.Wallet.WholeCredits, cpm = (long)g.Meter.CreditsPerMinute(t);
            if (wallet != _cWallet || cpm != _cCpm || UiText.En != _cEn)
            {
                _cWallet = wallet;
                _cCpm = cpm;
                _sWallet = "<color=#F5BD37>" + V2Text.N(wallet) + "</color>";
                _sCpm = "+" + V2Text.N(cpm) + V2Text.PerMinute;
            }

            _cEn = UiText.En;
            GUI.Label(new Rect(left.x + 16, left.y + 28, 400, 40), _sWallet, _big);
            GUI.Label(new Rect(left.x + 16, left.y + 70, 400, 24), _sCpm, _small);
            if (_root.TickerAge < 2.5f)
            {
                GUI.Label(new Rect(left.x + 200, left.y + 70, 220, 24), "<color=#73DB80>+" + V2Text.Credits(_root.TickerCreditsCents) + "  +" + V2Text.Fuel(_root.TickerFuelMilli) + "</color>", _small);
            }

            var tank = g.Tank;
            GUI.Label(new Rect(left.x + 16, left.y + 100, 400, 24), V2Text.FuelLabel + ": " + V2Text.Fuel(tank.ContentMilli) + " / " + V2Text.Fuel(tank.CapacityMilli)
                + "  (" + (tank.Fraction * 100).ToString("0.0") + " %)" + (tank.IsFull ? "  ✓ " + V2Text.FuelFull : ""), _small);
            Bar(new Rect(left.x + 16, left.y + 128, 388, 12), (float)tank.Fraction, new Color(1f, 0.6f, 0.2f));
            GUI.Label(new Rect(left.x + 16, left.y + 144, 400, 24), V2Text.FurnaceYield + " ×" + (g.FurnaceStats.CreditYieldBp / 10000.0).ToString("0.0#") + "   " + V2Text.Drones + ": "
                + _root.Fleet.CollectorCount + " / " + _root.Fleet.TransporterCount + " / " + _root.Fleet.DismantlerCount
                + (_root.Buoys.Owned > 0 ? "   " + V2Text.Buoys + ": " + (_root.Buoys.Owned - _root.Buoys.Unplaced) + "/" + _root.Buoys.Owned : ""), _small);

            // bottom left: oxygen, cargo, gravity container
            bool towed = _root.ContainerCapacityLiters > 0;
            float y = RefH - (towed ? 214 : 170);
            var ox = _root.Oxygen;
            GUI.Box(new Rect(18, y, 420, towed ? 194 : 150), GUIContent.none, _box);
            if (towed)
            {
                GUI.Label(new Rect(34, y + 140, 400, 24), V2Text.ContainerLabel + ": " + V2Text.N(_root.ContainerLiters) + " / " + V2Text.N(_root.ContainerCapacityLiters) + " L"
                    + (_root.ContainerReachable ? "" : "  · " + V2Text.ContainerFar), _small);
                Bar(new Rect(34, y + 166, 388, 10), _root.ContainerLiters / (float)Mathf.Max(1, _root.ContainerCapacityLiters), UiTheme.Yellow);
            }
            Color oxColor = ox.Fraction <= _root.Balance.OxygenCriticalFraction ? UiTheme.Red : (ox.Fraction <= _root.Balance.OxygenWarningFraction ? UiTheme.Yellow : UiTheme.Cyan);
            GUI.Label(new Rect(34, y + 8, 400, 24), V2Text.OxygenLabel + ": " + ox.Current.ToString("0") + " / " + ox.Capacity.ToString("0") + " s", _small);
            Bar(new Rect(34, y + 34, 388, 12), (float)ox.Fraction, oxColor);
            GUI.Label(new Rect(34, y + 54, 400, 24), V2Text.CargoLabel + ": " + V2Text.N(_root.CargoLiters) + " / " + V2Text.N(_root.CarryCapacityLiters) + " L  (" + _root.CargoCount + ")", _small);
            Bar(new Rect(34, y + 80, 388, 10), _root.CargoLiters / (float)Mathf.Max(1, _root.CarryCapacityLiters), UiTheme.Amber);
            if (_root.Owns(V2Tool.Gravity))
            {
                GUI.Label(new Rect(34, y + 96, 400, 24), V2Text.GravityLabel + ": " + V2Text.N(_root.GravityLiters) + " / " + V2Text.N(_root.GravityCapacityLiters) + " L", _small);
                Bar(new Rect(34, y + 122, 388, 10), _root.GravityLiters / (float)Mathf.Max(1, _root.GravityCapacityLiters), UiTheme.Green);
            }

            // bottom centre: tools (every bought tool stays selectable)
            float tx = w * 0.5f - 2.5f * 200;
            for (int i = 0; i < V2Root.ToolCount; i++)
            {
                var tool = (V2Tool)i;
                if (!_root.Owns(tool))
                {
                    continue;
                }

                var r = new Rect(tx + i * 200, RefH - 76, 194, 52);
                GUI.Toggle(r, _root.SelectedTool == tool, (i + 1) + "  " + V2Text.ToolName(tool), _tab);
            }

            if (_root.SelectedTool == V2Tool.Cutter && _root.CutterCooldown > 0f)
            {
                GUI.Label(new Rect(w * 0.5f - 150, RefH - 110, 300, 28), _root.CutterCooldown.ToString("0.0") + " s", _center);
            }

            DrawCrosshair(w);
            DrawMarkers(w);
            DrawMessages(w);
        }

        private void DrawCrosshair(float w)
        {
            float cx = w * 0.5f, cy = RefH * 0.5f;
            bool active = _root.AimPiece >= 0 || _root.AimInteractable != null;
            var tex = active ? UiTheme.ReticleActive : UiTheme.Reticle;
            if (tex != null)
            {
                GUI.DrawTexture(new Rect(cx - 16, cy - 16, 32, 32), tex);
            }

            string prompt = null;
            if (_root.AimInteractable != null)
            {
                prompt = _root.AimInteractable.Prompt(_root);
            }
            else if (_root.AimPiece >= 0)
            {
                prompt = PiecePrompt(_root.AimPiece);
            }

            if (prompt == null && _root.SelectedTool == V2Tool.Buoy && !_root.PlayerInAir)
            {
                prompt = V2Text.BuoyPlacePrompt(_root.Buoys.Unplaced);
            }

            if (prompt != null)
            {
                GUI.Label(new Rect(cx - 360, cy + 30, 720, 90), prompt, _prompt);
            }

            if (_root.WorkPiece >= 0 && _root.WorkNeeded > 0f)
            {
                Bar(new Rect(cx - 110, cy + 120, 220, 10), _root.WorkProgress / _root.WorkNeeded, UiTheme.Orange);
            }
        }

        private string PiecePrompt(int piece)
        {
            var g = _root.Game;
            int root = g.Ledger.RootOf(piece);
            var spec = g.Specs[root];
            int liters = g.Ledger.VolumeLitersOf(piece);
            string head = (spec.Rare != V2Rare.None ? "<color=#F5BD37>" + V2Text.RareName(spec.Rare) + "</color> · " : "") + V2Text.CategoryName(spec.Category) + " · " + V2Text.N(liters) + " L";
            string action = null;
            switch (_root.SelectedTool)
            {
                case V2Tool.Hands:
                    if (_root.AimDistance > _root.HandReach(piece))
                    {
                        action = "<color=#9EA8B5>" + V2Text.TooFar + "</color>";
                    }
                    else
                    {
                        int take = Mathf.Min(liters, _root.FreeForOnePiece);
                        action = take <= 0 ? "<color=#E74D4D>" + V2Text.CargoFull + "</color>"
                            : (take < liters ? V2Text.HandBreakPrompt(_root.HandSeconds(piece, take)) : V2Text.HandPrompt(_root.HandSeconds(piece, take)));
                    }

                    break;
                case V2Tool.Cutter:
                    action = liters > g.Stats[V2Stat.CutterMaxLiters] ? V2Text.CutterTooBig((int)g.Stats[V2Stat.CutterMaxLiters]) : V2Text.CutPrompt;
                    break;
            }

            return action == null ? head : head + "\n" + action;
        }

        private void DrawMarkers(float w)
        {
            var cam = _root.ViewCamera;
            if (cam == null)
            {
                return;
            }

            float scale = Screen.height / RefH;
            var me = cam.transform.position;
            if (!_root.PlayerInAir && (me - V2Space.AirlockPosition).sqrMagnitude > 12f * 12f)
            {
                Marker(cam, scale, w, V2Space.AirlockPosition, V2Text.ToShip, UiTheme.Cyan, true, 0f);
            }

            if (_root.Furnace != null && !_root.PlayerInAir && (me - _root.Furnace.transform.position).sqrMagnitude > 10f * 10f)
            {
                Marker(cam, scale, w, _root.Furnace.transform.position, V2Text.ToFurnace, UiTheme.Orange, true, 52f);
            }

            if (_scanLeft > 0f)
            {
                var g = _root.Game;
                foreach (int piece in _scanMarks)
                {
                    if (!g.Ledger.IsInField(piece))
                    {
                        continue;
                    }

                    var rare = g.Ledger.RareOf(piece);
                    var color = rare == V2Rare.None ? UiTheme.Text : RareColor(rare);
                    var pos = _root.PositionOf(piece);
                    // compact: a coloured diamond; the name and distance only up close (no label clutter, no spoilers)
                    bool close = (pos - me).sqrMagnitude < 25f * 25f;
                    string label = rare == V2Rare.None ? "◇" : (close ? "◆ " + V2Text.RareName(rare) : "◆");
                    Marker(cam, scale, w, pos, label, color, false, 0f, close);
                }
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

        private void Marker(Camera cam, float scale, float w, Vector3 world, string label, Color color, bool clampToEdge, float yOffset, bool showDistance = true)
        {
            var sp = cam.WorldToScreenPoint(world);
            float dist = Vector3.Distance(cam.transform.position, world);
            bool behind = sp.z < 0f;
            if (behind && !clampToEdge)
            {
                return;
            }

            float x = sp.x / scale, y = (Screen.height - sp.y) / scale;
            if (behind)
            {
                x = w - x;
                y = RefH - 40;
            }

            if (clampToEdge)
            {
                x = Mathf.Clamp(x, 60, w - 60);
                y = Mathf.Clamp(y, 120, RefH - 120);
            }
            else if (x < 0 || x > w || y < 0 || y > RefH)
            {
                return;
            }

            y += yOffset;
            var old = GUI.color;
            GUI.color = color;
            GUI.Label(new Rect(x - 120, y - 14, 240, 48), showDistance ? label + "\n" + dist.ToString("0") + " m" : label, _center);
            GUI.color = old;
        }

        private void DrawMessages(float w)
        {
            var all = _root.Messages.All;
            float y = 18;
            for (int i = 0; i < all.Count && i < V2Messages.MaxVisible; i++)
            {
                var e = all[i];
                string text = e.Count > 1 ? e.Text + "  ×" + e.Count : e.Text;
                string shown = e.Important ? "<color=#F5BD37>" + text + "</color>" : text;
                float h = _small.CalcHeight(new GUIContent(shown), 492) + 20;
                var r = new Rect(w - 18 - 520, y, 520, h);
                GUI.Box(r, GUIContent.none, _box);
                GUI.Label(new Rect(r.x + 14, r.y + 10, r.width - 28, h - 14), shown, _small);
                y += h + 8;
            }
        }

        private static void Bar(Rect r, float k, Color color)
        {
            var old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.25f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = color;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width * Mathf.Clamp01(k), r.height), Texture2D.whiteTexture);
            GUI.color = old;
        }

        // ------------------------------------------------------------------ shop

        private void DrawShop(float w)
        {
            var g = _root.Game;
            var r = new Rect(w * 0.5f - 640, 70, 1280, RefH - 140);
            GUI.Box(r, GUIContent.none, _box);
            GUI.Label(new Rect(r.x + 24, r.y + 14, 700, 44), V2Text.ShopTitle, _big);
            GUI.Label(new Rect(r.x + 720, r.y + 22, 540, 32), V2Text.CreditsLabel + ": <color=#F5BD37><b>" + V2Text.N(g.Wallet.WholeCredits) + "</b></color>", _label);
            for (int i = 0; i < 4; i++)
            {
                var c = (V2ShopCategory)i;
                if (GUI.Toggle(new Rect(r.x + 24 + i * 250, r.y + 70, 240, 46), _tab0 == c, V2Text.Category(c), _tab) && _tab0 != c)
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
            string now = Effect(it, level - 1), next = level < it.MaxLevel ? Effect(it, level) : null;
            GUI.Label(new Rect(r.x + 480, r.y + 10, 420, 60), V2Text.ShopNow + ": " + (now ?? "—") + (next != null ? "\n" + V2Text.ShopNext + ": <color=#73DB80>" + next + "</color>" : ""), _small);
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

            if (GUI.Button(new Rect(x, 572, 400, 56), V2Text.Quit, _button))
            {
                _root.Quit();
            }
        }

        private void DrawPause(float w)
        {
            var r = new Rect(w * 0.5f - 260, 300, 520, 360);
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
            Line(r, ref y, V2Text.Cleared, V2Text.N(res.IdsBurned) + " / " + V2Text.N(_root.Game.Ledger.OriginalCount));
            Line(r, ref y, V2Text.FuelLabel, V2Text.FuelFull);
            Line(r, ref y, V2Text.Earned, V2Text.Credits(res.CreditsEarnedCents));
            Line(r, ref y, V2Text.Spent, V2Text.Credits(_root.Game.Wallet.TotalSpentCents));
            Line(r, ref y, V2Text.FuelProduced, V2Text.Fuel(res.FuelProducedMilli));
            Line(r, ref y, V2Text.RareFound, res.RareBurned + " / " + res.RareCount);
            Line(r, ref y, V2Text.RareIncome, V2Text.Credits(res.RareBonusCents));
            Line(r, ref y, V2Text.OverflowIncome, V2Text.Credits(res.OverflowCreditsCents));
            Line(r, ref y, V2Text.DroneCount, (_root.Fleet.CollectorCount + _root.Fleet.TransporterCount + _root.Fleet.DismantlerCount).ToString());
            Line(r, ref y, V2Text.Purchases, res.Purchases.ToString());
            int all = Mathf.Max(1, _root.ManualOriginalsBurned + _root.AutomatedOriginalsBurned);
            Line(r, ref y, V2Text.ManualShare, (_root.ManualOriginalsBurned * 100 / all) + " % / " + (_root.AutomatedOriginalsBurned * 100 / all) + " %");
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
            y += 48;
        }
    }
}

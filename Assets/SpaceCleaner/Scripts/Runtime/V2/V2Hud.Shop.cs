using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// V2.4 SHOP-02 B: the engineering terminal. One large screen with five tabs; the list of goods on the left; on the right the
    /// selected item with its hologram (V2ShopHologram), the characteristics before and after the purchase, the price, the buy button and the
    /// reason when it is locked. Credits and the fuel tank are always visible. All numbers come from the catalogue and the
    /// running game (Core), every purchase goes through V2Root.TryBuy.
    /// </summary>
    public sealed partial class V2Hud
    {
        public static readonly V2ShopCategory[] Tabs = { V2ShopCategory.Tools, V2ShopCategory.Gear, V2ShopCategory.Furnace, V2ShopCategory.Equipment, V2ShopCategory.Automation };

        private const float RowH = 64f;
        private V2ShopCategory _tab0 = V2ShopCategory.Tools;
        private string _selectedItem;
        private Vector2 _scroll;
        private readonly V2ShopFeel _shopFeel = new V2ShopFeel();
        private readonly V2ShopHologram _hologram = new V2ShopHologram();
        private string _hologramItem;
        private GUIStyle _shopButton, _shopTab, _buyButton, _offButton;

        /// <summary>The shop's answers to clicks (tests, captures).</summary>
        public V2ShopFeel ShopFeel => _shopFeel;

        public V2ShopHologram Hologram => _hologram;

        public V2ShopCategory ShopTab => _tab0;

        /// <summary>The item shown on the right (null before the shop was drawn or opened with <see cref="OpenShopItem"/>).</summary>
        public string SelectedShopItem => _selectedItem;

        /// <summary>Opens the tab of an item and selects it (captures, tests).</summary>
        public void OpenShopItem(string itemId)
        {
            var it = _root.Game.Catalog.Find(itemId);
            if (it != null)
            {
                _tab0 = it.Category;
                _selectedItem = it.Id;
            }
        }

        public void OpenShopTab(V2ShopCategory tab)
        {
            _tab0 = tab;
            _scroll = Vector2.zero;
            _selectedItem = null;
        }

        /// <summary>Why an item cannot be bought right now, or null when it can.</summary>
        public static string LockReason(V2Game g, V2ShopItem it)
        {
            long price = g.Catalog.NextPriceCents(it, g.Shop);
            if (price < 0)
            {
                return V2Text.AllBought;
            }

            if (!g.Catalog.PrerequisiteMet(it, g.Shop))
            {
                var req = g.Catalog.Find(it.RequiresItem);
                return V2Text.NeedsItem(req != null ? NameOf(req) : it.RequiresItem);
            }

            return g.Wallet.CreditsCents < price ? V2Text.NeedCredits(price - g.Wallet.CreditsCents) : null;
        }

        private static string NameOf(V2ShopItem it) => UiText.En ? it.NameEn : it.NameRu;

        public static HudIcon IconOf(V2ShopItem it)
        {
            string id = it.Id;
            if (id.StartsWith("graviton", System.StringComparison.Ordinal)) return HudIcon.Graviton;
            if (id.StartsWith("gravity", System.StringComparison.Ordinal)) return HudIcon.Gravity;
            if (id.StartsWith("net", System.StringComparison.Ordinal)) return HudIcon.Net;
            if (id.StartsWith("phase", System.StringComparison.Ordinal)) return HudIcon.PhaseNet;
            if (id.StartsWith("relay", System.StringComparison.Ordinal)) return HudIcon.Relay;
            if (id.StartsWith("container", System.StringComparison.Ordinal)) return HudIcon.Container;
            switch (id)
            {
                case "backpack": return HudIcon.Cargo;
                case "oxygen": return HudIcon.LifeSupport;
                case "jetpack": return HudIcon.Mobility;
            }

            return it.Category == V2ShopCategory.Furnace ? HudIcon.Fuel : HudIcon.Automation;
        }

        private void DrawShop(float w)
        {
            var g = _root.Game;
            var r = new Rect(w * 0.5f - 780, 60, 1560, RefH - 120);
            GUI.Box(r, GUIContent.none, _box);

            // header: title, credits, the fuel tank
            GUI.Label(new Rect(r.x + 28, r.y + 16, 560, 44), V2Text.ShopTitle, _big);
            GUI.Label(new Rect(r.x + 620, r.y + 24, 420, 32), V2Text.CreditsLabel + ": <color=#F5BD37><b>" + V2Text.Credits(_shopFeel.CreditsShown(g.Wallet.CreditsCents)) + "</b></color>", _label);
            string fuel = V2Text.FuelLabel + ": " + (g.Tank.IsFull ? "<color=#38DDEB><b>" + V2Text.FuelFull + "</b></color>"
                : "<b>" + V2Text.Fuel(g.Tank.ContentMilli) + "</b> / " + V2Text.Fuel(g.Tank.CapacityMilli));
            GUI.Label(new Rect(r.x + 1060, r.y + 14, 480, 32), fuel, _label);
            UiTheme.Bar(new Rect(r.x + 1060, r.y + 46, 460, 14), (float)g.Tank.Fraction, UiTheme.Cyan);

            for (int i = 0; i < Tabs.Length; i++)
            {
                var c = Tabs[i];
                if (GUI.Toggle(new Rect(r.x + 28 + i * 302, r.y + 76, 294, 48), _tab0 == c, V2Text.Category(c), _shopTab) && _tab0 != c)
                {
                    OpenShopTab(c);
                    _root.Play(SfxKind.Click, 0.4f);
                }
            }

            var list = new Rect(r.x + 28, r.y + 140, 600, r.height - 256);
            var detail = new Rect(list.xMax + 20, list.y, r.xMax - 28 - list.xMax - 20, list.height);
            DrawShopList(list);
            GUI.Box(detail, GUIContent.none, _box);
            var item = _selectedItem != null ? g.Catalog.Find(_selectedItem) : null;
            if (item != null)
            {
                DrawShopDetail(detail, item);
            }

            // return home: enabled only by both victory conditions
            var bottom = new Rect(r.x + 28, r.yMax - 100, r.width - 56, 72);
            if (g.Endgame.State == V2EndState.Ready)
            {
                if (GUI.Button(new Rect(bottom.x, bottom.y, 600, 68), V2Text.ReturnHome, _buyButton))
                {
                    _root.TryLaunchHome();
                }
            }
            else
            {
                GUI.Label(new Rect(bottom.x, bottom.y + 18, 1000, 32), V2Text.NotReady(g.Ledger.RemainingOriginals, g.Tank.Fraction), _small);
            }

            if (GUI.Button(new Rect(r.xMax - 288, bottom.y, 260, 68), V2Text.Close, _shopButton))
            {
                _root.SetShopOpen(false);
            }
        }

        private void DrawShopList(Rect list)
        {
            var g = _root.Game;
            int rows = 0;
            foreach (var it in g.Catalog.Items)
            {
                if (it.Category == _tab0)
                {
                    rows++;
                    _selectedItem ??= it.Id; // the first item of the tab is shown right away
                }
            }

            _scroll = GUI.BeginScrollView(list, _scroll, new Rect(0, 0, list.width - 22, rows * RowH));
            int row = 0;
            foreach (var it in g.Catalog.Items)
            {
                if (it.Category != _tab0)
                {
                    continue;
                }

                var r = new Rect(0, row++ * RowH, list.width - 22, RowH - 6);
                if (GUI.Toggle(r, _selectedItem == it.Id, GUIContent.none, _shopTab) && _selectedItem != it.Id)
                {
                    _selectedItem = it.Id;
                    _root.Play(SfxKind.Click, 0.4f);
                }

                int level = g.Shop.LevelOf(it.Id);
                long price = g.Catalog.NextPriceCents(it, g.Shop);
                bool maxed = price < 0, open = g.Catalog.PrerequisiteMet(it, g.Shop);
                var old = GUI.color;
                GUI.color = open ? Color.white : new Color(1f, 1f, 1f, 0.45f);
                GUI.DrawTexture(new Rect(r.x + 14, r.y + 13, 32, 32), HudIconTexture.Get(IconOf(it), 64));
                GUI.Label(new Rect(r.x + 58, r.y + 5, 340, 28), "<b>" + NameOf(it) + "</b>", _small);
                GUI.Label(new Rect(r.x + 58, r.y + 29, 200, 26), V2Text.Level(level, it.MaxLevel), _small);
                string state = maxed ? "<color=#73DB80>" + V2Text.MaxLevel + "</color>" : !open ? V2Text.Locked
                    : (g.Wallet.CreditsCents >= price ? "<color=#F5BD37><b>" : "<color=#9EA8B5><b>") + V2Text.Credits(price) + "</b></color>";
                GUI.Label(new Rect(r.xMax - 172, r.y + 15, 156, 28), state, _right);
                GUI.color = old;
            }

            GUI.EndScrollView();
        }

        private void DrawShopDetail(Rect r, V2ShopItem it)
        {
            var g = _root.Game;
            int level = g.Shop.LevelOf(it.Id);
            bool maxed = level >= it.MaxLevel;
            var effects = it.Effects[maxed ? it.MaxLevel - 1 : level];
            float flash = (float)_shopFeel.Flash(it.Id), glow = (float)_shopFeel.NewToolGlow(it.Id);
            if (glow > 0f)
            {
                // a new tool: an orange frame opens around the whole card
                Frame(r, 4f + 14f * (1f - glow), 4f, new Color(UiTheme.Orange.r, UiTheme.Orange.g, UiTheme.Orange.b, glow));
            }

            var picture = new Rect(r.x + 24, r.y + 16, 416, 324);
            float x = r.x + 464, width = r.xMax - 24 - x;
            GUI.Label(new Rect(x, r.y + 28, width, 84), glow > 0f ? Tint(NameOf(it), Color.Lerp(UiTheme.Text, UiTheme.Orange, glow)) : NameOf(it), _big);
            GUI.Label(new Rect(x, r.y + 116, width, 30), V2Text.Level(level, it.MaxLevel), _label);
            LevelMarks(new Rect(x, r.y + 150, Mathf.Min(width, it.MaxLevel * 44f), 14), level, it.MaxLevel, (float)_shopFeel.LevelFill(it.Id));
            DrawPicture(picture, it, effects, maxed, flash, new Rect(x, r.y + 214, width, 62));

            // characteristics: now and after the purchase
            float y = r.y + 352;
            float c1 = r.x + 32, c2 = r.x + 420, c3 = r.x + 620;
            GUI.Label(new Rect(c1, y, 380, 28), V2Text.Characteristic, _small);
            GUI.Label(new Rect(c2, y, 190, 28), V2Text.ShopNow, _small);
            GUI.Label(new Rect(c3, y, 220, 28), V2Text.ShopNext, _small);
            y += 32;
            foreach (var e in effects)
            {
                string name = V2Text.StatName(e.Stat);
                if (name == null)
                {
                    continue;
                }

                string now = V2Text.StatValue(e.Stat, g.Stats[e.Stat]);
                GUI.Label(new Rect(c1, y, 380, 30), name, _label);
                GUI.Label(new Rect(c2, y, 190, 30), flash > 0f ? "<b>" + Tint(now, Color.Lerp(UiTheme.Text, UiTheme.Green, flash)) + "</b>" : now, _label);
                GUI.Label(new Rect(c3, y, 220, 30), maxed ? "—" : "<color=#73DB80><b>" + V2Text.StatValue(e.Stat, e.Value) + "</b></color>", _label);
                y += 36;
            }

            // price, buy button, the reason of a lock
            long price = g.Catalog.NextPriceCents(it, g.Shop);
            string reason = LockReason(g, it);
            var buy = new Rect(r.x + 32, r.yMax - 92, 380, 64);
            if (price >= 0)
            {
                GUI.Label(new Rect(buy.x, buy.y - 46, 500, 34), V2Text.Price + ": <color=#F5BD37><b>" + V2Text.Credits(price) + "</b></color>", _label);
                var at = new Rect(buy.x + 8f * (float)_shopFeel.Shake(it.Id), buy.y, buy.width, buy.height);
                if (reason == null)
                {
                    if (GUI.Button(at, V2Text.Buy, _buyButton))
                    {
                        Buy(it);
                    }
                }
                else
                {
                    GUI.Label(at, V2Text.Buy, _offButton);
                    var e = Event.current;
                    if (e.type == EventType.MouseDown && e.button == 0 && buy.Contains(e.mousePosition))
                    {
                        Buy(it); // refused by the rules: the button shakes and the reason lights up
                        e.Use();
                    }
                }
            }

            if (reason != null)
            {
                float missing = (float)_shopFeel.Missing(it.Id);
                var color = Color.Lerp(price < 0 ? UiTheme.Green : new Color(0.906f, 0.627f, 0.302f), Color.white, missing);
                var at = new Rect(price < 0 ? buy.x : buy.xMax + 20, buy.y + 16, r.xMax - buy.xMax - 40, 60);
                if (missing > 0f)
                {
                    Fill(new Rect(at.x - 8, at.y - 6, at.width + 8, 44), new Color(UiTheme.Red.r, UiTheme.Red.g, UiTheme.Red.b, 0.55f * missing));
                }

                GUI.Label(at, Tint(reason, color), _label);
            }
        }

        /// <summary>The buy button of the selected item (tests press it here). Every rule stays in V2Root.TryBuy.</summary>
        public bool BuySelected()
        {
            var it = _selectedItem != null ? _root.Game.Catalog.Find(_selectedItem) : null;
            return it != null && Buy(it);
        }

        private bool Buy(V2ShopItem it)
        {
            long price = _root.Game.Catalog.NextPriceCents(it, _root.Game.Shop);
            if (!_root.TryBuy(it.Id))
            {
                _shopFeel.Refused(it.Id);
                return false;
            }

            _shopFeel.Bought(it, _root.Game.Shop.LevelOf(it.Id), price);
            if (_shopFeel.NewTool)
            {
                _root.Play(SfxKind.ComponentFound, 0.8f); // over the usual purchase sound
            }

            return true;
        }

        /// <summary>Once per frame, before the GUI: the reactions run in real time; the hologram is drawn only while the shop is open.</summary>
        private void TickShop()
        {
            float dt = Time.unscaledDeltaTime;
            _shopFeel.Tick(dt);
            _hologramItem = _root.ShopOpen && !_root.SettingsOpen && _selectedItem != null
                && _hologram.Draw(_selectedItem, dt, (float)_shopFeel.Flash(_selectedItem)) ? _selectedItem : null;
        }

        private void OnDestroy() => _hologram.Dispose();

        /// <summary>The hologram with a line from the changed part to its characteristic; the icon when the game has no model.</summary>
        private void DrawPicture(Rect r, V2ShopItem it, V2StatEffect[] effects, bool maxed, float flash, Rect caption)
        {
            if (!_hologram.Has(it.Id))
            {
                var old = GUI.color;
                GUI.color = Color.Lerp(UiTheme.Cyan, Color.white, flash);
                GUI.DrawTexture(new Rect(r.center.x - 90, r.center.y - 90, 180, 180), HudIconTexture.Get(IconOf(it), 256));
                GUI.color = old;
                return;
            }

            if (_hologramItem != it.Id)
            {
                return; // chosen in this very frame: the picture comes with the next one
            }

            var square = new Rect(r.center.x - r.height * 0.5f, r.y, r.height, r.height);
            GUI.DrawTexture(square, _hologram.Picture, ScaleMode.StretchToFill, true);
            var e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
            {
                GUIUtility.hotControl = id;
                e.Use();
            }
            else if (GUIUtility.hotControl == id && e.type == EventType.MouseDrag)
            {
                _hologram.Drag(e.delta);
                e.Use();
            }
            else if (GUIUtility.hotControl == id && e.rawType == EventType.MouseUp)
            {
                GUIUtility.hotControl = 0;
            }

            // what the upgrade changes, in words, and a thin line to the place
            foreach (var effect in effects)
            {
                string name = V2Text.StatName(effect.Stat);
                if (name == null || name == V2Text.StatName(V2Stat.NetUnlocked))
                {
                    continue; // "the tool itself" is not a part
                }

                var p = _hologram.PartPoint(it.Id);
                var at = new Vector2(square.x + p.x * square.width, square.y + p.y * square.height);
                var line = new Color(UiTheme.Orange.r, UiTheme.Orange.g, UiTheme.Orange.b, 0.9f);
                float y = caption.y + 14;
                Fill(new Rect(at.x, y, caption.x - 8 - at.x, 1.5f), line);
                Fill(new Rect(at.x, Mathf.Min(at.y, y), 1.5f, Mathf.Abs(at.y - y)), line);
                Fill(new Rect(at.x - 3, at.y - 3, 7, 7), line);
                string now = V2Text.StatValue(effect.Stat, _root.Game.Stats[effect.Stat]);
                GUI.Label(new Rect(caption.x, caption.y, caption.width, 28), Tint(name, UiTheme.Orange), _small);
                GUI.Label(new Rect(caption.x, caption.y + 26, caption.width, 32), maxed ? now : now + " → <b>" + V2Text.StatValue(effect.Stat, effect.Value) + "</b>", _label);
                return;
            }
        }

        private static void LevelMarks(Rect r, int level, int max, float newest)
        {
            const float gap = 5f;
            float w = (r.width - gap * (max - 1)) / max;
            for (int i = 0; i < max; i++)
            {
                var m = new Rect(r.x + i * (w + gap), r.y, w, r.height);
                Fill(m, new Color(0.62f, 0.72f, 0.78f, 0.22f));
                if (i < level)
                {
                    float k = i == level - 1 ? newest : 1f;
                    Fill(new Rect(m.x, m.y, m.width * k, m.height), Color.Lerp(UiTheme.Green, UiTheme.Cyan, k));
                }
            }
        }

        private static void Frame(Rect r, float outside, float t, Color c)
        {
            var o = new Rect(r.x - outside, r.y - outside, r.width + 2 * outside, r.height + 2 * outside);
            Fill(new Rect(o.x, o.y, o.width, t), c);
            Fill(new Rect(o.x, o.yMax - t, o.width, t), c);
            Fill(new Rect(o.x, o.y + t, t, o.height - 2 * t), c);
            Fill(new Rect(o.xMax - t, o.y + t, t, o.height - 2 * t), c);
        }

        private static void Fill(Rect r, Color c)
        {
            if (Event.current.type == EventType.Repaint)
            {
                GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c, 0f, 0f);
            }
        }

        private static string Tint(string s, Color c) => "<color=#" + ColorUtility.ToHtmlStringRGB(c) + ">" + s + "</color>";

        /// <summary>Four different looks of a shop button: at rest, under the mouse, pressed, unavailable.</summary>
        private void ShopStyles()
        {
            _shopButton = Pressable(_button);
            _shopTab = Pressable(_tab);
            _buyButton = Pressable(_button);
            _buyButton.normal.background = UiTheme.HoloTabActive;
            _buyButton.hover.background = UiTheme.HoloAction;
            _buyButton.focused.background = UiTheme.HoloTabActive;
            _offButton = new GUIStyle(_button);
            _offButton.normal.background = UiTheme.HoloOff;
            _offButton.hover.background = UiTheme.HoloOff;
            _offButton.normal.textColor = _offButton.hover.textColor = new Color(0.56f, 0.6f, 0.65f);
        }

        private static GUIStyle Pressable(GUIStyle from)
        {
            var s = new GUIStyle(from);
            var ink = new Color(0.08f, 0.05f, 0.03f);
            s.active.background = s.onActive.background = UiTheme.HoloPressed;
            s.active.textColor = s.onActive.textColor = ink;
            return s;
        }
    }
}

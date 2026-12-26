using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// V2.4 SHOP-02 B: the engineering terminal. One large screen with five tabs; the list of goods on the left; on the right the
    /// selected item with its large icon, the characteristics before and after the purchase, the price, the buy button and the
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
            GUI.Label(new Rect(r.x + 620, r.y + 24, 420, 32), V2Text.CreditsLabel + ": <color=#F5BD37><b>" + V2Text.N(g.Wallet.WholeCredits) + "</b></color>", _label);
            string fuel = V2Text.FuelLabel + ": " + (g.Tank.IsFull ? "<color=#38DDEB><b>" + V2Text.FuelFull + "</b></color>"
                : "<b>" + V2Text.Fuel(g.Tank.ContentMilli) + "</b> / " + V2Text.Fuel(g.Tank.CapacityMilli));
            GUI.Label(new Rect(r.x + 1060, r.y + 14, 480, 32), fuel, _label);
            UiTheme.Bar(new Rect(r.x + 1060, r.y + 46, 460, 14), (float)g.Tank.Fraction, UiTheme.Cyan);

            for (int i = 0; i < Tabs.Length; i++)
            {
                var c = Tabs[i];
                if (GUI.Toggle(new Rect(r.x + 28 + i * 302, r.y + 76, 294, 48), _tab0 == c, V2Text.Category(c), _tab) && _tab0 != c)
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
                if (GUI.Button(new Rect(bottom.x, bottom.y, 600, 68), V2Text.ReturnHome, _button))
                {
                    _root.TryLaunchHome();
                }
            }
            else
            {
                GUI.Label(new Rect(bottom.x, bottom.y + 18, 1000, 32), V2Text.NotReady(g.Ledger.RemainingOriginals, g.Tank.Fraction), _small);
            }

            if (GUI.Button(new Rect(r.xMax - 288, bottom.y, 260, 68), V2Text.Close, _button))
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
                if (GUI.Toggle(r, _selectedItem == it.Id, GUIContent.none, _tab) && _selectedItem != it.Id)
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
            var old = GUI.color;
            GUI.color = UiTheme.Cyan;
            GUI.DrawTexture(new Rect(r.x + 32, r.y + 28, 180, 180), HudIconTexture.Get(IconOf(it), 256));
            GUI.color = old;
            GUI.Label(new Rect(r.x + 240, r.y + 40, r.width - 270, 84), NameOf(it), _big);
            GUI.Label(new Rect(r.x + 240, r.y + 126, r.width - 270, 30), V2Text.Level(level, it.MaxLevel), _label);

            // characteristics: now and after the purchase
            float y = r.y + 232;
            float c1 = r.x + 32, c2 = r.x + 420, c3 = r.x + 620;
            GUI.Label(new Rect(c1, y, 380, 28), V2Text.Characteristic, _small);
            GUI.Label(new Rect(c2, y, 190, 28), V2Text.ShopNow, _small);
            GUI.Label(new Rect(c3, y, 220, 28), V2Text.ShopNext, _small);
            y += 34;
            bool maxed = level >= it.MaxLevel;
            foreach (var e in it.Effects[maxed ? it.MaxLevel - 1 : level])
            {
                string name = V2Text.StatName(e.Stat);
                if (name == null)
                {
                    continue;
                }

                GUI.Label(new Rect(c1, y, 380, 30), name, _label);
                GUI.Label(new Rect(c2, y, 190, 30), V2Text.StatValue(e.Stat, g.Stats[e.Stat]), _label);
                GUI.Label(new Rect(c3, y, 220, 30), maxed ? "—" : "<color=#73DB80><b>" + V2Text.StatValue(e.Stat, e.Value) + "</b></color>", _label);
                y += 38;
            }

            // price, buy button, the reason of a lock
            long price = g.Catalog.NextPriceCents(it, g.Shop);
            string reason = LockReason(g, it);
            var buy = new Rect(r.x + 32, r.yMax - 92, 380, 64);
            if (price >= 0)
            {
                GUI.Label(new Rect(buy.x, buy.y - 46, 500, 34), V2Text.Price + ": <color=#F5BD37><b>" + V2Text.Credits(price) + "</b></color>", _label);
                GUI.enabled = reason == null;
                if (GUI.Button(buy, V2Text.Buy, _button))
                {
                    _root.TryBuy(it.Id);
                }

                GUI.enabled = true;
            }

            if (reason != null)
            {
                string color = price < 0 ? "#73DB80" : "#E7A04D";
                GUI.Label(new Rect(price < 0 ? buy.x : buy.xMax + 20, buy.y + 16, r.xMax - buy.xMax - 40, 60), "<color=" + color + ">" + reason + "</color>", _label);
            }
        }
    }
}

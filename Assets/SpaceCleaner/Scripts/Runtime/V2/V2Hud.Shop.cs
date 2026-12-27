using System.Collections.Generic;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// The ship terminal, layout A "the mechanic's terminal" (owner, 27.12.2026): five sections on the left, a large hologram on
    /// the stage with its upgrades around it, one light bar with the chosen upgrade, its price and the button, and a row below
    /// (the five tools, the container places, the fleet). Gear shows its three items side by side, the recycler shows all its
    /// levels as a scale. Credits and the fuel tank are always visible. All numbers come from the catalogue and the running game
    /// (Core), every purchase goes through V2Root.TryBuy. Laid out on 1920x1080: wider screens centre it, narrower ones shrink it.
    /// </summary>
    public sealed partial class V2Hud
    {
        public static readonly V2ShopCategory[] Tabs = { V2ShopCategory.Tools, V2ShopCategory.Gear, V2ShopCategory.Furnace, V2ShopCategory.Equipment, V2ShopCategory.Automation };

        private const float DesignW = 1920f, Left = 320f, Right = 1860f, Top = 112f;

        // the terminal's flat palette (layout A): graphite, white panels, orange = action and choice, blue = holograms
        private static readonly Color Graphite0 = new Color(0.043f, 0.059f, 0.075f), Graphite1 = new Color(0.078f, 0.102f, 0.125f), Graphite2 = new Color(0.114f, 0.145f, 0.176f),
            Graphite3 = new Color(0.169f, 0.208f, 0.247f), PanelWhite = new Color(0.91f, 0.902f, 0.878f), Ink = new Color(0.09f, 0.11f, 0.13f), InkMuted = new Color(0.34f, 0.365f, 0.388f),
            InkGreen = new Color(0.122f, 0.478f, 0.204f), InkOnOrange = new Color(0.102f, 0.051f, 0.012f), Muted = new Color(0.639f, 0.686f, 0.729f), Bright = new Color(0.914f, 0.929f, 0.941f),
            MarkEmpty = new Color(0.275f, 0.322f, 0.365f);

        private V2ShopCategory _tab0 = V2ShopCategory.Tools;
        private string _selectedItem;
        private readonly V2ShopFeel _shopFeel = new V2ShopFeel();
        private readonly V2ShopHologram _hologram = new V2ShopHologram();
        private readonly List<V2ShopItem> _around = new List<V2ShopItem>();
        private GUIStyle _s20, _s20B, _s22, _s22B, _s28B, _s34B, _s20R, _s20C, _s22R, _s28R, _tabFlat, _cardFlat, _goFlat, _noFlat, _closeFlat;

        /// <summary>The shop's answers to clicks (tests, captures).</summary>
        public V2ShopFeel ShopFeel => _shopFeel;

        public V2ShopHologram Hologram => _hologram;

        public V2ShopCategory ShopTab => _tab0;

        /// <summary>The upgrade in the light bar (null before the shop was drawn or opened with <see cref="OpenShopItem"/>).</summary>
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

        /// <summary>The thing on the stage an upgrade belongs to: the tool, the container or the drone it requires, or itself.</summary>
        public static string StageItem(V2ShopItem it) => it.RequiresItem ?? it.Id;

        /// <summary>The first choice of a tab: the best tool the player owns, otherwise the first item.</summary>
        private string FirstChoice()
        {
            string first = null, owned = null;
            foreach (var it in _root.Game.Catalog.Items)
            {
                if (it.Category != _tab0 || it.RequiresItem != null)
                {
                    continue;
                }

                first ??= it.Id;
                if (_tab0 == V2ShopCategory.Tools && _root.Game.Shop.LevelOf(it.Id) > 0)
                {
                    owned = it.Id;
                }
            }

            return owned ?? first;
        }

        // ------------------------------------------------------------------ the screen

        private void DrawShop(float w)
        {
            Fill(new Rect(0, 0, w, RefH), new Color(Graphite0.r, Graphite0.g, Graphite0.b, 0.82f));
            var matrix = GUI.matrix;
            float k = Mathf.Min(1f, w / DesignW);
            GUI.matrix = matrix * Matrix4x4.TRS(new Vector3((w - DesignW * k) * 0.5f, RefH * (1f - k) * 0.5f, 0f), Quaternion.identity, new Vector3(k, k, 1f));
            _selectedItem ??= FirstChoice();
            var item = _selectedItem != null ? _root.Game.Catalog.Find(_selectedItem) : null;
            DrawHeader();
            DrawSections();
            if (item != null)
            {
                switch (_tab0)
                {
                    case V2ShopCategory.Gear: DrawGear(item); break;
                    case V2ShopCategory.Furnace: DrawRecycler(item); break;
                    default: DrawAround(item); break;
                }
            }

            GUI.matrix = matrix;
        }

        private void DrawHeader()
        {
            var g = _root.Game;
            Txt(new Rect(60, 34, 700, 48), V2Text.ShopTitle, _s34B, Bright);
            string fuel = g.Tank.IsFull ? V2Text.FuelFull : V2Text.Fuel(g.Tank.ContentMilli) + " / " + V2Text.Fuel(g.Tank.CapacityMilli);
            Txt(new Rect(1060, 38, 360, 30), V2Text.FuelLabel + "  <b>" + fuel + "</b>", _s20, g.Tank.IsFull ? UiTheme.Cyan : Bright);
            Fill(new Rect(1060, 72, 360, 8), Graphite3);
            Fill(new Rect(1060, 72, 360 * Mathf.Clamp01((float)g.Tank.Fraction), 8), UiTheme.Cyan);
            Txt(new Rect(1440, 44, 180, 30), V2Text.CreditsLabel, _s20R, Muted);
            Txt(new Rect(1628, 32, 232, 48), V2Text.Credits(_shopFeel.CreditsShown(g.Wallet.CreditsCents)), _s28R, UiTheme.Yellow);
        }

        private void DrawSections()
        {
            var g = _root.Game;
            for (int i = 0; i < Tabs.Length; i++)
            {
                var c = Tabs[i];
                if (GUI.Toggle(new Rect(60, Top + i * 70, 240, 64), _tab0 == c, V2Text.Category(c), _tabFlat) && _tab0 != c)
                {
                    OpenShopTab(c);
                    _selectedItem = FirstChoice();
                    _root.Play(SfxKind.Click, 0.4f);
                }
            }

            // return home: enabled only by both victory conditions
            if (g.Endgame.State == V2EndState.Ready)
            {
                if (GUI.Button(new Rect(60, 768, 240, 112), V2Text.ReturnHome, _goFlat))
                {
                    _root.TryLaunchHome();
                }
            }
            else
            {
                Txt(new Rect(60, 1024, 1300, 32), V2Text.NotReady(g.Ledger.RemainingOriginals, g.Tank.Fraction), _s20, Muted);
            }

            if (GUI.Button(new Rect(Right - 200, 1018, 200, 44), V2Text.Close, _closeFlat))
            {
                _root.SetShopOpen(false);
            }
        }

        /// <summary>The dark stage with the name of the item and one phrase; a new tool opens an orange frame around it.</summary>
        private void DrawStage(float height, string id, string title)
        {
            var r = new Rect(Left, Top, Right - Left, height);
            Fill(r, new Color(0.06f, 0.082f, 0.102f, 0.94f));
            float glow = (float)_shopFeel.NewToolGlow(id);
            if (glow > 0f)
            {
                Frame(r, 2f + 14f * (1f - glow), 4f, new Color(UiTheme.Orange.r, UiTheme.Orange.g, UiTheme.Orange.b, glow));
            }

            Txt(new Rect(356, 130, 1400, 48), title, _s34B, Color.Lerp(Bright, UiTheme.Orange, glow));
            Txt(new Rect(356, 180, 1400, 32), V2Text.ShopPhrase(id), _s22, Muted);
        }

        // ------------------------------------------------------------------ tools, containers, drones: the hologram and its upgrades around it

        private void DrawAround(V2ShopItem chosen)
        {
            var g = _root.Game;
            string stage = StageItem(chosen);
            var thing = g.Catalog.Find(stage);
            DrawStage(640, stage, NameOf(thing));
            _around.Clear();
            foreach (var it in g.Catalog.Items)
            {
                if (StageItem(it) == stage)
                {
                    _around.Add(it);
                }
            }

            var picture = new Rect(790, 176, 600, 600);
            bool clicked = DrawHologram(0, picture, stage);
            foreach (var it in _around)
            {
                var card = PlaceOf(it);
                bool selected = it == chosen;
                if (_hologram.Shows(0, stage) && V2ShopHologram.PartOf(it.Id, out _))
                {
                    Callout(card, picture, _hologram.PartPoint(0, it.Id), selected);
                }

                DrawCard(card, it, selected);
            }

            if (_hologram.CanOpen(stage))
            {
                DrawParts(picture, stage, chosen, clicked);
            }

            DrawBuyBar(768, chosen);
            switch (_tab0)
            {
                case V2ShopCategory.Tools: DrawToolRow(stage); break;
                case V2ShopCategory.Equipment: DrawContainerRow(thing, chosen); break;
                default: DrawFleetRow(thing); break;
            }
        }

        /// <summary>
        /// The "take apart" button and, when the parts lie apart, a name on each. A click on a part or its name chooses the
        /// upgrade that changes it; the grips have none.
        /// </summary>
        private void DrawParts(Rect picture, string stage, V2ShopItem chosen, bool clicked)
        {
            var sections = _hologram.SectionsOf(stage);
            int hit = -1;
            var m = Event.current.mousePosition;
            clicked &= _hologram.IsOpen(0);
            if (clicked)
            {
                hit = _hologram.SectionAt(0, stage, new Vector2((m.x - picture.x) / picture.width, (m.y - picture.y) / picture.height));
            }

            for (int i = 0; _hologram.LabelsVisible(0) && i < sections.Length; i++)
            {
                var part = _hologram.SectionRect(0, stage, i);
                string name = V2Text.ToolPart(sections[i].Key);
                float w = _s20C.CalcSize(new GUIContent(name)).x + 24f, x = picture.x + part.center.x * picture.width;
                bool above = sections[i].Slide.y >= 0f;
                float y = picture.y + (above ? part.yMin : part.yMax) * picture.height;
                var plate = new Rect(x - w * 0.5f, Mathf.Clamp(above ? y - 32f : y + 4f, 216f, 734f), w, 28f);
                hit = clicked && plate.Contains(m) ? i : hit;
                bool selected = sections[i].Item == chosen.Id;
                Fill(plate, selected ? UiTheme.Orange : Graphite3);
                Txt(plate, name, _s20C, selected ? InkOnOrange : sections[i].Item != null ? Bright : Muted);
            }

            if (hit >= 0 && sections[hit].Item != null && sections[hit].Item != chosen.Id)
            {
                Choose(sections[hit].Item);
            }

            if (GUI.Button(new Rect(1484, 676, 340, 52), _hologram.IsOpen(0) ? V2Text.PutTogether : V2Text.TakeApart, _closeFlat))
            {
                _hologram.Toggle(0);
                _root.Play(SfxKind.Click, 0.4f);
            }
        }

        /// <summary>Where the card of an upgrade stands: beside the part it changes, so that the lines never cross.</summary>
        public static Rect PlaceOf(V2ShopItem it)
        {
            const float l = 356f, r = 1484f;
            float x = r, y = 250f;
            switch (it.Id)
            {
                case "container_count": x = l; y = 365f; break;
                case "container_capacity": y = 365f; break;
                case "collector_count": x = l; break;
                case "collector_power": x = l; y = 480f; break;
                case "collector_radius": y = 226f; break;
                case "collector_capacity": y = 392f; break;
                case "collector_speed": y = 558f; break;
                default:
                    if (it.RequiresItem != null)
                    {
                        bool rear = Ends(it, "_power") || Ends(it, "_cooldown"), side = Ends(it, "_capacity");
                        x = rear || side ? l : r;
                        y = rear || Ends(it, "_rate") ? 250f : 480f;
                    }
                    else if (it.Id == "gravity" || it.Id == "graviton")
                    {
                        y = 480f; // their upper place belongs to the top of the tool (speed)
                    }

                    break;
            }

            return new Rect(x, y, 340f, 150f);
        }

        private static bool Ends(V2ShopItem it, string tail) => it.Id.EndsWith(tail, System.StringComparison.Ordinal);

        private void DrawCard(Rect r, V2ShopItem it, bool selected)
        {
            var g = _root.Game;
            if (GUI.Button(r, GUIContent.none, _cardFlat) && !selected)
            {
                Choose(it.Id);
            }

            if (selected)
            {
                Frame(r, 0f, 3f, UiTheme.Orange);
            }

            var e = MainEffect(it, out string now, out string next);
            bool open = g.Catalog.PrerequisiteMet(it, g.Shop);
            Txt(new Rect(r.x + 20, r.y + 13, 300, 30), V2Text.CardName(e.Stat), _s22B, Bright);
            Values(new Rect(r.x + 20, r.y + 47, 310, 40), now, open ? next : null, _s28B, it, Bright, UiTheme.Green, Muted);
            Marks(new Rect(r.x + 20, r.y + 110, 170, 10), it, selected, UiTheme.Text, MarkEmpty);
            if (open)
            {
                PriceTag(new Rect(r.x + 180, r.y + 98, 142, 34), it, _s22R);
            }
        }

        /// <summary>The stat a card shows: the first one the next level really changes, otherwise the last one of the item.</summary>
        private V2StatEffect MainEffect(V2ShopItem it, out string now, out string next)
        {
            var g = _root.Game;
            int level = g.Shop.LevelOf(it.Id);
            bool maxed = level >= it.MaxLevel;
            V2StatEffect main = null;
            foreach (var e in it.Effects[maxed ? it.MaxLevel - 1 : level])
            {
                if (IsUnlock(e.Stat) || V2Text.StatName(e.Stat) == null)
                {
                    continue;
                }

                main = e;
                if (!maxed && System.Math.Abs(e.Value - g.Stats[e.Stat]) > 1e-9)
                {
                    break;
                }
            }

            now = V2Text.StatValue(main.Stat, g.Stats[main.Stat]);
            next = maxed ? null : V2Text.StatValue(main.Stat, main.Value);
            if (next == now)
            {
                next = null; // a new tool starts with the values the start table already names: nothing "improves"
            }

            return main;
        }

        private static bool IsUnlock(V2Stat s) => s == V2Stat.GravityUnlocked || s == V2Stat.NetUnlocked || s == V2Stat.GravitonUnlocked || s == V2Stat.PhaseUnlocked || s == V2Stat.RelayUnlocked;

        private void DrawToolRow(string stage)
        {
            var g = _root.Game;
            int i = 0;
            foreach (var it in g.Catalog.Items)
            {
                if (it.Category != V2ShopCategory.Tools || it.RequiresItem != null)
                {
                    continue;
                }

                var r = new Rect(Left + i++ * 310f, 892, 300, 118);
                int level = 0, max = 0;
                foreach (var up in g.Catalog.Items)
                {
                    if (StageItem(up) == it.Id)
                    {
                        level += g.Shop.LevelOf(up.Id);
                        max += up.MaxLevel;
                    }
                }

                bool owned = g.Shop.LevelOf(it.Id) > 0;
                if (GUI.Button(r, GUIContent.none, _cardFlat) && stage != it.Id)
                {
                    Choose(it.Id);
                }

                if (stage == it.Id)
                {
                    Frame(r, 0f, 3f, UiTheme.Orange);
                }

                SmallPicture(new Rect(r.x + 6, r.y + 4, 110, 110), it, owned);
                Txt(new Rect(r.x + 120, r.y + 14, 176, 56), NameOf(it), _s20B, Bright);
                if (owned)
                {
                    Txt(new Rect(r.x + 120, r.y + 76, 176, 28), V2Text.LevelOf(level, max), _s20, Muted);
                }
                else
                {
                    PriceTag(new Rect(r.x + 120, r.y + 76, 176, 28), it, _s20);
                }
            }
        }

        private void DrawContainerRow(V2ShopItem count, V2ShopItem chosen)
        {
            var g = _root.Game;
            int owned = g.Shop.LevelOf(count.Id), n = count.MaxLevel;
            float w = (Right - Left - 10f * (n - 1)) / n;
            for (int i = 0; i < n; i++)
            {
                var r = new Rect(Left + i * (w + 10f), 892, w, 118);
                if (GUI.Button(r, GUIContent.none, _cardFlat) && chosen != count)
                {
                    Choose(count.Id);
                }

                SmallPicture(new Rect(r.x + 4, r.y + 7, 104, 104), count, i < owned);
                Txt(new Rect(r.x + 114, r.y + 28, w - 118, 30), "№ " + (i + 1), _s20B, Bright);
                bool next = i == owned && g.Wallet.CreditsCents >= count.Prices[i] * V2Units.CreditCentsPerCredit;
                Txt(new Rect(r.x + 114, r.y + 58, w - 118, 30), i < owned ? V2Text.StatValue(V2Stat.ContainerCapacity, g.Stats[V2Stat.ContainerCapacity]) : V2Text.N(count.Prices[i]),
                    _s20, next ? UiTheme.Yellow : Muted);
            }
        }

        private void DrawFleetRow(V2ShopItem count)
        {
            int have = Mathf.RoundToInt((float)_root.Game.Stats[V2Stat.CollectorCount]);
            int max = Mathf.RoundToInt((float)count.Effects[count.MaxLevel - 1][0].Value);
            Fill(new Rect(Left, 892, Right - Left, 118), Graphite1);
            Txt(new Rect(Left + 22, 920, 150, 32), V2Text.FleetTitle, _s22B, Bright);
            Txt(new Rect(Left + 22, 950, 150, 30), V2Text.OutOf(have, max), _s20, Muted);
            float step = (Right - Left - 190f) / Mathf.Max(1, max);
            for (int i = 0; i < max; i++)
            {
                SmallPicture(new Rect(Left + 180f + i * step - 6f, 911, step + 12f, step + 12f), count, i < have);
            }
        }

        // ------------------------------------------------------------------ gear: three items side by side

        private void DrawGear(V2ShopItem chosen)
        {
            DrawStage(768, null, V2Text.Category(V2ShopCategory.Gear));
            int i = 0;
            foreach (var it in _root.Game.Catalog.Items)
            {
                if (it.Category != V2ShopCategory.Gear || i >= V2ShopHologram.Views)
                {
                    continue;
                }

                var r = new Rect(356 + i * 496, 232, 476, 620);
                bool selected = it == chosen;
                if (GUI.Button(new Rect(r.x, r.y + 410, r.width, r.height - 410), GUIContent.none, _cardFlat) && !selected)
                {
                    Choose(it.Id);
                }

                Fill(new Rect(r.x, r.y, r.width, 410), new Color(Graphite2.r, Graphite2.g, Graphite2.b, 0.6f));
                if (DrawHologram(i, new Rect(r.x + 38, r.y + 6, 400, 400), it.Id) && !selected)
                {
                    Choose(it.Id);
                }

                if (selected)
                {
                    Frame(r, 0f, 3f, UiTheme.Orange);
                }

                var e = MainEffect(it, out string now, out string next);
                Txt(new Rect(r.x + 28, r.y + 420, 420, 34), NameOf(it), _s22B, Bright);
                Txt(new Rect(r.x + 28, r.y + 450, 420, 30), V2Text.StatName(e.Stat), _s20, Muted);
                Values(new Rect(r.x + 28, r.y + 486, 420, 44), now, next, _s34B, it, Bright, UiTheme.Green, Muted);
                Marks(new Rect(r.x + 28, r.y + 564, 250, 10), it, selected, UiTheme.Text, MarkEmpty);
                PriceTag(new Rect(r.x + 288, r.y + 550, 160, 38), it, _s22R);
                i++;
            }

            DrawBuyBar(898, chosen);
        }

        // ------------------------------------------------------------------ recycler: every level on one scale

        private void DrawRecycler(V2ShopItem it)
        {
            var g = _root.Game;
            DrawStage(768, it.Id, V2Text.Category(V2ShopCategory.Furnace));
            DrawHologram(0, new Rect(330, 230, 540, 540), it.Id);
            int level = g.Shop.LevelOf(it.Id), n = it.MaxLevel + 1;
            const float x0 = 890f, floor = 640f, tall = 330f;
            float step = (1824f - x0) / n;
            double best = Value(it, it.MaxLevel, V2Stat.FurnaceCreditBp);
            Txt(new Rect(x0, 222, 900, 32), V2Text.RecyclerCredits, _s22, UiTheme.Yellow);
            for (int i = 0; i < n; i++)
            {
                double credit = Value(it, i, V2Stat.FurnaceCreditBp);
                bool owned = i <= level, next = i == level + 1;
                float h = tall * (float)(credit / best), x = x0 + i * step;
                var bar = new Rect(x + 8, floor - h, step - 22, h);
                float fill = i == level && level > 0 ? (float)_shopFeel.LevelFill(it.Id) : 1f;
                Fill(bar, owned && fill >= 1f ? PanelWhite : Graphite3);
                if (owned && fill < 1f)
                {
                    Fill(new Rect(bar.x, bar.yMax - h * fill, bar.width, h * fill), UiTheme.Green);
                }

                if (next)
                {
                    Frame(bar, 0f, 3f, UiTheme.Orange);
                }

                var c = next ? UiTheme.Green : owned ? Bright : Muted;
                Txt(new Rect(x - 8, bar.y - 34, step + 10, 30), V2Text.StatValue(V2Stat.FurnaceCreditBp, credit), _s20C, c);
                Txt(new Rect(x - 8, floor + 10, step + 10, 30), i == 0 ? V2Text.StartLevel : i.ToString(), _s20C, next ? UiTheme.Orange : c);
                Txt(new Rect(x - 8, floor + 88, step + 10, 30), V2Text.StatValue(V2Stat.FurnaceFuelBp, Value(it, i, V2Stat.FurnaceFuelBp)), _s20C, next ? UiTheme.Green : owned ? UiTheme.Cyan : Muted);
            }

            Fill(new Rect(x0, floor, 1824f - x0, 2), MarkEmpty);
            Txt(new Rect(x0, floor + 54, 900, 32), V2Text.RecyclerFuel, _s22, UiTheme.Cyan);
            long rest = 0;
            for (int i = level; i < it.MaxLevel; i++)
            {
                rest += it.Prices[i] * V2Units.CreditCentsPerCredit;
            }

            Txt(new Rect(x0, 790, 900, 32), V2Text.RecyclerLevel(level, it.MaxLevel, rest), _s22, Muted);
            DrawBuyBar(898, it);
        }

        private static double Value(V2ShopItem it, int level, V2Stat stat)
        {
            if (level > 0)
            {
                foreach (var e in it.Effects[level - 1])
                {
                    if (e.Stat == stat)
                    {
                        return e.Value;
                    }
                }
            }

            return V2Units.BasisPoints;
        }

        // ------------------------------------------------------------------ the light bar: what is bought, for how much

        private void DrawBuyBar(float top, V2ShopItem it)
        {
            var g = _root.Game;
            Fill(new Rect(Left, top, Right - Left, 112), PanelWhite);
            int level = g.Shop.LevelOf(it.Id);
            bool maxed = level >= it.MaxLevel, newTool = V2ShopFeel.IsNewTool(it, level + 1);
            float x = Left + 28;
            Column(ref x, top, newTool ? V2Text.NewToolChosen : V2Text.UpgradeChosen, NameOf(it), null, it, 460f);
            foreach (var e in it.Effects[maxed ? it.MaxLevel - 1 : level])
            {
                string name = IsUnlock(e.Stat) ? null : V2Text.StatName(e.Stat);
                if (name == null)
                {
                    continue;
                }

                string now = V2Text.StatValue(e.Stat, g.Stats[e.Stat]), next = V2Text.StatValue(e.Stat, e.Value);
                Column(ref x, top, name, newTool ? next : now, maxed || newTool || next == now ? null : next, it, 300f);
            }

            if (it.Id == "container_capacity" && g.Shop.LevelOf("container_count") > 1)
            {
                double boxes = g.Stats[V2Stat.ContainerCount];
                Column(ref x, top, V2Text.AllTogether, V2Text.StatValue(V2Stat.ContainerCapacity, boxes * g.Stats[V2Stat.ContainerCapacity]),
                    maxed ? null : V2Text.StatValue(V2Stat.ContainerCapacity, boxes * it.Effects[level][0].Value), it, 300f);
            }

            var button = new Rect(Right - 408, top + 18, 380, 76);
            string reason = LockReason(g, it);
            if (maxed)
            {
                Fill(button, new Color(0.812f, 0.89f, 0.824f));
                Txt(button, reason, _noFlat, InkGreen);
                return;
            }

            long price = g.Catalog.NextPriceCents(it, g.Shop);
            Txt(new Rect(button.x - 204, top + 18, 176, 28), V2Text.Price, _s20R, InkMuted);
            Txt(new Rect(button.x - 204, top + 44, 176, 44), V2Text.Credits(price), _s28R, Ink);
            button.x += 8f * (float)_shopFeel.Shake(it.Id);
            if (reason == null)
            {
                if (GUI.Button(button, newTool ? V2Text.Buy : V2Text.Upgrade, _goFlat))
                {
                    Buy(it);
                }

                return;
            }

            // refused by the rules: the button says why; a click shakes it and lights the missing sum
            float missing = (float)_shopFeel.Missing(it.Id);
            Fill(button, Color.Lerp(new Color(0.788f, 0.776f, 0.745f), new Color(1f, 0.72f, 0.62f), missing));
            Txt(button, reason, _noFlat, Color.Lerp(new Color(0.353f, 0.165f, 0.024f), new Color(0.6f, 0.04f, 0.02f), missing));
            var ev = Event.current;
            if (ev.type == EventType.MouseDown && ev.button == 0 && button.Contains(ev.mousePosition))
            {
                Buy(it);
                ev.Use();
            }
        }

        private void Column(ref float x, float top, string caption, string now, string next, V2ShopItem it, float limit)
        {
            float w = Mathf.Max(_s20.CalcSize(new GUIContent(caption)).x, Width(_s28B, now, next)) + 6f;
            w = Mathf.Min(w, limit);
            Txt(new Rect(x, top + 18, w, 28), caption, _s20, InkMuted);
            Values(new Rect(x, top + 46, w, 40), now, next, _s28B, it, Ink, InkGreen, InkMuted);
            x += w + 26f;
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

        private void Choose(string id)
        {
            _selectedItem = id;
            _root.Play(SfxKind.Click, 0.4f);
        }

        // ------------------------------------------------------------------ holograms

        /// <summary>
        /// Once per frame, before the GUI: the reactions run in real time; the holograms are drawn only while the shop is open,
        /// at most one missing small picture per frame.
        /// </summary>
        private void TickShop()
        {
            float dt = Time.unscaledDeltaTime;
            _shopFeel.Tick(dt);
            var it = _root.ShopOpen && !_root.SettingsOpen && _selectedItem != null ? _root.Game.Catalog.Find(_selectedItem) : null;
            if (it == null)
            {
                return;
            }

            if (it.Category == V2ShopCategory.Gear)
            {
                int view = 0;
                foreach (var gear in _root.Game.Catalog.Items)
                {
                    if (gear.Category == V2ShopCategory.Gear && view < V2ShopHologram.Views)
                    {
                        _hologram.Draw(view++, gear.Id, dt, (float)_shopFeel.Flash(gear.Id), gear == it);
                    }
                }
            }
            else
            {
                _hologram.Draw(0, it.Id, dt, (float)_shopFeel.Flash(it.Id));
            }

            PrepareSmallPicture();
        }

        /// <summary>One small picture that is missing (first use, or the graphics device was lost). False when all are there.</summary>
        private bool PrepareSmallPicture()
        {
            foreach (var it in _root.Game.Catalog.Items)
            {
                if (it.RequiresItem == null && (_hologram.PrepareSmall(it.Id, true) || _hologram.PrepareSmall(it.Id, false)))
                {
                    return true;
                }
            }

            return false;
        }

        private void OnDestroy() => _hologram.Dispose();

        /// <summary>
        /// The hologram of an item; the icon when the game has no model. The mouse turns it; true when it was clicked without
        /// turning.
        /// </summary>
        private bool DrawHologram(int view, Rect r, string itemId)
        {
            int id = GUIUtility.GetControlID(FocusType.Passive);
            if (!_hologram.Has(itemId))
            {
                var old = GUI.color;
                GUI.color = UiTheme.Cyan;
                GUI.DrawTexture(new Rect(r.center.x - 90, r.center.y - 90, 180, 180), HudIconTexture.Get(IconOf(_root.Game.Catalog.Find(itemId)), 256));
                GUI.color = old;
                return false;
            }

            if (_hologram.Shows(view, itemId) && Event.current.type == EventType.Repaint)
            {
                GUI.DrawTexture(r, _hologram.Picture(view), ScaleMode.StretchToFill, true);
            }

            var e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
            {
                GUIUtility.hotControl = id;
                _dragged = 0f;
                e.Use();
            }
            else if (GUIUtility.hotControl == id && e.type == EventType.MouseDrag)
            {
                _dragged += e.delta.magnitude;
                _hologram.Drag(view, e.delta);
                e.Use();
            }
            else if (GUIUtility.hotControl == id && e.rawType == EventType.MouseUp)
            {
                GUIUtility.hotControl = 0;
                return _dragged < 4f;
            }

            return false;
        }

        private float _dragged;

        private void SmallPicture(Rect r, V2ShopItem it, bool owned)
        {
            var t = _hologram.Small(it.Id, owned);
            if (t != null)
            {
                GUI.DrawTexture(r, t, ScaleMode.ScaleToFit, true);
                return;
            }

            var old = GUI.color;
            GUI.color = owned ? UiTheme.Cyan : Muted;
            GUI.DrawTexture(new Rect(r.center.x - r.width * 0.3f, r.center.y - r.height * 0.3f, r.width * 0.6f, r.height * 0.6f), HudIconTexture.Get(IconOf(it), 64));
            GUI.color = old;
        }

        /// <summary>The line from a card to the part the upgrade changes: level at the card, then straight to the point.</summary>
        private static void Callout(Rect card, Rect picture, Vector2 part, bool selected)
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            bool left = card.x < picture.x;
            var to = new Vector2(picture.x + part.x * picture.width, picture.y + part.y * picture.height);
            var from = new Vector2(left ? card.xMax : card.x, card.y + 72f);
            var knee = new Vector2(from.x + (left ? 30f : -30f), from.y);
            var c = selected ? UiTheme.Orange : new Color(0.435f, 0.494f, 0.541f);
            float t = selected ? 3f : 1.5f, dot = selected ? 14f : 8f;
            Segment(from, knee, t, c);
            Segment(knee, to, t, c);
            GUI.DrawTexture(new Rect(to.x - dot * 0.5f, to.y - dot * 0.5f, dot, dot), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, selected ? c : Muted, 0f, dot * 0.5f);
        }

        private static void Segment(Vector2 a, Vector2 b, float t, Color c)
        {
            var d = b - a;
            var matrix = GUI.matrix;
            GUI.matrix = matrix * Matrix4x4.TRS(new Vector3(a.x, a.y, 0f), Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg), Vector3.one);
            GUI.DrawTexture(new Rect(0f, -t * 0.5f, d.magnitude, t), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c, 0f, 0f);
            GUI.matrix = matrix;
        }

        // ------------------------------------------------------------------ small parts

        /// <summary>"now → next"; the value just bought flashes green.</summary>
        private void Values(Rect r, string now, string next, GUIStyle style, V2ShopItem it, Color text, Color better, Color arrow)
        {
            float w = Mathf.Min(r.width, style.CalcSize(new GUIContent(now)).x), arrowW = style.fontSize * 1.8f;
            Txt(new Rect(r.x, r.y, w + 2f, r.height), now, style, Color.Lerp(text, better, (float)_shopFeel.Flash(it.Id)));
            if (next != null)
            {
                Txt(new Rect(r.x + w + style.fontSize * 0.3f, r.y, arrowW, r.height), "→", style, arrow);
                Txt(new Rect(r.x + w + arrowW, r.y, r.width - w - arrowW + 2f, r.height), next, style, better);
            }
        }

        private static float Width(GUIStyle style, string now, string next) =>
            style.CalcSize(new GUIContent(now)).x + (next != null ? style.fontSize * 1.8f + style.CalcSize(new GUIContent(next)).x : 0f);

        /// <summary>Price of the next level: yellow when affordable, grey when not, "maxed" when there is none.</summary>
        private void PriceTag(Rect r, V2ShopItem it, GUIStyle style)
        {
            var g = _root.Game;
            long price = g.Catalog.NextPriceCents(it, g.Shop);
            Txt(r, price < 0 ? V2Text.MaxLevel : V2Text.Credits(price), style, price < 0 ? UiTheme.Green : g.Wallet.CreditsCents >= price ? UiTheme.Yellow : Muted);
        }

        /// <summary>One mark per level; the newest one fills after a purchase, the next one is outlined on the chosen card.</summary>
        private void Marks(Rect r, V2ShopItem it, bool selected, Color full, Color empty)
        {
            const float gap = 4f;
            int level = _root.Game.Shop.LevelOf(it.Id), max = it.MaxLevel;
            float w = Mathf.Min(28f, (r.width - gap * (max - 1)) / max), fill = (float)_shopFeel.LevelFill(it.Id);
            for (int i = 0; i < max; i++)
            {
                var m = new Rect(r.x + i * (w + gap), r.y, w, r.height);
                if (i == level && selected)
                {
                    Frame(m, 0f, 2f, UiTheme.Orange);
                    continue;
                }

                Fill(m, empty);
                if (i < level)
                {
                    float k = i == level - 1 ? fill : 1f;
                    Fill(new Rect(m.x, m.y, m.width * k, m.height), Color.Lerp(UiTheme.Green, full, k));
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

        private static void Txt(Rect r, string s, GUIStyle style, Color c)
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            var old = GUI.contentColor;
            GUI.contentColor = c;
            GUI.Label(r, s, style);
            GUI.contentColor = old;
        }

        /// <summary>White text styles (tinted when drawn) and flat buttons: at rest, under the mouse, pressed; "unavailable" is drawn apart.</summary>
        private void ShopStyles()
        {
            GUIStyle Text(int size, bool bold, TextAnchor anchor)
            {
                var s = UiTheme.Label(GUI.skin.label, size, bold);
                s.alignment = anchor;
                s.padding = new RectOffset(0, 0, 0, 0);
                s.wordWrap = false;
                s.normal.textColor = Color.white;
                return s;
            }

            _s20 = Text(20, false, TextAnchor.MiddleLeft);
            _s20R = Text(20, false, TextAnchor.MiddleRight);
            _s20C = Text(20, true, TextAnchor.MiddleCenter);
            _s20B = Text(20, true, TextAnchor.MiddleLeft);
            _s20B.wordWrap = true;
            _s22 = Text(22, false, TextAnchor.MiddleLeft);
            _s22R = Text(22, true, TextAnchor.MiddleRight);
            _s22B = Text(22, true, TextAnchor.MiddleLeft);
            _s28B = Text(28, true, TextAnchor.MiddleLeft);
            _s28R = Text(28, true, TextAnchor.MiddleRight);
            _s34B = Text(34, true, TextAnchor.MiddleLeft);
            _noFlat = Text(22, true, TextAnchor.MiddleCenter);
            _noFlat.wordWrap = true;

            GUIStyle Flat(Color rest, Color hover, Color press, Color text, TextAnchor anchor)
            {
                var s = Text(22, true, anchor);
                s.wordWrap = true;
                s.padding = anchor == TextAnchor.MiddleLeft ? new RectOffset(24, 8, 0, 0) : new RectOffset(8, 8, 0, 0);
                s.normal.background = Solid(rest);
                s.hover.background = Solid(hover);
                s.active.background = Solid(press);
                s.normal.textColor = s.hover.textColor = s.active.textColor = text;
                return s;
            }

            var deep = new Color(0.78f, 0.34f, 0.05f);
            _tabFlat = Flat(Graphite1, Graphite3, deep, Bright, TextAnchor.MiddleLeft);
            _tabFlat.onNormal.background = _tabFlat.onHover.background = _tabFlat.onActive.background = Solid(UiTheme.Orange);
            _tabFlat.onNormal.textColor = _tabFlat.onHover.textColor = _tabFlat.onActive.textColor = InkOnOrange;
            _cardFlat = Flat(Graphite2, Graphite3, new Color(0.3f, 0.2f, 0.14f), Bright, TextAnchor.MiddleLeft);
            _closeFlat = Flat(Graphite1, Graphite3, deep, Bright, TextAnchor.MiddleCenter);
            _goFlat = Flat(UiTheme.Orange, new Color(1f, 0.62f, 0.32f), deep, InkOnOrange, TextAnchor.MiddleCenter);
        }

        private static Texture2D Solid(Color c)
        {
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave };
            t.SetPixel(0, 0, c);
            t.Apply(false, true);
            return t;
        }
    }
}

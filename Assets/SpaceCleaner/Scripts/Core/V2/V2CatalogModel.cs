using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core.V2
{
    /// <summary>
    /// Parameters of the tiered price model. One formula prices every line:
    /// price(level i) = TierBase[tier] x Growth^i (x UnlockFactor for the first level of a tool, x AutomationFactor for drones and
    /// equipment), monotone per line. Three named variants are compared by the economy simulator (docs/V24_ECONOMY.md).
    /// </summary>
    public sealed class V2TieredPrices
    {
        public string Name = "smooth";
        /// <summary>Level-1 price of a line in each equipment tier (0 = first purchases … 4 = phase net, 5 = quantum relay).</summary>
        public double[] TierBase = { 1300, 1200, 2400, 8500, 40000 };
        /// <summary>Growth per level by shop category (index = (int)V2ShopCategory: tools, gear, furnace, automation, equipment); no per-item tuning.</summary>
        public double[] Growth = { 1.72, 1.65, 2.3, 1.85, 1.85 };
        /// <summary>The first level of a tool line (the unlock) costs this many times the tier base: a new tool is a goal.</summary>
        public double UnlockFactor = 2.0;
        /// <summary>Drone and equipment lines (except the first collector) are multiplied by this factor.</summary>
        public double AutomationFactor = 1.0;
        /// <summary>The first collector is the door into automation, priced on its own (target: first drone at 45–60 min).</summary>
        public long FirstCollectorPrice = 7000;
        /// <summary>The first storage container (a cheap door into the equipment).</summary>
        public long FirstContainerPrice = 2500;

        /// <summary>
        /// Early curve: a price P below <see cref="EarlyBelow"/> becomes EarlyBelow x (P / EarlyBelow)^EarlyCurve. The cheapest lines drop the
        /// most, the change fades out towards EarlyBelow and dearer prices stay as they are, so the order of prices never changes. 0 = off.
        /// </summary>
        public double EarlyBelow = 0;
        public double EarlyCurve = 1.0;

        public V2TieredPrices Clone()
        {
            var c = (V2TieredPrices)MemberwiseClone();
            c.TierBase = (double[])TierBase.Clone();
            c.Growth = (double[])Growth.Clone();
            return c;
        }
    }

    /// <summary>Price model of the shop: pure data and one formula; no engine types.</summary>
    public static class V2CatalogModel
    {
        /// <summary>The variant the game ships with (chosen by the economy simulator).</summary>
        public static readonly V2TieredPrices Selected = V24();

        /// <summary>V2.4: recalibrated for the new tool line and the recycler that also raises fuel (docs/V24_ECONOMY.md).</summary>
        public static V2TieredPrices V24() => new V2TieredPrices
        {
            Name = "v24",
            TierBase = new double[] { 1200, 1500, 3000, 46000, 138000, 335000 },
            Growth = new[] { 2.3, 1.65, 2.5, 1.86, 1.8 },
            AutomationFactor = 0.9,
            FirstCollectorPrice = 7800,
            EarlyBelow = 6000,
            EarlyCurve = 1.9,
        };

        /// <summary>Comparison variant: everything after the first purchases a quarter cheaper.</summary>
        public static V2TieredPrices V24Soft()
        {
            var p = V24();
            p.Name = "v24_soft";
            p.TierBase = new double[] { 1200, 1500, 2700, 32500, 97000, 237000 };
            p.FirstCollectorPrice = 5900;
            return p;
        }

        /// <summary>Comparison variant: later tools and automation a third dearer.</summary>
        public static V2TieredPrices V24Hard()
        {
            var p = V24();
            p.Name = "v24_hard";
            p.TierBase = new double[] { 1200, 1500, 3800, 56500, 172000, 421000 };
            p.FirstCollectorPrice = 10400;
            return p;
        }

        /// <summary>Prices of V2.2 ("smooth"); only used to refund purchases of old runs (<see cref="V2LegacyShop"/>).</summary>
        public static V2TieredPrices LegacyV22() => new V2TieredPrices();

        /// <summary>Prices of V2.3; only used to refund purchases of old runs.</summary>
        public static V2TieredPrices LegacyV23() => new V2TieredPrices
        {
            Name = "v23",
            TierBase = new double[] { 1500, 1550, 2600, 6000, 25000 },
            FirstCollectorPrice = 6200,
        };

        /// <summary>Prices of the v2.4.0 draft; only used to refund the transporter drones that left in v2.4.1. Frozen.</summary>
        public static V2TieredPrices LegacyV240() => new V2TieredPrices
        {
            Name = "v24",
            TierBase = new double[] { 1200, 1500, 2700, 6000, 17000, 40000 },
            Growth = new[] { 1.72, 1.65, 2.5, 1.8, 1.8 },
            AutomationFactor = 0.9,
            FirstCollectorPrice = 6000,
        };

        public static V2TieredPrices[] Variants() => new[] { V24(), V24Soft(), V24Hard() };

        /// <summary>True for the first level of a tool line: buying it gives the player a new tool.</summary>
        public static bool IsToolUnlock(V2ShopItem it) =>
            it.Category == V2ShopCategory.Tools && it.Effects.Count > 0 && it.Effects[0].Length > 0 && IsUnlockStat(it.Effects[0][0].Stat);

        private static bool IsUnlockStat(V2Stat s) => s == V2Stat.GravityUnlocked || s == V2Stat.NetUnlocked || s == V2Stat.GravitonUnlocked
                                                      || s == V2Stat.PhaseUnlocked || s == V2Stat.RelayUnlocked;

        /// <summary>The price formula of one level before the per-line monotone correction (shared with the legacy refund table).</summary>
        public static long PriceOf(V2TieredPrices p, V2ShopCategory category, int tier, int level, bool unlock)
        {
            double price = p.TierBase[Math.Max(0, Math.Min(p.TierBase.Length - 1, tier))] * Math.Pow(p.Growth[(int)category], level);
            if (category == V2ShopCategory.Automation || category == V2ShopCategory.Equipment)
            {
                price *= p.AutomationFactor;
            }

            if (level == 0 && unlock)
            {
                price *= p.UnlockFactor;
            }

            if (price < p.EarlyBelow)
            {
                price = p.EarlyBelow * Math.Pow(price / p.EarlyBelow, p.EarlyCurve);
            }

            return Math.Max(1, (long)Math.Round(price / 10.0, MidpointRounding.AwayFromZero) * 10); // round to tens like Excel ROUND
        }

        /// <summary>Fills every price of <paramref name="c"/> from the model (structure and effects stay). Returns the same catalog.</summary>
        public static V2ShopCatalog Apply(V2ShopCatalog c, V2TieredPrices p)
        {
            foreach (var it in c.Items)
            {
                bool unlock = IsToolUnlock(it);
                for (int i = 0; i < it.Prices.Length; i++)
                {
                    it.Prices[i] = PriceOf(p, it.Category, it.Tier, i, unlock);
                }

                if (it.Id == "collector_count")
                {
                    it.Prices[0] = p.FirstCollectorPrice;
                }
                else if (it.Id == "container_count")
                {
                    it.Prices[0] = p.FirstContainerPrice;
                }

                for (int i = 1; i < it.Prices.Length; i++)
                {
                    it.Prices[i] = Math.Max(it.Prices[i], it.Prices[i - 1] + 10);
                }
            }

            return c;
        }
    }

    /// <summary>
    /// V2.4: what happens to the purchases of a run started in V2.2 / V2.3. Lines that left the shop (electromagnet, industrial
    /// grabber, magnetic buoys, heavy drones, transporter drones) are refunded in full at the price they were bought for. The old gravity collector was
    /// the strong late device, which is now called Graviton: its levels move to the Graviton line and the small gravity collector
    /// comes with it. Every level above a line's new maximum is refunded too, so no purchase ever disappears.
    /// </summary>
    public static class V2LegacyShop
    {
        private sealed class Line
        {
            public V2ShopCategory Category;
            public int Tier, Levels;
            public bool Unlock;
            public string MovesTo;
        }

        private static readonly Dictionary<string, Line> Lines = new Dictionary<string, Line>(StringComparer.Ordinal)
        {
            { "magnet", Tool(1, 5, true) }, { "magnet_power", Tool(1, 5) }, { "magnet_speed", Tool(1, 5) },
            { "grabber", Tool(4, 5, true) }, { "grabber_power", Tool(4, 1) }, { "grabber_rate", Tool(4, 4) }, { "grabber_capacity", Tool(4, 4) },
            { "gravity", Tool(3, 6, true, "graviton") }, { "gravity_capacity", Tool(3, 5, false, "graviton_capacity") },
            { "gravity_rate", Tool(3, 5, false, "graviton_rate") }, { "gravity_power", Tool(3, 1, false, "graviton_power") },
            { "buoy_count", Other(V2ShopCategory.Equipment, 3, 6) }, { "buoy_radius", Other(V2ShopCategory.Equipment, 3, 5) },
            { "buoy_power", Other(V2ShopCategory.Equipment, 3, 5) },
            { "heavy_count", Other(V2ShopCategory.Automation, 4, 5) }, { "heavy_power", Other(V2ShopCategory.Automation, 4, 1) },
            { "heavy_speed", Other(V2ShopCategory.Automation, 4, 4) }, { "heavy_rate", Other(V2ShopCategory.Automation, 4, 4) },
            { "heavy_radius", Other(V2ShopCategory.Automation, 4, 4) }, { "heavy_capacity", Other(V2ShopCategory.Automation, 4, 2) },
            { "transporter_count", Other(V2ShopCategory.Automation, 3, 8) }, { "transporter_capacity", Other(V2ShopCategory.Automation, 3, 4) },
            { "transporter_speed", Other(V2ShopCategory.Automation, 3, 5) }, { "transporter_radius", Other(V2ShopCategory.Automation, 3, 3) },
        };

        private static Line Tool(int tier, int levels, bool unlock = false, string movesTo = null) =>
            new Line { Category = V2ShopCategory.Tools, Tier = tier, Levels = levels, Unlock = unlock, MovesTo = movesTo };

        private static Line Other(V2ShopCategory category, int tier, int levels) => new Line { Category = category, Tier = tier, Levels = levels };

        /// <summary>Price in whole credits of level <paramref name="level"/> (0-based) of a retired or moved line in the old shop.</summary>
        public static long OldPrice(string id, int level, string balanceVersion)
        {
            var l = Lines[id];
            var p = PricesOf(balanceVersion);
            if (id == "buoy_count" && level == 0)
            {
                return p.FirstContainerPrice * 2;
            }

            return V2CatalogModel.PriceOf(p, l.Category, l.Tier, level, l.Unlock);
        }

        private static V2TieredPrices PricesOf(string balanceVersion) =>
            balanceVersion != null && balanceVersion.StartsWith("v2.2", StringComparison.Ordinal) ? V2CatalogModel.LegacyV22()
            : balanceVersion != null && balanceVersion.StartsWith("v2.4", StringComparison.Ordinal) ? V2CatalogModel.LegacyV240() : V2CatalogModel.LegacyV23();

        /// <summary>
        /// A run saved by the v2.4.0 draft: only the transporter lines left the shop since. Everything else is copied unchanged (and
        /// checked by the caller).
        /// </summary>
        public static bool TryRetireTransporters(IEnumerable<KeyValuePair<string, int>> saved, string balanceVersion, IDictionary<string, int> levels,
            out long refundCents, out string error)
        {
            refundCents = 0;
            error = null;
            foreach (var kv in saved)
            {
                if (!kv.Key.StartsWith("transporter_", StringComparison.Ordinal))
                {
                    levels[kv.Key] = kv.Value;
                    continue;
                }

                if (!Lines.TryGetValue(kv.Key, out var line) || kv.Value < 0 || kv.Value > line.Levels)
                {
                    error = "shop item " + kv.Key;
                    return false;
                }

                for (int i = 0; i < kv.Value; i++)
                {
                    refundCents += OldPrice(kv.Key, i, balanceVersion) * V2Units.CreditCentsPerCredit;
                }
            }

            return true;
        }

        /// <summary>
        /// Converts old shop levels into levels of <paramref name="catalog"/>. Returns false for a level the old shop never sold (corrupt data).
        /// </summary>
        public static bool TryMigrate(IEnumerable<KeyValuePair<string, int>> old, string balanceVersion, V2ShopCatalog catalog,
            IDictionary<string, int> levels, out long refundCents, out string error)
        {
            refundCents = 0;
            error = null;
            foreach (var kv in old)
            {
                if (kv.Value == 0)
                {
                    continue;
                }

                if (!Lines.TryGetValue(kv.Key, out var line))
                {
                    var same = catalog.Find(kv.Key);
                    if (same == null || kv.Value < 0 || kv.Value > same.MaxLevel)
                    {
                        error = "shop item " + kv.Key;
                        return false;
                    }

                    levels[kv.Key] = kv.Value;
                    continue;
                }

                if (kv.Value < 0 || kv.Value > line.Levels)
                {
                    error = "shop item " + kv.Key;
                    return false;
                }

                int keep = 0;
                if (line.MovesTo != null)
                {
                    keep = Math.Min(kv.Value, catalog.Find(line.MovesTo).MaxLevel);
                    levels[line.MovesTo] = keep;
                    if (kv.Key == "gravity")
                    {
                        levels["gravity"] = 1;
                    }
                }

                for (int i = keep; i < kv.Value; i++)
                {
                    refundCents += OldPrice(kv.Key, i, balanceVersion) * V2Units.CreditCentsPerCredit;
                }
            }

            return true;
        }
    }
}

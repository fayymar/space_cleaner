using System;

namespace SpaceCleaner.Core.V2
{
    /// <summary>
    /// Parameters of the tiered price model (V2.2). One formula prices every line:
    /// price(level i) = TierBase[tier] x Growth^i (x UnlockFactor for the first level of a tool, x AutomationFactor for drones and
    /// equipment), monotone per line. Three named variants are compared by the economy simulator (docs/V22_ECONOMY.md).
    /// </summary>
    public sealed class V2TieredPrices
    {
        public string Name = "smooth";
        /// <summary>Level-1 price of a line in each equipment tier (0 = first purchases … 4 = late automation and the grabber).</summary>
        public double[] TierBase = { 1300, 1200, 2400, 8500, 40000 };
        /// <summary>Growth per level by shop category (index = (int)V2ShopCategory: tools, gear, furnace, automation, equipment); no per-item tuning.</summary>
        public double[] Growth = { 1.72, 1.65, 2.3, 1.85, 1.85 };
        /// <summary>The first level of a tool line (the unlock) costs this many times the tier base: a new tool is a goal.</summary>
        public double UnlockFactor = 2.0;
        /// <summary>Drone and equipment lines (except the first collector) are multiplied by this factor.</summary>
        public double AutomationFactor = 1.0;
        /// <summary>The first collector is the door into automation, priced on its own (target: first drone at 45–60 min).</summary>
        public long FirstCollectorPrice = 7000;
        /// <summary>The first storage container and the first buoy (cheap doors into the equipment).</summary>
        public long FirstContainerPrice = 2500;

        public V2TieredPrices Clone()
        {
            var c = (V2TieredPrices)MemberwiseClone();
            c.TierBase = (double[])TierBase.Clone();
            c.Growth = (double[])Growth.Clone();
            return c;
        }
    }

    /// <summary>Price model of V2.2: pure data and one formula; no engine types.</summary>
    public static class V2CatalogModel
    {
        /// <summary>The variant the game ships with (chosen by the economy simulator).</summary>
        public static readonly V2TieredPrices Selected = V23(); // V2.3 (V2.2 shipped Smooth)

        /// <summary>Variant 1: smooth progression (moderate tier steps, steady growth).</summary>
        public static V2TieredPrices Smooth() => new V2TieredPrices();

        /// <summary>Variant 2: strong jumps on new tools (expensive unlocks, cheap levels inside a tier).</summary>
        public static V2TieredPrices Jumps() => new V2TieredPrices
        {
            Name = "jumps",
            TierBase = new double[] { 700, 1100, 3600, 12000, 45000 },
            Growth = new[] { 1.45, 1.45, 1.9, 1.6, 1.6 },
            UnlockFactor = 4.0,
        };

        /// <summary>Variant 3: faster automation (cheaper drones and equipment, an earlier first collector).</summary>
        public static V2TieredPrices FastAutomation() => new V2TieredPrices
        {
            Name = "fast_automation",
            AutomationFactor = 0.6,
            FirstCollectorPrice = 6000,
            FirstContainerPrice = 1500,
        };

        /// <summary>
        /// V2.3: the smooth model recalibrated on the layered field and the measured x1 runs (docs/V23_ECONOMY.md): the first
        /// purchases a little dearer (a fast player reached them in 1-3 min), the first collector, the gravity collector and the
        /// grabber cheaper (on the layered field the better-paying medium objects lie further out, so mid-game income is lower).
        /// </summary>
        public static V2TieredPrices V23() => new V2TieredPrices
        {
            Name = "v23",
            TierBase = new double[] { 1500, 1550, 2600, 6000, 25000 },
            FirstCollectorPrice = 6200,
        };

        public static V2TieredPrices[] Variants() => new[] { Smooth(), Jumps(), FastAutomation(), V23() };

        private static bool IsUnlockLine(V2ShopItem it) =>
            it.Category == V2ShopCategory.Tools && it.Effects.Count > 0 && it.Effects[0].Length > 0
            && (it.Effects[0][0].Stat == V2Stat.MagnetUnlocked || it.Effects[0][0].Stat == V2Stat.NetUnlocked
                || it.Effects[0][0].Stat == V2Stat.GravityUnlocked || it.Effects[0][0].Stat == V2Stat.GrabberUnlocked);

        /// <summary>Fills every price of <paramref name="c"/> from the model (structure and effects stay). Returns the same catalog.</summary>
        public static V2ShopCatalog Apply(V2ShopCatalog c, V2TieredPrices p)
        {
            foreach (var it in c.Items)
            {
                double b = p.TierBase[Math.Max(0, Math.Min(p.TierBase.Length - 1, it.Tier))];
                bool automation = it.Category == V2ShopCategory.Automation || it.Category == V2ShopCategory.Equipment;
                for (int i = 0; i < it.Prices.Length; i++)
                {
                    double price = b * Math.Pow(p.Growth[(int)it.Category], i);
                    if (automation)
                    {
                        price *= p.AutomationFactor;
                    }

                    if (i == 0 && IsUnlockLine(it))
                    {
                        price *= p.UnlockFactor;
                    }

                    it.Prices[i] = Math.Max(1, (long)Math.Round(price / 10.0, MidpointRounding.AwayFromZero) * 10); // round to tens like Excel ROUND
                }

                if (it.Id == "collector_count")
                {
                    it.Prices[0] = p.FirstCollectorPrice;
                }
                else if (it.Id == "container_count" || it.Id == "buoy_count")
                {
                    it.Prices[0] = it.Id == "buoy_count" ? p.FirstContainerPrice * 2 : p.FirstContainerPrice;
                }

                for (int i = 1; i < it.Prices.Length; i++)
                {
                    it.Prices[i] = Math.Max(it.Prices[i], it.Prices[i - 1] + 10);
                }
            }

            return c;
        }
    }
}

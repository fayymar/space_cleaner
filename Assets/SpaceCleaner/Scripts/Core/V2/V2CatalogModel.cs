using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core.V2
{
    /// <summary>Parameters of the tiered price model (Economy Lab model B).</summary>
    public sealed class V2TieredPrices
    {
        /// <summary>Price of level 1 of a line in each equipment tier (T1 hands and first tools ... T4 heavy automation).</summary>
        public double[] TierBase = { 600, 1900, 6100, 19500 };
        /// <summary>Every line grows by the same factor per level (no per-item tuning).</summary>
        public double Growth = 1.6;
        /// <summary>Automation lines (all levels except the first collector) are multiplied by this factor: drones are a long-term goal.</summary>
        public double AutomationFactor = 18.5;
        /// <summary>The first collector is the door into automation, priced on its own (calibrated: first drone at 45–60 min).</summary>
        public long FirstCollectorPrice = 22000;
        /// <summary>The first collector's tier base is one level up from its tier (it opens the tier).</summary>
        public double CollectorLineBoost = 1.6;
    }

    /// <summary>
    /// Price models of the V2.1 Economy Lab. Model B (Machinations "tiered mining" / "incremental digging" diagrams): a fixed tier
    /// ladder (x3.2 per tier) and one growth factor for every line, so higher equipment tiers overtake the starting income
    /// over time, plus two calibrated knobs (automation factor, first-collector price). Pure data; no engine types.
    /// </summary>
    public static class V2CatalogModel
    {
        /// <summary>The model the game ships with (calibrated by `dotnet run --project Tools/DotNet/EconomySim -- v21`).</summary>
        public static readonly V2TieredPrices Selected = new V2TieredPrices();

        public static int TierOf(string id)
        {
            if (id.StartsWith("transporter", StringComparison.Ordinal))
            {
                return 3;
            }

            // dismantlers sit one tier lower than transporters: at the top tier the upgrade-impact study showed a negative
            // marginal value (the line slowed the run down: it was bought late for little gain)
            // buoys moved up to this tier after the Unity build run showed them dominating mid-game (21 % cleared at minute 90)
            if (id.StartsWith("gravity", StringComparison.Ordinal) || id.StartsWith("collector", StringComparison.Ordinal)
                || id.StartsWith("dismantler", StringComparison.Ordinal) || id.StartsWith("buoy", StringComparison.Ordinal))
            {
                return 2;
            }

            if (id.StartsWith("cutter", StringComparison.Ordinal) || id.StartsWith("container", StringComparison.Ordinal) || id == "compressor")
            {
                return 1;
            }

            return 0;
        }

        /// <summary>Replaces every price of <paramref name="c"/> by the tiered model (structure and effects stay). Returns the same catalog.</summary>
        public static V2ShopCatalog ApplyTiered(V2ShopCatalog c, V2TieredPrices p)
        {
            foreach (var it in c.Items)
            {
                double b = p.TierBase[TierOf(it.Id)];
                if (it.Id == "collector_count")
                {
                    b *= p.CollectorLineBoost;
                }

                for (int i = 0; i < it.Prices.Length; i++)
                {
                    double price = b * Math.Pow(p.Growth, i);
                    if (it.Category == V2ShopCategory.Automation && !(it.Id == "collector_count" && i == 0))
                    {
                        price *= p.AutomationFactor;
                    }

                    it.Prices[i] = Math.Max(1, (long)Math.Round(price));
                }

                if (it.Id == "collector_count")
                {
                    it.Prices[0] = p.FirstCollectorPrice;
                }

                for (int i = 1; i < it.Prices.Length; i++)
                {
                    it.Prices[i] = Math.Max(it.Prices[i], it.Prices[i - 1] + 1);
                }
            }

            return c;
        }
    }
}

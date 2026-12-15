using System;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>
    /// M13.12: the progression model on the default config. Model results, not measurements: they check that every item
    /// can be reached in any purchase order (no economic or technology dead end) and print the timelines for the docs.
    /// </summary>
    public sealed class M13ProgressionTests
    {
        [TestCase(ProgressionModel.Strategy.ManualFirst)]
        [TestCase(ProgressionModel.Strategy.AutomationFirst)]
        [TestCase(ProgressionModel.Strategy.Cheapest)]
        [TestCase(ProgressionModel.Strategy.Logistics)]
        [TestCase(ProgressionModel.Strategy.ResearchFirst)]
        [TestCase(ProgressionModel.Strategy.Suboptimal)]
        [TestCase(ProgressionModel.Strategy.RushHome)]
        [TestCase(ProgressionModel.Strategy.Completionist)]
        public void EveryPurchaseOrder_ReachesEverything_AndTheFuelGoal(ProgressionModel.Strategy strategy)
        {
            var r = ProgressionModel.Run(GameBalance.CreatePrototypeDefaults(), strategy);
            TestContext.WriteLine("== " + strategy + " ==");
            TestContext.WriteLine(r.Report());
            TestContext.WriteLine("fuel goal: " + r.FuelGoalMinutes.ToString("0") + " min, all bought: " + r.AllBoughtMinutes.ToString("0")
                                  + " min, full clean: " + r.FullCleanMinutes.ToString("0") + " min");
            foreach (var pair in r.BySource)
            {
                TestContext.WriteLine("  " + pair.Key + ": " + (pair.Value / Math.Max(1, r.TotalUnits) * 100).ToString("0.0") + " %");
            }

            foreach (var c in r.Hourly)
            {
                TestContext.WriteLine($"  h{c.Minutes / 60:0}: credits {c.Credits:0}, fuel {c.Fuel:0}, recycled {c.Recycled:0}, researched {c.Researched}, bought {c.Bought}");
            }

            Assert.That(r.Stuck, Is.Empty, "items never bought: " + string.Join(", ", r.Stuck));
            Assert.That(double.IsNaN(r.FuelGoalMinutes), Is.False, "the fuel goal is reachable");
            Assert.That(double.IsNaN(r.FullCleanMinutes), Is.False, "the whole orbit can be cleaned");
        }

        /// <summary>M14.1 (8.1): the model calibrated with the measured equipment efficiency (EconomyValidationTests).</summary>
        [TestCase(ProgressionModel.Strategy.ManualFirst)]
        [TestCase(ProgressionModel.Strategy.AutomationFirst)]
        [TestCase(ProgressionModel.Strategy.Cheapest)]
        [TestCase(ProgressionModel.Strategy.Suboptimal)]
        public void CalibratedModel_Report(ProgressionModel.Strategy strategy)
        {
            var p = new PlayerModelSettings { BeaconEfficiency = 0.5, VesselEfficiency = 0.65 }; // M18: vessel hops between clusters (measured 65–76 %, was 12–16 %)
            var r = ProgressionModel.Run(GameBalance.CreatePrototypeDefaults(), strategy, p);
            TestContext.WriteLine($"calibrated {strategy}: fuel goal {r.FuelGoalMinutes:0} min, all bought {r.AllBoughtMinutes:0} min, full clean {r.FullCleanMinutes:0} min, stuck {r.Stuck.Count}");
            foreach (var pair in r.BySource)
            {
                TestContext.WriteLine("  " + pair.Key + ": " + (pair.Value / Math.Max(1, r.TotalUnits) * 100).ToString("0.0") + " %");
            }

            Assert.That(r.Stuck, Is.Empty);
        }

        /// <summary>
        /// M14.1 (8.4): the shop margin. Prices are scaled so the world pays for the whole shop exactly 1.1×, 1.75× or 2.5×
        /// (today: ≈2.7×). Reports the validation result and the model timings of three strategies for each.
        /// </summary>
        [TestCase(1.10)]
        [TestCase(1.75)]
        [TestCase(2.50)]
        public void ShopMargin_Variants_Report(double margin)
        {
            var b = GameBalance.CreatePrototypeDefaults();
            var s = GameSession.CreateNew(b);
            long world = 0;
            for (int k = 0; k < s.SectorCount; k++)
            {
                world += s.GetSectorTotalUnits(k);
            }

            long shop = 0;
            foreach (var u in b.Upgrades)
            {
                shop += u.CostCredits;
            }

            double scale = world * (double)b.CreditsPerUnit / margin / shop;
            foreach (var u in b.Upgrades)
            {
                u.CostCredits = Math.Max(1, (long)Math.Round(u.CostCredits * scale));
            }

            var errors = b.Validate();
            TestContext.WriteLine($"margin {margin:0.00}× (prices ×{scale:0.000}): validation {(errors.Count == 0 ? "OK" : string.Join(" | ", errors))}");
            foreach (var strategy in new[] { ProgressionModel.Strategy.ManualFirst, ProgressionModel.Strategy.AutomationFirst, ProgressionModel.Strategy.Cheapest })
            {
                var r = ProgressionModel.Run(b, strategy);
                TestContext.WriteLine($"  {strategy}: fuel goal {r.FuelGoalMinutes:0} min, all bought {r.AllBoughtMinutes:0} min, full clean {r.FullCleanMinutes:0} min, stuck {r.Stuck.Count}");
            }
        }
    }
}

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

            Assert.That(r.Stuck, Is.Empty, "items never bought: " + string.Join(", ", r.Stuck));
            Assert.That(double.IsNaN(r.FuelGoalMinutes), Is.False, "the fuel goal is reachable");
            Assert.That(double.IsNaN(r.FullCleanMinutes), Is.False, "the whole orbit can be cleaned");
        }
    }
}

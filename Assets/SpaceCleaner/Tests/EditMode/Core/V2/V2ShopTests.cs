using System.Linq;
using NUnit.Framework;
using SpaceCleaner.Core.V2;
using SpaceCleaner.Core.V2.Sim;

namespace SpaceCleaner.Tests.Core.V2
{
    public sealed class V2ShopTests
    {
        [Test]
        public void Furnace_HasExactlyOneBranch_TheYield_WithFiveToTenLevels()
        {
            // V2.1 owner decision: no speed, capacity, queue or fuel-output upgrades exist anywhere in the catalog.
            var c = V2ShopCatalog.CreateDefault();
            var furnace = c.Items.Where(x => x.Category == V2ShopCategory.Furnace).ToList();
            Assert.That(furnace.Select(x => x.Id), Is.EqualTo(new[] { "furnace_yield" }));
            int levelsInclBase = furnace[0].MaxLevel + 1;
            Assert.That(levelsInclBase, Is.InRange(5, 10));
            foreach (var it in c.Items)
            {
                foreach (var level in it.Effects)
                {
                    foreach (var e in level)
                    {
                        Assert.That(e.Stat == V2Stat.FurnaceCreditBp ? it.Id : "-", Is.EqualTo(e.Stat == V2Stat.FurnaceCreditBp ? "furnace_yield" : "-"),
                            "only furnace_yield changes the furnace");
                    }
                }
            }

            Assert.That(System.Enum.GetNames(typeof(V2Stat)).Where(n => n.StartsWith("Furnace")), Is.EqualTo(new[] { "FurnaceCreditBp" }));
            Assert.That(c.Find("furnace_fuel"), Is.Null);
            Assert.That(c.Find("furnace_speed"), Is.Null);
            Assert.That(c.Find("furnace_capacity"), Is.Null);
        }

        [Test]
        public void Oxygen_HasThreeLevels_BuoysExist_AndMaxDroneRadiusCoversTheWholeField()
        {
            var c = V2ShopCatalog.CreateDefault();
            Assert.That(c.Find("oxygen").MaxLevel, Is.EqualTo(3));
            Assert.That(c.Find("buoy_count"), Is.Not.Null);
            double reach = V2FieldConfig.Default().MaxDistanceFromShipM;
            foreach (var id in new[] { "collector_radius", "dismantler_radius" })
            {
                var it = c.Find(id);
                double max = it.Effects[it.MaxLevel - 1][0].Value;
                Assert.That(max, Is.GreaterThanOrEqualTo(reach), id + " must reach every point of the field for any seed");
            }
        }

        [Test]
        public void World_HasExactly750Rares_480_195_67_8_AndTheTankIsReachableForAnySeed()
        {
            for (ulong seed = 1; seed <= 12; seed++)
            {
                var w = V2WorldConfig.Default(seed);
                Assert.That(w.RareCountsByType(), Is.EqualTo(new long[] { 480, 195, 67, 8 }));
                var specs = V2WorldGenerator.Generate(w);
                var s = V2WorldGenerator.Summarize(specs, w);
                Assert.That(s.RareCount[1] + s.RareCount[2] + s.RareCount[3] + s.RareCount[4], Is.EqualTo(750));
                Assert.That(s.TotalFuelMilli, Is.GreaterThanOrEqualTo(w.ResolveFuelTankCapacityMilli()), "burning everything always fills the tank");
                Assert.That(s.TotalRareBonusCents, Is.EqualTo((480L * 250 + 195L * 600 + 67L * 2000 + 8L * 15000) * 100));
            }

            Assert.That(V2WorldConfig.Default().ResolveFuelTankCapacityMilli(), Is.EqualTo(123_000_000L), "123 000 units");
            Assert.That(V2WorldConfig.Default().FuelLowerBoundMilli(), Is.EqualTo(123_840_000L), "guaranteed minimum 123 840 units");
        }

        [Test]
        public void EveryStatLevel_IsAnImprovement()
        {
            // no useless levels: each level changes at least one stat in the improving direction
            var c = V2ShopCatalog.CreateDefault();
            foreach (var it in c.Items)
            {
                var state = new V2ShopState();
                var wallet = new V2Wallet();
                wallet.TryAdd(long.MaxValue / 4);
                while (it.RequiresItem != null && state.LevelOf(it.RequiresItem) < it.RequiresLevel)
                {
                    Assert.That(c.TryPurchase(it.RequiresItem, state, wallet), Is.EqualTo(V2PurchaseResult.Ok));
                }

                for (int l = 0; l < it.MaxLevel; l++)
                {
                    var prev = c.BuildStats(state);
                    Assert.That(c.TryPurchase(it.Id, state, wallet), Is.EqualTo(V2PurchaseResult.Ok));
                    var next = c.BuildStats(state);
                    bool better = false;
                    foreach (var e in it.Effects[l])
                    {
                        double a = prev[e.Stat], b = next[e.Stat];
                        bool lowerIsBetter = e.Stat == V2Stat.HandGrabSec || e.Stat == V2Stat.CutterCooldownSec;
                        better |= lowerIsBetter ? b < a || (a == 0 && b > 0) : b > a;
                    }

                    Assert.That(better, Is.True, it.Id + " L" + (l + 1));
                }
            }
        }

        [Test]
        public void Catalog_PricesAreStrictlyIncreasing_AndEffectsMatchLevels()
        {
            var c = V2ShopCatalog.CreateDefault();
            foreach (var it in c.Items)
            {
                Assert.That(it.Effects.Count, Is.EqualTo(it.Prices.Length), it.Id);
                for (int i = 1; i < it.Prices.Length; i++)
                {
                    Assert.That(it.Prices[i], Is.GreaterThan(it.Prices[i - 1]), it.Id + " L" + (i + 1));
                }
            }
        }

        [Test]
        public void Purchase_IsAtomic_AndRefusesWithoutFundsOrPrerequisite()
        {
            var c = V2ShopCatalog.CreateDefault();
            var shop = new V2ShopState();
            var wallet = new V2Wallet();
            Assert.That(c.TryPurchase("carry", shop, wallet), Is.EqualTo(V2PurchaseResult.InsufficientFunds));
            Assert.That(shop.LevelOf("carry"), Is.EqualTo(0));
            Assert.That(c.TryPurchase("magnet_power", shop, wallet), Is.Not.EqualTo(V2PurchaseResult.Ok));
            wallet.TryAdd(10_000_00);
            long before = wallet.CreditsCents;
            Assert.That(c.TryPurchase("carry", shop, wallet), Is.EqualTo(V2PurchaseResult.Ok));
            Assert.That(shop.LevelOf("carry"), Is.EqualTo(1));
            Assert.That(wallet.CreditsCents, Is.EqualTo(before - c.Items.Single(x => x.Id == "carry").Prices[0] * 100));
        }

        [Test]
        public void Catalog_NoItemRequiresADebrisCategory()
        {
            // Plan rule: progression must not depend on collecting a specific debris category.
            var c = V2ShopCatalog.CreateDefault();
            foreach (var it in c.Items.Where(x => x.RequiresItem != null))
            {
                Assert.That(c.Items.Any(x => x.Id == it.RequiresItem), it.Id);
            }
        }

        [Test]
        public void Sim_IsDeterministic_AndFinishesInTargetBand()
        {
            var world = V2WorldConfig.Default(1UL);
            var summary = V2WorldGenerator.Summarize(V2WorldGenerator.Generate(world), world);
            var cfg = new V2SimConfig { RunSeed = 1 };
            var a = new V2EconomySim(world, summary, V2ShopCatalog.CreateDefault(), cfg).Run();
            var b = new V2EconomySim(world, summary, V2ShopCatalog.CreateDefault(), cfg).Run();
            Assert.That(a.Finished, Is.True);
            Assert.That(b.FinishMinutes, Is.EqualTo(a.FinishMinutes), "deterministic");

            // V2.1 targets for the "normal" player of the Economy Lab, as medians over nine worlds (one seed can be an outlier)
            var fin = new System.Collections.Generic.List<double>();
            var first = new System.Collections.Generic.List<double>();
            var drone = new System.Collections.Generic.List<double>();
            var auto = new System.Collections.Generic.List<double>();
            var lastBuy = new System.Collections.Generic.List<double>();
            for (ulong s = 1000; s < 1009; s++)
            {
                var w = V2WorldConfig.Default(s);
                var sum = V2WorldGenerator.Summarize(V2WorldGenerator.Generate(w), w);
                var r = new V2EconomySim(w, sum, V2ShopCatalog.CreateDefault(),
                    new V2SimConfig { RunSeed = s, Strategy = "greedy", PlayerSkill = 0.9, Theta = 0.8, PatienceSec = 120, ShopVisitSec = 20 }).Run();
                Assert.That(r.Finished, Is.True, "no economic dead end on seed " + s);
                fin.Add(r.FinishMinutes);
                first.Add(r.FirstPurchaseMin);
                drone.Add(r.FirstCollectorMin);
                auto.Add(r.AutomationShareLastHour);
                lastBuy.Add(r.LastPurchaseProgressPercent);
            }

            double Med(System.Collections.Generic.List<double> v) => v.OrderBy(x => x).ElementAt(v.Count / 2);
            Assert.That(Med(fin), Is.InRange(240.0, 360.0), "4–6 h");
            Assert.That(Med(first), Is.InRange(3.0, 5.0), "first purchase 3–5 min");
            Assert.That(Med(drone), Is.InRange(45.0, 60.0), "first drone 45–60 min");
            Assert.That(Med(auto), Is.InRange(0.80, 0.90), "late automation 80–90 %");
            Assert.That(Med(lastBuy), Is.GreaterThanOrEqualTo(90.0), "useful purchases last until ~90–95 % cleared");
        }
    }
}

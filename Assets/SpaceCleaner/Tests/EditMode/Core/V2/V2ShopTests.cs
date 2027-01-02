using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SpaceCleaner.Core.V2;
using SpaceCleaner.Core.V2.Sim;

namespace SpaceCleaner.Tests.Core.V2
{
    public sealed class V2ShopTests
    {
        [Test]
        public void Recycler_HasExactlyOneBranch_RaisingCreditsAndFuel_WithFiveToTenLevels()
        {
            // owner decision V2.4: one efficiency line raises credits AND fuel; no speed, capacity or queue upgrades exist anywhere
            var c = V2ShopCatalog.CreateDefault();
            var furnace = c.Items.Where(x => x.Category == V2ShopCategory.Furnace).ToList();
            Assert.That(furnace.Select(x => x.Id), Is.EqualTo(new[] { "furnace_yield" }));
            int levelsInclBase = furnace[0].MaxLevel + 1;
            Assert.That(levelsInclBase, Is.InRange(5, 10));
            Assert.That(furnace[0].Effects[furnace[0].MaxLevel - 1][0].Value, Is.EqualTo(60000), "x1 … x6");
            double credits = 10000, fuel = 10000;
            foreach (var level in furnace[0].Effects)
            {
                double c1 = level.First(e => e.Stat == V2Stat.FurnaceCreditBp).Value, f1 = level.First(e => e.Stat == V2Stat.FurnaceFuelBp).Value;
                Assert.That(c1, Is.GreaterThan(credits), "every level pays more");
                Assert.That(f1, Is.GreaterThan(fuel), "and makes more fuel");
                credits = c1;
                fuel = f1;
            }

            foreach (var it in c.Items.Where(x => x.Id != "furnace_yield"))
            {
                Assert.That(it.Effects.SelectMany(l => l).Any(e => e.Stat == V2Stat.FurnaceCreditBp || e.Stat == V2Stat.FurnaceFuelBp), Is.False, it.Id);
            }

            Assert.That(Enum.GetNames(typeof(V2Stat)).Where(n => n.StartsWith("Furnace")), Is.EquivalentTo(new[] { "FurnaceCreditBp", "FurnaceFuelBp" }));
            Assert.That(c.Find("furnace_fuel"), Is.Null);
            Assert.That(c.Find("furnace_speed"), Is.Null);
            Assert.That(c.Find("furnace_capacity"), Is.Null);
        }

        [Test]
        public void SixTools_OneDroneType_ContainersOnly_NothingRetiredInTheShop()
        {
            var c = V2ShopCatalog.CreateDefault();
            foreach (var id in new[] { "gravity", "net", "graviton", "phase", "relay" })
            {
                var it = c.Find(id);
                Assert.That(it, Is.Not.Null, id);
                Assert.That(it.Category, Is.EqualTo(V2ShopCategory.Tools));
            }

            // the Robo Hand is owned from the start: one object per click, small objects
            var start = V2StatBlock.Start();
            Assert.That(start.Size(V2Stat.HandMaxSize), Is.EqualTo(V2SizeClass.Small));
            Assert.That(start[V2Stat.GravityUnlocked] + start[V2Stat.NetUnlocked] + start[V2Stat.GravitonUnlocked] + start[V2Stat.PhaseUnlocked]
                        + start[V2Stat.RelayUnlocked], Is.EqualTo(0));

            int Max(string id, V2Stat s) => (int)c.Find(id).Effects[c.Find(id).MaxLevel - 1].First(e => e.Stat == s).Value;
            Assert.That(Max("collector_count", V2Stat.CollectorCount), Is.EqualTo(20));
            Assert.That(Max("container_count", V2Stat.ContainerCount), Is.EqualTo(6));
            Assert.That(c.Find("oxygen").MaxLevel, Is.EqualTo(3));

            foreach (var it in c.Items)
            {
                string all = (it.Id + " " + it.NameEn + " " + it.NameRu).ToLowerInvariant();
                foreach (var banned in new[] { "cutter", "резак", "harpoon", "гарпун", "winch", "лебёдк", "лебедк", "dismantl", "демонтаж", "magnet", "магнит", "grabber", "захват промыш",
                             "buoy", "буй", "буёв", "heavy", "тяжёл", "transporter", "транспортиров" })
                {
                    Assert.That(all, Does.Not.Contain(banned), it.Id);
                }
            }

            foreach (var n in Enum.GetNames(typeof(V2Stat)))
            {
                Assert.That(n, Does.Not.Contain("Cutter").And.Not.Contain("Dismantler").And.Not.Contain("Liter").And.Not.Contain("Magnet").And.Not.Contain("Grabber")
                    .And.Not.Contain("Buoy").And.Not.Contain("Heavy").And.Not.Contain("Transporter"), n);
            }
        }

        [Test]
        public void Capacities_AreInPieces_NoLitresInAnyName()
        {
            var c = V2ShopCatalog.CreateDefault();
            foreach (var it in c.Items)
            {
                string names = (it.NameEn + " " + it.NameRu).ToLowerInvariant();
                Assert.That(names, Does.Not.Contain("литр").And.Not.Contain("liter").And.Not.Contain("litre").And.Not.Match(@"\sл(\W|$)").And.Not.Contain("объём"),
                    it.Id);
            }

            var s = V2StatBlock.Start();
            foreach (var stat in new[] { V2Stat.BackpackCap, V2Stat.GravityMaxPulled, V2Stat.GravitonCapacity, V2Stat.NetMaxPieces, V2Stat.PhaseMaxPieces,
                         V2Stat.RelayMaxPieces, V2Stat.ContainerCapacity,
                         V2Stat.CollectorCapacity })
            {
                Assert.That(s[stat], Is.EqualTo(Math.Floor(s[stat])), stat + " is a whole number of pieces");
            }
        }

        [Test]
        public void MaxDroneRadius_CoversTheWholeField_ForEveryType()
        {
            var c = V2ShopCatalog.CreateDefault();
            double reach = V2FieldConfig.Default().MaxDistanceFromShipM;
            foreach (var id in new[] { "collector_radius" })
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
                Assert.That(s.SizeCount, Is.EqualTo(new[] { 62040, 36060, 1900, 0 }), "size classes follow the categories, no huge objects");
                Assert.That(s.MetalCount, Is.InRange(60000, 72000), "about two thirds of the field is metal");
            }

            Assert.That(V2WorldConfig.Default().ResolveFuelTankCapacityMilli(), Is.EqualTo(123_000_000L), "123 000 units");
            Assert.That(V2WorldConfig.Default().FuelLowerBoundMilli(), Is.EqualTo(123_823_800L), "guaranteed minimum 123 823.8 units");
        }

        private static bool LowerIsBetter(V2Stat s) => s == V2Stat.HandCooldownSec || s == V2Stat.NetCooldownSec || s == V2Stat.PhaseCooldownSec || s == V2Stat.RelayCooldownSec;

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
                        better |= LowerIsBetter(e.Stat) ? b < a : b > a;
                    }

                    Assert.That(better, Is.True, it.Id + " L" + (l + 1));
                }
            }
        }

        [Test]
        public void Catalog_PricesAreStrictlyIncreasing_AndEffectsMatchLevels_ForEveryVariant()
        {
            foreach (var v in V2CatalogModel.Variants())
            {
                var c = V2ShopCatalog.Create(v);
                foreach (var it in c.Items)
                {
                    Assert.That(it.Effects.Count, Is.EqualTo(it.Prices.Length), it.Id);
                    Assert.That(it.MaxLevel, Is.InRange(1, 12), it.Id);
                    for (int i = 1; i < it.Prices.Length; i++)
                    {
                        Assert.That(it.Prices[i], Is.GreaterThan(it.Prices[i - 1]), v.Name + " " + it.Id + " L" + (i + 1));
                    }
                }
            }
        }

        [Test]
        public void Purchase_IsAtomic_AndRefusesWithoutFundsOrPrerequisite()
        {
            var c = V2ShopCatalog.CreateDefault();
            var shop = new V2ShopState();
            var wallet = new V2Wallet();
            Assert.That(c.TryPurchase("backpack", shop, wallet), Is.EqualTo(V2PurchaseResult.InsufficientFunds));
            Assert.That(shop.LevelOf("backpack"), Is.EqualTo(0));
            Assert.That(c.TryPurchase("net_power", shop, wallet), Is.Not.EqualTo(V2PurchaseResult.Ok));
            wallet.TryAdd(10_000_00);
            Assert.That(c.TryPurchase("net_power", shop, wallet), Is.EqualTo(V2PurchaseResult.PrerequisiteMissing));
            long before = wallet.CreditsCents;
            Assert.That(c.TryPurchase("backpack", shop, wallet), Is.EqualTo(V2PurchaseResult.Ok));
            Assert.That(shop.LevelOf("backpack"), Is.EqualTo(1));
            Assert.That(wallet.CreditsCents, Is.EqualTo(before - c.Find("backpack").Prices[0] * 100));
            Assert.That(c.BuildStats(shop)[V2Stat.BackpackCap], Is.EqualTo(15));
        }

        [Test]
        public void Catalog_NoItemRequiresADebrisCategory()
        {
            // progression must not depend on collecting a specific debris category
            var c = V2ShopCatalog.CreateDefault();
            foreach (var it in c.Items.Where(x => x.RequiresItem != null))
            {
                Assert.That(c.Items.Any(x => x.Id == it.RequiresItem), it.Id);
            }
        }

        // ---------------- single source: the exported tables must match the Core data ----------------

        private static string FindRepoFile(string relative)
        {
            foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            {
                string d = start;
                while (d != null)
                {
                    string p = Path.Combine(d, relative);
                    if (File.Exists(p))
                    {
                        return p;
                    }

                    d = Path.GetDirectoryName(d);
                }
            }

            return null;
        }

        [Test]
        public void EarlyCurve_MakesTheFirstPurchasesCheap_AndLeavesTheOrderAndLaterPricesAlone()
        {
            var with = V2CatalogModel.V24();
            var flat = with.Clone();
            flat.EarlyBelow = 0;
            var a = V2ShopCatalog.Create(with);
            var b = V2ShopCatalog.Create(flat);
            Assert.That(a.Find("backpack").Prices[0], Is.InRange(200, 400), "two or three full starting backpacks");
            Assert.That(a.Find("gravity").Prices[0], Is.LessThan(b.Find("gravity").Prices[0] * 0.6));
            foreach (var it in a.Items)
            {
                var before = b.Find(it.Id);
                for (int l = 0; l < it.MaxLevel; l++)
                {
                    Assert.That(it.Prices[l], Is.LessThanOrEqualTo(before.Prices[l]), it.Id);
                    if (before.Prices[l] >= with.EarlyBelow)
                    {
                        Assert.That(it.Prices[l], Is.EqualTo(before.Prices[l]), it.Id + " L" + (l + 1));
                    }
                }
            }
        }

        [Test]
        public void ExportedCatalogTable_MatchesTheCoreCatalog_ForEveryVariantPriceAndEffect()
        {
            // docs/economy/v24_catalog.csv feeds the XLSX model; it is generated from V2CatalogData by the EconomySim "export" mode.
            string path = FindRepoFile(Path.Combine("docs", "economy", "v24_catalog.csv"));
            Assert.That(path, Is.Not.Null, "docs/economy/v24_catalog.csv is missing: run `dotnet run --project Tools/DotNet/EconomySim -- export`");
            var rows = File.ReadAllLines(path).Skip(1).Where(l => l.Length > 0).Select(SplitCsv).ToList();
            var expected = new List<string>();
            foreach (var v in V2CatalogModel.Variants())
            {
                foreach (var it in V2ShopCatalog.Create(v).Items)
                {
                    for (int l = 0; l < it.MaxLevel; l++)
                    {
                        string fx = string.Join(";", it.Effects[l].Select(e => e.Stat + "=" + e.Value.ToString("0.###", CultureInfo.InvariantCulture)));
                        expected.Add(string.Join("|", V2CatalogData.Version, v.Name, it.Id, l + 1, it.Prices[l], fx));
                    }
                }
            }

            var actual = rows.Select(r => string.Join("|", r[0], r[1], r[2], r[7], r[8], r[10])).ToList();
            Assert.That(actual, Is.EqualTo(expected), "the exported table is stale: re-run the export after changing V2CatalogData / V2CatalogModel");
        }

        private static string[] SplitCsv(string line)
        {
            var cells = new List<string>();
            var cur = new System.Text.StringBuilder();
            bool quoted = false;
            for (int i = 0; i < line.Length; i++)
            {
                char ch = line[i];
                if (quoted)
                {
                    if (ch == '"' && i + 1 < line.Length && line[i + 1] == '"')
                    {
                        cur.Append('"');
                        i++;
                    }
                    else if (ch == '"')
                    {
                        quoted = false;
                    }
                    else
                    {
                        cur.Append(ch);
                    }
                }
                else if (ch == '"')
                {
                    quoted = true;
                }
                else if (ch == ',')
                {
                    cells.Add(cur.ToString());
                    cur.Clear();
                }
                else
                {
                    cur.Append(ch);
                }
            }

            cells.Add(cur.ToString());
            return cells.ToArray();
        }

        // ---------------- economy targets (model, not a playtest) ----------------

        [Test]
        public void Sim_IsDeterministic_HasNoDeadEnd_AndTheNormalPlayerMeetsTheTargets()
        {
            var cat = V2ShopCatalog.CreateDefault();
            var a = V2EconomySim.Run(cat, V2SimStrategy.Normal, 1000);
            var b = V2EconomySim.Run(V2ShopCatalog.CreateDefault(), V2SimStrategy.Normal, 1000);
            Assert.That(a.Finished, Is.True, a.DeadEndReason);
            Assert.That(b.FinishMinutes, Is.EqualTo(a.FinishMinutes), "deterministic");
            Assert.That(b.CreditsEarned, Is.EqualTo(a.CreditsEarned), "deterministic");

            var fin = new List<double>();
            var first = new List<double>();
            var drone = new List<double>();
            var auto = new List<double>();
            var lastBuy = new List<double>();
            for (ulong s = 1001; s < 1006; s++)
            {
                var r = V2EconomySim.Run(V2ShopCatalog.CreateDefault(), V2SimStrategy.Normal, s);
                Assert.That(r.Finished, Is.True, "no economic dead end on seed " + s + ": " + r.DeadEndReason);
                Assert.That(r.ManualOriginals + r.AutomatedOriginals, Is.EqualTo(100000), "every original attributed exactly once");
                fin.Add(r.FinishMinutes);
                first.Add(r.FirstPurchaseMinutes);
                drone.Add(r.CollectorMinutes);
                auto.Add(r.LateAutomationShare);
                lastBuy.Add(r.LastPurchaseClearedPercent);
            }

            double Med(List<double> v) => v.OrderBy(x => x).ElementAt(v.Count / 2);
            Assert.That(Med(fin), Is.InRange(240.0, 360.0), "4–6 h");
            Assert.That(Med(first), Is.InRange(0.5, 2.5), "first purchase within a few trips (owner, 30.12.2026; it was 3–5 min)");
            Assert.That(Med(drone), Is.InRange(45.0, 60.0), "first drone 45–60 min");
            Assert.That(Med(auto), Is.InRange(0.80, 0.90), "late automation 80–90 %");
            Assert.That(Med(lastBuy), Is.GreaterThanOrEqualTo(90.0), "useful purchases last until ~90–95 % cleared");
        }
    }
}

using System.Linq;
using NUnit.Framework;
using SpaceCleaner.Core.V2;
using SpaceCleaner.Core.V2.Sim;

namespace SpaceCleaner.Tests.Core.V2
{
    public sealed class V2ShopTests
    {
        [Test]
        public void Catalog_HasAllFourFurnaceBranches_AndFiveToTenLevels()
        {
            var c = V2ShopCatalog.CreateDefault();
            foreach (var id in new[] { "furnace_yield", "furnace_fuel", "furnace_speed", "furnace_capacity" })
            {
                var it = c.Items.Single(x => x.Id == id);
                Assert.That(it.MaxLevel, Is.InRange(5, 10), id);
                Assert.That(it.Category, Is.EqualTo(V2ShopCategory.Furnace));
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
            var world = V2WorldConfig.Default(1UL, 500);
            var summary = V2WorldGenerator.Summarize(V2WorldGenerator.Generate(world), world);
            var cfg = new V2SimConfig { RunSeed = 1 };
            var a = new V2EconomySim(world, summary, V2ShopCatalog.CreateDefault(), cfg).Run();
            var b = new V2EconomySim(world, summary, V2ShopCatalog.CreateDefault(), cfg).Run();
            Assert.That(a.Finished, Is.True);
            Assert.That(b.FinishMinutes, Is.EqualTo(a.FinishMinutes));
            Assert.That(a.FinishMinutes, Is.InRange(240.0, 360.0));
            Assert.That(a.FirstPurchaseMin, Is.InRange(3.0, 5.0));
            Assert.That(a.FirstCollectorMin, Is.InRange(40.0, 62.0));
            Assert.That(a.AutomationShareLastHour, Is.InRange(0.80, 0.92));
        }
    }
}

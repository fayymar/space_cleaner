using System;
using System.Linq;
using NUnit.Framework;
using SpaceCleaner.Core.V2;

namespace SpaceCleaner.Tests.Core.V2
{
    /// <summary>The shared "can this tool take it" rule behind the hover prompt, the scanner highlight and the tools, and the V2.4 tool order.</summary>
    public sealed class V2ToolRulesTests
    {
        private static readonly V2ToolReach Hands = new V2ToolReach(V2SizeClass.Small);
        private static readonly V2ToolReach Net = new V2ToolReach(V2SizeClass.Medium);
        private static readonly V2ToolReach Graviton = new V2ToolReach(V2SizeClass.Large);

        [Test]
        public void Tools_AreInTheApprovedOrder_AndGetMoreExpensiveInThatOrder()
        {
            Assert.That(Enum.GetNames(typeof(V2Tool)), Is.EqualTo(new[] { "Hands", "Gravity", "Net", "Graviton", "Phase", "Relay" }));
            Assert.That(Enum.GetValues(typeof(V2Tool)).Length, Is.EqualTo(V2ToolRules.ToolCount));
            foreach (var v in V2CatalogModel.Variants())
            {
                var c = V2ShopCatalog.Create(v);
                var prices = new[] { "gravity", "net", "graviton", "phase", "relay" }.Select(id => c.Find(id).Prices[0]).ToArray();
                Assert.That(prices, Is.Ordered.Ascending, v.Name);
                Assert.That(prices.Distinct().Count(), Is.EqualTo(prices.Length), v.Name);
            }
        }

        [Test]
        public void PowerLimits_AreRespected_ByEveryTool()
        {
            Assert.That(V2ToolRules.Refusal(Hands, V2SizeClass.Medium), Is.EqualTo(V2TakeRefusal.TooBig));
            Assert.That(V2ToolRules.Refusal(Net, V2SizeClass.Large), Is.EqualTo(V2TakeRefusal.TooBig));
            Assert.That(V2ToolRules.Fits(Net, V2SizeClass.Small), Is.True, "a stronger tool still takes the small ones");
            Assert.That(V2ToolRules.Fits(Graviton, V2SizeClass.Large), Is.True);
        }

        [Test]
        public void EveryTool_IsLockedAtTheStart_AndUnlockedByItsOwnPurchase()
        {
            var ids = new[] { null, "gravity", "net", "graviton", "phase", "relay" };
            for (int t = 0; t < V2ToolRules.ToolCount; t++)
            {
                var g = new V2Game(V2WorldConfig.Default(3UL, 50));
                g.Wallet.TryAdd(1_000_000_000_00L);
                Assert.That(V2ToolRules.Owned((V2Tool)t, g.Stats), Is.EqualTo(t == 0), ((V2Tool)t).ToString());
                if (t > 0)
                {
                    Assert.That(g.TryBuy(ids[t]), Is.EqualTo(V2PurchaseResult.Ok));
                    Assert.That(V2ToolRules.Owned((V2Tool)t, g.Stats), Is.True);
                    Assert.That(Enumerable.Range(1, V2ToolRules.ToolCount - 1).Count(o => V2ToolRules.Owned((V2Tool)o, g.Stats)), Is.EqualTo(1), "no other tool");
                }
            }
        }

        [Test]
        public void OnlyFreeObjects_AreTakeable_NotReservedHeldOrBurned()
        {
            var g = new V2Game(V2WorldConfig.Default(3UL, 50));
            int small = Enumerable.Range(0, g.Ledger.OriginalCount).First(id => g.Ledger.SizeOf(id) == V2SizeClass.Small);
            Assert.That(V2ToolRules.CanTake(Hands, g.Ledger, small), Is.True);
            Assert.That(g.Ledger.TryReserve(small, 7), Is.True); // a drone's target
            Assert.That(V2ToolRules.CanTake(Hands, g.Ledger, small), Is.False, "reserved by a drone: never highlighted, never taken");
            Assert.That(g.Ledger.TryRelease(small, 7), Is.True);
            Assert.That(g.Ledger.TryPickUp(small, 1), Is.True);
            Assert.That(V2ToolRules.CanTake(Hands, g.Ledger, small), Is.False, "already held");
            g.DeliverAll(new System.Collections.Generic.List<int> { small }, 1);
            Assert.That(V2ToolRules.CanTake(Hands, g.Ledger, small), Is.False, "burned");
        }
    }
}

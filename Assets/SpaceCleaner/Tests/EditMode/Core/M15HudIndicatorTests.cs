using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>
    /// M15.1: the HUD's "upgrades available" indicator counts exactly what the shop would sell now, using the same
    /// rules as <see cref="GameSession.TryPurchaseUpgrade"/>, and counting never buys anything.
    /// </summary>
    public sealed class M15HudIndicatorTests
    {
        [Test]
        public void PurchasableCount_FollowsCreditsAndPrerequisites_WithoutSpending()
        {
            var s = GameSession.CreateNew(TestBalances.Tiny());
            Assert.That(s.CountPurchasableUpgrades(), Is.EqualTo(0), "no credits: nothing to buy");

            s.TryCollect(0); s.TryCollect(1); s.TryCollect(2);
            s.RecycleCarried(); // 6 credits: "cap" is affordable, "cap2" needs "cap" first
            long credits = s.Wallet.Credits;
            Assert.That(s.CountPurchasableUpgrades(), Is.EqualTo(1));
            Assert.That(s.Wallet.Credits, Is.EqualTo(credits), "counting must not charge");
            Assert.That(s.Upgrades.Owned, Is.Empty, "counting must not buy");

            Assert.That(s.TryPurchaseUpgrade("cap"), Is.EqualTo(PurchaseOutcome.Purchased));
            Assert.That(s.CountPurchasableUpgrades(), Is.EqualTo(0), "bought, and nothing else affordable");
        }

        [Test]
        public void PurchasableCount_AgreesWithTryPurchase_ForEveryUpgradeOfTheRealBalance()
        {
            var balance = GameBalance.CreatePrototypeDefaults();
            var s = GameSession.CreateNew(balance);
            s.Wallet.TryAdd(ResourceKind.Credits, 50_000);
            int counted = s.CountPurchasableUpgrades();

            int sellable = 0;
            foreach (var u in balance.Upgrades)
            {
                var probe = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
                probe.Wallet.TryAdd(ResourceKind.Credits, 50_000);
                if (probe.TryPurchaseUpgrade(u.Id) == PurchaseOutcome.Purchased)
                {
                    sellable++;
                }
            }

            Assert.That(counted, Is.EqualTo(sellable));
            Assert.That(counted, Is.GreaterThan(0), "a fresh run with credits has something to buy");
        }
    }
}

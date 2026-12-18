using System.Collections.Generic;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>Owner requirement 3: the catalogue says "max level" for the top owned level of a branch, "owned" for lower ones.</summary>
    public class Owner16PdaTests
    {
        [Test]
        public void TopOwnedLevel_IsMaxLevel_LowerOnesStayOwned()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            s.Wallet.TryAdd(ResourceKind.Credits, 50_000_000);
            var branch = new List<UpgradeDefinition>();
            foreach (var u in s.Balance.Upgrades)
            {
                if (u.Effect == UpgradeEffectKind.InventoryCapacity)
                {
                    branch.Add(u);
                }
            }

            Assume.That(branch.Count, Is.GreaterThan(1), "the prototype has a multi-level cargo branch");
            s.DebugCompleteAllResearch();
            foreach (var u in branch)
            {
                s.TryPurchaseUpgrade(u.Id);
            }

            var cat = new List<PdaCatalogEntry>();
            s.BuildPdaCatalog(cat);
            var top = cat.Find(e => e.Id == branch[branch.Count - 1].Id);
            var first = cat.Find(e => e.Id == branch[0].Id);
            Assert.That(top.Status, Is.EqualTo(PdaItemStatus.MaxLevel));
            Assert.That(first.Status, Is.EqualTo(PdaItemStatus.Owned));
        }

        [Test]
        public void NothingOwned_IsNeverMaxLevel()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            var cat = new List<PdaCatalogEntry>();
            s.BuildPdaCatalog(cat);
            Assert.That(cat.Exists(e => e.Status == PdaItemStatus.MaxLevel), Is.False);
        }
    }
}

using System.Collections.Generic;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>Rules of the core loop: collect → carry → recycle → buy, plus death.</summary>
    public class GameSessionTests
    {
        private static void AssertInvariants(GameSession s)
        {
            Assert.That(s.CheckInvariants(out string problem), Is.True, problem);
            Assert.That(s.Ledger.WorldUnits + s.Ledger.CarriedUnits + s.Ledger.RecycledUnits + s.Ledger.AttachedUnits, Is.EqualTo(s.Ledger.TotalUnits));
        }

        [Test]
        public void NewSession_HasPrototypeNumbers()
        {
            var s = GameSession.CreateNew(TestBalances.Prototype());
            Assert.That(s.SmallDebrisCount, Is.EqualTo(300));
            Assert.That(s.Wrecks.Count, Is.EqualTo(10));
            Assert.That(s.Ledger.Count, Is.EqualTo(300 + 50), "4 satellites × 5 parts + 3 tanks × 4 + 3 stages × 6.");
            Assert.That(s.Ledger.TotalUnits, Is.EqualTo(s.Balance.ComputeFieldUnits()));
            Assert.That(s.Ledger.TotalUnits, Is.EqualTo(405 + 327), "Small debris 405 + wrecks 327 (docs/BALANCE.md).");
            Assert.That(s.Ledger.WorldUnits, Is.EqualTo(405), "Only the small debris floats free at the start.");
            Assert.That(s.Ledger.AttachedUnits, Is.EqualTo(327), "Wreck parts are attached until cut.");
            Assert.That(s.SelectedTool, Is.EqualTo(ToolKind.Hands));
            Assert.That(s.Inventory.CapacityUnits, Is.EqualTo(10));
            Assert.That(s.Oxygen.Current, Is.EqualTo(120.0));
            Assert.That(s.Wallet.Credits, Is.EqualTo(0));
            Assert.That(s.Wallet.Fuel, Is.EqualTo(0));
            Assert.That(s.CleanedFraction, Is.EqualTo(0.0));
            AssertInvariants(s);
        }

        [Test]
        public void Collect_MovesDebrisFromWorldToInventory()
        {
            var s = GameSession.CreateNew(TestBalances.Tiny());
            Assert.That(s.TryCollect(4), Is.EqualTo(CollectOutcome.Collected));
            Assert.That(s.Ledger.GetLocation(4), Is.EqualTo(DebrisLocation.Carried));
            Assert.That(s.Inventory.Contains(4), Is.True);
            Assert.That(s.Ledger.WorldUnits, Is.EqualTo(11));
            Assert.That(s.Ledger.CarriedUnits, Is.EqualTo(1));
            AssertInvariants(s);
        }

        [Test]
        public void SameDebris_CannotBeCollectedTwice()
        {
            var s = GameSession.CreateNew(TestBalances.Tiny());
            Assert.That(s.TryCollect(2), Is.EqualTo(CollectOutcome.Collected));
            Assert.That(s.TryCollect(2), Is.EqualTo(CollectOutcome.NotInWorld));
            Assert.That(s.Inventory.Count, Is.EqualTo(1));
            AssertInvariants(s);
        }

        [Test]
        public void RecycledDebris_CannotBeCollectedAgain()
        {
            var s = GameSession.CreateNew(TestBalances.Tiny());
            s.TryCollect(1);
            s.RecycleCarried();
            Assert.That(s.TryCollect(1), Is.EqualTo(CollectOutcome.NotInWorld));
            AssertInvariants(s);
        }

        [TestCase(-1)]
        [TestCase(12)]
        [TestCase(int.MaxValue)]
        [TestCase(int.MinValue)]
        public void UnknownIds_AreRejected(int id)
        {
            var s = GameSession.CreateNew(TestBalances.Tiny());
            Assert.That(s.TryCollect(id), Is.EqualTo(CollectOutcome.UnknownDebris));
            AssertInvariants(s);
        }

        [Test]
        public void Inventory_StopsAtCapacity()
        {
            var s = GameSession.CreateNew(TestBalances.Tiny());
            Assert.That(s.TryCollect(0), Is.EqualTo(CollectOutcome.Collected));
            Assert.That(s.TryCollect(1), Is.EqualTo(CollectOutcome.Collected));
            Assert.That(s.TryCollect(2), Is.EqualTo(CollectOutcome.Collected));
            Assert.That(s.TryCollect(3), Is.EqualTo(CollectOutcome.InventoryFull));
            Assert.That(s.Ledger.GetLocation(3), Is.EqualTo(DebrisLocation.World));
            Assert.That(s.Inventory.UsedUnits, Is.EqualTo(3));
            AssertInvariants(s);
        }

        [Test]
        public void Rewards_ArePaidOnlyOnRecycle_AndOnlyOnce()
        {
            var s = GameSession.CreateNew(TestBalances.Tiny());
            s.TryCollect(0);
            s.TryCollect(1);
            Assert.That(s.Wallet.Credits, Is.EqualTo(0), "Collecting alone must not pay.");

            var result = s.RecycleCarried();
            Assert.That(result.Success, Is.True);
            Assert.That(result.Pieces, Is.EqualTo(2));
            Assert.That(result.Units, Is.EqualTo(2));
            Assert.That(result.Credits, Is.EqualTo(4));
            Assert.That(result.Fuel, Is.EqualTo(2));
            Assert.That(s.Wallet.Credits, Is.EqualTo(4));
            Assert.That(s.Wallet.Fuel, Is.EqualTo(2));

            var again = s.RecycleCarried();
            Assert.That(again.Success, Is.False, "Recycling an empty inventory must not pay again.");
            Assert.That(s.Wallet.Credits, Is.EqualTo(4));
            Assert.That(s.Wallet.Fuel, Is.EqualTo(2));
            AssertInvariants(s);
        }

        [Test]
        public void Recycle_IsAtomic_ForInventoryLedgerAndWallet()
        {
            var s = GameSession.CreateNew(TestBalances.Tiny());
            s.TryCollect(5);
            s.TryCollect(6);
            s.RecycleCarried();
            Assert.That(s.Inventory.IsEmpty, Is.True);
            Assert.That(s.Ledger.CarriedUnits, Is.EqualTo(0));
            Assert.That(s.Ledger.RecycledUnits, Is.EqualTo(2));
            Assert.That(s.Ledger.GetLocation(5), Is.EqualTo(DebrisLocation.Recycled));
            Assert.That(s.CleanedFraction, Is.EqualTo(2.0 / 12.0).Within(1e-12));
            AssertInvariants(s);
        }

        [Test]
        public void Death_ReturnsCarriedToWorld_KeepsMoneyAndUpgrades()
        {
            var s = GameSession.CreateNew(TestBalances.Tiny());
            s.TryCollect(0);
            s.TryCollect(1);
            s.TryCollect(2);
            s.RecycleCarried(); // 6 credits
            Assert.That(s.TryPurchaseUpgrade("cap"), Is.EqualTo(PurchaseOutcome.Purchased));
            s.TryCollect(3);
            s.TryCollect(4);

            IReadOnlyList<int> returnedFromEvent = null;
            s.PlayerDied += ids => returnedFromEvent = ids;
            var returned = s.Die();

            Assert.That(returned, Is.EquivalentTo(new[] { 3, 4 }));
            Assert.That(returnedFromEvent, Is.EquivalentTo(new[] { 3, 4 }));
            Assert.That(s.Ledger.GetLocation(3), Is.EqualTo(DebrisLocation.World));
            Assert.That(s.Ledger.GetLocation(4), Is.EqualTo(DebrisLocation.World));
            Assert.That(s.Ledger.GetLocation(0), Is.EqualTo(DebrisLocation.Recycled), "Recycled debris stays recycled.");
            Assert.That(s.Inventory.IsEmpty, Is.True);
            Assert.That(s.Upgrades.IsOwned("cap"), Is.True);
            Assert.That(s.Inventory.CapacityUnits, Is.EqualTo(6));
            Assert.That(s.Wallet.Credits, Is.EqualTo(0));
            Assert.That(s.Wallet.Fuel, Is.EqualTo(3));
            Assert.That(s.Oxygen.Current, Is.EqualTo(s.Oxygen.Capacity));
            Assert.That(s.Deaths, Is.EqualTo(1));

            // Returned debris can be collected again.
            Assert.That(s.TryCollect(3), Is.EqualTo(CollectOutcome.Collected));
            AssertInvariants(s);
        }

        [Test]
        public void OxygenRunningOut_KillsPlayer()
        {
            var s = GameSession.CreateNew(TestBalances.Tiny()); // 10 s of oxygen
            s.TryCollect(7);
            bool died = false;
            for (int i = 0; i < 9; i++)
            {
                died |= s.Tick(1.0, insideCapsule: false);
            }

            Assert.That(died, Is.False);
            Assert.That(s.Oxygen.Current, Is.EqualTo(1.0).Within(1e-9));
            Assert.That(s.Tick(1.5, insideCapsule: false), Is.True);
            Assert.That(s.Deaths, Is.EqualTo(1));
            Assert.That(s.Ledger.GetLocation(7), Is.EqualTo(DebrisLocation.World));
            Assert.That(s.Oxygen.Current, Is.EqualTo(10.0));
            AssertInvariants(s);
        }

        [Test]
        public void Capsule_RefillsOxygen_UpToMax()
        {
            var s = GameSession.CreateNew(TestBalances.Tiny());
            s.Tick(8, insideCapsule: false);
            Assert.That(s.Oxygen.Current, Is.EqualTo(2.0).Within(1e-9));
            s.Tick(1, insideCapsule: true);
            Assert.That(s.Oxygen.Current, Is.EqualTo(7.0).Within(1e-9));
            s.Tick(100, insideCapsule: true);
            Assert.That(s.Oxygen.Current, Is.EqualTo(10.0));
        }

        [Test]
        public void OxygenStatus_RaisesWarningThenCritical()
        {
            var s = GameSession.CreateNew(TestBalances.Tiny()); // warning 30 %, critical 10 %
            var statuses = new List<OxygenStatus>();
            s.OxygenStatusChanged += statuses.Add;
            s.Tick(7.5, false); // 25 %
            s.Tick(1.6, false); // 9 %
            s.Tick(5, true);    // refilled
            Assert.That(statuses, Is.EqualTo(new[] { OxygenStatus.Warning, OxygenStatus.Critical, OxygenStatus.Normal }));
        }

        [Test]
        public void Purchase_ChecksFundsAndPrerequisites()
        {
            var s = GameSession.CreateNew(TestBalances.Tiny());
            Assert.That(s.TryPurchaseUpgrade("cap"), Is.EqualTo(PurchaseOutcome.NotEnoughCredits));
            Assert.That(s.TryPurchaseUpgrade("cap2"), Is.EqualTo(PurchaseOutcome.MissingPrerequisite));
            Assert.That(s.TryPurchaseUpgrade("nope"), Is.EqualTo(PurchaseOutcome.UnknownUpgrade));
            Assert.That(s.Upgrades.Owned, Is.Empty);
            Assert.That(s.Inventory.CapacityUnits, Is.EqualTo(3));

            s.TryCollect(0); s.TryCollect(1); s.TryCollect(2);
            s.RecycleCarried(); // 6 credits
            Assert.That(s.TryPurchaseUpgrade("cap"), Is.EqualTo(PurchaseOutcome.Purchased));
            Assert.That(s.Wallet.Credits, Is.EqualTo(0));
            Assert.That(s.Inventory.CapacityUnits, Is.EqualTo(6));
            Assert.That(s.TryPurchaseUpgrade("cap"), Is.EqualTo(PurchaseOutcome.AlreadyOwned));
            Assert.That(s.Wallet.Credits, Is.EqualTo(0), "A refused purchase must not charge.");
            AssertInvariants(s);
        }

        [Test]
        public void PrototypeLoop_FirstUpgradeIsReachable()
        {
            // BALANCE.md: capacity 10, 1 credit per unit, first cargo upgrade to 20 for 20 credits.
            var s = GameSession.CreateNew(TestBalances.Prototype());
            int nextId = 0;
            while (s.Wallet.Credits < 20)
            {
                while (s.TryCollect(nextId) == CollectOutcome.Collected)
                {
                    nextId++;
                }

                Assert.That(s.TryCollect(nextId), Is.EqualTo(CollectOutcome.InventoryFull));
                Assert.That(s.RecycleCarried().Success, Is.True);
            }

            Assert.That(nextId, Is.LessThan(40), "The first upgrade takes a few trips, not the whole field.");
            Assert.That(s.TryPurchaseUpgrade("capacity_1"), Is.EqualTo(PurchaseOutcome.Purchased));
            Assert.That(s.Inventory.CapacityUnits, Is.EqualTo(20));
            AssertInvariants(s);
        }

        [Test]
        public void PrototypeField_PaysForTheWholeShop_SmallDebrisFirstThenWrecks()
        {
            var s = GameSession.CreateNew(TestBalances.Prototype());
            long totalCost = 0;
            foreach (var u in s.Balance.Upgrades)
            {
                totalCost += u.CostCredits;
            }

            Assert.That(totalCost, Is.EqualTo(640), "Suit 320 + magnet 110 + cutter 210 (docs/BALANCE.md).");
            Assert.That(totalCost, Is.LessThan(s.Ledger.TotalUnits * s.Balance.CreditsPerUnit), "No dead end: the field pays for everything.");
            Assert.That(totalCost, Is.GreaterThan(s.Ledger.TotalUnits / 2), "The shop should take a good part of the field.");

            // Phase 1: only small debris floats free. Buy whatever is affordable after every trip.
            TestPlay.CollectEverythingFloating(s, () => BuyEverythingAffordable(s));
            BuyEverythingAffordable(s);
            Assert.That(s.Ledger.WorldUnits, Is.EqualTo(0));
            Assert.That(s.CutterTier, Is.GreaterThanOrEqualTo(1), "The small debris alone pays for the cutter.");

            // Phase 2: cut the wrecks apart and collect their parts.
            for (int w = 0; w < s.Wrecks.Count; w++)
            {
                TestPlay.CutWholeWreck(s, w);
            }

            TestPlay.CollectEverythingFloating(s, () => BuyEverythingAffordable(s));
            BuyEverythingAffordable(s);

            foreach (var branch in AllBranches)
            {
                var offer = s.GetShopOffer(branch);
                Assert.That(offer.IsComplete, Is.True, branch + " not complete");
                Assert.That(offer.OwnedLevels, Is.EqualTo(3));
            }

            Assert.That(s.Inventory.CapacityUnits, Is.EqualTo(45));
            Assert.That(s.Oxygen.Capacity, Is.EqualTo(320.0));
            Assert.That(s.JetpackSpeedMultiplier, Is.EqualTo(1.8).Within(1e-9));
            Assert.That(s.MagnetTier, Is.EqualTo(3));
            Assert.That(s.CutterTier, Is.EqualTo(3));
            Assert.That(s.CleanedFraction, Is.EqualTo(1.0));
            Assert.That(s.Wallet.Credits, Is.EqualTo(s.Ledger.TotalUnits - totalCost), "92 credits left over.");
            AssertInvariants(s);
        }

        private static readonly UpgradeEffectKind[] AllBranches =
        {
            UpgradeEffectKind.InventoryCapacity, UpgradeEffectKind.OxygenCapacity, UpgradeEffectKind.JetpackSpeedPercent,
            UpgradeEffectKind.MagnetTier, UpgradeEffectKind.CutterTier,
        };

        private static void BuyEverythingAffordable(GameSession s)
        {
            bool bought = true;
            while (bought)
            {
                bought = false;
                foreach (var branch in AllBranches)
                {
                    bought |= s.TryPurchaseBranch(branch) == PurchaseOutcome.Purchased;
                }
            }
        }

        [Test]
        public void ClearingWholeField_GivesFullCleanAndFiniteFuel()
        {
            var s = GameSession.CreateNew(TestBalances.Prototype());
            s.Wallet.TryAdd(ResourceKind.Credits, 45);
            Assert.That(s.TryPurchaseUpgrade("cutter_1"), Is.EqualTo(PurchaseOutcome.Purchased));
            for (int w = 0; w < s.Wrecks.Count; w++)
            {
                TestPlay.CutWholeWreck(s, w);
            }

            TestPlay.CollectEverythingFloating(s);
            Assert.That(s.CleanedFraction, Is.EqualTo(1.0));
            Assert.That(s.Ledger.AttachedUnits, Is.EqualTo(0));
            Assert.That(s.Ledger.WorldUnits, Is.EqualTo(0));
            Assert.That(s.Wallet.Fuel, Is.EqualTo(s.Ledger.TotalUnits), "Fuel is finite: exactly one per unit.");
            Assert.That(s.FuelProgress, Is.LessThan(1.0), "M1 must show accumulation, not reach the story ending.");
            AssertInvariants(s);
        }

        [Test]
        public void RandomizedPlay_NeverBreaksInvariants()
        {
            // Deterministic "monkey test": thousands of random actions, invariants after each.
            var s = GameSession.CreateNew(TestBalances.Tiny());
            var rng = new DeterministicRandom(12345);
            long creditsEarned = 0;
            s.DebrisRecycled += r => creditsEarned += r.Credits;
            for (int step = 0; step < 5000; step++)
            {
                switch (rng.Range(0, 6))
                {
                    case 0:
                    case 1:
                        s.TryCollect(rng.Range(-2, 14));
                        break;
                    case 2:
                        s.RecycleCarried();
                        break;
                    case 3:
                        s.Tick(rng.Range(0f, 3f), rng.NextDouble() < 0.4);
                        break;
                    case 4:
                        s.TryPurchaseUpgrade(rng.NextDouble() < 0.5 ? "cap" : "cap2");
                        break;
                    case 5:
                        if (rng.NextDouble() < 0.1)
                        {
                            s.Die();
                        }

                        break;
                }

                AssertInvariants(s);
            }

            // Every credit came from recycling and nothing was paid twice.
            Assert.That(creditsEarned, Is.EqualTo(s.Ledger.RecycledUnits * 2));
        }

        [Test]
        public void InvalidBalance_IsRejected()
        {
            var b = TestBalances.Tiny();
            b.InventoryBaseCapacityUnits = 0;
            Assert.Throws<System.ArgumentException>(() => GameSession.CreateNew(b));
        }
    }
}

using System.Collections.Generic;
using NUnit.Framework;
using SpaceCleaner.Core;
using SpaceCleaner.Core.V2;

namespace SpaceCleaner.Tests.Core.V2
{
    /// <summary>M3: exactly-once credits and fuel, conservation under cutting, one rare bonus per original ID.</summary>
    public sealed class V2LedgerTests
    {
        private sealed class Rig
        {
            public V2WorldConfig Config;
            public V2DebrisSpec[] World;
            public V2Ledger Ledger;
            public V2FuelTank Tank;
            public V2Wallet Wallet;
            public V2FurnaceStats Stats;
            public V2Furnace Furnace;
            public readonly List<V2BurnReceipt> Receipts = new List<V2BurnReceipt>();

            public Rig(ulong seed = 3UL, int rare = 500, bool fastFurnace = true)
            {
                Config = V2WorldConfig.Default(seed, rare);
                World = V2WorldGenerator.Generate(Config);
                Ledger = new V2Ledger(World, Config);
                Tank = new V2FuelTank(Config.ResolveFuelTankCapacityMilli());
                Wallet = new V2Wallet();
                Stats = new V2FurnaceStats();
                if (fastFurnace)
                {
                    Stats.LitersPerSecond = 1e9;
                    Stats.SecondsPerPiece = 0.0;
                    Stats.QueueCapacityLiters = int.MaxValue / 2;
                }

                Furnace = new V2Furnace(Ledger, Tank, Wallet, Stats);
            }

            public bool Deliver(int piece, int owner = 1)
            {
                return Ledger.TryPickUp(piece, owner) && Furnace.TryEnqueue(piece, owner);
            }

            public void Run(double seconds = 1.0) => Furnace.Advance(seconds, Receipts);

            public int FindRare(V2Rare type)
            {
                for (int i = 0; i < World.Length; i++)
                {
                    if (World[i].Rare == type)
                    {
                        return i;
                    }
                }

                return -1;
            }

            public int FindCategory(V2Category cat, int skip = 0)
            {
                for (int i = 0; i < World.Length; i++)
                {
                    if (World[i].Category == cat && World[i].Rare == V2Rare.None && skip-- <= 0)
                    {
                        return i;
                    }
                }

                return -1;
            }
        }

        [Test]
        public void Burning_PaysCreditsAndFuel_ExactlyOnce()
        {
            var rig = new Rig();
            int id = rig.FindCategory(V2Category.Electronics);
            long credits = rig.World[id].BaseCreditsCents;
            long fuel = rig.World[id].BaseFuelMilli;
            Assert.That(rig.Deliver(id), Is.True);
            Assert.That(rig.Deliver(id), Is.False, "a queued piece cannot be delivered again");
            rig.Run();
            Assert.That(rig.Wallet.CreditsCents, Is.EqualTo(credits));
            Assert.That(rig.Tank.ContentMilli, Is.EqualTo(fuel));
            Assert.That(rig.Ledger.StateOf(id), Is.EqualTo(V2PieceState.Burned));
            Assert.That(rig.Ledger.TryPickUp(id, 1), Is.False, "burned is absorbing");
            Assert.That(rig.Furnace.TryEnqueue(id, 1), Is.False);
            rig.Run();
            Assert.That(rig.Wallet.CreditsCents, Is.EqualTo(credits), "no second payment");
            Assert.That(rig.Tank.ContentMilli, Is.EqualTo(fuel));
            Assert.That(rig.Ledger.BurnedOriginals, Is.EqualTo(1));
        }

        [Test]
        public void YieldMultipliers_ApplyToCredits_AndFuelYieldOnlyToFuel()
        {
            var rig = new Rig();
            rig.Stats.CreditYieldBp = 13000;
            rig.Stats.FuelYieldBp = 10000;
            int id = rig.FindCategory(V2Category.TechModules);
            long c = rig.World[id].BaseCreditsCents;
            long f = rig.World[id].BaseFuelMilli;
            rig.Deliver(id);
            rig.Run();
            Assert.That(rig.Wallet.CreditsCents, Is.EqualTo(V2Units.ApplyBasisPoints(c, 13000)));
            Assert.That(rig.Tank.TotalProducedMilli, Is.EqualTo(f), "credit yield does not touch fuel");

            int id2 = rig.FindCategory(V2Category.TechModules, 1);
            rig.Stats.CreditYieldBp = 10000;
            rig.Stats.FuelYieldBp = 15000;
            long before = rig.Wallet.CreditsCents;
            rig.Deliver(id2);
            rig.Run();
            Assert.That(rig.Wallet.CreditsCents - before, Is.EqualTo(rig.World[id2].BaseCreditsCents), "fuel yield does not touch credits");
            Assert.That(rig.Tank.TotalProducedMilli - f, Is.EqualTo(V2Units.ApplyBasisPoints(rig.World[id2].BaseFuelMilli, 15000)));
        }

        [Test]
        public void RareBonus_IsFixedPerType_PaidOnce_AndMultipliedByCreditYield()
        {
            var rig = new Rig();
            rig.Stats.CreditYieldBp = 12000;
            foreach (V2Rare type in new[] { V2Rare.ValuablesContainer, V2Rare.FlightRecorder, V2Rare.ComputeModule, V2Rare.PreciousComponent })
            {
                int id = rig.FindRare(type);
                Assert.That(id, Is.GreaterThanOrEqualTo(0), type.ToString());
                long before = rig.Wallet.CreditsCents;
                rig.Deliver(id);
                rig.Run();
                long expected = V2Units.ApplyBasisPoints(rig.World[id].BaseCreditsCents, 12000)
                                + V2Units.ApplyBasisPoints(rig.Config.RareDef(type).BonusCents, 12000);
                Assert.That(rig.Wallet.CreditsCents - before, Is.EqualTo(expected), type.ToString());
            }

            Assert.That(rig.Furnace.TotalRareBonusPaidCents, Is.GreaterThan(0));
        }

        [Test]
        public void Cutting_ConservesBase_ParentBecomesSplit_AndRareBonusIsPaidOnlyWithTheLastPart()
        {
            var rig = new Rig();
            int id = rig.FindRare(V2Rare.ComputeModule);
            long baseC = rig.World[id].BaseCreditsCents;
            long baseF = rig.World[id].BaseFuelMilli;
            int baseV = rig.World[id].VolumeLiters;
            Assert.That(rig.Ledger.TryPickUp(id, 1), Is.True);
            Assert.That(rig.Ledger.TryCut(id, new long[] { 1, 1, 2, 3 }, out int[] parts), Is.True);
            Assert.That(rig.Ledger.StateOf(id), Is.EqualTo(V2PieceState.Split));
            Assert.That(rig.Ledger.OutstandingParts(id), Is.EqualTo(4));
            long sc = 0, sf = 0, sv = 0;
            foreach (int p in parts)
            {
                sc += rig.Ledger.BaseCreditsOf(p);
                sf += rig.Ledger.BaseFuelOf(p);
                sv += rig.Ledger.VolumeLitersOf(p);
                Assert.That(rig.Ledger.BaseCreditsOf(p), Is.GreaterThan(0));
                Assert.That(rig.Ledger.BaseFuelOf(p), Is.GreaterThan(0));
                Assert.That(rig.Ledger.RootOf(p), Is.EqualTo(id));
            }

            Assert.That(sc, Is.EqualTo(baseC));
            Assert.That(sf, Is.EqualTo(baseF));
            Assert.That(sv, Is.EqualTo(baseV));

            for (int i = 0; i < parts.Length; i++)
            {
                Assert.That(rig.Furnace.TryEnqueue(parts[i], 1), Is.True);
                rig.Run();
                bool last = i == parts.Length - 1;
                Assert.That(rig.Ledger.IsOriginalComplete(id), Is.EqualTo(last));
                Assert.That(rig.Receipts[rig.Receipts.Count - 1].RareBonusCents > 0, Is.EqualTo(last));
            }

            long bonus = rig.Config.RareDef(V2Rare.ComputeModule).BonusCents;
            Assert.That(rig.Wallet.CreditsCents, Is.EqualTo(baseC + bonus), "unmultiplied total equals base + one bonus");
            Assert.That(rig.Tank.TotalProducedMilli, Is.EqualTo(baseF));
            Assert.That(rig.Ledger.BurnedOriginals, Is.EqualTo(1));
        }

        [Test]
        public void Cutting_Again_And_RefusedCases()
        {
            var rig = new Rig();
            int id = rig.FindCategory(V2Category.LargeWreckage);
            rig.Ledger.TryPickUp(id, 1);
            Assert.That(rig.Ledger.TryCut(id, new long[] { 1 }, out _), Is.False, "needs at least two parts");
            Assert.That(rig.Ledger.TryCut(id, new long[] { 1, 1 }, out int[] first), Is.True);
            Assert.That(rig.Ledger.TryCut(id, new long[] { 1, 1 }, out _), Is.False, "a split parent cannot be cut again");
            Assert.That(rig.Ledger.TryCut(first[0], new long[] { 1, 2, 3 }, out int[] second), Is.True);
            Assert.That(rig.Ledger.OutstandingParts(id), Is.EqualTo(4));
            Assert.That(rig.Furnace.TryEnqueue(second[0], 1), Is.True);
            Assert.That(rig.Ledger.TryCut(second[0], new long[] { 1, 1 }, out _), Is.False, "queued pieces cannot be cut");

            int tiny = rig.FindCategory(V2Category.SmallDebris);
            Assert.That(rig.Ledger.TryCut(tiny, new long[100], out _), Is.False, "too many parts for a tiny piece");
        }

        [Test]
        public void SplitRewards_NeverExceedTheUnsplitReward_UnderAnyMultiplier()
        {
            var rng = new DeterministicRandom(11UL);
            for (int trial = 0; trial < 300; trial++)
            {
                var split = new Rig((ulong)(trial + 1), 100);
                var whole = new Rig((ulong)(trial + 1), 100);
                int bp = rng.Range(10000, 30000);
                split.Stats.CreditYieldBp = bp;
                whole.Stats.CreditYieldBp = bp;
                int id = rng.Range(0, 100000);
                if (split.World[id].VolumeLiters < 8)
                {
                    continue;
                }

                split.Ledger.TryPickUp(id, 1);
                int k = rng.Range(2, 7);
                var w = new long[k];
                for (int i = 0; i < k; i++)
                {
                    w[i] = rng.Range(1, 50);
                }

                Assert.That(split.Ledger.TryCut(id, w, out int[] parts), Is.True);
                foreach (int p in parts)
                {
                    Assert.That(split.Furnace.TryEnqueue(p, 1), Is.True);
                }

                split.Run();
                whole.Deliver(id);
                whole.Run();
                Assert.That(split.Wallet.CreditsCents, Is.LessThanOrEqualTo(whole.Wallet.CreditsCents));
                Assert.That(whole.Wallet.CreditsCents - split.Wallet.CreditsCents, Is.LessThan(k + 1), "rounding loss is below one cent per part");
            }
        }

        [Test]
        public void PurchaseAfterEnqueue_DoesNotChangeTheQueuedReward_PurchaseBetweenPartsOnlyAffectsLaterParts()
        {
            var rig = new Rig(3UL, 500, fastFurnace: false);
            rig.Stats.LitersPerSecond = 1.0;
            rig.Stats.SecondsPerPiece = 100.0;
            int id = rig.FindCategory(V2Category.Electronics);
            long baseC = rig.World[id].BaseCreditsCents;
            rig.Ledger.TryPickUp(id, 1);
            rig.Ledger.TryCut(id, new long[] { 1, 1 }, out int[] parts);
            Assert.That(rig.Furnace.TryEnqueue(parts[0], 1), Is.True);
            rig.Stats.CreditYieldBp = 20000; // bought while the first part waits in the queue
            Assert.That(rig.Furnace.TryEnqueue(parts[1], 1), Is.True);
            rig.Run(10000);
            long first = V2Units.ApplyBasisPoints(rig.Ledger.BaseCreditsOf(parts[0]), 10000);
            long second = V2Units.ApplyBasisPoints(rig.Ledger.BaseCreditsOf(parts[1]), 20000);
            Assert.That(rig.Wallet.CreditsCents, Is.EqualTo(first + second));
            Assert.That(rig.Wallet.CreditsCents, Is.GreaterThan(baseC));
        }

        [Test]
        public void FullQueue_RefusesWithoutLoss_AndLaterAcceptsTheSamePiece()
        {
            var rig = new Rig(3UL, 500, fastFurnace: false);
            rig.Stats.QueueCapacityLiters = 300;
            rig.Stats.SecondsPerPiece = 1.0;
            rig.Stats.LitersPerSecond = 1000.0;
            int a = rig.FindCategory(V2Category.TechModules, 0);
            int b = rig.FindCategory(V2Category.TechModules, 1);
            int c = rig.FindCategory(V2Category.TechModules, 2);
            Assert.That(rig.Deliver(a), Is.True);
            Assert.That(rig.Ledger.TryPickUp(b, 1), Is.True);
            Assert.That(rig.Furnace.TryEnqueue(b, 1), Is.False, "over capacity (350+ liters each)");
            Assert.That(rig.Ledger.StateOf(b), Is.EqualTo(V2PieceState.Carried), "the refused piece stays with the player");
            rig.Run(5);
            Assert.That(rig.Furnace.TryEnqueue(b, 1), Is.True, "accepted once there is room");
            Assert.That(rig.Furnace.TryEnqueue(c, 1), Is.False, "unheld piece is refused");
        }

        [Test]
        public void Reservations_BlockASecondOwner_AndReleaseWorks()
        {
            var rig = new Rig();
            int id = rig.FindCategory(V2Category.IndustrialScrap);
            Assert.That(rig.Ledger.TryReserve(id, 7), Is.True);
            Assert.That(rig.Ledger.TryReserve(id, 8), Is.False);
            Assert.That(rig.Ledger.TryPickUp(id, 8), Is.False, "drone 8 cannot steal drone 7's target");
            Assert.That(rig.Ledger.TryRelease(id, 8), Is.False);
            Assert.That(rig.Ledger.TryRelease(id, 7), Is.True);
            Assert.That(rig.Ledger.TryPickUp(id, 8), Is.True);
            Assert.That(rig.Ledger.TryStoreInContainer(id, 8, 3), Is.True);
            Assert.That(rig.Ledger.TryTakeFromContainer(id, 4, 9), Is.False, "wrong container");
            Assert.That(rig.Ledger.TryTakeFromContainer(id, 3, 9), Is.True);
            Assert.That(rig.Furnace.TryEnqueue(id, 8), Is.False, "previous owner no longer holds it");
            Assert.That(rig.Furnace.TryEnqueue(id, 9), Is.True);
        }

        [Test]
        public void Tank_ClampsToCapacity_OverflowIsNeverCredited_AndNeverBlocksBurning()
        {
            var rig = new Rig();
            rig.Stats.FuelYieldBp = 40000;
            long capacity = rig.Tank.CapacityMilli;
            int burned = 0;
            for (int i = 0; i < rig.World.Length && !rig.Tank.IsFull; i++)
            {
                rig.Deliver(i);
                rig.Run();
                burned++;
            }

            Assert.That(rig.Tank.IsFull, Is.True);
            Assert.That(rig.Tank.ContentMilli, Is.EqualTo(capacity));
            long credits = rig.Wallet.CreditsCents;
            int next = burned;
            Assert.That(rig.Deliver(next), Is.True);
            rig.Run();
            Assert.That(rig.Tank.ContentMilli, Is.EqualTo(capacity));
            Assert.That(rig.Tank.OverflowMilli, Is.GreaterThan(0));
            Assert.That(rig.Wallet.CreditsCents, Is.GreaterThan(credits), "burning still pays credits with a full tank");
            Assert.That(rig.Tank.TotalProducedMilli, Is.EqualTo(rig.Tank.ContentMilli + rig.Tank.OverflowMilli));
        }

        [Test]
        public void BurningEveryOriginal_PaysExactlyTheBaseBudgetPlusRareBonuses_AndFillsTheTankWithoutUpgrades()
        {
            var rig = new Rig(5UL, 500);
            for (int i = 0; i < rig.World.Length; i++)
            {
                Assert.That(rig.Deliver(i), Is.True);
                if (i % 500 == 0)
                {
                    rig.Run();
                }
            }

            rig.Run();
            var s = V2WorldGenerator.Summarize(rig.World, rig.Config);
            Assert.That(rig.Ledger.BurnedOriginals, Is.EqualTo(100000));
            Assert.That(rig.Ledger.UnburnedPieces(), Is.EqualTo(0));
            Assert.That(rig.Wallet.CreditsCents, Is.EqualTo(s.TotalCreditsCents + s.TotalRareBonusCents));
            Assert.That(rig.Tank.TotalProducedMilli, Is.EqualTo(s.TotalFuelMilli));
            Assert.That(rig.Tank.IsFull, Is.True, "zero fuel upgrades still fill the tank by 100%");
            Assert.That(rig.Furnace.QueueLength, Is.EqualTo(0));
        }
    }
}

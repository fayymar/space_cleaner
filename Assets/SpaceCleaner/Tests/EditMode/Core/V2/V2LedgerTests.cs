using System.Collections.Generic;
using NUnit.Framework;
using SpaceCleaner.Core;
using SpaceCleaner.Core.V2;

namespace SpaceCleaner.Tests.Core.V2
{
    /// <summary>
    /// M3 + V2.1: exactly-once credits and fuel at instant delivery, conservation under cutting, one rare bonus per original ID,
    /// overflow fuel converted to credits at a fixed rate, atomic transactions.
    /// </summary>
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

            public Rig(ulong seed = 3UL, int rare = V2WorldConfig.DefaultRareCount, long overflowRate = V2WorldConfig.DefaultOverflowCentsPerFuelMilli)
            {
                Config = V2WorldConfig.Default(seed, rare);
                Config.OverflowCentsPerFuelMilli = overflowRate;
                World = V2WorldGenerator.Generate(Config);
                Ledger = new V2Ledger(World, Config);
                Tank = new V2FuelTank(Config.ResolveFuelTankCapacityMilli());
                Wallet = new V2Wallet();
                Stats = new V2FurnaceStats();
                Furnace = new V2Furnace(Ledger, Tank, Wallet, Stats, Config.OverflowCentsPerFuelMilli);
            }

            /// <summary>Hand the piece to the furnace (picked up first when it is still in the field).</summary>
            public bool Deliver(int piece, int owner = 1)
            {
                if (Ledger.StateOf(piece) == V2PieceState.InWorld && !Ledger.TryPickUp(piece, owner))
                {
                    return false;
                }

                if (!Furnace.TryDeliver(piece, owner, out var r))
                {
                    return false;
                }

                Receipts.Add(r);
                return true;
            }

            public int FindRare(V2Rare type, int skip = 0)
            {
                for (int i = 0; i < World.Length; i++)
                {
                    if (World[i].Rare == type && skip-- <= 0)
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
        public void Delivery_PaysCreditsAndFuel_Instantly_ExactlyOnce()
        {
            var rig = new Rig();
            int id = rig.FindCategory(V2Category.Electronics);
            long credits = rig.World[id].BaseCreditsCents;
            long fuel = rig.World[id].BaseFuelMilli;
            Assert.That(rig.Deliver(id), Is.True);
            Assert.That(rig.Wallet.CreditsCents, Is.EqualTo(credits), "paid in the same call, no waiting");
            Assert.That(rig.Tank.ContentMilli, Is.EqualTo(fuel));
            Assert.That(rig.Ledger.StateOf(id), Is.EqualTo(V2PieceState.Burned));
            Assert.That(rig.Ledger.BurnedOriginals, Is.EqualTo(1), "progress updated at once");
            Assert.That(rig.Deliver(id), Is.False, "a burned piece cannot be delivered again");
            Assert.That(rig.Ledger.TryPickUp(id, 1), Is.False, "burned is absorbing");
            Assert.That(rig.Furnace.TryDeliver(id, 1, out _), Is.False);
            Assert.That(rig.Wallet.CreditsCents, Is.EqualTo(credits), "no second payment");
            Assert.That(rig.Tank.ContentMilli, Is.EqualTo(fuel));
        }

        [Test]
        public void Efficiency_ScalesCreditsAndFuel_EachByItsOwnMultiplier()
        {
            var rig = new Rig();
            rig.Stats.CreditYieldBp = 13000;
            int id = rig.FindCategory(V2Category.TechModules);
            long c = rig.World[id].BaseCreditsCents;
            long f = rig.World[id].BaseFuelMilli;
            rig.Deliver(id);
            Assert.That(rig.Wallet.CreditsCents, Is.EqualTo(V2Units.ApplyBasisPoints(c, 13000)));
            Assert.That(rig.Tank.TotalProducedMilli, Is.EqualTo(f), "the credit multiplier alone does not touch fuel");

            int id2 = rig.FindCategory(V2Category.TechModules, 1);
            rig.Stats.CreditYieldBp = 60000;
            rig.Stats.FuelYieldBp = 15000;
            rig.Deliver(id2);
            Assert.That(rig.Tank.TotalProducedMilli - f, Is.EqualTo(V2Units.ApplyBasisPoints(rig.World[id2].BaseFuelMilli, 15000)), "V2.4: the upgrade makes more fuel");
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
                long expected = V2Units.ApplyBasisPoints(rig.World[id].BaseCreditsCents, 12000)
                                + V2Units.ApplyBasisPoints(rig.Config.RareDef(type).BonusCents, 12000);
                Assert.That(rig.Wallet.CreditsCents - before, Is.EqualTo(expected), type.ToString());
                Assert.That(rig.Receipts[rig.Receipts.Count - 1].RareBonusCents, Is.GreaterThan(0));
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
                Assert.That(rig.Deliver(parts[i]), Is.True);
                bool last = i == parts.Length - 1;
                Assert.That(rig.Ledger.IsOriginalComplete(id), Is.EqualTo(last), "an original counts only when every fragment is processed");
                Assert.That(rig.Receipts[rig.Receipts.Count - 1].RareBonusCents > 0, Is.EqualTo(last));
                Assert.That(rig.Ledger.BurnedOriginals, Is.EqualTo(last ? 1 : 0));
            }

            long bonus = rig.Config.RareDef(V2Rare.ComputeModule).BonusCents;
            Assert.That(rig.Wallet.CreditsCents, Is.EqualTo(baseC + bonus), "unmultiplied total equals base + one bonus");
            Assert.That(rig.Tank.TotalProducedMilli, Is.EqualTo(baseF), "fuel is conserved by cutting");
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
            Assert.That(rig.Deliver(second[0]), Is.True);
            Assert.That(rig.Ledger.TryCut(second[0], new long[] { 1, 1 }, out _), Is.False, "burned pieces cannot be cut");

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
                int bp = rng.Range(10000, 60001);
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
                    Assert.That(split.Deliver(p), Is.True);
                }

                whole.Deliver(id);
                Assert.That(split.Wallet.CreditsCents, Is.LessThanOrEqualTo(whole.Wallet.CreditsCents));
                Assert.That(whole.Wallet.CreditsCents - split.Wallet.CreditsCents, Is.LessThan(k + 1), "rounding loss is below one cent per part");
                Assert.That(split.Tank.TotalProducedMilli, Is.EqualTo(whole.Tank.TotalProducedMilli), "fuel is exactly conserved");
            }
        }

        [Test]
        public void PurchaseBetweenParts_OnlyAffectsLaterParts()
        {
            var rig = new Rig();
            int id = rig.FindCategory(V2Category.Electronics);
            rig.Ledger.TryPickUp(id, 1);
            rig.Ledger.TryCut(id, new long[] { 1, 1 }, out int[] parts);
            Assert.That(rig.Deliver(parts[0]), Is.True);
            rig.Stats.CreditYieldBp = 20000; // bought between the two deliveries
            Assert.That(rig.Deliver(parts[1]), Is.True);
            long first = V2Units.ApplyBasisPoints(rig.Ledger.BaseCreditsOf(parts[0]), 10000);
            long second = V2Units.ApplyBasisPoints(rig.Ledger.BaseCreditsOf(parts[1]), 20000);
            Assert.That(rig.Wallet.CreditsCents, Is.EqualTo(first + second));
        }

        [Test]
        public void Delivery_DoesNotDependOnBatchSize_HugeBatchIsAcceptedInOneCall()
        {
            var rig = new Rig();
            var batch = new List<int>();
            long liters = 0;
            for (int i = 0; i < 5000; i++)
            {
                Assert.That(rig.Ledger.TryPickUp(i, 3), Is.True);
                batch.Add(i);
                liters += rig.World[i].VolumeLiters;
            }

            Assert.That(liters, Is.GreaterThan(100_000), "far beyond any old intake capacity");
            var rejected = new List<int>();
            Assert.That(rig.Furnace.DeliverAll(batch, 3, rig.Receipts, rejected), Is.EqualTo(5000));
            Assert.That(rejected, Is.Empty);
            Assert.That(rig.Ledger.BurnedOriginals, Is.EqualTo(5000));
        }

        [Test]
        public void Delivery_RefusesPiecesTheCallerDoesNotHold_WithoutSideEffects()
        {
            var rig = new Rig();
            int a = rig.FindCategory(V2Category.TechModules, 0);
            int b = rig.FindCategory(V2Category.TechModules, 1);
            Assert.That(rig.Furnace.TryDeliver(a, 1, out _), Is.False, "a piece in the field is not delivered");
            Assert.That(rig.Ledger.TryPickUp(b, 2), Is.True);
            Assert.That(rig.Furnace.TryDeliver(b, 1, out _), Is.False, "someone else's piece");
            Assert.That(rig.Ledger.StateOf(b), Is.EqualTo(V2PieceState.Carried));
            Assert.That(rig.Wallet.CreditsCents, Is.EqualTo(0));
            Assert.That(rig.Tank.TotalProducedMilli, Is.EqualTo(0));
            Assert.That(rig.Furnace.TryDeliver(-1, 1, out _), Is.False);
            Assert.That(rig.Furnace.TryDeliver(1_000_000, 1, out _), Is.False);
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
            Assert.That(rig.Furnace.TryDeliver(id, 8, out _), Is.False, "previous owner no longer holds it");
            Assert.That(rig.Furnace.TryDeliver(id, 9, out _), Is.True);
        }

        [Test]
        public void FullTank_OverflowIsConvertedAtTheFixedRate_WithoutYield_AndBurningContinues()
        {
            var rig = new Rig();
            rig.Stats.CreditYieldBp = 40000;
            long capacity = rig.Tank.CapacityMilli;
            int i = 0;
            for (; i < rig.World.Length && !rig.Tank.IsFull; i++)
            {
                rig.Deliver(i);
            }

            Assert.That(rig.Tank.IsFull, Is.True);
            Assert.That(rig.Tank.ContentMilli, Is.EqualTo(capacity));
            var crossing = rig.Receipts[rig.Receipts.Count - 1];
            Assert.That(crossing.OverflowCreditsCents, Is.EqualTo(crossing.FuelOverflowMilli * rig.Config.OverflowCentsPerFuelMilli),
                "the piece that filled the tank converts exactly its own surplus");

            int next = i;
            while (rig.World[next].Rare != V2Rare.None)
            {
                next++;
            }

            long credits = rig.Wallet.CreditsCents;
            Assert.That(rig.Deliver(next), Is.True);
            long fuel = rig.World[next].BaseFuelMilli;
            long expected = V2Units.ApplyBasisPoints(rig.World[next].BaseCreditsCents, 40000) + fuel * rig.Config.OverflowCentsPerFuelMilli;
            Assert.That(rig.Wallet.CreditsCents - credits, Is.EqualTo(expected), "yield applies to credits, the overflow rate is flat");
            Assert.That(rig.Tank.ContentMilli, Is.EqualTo(capacity));
            Assert.That(rig.Tank.TotalProducedMilli, Is.EqualTo(rig.Tank.ContentMilli + rig.Tank.OverflowMilli));
            Assert.That(rig.Furnace.TotalOverflowCreditsCents, Is.EqualTo(rig.Tank.OverflowMilli * rig.Config.OverflowCentsPerFuelMilli));
        }

        [Test]
        public void Overflow_WithZeroRate_PaysNothingExtra_AndNegativeRateIsInvalid()
        {
            var rig = new Rig(3UL, V2WorldConfig.DefaultRareCount, 0);
            for (int i = 0; i < rig.World.Length && !rig.Tank.IsFull; i++)
            {
                rig.Deliver(i);
            }

            Assert.That(rig.Furnace.TotalOverflowCreditsCents, Is.EqualTo(0));
            var bad = V2WorldConfig.Default(1UL);
            bad.OverflowCentsPerFuelMilli = -1;
            Assert.That(bad.Validate(), Is.Not.Empty);
        }

        [Test]
        public void WalletOverflow_RefusesTheWholeTransaction_PieceStaysHeld()
        {
            var rig = new Rig();
            Assert.That(rig.Wallet.TryAdd(long.MaxValue - 10), Is.True);
            int id = rig.FindCategory(V2Category.LargeWreckage);
            Assert.That(rig.Ledger.TryPickUp(id, 1), Is.True);
            long tank = rig.Tank.TotalProducedMilli;
            Assert.That(rig.Furnace.TryDeliver(id, 1, out _), Is.False);
            Assert.That(rig.Ledger.StateOf(id), Is.EqualTo(V2PieceState.Carried), "atomic: nothing burned");
            Assert.That(rig.Tank.TotalProducedMilli, Is.EqualTo(tank), "atomic: no fuel");
            Assert.That(rig.Ledger.BurnedOriginals, Is.EqualTo(0));
        }

        [Test]
        public void BurningEveryOriginal_PaysBasePlusRaresPlusOverflow_AndFillsTheTank()
        {
            var rig = new Rig(5UL);
            for (int i = 0; i < rig.World.Length; i++)
            {
                Assert.That(rig.Deliver(i), Is.True);
            }

            var s = V2WorldGenerator.Summarize(rig.World, rig.Config);
            Assert.That(rig.Ledger.BurnedOriginals, Is.EqualTo(100000));
            Assert.That(rig.Ledger.UnburnedPieces(), Is.EqualTo(0));
            Assert.That(rig.Tank.TotalProducedMilli, Is.EqualTo(s.TotalFuelMilli));
            Assert.That(rig.Tank.IsFull, Is.True, "the whole field always fills the tank (no fuel upgrades exist)");
            long overflowCredits = (s.TotalFuelMilli - rig.Tank.CapacityMilli) * rig.Config.OverflowCentsPerFuelMilli;
            Assert.That(rig.Wallet.CreditsCents, Is.EqualTo(s.TotalCreditsCents + s.TotalRareBonusCents + overflowCredits));
        }
    }
}

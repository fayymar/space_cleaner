using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>
    /// Regression tests for the PR #9 / #10 review (M14.1 stabilisation). Each test was written to fail on the code it
    /// guards against, then the fix made it pass; they drive the real equipment ticks, not the progression model.
    /// </summary>
    public sealed class M13RegressionTests
    {
        private static GameSession NewSession(params string[] upgrades)
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            s.DebugCompleteAllResearch();
            foreach (string id in upgrades)
            {
                Buy(s, id);
            }

            return s;
        }

        private static void Buy(GameSession s, string id)
        {
            if (s.Upgrades.IsOwned(id))
            {
                return;
            }

            var def = s.Balance.FindUpgrade(id);
            Assert.That(def, Is.Not.Null, id);
            if (!string.IsNullOrEmpty(def.RequiresUpgradeId))
            {
                Buy(s, def.RequiresUpgradeId);
            }

            s.Wallet.TryAdd(ResourceKind.Credits, def.CostCredits);
            Assert.That(s.TryPurchaseUpgrade(id), Is.EqualTo(PurchaseOutcome.Purchased), id);
        }

        private static void BuyAllHolds(GameSession s)
        {
            foreach (var u in s.Balance.Upgrades.Where(u => u.Effect == UpgradeEffectKind.InventoryCapacity).ToList())
            {
                Buy(s, u.Id);
            }
        }

        private static void AssertInvariants(GameSession s) => Assert.That(s.CheckInvariants(out string problem), Is.True, problem);

        /// <summary>The heaviest free small piece of a sector (by its units).</summary>
        private static DebrisSpawn Heaviest(GameSession s, int sector, int chunksToScan = 400)
        {
            var layout = s.GetSectorLayout(sector);
            DebrisSpawn best = default;
            for (int c = 0; c < Math.Min(layout.ChunkCount, chunksToScan); c++)
            {
                foreach (var spawn in layout.GenerateChunk(c))
                {
                    if (spawn.Units > best.Units && s.Ledger.GetLocation(spawn.Id) == DebrisLocation.World)
                    {
                        best = spawn;
                    }
                }
            }

            return best;
        }

        // ------------------------------------------------------------------ 1.1 rate budgets

        [Test]
        public void BeaconMkI_TakesAPieceHeavierThanTwoSecondsOfItsRate()
        {
            int sectors = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults()).SectorCount;
            for (int sector = 1; sector < sectors; sector++)
            {
                var s = NewSession("beacon_1"); // one beacon at Mk I: a fresh game per sector
                s.ForceUnlockAllSectors();
                var heavy = Heaviest(s, sector);
                double rate = s.BeaconRate * s.SectorUnitScale(sector);
                TestContext.WriteLine($"sector {sector}: beacon {rate:0.##} u/s, heaviest piece {heavy.Units} u");
                Assume.That(heavy.Units, Is.GreaterThan(rate * 2), "the case of the review: heavier than the old two-second cap");

                // the beacon sits on the heavy piece, so it is the first target (nearest first)
                Assert.That(s.TryDeployBeacon(sector, heavy.Position), Is.EqualTo(EquipmentOutcome.Ok));
                s.TickEquipment(heavy.Units / rate + 60, true);
                Assert.That(s.Ledger.GetLocation(heavy.Id), Is.EqualTo(DebrisLocation.Stored), "taken in finite time, not blocked forever");
                AssertInvariants(s);
            }
        }

        [Test]
        public void Station_ProcessesAPieceHeavierThanTwoSecondsOfItsRate()
        {
            var s = NewSession("station_1");
            BuyAllHolds(s);
            s.ForceUnlockAllSectors();
            Assert.That(s.TryPlaceStation(0), Is.EqualTo(EquipmentOutcome.Ok));
            int sector = s.SectorCount - 1;
            var heavy = Heaviest(s, sector);
            Assume.That(heavy.Units, Is.GreaterThan(s.StationRate * 2), "heavier than two seconds of the station");
            Assert.That(s.TryCollect(heavy.Id), Is.EqualTo(CollectOutcome.Collected));
            Assert.That(s.DeliverCargoToStation(), Is.EqualTo(1));
            long credits = s.Wallet.Credits;
            s.TickEquipment(heavy.Units / s.StationRate + 60, true);
            Assert.That(s.Ledger.GetLocation(heavy.Id), Is.EqualTo(DebrisLocation.Recycled), "processed in finite time");
            Assert.That(s.Wallet.Credits - credits, Is.EqualTo(heavy.Units * s.Balance.CreditsPerUnit * (100 + s.StationBonusPercent) / 100), "paid once");
            AssertInvariants(s);
        }

        [Test]
        public void StationBuffer_TakesTheHeaviestPieceOfAnySector()
        {
            var s = NewSession("station_1");
            BuyAllHolds(s);
            s.ForceUnlockAllSectors();
            Assert.That(s.TryPlaceStation(0), Is.EqualTo(EquipmentOutcome.Ok)); // landing zone: the smallest unit scale
            int sector = s.SectorCount - 1;
            var heavy = Heaviest(s, sector, int.MaxValue);
            Assert.That(s.TryCollect(heavy.Id), Is.EqualTo(CollectOutcome.Collected));
            Assert.That(s.DeliverCargoToStation(), Is.EqualTo(1), $"a {heavy.Units}-unit piece fits the empty buffer");
            s.TickEquipment(heavy.Units / s.StationRate + 60, true);
            Assert.That(s.Ledger.GetLocation(heavy.Id), Is.EqualTo(DebrisLocation.Recycled));
            AssertInvariants(s);
        }

        [Test]
        public void Compactor_PressesAWreckPartHeavierThanTwoSecondsOfItsRate()
        {
            var s = NewSession("compactor_1", "cutter_1");
            BuyAllHolds(s);
            Assert.That(s.TrySelectTool(ToolKind.Cutter), Is.True);
            // a landing wreck whose parts weigh more than the compactor's two-second budget
            double rate = s.Equip.Compactor.UnitsPerSecondByTier[0];
            var wreck = s.Wrecks.First(w => w.SectorIndex == 0 && s.Ledger.GetUnits(w.FirstChunkId) > rate * 2 + 1);
            int part = wreck.FirstChunkId;
            for (int i = 0; i < 1000 && s.Ledger.GetLocation(part) == DebrisLocation.Attached; i++)
            {
                s.TickCut(wreck.Id, 0, 0.5);
            }

            Assert.That(s.Ledger.GetLocation(part), Is.EqualTo(DebrisLocation.World));
            Assert.That(s.TryCollect(part), Is.EqualTo(CollectOutcome.Collected));
            s.TickEquipment(120, true);
            Assert.That(s.Inventory.IsCompressed(part), Is.True, $"a {s.Ledger.GetUnits(part)}-unit part is pressed in finite time");
            AssertInvariants(s);
        }

        [Test]
        public void Vessel_UnloadsPiecesHeavierThanTwoSecondsOfItsUnloadRate()
        {
            var s = NewSession("vessel_1", "station_1");
            s.ForceUnlockAllSectors();
            int sector = s.SectorCount - 1;
            Assert.That(s.TryPlaceStation(sector), Is.EqualTo(EquipmentOutcome.Ok));
            var heavy = Heaviest(s, sector);
            Assert.That(s.TryAssignVessel(sector, heavy.Position), Is.EqualTo(EquipmentOutcome.Ok));
            for (int i = 0; i < 400; i++)
            {
                s.TickEquipment(5, false);
            }

            AssertInvariants(s);
            Assert.That(s.Ledger.GetLocation(heavy.Id), Is.Not.EqualTo(DebrisLocation.World), "the vessel takes the heaviest piece of its area");
            Assert.That(s.Station.ProcessedUnits, Is.GreaterThan(0), "and its cargo reaches the station");
        }

        // ------------------------------------------------------------------ 1.2 lost targets

        [Test]
        public void Beacon_TakesAPieceThatCameBackAfterTheCarrierDied()
        {
            var s = NewSession("beacon_1");
            BuyAllHolds(s);
            var spawns = s.Spawns;
            int carried = Enumerable.Range(0, s.SmallDebrisCount).OrderBy(id => spawns[id].Position.SqrMagnitude).First();
            Assert.That(s.TryCollect(carried), Is.EqualTo(CollectOutcome.Collected));

            // the beacon is built while the piece is in the player's hold
            Assert.That(s.TryDeployBeacon(0, spawns[carried].Position), Is.EqualTo(EquipmentOutcome.Ok));
            s.TickEquipment(2, true);

            s.Die(); // the piece floats back to where it was
            Assert.That(s.Ledger.GetLocation(carried), Is.EqualTo(DebrisLocation.World));
            s.TickEquipment(600, true);
            Assert.That(s.Ledger.GetLocation(carried), Is.EqualTo(DebrisLocation.Stored), "a piece that returned to the world is a target again");
            AssertInvariants(s);
        }

        /// <summary>
        /// M15.1 (independent review of the M14.1 fixes): a beacon placed on an uncut wreck had the attached part at the
        /// head of its nearest-first list. The cursor never moved past it, so the gatherer only ever looked at a fixed
        /// 256-entry window and stopped for good once that window was taken, with hundreds of free pieces in reach.
        /// </summary>
        [Test]
        public void Beacon_OnAnUncutWreck_KeepsGatheringPastTheAttachedPart()
        {
            var s = NewSession("beacon_1");
            BuyAllHolds(s);
            s.ForceUnlockAllSectors();
            float r2 = s.BeaconRadius * s.BeaconRadius;
            int chosenSector = -1, part = -1, inReach = 0;
            for (int sector = 1; sector < s.SectorCount && part < 0; sector++)
            {
                var layout = s.GetSectorLayout(sector);
                var free = new List<Float3>();
                for (int c = 0; c < layout.ChunkCount; c++)
                {
                    foreach (var spawn in layout.GenerateChunk(c))
                    {
                        free.Add(spawn.Position);
                    }
                }

                foreach (var w in s.Wrecks.Where(w => w.SectorIndex == sector))
                {
                    var at = s.GetSpawn(w.FirstChunkId).Position;
                    int n = free.Count(p => (p - at).SqrMagnitude <= r2);
                    if (n > 400 && s.Ledger.GetLocation(w.FirstChunkId) == DebrisLocation.Attached)
                    {
                        chosenSector = sector;
                        part = w.FirstChunkId;
                        inReach = n;
                        break;
                    }
                }
            }

            Assume.That(part, Is.GreaterThanOrEqualTo(0), "a wreck with more than 400 free pieces in beacon reach");
            TestContext.WriteLine($"sector {chosenSector}: wreck part {part}, {inReach} pieces in reach");
            Assert.That(s.TryDeployBeacon(chosenSector, s.GetSpawn(part).Position), Is.EqualTo(EquipmentOutcome.Ok));

            int gathered = 0;
            s.PieceGathered += (kind, id) => gathered++;
            for (int step = 0; step < 4000 && gathered < 320; step++)
            {
                s.TickEquipment(5, true);
                s.TakeFromBeacon(0); // keep the beacon's store empty so only the list can stop it
                s.RecycleCarried();
            }

            Assert.That(s.Ledger.GetLocation(part), Is.EqualTo(DebrisLocation.Attached), "the part itself is never pulled off the wreck");
            Assert.That(gathered, Is.GreaterThanOrEqualTo(320), "the beacon walked past the attached part and the 256-entry window");
            AssertInvariants(s);
        }

        [Test]
        public void Beacon_TakesAPieceAnotherOwnerReleased()
        {
            var s = NewSession("beacon_1");
            var spawns = s.Spawns;
            var order = Enumerable.Range(0, s.SmallDebrisCount).OrderBy(id => spawns[id].Position.SqrMagnitude).ToList();
            int contested = order[0];

            // a drone (any other owner) holds the piece while the beacon walks past it
            Assert.That(s.TryReserve(contested, ReservationOwner.Drone), Is.True);
            Assert.That(s.TryDeployBeacon(0, spawns[contested].Position), Is.EqualTo(EquipmentOutcome.Ok));
            s.TickEquipment(30, true);
            Assert.That(s.Ledger.GetLocation(contested), Is.EqualTo(DebrisLocation.World));

            s.Unreserve(contested, ReservationOwner.Drone); // the other owner gave up
            s.TickEquipment(1200, true);
            Assert.That(s.Ledger.GetLocation(contested), Is.EqualTo(DebrisLocation.Stored), "a released piece is taken later");
            AssertInvariants(s);
        }

        [Test]
        public void Drones_TakeAPieceAnotherOwnerReleased()
        {
            var s = NewSession("drones_1");
            s.SetCapsuleLocation(CapsuleLocation.DebrisField);
            var spawns = s.Spawns;
            int contested = Enumerable.Range(0, s.SmallDebrisCount)
                .Where(id => (spawns[id].Position - s.DroneHome).Magnitude <= s.DroneRange)
                .OrderBy(id => (spawns[id].Position - s.DroneHome).SqrMagnitude).First();
            Assert.That(s.TryReserve(contested, ReservationOwner.Beacon), Is.True);
            for (int i = 0; i < 40; i++)
            {
                s.TickDrones(1, true);
            }

            Assert.That(s.Ledger.GetLocation(contested), Is.EqualTo(DebrisLocation.World));
            s.Unreserve(contested, ReservationOwner.Beacon);
            for (int i = 0; i < 4000 && s.Ledger.GetLocation(contested) == DebrisLocation.World; i++)
            {
                s.TickDrones(1, true);
            }

            Assert.That(s.Ledger.GetLocation(contested), Is.Not.EqualTo(DebrisLocation.World), "a released piece is taken by the drones later");
            AssertInvariants(s);
        }

        // ------------------------------------------------------------------ 1.3 concurrent collection

        [Test]
        public void EverySystemAtOnce_NeverDuplicatesLosesOrPaysTwice()
        {
            var s = NewSession("magnet_1", "gravity_1", "net_1", "beacon_1", "beacon_2", "drones_1", "drones_2", "hauler_1", "station_1", "vessel_1", "compactor_1", "container_1");
            BuyAllHolds(s);
            s.SetCapsuleLocation(CapsuleLocation.DebrisField);
            Assert.That(s.TryPlaceStation(0), Is.EqualTo(EquipmentOutcome.Ok));
            Assert.That(s.TryAssignVessel(0, new Float3(10, 0, 30)), Is.EqualTo(EquipmentOutcome.Ok));
            s.TryDeployBeacon(0, new Float3(-15, 0, 10));
            s.TryDeployBeacon(0, new Float3(15, 0, 10));
            s.TryAssignHaulers(0, true);
            long total = s.Ledger.TotalUnits;
            long paid = 0;
            s.DebrisRecycled += r => paid += r.Units;
            s.StationProcessed += p => paid += p.Units;
            s.DroneDelivered += d => paid += d.Units;
            var rng = new Random(14);
            var captured = new List<int>();
            for (int step = 0; step < 3000; step++)
            {
                int id = rng.Next(s.SmallDebrisCount);
                switch (rng.Next(6))
                {
                    case 0: s.TryCollect(id); break;
                    case 1: if (s.TryCapture(id)) { captured.Add(id); } break;
                    case 2:
                        if (captured.Count > 0)
                        {
                            int c = captured[rng.Next(captured.Count)];
                            captured.Remove(c);
                            if (rng.Next(2) == 0) { s.TryDeliverCaptured(c); } else { s.ReleaseCaptured(c); }
                        }

                        break;
                    case 3: s.RecycleCarried(); break;
                    case 4: if (rng.Next(50) == 0) { s.Die(); } break;
                    default: s.DeliverCargoToStation(); break;
                }

                s.TickDrones(0.5, true);
                s.TickEquipment(0.5, true);
                Assert.That(s.Ledger.WorldUnits + s.Ledger.CarriedUnits + s.Ledger.RecycledUnits + s.Ledger.AttachedUnits + s.Ledger.HauledUnits
                            + s.Ledger.CapturedUnits + s.Ledger.StoredUnits + s.Ledger.BufferedUnits, Is.EqualTo(total), "no unit appears or vanishes");
                if (step % 100 == 0)
                {
                    AssertInvariants(s);
                }
            }

            AssertInvariants(s);
            Assert.That(paid, Is.EqualTo(s.Ledger.RecycledUnits), "every recycled unit was paid exactly once");
        }
    }
}

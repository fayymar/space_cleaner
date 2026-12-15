using System;
using System.Collections.Generic;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>M5: collector drones (logic only).</summary>
    public class DroneTests
    {
        private static GameSession WithDrones(params string[] upgrades)
        {
            var s = GameSession.CreateNew(TestBalances.LandingWithDrones());
            s.Wallet.TryAdd(ResourceKind.Credits, 100);
            foreach (var id in upgrades)
            {
                Assert.That(s.TryPurchaseUpgrade(id), Is.EqualTo(PurchaseOutcome.Purchased), id);
            }

            s.SetCapsuleSector(0);
            return s;
        }

        [Test]
        public void WithoutDrones_NothingHappens()
        {
            var s = WithDrones();
            s.TickDrones(1000, true);
            Assert.That(s.DroneCount, Is.Zero);
            Assert.That(s.Ledger.RecycledUnits, Is.Zero);
            Assert.That(s.DronesCanWork, Is.False);
        }

        [Test]
        public void OneDrone_BringsTheNearestPieceFirst_AndPaysForIt()
        {
            var s = WithDrones("d1");
            Assert.That(s.DroneCount, Is.EqualTo(1));
            Assert.That(s.DroneTier, Is.EqualTo(1));
            long credits = s.Wallet.Credits;

            int nearest = -1;
            float best = float.MaxValue;
            for (int id = 0; id < s.SmallDebrisCount; id++)
            {
                float d = s.Spawns[id].Position.SqrMagnitude;
                if (d < best)
                {
                    best = d;
                    nearest = id;
                }
            }

            int picked = -1;
            var deliveries = new List<DroneDelivery>();
            s.DronePickedUp += (drone, id) => picked = id;
            s.DroneDelivered += deliveries.Add;

            s.TickDrones(0.01, true);
            var view = s.GetDrone(0);
            Assert.That(view.Phase, Is.EqualTo(DronePhase.Outbound));
            Assert.That(view.TargetId, Is.EqualTo(nearest));
            Assert.That(s.Ledger.GetLocation(nearest), Is.EqualTo(DebrisLocation.World), "Not taken until the drone is there.");

            double oneWay = Math.Sqrt(best) / s.DroneSpeed;
            s.TickDrones(oneWay + s.Balance.Drones.PickupSeconds, true);
            Assert.That(picked, Is.EqualTo(nearest));
            Assert.That(s.Ledger.GetLocation(nearest), Is.EqualTo(DebrisLocation.Hauled));
            Assert.That(s.GetDrone(0).Carrying, Is.True);
            Assert.That(s.TryCollect(nearest), Is.EqualTo(CollectOutcome.NotInWorld));
            Assert.That(s.CheckInvariants(out string p1), Is.True, p1);

            s.TickDrones(oneWay + 0.01, true);
            Assert.That(deliveries.Count, Is.EqualTo(1));
            Assert.That(deliveries[0].DebrisId, Is.EqualTo(nearest));
            Assert.That(s.Ledger.GetLocation(nearest), Is.EqualTo(DebrisLocation.Recycled));
            Assert.That(s.Wallet.Credits, Is.EqualTo(credits + s.Balance.CreditsPerUnit));
            Assert.That(s.Ledger.HauledUnits, Is.Zero);
            Assert.That(s.CheckInvariants(out string p2), Is.True, p2);
        }

        [Test]
        public void Drones_OnlyTakeSmallPiecesInReach()
        {
            var s = WithDrones("d1", "d2");
            s.TickDrones(100_000, true);
            float range = s.DroneRange;
            int inReach = 0;
            for (int id = 0; id < s.SmallDebrisCount; id++)
            {
                bool near = s.Spawns[id].Position.Magnitude <= range;
                inReach += near ? 1 : 0;
                Assert.That(s.Ledger.GetLocation(id), Is.EqualTo(near ? DebrisLocation.Recycled : DebrisLocation.World), $"piece {id}");
            }

            Assert.That(inReach, Is.GreaterThan(0));
            Assert.That(s.DroneDeliveredPieces, Is.EqualTo(inReach));
            Assert.That(s.BusyDroneCount, Is.Zero, "Nothing left: all docked.");
            Assert.That(s.CountDroneTargetsLeft(), Is.Zero);
        }

        [Test]
        public void BetterTier_ReachesFurther_AndFliesFaster()
        {
            var s = WithDrones("d1");
            float range1 = s.DroneRange, speed1 = s.DroneSpeed;
            Assert.That(s.TryPurchaseUpgrade("t2"), Is.EqualTo(PurchaseOutcome.Purchased));
            Assert.That(s.DroneRange, Is.GreaterThan(range1));
            Assert.That(s.DroneSpeed, Is.GreaterThan(speed1));
            Assert.That(s.TryPurchaseUpgrade("t3"), Is.EqualTo(PurchaseOutcome.Purchased));
            Assert.That(s.DroneTier, Is.EqualTo(3));
        }

        [Test]
        public void ManyDrones_WorkInParallel_WithoutTakingTheSamePiece()
        {
            var s = WithDrones("d1", "d2");
            Assert.That(s.DroneCount, Is.EqualTo(3));
            s.TickDrones(0.01, true);
            var targets = new HashSet<int>();
            for (int i = 0; i < s.DroneCount; i++)
            {
                Assert.That(s.GetDrone(i).Phase, Is.EqualTo(DronePhase.Outbound));
                Assert.That(targets.Add(s.GetDrone(i).TargetId), Is.True, "Each drone has its own piece.");
            }

            var single = WithDrones("d1");
            single.TickDrones(300, true);
            s.TickDrones(300 - 0.01, true);
            Assert.That(s.DroneDeliveredPieces, Is.GreaterThan(single.DroneDeliveredPieces * 2));
        }

        [Test]
        public void SplitTicks_GiveTheSameResultAsOneBigTick()
        {
            var a = WithDrones("d1", "d2");
            var b = WithDrones("d1", "d2");
            a.TickDrones(200, true);
            for (int i = 0; i < 20_000; i++)
            {
                b.TickDrones(0.01, true);
            }

            Assert.That(b.DroneDeliveredPieces, Is.InRange(a.DroneDeliveredPieces - 3, a.DroneDeliveredPieces + 3));
            Assert.That(a.CheckInvariants(out string pa), Is.True, pa);
            Assert.That(b.CheckInvariants(out string pb), Is.True, pb);
        }

        [Test]
        public void PlayerTakesTheTarget_DroneComesBackEmpty()
        {
            var s = WithDrones("d1");
            long credits0 = s.Wallet.Credits, fuel0 = s.Wallet.Fuel, recycled0 = s.Ledger.RecycledUnits;
            long cpu = s.Balance.CreditsPerUnit, fpu = s.Balance.FuelPerUnit;
            s.TickDrones(0.01, true);
            int target = s.GetDrone(0).TargetId;
            Assert.That(s.TryCollect(target), Is.EqualTo(CollectOutcome.Collected));
            s.TickDrones(1000, true);
            Assert.That(s.Ledger.GetLocation(target), Is.EqualTo(DebrisLocation.Carried), "The player keeps it.");
            Assert.That(s.CheckInvariants(out string p), Is.True, p);

            // M11: paid exactly once, by the incinerator, and never by the drone that flew to it.
            Assert.That(s.Wallet.Credits - credits0, Is.EqualTo(s.DroneDeliveredUnits * cpu), "Drones were paid only for what they burned.");
            long units = s.Ledger.GetUnits(target);
            Assert.That(s.RecycleCarried().Success, Is.True);
            Assert.That(s.Wallet.Credits - credits0, Is.EqualTo((s.Ledger.RecycledUnits - recycled0) * cpu));
            Assert.That(s.Wallet.Fuel - fuel0, Is.EqualTo((s.Ledger.RecycledUnits - recycled0) * fpu));
            Assert.That(s.Ledger.RecycledUnits - recycled0, Is.EqualTo(s.DroneDeliveredUnits + units));
            Assert.That(s.RecycleCarried().Success, Is.False, "Nothing left to burn twice.");
        }

        [Test]
        public void LeavingTheSector_RecallsDrones_AndBurnsWhatTheyHold()
        {
            var s = WithDrones("d1", "d2");
            s.TickDrones(0.01, true);
            int target = s.GetDrone(0).TargetId;
            double oneWay = s.GetDrone(0).Target.Magnitude / s.DroneSpeed;
            s.TickDrones(oneWay + s.Balance.Drones.PickupSeconds + 0.01, true);
            Assert.That(s.GetDrone(0).Carrying, Is.True);

            s.SetCapsuleLocation(CapsuleLocation.MotherShip);
            Assert.That(s.Ledger.GetLocation(target), Is.EqualTo(DebrisLocation.Recycled));
            Assert.That(s.BusyDroneCount, Is.Zero);
            long recycled = s.Ledger.RecycledUnits;
            s.TickDrones(1000, true);
            Assert.That(s.Ledger.RecycledUnits, Is.EqualTo(recycled), "No work at the mother ship.");
            Assert.That(s.CheckInvariants(out string p), Is.True, p);
        }

        [Test]
        public void WhileFlying_DronesStayDocked()
        {
            var s = WithDrones("d1");
            s.TickDrones(1000, false);
            Assert.That(s.Ledger.RecycledUnits, Is.Zero);
            Assert.That(s.BusyDroneCount, Is.Zero);
        }

        [Test]
        public void Save_TreatsHauledPiecesAsFloating()
        {
            var s = WithDrones("d1");
            s.TickDrones(0.01, true);
            int target = s.GetDrone(0).TargetId;
            s.TickDrones(s.GetDrone(0).Target.Magnitude / s.DroneSpeed + s.Balance.Drones.PickupSeconds + 0.01, true);
            Assert.That(s.Ledger.GetLocation(target), Is.EqualTo(DebrisLocation.Hauled));

            var save = s.CreateSaveData(default, "test");
            var restored = GameSession.TryRestore(TestBalances.LandingWithDrones(), save, out string error);
            Assert.That(error, Is.Null.Or.Empty);
            Assert.That(restored.Ledger.GetLocation(target), Is.EqualTo(DebrisLocation.World));
            Assert.That(restored.DroneCount, Is.EqualTo(1), "Drones come from the owned upgrades.");
            Assert.That(restored.CheckInvariants(out string p), Is.True, p);
        }

        [Test]
        public void AfterDeath_ReturnedPiecesAreFoundAgain()
        {
            var s = WithDrones("d1");
            // The player grabs the nearest pieces, then dies: they float again and drones must see them.
            s.TickDrones(0.01, true);
            int first = s.GetDrone(0).TargetId;
            s.RecallDrones();
            Assert.That(s.TryCollect(first), Is.EqualTo(CollectOutcome.Collected));
            s.TickDrones(2000, true);
            s.Die();
            Assert.That(s.Ledger.GetLocation(first), Is.EqualTo(DebrisLocation.World));
            s.TickDrones(5000, true);
            Assert.That(s.Ledger.GetLocation(first), Is.EqualTo(DebrisLocation.Recycled));
            Assert.That(s.CheckInvariants(out string p), Is.True, p);
        }

        [Test]
        public void Drones_WorkInAChunkedSector_AndOpenTheNext()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            var s = GameSession.CreateNew(b);
            s.ForceUnlockAllSectors();
            s.Wallet.TryAdd(ResourceKind.Credits, 1_000_000);
            s.DebugCompleteAllResearch(); // M12: drones are researched in the lab first
            foreach (var id in new[] { "drones_1", "drones_2", "drones_3", "drones_4", "drone_tier_2", "drone_tier_3" })
            {
                Assert.That(s.TryPurchaseUpgrade(id), Is.EqualTo(PurchaseOutcome.Purchased), id);
            }

            Assert.That(s.SetCapsuleSector(1), Is.True);
            s.TickDrones(600, true);
            Assert.That(s.DroneDeliveredPieces, Is.GreaterThan(10));
            Assert.That(s.GetSectorRecycledUnits(1), Is.EqualTo(s.DroneDeliveredUnits));
            Assert.That(s.GetSectorRecycledUnits(0), Is.Zero);
            Assert.That(s.CheckInvariants(out string p), Is.True, p);

            // Never a wreck part.
            var (firstWreck, count) = s.GetSectorWrecks(1);
            Assert.That(count, Is.GreaterThan(0));
            for (int w = firstWreck; w < firstWreck + count; w++)
            {
                Assert.That(s.IsWreckDestroyed(w), Is.False);
            }

            Assert.That(s.Ledger.TouchedPageCount, Is.LessThan(s.GetSectorLayout(1).ChunkCount), "Only the chunks near the capsule are touched.");
        }

        [Test]
        public void ClosedSector_CannotHostTheDrones_TheOpenOneDoes()
        {
            // (Renamed in M11: the old name promised "drones do not work in a closed sector", but the capsule
            // cannot even park there; the test checks exactly that, and that they do work in the open one.)
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            s.Wallet.TryAdd(ResourceKind.Credits, 1000);
            s.DebugCompleteAllResearch(); // M12: drones are researched in the lab first
            Assert.That(s.TryPurchaseUpgrade("drones_1"), Is.EqualTo(PurchaseOutcome.Purchased));
            Assert.That(s.SetCapsuleSector(1), Is.False, "Closed.");
            Assert.That(s.CapsuleSector, Is.Zero);
            s.TickDrones(600, true);
            Assert.That(s.GetSectorRecycledUnits(1), Is.Zero, "Nothing of the closed sector is touched.");
            Assert.That(s.DroneDeliveredPieces, Is.GreaterThan(0), "They work in the landing zone.");
        }
    }

    public class DroneBalanceTests
    {
        [Test]
        public void Defaults_SellDrones_AndStayValid()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            Assert.That(b.Validate(), Is.Empty);
            Assert.That(b.FindUpgrade("drones_1"), Is.Not.Null);
            Assert.That(b.FindUpgrade("drone_tier_3"), Is.Not.Null);
            Assert.That(b.FindUpgrade("drone_tier_2").RequiresUpgradeId, Is.EqualTo("drones_1"));
            Assert.That(GameSession.DroneShopBranches, Is.EqualTo(new[] { UpgradeEffectKind.DroneCount, UpgradeEffectKind.DroneTier }));
        }

        [Test]
        public void Validate_RejectsBrokenDroneNumbers()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            b.Drones.SpeedByTier = new float[0];
            Assert.That(b.Validate(), Has.Some.Contains("Drones.SpeedByTier"));

            b = GameBalance.CreatePrototypeDefaults();
            b.Drones.MaxDrones = 2;
            Assert.That(b.Validate(), Has.Some.Contains("MaxDrones"));

            b = GameBalance.CreatePrototypeDefaults();
            b.Drones.RangeByTier = new[] { 10f };
            Assert.That(b.Validate(), Has.Some.Contains("drone tier"));

            b = GameBalance.CreatePrototypeDefaults();
            b.Drones = null;
            Assert.That(b.Validate(), Has.Some.Contains("Drone settings are missing"));
        }

        [Test]
        public void Clone_CopiesDroneArrays()
        {
            var a = GameBalance.CreatePrototypeDefaults();
            var c = a.Clone();
            c.Drones.SpeedByTier[0] = 99;
            Assert.That(a.Drones.SpeedByTier[0], Is.Not.EqualTo(99));
        }

        [Test]
        public void M4Config_GetsDrones_KeepingEdits()
        {
            var mine = BalanceMigration.M4Defaults();
            mine.FindUpgrade("capacity_5").CostCredits = 1234;
            mine.Sectors[0].DisplayName = "Моё кладбище";
            var notes = new List<string>();
            var migrated = BalanceMigration.Migrate(mine, 4, notes);
            Assert.That(migrated.Validate(), Is.Empty);
            Assert.That(migrated.FindUpgrade("drones_1"), Is.Not.Null);
            Assert.That(migrated.FindUpgrade("capacity_5").CostCredits, Is.EqualTo(1234));
            Assert.That(migrated.Sectors[0].DisplayName, Is.EqualTo("Моё кладбище"));
            Assert.That(migrated.Drones, Is.Not.Null);
            Assert.That(notes, Has.Some.Contains("drones_1"));
        }

        [Test]
        public void M4Defaults_AreTheShippedM4Numbers()
        {
            // The frozen copy must match what M4 shipped: today's defaults without the M5+ additions.
            var m4 = BalanceMigration.M4Defaults();
            var now = BalanceMigration.M8Defaults(); // the last even-grid defaults (M14 retuned the sector multipliers)
            now.Upgrades.RemoveAll(u => u.Effect > UpgradeEffectKind.CutterTier);
            Assert.That(Ids(m4.Upgrades), Is.EqualTo(Ids(now.Upgrades)));
            for (int i = 0; i < m4.Upgrades.Count; i++)
            {
                Assert.That(m4.Upgrades[i].CostCredits, Is.EqualTo(now.Upgrades[i].CostCredits), m4.Upgrades[i].Id);
                Assert.That(m4.Upgrades[i].EffectValue, Is.EqualTo(now.Upgrades[i].EffectValue), m4.Upgrades[i].Id);
                Assert.That(m4.Upgrades[i].RequiresUpgradeId, Is.EqualTo(now.Upgrades[i].RequiresUpgradeId), m4.Upgrades[i].Id);
            }

            Assert.That(m4.Sectors.Count, Is.EqualTo(2));
            Assert.That(SectorLayout.CountChunks(m4.Sectors[1]), Is.EqualTo(SectorLayout.CountChunks(now.Sectors[1])));
            Assert.That(m4.Sectors[1].UnitMultiplier, Is.EqualTo(now.Sectors[1].UnitMultiplier));
        }

        private static List<string> Ids(List<UpgradeDefinition> list)
        {
            var ids = new List<string>();
            foreach (var u in list)
            {
                ids.Add(u.Id);
            }

            return ids;
        }
    }
}

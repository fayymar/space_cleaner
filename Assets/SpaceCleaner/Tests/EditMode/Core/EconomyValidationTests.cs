using System;
using System.Linq;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>
    /// M14.1 (stages 7–8): real equipment ticks against the progression model's nominal rates. The model assumes a beacon
    /// with haulers works 100 % of the time and a vessel with a station 90 %; these tests measure what the real
    /// chain (gather → store → haul → process → pay) delivers over simulated hours, per sector.
    /// </summary>
    public sealed class EconomyValidationTests
    {
        private static GameSession Session(params string[] ids)
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            s.DebugCompleteAllResearch();
            foreach (string id in ids)
            {
                Buy(s, id);
            }

            s.ForceUnlockAllSectors();
            return s;
        }

        private static void Buy(GameSession s, string id)
        {
            var def = s.Balance.FindUpgrade(id);
            if (def == null || s.Upgrades.IsOwned(id))
            {
                return;
            }

            if (!string.IsNullOrEmpty(def.RequiresUpgradeId))
            {
                Buy(s, def.RequiresUpgradeId);
            }

            s.Wallet.TryAdd(ResourceKind.Credits, def.CostCredits);
            s.TryPurchaseUpgrade(id);
        }

        private static Float3 DenseSpot(GameSession s, int sector)
        {
            var c = s.GetSectorLayout(sector).Clusters.Where(x => x.Shape == ClusterShape.Cloud).OrderByDescending(x => x.InitialPieces).First();
            return c.Center;
        }

        [TestCase(1, "beacon_1")]
        [TestCase(1, "beacon_3")]
        [TestCase(2, "beacon_1")]
        [TestCase(2, "beacon_3")]
        public void BeaconChain_RealThroughput_AgainstTheNominalRate(int sector, string beacon)
        {
            var s = Session(beacon, "hauler_1", "station_1");
            if (beacon == "beacon_3")
            {
                Buy(s, "beacon_tier_3");
            }

            Assert.That(s.TryPlaceStation(sector), Is.EqualTo(EquipmentOutcome.Ok));
            Assert.That(s.TryDeployBeacon(sector, DenseSpot(s, sector)), Is.EqualTo(EquipmentOutcome.Ok));
            s.TryAssignHaulers(sector, true);
            double nominal = s.BeaconRate * s.SectorUnitScale(sector);
            long credits = s.Wallet.Credits;
            const double hours = 2;
            for (int i = 0; i < hours * 3600 / 5; i++)
            {
                s.TickEquipment(5, false);
            }

            double gathered = s.Beacons[0].GatheredUnits / (hours * 3600);
            double processed = s.Station.ProcessedUnits / (hours * 3600);
            TestContext.WriteLine($"sector {sector}, {beacon}: nominal {nominal:0.##} u/s, gathered {gathered:0.##} u/s ({gathered / nominal:P0}), "
                                  + $"processed at the station {processed:0.##} u/s, station rate {s.StationRate:0.##} u/s, credits/h {(s.Wallet.Credits - credits) / hours:0}");
            Assert.That(s.CheckInvariants(out string p), Is.True, p);
            Assert.That(gathered, Is.GreaterThan(0), "the chain works");
            Assert.That(processed, Is.LessThanOrEqualTo(gathered + 1e-6), "nothing is processed that was not gathered");
        }

        /// <summary>
        /// Stage 7: nothing is earned while the game is closed. A save of a working chain restores with the same credits,
        /// fuel and recycled units: the load does not "catch up" for the time the game was not running.
        /// </summary>
        [Test]
        public void SaveAndLoad_OfAWorkingChain_PaysNothingForTheTimeAway()
        {
            var s = Session("beacon_1", "hauler_1", "station_1");
            Assert.That(s.TryPlaceStation(2), Is.EqualTo(EquipmentOutcome.Ok));
            Assert.That(s.TryDeployBeacon(2, DenseSpot(s, 2)), Is.EqualTo(EquipmentOutcome.Ok));
            s.TryAssignHaulers(2, true);
            for (int i = 0; i < 120; i++)
            {
                s.TickEquipment(5, false);
            }

            string text = SaveSerializer.Serialize(s.CreateSaveData(default, "0.3.0"));
            Assert.That(SaveSerializer.TryDeserialize(text, out var loaded, out string error), Is.True, error);
            var r = GameSession.TryRestore(GameBalance.CreatePrototypeDefaults(), loaded, out error);
            Assert.That(r, Is.Not.Null, error);
            Assert.That(r.Wallet.Credits, Is.EqualTo(s.Wallet.Credits), "no credits for the time away");
            Assert.That(r.Wallet.Fuel, Is.EqualTo(s.Wallet.Fuel), "no fuel for the time away");
            Assert.That(r.GetSectorRecycledUnits(2), Is.EqualTo(s.GetSectorRecycledUnits(2)));
            Assert.That(r.CheckInvariants(out string p), Is.True, p);
        }

        [TestCase(1)]
        [TestCase(2)]
        public void VesselChain_RealThroughput_AgainstTheNominalRate(int sector)
        {
            var s = Session("vessel_2", "station_3");
            Assert.That(s.TryPlaceStation(sector), Is.EqualTo(EquipmentOutcome.Ok));
            Assert.That(s.TryAssignVessel(sector, DenseSpot(s, sector)), Is.EqualTo(EquipmentOutcome.Ok));
            double nominal = s.VesselRate;
            const double hours = 2;
            for (int i = 0; i < hours * 3600 / 5; i++)
            {
                s.TickEquipment(5, false);
            }

            double collected = s.Vessel.CollectedUnits / (hours * 3600);
            double processed = s.Station.ProcessedUnits / (hours * 3600);
            TestContext.WriteLine($"sector {sector}, vessel Mk II: nominal {nominal:0.#} u/s, collected {collected:0.#} u/s ({collected / nominal:P0}), "
                                  + $"station {s.StationRate:0.#} u/s, processed {processed:0.#} u/s ({processed / nominal:P0} of nominal)");
            Assert.That(s.CheckInvariants(out string p), Is.True, p);
            Assert.That(collected, Is.GreaterThan(0));

            // M18 (master plan §6, hypothesis target): moving on between clusters keeps the vessel near its nominal
            // rate. Was 12–16 % (it emptied its area and idled); fails on that code.
            TestContext.WriteLine($"  relocations: {s.Vessel.Relocations}");
            Assert.That(collected / nominal, Is.GreaterThanOrEqualTo(0.6), "vessel ≥ 60 % of its nominal rate over two hours");
        }
    }
}

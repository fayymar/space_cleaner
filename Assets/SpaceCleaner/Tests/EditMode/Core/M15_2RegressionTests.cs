using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>
    /// M15.2: the backlog of the M15.1 independent review (automation claims and retries). Each test fails on the code
    /// before the fix: two units of one kind could fly for the same piece, and a piece that failed to land was forgotten.
    /// </summary>
    public sealed class M15_2RegressionTests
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

        private static void AssertInvariants(GameSession s) => Assert.That(s.CheckInvariants(out string problem), Is.True, problem);

        [Test]
        public void TryClaim_RefusesAPieceAnotherUnitOfTheSameKindHolds()
        {
            var s = NewSession();
            int id = Enumerable.Range(0, s.SmallDebrisCount).First(i => s.Ledger.GetLocation(i) == DebrisLocation.World);
            Assert.That(s.TryClaim(id, ReservationOwner.Drone), Is.True);
            Assert.That(s.TryClaim(id, ReservationOwner.Drone), Is.False, "a second drone does not fly for a claimed piece");
            Assert.That(s.TryClaim(id, ReservationOwner.Beacon), Is.False);
            Assert.That(s.TryReserve(id, ReservationOwner.Drone), Is.True, "re-reserving by the holder's kind still works (player tools rely on it)");
        }

        [Test]
        public void TwoBeacons_OnTheSameSpot_NeverPullTheSamePiece()
        {
            var s = NewSession("beacon_1", "beacon_2");
            Assume.That(s.BeaconCount, Is.GreaterThanOrEqualTo(2));
            var spawns = s.Spawns;
            var at = spawns[Enumerable.Range(0, s.SmallDebrisCount).OrderBy(i => spawns[i].Position.SqrMagnitude).First()].Position;
            Assert.That(s.TryDeployBeacon(0, at), Is.EqualTo(EquipmentOutcome.Ok));
            Assert.That(s.TryDeployBeacon(0, at), Is.EqualTo(EquipmentOutcome.Ok));
            int overlaps = 0, inFlight = 0;
            for (int step = 0; step < 400; step++)
            {
                s.TickEquipment(0.5, true);
                var a = new HashSet<int>(s.Beacons[0].Gatherer.InFlight.Select(d => d.Id));
                inFlight += a.Count;
                overlaps += s.Beacons[1].Gatherer.InFlight.Count(d => a.Contains(d.Id));
                s.TakeFromBeacon(0);
                s.TakeFromBeacon(1);
                s.RecycleCarried();
            }

            Assume.That(inFlight, Is.GreaterThan(0), "the beacons pulled something");
            Assert.That(overlaps, Is.Zero, "no piece is pulled by both beacons at once");
            AssertInvariants(s);
        }

        [Test]
        public void Beacon_APieceThatCouldNotLand_IsTakenLater()
        {
            var s = NewSession("beacon_1");
            var spawns = s.Spawns;
            var at = spawns[Enumerable.Range(0, s.SmallDebrisCount).OrderBy(i => spawns[i].Position.SqrMagnitude).First()].Position;
            Assert.That(s.TryDeployBeacon(0, at), Is.EqualTo(EquipmentOutcome.Ok));
            int stolen = -1;
            for (int step = 0; step < 200 && stolen < 0; step++)
            {
                s.TickEquipment(0.1, true);
                if (s.Beacons[0].Gatherer.InFlight.Count > 0)
                {
                    stolen = s.Beacons[0].Gatherer.InFlight[0].Id;
                }
            }

            Assume.That(stolen, Is.GreaterThanOrEqualTo(0));

            // the player's net grabs the piece while it drifts in (the beacon let go of it), then lets it go again
            s.Unreserve(stolen, ReservationOwner.Beacon);
            Assert.That(s.TryCapture(stolen), Is.True);
            for (int step = 0; step < 100; step++)
            {
                s.TickEquipment(0.5, true); // the drift ends: the landing fails (the piece is in the net)
            }

            Assert.That(s.ReleaseCaptured(stolen), Is.True);
            Assert.That(s.Ledger.GetLocation(stolen), Is.EqualTo(DebrisLocation.World));
            for (int step = 0; step < 6000 && s.Ledger.GetLocation(stolen) == DebrisLocation.World; step++)
            {
                s.TickEquipment(5, true);
                s.TakeFromBeacon(0);
                s.RecycleCarried();
            }

            Assert.That(s.Ledger.GetLocation(stolen), Is.Not.EqualTo(DebrisLocation.World), "the piece came back into the beacon's list and was taken");
            AssertInvariants(s);
        }
    }
}

using System.Collections;
using NUnit.Framework;
using SpaceCleaner.Core;
using SpaceCleaner.Gameplay;
using UnityEngine;
using UnityEngine.TestTools;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>M5 in a running world: drones fly from the parked capsule, take debris and burn it.</summary>
    public class M5SmokeTests : PrototypeWorldFixture
    {
        private void BuyDrones()
        {
            var s = Root.Session;
            s.Wallet.TryAdd(ResourceKind.Credits, 100_000);
            s.DebugCompleteAllResearch(); // M12: drones are researched in the lab first
            Assert.That(s.TryPurchaseUpgrade("drones_1"), Is.EqualTo(PurchaseOutcome.Purchased));
            Assert.That(s.TryPurchaseUpgrade("drones_2"), Is.EqualTo(PurchaseOutcome.Purchased));
        }

        [UnityTest]
        public IEnumerator Drones_FlyOut_TakeAPiece_AndBurnIt()
        {
            yield return BuildWorld();
            var s = Root.Session;
            Assert.That(Root.CapsulePlace, Is.EqualTo(0), "The capsule starts at the landing zone.");
            BuyDrones();
            Assert.That(Root.Drones, Is.Not.Null, "Created at runtime for older scenes.");
            long credits = s.Wallet.Credits;
            Time.timeScale = 4f;

            yield return WaitUntil(() => s.BusyDroneCount > 0, 2f, "drones start");
            yield return null;
            Assert.That(Root.Drones.VisibleCount, Is.GreaterThan(0));
            int target = s.GetDrone(0).TargetId;
            Assert.That(Root.FindPiece(target), Is.Not.Null);

            yield return WaitUntil(() => s.Ledger.GetLocation(target) != DebrisLocation.World, 15f, "the first piece is grabbed");
            yield return WaitSeconds(0.5f);
            Assert.That(Root.FindPiece(target).gameObject.activeSelf, Is.False, "The grabbed piece is hidden.");

            yield return WaitUntil(() => s.DroneDeliveredPieces > 0, 15f, "the first delivery");
            Assert.That(s.Wallet.Credits, Is.GreaterThan(credits));
            Assert.That(s.CheckInvariants(out string problem), Is.True, problem);
        }

        [UnityTest]
        public IEnumerator Autopilot_RecallsTheDrones()
        {
            yield return BuildWorld(autopilotSeconds: 0.6f);
            var s = Root.Session;
            BuyDrones();
            yield return WaitUntil(() => s.BusyDroneCount > 0, 2f, "drones start");
            Assert.That(Root.StartAutopilotTo(GameRoot.ShipDestination), Is.True);
            yield return null;
            Assert.That(s.BusyDroneCount, Is.Zero);
            Assert.That(Root.Drones.VisibleCount, Is.Zero);
            Assert.That(s.Ledger.HauledUnits, Is.Zero, "What they carried was burned on board.");
        }

        [UnityTest]
        public IEnumerator Shop_HasADronesTab()
        {
            yield return BuildWorld();
            var offer = Root.Session.GetShopOffer(UpgradeEffectKind.DroneCount);
            Assert.That(offer.TotalLevels, Is.EqualTo(4));
            Assert.That(offer.Next.Id, Is.EqualTo("drones_1"));
            Assert.That(UiText.ShopTabDrones, Is.EqualTo("Дроны"));
        }
    }
}

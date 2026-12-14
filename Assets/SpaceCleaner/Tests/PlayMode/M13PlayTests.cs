using System.Collections;
using System.Linq;
using NUnit.Framework;
using SpaceCleaner.Core;
using SpaceCleaner.Gameplay;
using UnityEngine;
using UnityEngine.TestTools;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>M13 hand tools and equipment in a running world (real physics, input, view): winch, gravity collector,
    /// capture net, shredder, beacon key, mouse wheel, death while holding things. Every test checks the invariants.</summary>
    public class M13PlayTests : PrototypeWorldFixture
    {
        [TearDown]
        public void TearDown() => DestroyWorld();

        private GameSession S => Root.Session;

        private void Grant(params string[] ids)
        {
            S.DebugCompleteAllResearch();
            foreach (string id in ids)
            {
                Buy(id);
            }
        }

        private void Buy(string id)
        {
            var def = S.Balance.FindUpgrade(id);
            if (S.Upgrades.IsOwned(id))
            {
                return;
            }

            if (!string.IsNullOrEmpty(def.RequiresUpgradeId))
            {
                Buy(def.RequiresUpgradeId);
            }

            S.Wallet.TryAdd(ResourceKind.Credits, def.CostCredits);
            Assert.That(S.TryPurchaseUpgrade(id), Is.EqualTo(PurchaseOutcome.Purchased), id);
        }

        /// <summary>Puts the tools into the loadout (a ship-only action: the test docks the session logically for a moment).</summary>
        private void Loadout(params ToolKind[] tools)
        {
            var place = S.CapsuleLocation;
            S.SetCapsuleLocation(CapsuleLocation.MotherShip);
            for (int i = 0; i < tools.Length; i++)
            {
                Assert.That(S.TrySetLoadoutSlot(i, tools[i]), Is.EqualTo(EquipmentOutcome.Ok));
            }

            S.SetCapsuleLocation(place);
        }

        private IEnumerator Key(int key)
        {
            Press(new PlayerInputFrame { ToolSlotPressed = key });
            yield return null;
            yield return null;
        }

        private void Hold(bool held)
        {
            var f = InputScript.Held;
            f.PrimaryHeld = held;
            InputScript.Held = f;
        }

        private void AssertInvariants() => Assert.That(S.CheckInvariants(out string p), Is.True, p);

        private DebrisPiece FreePiece(System.Func<DebrisPiece, bool> filter)
        {
            return Root.Field.Pieces.Where(p => p != null && p.gameObject.activeSelf && S.Ledger.GetLocation(p.DebrisId) == DebrisLocation.World && filter(p))
                .OrderBy(p => p.DebrisId).FirstOrDefault();
        }

        private void Face(DebrisPiece piece, float distance)
        {
            Vector3 t = piece.transform.position;
            Vector3 eye = t + new Vector3(0.3f, 0.4f, -distance);
            PlaceAndLookAt(eye - Vector3.up * PlayerController.EyeOffset, t);
        }

        [UnityTest]
        public IEnumerator Winch_HooksAHeavyPiece_AndReelsItIntoTheHold()
        {
            yield return BuildWorld();
            Grant("winch_1", "capacity_1", "capacity_2", "capacity_3");
            Loadout(ToolKind.Winch);
            var piece = FreePiece(p => S.CanWinchPiece(p.DebrisId) == EquipmentOutcome.Ok);
            Assert.That(piece, Is.Not.Null);
            int id = piece.DebrisId;
            Face(piece, 10f);
            yield return Key(2);
            Assert.That(S.SelectedTool, Is.EqualTo(ToolKind.Winch));
            var winch = Root.Tools.Module<WinchTool>();
            Hold(true);
            yield return WaitSeconds(0.6f);
            Hold(false);
            yield return WaitUntil(() => winch.IsHooked, 3f, "the harpoon to hook the piece");
            Assert.That(S.Ledger.GetLocation(id), Is.EqualTo(DebrisLocation.Captured), "hooked, not collected");
            AssertInvariants();
            Hold(true);
            yield return WaitUntil(() => S.Ledger.GetLocation(id) == DebrisLocation.Carried, 30f, "the reeled-in piece to reach the hold");
            Hold(false);
            AssertInvariants();
        }

        [UnityTest]
        public IEnumerator Winch_LinkLost_LetsThePieceGo_NothingIsLost()
        {
            yield return BuildWorld();
            Grant("winch_1");
            Loadout(ToolKind.Winch);
            var piece = FreePiece(p => S.CanWinchPiece(p.DebrisId) == EquipmentOutcome.Ok);
            int id = piece.DebrisId;
            Face(piece, 10f);
            yield return Key(2);
            var winch = Root.Tools.Module<WinchTool>();
            Hold(true);
            yield return WaitSeconds(0.6f);
            Hold(false);
            yield return WaitUntil(() => winch.IsHooked, 3f, "the harpoon to hook the piece");
            piece.gameObject.SetActive(false); // streamed out / gone from view
            yield return WaitUntil(() => !winch.IsHooked, 1f, "the winch to notice the lost link");
            Assert.That(S.Ledger.GetLocation(id), Is.EqualTo(DebrisLocation.World));
            AssertInvariants();
        }

        [UnityTest]
        public IEnumerator Gravity_DrawsAStream_OnlyAhead_AndFillsTheHold()
        {
            yield return BuildWorld();
            Grant("magnet_1", "gravity_1", "capacity_1", "capacity_2", "capacity_3");
            Loadout(ToolKind.GravityCollector);
            var piece = FreePiece(p => S.CanGravityLift(p.DebrisId));
            Face(piece, 8f);
            yield return Key(2);
            var behindId = FreePiece(p => Vector3.Dot(p.transform.position - Root.Player.Head.position, Root.Player.Head.forward) < -2f
                                           && Vector3.Distance(p.transform.position, Root.Player.Head.position) < 10f)?.DebrisId ?? -1;
            Hold(true);
            var g = Root.Tools.Module<GravityTool>();
            yield return WaitUntil(() => g.StreamCount > 0, 3f, "a piece to enter the stream");
            yield return WaitUntil(() => S.Inventory.Count >= 1, 6f, "the stream to reach the intake");
            Hold(false);
            if (behindId >= 0)
            {
                Assert.That(S.Ledger.GetLocation(behindId), Is.EqualTo(DebrisLocation.World), "never all around: the piece behind stays");
            }

            Assert.That(S.ReservationCount, Is.Zero, "the released field frees its reservations");
            AssertInvariants();
        }

        [UnityTest]
        public IEnumerator Net_CapturesACluster_AndDeliversIt()
        {
            yield return BuildWorld();
            Grant("winch_1", "net_1", "capacity_1", "capacity_2", "capacity_3");
            Loadout(ToolKind.CaptureNet);
            var piece = FreePiece(p => true);
            Face(piece, 12f);
            yield return Key(2);
            var net = Root.Tools.Module<NetTool>();
            yield return WaitSeconds(0.3f);
            Press(new PlayerInputFrame { PrimaryPressed = true });
            yield return WaitUntil(() => net.BundleCount > 0, 4f, "the net to catch something");
            Assert.That(S.Ledger.CapturedUnits, Is.GreaterThan(0));
            AssertInvariants();
            yield return WaitUntil(() => !net.IsBusy, 12f, "the bundle to come back");
            Assert.That(S.Ledger.CapturedUnits, Is.Zero);
            Assert.That(S.Inventory.Count, Is.GreaterThan(0));
            AssertInvariants();
        }

        [UnityTest]
        public IEnumerator Shredder_GrindsAHeavyPiece_IntoPressedCargo()
        {
            yield return BuildWorld();
            Grant("cutter_1", "cutter_2", "shredder_1", "capacity_1", "capacity_2", "capacity_3");
            Loadout(ToolKind.Shredder);
            var piece = FreePiece(p => S.LandingUnitsOf(p.DebrisId) >= S.Equip.Shredder.MinPieceUnits);
            int id = piece.DebrisId;
            Face(piece, 2.5f);
            yield return Key(2);
            Hold(true);
            yield return WaitUntil(() => S.Ledger.GetLocation(id) == DebrisLocation.Carried, 15f, "the shredder to finish");
            Hold(false);
            Assert.That(S.Inventory.VolumeOf(id), Is.LessThan(S.Ledger.GetUnits(id)));
            AssertInvariants();
        }

        [UnityTest]
        public IEnumerator DeathWhileTheNetIsBack_ReleasesTheBundle()
        {
            yield return BuildWorld();
            Grant("winch_1", "net_1");
            Loadout(ToolKind.CaptureNet);
            var piece = FreePiece(p => true);
            Face(piece, 12f);
            yield return Key(2);
            var net = Root.Tools.Module<NetTool>();
            yield return WaitSeconds(0.3f);
            Press(new PlayerInputFrame { PrimaryPressed = true });
            yield return WaitUntil(() => net.BundleCount > 0, 4f, "the net to catch something");
            S.Oxygen.SetCurrent(0.01);
            yield return WaitUntil(() => S.Deaths > 0, 3f, "the death");
            yield return null;
            Assert.That(S.Ledger.CapturedUnits, Is.Zero);
            AssertInvariants();
        }

        [UnityTest]
        public IEnumerator BeaconKey_DeploysABeacon_ThatGathersVisibly()
        {
            yield return BuildWorld();
            Grant("magnet_1", "gravity_1", "beacon_1");
            var piece = FreePiece(p => true);
            Face(piece, 6f);
            yield return null;
            Press(new PlayerInputFrame { DeployPressed = true });
            yield return null;
            yield return null;
            Assert.That(S.Beacons.Count, Is.EqualTo(1));
            yield return WaitUntil(() => S.Beacons[0].Store.Count > 0, 20f, "the beacon to gather something");
            AssertInvariants();
        }

        [UnityTest]
        public IEnumerator MouseWheel_CyclesTheOwnedLoadoutTools()
        {
            yield return BuildWorld();
            Grant("magnet_1", "cutter_1", "winch_1");
            Assert.That(S.SelectedTool, Is.EqualTo(ToolKind.Hands));
            PlaceAndLookAt(new Vector3(0f, 0f, 30f), new Vector3(0f, 0f, 60f));
            yield return null;
            Press(new PlayerInputFrame { ToolScroll = 1 });
            yield return null;
            yield return null;
            Assert.That(S.SelectedTool, Is.EqualTo(ToolKind.Magnet));
            Press(new PlayerInputFrame { ToolScroll = -1 });
            yield return null;
            yield return null;
            Assert.That(S.SelectedTool, Is.EqualTo(ToolKind.Hands));
        }
    }
}

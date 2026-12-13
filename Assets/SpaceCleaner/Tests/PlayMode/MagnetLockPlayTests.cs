using System.Collections;
using NUnit.Framework;
using SpaceCleaner.Core;
using SpaceCleaner.Gameplay;
using UnityEngine;
using UnityEngine.TestTools;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>
    /// The directional lock magnet in a running world: capture in front only, the lock survives turning away and flying
    /// past, fast flight does not skip pieces, button / tool / drone release, cargo reservation, no double collection.
    /// </summary>
    public class MagnetLockPlayTests : PrototypeWorldFixture
    {
        private const int Id = 0;

        private void Buy(UpgradeEffectKind branch)
        {
            Root.Session.Wallet.TryAdd(ResourceKind.Credits, 5000);
            Assert.That(Root.TryBuyBranch(branch), Is.EqualTo(PurchaseOutcome.Purchased));
        }

        private void Hold(bool held)
        {
            var f = InputScript.Held;
            f.PrimaryHeld = held;
            InputScript.Held = f;
        }

        private IEnumerator MagnetInHand(int capacityLevels = 3)
        {
            yield return BuildWorld();
            for (int i = 0; i < capacityLevels; i++)
            {
                Buy(UpgradeEffectKind.InventoryCapacity);
            }

            Buy(UpgradeEffectKind.MagnetTier);
            Press(new PlayerInputFrame { ToolSlotPressed = 2 });
            yield return null;
            yield return null;
            Assert.That(Root.Session.SelectedTool, Is.EqualTo(ToolKind.Magnet));
        }

        private Vector3 PiecePos(int id) => Root.Field.Get(id).transform.position;

        /// <summary>Head position <paramref name="distance"/> m from the piece, on the side away from the Earth.</summary>
        private Vector3 EyeNear(Vector3 piece, float distance) => piece + piece.normalized * distance;

        private void LookFrom(Vector3 eye, Vector3 target) => PlaceAndLookAt(eye - Vector3.up * PlayerController.EyeOffset, target);

        private IEnumerator WaitLocked(int id, float seconds = 2f)
        {
            yield return WaitUntil(() => Root.Tools.Locks.Contains(id), seconds, "the magnet to lock piece " + id);
        }

        [UnityTest]
        public IEnumerator LockedPiece_KeepsComing_AfterTheCameraTurnsAway()
        {
            yield return MagnetInHand();
            var s = Root.Session;
            Vector3 p = PiecePos(Id);
            Vector3 eye = EyeNear(p, 7f);
            LookFrom(eye, p);
            Hold(true);
            yield return WaitLocked(Id);
            LookFrom(eye, eye + (eye - p)); // turn around: the piece is now behind
            yield return WaitUntil(() => s.Ledger.GetLocation(Id) == DebrisLocation.Carried, 8f, "the locked piece to arrive from behind");
            Assert.That(s.Inventory.Items, Has.Member(Id));
            Assert.That(Root.Tools.Locks.Contains(Id), Is.False);
            Assert.That(s.CheckInvariants(out string problem), Is.True, problem);
            Hold(false);
        }

        [UnityTest]
        public IEnumerator PieceBehindThePlayer_IsNeverCaptured()
        {
            yield return MagnetInHand();
            var s = Root.Session;
            Vector3 p = PiecePos(Id);
            Vector3 eye = EyeNear(p, 3f);
            LookFrom(eye, eye + (eye - p)); // looking away, piece 3 m behind
            Hold(true);
            yield return WaitSeconds(1.2f);
            Assert.That(Root.Tools.Locks.Contains(Id), Is.False, "no 360° capture");
            Assert.That(s.Ledger.GetLocation(Id), Is.EqualTo(DebrisLocation.World));
            Hold(false);
        }

        [UnityTest]
        public IEnumerator FastFlightPast_CapturesWhatTheConeSweptOver_AndItCatchesUp()
        {
            yield return MagnetInHand();
            var s = Root.Session;
            Vector3 p = PiecePos(Id);
            Vector3 outward = p.normalized;
            Vector3 side = Vector3.Cross(outward, Vector3.up).normalized;
            // fly along "dir", passing the piece 3 m to the side, at ~36 m/s (0.6 m per frame at 60 fps, more at low fps)
            Vector3 dir = Vector3.Cross(side, outward).normalized;
            Vector3 start = p + side * 3f - dir * 14f;
            Hold(true);
            float speed = 36f;
            Vector3 eye = start;
            for (float t = 0f; t < 1.1f; t += Time.deltaTime)
            {
                eye += dir * speed * Mathf.Max(Time.deltaTime, 1f / 120f);
                LookFrom(eye, eye + dir);
                yield return null;
                if (Root.Tools.Locks.Contains(Id) || s.Ledger.GetLocation(Id) != DebrisLocation.World)
                {
                    break;
                }
            }

            Assert.That(Root.Tools.Locks.Contains(Id) || s.Ledger.GetLocation(Id) == DebrisLocation.Carried, Is.True,
                "the piece the cone swept over at speed was captured");
            yield return WaitUntil(() => s.Ledger.GetLocation(Id) == DebrisLocation.Carried, 10f, "the piece to catch up");
            Assert.That(s.CheckInvariants(out string problem), Is.True, problem);
            Hold(false);
        }

        [UnityTest]
        public IEnumerator ReleasingTheButton_OrSwitchingTool_LetsGo_WithoutLosingAnything()
        {
            yield return MagnetInHand();
            var s = Root.Session;
            Vector3 p = PiecePos(Id);
            Vector3 eye = EyeNear(p, 8.5f);
            LookFrom(eye, p);
            Hold(true);
            yield return WaitLocked(Id);
            Hold(false);
            yield return null;
            yield return null;
            Assert.That(Root.Tools.Locks.Count, Is.EqualTo(0));
            Assert.That(Root.Tools.Locks.ReservedUnits, Is.EqualTo(0));
            Assert.That(s.Ledger.GetLocation(Id), Is.EqualTo(DebrisLocation.World), "a released piece stays in the world, free");
            Assert.That(Root.Field.Get(Id).gameObject.activeInHierarchy, Is.True);

            Hold(true);
            yield return WaitLocked(Id);
            Press(new PlayerInputFrame { ToolSlotPressed = 1, PrimaryHeld = true });
            yield return null;
            yield return null;
            Assert.That(Root.Tools.Locks.Count, Is.EqualTo(0), "switching the tool lets go");
            Assert.That(s.CheckInvariants(out string problem), Is.True, problem);
            Hold(false);
        }

        [UnityTest]
        public IEnumerator ADroneTakingALockedPiece_EndsTheLock_NoDoubleCollection()
        {
            yield return MagnetInHand();
            var s = Root.Session;
            Vector3 p = PiecePos(Id);
            LookFrom(EyeNear(p, 8.5f), p);
            Hold(true);
            yield return WaitLocked(Id);
            long before = s.Inventory.UsedUnits;
            Assert.That(s.Ledger.TryMove(Id, DebrisLocation.World, DebrisLocation.Hauled), Is.True, "a drone grabs it first");
            yield return null;
            yield return null;
            Assert.That(Root.Tools.Locks.Contains(Id), Is.False);
            Assert.That(s.Inventory.Items, Has.No.Member(Id));
            Assert.That(s.Inventory.UsedUnits, Is.EqualTo(before));
            Hold(false);
        }

        [UnityTest]
        public IEnumerator FullCargo_ReservesRoom_AndNeverOverfills()
        {
            yield return MagnetInHand(capacityLevels: 0);
            var s = Root.Session;
            // fill the hold to one unit below full with other debris
            for (int id = 50; id < s.Ledger.Count && s.Inventory.FreeUnits > 1; id++)
            {
                if (s.Ledger.GetLocation(id) == DebrisLocation.World && s.Ledger.GetUnits(id) <= s.Inventory.FreeUnits - 1)
                {
                    s.TryCollect(id);
                }
            }

            Vector3 p = PiecePos(Id);
            LookFrom(EyeNear(p, 6f), p);
            Hold(true);
            for (int i = 0; i < 90; i++)
            {
                Assert.That(Root.Tools.Locks.ReservedUnits, Is.LessThanOrEqualTo(s.Inventory.FreeUnits), "never more on its way than fits");
                Assert.That(s.Inventory.UsedUnits, Is.LessThanOrEqualTo(s.Inventory.CapacityUnits));
                yield return null;
            }

            Assert.That(s.CheckInvariants(out string problem), Is.True, problem);
            Hold(false);
        }
    }
}

using System.Collections;
using NUnit.Framework;
using SpaceCleaner.Core;
using SpaceCleaner.Gameplay;
using UnityEngine;
using UnityEngine.TestTools;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>M3 in a running world: tool keys, magnet, cutter, wrecks falling apart, saves.</summary>
    public class M3SmokeTests : PrototypeWorldFixture
    {
        private void Buy(UpgradeEffectKind branch)
        {
            Root.Session.Wallet.TryAdd(ResourceKind.Credits, 1000);
            Assert.That(Root.TryBuyBranch(branch), Is.EqualTo(PurchaseOutcome.Purchased));
        }

        private void HoldPrimary(bool held)
        {
            var frame = InputScript.Held;
            frame.PrimaryHeld = held;
            InputScript.Held = frame;
        }

        private IEnumerator PressToolKey(int slot)
        {
            Press(new PlayerInputFrame { ToolSlotPressed = slot });
            yield return null;
            yield return null;
        }

        /// <summary>Places the player in open space <paramref name="distance"/> m outside an attachment point, eyes on it.</summary>
        private Vector3 FacePoint(int wreckId, int point, float distance)
        {
            var p = Root.Wrecks.GetPoint(wreckId, point).transform.position;
            var center = Root.Wrecks.GetWreck(wreckId).position;
            Vector3 outward = p - center;
            outward.y = 0f;
            outward.Normalize();
            Vector3 eye = p + outward * distance;
            PlaceAndLookAt(eye - Vector3.up * PlayerController.EyeOffset, p);
            return p;
        }

        [UnityTest]
        public IEnumerator World_HasTenWrecks_WithGlowingPoints_PartsHidden()
        {
            yield return BuildWorld();
            var s = Root.Session;
            Assert.That(s.GetSectorWrecks(0).count, Is.EqualTo(10), "Ten wrecks in the landing zone.");
            Assert.That(Root.Wrecks.Count, Is.EqualTo(s.Wrecks.Count), "M4: the wrecks of the far sectors are built too.");
            Assert.That(Root.Wrecks.VisibleCount, Is.EqualTo(s.Wrecks.Count));
            for (int w = 0; w < s.Wrecks.Count; w++)
            {
                var wreck = s.Wrecks[w];
                Assert.That(Vector3.Distance(Root.Wrecks.GetWreck(w).position, new Vector3(wreck.Position.X, wreck.Position.Y, wreck.Position.Z)), Is.LessThan(1e-3f));
                for (int p = 0; p < wreck.PointCount; p++)
                {
                    Assert.That(Root.Wrecks.GetPoint(w, p).gameObject.activeInHierarchy, Is.True);
                    Assert.That(Root.Wrecks.GetAttachedPart(w, p).activeInHierarchy, Is.True);
                }

                for (int id = wreck.FirstChunkId; id <= wreck.CoreChunkId; id++)
                {
                    Assert.That(Root.Field.Get(id).gameObject.activeSelf, Is.False, "Part " + id + " must stay hidden until cut.");
                }
            }

            Assert.That(s.SelectedTool, Is.EqualTo(ToolKind.Hands));
        }

        [UnityTest]
        public IEnumerator ToolKeys_SelectOnlyBoughtTools()
        {
            yield return BuildWorld();
            yield return PressToolKey(2);
            Assert.That(Root.Session.SelectedTool, Is.EqualTo(ToolKind.Hands), "The magnet is not bought yet.");
            Assert.That(Root.Messages, Has.Some.Matches<GameRoot.Message>(m => m.Text.Contains("магазин")));

            Buy(UpgradeEffectKind.MagnetTier);
            yield return PressToolKey(2);
            Assert.That(Root.Session.SelectedTool, Is.EqualTo(ToolKind.Magnet));
            yield return PressToolKey(3);
            Assert.That(Root.Session.SelectedTool, Is.EqualTo(ToolKind.Magnet), "No cutter yet: the magnet stays in hand.");
            yield return PressToolKey(1);
            Assert.That(Root.Session.SelectedTool, Is.EqualTo(ToolKind.Hands));
            yield return PressToolKey(5);
            Assert.That(Root.Session.SelectedTool, Is.EqualTo(ToolKind.Hands));
        }

        [UnityTest]
        public IEnumerator Magnet_PullsTheDebrisInFront_IntoTheCargo()
        {
            yield return BuildWorld();
            var s = Root.Session;
            for (int i = 0; i < 3; i++)
            {
                Buy(UpgradeEffectKind.InventoryCapacity); // room for everything the cone catches
            }

            Buy(UpgradeEffectKind.MagnetTier);
            yield return PressToolKey(2);

            const int id = 0;
            var piece = Root.Field.Get(id);
            Vector3 target = piece.transform.position;
            Vector3 away = target.normalized;
            PlaceAndLookAt(target + away * 6f - Vector3.up * PlayerController.EyeOffset, target);
            yield return null;

            HoldPrimary(true);
            yield return WaitUntil(() => s.Ledger.GetLocation(id) == DebrisLocation.Carried, 6f, "the magnet to bring piece 0");
            Assert.That(Root.Tools.IsMagnetActive, Is.True);
            HoldPrimary(false);
            yield return null;
            Assert.That(Root.Tools.IsMagnetActive, Is.False);
            Assert.That(s.Inventory.Items, Has.Member(id));
            Assert.That(s.CheckInvariants(out string problem), Is.True, problem);
        }

        [UnityTest]
        public IEnumerator Magnet_DoesNothing_InsideTheCapsule()
        {
            yield return BuildWorld();
            Buy(UpgradeEffectKind.MagnetTier);
            yield return PressToolKey(2);
            Assert.That(Root.PlayerInCapsule, Is.True);
            HoldPrimary(true);
            yield return WaitSeconds(0.3f);
            Assert.That(Root.Tools.IsMagnetActive, Is.False);
            Assert.That(Root.Session.Inventory.IsEmpty, Is.True);
            HoldPrimary(false);
        }

        [UnityTest]
        public IEnumerator Cutter_CutsTheAimedPoint_AndThePartFloatsFree()
        {
            yield return BuildWorld();
            var s = Root.Session;
            Buy(UpgradeEffectKind.CutterTier);
            yield return PressToolKey(3);
            Assert.That(s.SelectedTool, Is.EqualTo(ToolKind.Cutter));

            FacePoint(0, 0, 3f);
            yield return new WaitForFixedUpdate();
            yield return null;
            Assert.That(Root.Tools.AimedPoint, Is.Not.Null, "The crosshair is on the attachment point.");
            Assert.That(Root.Tools.AimedPoint.WreckId, Is.EqualTo(0));
            Assert.That(Root.Tools.AimedPoint.PointIndex, Is.EqualTo(0));

            HoldPrimary(true);
            yield return WaitSeconds(0.5f);
            Assert.That(Root.Tools.IsCutting, Is.True);
            Assert.That(s.GetCutProgress(0, 0), Is.InRange(0.05, 0.99));
            yield return WaitUntil(() => s.IsPointCut(0, 0), (float)s.CutSecondsFor(0) + 2f, "the cut to finish");
            HoldPrimary(false);

            int part = s.Wrecks[0].PartChunkId(0);
            var piece = Root.Field.Get(part);
            Assert.That(piece.gameObject.activeSelf, Is.True, "The cut-off part is real debris now.");
            Assert.That(Root.Wrecks.GetAttachedPart(0, 0).activeSelf, Is.False);
            Assert.That(Root.Wrecks.GetPoint(0, 0).gameObject.activeSelf, Is.False);
            Assert.That(s.Ledger.GetLocation(part), Is.EqualTo(DebrisLocation.World));

            yield return WaitUntil(() => !piece.IsDrifting, 2f, "the part to drift away");
            Assert.That(Vector3.Distance(piece.transform.position, piece.HomeWorldPosition), Is.LessThan(0.01f));
            Assert.That(Root.TryCollectDebris(part), Is.EqualTo(CollectOutcome.Collected));
            Assert.That(s.CheckInvariants(out string problem), Is.True, problem);
        }

        [UnityTest]
        public IEnumerator LeftButton_WithCutterInHand_DoesNotGrabDebris()
        {
            yield return BuildWorld();
            Buy(UpgradeEffectKind.CutterTier);
            yield return PressToolKey(3);
            var piece = Root.Field.Get(0);
            Vector3 target = piece.transform.position;
            PlaceAndLookAt(target + target.normalized * 2f - Vector3.up * PlayerController.EyeOffset, target);
            yield return null;
            Assert.That(Root.Interactor.Target, Is.Not.Null);
            Press(new PlayerInputFrame { PrimaryPressed = true });
            yield return null;
            yield return null;
            Assert.That(Root.Session.Ledger.GetLocation(0), Is.EqualTo(DebrisLocation.World), "The button belongs to the cutter now.");
            Press(new PlayerInputFrame { InteractPressed = true });
            yield return null;
            yield return null;
            Assert.That(Root.Session.Ledger.GetLocation(0), Is.EqualTo(DebrisLocation.Carried), "E still picks up by hand.");
        }

        [UnityTest]
        public IEnumerator LastCut_WreckFallsApart_AndStaysApartAfterRestart()
        {
            yield return BuildWorld();
            var s = Root.Session;
            Buy(UpgradeEffectKind.CutterTier);
            yield return PressToolKey(3);
            var wreck = s.Wrecks[1];
            for (int p = 0; p < wreck.PointCount; p++)
            {
                var outcome = Root.TickCut(1, p, 100f);
                Assert.That(outcome, Is.EqualTo(p == wreck.PointCount - 1 ? CutOutcome.WreckDestroyed : CutOutcome.PointCut));
            }

            yield return null;
            int allWrecks = s.Wrecks.Count;
            Assert.That(Root.Wrecks.VisibleCount, Is.EqualTo(allWrecks - 1));
            Assert.That(Root.Field.Get(wreck.CoreChunkId).gameObject.activeSelf, Is.True, "The core floats free.");
            Assert.That(Root.Messages, Has.Some.Matches<GameRoot.Message>(m => m.Text.Contains("разобран")));
            int visibleDebris = Root.Field.VisibleCount;
            Assert.That(visibleDebris, Is.EqualTo(300 + wreck.ChunkCount));

            Assert.That(Root.SaveNow(), Is.True);
            DestroyWorld();
            yield return null;
            yield return BuildWorld();
            Assert.That(Root.Session.IsWreckDestroyed(1), Is.True);
            Assert.That(Root.Session.SelectedTool, Is.EqualTo(ToolKind.Cutter));
            Assert.That(Root.Wrecks.VisibleCount, Is.EqualTo(allWrecks - 1));
            Assert.That(Root.Field.VisibleCount, Is.EqualTo(visibleDebris));
            Assert.That(Root.Session.CheckInvariants(out string problem), Is.True, problem);
        }
    }
}

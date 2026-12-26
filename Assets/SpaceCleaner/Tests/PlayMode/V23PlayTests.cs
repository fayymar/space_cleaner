using System.Collections;
using NUnit.Framework;
using SpaceCleaner.Core.V2;
using SpaceCleaner.Gameplay;
using SpaceCleaner.Gameplay.V2;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>
    /// V2.3 in the real runtime: the tool-aware highlight (hover and scanner), line of sight through the hull, the Robo Hand
    /// states around a one-click pickup, and the approved hull and interior. Visual quality itself is judged on real frames
    /// (docs/art/v23), not by these tests.
    /// </summary>
    public sealed partial class V2PlayTests
    {
        private void Grant(string item)
        {
            _root.Game.Wallet.TryAdd(5_000_000_00L);
            Assert.IsTrue(_root.TryBuy(item), item);
        }

        [UnityTest]
        public IEnumerator Scanner_HighlightsOnlyWhatTheToolInHandTakes_RaresKeepTheirOwnMark_AndClearsWithTheScan()
        {
            yield return Build();
            var hud = Object.FindAnyObjectByType<V2Hud>();
            Assert.NotNull(hud);
            var g = _root.Game;
            // stand at the edge of the clear zone looking out at the field, nothing aimed at
            var eye = V2Space.FieldOrigin + new Vector3(0f, 0f, -29f);
            var up = V2Space.FieldOrigin + new Vector3(0f, 40f, -29f);
            // the near tier refreshes every 0.1 s around the camera: wait until it has filled at the new place
            float settle = Time.realtimeSinceStartup + 10f;
            while (_root.FieldView.ActiveNearCount < 200 && Time.realtimeSinceStartup < settle)
            {
                Place(eye, up);
                yield return null;
            }

            hud.ResetScanCooldown();
            hud.Scan();
            yield return null;
            yield return null;
            Assert.Greater(hud.ScanFit.Count, 0, "the hands can take something around the ship");
            foreach (int p in hud.ScanFit)
            {
                Assert.IsTrue(_root.CanTake(V2Tool.Hands, p), "only what the hands can take");
                Assert.AreEqual(V2Rare.None, g.Specs[p].Rare, "rare finds keep their own markers");
                Assert.AreEqual(V2SizeClass.Small, g.Ledger.SizeOf(p));
            }

            Assert.Greater(_root.FieldView.LitCount, 0, "near objects are tinted");
            foreach (int rare in hud.ScanMarks)
            {
                Assert.AreNotEqual(V2Rare.None, g.Specs[rare].Rare);
                Assert.IsFalse(_root.FieldView.IsLit(rare), "a rare find is never tinted like ordinary debris");
            }

            // the net with its power upgrade in hand: medium objects join, large ones stay unmarked
            Grant("net");
            Grant("net_power");
            _root.SelectTool(V2Tool.Net);
            yield return null;
            yield return null;
            Assert.Greater(hud.ScanFit.Count, 0);
            foreach (int p in hud.ScanFit)
            {
                Assert.LessOrEqual(g.Ledger.SizeOf(p), V2SizeClass.Medium, "nothing the net cannot take is shown as available");
            }

            // the highlight ends with the scan
            Time.timeScale = 10f;
            yield return Until(() => hud.ScanShowing <= 0f, 10f, "the scan to end");
            Time.timeScale = 1f;
            yield return null;
            Assert.AreEqual(0, hud.ScanFit.Count);
            Assert.AreEqual(0, _root.FieldView.LitCount, "no tint left after the scan");
        }

        [UnityTest]
        public IEnumerator Hover_TintsAnObjectOnlyWhenTheToolInHandCanTakeIt()
        {
            yield return Build();
            var g = _root.Game;
            int small = Nearest(id => g.Ledger.SizeOf(id) == V2SizeClass.Small && g.Specs[id].Rare == V2Rare.None);
            yield return AimAt(small, 2f);
            Assert.AreEqual(small, _root.AimPiece);
            Assert.IsTrue(_root.FieldView.IsLit(small), "the hands can take it: a soft tint");
            int medium = Nearest(id => g.Ledger.SizeOf(id) == V2SizeClass.Medium && g.Specs[id].Rare == V2Rare.None);
            yield return AimAt(medium, 2f);
            Assert.IsFalse(_root.FieldView.IsLit(medium), "too big for the hands: no tint");
        }

        [UnityTest]
        public IEnumerator LineOfSight_IsBlockedByTheHullAndTheHall_AndClearFromTheAirlock()
        {
            yield return Build();
            var hallCentre = V2Space.ShipPosition + new Vector3(0f, 2f, V2WorldBuilder.HallMidZ);
            var outside = V2Space.FieldOrigin + new Vector3(0f, 0f, 40f); // aft, beyond the hull
            Assert.IsFalse(_root.LineOfSight(hallCentre, outside), "no tool reaches through the ship");
            Assert.IsFalse(_root.LineOfSight(outside, hallCentre), "nor from outside into it");
            var airlock = V2Space.AirlockPosition + new Vector3(0f, 0.3f, -1.5f);
            Assert.IsTrue(_root.LineOfSight(airlock, airlock + new Vector3(0f, 0f, -20f)), "free view from the airlock into the field");
        }

        [UnityTest]
        public IEnumerator RoboHand_OneClickPerObject_GrabAnimationNeverBlocksTheNextPickup()
        {
            yield return Build();
            var vm = Object.FindAnyObjectByType<ToolViewModel>();
            Assert.NotNull(vm);
            var g = _root.Game;
            int grabs0 = vm.GrabCount;
            int taken = 0;
            for (int k = 0; k < 3; k++)
            {
                int piece = Nearest(id => g.Ledger.SizeOf(id) == V2SizeClass.Small);
                yield return AimAt(piece, 1.6f);
                Assert.IsTrue(_root.HandClick(), "click " + k + " takes its object");
                taken++;
                Assert.AreEqual(taken, _root.BackpackCount, "one click, one object, instantly");
                float cd = (float)g.Stats[V2Stat.HandCooldownSec];
                float until = Time.realtimeSinceStartup + cd + 0.05f;
                while (Time.realtimeSinceStartup < until)
                {
                    yield return null; // only the tool's own cooldown, never the 0.9 s animation, gates the next click
                }
            }

            Assert.AreEqual(grabs0 + 3, vm.GrabCount, "one grab animation per real pickup");
            yield return Until(() => vm.CurrentAction != ToolViewModel.HandAction.Grab, 3f, "the grab animation to finish");
        }

        [UnityTest]
        public IEnumerator Gloves_RestingPose_ShowsTheBackOfTheHand_FingersNotHooked()
        {
            yield return Build();
            // V2.4.3 owner feedback: the V1 suit gloves are seen from the back (~65-80 deg), not from the thumb side
            Assert.That(Mathf.Abs(ToolViewModel.RightIdleEuler.z), Is.InRange(62f, 82f));
            Assert.That(Mathf.Abs(ToolViewModel.LeftIdleEuler.z), Is.InRange(62f, 82f));
            Assert.That(ToolViewModel.IdleExtraCurl, Is.LessThanOrEqualTo(5f), "fingers rest, they do not hook");
            Place(V2Space.FieldOrigin + new Vector3(0f, 0f, -29f), V2Space.FieldOrigin + new Vector3(0f, 40f, -29f));
            var vm = Object.FindAnyObjectByType<ToolViewModel>();
            yield return Until(() => vm.CurrentAction == ToolViewModel.HandAction.Idle, 3f, "the hands at rest in space");
        }

        [UnityTest]
        public IEnumerator V22Run_ContinuesWithItsOwnLayout_ItsFileIsNeverWritten_AndNewGameUsesTheLayers()
        {
            // a V2.2 run on disk, exactly as V2.2 wrote it (schema 2003, layout 1, some debris already burned)
            var old = new V2Game(V2WorldConfig.For(V2WorldConfig.LegacyVersion, 77UL, V2WorldConfig.DefaultRareCount)) { LayoutVersion = 1 };
            var burn = new System.Collections.Generic.List<int>();
            for (int id = 0; id < 30; id++)
            {
                if (old.Ledger.TryPickUp(id, 1))
                {
                    burn.Add(id);
                }
            }

            old.DeliverAll(burn, 1);
            var data = old.CaptureSave();
            data.SchemaVersion = V2SaveData.Schema2003;
            data.BalanceVersion = "v2.2.0";
            string v22 = System.IO.Path.Combine(_dir, V2SaveStore.V22FileName);
            System.IO.File.WriteAllBytes(v22, V2SaveCodec.Encode(data));
            byte[] before = System.IO.File.ReadAllBytes(v22);

            yield return Build();
            Assert.IsTrue(_root.ContinuedFromEarlier, "the V2.2 run continues");
            Assert.AreEqual(1, _root.Game.LayoutVersion, "with its own layout: no debris moves");
            Assert.AreEqual(old.Ledger.BurnedOriginals, _root.Game.Ledger.BurnedOriginals);
            Assert.IsTrue(_root.Save());
            Assert.IsTrue(System.IO.File.Exists(System.IO.Path.Combine(_dir, V2SaveStore.DefaultFileName)), "saved to the V2.4 profile");
            CollectionAssert.AreEqual(before, System.IO.File.ReadAllBytes(v22), "the V2.2 file is byte for byte unchanged");

            _root.StartFreshRun();
            yield return null;
            Assert.AreEqual(V2FieldConfig.CurrentLayoutVersion, _root.Game.LayoutVersion, "a new game uses the V2.3 layers");
            Assert.IsNotNull(_root.Field.LayerOf);
            CollectionAssert.AreEqual(before, System.IO.File.ReadAllBytes(v22), "still unchanged");
        }

        [UnityTest]
        public IEnumerator Credits_ListEveryShippedApprovedAsset_AndOpenFromThePauseMenu()
        {
            yield return Build();
            var shipped = CreditsCatalog.Shipped(CreditsCatalog.ShippedOverlay());
            if (!V23ShipArt.KitInterior)
            {
                Assert.Ignore("the approved V2.3 payload is local (git-ignored)");
            }

            foreach (string id in new[] { "V23S", "V23I", "V23F" })
            {
                Assert.IsTrue(shipped.Exists(it => it.Id == id), id + " is credited in the build (CC BY)");
            }

            var hud = Object.FindAnyObjectByType<V2Hud>();
            _root.SetPaused(true);
            hud.OpenCredits();
            yield return null;
            yield return null;
            Assert.IsTrue(hud.CreditsOpen);
            Assert.GreaterOrEqual(hud.CreditsEntryCount, 3);
            _root.SetPaused(false);
        }

        [UnityTest]
        public IEnumerator ApprovedHull_IsCulledFromInside_AndTheHallFromOutside()
        {
            yield return Build();
            var ship = _root.transform.root.Find("MotherShip");
            var culling = ship != null ? ship.GetComponent<ExteriorCulling>() : null;
            if (culling == null || !V23ShipArt.KitInterior)
            {
                Assert.Ignore("the approved ship / interior payload is local (git-ignored): build it with Tools/ExternalAssets/wave_v23.json");
            }

            Assert.Greater(culling.InteriorRendererCount, 0, "the hall is drawn only from inside");
            Place(V2WorldBuilder.SpawnLocal + new Vector3(0f, 0.6f, 0f), V2WorldBuilder.SpawnLocal + new Vector3(0f, 0.6f, 3f));
            yield return null;
            yield return null;
            Assert.IsTrue(culling.CameraInside);
            Place(V2Space.FieldOrigin + new Vector3(-25f, 4f, -10f), V2Space.FieldOrigin);
            yield return null;
            yield return null;
            Assert.IsFalse(culling.CameraInside);
        }
    }
}

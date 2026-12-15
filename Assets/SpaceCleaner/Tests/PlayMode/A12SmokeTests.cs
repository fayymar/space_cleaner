using System.Collections;
using System.IO;
using NUnit.Framework;
using SpaceCleaner.Core;
using SpaceCleaner.Gameplay;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>A12 in a running world: debris reachability, highlight, hatch, new-game dialog, helmet HUD, old saves.</summary>
    public class A12SmokeTests : PrototypeWorldFixture
    {
        private Vector3 SectorCentre(int sector)
        {
            var c = Root.Session.GetSectorCenter(sector);
            return new Vector3(c.X, c.Y, c.Z);
        }

        private void FloatAt(Vector3 position)
        {
            Root.Player.Teleport(position, 0f, 0f);
            Root.Session.Oxygen.FillToMax();
        }

        // ------------------------------------------------------------------ debris

        [UnityTest]
        public IEnumerator StreamedDebris_EveryWorldPieceNearby_IsARealGrabbableObject()
        {
            yield return BuildWorld();
            var s = Root.Session;
            Root.DebugUnlockAllSectors();
            FloatAt(SectorCentre(1) + new Vector3(0f, 0f, -20f));
            Root.Streamer.StreamNow();
            yield return null;
            yield return null;

            Vector3 viewer = Root.Player.Head.position;
            var layout = s.GetSectorLayout(1);
            int checkedPieces = 0;

            // M14: the interactive radius follows the piece budget in dense clusters; inside it, no ghosts
            float interactive = Root.Streamer.InteractiveReach;
            Assert.That(interactive, Is.GreaterThan(12f), "even in a dense cluster the player has real objects around");
            Assert.That(Root.Streamer.ActivePieceCount, Is.LessThanOrEqualTo(Root.Streamer.MaxActivePieces));
            for (int id = layout.FirstId; id < layout.FirstWreckPartId; id++)
            {
                if (s.Ledger.GetLocation(id) != DebrisLocation.World)
                {
                    continue;
                }

                var spawn = s.GetSpawn(id);
                Vector3 pos = new Vector3(spawn.Position.X, spawn.Position.Y, spawn.Position.Z);
                // a piece at distance d is in a chunk whose centre is at most d + half the chunk's diagonal away
                if (Vector3.Distance(pos, viewer) + layout.ChunkEdge(layout.ChunkOfId(id)) * 0.8660254f >= interactive)
                {
                    continue;
                }

                // inside the near ring every piece is an object: no far-only "ghost" that never becomes grabbable
                var piece = Root.Streamer.Get(id);
                Assert.That(piece, Is.Not.Null, "piece " + id + " near the player has no object");
                var col = piece.GetComponent<SphereCollider>();
                Assert.That(col.enabled && col.isTrigger, Is.True);
                var mesh = piece.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(col.radius, Is.GreaterThanOrEqualTo(DebrisCluster.MeshRadius(mesh) - 1e-4f), "the grab sphere covers the model");
                var cluster = piece.transform.Find(DebrisCluster.ChildName);
                if (cluster != null)
                {
                    foreach (Transform f in cluster)
                    {
                        if (!f.gameObject.activeSelf)
                        {
                            continue;
                        }

                        var fm = f.GetComponent<MeshFilter>().sharedMesh;
                        float reach = f.localPosition.magnitude + f.localScale.x * DebrisCluster.MeshRadius(fm);
                        Assert.That(reach, Is.LessThanOrEqualTo(col.radius + 1e-3f), "fragment of " + id + " outside the grab sphere");
                    }
                }

                checkedPieces++;
            }

            Assert.That(checkedPieces, Is.GreaterThan(10));
        }

        [UnityTest]
        public IEnumerator AimingAtAFragment_TargetsItsPiece_AndCollectingRemovesEverything()
        {
            yield return BuildWorld();
            var s = Root.Session;
            s.Wallet.TryAdd(ResourceKind.Credits, 1_000_000);
            Root.Session.DebugCompleteAllResearch(); // M12: big holds are researched in the lab first
            while (Root.TryBuyBranch(UpgradeEffectKind.InventoryCapacity) == PurchaseOutcome.Purchased)
            {
            }

            DebrisPiece target = null;
            Transform fragment = null;
            foreach (var p in Root.Field.Pieces)
            {
                if (p != null && p.gameObject.activeSelf && s.Ledger.GetLocation(p.DebrisId) == DebrisLocation.World)
                {
                    var cluster = p.transform.Find(DebrisCluster.ChildName);
                    if (cluster != null && cluster.childCount > 0 && cluster.GetChild(0).gameObject.activeSelf)
                    {
                        target = p;
                        fragment = cluster.GetChild(0);
                        break;
                    }
                }
            }

            if (target == null)
            {
                Assert.Ignore("No art library in this run: pieces have no fragments.");
            }

            // look at the fragment from 2.5 m: the crosshair must find the piece it belongs to
            Vector3 aim = fragment.position;
            Vector3 dir = (aim - target.transform.position).normalized;
            Vector3 body = aim + dir * 2.5f - Vector3.up * PlayerController.EyeOffset;
            PlaceAndLookAt(body, aim);
            s.Oxygen.FillToMax();
            yield return null;
            yield return null;
            Assert.That(Root.Interactor.Target, Is.SameAs(target), "aiming at a fragment targets its piece");
            var info = AimAdvisor.Evaluate(Root);
            Assert.That(info.State, Is.EqualTo(AimState.Available));
            Assert.That(info.Key, Is.EqualTo("E"));

            Assert.That(Root.TryCollectDebris(target.DebrisId), Is.EqualTo(CollectOutcome.Collected));
            yield return WaitSeconds(Root.Config.CollectFlightSeconds + 0.3f);
            Assert.That(target.gameObject.activeSelf, Is.False, "the piece and its fragments are gone");
            Assert.That(fragment.gameObject.activeInHierarchy, Is.False);
            yield return null;
            Assert.That(Root.Highlighter.HighlightedIds, Has.No.Member(target.DebrisId), "no highlight on collected debris");
        }

        [UnityTest]
        public IEnumerator FarDebris_ExplainsFlyCloser_AndFullHoldExplainsWhy()
        {
            yield return BuildWorld();
            var s = Root.Session;
            DebrisPiece piece = null;
            foreach (var p in Root.Field.Pieces)
            {
                if (p != null && p.gameObject.activeSelf && s.Ledger.GetLocation(p.DebrisId) == DebrisLocation.World)
                {
                    piece = p;
                    break;
                }
            }

            Assert.That(piece, Is.Not.Null);
            Vector3 aim = piece.transform.position;
            PlaceAndLookAt(aim + new Vector3(0f, 0f, -14f) - Vector3.up * PlayerController.EyeOffset, aim);
            s.Oxygen.FillToMax();
            yield return null;
            yield return null;
            var info = AimAdvisor.Evaluate(Root);
            if (info.Target == AimTarget.Debris)
            {
                Assert.That(info.State, Is.EqualTo(AimState.Info));
                Assert.That(info.Reason, Is.EqualTo(UiText.AimFlyCloser));
            }

            // fill the hold, then look at it from close by: the reason is the cargo hold
            PlaceAndLookAt(aim + new Vector3(0f, 0f, -2.5f) - Vector3.up * PlayerController.EyeOffset, aim);
            int id = 0;
            while (!s.Inventory.IsFull && id < s.Ledger.Count)
            {
                if (id != piece.DebrisId)
                {
                    s.TryCollect(id);
                }

                id++;
            }

            yield return null;
            yield return null;
            if (Root.Interactor.Target is DebrisPiece aimed && !s.Inventory.CanFit(s.Ledger.GetUnits(aimed.DebrisId)))
            {
                info = AimAdvisor.Evaluate(Root);
                Assert.That(info.State, Is.EqualTo(AimState.Blocked));
                Assert.That(info.Reason, Is.EqualTo(UiText.AimNoRoom).Or.EqualTo(UiText.AimTooHeavy));
            }
        }

        [UnityTest]
        public IEnumerator Highlight_OnlyOnRealWorldDebris_AndOffWhenDisabled()
        {
            yield return BuildWorld();
            var s = Root.Session;
            Root.DebugUnlockAllSectors();
            FloatAt(SectorCentre(1) + new Vector3(0f, 0f, -60f));
            Root.Streamer.StreamNow();
            yield return null;
            yield return null;
            yield return null;
            var hl = Root.Highlighter;
            Assert.That(hl, Is.Not.Null);
            if (!hl.Ready)
            {
                Assert.Ignore("No highlight materials (art library not built).");
            }

            Assert.That(hl.RimCount + hl.HaloCount, Is.GreaterThan(0), "debris in front of the player is highlighted");
            foreach (int id in hl.HighlightedIds)
            {
                Assert.That(s.Ledger.GetLocation(id), Is.EqualTo(DebrisLocation.World), "only debris still in the world");
            }

            GameSettings.DebrisHighlight = false;
            yield return null;
            Assert.That(hl.RimCount + hl.HaloCount, Is.EqualTo(0));
            GameSettings.DebrisHighlight = true;
        }

        [UnityTest]
        public IEnumerator CleanedLandingZone_LeavesNoDebrisLookingObjects()
        {
            yield return BuildWorld();
            var s = Root.Session;
            s.Wallet.TryAdd(ResourceKind.Credits, 1_000_000);
            Root.Session.DebugCompleteAllResearch(); // M12: big holds are researched in the lab first
            while (Root.TryBuyBranch(UpgradeEffectKind.InventoryCapacity) == PurchaseOutcome.Purchased)
            {
            }

            // collect and burn every loose piece of the landing zone (wreck parts stay on their wrecks)
            for (int guard = 0; guard < 200; guard++)
            {
                bool any = false;
                foreach (var p in Root.Field.Pieces)
                {
                    if (p != null && s.SectorOf(p.DebrisId) == 0 && s.Ledger.GetLocation(p.DebrisId) == DebrisLocation.World)
                    {
                        any = true;
                        if (Root.TryCollectDebris(p.DebrisId) != CollectOutcome.Collected)
                        {
                            break;
                        }
                    }
                }

                if (s.Inventory.UsedUnits > 0)
                {
                    Assert.That(Root.RecycleCarried().Success, Is.True);
                }

                if (!any)
                {
                    break;
                }
            }

            yield return WaitSeconds(Root.Config.CollectFlightSeconds + 0.3f);
            foreach (var p in Root.Field.Pieces)
            {
                if (p != null && s.SectorOf(p.DebrisId) == 0 && s.Ledger.GetLocation(p.DebrisId) != DebrisLocation.Attached)
                {
                    Assert.That(p.gameObject.activeSelf, Is.False, "piece " + p.DebrisId + " still floats after cleaning");
                }
            }

            Assert.That(s.CheckInvariants(out string problem), Is.True, problem);
        }

        // ------------------------------------------------------------------ new game dialog

        [UnityTest]
        public IEnumerator NewGame_WithASave_AsksFirst_EscCancelsWithoutLosingTheSave()
        {
            yield return BuildWorld();
            var s = Root.Session;
            s.Wallet.TryAdd(ResourceKind.Credits, 1234);
            Assert.That(Root.SaveNow(), Is.True);
            Assert.That(File.Exists(Root.SavePath), Is.True);
            Root.SetPaused(true);
            Root.RequestNewGame();
            Assert.That(Root.NewGameConfirmOpen, Is.True, "a save exists: ask first");
            Press(new PlayerInputFrame { PausePressed = true });
            yield return null;
            yield return null;
            Assert.That(Root.NewGameConfirmOpen, Is.False, "Esc cancels");
            Assert.That(Root.IsPaused, Is.True, "Esc closed only the dialog");
            Assert.That(File.Exists(Root.SavePath), Is.True, "the save is untouched");
            Assert.That(Root.Session.Wallet.Credits, Is.EqualTo(1234));

            Root.RequestNewGame();
            Root.ConfirmNewGame();
            yield return null;
            Assert.That(Root.NewGameConfirmOpen, Is.False);
            Assert.That(Root.Session.Wallet.Credits, Is.EqualTo(0), "confirmed: a new game");
            Assert.That(Root.IsPaused, Is.False);
        }

        // ------------------------------------------------------------------ old saves

        [UnityTest]
        public IEnumerator OldSavePose_InsideTheOldDockedCabin_IsRescued()
        {
            yield return BuildWorld(autopilotSeconds: 0.5f);
            Root.Config.SetAutopilotSecondsPerKm(0f);
            Assert.That(Root.StartAutopilot(CapsuleLocation.MotherShip), Is.True);
            yield return WaitUntil(() => !Root.IsTraveling, 10f, "docking");
            var ship = Root.Ship.transform;
            // the cabin's back end of the pre-A12 docking pose (capsule window away from the ship)
            Vector3 oldCabinPoint = ship.TransformPoint(PrototypeWorldBuilder.LegacyShipDockLocal + new Vector3(0.5f, -0.3f, -2.2f));
            Assert.That(Root.PoseNeedsRescue(oldCabinPoint), Is.True, "a pose inside the old cabin is moved to the spawn point");
            Assert.That(Root.PoseNeedsRescue(Root.SpawnPoint.position), Is.False, "the new cabin is fine");
            Assert.That(Root.PoseNeedsRescue(Root.Ship.HallCenter.position), Is.False, "the ship hall is fine");
        }

        // ------------------------------------------------------------------ helmet HUD

        [UnityTest]
        public IEnumerator HelmetHud_ShowsLiveData_WarningsAndHides()
        {
            yield return BuildWorld();
            var s = Root.Session;
            var hud = Object.FindAnyObjectByType<HudView>().Canvas;
            Assert.That(hud, Is.Not.Null);
            FloatAt(Root.FieldDock.position + new Vector3(0f, 0f, -30f));
            s.Wallet.TryAdd(ResourceKind.Fuel, 125_000);
            s.Oxygen.SetCurrent(s.Oxygen.Capacity * 0.05);
            yield return null;
            yield return null;
            Assert.That(hud.ContentVisible, Is.True);
            var warning = Find<Text>("O2Warning");
            Assert.That(warning.enabled, Is.True, "critical oxygen: return to the capsule");
            Assert.That(warning.text, Is.EqualTo(UiText.HudReturnToCapsule));
            // M14.1: the owner's mock-up replaced the arc with a horizontal segmented bar bottom-left
            Assert.That(Find<SegmentedBarGauge>("O2Bar").Fill, Is.EqualTo(HudPalette.WarningRed), "critical oxygen turns the bar red");
            StringAssert.Contains("125", Find<Text>("Fuel/Value").text, "big numbers are formatted, not cut");

            // a full hold says so
            int id = 0;
            while (!s.Inventory.IsFull && id < s.Ledger.Count)
            {
                s.TryCollect(id++);
            }

            yield return null;
            if (s.Inventory.IsFull)
            {
                Assert.That(Find<Text>("Cargo/Full").enabled, Is.True);
            }

            // F2 hides everything, again shows it
            Press(new PlayerInputFrame { HideHudPressed = true });
            yield return null;
            yield return null;
            Assert.That(hud.ContentVisible, Is.False);
            Press(new PlayerInputFrame { HideHudPressed = true });
            yield return null;
            yield return null;
            Assert.That(hud.ContentVisible, Is.True);

            // hints off: the critical warning stays
            GameSettings.HudHints = false;
            yield return null;
            Assert.That(Find<Text>("O2Warning").enabled, Is.True);
            GameSettings.HudHints = true;
        }

        private static T Find<T>(string path) where T : Component
        {
            var all = Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            string last = path.Contains("/") ? path.Substring(path.LastIndexOf('/') + 1) : path;
            string parent = path.Contains("/") ? path.Substring(0, path.LastIndexOf('/')) : null;
            foreach (var c in all)
            {
                if (c.name == last && (parent == null || (c.transform.parent != null && c.transform.parent.name == parent)))
                {
                    return c;
                }
            }

            Assert.Fail("HUD element not found: " + path);
            return null;
        }
    }
}

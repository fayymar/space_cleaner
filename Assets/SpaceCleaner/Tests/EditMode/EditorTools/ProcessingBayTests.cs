using System.Collections.Generic;
using NUnit.Framework;
using SpaceCleaner.Core;
using SpaceCleaner.Gameplay;
using UnityEngine;

namespace SpaceCleaner.Tests.EditorTools
{
    /// <summary>
    /// Full pass D (owner requirement 6, AI review): the processing bay follows the installed modules exactly, a
    /// re-install (load, new game, capture) never duplicates equipment, the slots are fixed and apart, and the QA
    /// overrides (bay module count, stage kits) have no effect outside QA mode.
    /// </summary>
    public class ProcessingBayTests
    {
        [TearDown]
        public void Reset()
        {
            QaOverrides.ResetAll();
            QaOverrides.Active = false;
        }

        [Test]
        public void QaOverrides_AreIgnoredInNormalPlay()
        {
            QaOverrides.Active = false;
            ProcessingBayView.ForcedCount = 4;
            CapsuleStageArt.ForcedStage = 3;
            ShipStageArt.ForcedStage = 2;
            Assert.AreEqual(-1, ProcessingBayView.ForcedCount, "bay follows the game outside QA mode");
            Assert.AreEqual(0, CapsuleStageArt.ForcedStage, "capsule stage follows the game outside QA mode");
            Assert.AreEqual(0, ShipStageArt.ForcedStage, "ship stage follows the game outside QA mode");

            QaOverrides.Active = true;
            Assert.AreEqual(4, ProcessingBayView.ForcedCount);
            Assert.AreEqual(3, CapsuleStageArt.ForcedStage);
            Assert.AreEqual(2, ShipStageArt.ForcedStage);

            QaOverrides.ResetAll();
            Assert.AreEqual(-1, ProcessingBayView.ForcedCount);
            Assert.AreEqual(0, CapsuleStageArt.ForcedStage);
        }

        [Test]
        public void ProductionCode_DoesNotSwitchQaModeOn()
        {
            // only the capture driver (started by -sc-capture) may enable the overrides
            var root = System.IO.Path.Combine(Application.dataPath, "SpaceCleaner", "Scripts", "Runtime");
            foreach (var file in System.IO.Directory.GetFiles(root, "*.cs", System.IO.SearchOption.AllDirectories))
            {
                if (System.IO.Path.GetFileName(file) == "ArtCaptureDriver.cs")
                {
                    continue;
                }

                StringAssert.DoesNotContain("QaOverrides.Active = true", System.IO.File.ReadAllText(file), file);
            }
        }

        [Test]
        public void Slots_AreFixed_AndApart()
        {
            for (int a = 0; a < 9; a++)
            {
                for (int b = a + 1; b < 9; b++)
                {
                    Assert.Greater(Vector3.Distance(ProcessingBayView.SlotPosition(a), ProcessingBayView.SlotPosition(b)), 5f,
                        "slots " + a + " and " + b);
                }
            }

            Assert.GreaterOrEqual(ProcessingModuleCatalog.CreateDefaults().Modules.Count, 1);
            Assert.LessOrEqual(ProcessingModuleCatalog.CreateDefaults().Modules.Count, 9, "one fixed slot per module");
        }

        [Test]
        public void Bay_ShowsExactlyTheInstalledModules_AndReinstallDoesNotDuplicate()
        {
            Assume.That(ExternalArtOverlay.ActiveExtra(ProcessingBayView.DeckRole), Is.Not.Null,
                "needs the local external-art payload (Space Cleaner > Art > Build External Overlay)");
            var catalog = ProcessingModuleCatalog.CreateDefaults();
            var installed = new HashSet<string>();
            var ship = new GameObject("ShipProbe");
            try
            {
                var bay = ProcessingBayView.Install(ship.transform, catalog, installed.Contains);
                Assert.IsNotNull(bay);
                Assert.AreEqual(System.Math.Min(9, catalog.Modules.Count), bay.SlotCount);
                Assert.AreEqual(0, bay.ShownCount, "new game: nothing installed, nothing shown");

                installed.Add(catalog.Modules[0].Id);
                installed.Add(catalog.Modules[catalog.Modules.Count - 1].Id);
                bay.Refresh();
                Assert.AreEqual(2, bay.ShownCount, "purchase shows exactly the bought equipment");

                // a load / new game re-installs: same view, no second bay, state from the new source
                var loaded = new HashSet<string> { catalog.Modules[1].Id };
                var again = ProcessingBayView.Install(ship.transform, catalog, loaded.Contains);
                Assert.AreSame(bay, again, "install is idempotent");
                Assert.AreEqual(1, ship.GetComponentsInChildren<ProcessingBayView>(true).Length, "one bay");
                Assert.AreEqual(1, again.ShownCount, "restored from the loaded state");

                // a QA override set by mistake does nothing in normal play
                ProcessingBayView.ForcedCount = 9;
                again.Refresh();
                Assert.AreEqual(1, again.ShownCount);
                Assert.IsEmpty(ship.GetComponentsInChildren<Collider>(true), "visual only: no invisible obstacles");
            }
            finally
            {
                Object.DestroyImmediate(ship);
            }
        }
    }
}

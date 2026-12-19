using NUnit.Framework;
using SpaceCleaner.Gameplay;
using UnityEngine;

namespace SpaceCleaner.Tests.EditorTools
{
    /// <summary>
    /// Art Delivery V1 wave C: capsule development stage kits (Tools/AssetFactory/generators/c_capsule_stages.py).
    /// The kits exist with LODs and within budget, stay out of the docking tube / hatch side / window / back plane, carry
    /// no colliders, and the view shows exactly one kit for the stage (none at stage I).
    /// </summary>
    public class ArtV1CapsuleStageTests
    {
        [SetUp]
        public void QaOn() => QaOverrides.Active = true;   // the stage override is a QA tool (full pass D)

        [TearDown]
        public void Reset()
        {
            QaOverrides.ResetAll();
            QaOverrides.Active = false;
        }

        private static ArtLibrary Library()
        {
            ArtLibrary.ResetActive();
            var art = ArtLibrary.Active;
            Assert.IsNotNull(art, "Resources/SpaceCleanerArt missing (Space Cleaner > Art > Rebuild Art Library)");
            return art;
        }

        [Test]
        public void StageKits_ExistWithLods_AndStayWithinBudget()
        {
            var art = Library();
            int previous = 0;
            for (int stage = 2; stage <= 4; stage++)
            {
                var family = art.Find(CapsuleStageArt.KitRole(stage));
                Assert.IsNotNull(family, CapsuleStageArt.KitRole(stage));
                var lods = family.Variants[0].Lods;
                Assert.GreaterOrEqual(lods.Length, 3, "LOD chain of stage " + stage);
                int tris = lods[0].triangles.Length / 3;
                Assert.Less(tris, 40000, "stage " + stage + " LOD0 triangles");
                Assert.Less(lods[lods.Length - 1].triangles.Length / 3, tris / 3, "last LOD of stage " + stage);
                Assert.Greater(tris, previous, "kits are cumulative: stage " + stage + " adds modules");
                previous = tris;
            }
        }

        /// <summary>Same volumes as Tools/AssetFactory/render_capsule_stages.py (capsule-local, Unity).</summary>
        [Test]
        public void StageKits_StayOutOfDockingTube_HatchSide_Window_AndBackPlane()
        {
            var art = Library();
            var keepOut = new (string name, Bounds box)[]
            {
                ("hatch side / side-on docking tube", MinMax(new Vector3(1.6f, -3f, -3.3f), new Vector3(12f, 3.5f, 3.5f))),
                ("front window", MinMax(new Vector3(-1.3f, -0.5f, 3f), new Vector3(1.3f, 1.2f, 6f))),
                ("behind the docking plane", MinMax(new Vector3(-12f, -12f, -12f), new Vector3(12f, 12f, -3.235f))),
            };
            for (int stage = 2; stage <= 4; stage++)
            {
                foreach (var v in art.Find(CapsuleStageArt.KitRole(stage)).Variants[0].Lods[0].vertices)
                {
                    foreach (var (name, box) in keepOut)
                    {
                        Assert.IsFalse(box.Contains(v), "stage " + stage + " vertex " + v.ToString("F3") + " in " + name);
                    }
                }
            }
        }

        [Test]
        public void View_ShowsOneKitPerStage_NoneAtStageI_AndAddsNoColliders()
        {
            Library();
            var capsule = new GameObject("CapsuleProbe");
            try
            {
                new GameObject(ArtDressing.ArtChildName).transform.SetParent(capsule.transform, false);
                var view = CapsuleStageArt.Install(capsule.transform, null);
                Assert.IsNotNull(view);
                Assert.AreSame(view, CapsuleStageArt.Install(capsule.transform, null), "install is idempotent");
                Assert.AreEqual(1, view.ShownStage, "no session: the bare capsule");
                Assert.IsEmpty(capsule.GetComponentsInChildren<Collider>(true), "the kits are visual only");
                for (int stage = 1; stage <= 4; stage++)
                {
                    CapsuleStageArt.ForcedStage = stage;
                    view.Refresh();
                    Assert.AreEqual(stage, view.ShownStage);
                    int active = 0;
                    foreach (Transform kit in view.transform)
                    {
                        if (kit.gameObject.activeSelf)
                        {
                            active++;
                            Assert.AreEqual(CapsuleStageArt.KitRole(stage).Replace(':', '_'), kit.name);
                        }
                    }

                    Assert.AreEqual(stage == 1 ? 0 : 1, active, "stage " + stage);
                }
            }
            finally
            {
                Object.DestroyImmediate(capsule);
            }
        }

        private static Bounds MinMax(Vector3 min, Vector3 max)
        {
            var b = new Bounds();
            b.SetMinMax(min, max);
            return b;
        }
    }
}

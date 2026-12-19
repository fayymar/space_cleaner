using NUnit.Framework;
using SpaceCleaner.Core;
using SpaceCleaner.Gameplay;
using UnityEngine;

namespace SpaceCleaner.Tests.EditorTools
{
    /// <summary>
    /// Full pass C, M22: the walkable escape pod "Kestrel-4". Same cabin box as the player's capsule, the side hatch torn
    /// open (a body fits through), the window still closed, no gravity, air and lights off until repaired, every repair
    /// panel and find inside the cabin and interactable.
    /// </summary>
    public class ExplorationPodTests
    {
        private GameObject _root;
        private ExplorationSiteView.PodState _pod;
        private SiteDefinition _site;

        [SetUp]
        public void Build()
        {
            _site = ExplorationCatalog.CreateDefaults().FindSite("site_kestrel_pod");
            Assert.IsNotNull(_site);
            _root = new GameObject(_site.Id);
            _pod = ExplorationPodBuilder.Build(_site, _root.transform);
            Physics.SyncTransforms();
        }

        [TearDown]
        public void Clean() => Object.DestroyImmediate(_root);

        private static Vector3 Cabin(float x, float y, float z) => new Vector3(x, y, z);

        [Test]
        public void Hatch_IsOpen_AndTheRestOfTheCabinIsClosed()
        {
            float w = PrototypeWorldBuilder.CabinHalfWidth;
            float doorZ = (CapsuleHatch.DoorZMin + CapsuleHatch.DoorZMax) * 0.5f;
            float doorY = (PrototypeWorldBuilder.CabinFloorY + CapsuleHatch.DoorYMax) * 0.5f;
            // through the torn hatch: nothing in the way
            Assert.IsFalse(Physics.Raycast(Cabin(w + 2f, doorY, doorZ), Vector3.left, 2.5f), "a body must fit through the hatch");
            Assert.IsFalse(Physics.CheckSphere(Cabin(w + 0.1f, doorY, doorZ), 0.4f), "hatch opening wider than a suited body");
            // elsewhere the right wall, the window and the back are solid
            Assert.IsTrue(Physics.Raycast(Cabin(w + 2f, doorY, 2.2f), Vector3.left, 2.5f), "right wall ahead of the hatch");
            Assert.IsTrue(Physics.Raycast(Cabin(w + 2f, doorY, -2.4f), Vector3.left, 2.5f), "right wall behind the hatch");
            Assert.IsTrue(Physics.Raycast(Cabin(0f, 0.3f, 5f), Vector3.back, 3f), "front window still closed");
            Assert.IsTrue(Physics.Raycast(Cabin(0f, 0.3f, -5f), Vector3.forward, 3f), "back wall");
        }

        [Test]
        public void Systems_StartOff_NoGravity()
        {
            Assert.IsNotNull(_pod.Air, "air volume");
            Assert.IsFalse(_pod.Air.enabled, "no air before the pressure repair");
            Assert.AreEqual(2, _pod.Emergency.Count);
            foreach (var l in _pod.Emergency)
            {
                Assert.IsFalse(l.enabled, "emergency light off before power");
            }

            foreach (var l in _pod.Cabin)
            {
                Assert.IsFalse(l.enabled, "cabin light off before the lights repair");
            }

            Assert.IsEmpty(_root.GetComponentsInChildren<GravityZone>(true), "the pod is weightless inside");
        }

        [Test]
        public void EveryRepairAndFind_IsInsideTheCabin_AndInteractable()
        {
            var air = _pod.Air;
            int repairs = 0, finds = 0;
            foreach (var si in _root.GetComponentsInChildren<SiteInteractable>(true))
            {
                Assert.IsTrue(air.Contains(si.transform.position), si.name + " must be inside the cabin");
                Assert.IsNotNull(si.GetComponent<Collider>(), si.name + " needs a collider for the interaction ray");
                if (si.FindId != null)
                {
                    finds++;
                }
                else
                {
                    repairs++;
                }
            }

            Assert.AreEqual(_site.Repairs.Count, repairs, "one panel per repairable system");
            Assert.AreEqual(_site.Finds.Count, finds, "one object per find");
        }

        /// <summary>
        /// Full pass D (AI review): several finds of one kind used to be placed at one point. A site with 5 story items
        /// and 9 lockers must give every find its own place, inside the cabin, clear of the walls, of each other and of
        /// the repair panels, and outside the hatch opening.
        /// </summary>
        [Test]
        public void ManyFindsOfOneKind_EachGetsItsOwnPlace_WithoutOverlaps()
        {
            var site = new SiteDefinition { Id = "site_probe", Kind = SiteKind.EscapePod, Initial = SiteSystems.None };
            site.Repairs.AddRange(_site.Repairs);
            for (int i = 0; i < 5; i++)
            {
                site.Finds.Add(new SiteFind { Id = "story_" + i, StoryItem = true });
            }

            for (int i = 0; i < 9; i++)
            {
                site.Finds.Add(new SiteFind { Id = "locker_" + i, Credits = 100 });
            }

            var root = new GameObject("PodProbe");
            try
            {
                var pod = ExplorationPodBuilder.Build(site, root.transform);
                Physics.SyncTransforms();
                var items = root.GetComponentsInChildren<SiteInteractable>(true);
                Assert.AreEqual(site.Finds.Count + site.Repairs.Count, items.Length);
                var walls = root.transform.Find("PodShell").GetComponentsInChildren<BoxCollider>();
                float w = PrototypeWorldBuilder.CabinHalfWidth;
                for (int a = 0; a < items.Length; a++)
                {
                    var ba = Shrunk(items[a].GetComponent<Collider>().bounds);
                    Assert.IsTrue(pod.Air.Contains(items[a].transform.position), items[a].name + " inside the cabin");
                    foreach (var wall in walls)
                    {
                        Assert.IsFalse(ba.Intersects(Shrunk(wall.bounds)), items[a].name + " intersects " + wall.name);
                    }

                    if (items[a].FindId != null)
                    {
                        Assert.Less(ba.max.x, w - 0.3f, items[a].name + " must not block the torn hatch");
                    }

                    for (int b = a + 1; b < items.Length; b++)
                    {
                        Assert.IsFalse(ba.Intersects(Shrunk(items[b].GetComponent<Collider>().bounds)),
                            items[a].name + " overlaps " + items[b].name);
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void DefaultSite_KeepsItsFindPlaces()
        {
            // the shipped content (1 story item, 1 locker) stays where full pass C put it
            var story = new Vector3(-0.35f, PrototypeWorldBuilder.CabinFloorY + 1.08f, PrototypeWorldBuilder.CabinHalfLength - 0.5f);
            var locker = new Vector3(-PrototypeWorldBuilder.CabinHalfWidth + 0.3f, PrototypeWorldBuilder.CabinFloorY + 0.7f, -1.5f);
            Assert.Less(Vector3.Distance(story, ExplorationPodBuilder.FindPosition(true, 0)), 1e-4f);
            Assert.Less(Vector3.Distance(locker, ExplorationPodBuilder.FindPosition(false, 0)), 1e-4f);
        }

        private static Bounds Shrunk(Bounds b)
        {
            b.Expand(-0.01f);
            return b;
        }
    }
}

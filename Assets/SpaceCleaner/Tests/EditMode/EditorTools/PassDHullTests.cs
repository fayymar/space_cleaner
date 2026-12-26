using System.Collections.Generic;
using NUnit.Framework;
using SpaceCleaner.Gameplay;
using UnityEngine;

namespace SpaceCleaner.Tests.EditorTools
{
    /// <summary>
    /// Full pass D (owner requirements 2–3): the ready-made hulls are fitted AROUND the unchanged cabin and hall. Checked
    /// on the real overlay meshes (Tools/ExternalAssets/wave_pd_hulls.json): the capsule hull encloses the cabin and is
    /// open only at the window and the side hatch; the hatch, the jambs and the docking face follow the hull; no hull or
    /// stage-kit surface enters the cabin, the hall or the airlock corridor. Without the local payload: ignored.
    /// </summary>
    public class PassDHullTests
    {
        private readonly List<GameObject> _made = new List<GameObject>();
        private bool _backfaces;

        [SetUp]
        public void BothSides()
        {
            // a hull is a surface: hit it from either side (stricter for "open", fair for "enclosed")
            _backfaces = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;
        }

        [TearDown]
        public void Clean()
        {
            Physics.queriesHitBackfaces = _backfaces;
            foreach (var go in _made)
            {
                Object.DestroyImmediate(go);
            }

            _made.Clear();
            CapsuleHatch.ConfigureHull(0f, 0f);
        }

        private static ExternalArtOverlay.Entry Entry(string role)
        {
            ExternalArtOverlay.ResetActive();
            var ov = ExternalArtOverlay.Active;
            if (ov == null)
            {
                Assert.Ignore("the external payload is not committed (Tools/ExternalAssets/ea_family.py + Build Overlay)");
            }

            foreach (var e in ov.entries)
            {
                if (e != null && e.role == role && string.IsNullOrEmpty(e.label) == false && e.label.IndexOf('@') < 0)
                {
                    return e;
                }
            }

            Assert.Ignore("no default overlay hull for " + role);
            return null;
        }

        private MeshCollider Solid(Mesh mesh)
        {
            var go = new GameObject("HullProbe");
            _made.Add(go);
            var mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;
            Physics.SyncTransforms();
            return mc;
        }

        private static bool Hits(Collider c, Vector3 from, Vector3 dir, float dist = 40f) => c.Raycast(new Ray(from, dir), out _, dist);

        [Test]
        public void CapsuleHull_EnclosesTheCabin_OpenOnlyAtWindowAndHatch()
        {
            var e = Entry("capsule:exterior");
            Assert.IsTrue(e.collider, "a hull fitted around the cabin is solid");
            Assert.Greater(e.dockFaceX, CapsuleHatch.DefaultFrameOuterX, "the portal's face is the docking face");
            var hull = Solid(e.variants[0].lods[0]);
            float w = PrototypeWorldBuilder.CabinHalfWidth, f = PrototypeWorldBuilder.CabinFloorY, top = PrototypeWorldBuilder.CabinCeilingY;
            float l = PrototypeWorldBuilder.CabinHalfLength, t = PrototypeWorldBuilder.Wall;

            // nothing of the hull inside the cabin (or its walls): the cabin's whole box is free
            var cabin = new Bounds(new Vector3(0f, (f + top) * 0.5f, 0f), new Vector3(w * 2f - 0.02f, top - f - 0.02f, l * 2f - 0.02f));
            foreach (var v in e.variants[0].lods[0].vertices)
            {
                Assert.IsFalse(cabin.Contains(v), "hull vertex " + v.ToString("F3") + " inside the cabin");
            }

            // from the cabin's outer edges every direction meets the hull (the sample points avoid the door and the
            // window, which are checked separately below)
            var dirs = new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            foreach (float x in new[] { -w - t, w + t })
            {
                foreach (float y in new[] { f - t, (f + top) * 0.5f, top + t })
                {
                    foreach (float z in new[] { -l, 1.2f, l })
                    {
                        foreach (var d in dirs)
                        {
                            Vector3 p = new Vector3(x, y, z);
                            Assert.IsTrue(Hits(hull, p, d), "the hull is open from " + p.ToString("F2") + " towards " + d);
                        }
                    }
                }
            }

            // the window: straight out of the cabin window nothing is in the way
            Assert.IsFalse(Hits(hull, new Vector3(0f, 0.35f, l), Vector3.forward), "window must stay clear");
            Assert.IsFalse(Hits(hull, new Vector3(0.8f, 0.8f, l), Vector3.forward), "window corner must stay clear");
            // the side hatch: a body walks straight out through the portal
            float doorY = (CapsuleHatch.DoorYMin + CapsuleHatch.DoorYMax) * 0.5f;
            Assert.IsFalse(Hits(hull, new Vector3(w, doorY, CapsuleHatch.DoorZCenter), Vector3.right), "the hatch portal must be open");
            Assert.IsFalse(Physics.CheckCapsule(new Vector3(e.dockFaceX - 0.3f, CapsuleHatch.DoorYMin + 0.45f, CapsuleHatch.DoorZCenter),
                new Vector3(e.dockFaceX - 0.3f, CapsuleHatch.DoorYMax - 0.4f, CapsuleHatch.DoorZCenter), 0.32f), "a suited body fits the portal");
            // and the portal ends at the docking face
            Assert.IsTrue(Hits(hull, new Vector3(e.dockFaceX + 1f, CapsuleHatch.DoorYMax + 0.02f, CapsuleHatch.DoorZCenter), Vector3.left, 1.1f), "portal head reaches the docking face");
        }

        [Test]
        public void HatchAndDocking_FollowTheHull()
        {
            CapsuleHatch.ConfigureHull(3.0f, 2.896f);
            Assert.AreEqual(3.0f, CapsuleHatch.FrameOuterX, 1e-5f);
            Assert.AreEqual(3.0f, PrototypeWorldBuilder.CapsuleHullOuterX, 1e-5f);
            Assert.AreEqual(-PrototypeWorldBuilder.CorridorLength - 3.0f, PrototypeWorldBuilder.ShipDockLocal.z, 1e-5f, "the capsule docks with the portal face at the corridor end");
            Assert.Greater(CapsuleHatch.HingeLocal.x, 3.0f, "the hinge is just outside the docking face");
            Assert.AreEqual(2.896f + 0.005f, CapsuleHatch.LensPositions[0].x, 1e-4f, "outer lens on the hull side");

            CapsuleHatch.ConfigureHull(0f, 0f);
            Assert.AreEqual(CapsuleHatch.DefaultFrameOuterX, CapsuleHatch.FrameOuterX, "the Asset Factory hull keeps its geometry");
            Assert.AreEqual(new Vector3(2.33f, -0.175f, 0.14f), CapsuleHatch.HingeLocal);
        }

        [Test]
        public void ShipHull_AndStageKits_StayOutOfTheHallAndCorridor()
        {
            var e = Entry("ship:exterior");
            float hw = PrototypeWorldBuilder.HallHalfWidth, hh = PrototypeWorldBuilder.HallHeight, hl = PrototypeWorldBuilder.HallLength;
            float cw = PrototypeWorldBuilder.CorridorHalfWidth, ch = PrototypeWorldBuilder.CorridorHeight, cl = PrototypeWorldBuilder.CorridorLength;
            var hall = new Bounds(new Vector3(0f, hh * 0.5f, hl * 0.5f), new Vector3(hw * 2f - 0.05f, hh - 0.05f, hl - 0.05f));
            var corridor = new Bounds(new Vector3(0f, ch * 0.5f, -cl * 0.5f), new Vector3(cw * 2f - 0.05f, ch - 0.05f, cl - 0.05f));
            var meshes = new List<(string, Mesh)>();
            if (e.hideFromInside)
            {
                // V2.3: the owner-approved Cargo Spaceship is a closed model that crosses the hall by design; it is drawn only from
                // outside (ExteriorCulling both ways, PlayMode ApprovedHull_IsCulledFromInside_AndTheHallFromOutside), so the
                // stay-out rule applies to the stage kits and the bay below, not to this hull
                Assert.That(e.label, Does.StartWith("Ship_Hull_V23"), "only the approved hull may cross the interior");
            }
            else
            {
                meshes.Add(("ship hull", e.variants[0].lods[0]));
            }
            foreach (var x in ExternalArtOverlay.Active.entries)
            {
                if (x != null && x.role != null && x.role.StartsWith("ship:stage") && (string.IsNullOrEmpty(x.label) || x.label.IndexOf('@') < 0))
                {
                    meshes.Add((x.label, x.variants[0].lods[0]));
                }
            }

            Assert.GreaterOrEqual(meshes.Count, e.hideFromInside ? 1 : 2, "stage kits are checked too");
            var offsets = new List<Vector3>();
            for (int i = 0; i < meshes.Count; i++)
            {
                offsets.Add(Vector3.zero);
            }

            // the processing bay hangs under the ship at fixed places (ProcessingBayView): deck and every module
            var deck = ExternalArtOverlay.ActiveExtra(ProcessingBayView.DeckRole);
            if (deck != null)
            {
                meshes.Add(("bay deck", deck.variants[0].lods[0]));
                offsets.Add(ProcessingBayView.DeckCentre);
                var modules = SpaceCleaner.Core.ProcessingModuleCatalog.CreateDefaults().Modules;
                for (int i = 0; i < modules.Count && i < 9; i++)
                {
                    var m = ExternalArtOverlay.ActiveExtra("bay:" + modules[i].Id);
                    if (m != null)
                    {
                        meshes.Add(("bay module " + modules[i].Id, m.variants[0].lods[0]));
                        offsets.Add(ProcessingBayView.DeckCentre + ProcessingBayView.SlotPosition(i) + Vector3.down * 2.2f);
                    }
                }
            }

            for (int k = 0; k < meshes.Count; k++)
            {
                var (name, mesh) = meshes[k];
                foreach (var v0 in mesh.vertices)
                {
                    var v = v0 + offsets[k];
                    Assert.IsFalse(hall.Contains(v), name + " vertex " + v.ToString("F2") + " inside the hall");
                    Assert.IsFalse(corridor.Contains(v), name + " vertex " + v.ToString("F2") + " inside the airlock corridor");
                }
            }

            if (e.hideFromInside)
            {
                // the approved hull is not drawn from inside (the windows look out past it) and its collider is carved around the
                // hall and the corridor: the open airlock is proven on the collider by the PlayMode test
                // LineOfSight_IsBlockedByTheHullAndTheHall_AndClearFromTheAirlock
                return;
            }

            // the hall's two windows look out through the hull's back cap
            var hull = Solid(e.variants[0].lods[0]);
            Assert.IsFalse(Hits(hull, new Vector3(-4.75f, 2.85f, 0.5f), Vector3.back), "left hall window must stay clear");
            Assert.IsFalse(Hits(hull, new Vector3(4.75f, 2.85f, 0.5f), Vector3.back), "right hall window must stay clear");
            Assert.IsFalse(Hits(hull, new Vector3(0f, 1.5f, -cl + 0.5f), Vector3.back, 3f), "the corridor's outer end stays open for the capsule");
        }
    }
}

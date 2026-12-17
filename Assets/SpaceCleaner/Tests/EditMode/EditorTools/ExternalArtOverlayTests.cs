using System.Collections.Generic;
using NUnit.Framework;
using SpaceCleaner.Gameplay;
using UnityEngine;

namespace SpaceCleaner.Tests.EditorTools
{
    /// <summary>
    /// The external-art overlay replaces the art of a role (meshes + the pack's own materials) without touching the library asset,
    /// and a missing/disabled overlay changes nothing. Synthetic data first (always runs), then the real local payload.
    /// </summary>
    public class ExternalArtOverlayTests
    {
        private ArtLibrary _lib;
        private ExternalArtOverlay _overlay;
        private Mesh _oldMesh, _newMesh0, _newMesh1, _newLod1;
        private Material _oldHero, _newMat, _atlas;

        [SetUp]
        public void SetUp()
        {
            ExternalArtOverlay.OverrideActive(null);
            _atlas = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "atlas" };
            _oldHero = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "oldHero" };
            _newMat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "newMat" };
            _oldMesh = Quad("old");
            _newMesh0 = Quad("new0");
            _newMesh1 = Quad("new1");
            _newLod1 = Quad("newLod1");
            _lib = ScriptableObject.CreateInstance<ArtLibrary>();
            _lib.Atlas = _atlas;
            _lib.Families.Add(new ArtLibrary.Family
            {
                Name = "Fam", Role = "debrisv:x:Fam",
                Variants = new[] { new ArtLibrary.Variant { Lods = new[] { _oldMesh }, Hero = _oldHero } },
            });
            _lib.Families.Add(new ArtLibrary.Family
            {
                Name = "Untouched", Role = "debrisv:x:Untouched",
                Variants = new[] { new ArtLibrary.Variant { Lods = new[] { Quad("keep") } } },
            });
            ArtLibrary.OverrideActive(_lib);
            _overlay = ScriptableObject.CreateInstance<ExternalArtOverlay>();
            _overlay.entries = new[]
            {
                new ExternalArtOverlay.Entry
                {
                    registryId = "af_test", role = "debrisv:x:Fam", sourceId = "S00", label = "Fam",
                    variants = new[]
                    {
                        new ExternalArtOverlay.VariantRec { lods = new[] { _newMesh0, _newLod1 }, materials = new[] { _newMat } },
                        new ExternalArtOverlay.VariantRec { lods = new[] { _newMesh1 }, materials = new[] { _newMat } },
                    },
                },
            };
        }

        [TearDown]
        public void TearDown()
        {
            ExternalArtOverlay.SetEnabled(true);
            ExternalArtOverlay.ResetActive();
            ArtLibrary.ResetActive();
            foreach (var o in new Object[] { _lib, _overlay, _atlas, _oldHero, _newMat, _oldMesh, _newMesh0, _newMesh1, _newLod1 })
            {
                if (o != null)
                {
                    Object.DestroyImmediate(o);
                }
            }
        }

        private static Mesh Quad(string name)
        {
            var m = new Mesh { name = name };
            m.vertices = new[] { Vector3.zero, Vector3.right, Vector3.up };
            m.triangles = new[] { 0, 1, 2 };
            return m;
        }

        [Test]
        public void WithoutOverlay_TheLibraryAnswersWithItsOwnArt()
        {
            Assert.AreEqual(1, _lib.VariantCount("debrisv:x:Fam"));
            Assert.AreSame(_oldMesh, _lib.MeshFor("debrisv:x:Fam", 0));
            Assert.AreSame(_oldHero, _lib.MaterialsFor(_oldMesh)[0]);
        }

        [Test]
        public void Overlay_ReplacesTheRole_WithItsVariantsLodsAndMaterials()
        {
            ExternalArtOverlay.OverrideActive(_overlay);
            Assert.AreEqual(2, _lib.VariantCount("debrisv:x:Fam"));
            Assert.AreSame(_newMesh0, _lib.VariantMesh("debrisv:x:Fam", 0, 0));
            Assert.AreSame(_newLod1, _lib.VariantMesh("debrisv:x:Fam", 0, 1));
            Assert.AreSame(_newMesh1, _lib.VariantMesh("debrisv:x:Fam", 1, 0));
            var mats = _lib.MaterialsFor(_newMesh0);
            Assert.AreEqual(1, mats.Length);
            Assert.AreSame(_newMat, mats[0]);
            Assert.AreSame(_newMat, _lib.MaterialsFor(_newLod1)[0], "every LOD of a variant shares its materials");
            Assert.AreEqual(1, _lib.VariantCount("debrisv:x:Untouched"), "other roles are left alone");
        }

        [Test]
        public void SwitchingTheOverlayOffAndOn_RestoresEachSideExactly()
        {
            ExternalArtOverlay.OverrideActive(_overlay);
            Assert.AreSame(_newMesh0, _lib.MeshFor("debrisv:x:Fam", 0));
            ExternalArtOverlay.SetEnabled(false);
            Assert.AreSame(_oldMesh, _lib.MeshFor("debrisv:x:Fam", 0));
            Assert.AreSame(_oldHero, _lib.MaterialsFor(_oldMesh)[0]);
            ExternalArtOverlay.SetEnabled(true);
            Assert.AreSame(_newMesh0, _lib.MeshFor("debrisv:x:Fam", 0));
        }

        [Test]
        public void VariantChoice_IsDeterministic_PerId()
        {
            ExternalArtOverlay.OverrideActive(_overlay);
            for (int id = 0; id < 50; id++)
            {
                Assert.AreSame(_lib.MeshFor("debrisv:x:Fam", id), _lib.MeshFor("debrisv:x:Fam", id), "same piece, same look");
            }
        }

        [Test]
        public void EntryWithoutUsableMeshes_IsIgnored_AndTheOldArtStays()
        {
            _overlay.entries = new[]
            {
                new ExternalArtOverlay.Entry { role = "debrisv:x:Fam", variants = new[] { new ExternalArtOverlay.VariantRec { lods = new Mesh[] { null } } } },
            };
            ExternalArtOverlay.OverrideActive(_overlay);
            Assert.AreSame(_oldMesh, _lib.MeshFor("debrisv:x:Fam", 0));
        }

        [Test]
        public void LocalPayload_WhenBuilt_KeepsFootprintBudgetAndMaterials()
        {
            ExternalArtOverlay.ResetActive();
            var real = ExternalArtOverlay.Active;
            var lib = Resources.Load<ArtLibrary>(ArtLibrary.ResourcePath);
            if (real == null || lib == null)
            {
                Assert.Ignore("the external payload is intentionally not committed: run Tools/ExternalAssets (ea_family.py) and Space Cleaner/Art/External Assets/Build Overlay");
            }

            ArtLibrary.OverrideActive(lib);
            lib.InvalidateCache();
            Assert.GreaterOrEqual(real.entries.Length, 1);
            foreach (var e in real.entries)
            {
                Assert.IsNotEmpty(e.role, e.registryId);
                Assert.IsNotEmpty(e.sourceId, e.registryId + " keeps its source id for the credits");
                Assert.GreaterOrEqual(e.variants.Length, 1, e.registryId);

                ExternalArtOverlay.SetEnabled(false);
                var oldMesh = lib.VariantMesh(e.role, 0, 0);
                ExternalArtOverlay.SetEnabled(true);
                Assert.IsNotNull(oldMesh, e.registryId + ": the role must exist in the current art (nothing is invented)");
                float oldLongest = Mathf.Max(oldMesh.bounds.size.x, oldMesh.bounds.size.y, oldMesh.bounds.size.z);

                int tris0 = -1;
                for (int v = 0; v < e.variants.Length; v++)
                {
                    var vr = e.variants[v];
                    Assert.GreaterOrEqual(vr.lods.Length, 1, e.registryId + " V" + v);
                    int prev = int.MaxValue;
                    foreach (var m in vr.lods)
                    {
                        Assert.IsNotNull(m, e.registryId + " V" + v + " LOD mesh");
                        int t = 0;
                        for (int s = 0; s < m.subMeshCount; s++)
                        {
                            t += (int)(m.GetIndexCount(s) / 3);
                        }

                        Assert.Less(t, prev, e.registryId + " V" + v + ": each LOD must be lighter than the previous");
                        prev = t;
                        Assert.AreEqual(vr.materials.Length, m.subMeshCount, e.registryId + " V" + v + " one material per sub-mesh");
                        if (tris0 < 0)
                        {
                            tris0 = t;
                        }
                    }

                    foreach (var mat in vr.materials)
                    {
                        Assert.IsNotNull(mat, e.registryId + " material");
                        Assert.IsNotNull(mat.GetTexture("_BaseMap"), e.registryId + " " + mat.name + " base map");
                        Assert.IsNotNull(mat.GetTexture("_BumpMap"), e.registryId + " " + mat.name + " normal");
                        Assert.IsNotNull(mat.GetTexture("_MetallicGlossMap"), e.registryId + " " + mat.name + " metal/smooth");
                    }

                    int lod0 = 0;
                    for (int s = 0; s < vr.lods[0].subMeshCount; s++)
                    {
                        lod0 += (int)(vr.lods[0].GetIndexCount(s) / 3);
                    }

                    Assert.LessOrEqual(lod0, 1500, e.registryId + " V" + v + ": mass-debris LOD0 budget");
                }

                var b = e.variants[0].lods[0].bounds.size;
                float newLongest = Mathf.Max(b.x, b.y, b.z);
                Assert.AreEqual(oldLongest, newLongest, oldLongest * 0.12f, e.registryId + ": same footprint as the model it replaces");
            }

            ExternalArtOverlay.ResetActive();
            ArtLibrary.ResetActive();
        }
    }
}

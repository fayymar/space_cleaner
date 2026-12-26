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
            var all = new List<string>();
            int debris = 0;
            foreach (var e in real.entries)
            {
                ExternalArtOverlay.SetEnabled(false);
                var oldMesh = lib.VariantMesh(e.role, 0, 0);
                ExternalArtOverlay.SetEnabled(true);
                debris += SpaceCleaner.EditorTools.Art.OverlayContract.IsDebris(e.role) ? 1 : 0;
                all.AddRange(SpaceCleaner.EditorTools.Art.OverlayContract.Violations(e, oldMesh));
            }

            ExternalArtOverlay.ResetActive();
            ArtLibrary.ResetActive();
            Assert.Greater(debris, 0, "the payload replaces debris art");
            Assert.IsEmpty(all, "overlay contract (debris / equipment, see OverlayContract):\n" + string.Join("\n", all));
        }

        // ---------------------------------------------------------------- the split contract on synthetic entries (always runs)

        private static Material Mat(string name, bool baseMap, bool normal, bool metal, bool normalKeyword = false)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            if (baseMap) m.SetTexture("_BaseMap", new Texture2D(2, 2) { name = name + "_base" });
            if (normal) m.SetTexture("_BumpMap", new Texture2D(2, 2) { name = name + "_normal" });
            if (metal) m.SetTexture("_MetallicGlossMap", new Texture2D(2, 2) { name = name + "_metal" });
            if (normalKeyword) m.EnableKeyword("_NORMALMAP");
            return m;
        }

        private static Mesh Tris(string name, int tris, float size = 1f)
        {
            var m = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            var v = new Vector3[tris * 3];
            var idx = new int[tris * 3];
            for (int i = 0; i < v.Length; i++)
            {
                v[i] = new Vector3((i % 7) / 6f * size, (i % 5) / 4f * size, (i % 3) / 2f * size);
                idx[i] = i;
            }

            m.vertices = v;
            m.triangles = idx;
            m.RecalculateBounds();
            return m;
        }

        private static ExternalArtOverlay.Entry Entry(string role, Material mat, params Mesh[] lods) => new ExternalArtOverlay.Entry
        {
            registryId = "t", role = role, sourceId = "S00", label = "t",
            variants = new[] { new ExternalArtOverlay.VariantRec { lods = lods, materials = new[] { mat } } },
        };

        private static List<string> Check(ExternalArtOverlay.Entry e, Mesh replaced) =>
            SpaceCleaner.EditorTools.Art.OverlayContract.Violations(e, replaced, t => t != null && t.name.EndsWith("_normal"));

        [Test]
        public void Contract_Debris_KeepsTheStrictRules()
        {
            var replaced = Tris("old", 10);
            Assert.IsEmpty(Check(Entry("debrisv:x:A", Mat("ok", true, true, true), Tris("l0", 1200), Tris("l1", 400)), replaced));
            Assert.IsNotEmpty(Check(Entry("debrisv:x:A", Mat("nonormal", true, false, true), Tris("l0", 1200)), replaced), "debris without a normal map");
            Assert.IsNotEmpty(Check(Entry("debrisv:x:A", Mat("nometal", true, true, false), Tris("l0", 1200)), replaced), "debris without metal/smooth");
            Assert.IsNotEmpty(Check(Entry("debrisv:x:A", Mat("ok2", true, true, true), Tris("big", 1501)), replaced), "debris over 1 500 triangles");
            Assert.IsNotEmpty(Check(Entry("debrisv:x:A", Mat("ok3", true, true, true), Tris("l0", 1000, 1.3f)), replaced), "debris footprint +30 %");
            Assert.IsNotEmpty(Check(Entry("debrisv:x:New", Mat("ok4", true, true, true), Tris("l0", 1000)), null), "debris role that does not exist");
        }

        [Test]
        public void Contract_Equipment_AllowsMissingNormals_ButNeverFakesThem_AndKeepsBudgetsChainAndFootprint()
        {
            var replaced = Tris("old", 10);
            Assert.IsEmpty(Check(Entry("drone:collector", Mat("pack", true, false, false), Tris("l0", 8000), Tris("l1", 3000)), replaced),
                "a pack model without original normal / metal maps is valid equipment");
            Assert.IsEmpty(Check(Entry("equip:furnace", Mat("flat", false, false, false), Tris("l0", 4000)), null), "flat-colour trim material on a new equipment role");
            Assert.IsNotEmpty(Check(Entry("drone:collector", Mat("nobase", false, true, false), Tris("l0", 4000)), replaced), "textured material without a base map");
            Assert.IsNotEmpty(Check(Entry("drone:collector", Mat("kw", true, false, false, true), Tris("l0", 4000)), replaced), "_NORMALMAP on without a map");
            var fake = Mat("fake", true, false, false);
            fake.SetTexture("_BumpMap", new Texture2D(2, 2) { name = "fake_flat" });
            Assert.IsNotEmpty(Check(Entry("drone:collector", fake, Tris("l0", 4000)), replaced), "a texture in the normal slot that is not a normal map");
            Assert.IsNotEmpty(Check(Entry("drone:collector", Mat("heavy", true, false, false), Tris("l0", 10001)), replaced), "repeated equipment over 10 000");
            // V2.3 contract change (measured, docs/V23_PERFORMANCE.md): one-instance hero models up to 200 000; the ship interior is one too
            Assert.IsEmpty(Check(Entry("ship:exterior", Mat("hero", true, true, true), Tris("l0", 190000), Tris("l1", 60000)), replaced), "hero vessel within 200 000");
            Assert.IsNotEmpty(Check(Entry("ship:exterior", Mat("hero2", true, true, true), Tris("l0", 200001)), replaced), "hero vessel over 200 000");
            Assert.IsEmpty(Check(Entry("ship:interior", Mat("hall", true, true, true), Tris("l0", 42000)), replaced), "the ship interior is a hero model");
            Assert.IsNotEmpty(Check(Entry("ship:interior", Mat("hall2", true, true, true), Tris("l0", 200001)), replaced), "hero interior over 200 000");
            Assert.IsNotEmpty(Check(Entry("ship:terminal", Mat("term", true, true, true), Tris("l0", 10001)), replaced), "a terminal stays repeated equipment (10 000)");
            Assert.IsNotEmpty(Check(Entry("gear:jetpack", Mat("gear", true, true, true), Tris("l0", 5001)), replaced), "gear over 5 000");
            Assert.IsNotEmpty(Check(Entry("drone:collector", Mat("chain", true, true, true), Tris("l0", 3000), Tris("l1", 3000)), replaced), "LOD not lighter");
            Assert.IsNotEmpty(Check(Entry("drone:collector", Mat("small", true, true, true), Tris("l0", 3000, 0.5f)), replaced), "equipment footprint 50 %");
            var noSource = Entry("drone:collector", Mat("src", true, true, true), Tris("l0", 3000));
            noSource.sourceId = null;
            Assert.IsNotEmpty(Check(noSource, replaced), "no source id: the licence trail is still required");
        }
    }
}

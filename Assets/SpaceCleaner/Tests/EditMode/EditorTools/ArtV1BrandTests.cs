using NUnit.Framework;
using SpaceCleaner.EditorTools.Art;
using SpaceCleaner.Gameplay;
using UnityEditor;
using UnityEngine;

namespace SpaceCleaner.Tests.EditorTools
{
    /// <summary>
    /// Art Delivery V1, waves B and F: the provisional game name comes from one replaceable data file, the technical
    /// product name (save folder, PlayerPrefs) is not tied to it, and the PDA tab icons exist and import as UI icons.
    /// </summary>
    public class ArtV1BrandTests
    {
        [TearDown]
        public void Reset() => GameBrand.Override(null);

        [Test]
        public void Parse_ReadsKeyValues_IgnoresCommentsAndJunk()
        {
            var d = GameBrand.Parse("# comment\n\nname.en = ORBITAL SWEEP \r\nbroken line\n=novalue\nname.en=LAST WINS\nwordmark.bottom=\n");
            Assert.AreEqual("LAST WINS", d["name.en"]);
            Assert.AreEqual(string.Empty, d["wordmark.bottom"]);
            Assert.IsFalse(d.ContainsKey("broken line"));
            Assert.AreEqual(2, d.Count);
            Assert.AreEqual(0, GameBrand.Parse(null).Count);
        }

        [Test]
        public void Rename_IsADataChange_TitleAndWordmarkFollow()
        {
            GameBrand.Override("name.en=ORBITAL SWEEP\nname.ru=ОРБИТАЛЬНАЯ УБОРКА\nwordmark.top=ORBITAL\nwordmark.bottom=SWEEP\nstatus=PROVISIONAL");
            bool wasInMemory = GameSettings.InMemory;
            GameSettings.UseInMemoryDefaults(true); // never write the owner's PlayerPrefs
            try
            {
                GameSettings.Language = GameLanguage.English;
                StringAssert.StartsWith("ORBITAL SWEEP", UiText.Title);
                GameSettings.Language = GameLanguage.Russian;
                StringAssert.StartsWith("ОРБИТАЛЬНАЯ УБОРКА", UiText.Title);
            }
            finally
            {
                GameSettings.UseInMemoryDefaults(wasInMemory);
            }

            Assert.AreEqual("ORBITAL", GameBrand.WordmarkTop);
            Assert.AreEqual("SWEEP", GameBrand.WordmarkBottom);
            Assert.IsTrue(GameBrand.Provisional);
        }

        [Test]
        public void MissingKeys_FallBackToTheWorkingTitle()
        {
            GameBrand.Override(string.Empty);
            Assert.AreEqual("SPACE CLEANER", GameBrand.Name);
            Assert.AreEqual("SPACE", GameBrand.WordmarkTop);
            Assert.AreEqual("CLEANER", GameBrand.WordmarkBottom);
        }

        [Test]
        public void ShippedBrandFile_IsProvisional_AndProductNameKeepsTheSaveFolder()
        {
            GameBrand.Override(null);
            Assert.IsNotNull(Resources.Load<TextAsset>(GameBrand.ResourcePath), "Resources/SpaceCleanerBrand.txt missing");
            Assert.IsTrue(GameBrand.Provisional, "only the owner sets status=FINAL");
            // saves and PlayerPrefs live under company/product: a display rename must not move them (docs/art/BRANDING.md)
            Assert.AreEqual("SPACE CLEANER", PlayerSettings.productName);
            Assert.AreEqual("SpaceCleanerTeam", PlayerSettings.companyName);
        }

        /// <summary>
        /// Art V1 preflight: URP 17 re-derives _EMISSION from the GI flags whenever it validates a material, and the
        /// factory wrote GlobalIlluminationFlags.None, so test runs silently switched off the glow of 15 hero materials
        /// (tools, drones, capsule). Every hero material with a non-black emission colour must have the keyword AND
        /// emissive GI flags, i.e. still be lit after URP's own rule runs (mirrored here on a copy).
        /// </summary>
        [Test]
        public void HeroMaterials_WithEmission_SurviveUrpValidation()
        {
            int checkedCount = 0;
            var broken = new System.Collections.Generic.List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/SpaceCleaner/Art/Materials/Hero" }))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m == null || !m.HasProperty("_EmissionColor") || m.GetColor("_EmissionColor").maxColorComponent <= 0f)
                {
                    continue;
                }

                checkedCount++;
                var copy = new Material(m);
                try
                {
                    MaterialEditor.FixupEmissiveFlag(copy); // BaseShaderGUI.SetMaterialKeywords, URP 17
                    bool urpKeeps = (copy.globalIlluminationFlags & MaterialGlobalIlluminationFlags.AnyEmissive) != 0;
                    if (!m.IsKeywordEnabled("_EMISSION") || !urpKeeps)
                    {
                        broken.Add(m.name + (m.IsKeywordEnabled("_EMISSION") ? " (flags " + m.globalIlluminationFlags + ")" : " (keyword off)"));
                    }
                }
                finally
                {
                    Object.DestroyImmediate(copy);
                }
            }

            Assert.Greater(checkedCount, 10, "expected the hero tool/drone/capsule materials");
            Assert.IsEmpty(broken, "glow would be switched off: " + string.Join(", ", broken));
        }

        [Test]
        public void FixEmission_IsIdempotent_AndLeavesNonEmissiveMaterialsDark()
        {
            var lit = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            try
            {
                lit.SetColor("_EmissionColor", Color.black);
                lit.DisableKeyword("_EMISSION");
                Assert.IsFalse(ArtImportSettings.FixEmission(lit), "black emission stays off and untouched");
                lit.SetColor("_EmissionColor", new Color(3.2f, 3.2f, 3.2f, 1f));
                lit.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                Assert.IsTrue(ArtImportSettings.FixEmission(lit));
                Assert.IsTrue(lit.IsKeywordEnabled("_EMISSION"));
                Assert.AreNotEqual(MaterialGlobalIlluminationFlags.None, lit.globalIlluminationFlags & MaterialGlobalIlluminationFlags.AnyEmissive);
                Assert.IsFalse(ArtImportSettings.FixEmission(lit), "second pass changes nothing");
            }
            finally
            {
                Object.DestroyImmediate(lit);
            }
        }

        /// <summary>
        /// Art V1 wave B slice 2: the critical lane card (text + 40, centred) and the top-right message cards (520 + 36 wide
        /// from the 48 px margin) must not overlap at 1920 wide (the death screen used to run them together).
        /// </summary>
        [Test]
        public void CriticalLane_DoesNotReachTheMessageColumn_At1080p()
        {
            float criticalRight = 960f + (HudCanvas.CriticalWidth + 40f) * 0.5f;
            float columnLeft = 1920f - 48f + 14f - (HudCanvas.NoteWidth + 36f);
            Assert.Less(criticalRight, columnLeft);
        }

        [Test]
        public void PdaTabIcons_ExistForEverySection_AndImportAsTransparentUiIcons()
        {
            foreach (string n in new[] { "pda_overview", "pda_quests", "pda_signals", "pda_mail", "pda_catalog", "pda_components", "pda_research",
                         "menu_play", "menu_new", "menu_save", "menu_settings", "menu_controls", "menu_quit" })
            {
                Assert.IsNotNull(UiTheme.UiIcon(n), n);
                var imp = (TextureImporter)AssetImporter.GetAtPath(ArtImportSettings.UiIconRoot + n + ".png");
                Assert.IsNotNull(imp, n);
                Assert.IsTrue(imp.alphaIsTransparency, n);
                Assert.AreEqual(TextureImporterCompression.Uncompressed, imp.textureCompression, n);
            }
        }
    }
}

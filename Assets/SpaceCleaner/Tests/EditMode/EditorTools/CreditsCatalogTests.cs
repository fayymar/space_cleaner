using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SpaceCleaner.Gameplay;
using UnityEngine;

namespace SpaceCleaner.Tests.EditMode
{
    /// <summary>
    /// CC BY attribution: every model source a wave spec can put into the overlay has a credits line with the same link as
    /// the licence file of the archive; the build guard (MissingFor) catches an uncredited or unnamed source.
    /// </summary>
    public class CreditsCatalogTests
    {
        private static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);

        [Test]
        public void Catalog_ParsesAndHasTheFont()
        {
            var all = CreditsCatalog.All;
            Assert.That(all.Count, Is.GreaterThan(1));
            Assert.That(all.Any(i => i.Id == CreditsCatalog.AlwaysId), Is.True);
            foreach (var it in all)
            {
                Assert.That(it.Title, Is.Not.Empty, it.Id);
                Assert.That(it.Author, Is.Not.Empty, it.Id);
                Assert.That(it.Licence, Is.Not.Empty, it.Id);
                Assert.That(it.Url, Does.StartWith("https://"), it.Id);
                Assert.That(it.Author, Does.Not.Contain("Г©"), it.Id + ": mojibake");
            }
        }

        [TestCase("Tools/ExternalAssets/wave_a_items.json")]
        [TestCase("Tools/ExternalAssets/wave_a2_items.json")]
        public void EveryWaveSource_IsCredited(string spec)
        {
            string json = File.ReadAllText(Path.Combine(ProjectRoot, spec));
            var ids = Regex.Matches(json, "\"source_id\"\\s*:\\s*\"([^\"]+)\"");
            Assert.That(ids.Count, Is.GreaterThan(0), spec);
            foreach (Match m in ids)
            {
                foreach (string id in CreditsCatalog.SplitSourceIds(m.Groups[1].Value))
                {
                    Assert.That(CreditsCatalog.All.Any(i => i.Id == id), Is.True, spec + ": no credits line for " + id);
                }
            }
        }

        [Test]
        public void SketchfabLines_MatchTheArchiveLicenceLinks()
        {
            string md = File.ReadAllText(Path.Combine(ProjectRoot, "docs/art/THIRD_PARTY_CREDITS_SKETCHFAB.md"));
            int checkedCount = 0;
            foreach (var it in CreditsCatalog.All)
            {
                if (!it.Url.Contains("sketchfab.com"))
                {
                    continue;
                }

                var row = Regex.Match(md, "^\\| " + Regex.Escape(it.Id) + " \\| (CC-BY-4.0) \\| .*$", RegexOptions.Multiline);
                Assert.That(row.Success, Is.True, it.Id + " missing in THIRD_PARTY_CREDITS_SKETCHFAB.md");
                Assert.That(row.Value, Does.Contain("(" + it.Url + ")"), it.Id + ": link differs from license.txt");
                Assert.That(it.Licence, Is.EqualTo("CC BY 4.0"), it.Id);
                checkedCount++;
            }

            Assert.That(checkedCount, Is.GreaterThanOrEqualTo(10));
        }

        [Test]
        public void MissingFor_FlagsUncreditedAndUnnamedSources_ShippedListsOnlyUsedOnes()
        {
            var catalog = CreditsCatalog.Parse("FONT|F|A|OFL|https://f\nS01|One|A|CC BY 4.0|https://one\nS02|Two|B|CC BY 4.0|https://two\n# S03|x|x|x|x");
            Assert.That(catalog.Count, Is.EqualTo(3));
            var overlay = ScriptableObject.CreateInstance<ExternalArtOverlay>();
            overlay.entries = new[]
            {
                new ExternalArtOverlay.Entry { role = "a", sourceId = "S01" },
                new ExternalArtOverlay.Entry { role = "b", sourceId = "S01,S03" },
                new ExternalArtOverlay.Entry { role = "c", sourceId = "" },
            };
            var missing = CreditsCatalog.MissingFor(overlay, catalog);
            Assert.That(missing, Has.Member("S03"));
            Assert.That(missing.Exists(s => s.Contains("no source id")), Is.True);
            Assert.That(missing.Count, Is.EqualTo(2));

            var shipped = CreditsCatalog.Shipped(overlay, catalog);
            Assert.That(shipped.ConvertAll(i => i.Id), Is.EqualTo(new[] { "FONT", "S01" }), "S02 is not in the build, so it is not listed.");
            Assert.That(CreditsCatalog.Shipped(null, catalog).Count, Is.EqualTo(1), "No overlay: only the font.");
            Object.DestroyImmediate(overlay);
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using SpaceCleaner.Gameplay;
using UnityEngine;

namespace SpaceCleaner.Tests.EditorTools
{
    /// <summary>
    /// External Assets First: the catalog (docs/art/EXTERNAL_ASSET_CATALOG.csv/.json) is complete and internally honest,
    /// every integrated/downloaded entry carries a licence, nothing is marked accepted without the owner, and (when the
    /// local, git-ignored pilot payload has been built) the pilot assets stay within the triangle budget.
    /// </summary>
    public class ExternalAssetCatalogTests
    {
        [Serializable]
        private sealed class Entry
        {
            public string id, source_id, request, exact_asset_url, title, author, license, license_url, evidence, status, triangles, blocker;
        }

        [Serializable]
        private sealed class SideMaterial
        {
            public string name, @base;
            public float[] color;
        }

        [Serializable]
        private sealed class SideFile
        {
            public SideMaterial[] materials;
        }

        [Serializable]
        private sealed class Catalog
        {
            public int count;
            public string[] columns;
            public Entry[] entries;
        }

        private static readonly HashSet<string> Allowed = new HashSet<string>
        {
            "DISCOVERED", "LICENSE_VERIFIED", "DOWNLOADED", "IMPORTED", "QA_PASSED", "OWNER_ACCEPTED", "REJECTED", "GAP",
        };

        private static string DocsArt => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "docs", "art"));

        private static Catalog Load()
        {
            string json = Path.Combine(DocsArt, "EXTERNAL_ASSET_CATALOG.json");
            Assert.IsTrue(File.Exists(json), "run Tools/ExternalAssets/ea_catalog.py: " + json);
            return JsonUtility.FromJson<Catalog>(File.ReadAllText(json));
        }

        [Test]
        public void Catalog_HasAll177Positions_Unique_AndCsvMatchesJson()
        {
            var cat = Load();
            Assert.AreEqual(177, cat.entries.Length);
            Assert.AreEqual(177, cat.count);
            var ids = new HashSet<string>();
            foreach (var e in cat.entries)
            {
                Assert.IsTrue(ids.Add(e.id), "duplicate " + e.id);
            }

            for (int i = 1; i <= 177; i++)
            {
                Assert.IsTrue(ids.Contains("EA-" + i.ToString("000")), "missing EA-" + i.ToString("000"));
            }

            var rows = ParseCsv(File.ReadAllText(Path.Combine(DocsArt, "EXTERNAL_ASSET_CATALOG.csv")));
            Assert.AreEqual(178, rows.Count, "header + 177 rows");
            CollectionAssert.AreEqual(cat.columns, rows[0], "CSV header equals JSON columns");
            foreach (string must in new[] { "source_id", "exact_asset_url", "download_url", "license", "evidence", "source_hash", "status", "local_path", "redistribution_allowed", "blocker" })
            {
                CollectionAssert.Contains(cat.columns, must);
            }
        }

        [Test]
        public void Statuses_AreKnown_AndNothingIsAcceptedWithoutTheOwner()
        {
            foreach (var e in Load().entries)
            {
                Assert.IsTrue(Allowed.Contains(e.status), e.id + " status " + e.status);
                Assert.AreNotEqual("OWNER_ACCEPTED", e.status, e.id + ": only the owner may accept");
                Assert.AreNotEqual("QA_PASSED", e.status, e.id + ": wave QA has not been run");
            }
        }

        [Test]
        public void EveryVerifiedDownloadedOrImportedEntry_CarriesLicenceAndEvidence_AndNasaIsNeverCleared()
        {
            foreach (var e in Load().entries)
            {
                bool claimed = e.status == "LICENSE_VERIFIED" || e.status == "DOWNLOADED" || e.status == "IMPORTED" || e.status == "REJECTED";
                if (!claimed)
                {
                    continue;
                }

                if (e.status != "REJECTED")
                {
                    Assert.IsNotEmpty(e.license, e.id + " licence");
                    Assert.IsNotEmpty(e.license_url, e.id + " licence url");
                    Assert.IsNotEmpty(e.evidence, e.id + " evidence");
                    Assert.IsNotEmpty(e.exact_asset_url, e.id + " exact url");
                }

                if (e.source_id == "N1")
                {
                    Assert.AreNotEqual("LICENSE_VERIFIED", e.status, e.id + ": NASA licence is conditional, never auto-cleared");
                    StringAssert.Contains("NOT CC0", e.license, e.id);
                    Assert.IsNotEmpty(e.blocker, e.id + " must keep its owner-decision blocker");
                }

                if (e.license != null && e.license.StartsWith("CC Attribution"))
                {
                    Assert.IsNotEmpty(e.author, e.id + ": CC BY needs the author");
                }
            }
        }

        [Test]
        public void ThirdPartyNotices_NameEveryDownloadedPolyHavenAuthor_AndKeepTheNasaCaveat()
        {
            string notices = File.ReadAllText(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "THIRD_PARTY_NOTICES.md")));
            foreach (var e in Load().entries)
            {
                if (e.source_id.StartsWith("P") && (e.status == "DOWNLOADED" || e.status == "IMPORTED") && !string.IsNullOrEmpty(e.author))
                {
                    foreach (string a in e.author.Split(','))
                    {
                        StringAssert.Contains(a.Trim(), notices, e.id + " author missing in THIRD_PARTY_NOTICES");
                    }
                }
            }

            StringAssert.Contains("Not CC0", notices);
            StringAssert.Contains("No NASA endorsement", notices);
        }

        [Test]
        public void PilotSet_WhenBuiltLocally_StaysWithinBudget_AndHasNoMissingMaterials()
        {
            var set = ExternalPilotSet.Load();
            if (set == null)
            {
                Assert.Ignore("the pilot payload is intentionally not committed: run Tools/ExternalAssets (download + prepare) and Space Cleaner/Art/External Assets/Build Pilot");
            }

            Assert.GreaterOrEqual(set.entries.Length, 10);
            foreach (var e in set.entries)
            {
                Assert.IsNotNull(e.prefab, e.id + " prefab");
                Assert.LessOrEqual(e.triangles, 12000, e.id + " triangle budget");
                var side = JsonUtility.FromJson<SideFile>(File.ReadAllText(Path.Combine(Application.dataPath, "SpaceCleaner/Art/External", e.slug, e.slug + ".ea.json")));
                var slots = new List<Material>();
                foreach (var r in e.prefab.GetComponentsInChildren<MeshRenderer>())
                {
                    foreach (var m in r.sharedMaterials)
                    {
                        Assert.IsNotNull(m, e.id + " material slot");
                        slots.Add(m);
                    }
                }

                Assert.AreEqual(side.materials.Length, slots.Count, e.id + " one material per source slot");
                for (int i = 0; i < slots.Count; i++)
                {
                    var src = side.materials[i];
                    var m = slots[i];
                    if (!string.IsNullOrEmpty(src.@base))
                    {
                        Assert.IsNotNull(m.GetTexture("_BaseMap"), e.id + " " + m.name + " base map");
                    }
                    else
                    {
                        Assert.AreEqual(4, src.color.Length, e.id + " " + src.name + " needs the source colour when it has no map");
                        var c = m.GetColor("_BaseColor");
                        Assert.AreEqual(src.color[0], c.r, 0.01f, e.id + " " + m.name + " colour r");
                        Assert.AreEqual(src.color[1], c.g, 0.01f, e.id + " " + m.name + " colour g");
                        Assert.AreEqual(src.color[2], c.b, 0.01f, e.id + " " + m.name + " colour b");
                    }
                }
            }

            foreach (var m in set.materials)
            {
                Assert.IsNotNull(m.material.GetTexture("_BumpMap"), m.slug + " normal");
                Assert.IsNotNull(m.material.GetTexture("_MetallicGlossMap"), m.slug + " metal/smooth");
            }
        }

        /// <summary>Minimal RFC 4180 parser (quotes, doubled quotes, newlines inside fields).</summary>
        private static List<List<string>> ParseCsv(string text)
        {
            var rows = new List<List<string>>();
            var row = new List<string>();
            var cur = new System.Text.StringBuilder();
            bool q = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (q)
                {
                    if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { cur.Append('"'); i++; }
                    else if (c == '"') { q = false; }
                    else { cur.Append(c); }
                }
                else if (c == '"') { q = true; }
                else if (c == ',') { row.Add(cur.ToString()); cur.Clear(); }
                else if (c == '\n' || c == '\r')
                {
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') { i++; }
                    row.Add(cur.ToString()); cur.Clear();
                    rows.Add(row); row = new List<string>();
                }
                else { cur.Append(c); }
            }

            if (cur.Length > 0 || row.Count > 0)
            {
                row.Add(cur.ToString());
                rows.Add(row);
            }

            return rows;
        }
    }
}



using System;
using System.Collections.Generic;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Third-party credits shown on the Credits screen. Data: Resources/Credits.txt (id|title|author|licence|url).
    /// Fonts are always listed; a model source (S..) is listed when the build's external-art overlay uses it, so the
    /// screen names exactly the CC BY / CC0 works that ship. The Windows build refuses to start when an overlay source has
    /// no line here (<see cref="MissingFor"/>), so a model can never ship without its attribution.
    /// </summary>
    public static class CreditsCatalog
    {
        public const string ResourceName = "Credits";
        public const string AlwaysId = "FONT";

        /// <summary>Full pass B: recorded sound packs (Resources/Sfx) ship in every build; their ids start with this.</summary>
        public const string SoundPrefix = "SFX";

        public static bool IsSound(Item it) => it != null && it.Id != null && it.Id.StartsWith(SoundPrefix, System.StringComparison.Ordinal);

        /// <summary>V2.4: the approved interior textures are part of the repository and ship in every build.</summary>
        public const string TexturePrefix = "TEX";

        public static bool IsTexture(Item it) => it != null && it.Id != null && it.Id.StartsWith(TexturePrefix, System.StringComparison.Ordinal);

        /// <summary>V2.4: the approved ready-made models in the art library ship in every build too.</summary>
        public const string ModelPrefix = "MDL";

        public static bool IsLibraryModel(Item it) => it != null && it.Id != null && it.Id.StartsWith(ModelPrefix, System.StringComparison.Ordinal);

        public sealed class Item
        {
            public string Id, Title, Author, Licence, Url;
        }

        private static List<Item> _all;

        public static IReadOnlyList<Item> All
        {
            get
            {
                if (_all == null)
                {
                    var text = Resources.Load<TextAsset>(ResourceName);
                    _all = Parse(text != null ? text.text : string.Empty);
                }

                return _all;
            }
        }

        public static List<Item> Parse(string text)
        {
            var list = new List<Item>();
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                {
                    continue;
                }

                string[] p = line.Split('|');
                if (p.Length < 5)
                {
                    continue;
                }

                list.Add(new Item { Id = p[0].Trim(), Title = p[1].Trim(), Author = p[2].Trim(), Licence = p[3].Trim(), Url = p[4].Trim() });
            }

            return list;
        }

        /// <summary>"S02,S01" → S02, S01.</summary>
        public static IEnumerable<string> SplitSourceIds(string sourceId)
        {
            if (string.IsNullOrEmpty(sourceId))
            {
                yield break;
            }

            foreach (string s in sourceId.Split(',', ';', ' '))
            {
                if (s.Trim().Length > 0)
                {
                    yield return s.Trim();
                }
            }
        }

        /// <summary>Source ids the overlay uses, in first-use order.</summary>
        public static List<string> SourcesOf(ExternalArtOverlay overlay)
        {
            var ids = new List<string>();
            if (overlay == null || overlay.entries == null)
            {
                return ids;
            }

            foreach (var e in overlay.entries)
            {
                foreach (string id in SplitSourceIds(e?.sourceId))
                {
                    if (!ids.Contains(id))
                    {
                        ids.Add(id);
                    }
                }
            }

            foreach (var e in overlay.extras ?? new ExternalArtOverlay.Entry[0])
            {
                foreach (string id in SplitSourceIds(e?.sourceId))
                {
                    if (!ids.Contains(id))
                    {
                        ids.Add(id);
                    }
                }
            }

            if (overlay.hands != null && overlay.hands.right != null)
            {
                foreach (string id in SplitSourceIds(overlay.hands.sourceId))
                {
                    if (!ids.Contains(id))
                    {
                        ids.Add(id);
                    }
                }
            }

            return ids;
        }

        /// <summary>Overlay sources without a credits line (must be empty before a build ships).</summary>
        public static List<string> MissingFor(ExternalArtOverlay overlay, IReadOnlyList<Item> catalog = null)
        {
            catalog ??= All;
            var missing = new List<string>();
            if (overlay != null && overlay.entries != null)
            {
                foreach (var e in overlay.entries)
                {
                    if (e != null && !SplitSourceIds(e.sourceId).GetEnumerator().MoveNext())
                    {
                        missing.Add("(no source id: " + e.role + ")"); // an unknown origin cannot be credited
                    }
                }
            }

            foreach (string id in SourcesOf(overlay))
            {
                if (Find(catalog, id) == null)
                {
                    missing.Add(id);
                }
            }

            return missing;
        }

        /// <summary>What the screen lists: fonts, then every model source of the overlay that ships in this build.</summary>
        public static List<Item> Shipped(ExternalArtOverlay overlay, IReadOnlyList<Item> catalog = null)
        {
            catalog ??= All;
            var list = new List<Item>();
            foreach (var it in catalog)
            {
                if (it.Id == AlwaysId || IsSound(it) || IsTexture(it) || IsLibraryModel(it))
                {
                    list.Add(it);
                }
            }

            foreach (string id in SourcesOf(overlay))
            {
                var it = Find(catalog, id);
                if (it != null && !list.Contains(it))
                {
                    list.Add(it);
                }
            }

            return list;
        }

        /// <summary>
        /// The overlay that is in the build's Resources, also when <c>-sc-ext 0</c> hides it (it still ships, so it is
        /// still credited).
        /// </summary>
        public static ExternalArtOverlay ShippedOverlay() =>
            ExternalArtOverlay.Active != null ? ExternalArtOverlay.Active : Resources.Load<ExternalArtOverlay>(ExternalArtOverlay.ResourceName);

        private static Item Find(IReadOnlyList<Item> catalog, string id)
        {
            foreach (var it in catalog)
            {
                if (string.Equals(it.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return it;
                }
            }

            return null;
        }
    }
}

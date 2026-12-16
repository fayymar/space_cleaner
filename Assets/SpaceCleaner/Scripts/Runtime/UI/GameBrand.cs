using System;
using System.Collections.Generic;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Art Delivery V1, wave F: the game's display name is PROVISIONAL ("SPACE CLEANER" is a working title). Every
    /// player-facing use of the name reads it from one replaceable data file, Resources/SpaceCleanerBrand.txt
    /// (key=value), so a rename is a data edit, not a code change: name per language and the two lines of the
    /// title-screen wordmark. Nothing bakes the name into geometry or textures.
    ///
    /// Deliberately NOT driven from here: PlayerSettings.productName / companyName. Unity derives
    /// Application.persistentDataPath and the PlayerPrefs registry key from them, so changing them would hide the
    /// player's existing saves, settings and key bindings. That rename needs its own decision and a save migration
    /// (docs/art/BRANDING.md).
    /// </summary>
    public static class GameBrand
    {
        public const string ResourcePath = "SpaceCleanerBrand";
        private const string DefaultName = "SPACE CLEANER";

        private static Dictionary<string, string> _values;

        /// <summary>The display name in the current language.</summary>
        public static string Name => Get(UiText.En ? "name.en" : "name.ru", Get("name.en", DefaultName));

        /// <summary>First line of the title-screen wordmark (off-white).</summary>
        public static string WordmarkTop => Get("wordmark.top", "SPACE");

        /// <summary>Second line of the title-screen wordmark (safety orange); may be empty.</summary>
        public static string WordmarkBottom => Get("wordmark.bottom", "CLEANER");

        /// <summary>PROVISIONAL until the owner approves the final name.</summary>
        public static string Status => Get("status", "PROVISIONAL");

        public static bool Provisional => !string.Equals(Status, "FINAL", StringComparison.OrdinalIgnoreCase);

        private static string Get(string key, string fallback)
        {
            if (_values == null)
            {
                var asset = Resources.Load<TextAsset>(ResourcePath);
                _values = Parse(asset != null ? asset.text : null);
            }

            return _values.TryGetValue(key, out var v) && v.Length > 0 ? v : fallback;
        }

        /// <summary>key=value lines; '#' comments and blank lines ignored; later keys win. Never throws.</summary>
        public static Dictionary<string, string> Parse(string text)
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(text))
            {
                return d;
            }

            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#')
                {
                    continue;
                }

                int eq = line.IndexOf('=');
                if (eq <= 0)
                {
                    continue;
                }

                d[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }

            return d;
        }

        /// <summary>Tests: use these values instead of the resource (null = reload the resource).</summary>
        public static void Override(string text)
        {
            _values = text == null ? null : Parse(text);
        }
    }
}

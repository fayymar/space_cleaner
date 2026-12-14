using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M8: translates the names that live in the balance config (debris, wrecks, sectors, upgrades).
    /// The config keeps its Russian names; for English they come from Resources/Localization/names_en.txt,
    /// editorial fixes of the Russian ones from names_ru.txt.
    /// Works on the session's own copy of the balance, never on the config asset.
    /// </summary>
    public static class LocalizedNames
    {
        public const string EnglishResourcePath = "Localization/names_en";

        /// <summary>Editorial corrections of Russian config names (without a new data version); usually almost empty.</summary>
        public const string RussianResourcePath = "Localization/names_ru";

        private static Dictionary<string, string> _english;
        private static Dictionary<string, string> _russian;

        /// <summary>Parses "kind.id = Name" lines; '#' starts a comment. Malformed lines are skipped and reported.</summary>
        public static Dictionary<string, string> Parse(string text, List<string> errors)
        {
            var result = new Dictionary<string, string>();
            if (string.IsNullOrEmpty(text))
            {
                return result;
            }

            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line[0] == '#')
                {
                    continue;
                }

                int eq = line.IndexOf('=');
                string key = eq > 0 ? line.Substring(0, eq).Trim() : string.Empty;
                string value = eq > 0 ? line.Substring(eq + 1).Trim() : string.Empty;
                if (key.Length == 0 || value.Length == 0 || key.IndexOf('.') <= 0)
                {
                    errors?.Add("names line " + (i + 1) + ": expected 'kind.id = Name'");
                    continue;
                }

                result[key] = value;
            }

            return result;
        }

        /// <summary>Remembers the config names of a balance (call once, before any translation).</summary>
        public static Dictionary<string, string> Capture(GameBalance b)
        {
            var names = new Dictionary<string, string>();
            Visit(b, (key, get, set) => names[key] = get());
            return names;
        }

        /// <summary>Renames everything in <paramref name="b"/> for <paramref name="language"/>; Russian restores the captured names.</summary>
        public static void Apply(GameBalance b, Dictionary<string, string> original, GameLanguage language)
        {
            var english = language == GameLanguage.English ? English() : null;
            var russian = language == GameLanguage.English ? null : Russian();
            Visit(b, (key, get, set) =>
            {
                if (english != null && english.TryGetValue(key, out string en))
                {
                    set(en);
                }
                else if (russian != null && russian.TryGetValue(key, out string fixedRu))
                {
                    set(fixedRu); // editorial fix of a config name, the data itself stays as saved
                }
                else if (original != null && original.TryGetValue(key, out string ru))
                {
                    set(ru);
                }
            });
        }

        private static Dictionary<string, string> English()
        {
            if (_english == null)
            {
                var asset = Resources.Load<TextAsset>(EnglishResourcePath);
                var errors = new List<string>();
                _english = Parse(asset != null ? asset.text : string.Empty, errors);
                foreach (string e in errors)
                {
                    Debug.LogWarning("[SpaceCleaner] " + e);
                }
            }

            return _english;
        }

        private static Dictionary<string, string> Russian()
        {
            if (_russian == null)
            {
                var asset = Resources.Load<TextAsset>(RussianResourcePath);
                var errors = new List<string>();
                _russian = Parse(asset != null ? asset.text : string.Empty, errors);
                foreach (string e in errors)
                {
                    Debug.LogWarning("[SpaceCleaner] " + e);
                }
            }

            return _russian;
        }

        private delegate void NameVisitor(string key, System.Func<string> get, System.Action<string> set);

        private static void Visit(GameBalance b, NameVisitor visit)
        {
            if (b == null)
            {
                return;
            }

            visit("sector.landing", () => b.LandingSectorName, v => b.LandingSectorName = v);
            foreach (var s in b.Sectors ?? new List<SectorDefinition>())
            {
                var item = s;
                visit("sector." + item.Id, () => item.DisplayName, v => item.DisplayName = v);
            }

            foreach (var d in b.DebrisTypes ?? new List<DebrisTypeDefinition>())
            {
                var item = d;
                visit("debris." + item.Id, () => item.DisplayName, v => item.DisplayName = v);
            }

            foreach (var w in b.WreckTypes ?? new List<WreckTypeDefinition>())
            {
                var item = w;
                visit("wreck." + item.Id, () => item.DisplayName, v => item.DisplayName = v);
            }

            foreach (var u in b.Upgrades ?? new List<UpgradeDefinition>())
            {
                var item = u;
                visit("upgrade." + item.Id, () => item.DisplayName, v => item.DisplayName = v);
            }

            // M12: research components and technologies (name and description).
            foreach (var c in b.Research?.Components ?? new List<ComponentDefinition>())
            {
                var item = c;
                visit("component." + item.Id, () => item.DisplayName, v => item.DisplayName = v);
            }

            foreach (var t in b.Research?.Techs ?? new List<TechDefinition>())
            {
                var item = t;
                visit("tech." + item.Id, () => item.DisplayName, v => item.DisplayName = v);
                visit("techdesc." + item.Id, () => item.Description, v => item.Description = v);
            }
        }
    }
}

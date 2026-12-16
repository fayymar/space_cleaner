using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Automated localization / typography check. Collects every player-facing string the game can build — all
    /// <see cref="UiText"/> properties and methods (methods are called with sample arguments: 0, 1, 2, 5, 21, large
    /// numbers, every enum value), the balance names in Russian and their English translations — and reports:
    /// missing translations, empty strings, raw placeholders / ids / class names, wrong-language text, straight or
    /// English quotes in Russian, double / edge spaces, debug wording and characters the UI font cannot draw.
    /// Used by the EditMode test and the batch report (`LocalizationAuditCommand`). Not a substitute for looking at
    /// the screens.
    /// </summary>
    public static class LocalizationAudit
    {
        public sealed class Entry
        {
            public string Key;
            public string Ru;
            public string En;
        }

        public sealed class Issue
        {
            public string Key;
            public string Language;
            public string Kind;
            public string Text;

            public override string ToString() => Kind + " [" + Language + "] " + Key + ": «" + Text + "»";
        }

        /// <summary>Latin tokens allowed inside Russian text (technical marks, keys, units, brand names).</summary>
        public static readonly HashSet<string> LatinAllowedInRussian = new HashSet<string>(StringComparer.Ordinal)
        {
            "Mk", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "FPS", "HUD", "VSync", "E", "F", "T", "J", "Esc", "Shift", "Ctrl", "Tab",
            "Space", "W", "A", "S", "D", "F2", "Alt", "SPACE", "CLEANER", "HD", "Full", "QHD", "UWQHD", "WUXGA", "WQXGA", "UW", "FHD", "DFHD",
            "UW4K", "DQHD", "DUHD", "K", "v", "x", "O", "WASD", "English", "Language", "Unity", "LMB", "RMB", "B", "Q", "F1", "SOS",
        };

        private static readonly Regex Placeholder = new Regex(@"\{\d*\}|\{[a-zA-Z_]+\}|%s|%d", RegexOptions.Compiled);
        private static readonly Regex IdLike = new Regex(@"\b[a-z]+_[a-z0-9_]+\b", RegexOptions.Compiled);
        private static readonly Regex LatinWord = new Regex(@"[A-Za-z][A-Za-z0-9]*", RegexOptions.Compiled);
        private static readonly Regex Cyrillic = new Regex(@"[Ѐ-ӿ]", RegexOptions.Compiled);
        private static readonly string[] DebugWords = { "TODO", "FIXME", "debug", "Debug", "отладк", "NaN", "Infinity", "System.", "null", "Exception" };

        private static readonly object[] IntSamples = { 0, 1, 2, 5, 21, 1234567 };

        /// <summary>Every string UiText can produce, in Russian and English (same key = same member and arguments).</summary>
        public static List<Entry> Collect()
        {
            var saved = GameSettings.Language;
            var map = new Dictionary<string, Entry>(StringComparer.Ordinal);
            try
            {
                foreach (var lang in new[] { GameLanguage.Russian, GameLanguage.English })
                {
                    GameSettings.Language = lang;
                    foreach (var (key, text) in Produce())
                    {
                        if (!map.TryGetValue(key, out var e))
                        {
                            e = new Entry { Key = key };
                            map[key] = e;
                        }

                        if (lang == GameLanguage.Russian)
                        {
                            e.Ru = text;
                        }
                        else
                        {
                            e.En = text;
                        }
                    }
                }
            }
            finally
            {
                GameSettings.Language = saved;
            }

            var list = new List<Entry>(map.Values);
            list.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            return list;
        }

        private static IEnumerable<(string key, string text)> Produce()
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
            foreach (var p in typeof(UiText).GetProperties(flags))
            {
                if (p.PropertyType == typeof(string) && p.GetIndexParameters().Length == 0)
                {
                    yield return ("UiText." + p.Name, Safe(() => (string)p.GetValue(null)));
                }
            }

            foreach (var m in typeof(UiText).GetMethods(flags))
            {
                if (m.ReturnType != typeof(string) || m.IsSpecialName || m.ContainsGenericParameters)
                {
                    continue;
                }

                foreach (var args in Samples(m.GetParameters()))
                {
                    string key = "UiText." + m.Name + "(" + string.Join(",", Array.ConvertAll(args, a => a is string ? "<name>" : Convert.ToString(a, CultureInfo.InvariantCulture))) + ")";
                    yield return (key, Safe(() => (string)m.Invoke(null, args)));
                }
            }

            // balance names (Russian in the config, English from names_en.txt)
            var b = GameBalance.CreatePrototypeDefaults();
            var original = LocalizedNames.Capture(b);
            LocalizedNames.Apply(b, original, GameSettings.Language);
            foreach (var kv in LocalizedNames.Capture(b))
            {
                yield return ("Name." + kv.Key, kv.Value);
            }
        }

        private static string Safe(Func<string> f)
        {
            try
            {
                return f();
            }
            catch (Exception e)
            {
                return "!! " + (e.InnerException ?? e).GetType().Name;
            }
        }

        /// <summary>Argument sets for a method: every enum value / a few numbers / both booleans; null when unsupported.</summary>
        private static IEnumerable<object[]> Samples(ParameterInfo[] ps)
        {
            if (ps.Length == 0)
            {
                yield return Array.Empty<object>();
                yield break;
            }

            if (ps.Length > 3)
            {
                yield break;
            }

            var options = new List<object[]>();
            foreach (var p in ps)
            {
                var opts = OptionsFor(p.ParameterType);
                if (opts == null)
                {
                    yield break; // a type we cannot fake (records, sessions…): covered by the screenshots
                }

                options.Add(opts);
            }

            // first parameter varies, the others take their first sample (keeps the count small)
            foreach (var first in options[0])
            {
                var args = new object[ps.Length];
                args[0] = first;
                for (int i = 1; i < ps.Length; i++)
                {
                    args[i] = options[i][Math.Min(1, options[i].Length - 1)];
                }

                yield return args;
            }
        }

        private static object[] OptionsFor(Type t)
        {
            if (t == typeof(int))
            {
                return IntSamples;
            }

            if (t == typeof(long))
            {
                return new object[] { 0L, 1L, 2L, 5L, 21L, 1_250_000L };
            }

            if (t == typeof(float))
            {
                return new object[] { 0f, 1f, 2.5f, 90f };
            }

            if (t == typeof(double))
            {
                return new object[] { 0.0, 0.0004, 0.014, 1.0, 95.5 };
            }

            if (t == typeof(bool))
            {
                return new object[] { false, true };
            }

            if (t.IsEnum)
            {
                var values = Enum.GetValues(t);
                var r = new object[values.Length];
                values.CopyTo(r, 0);
                return r.Length > 0 ? r : null;
            }

            if (t == typeof(string))
            {
                return new object[] { GameSettings.Language == GameLanguage.English ? "Landing Zone" : "Зона высадки" };
            }

            return null;
        }

        /// <summary>Runs all checks; <paramref name="font"/> (the UI font) is used for missing glyphs when given.</summary>
        public static List<Issue> Check(List<Entry> entries, Font font)
        {
            var issues = new List<Issue>();
            foreach (var e in entries)
            {
                CheckOne(e.Key, "ru", e.Ru, issues, font, true);
                CheckOne(e.Key, "en", e.En, issues, font, false);
                if (e.Ru != null && e.En != null && e.Ru.Length > 12 && e.Ru == e.En && Cyrillic.IsMatch(e.Ru))
                {
                    issues.Add(new Issue { Key = e.Key, Language = "en", Kind = "missing-translation", Text = e.En });
                }
            }

            return issues;
        }

        private static void CheckOne(string key, string lang, string s, List<Issue> issues, Font font, bool russian)
        {
            void Add(string kind) => issues.Add(new Issue { Key = key, Language = lang, Kind = kind, Text = s });
            if (s == null)
            {
                Add("missing");
                return;
            }

            if (s.StartsWith("!! ", StringComparison.Ordinal))
            {
                Add("throws");
                return;
            }

            if (s.Trim().Length == 0)
            {
                if (!key.Contains("(")) // methods may legitimately return "" for "nothing to show"
                {
                    Add("empty");
                }

                return;
            }

            if (Placeholder.IsMatch(s))
            {
                Add("placeholder");
            }

            foreach (string w in DebugWords)
            {
                if (s.Contains(w))
                {
                    Add("debug-or-raw:" + w);
                    break;
                }
            }

            var id = IdLike.Match(s);
            if (id.Success && !s.Contains("space_cleaner"))
            {
                Add("raw-id:" + id.Value);
            }

            if (s != s.Trim() && !s.EndsWith("  ", StringComparison.Ordinal))
            {
                Add("edge-space");
            }

            // two or three spaces are deliberate column separators in HUD lines; a space before punctuation is a typo
            if (Regex.IsMatch(s, @"[^\s] [,.:;!?](\s|$)") && !s.Contains(" ..."))
            {
                Add("space-before-punctuation");
            }

            if (russian)
            {
                if (s.IndexOf('"') >= 0 || s.IndexOf('“') >= 0 || s.IndexOf('”') >= 0)
                {
                    Add("ru-quotes");
                }

                foreach (Match m in LatinWord.Matches(s))
                {
                    if (!LatinAllowedInRussian.Contains(m.Value) && !Regex.IsMatch(m.Value, @"^\d"))
                    {
                        Add("latin-in-ru:" + m.Value);
                        break;
                    }
                }
            }
            else if (Cyrillic.IsMatch(s) && !s.Contains("Русский") && !s.Contains("Язык")) // the language picker names each language in itself
            {
                Add("cyrillic-in-en");
            }

            if (font != null)
            {
                foreach (char c in s)
                {
                    if (c >= ' ' && !char.IsWhiteSpace(c) && !font.HasCharacter(c))
                    {
                        Add("glyph-missing:U+" + ((int)c).ToString("X4"));
                        break;
                    }
                }
            }
        }

        /// <summary>A markdown report (counts per kind and the list).</summary>
        public static string Report(List<Entry> entries, List<Issue> issues)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Localization audit");
            sb.AppendLine();
            sb.AppendLine("Strings checked: " + entries.Count + " keys × 2 languages = " + entries.Count * 2 + ". Issues: " + issues.Count + ".");
            sb.AppendLine();
            var byKind = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (var i in issues)
            {
                string k = i.Kind.Split(':')[0];
                byKind[k] = byKind.TryGetValue(k, out int n) ? n + 1 : 1;
            }

            foreach (var kv in byKind)
            {
                sb.AppendLine("- " + kv.Key + ": " + kv.Value);
            }

            sb.AppendLine();
            foreach (var i in issues)
            {
                sb.AppendLine("- " + i);
            }

            return sb.ToString();
        }
    }
}

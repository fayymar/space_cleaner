using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>M8: the English texts match the Russian ones in everything except the words.</summary>
    public class LocalizationFileTests
    {
        private static string ReadResource(string folder, string file)
        {
            foreach (var start in new[] { Directory.GetCurrentDirectory(), TestContext.CurrentContext.TestDirectory })
            {
                var dir = new DirectoryInfo(start);
                while (dir != null)
                {
                    string path = Path.Combine(dir.FullName, "Assets", "SpaceCleaner", "Resources", folder, file);
                    if (File.Exists(path))
                    {
                        return File.ReadAllText(path);
                    }

                    dir = dir.Parent;
                }
            }

            Assert.Fail("Resource file not found: " + folder + "/" + file);
            return null;
        }

        private static StoryDatabase Parse(string file)
        {
            var errors = new List<string>();
            var db = StoryDatabase.Parse(ReadResource("Story", file), errors);
            Assert.That(errors, Is.Empty, file);
            return db;
        }

        private static string Conditions(List<StoryCondition> list) => string.Join(" ; ", list.Select(c => c.ToString()));

        private static string Effects(StoryOption o)
            => string.Join(",", o.Relations.OrderBy(p => p.Key).Select(p => p.Key + p.Value)) + "|" + string.Join(",", o.SetFlags) + "|" + o.Credits;

        [Test]
        public void EnglishStory_HasTheSameIdsConditionsAndEffects()
        {
            var ru = Parse("story_ru.txt");
            var en = Parse("story_en.txt");

            Assert.That(en.Messages.Select(m => m.Id), Is.EqualTo(ru.Messages.Select(m => m.Id)), "Same messages in the same order.");
            foreach (var r in ru.Messages)
            {
                var e = en.FindMessage(r.Id);
                Assert.That(e.Channel, Is.EqualTo(r.Channel), r.Id);
                Assert.That(Conditions(e.When), Is.EqualTo(Conditions(r.When)), r.Id);
                Assert.That(e.OnlyFromSecret, Is.EqualTo(r.OnlyFromSecret), r.Id);
                Assert.That(e.Options.Select(o => o.Id), Is.EqualTo(r.Options.Select(o => o.Id)), r.Id);
                for (int i = 0; i < r.Options.Count; i++)
                {
                    Assert.That(Effects(e.Options[i]), Is.EqualTo(Effects(r.Options[i])), r.Id + "/" + r.Options[i].Id);
                }

                Assert.That(e.Text, Is.Not.Empty, r.Id);
            }

            Assert.That(en.Secrets.Select(x => x.Id + "@" + x.SectorId + ":" + x.Offset.X + "," + x.Offset.Y + "," + x.Offset.Z + ">" + x.MessageId),
                Is.EqualTo(ru.Secrets.Select(x => x.Id + "@" + x.SectorId + ":" + x.Offset.X + "," + x.Offset.Y + "," + x.Offset.Z + ">" + x.MessageId)));
            Assert.That(en.Endings.Select(x => x.Id + "/" + x.Priority + "/" + Conditions(x.When)),
                Is.EqualTo(ru.Endings.Select(x => x.Id + "/" + x.Priority + "/" + Conditions(x.When))));
        }

        [Test]
        public void EnglishStory_HasNoCyrillicLeft()
        {
            string text = ReadResource("Story", "story_en.txt");
            int line = 1;
            foreach (char c in text)
            {
                if (c == '\n')
                {
                    line++;
                }

                Assert.That(c >= 'Ѐ' && c <= 'ӿ', Is.False, "Cyrillic letter on line " + line);
            }
        }

        [Test]
        public void EnglishNames_CoverEveryItemOfTheDefaultConfig()
        {
            var names = new Dictionary<string, string>();
            foreach (string raw in ReadResource("Localization", "names_en.txt").Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#')
                {
                    continue;
                }

                int eq = line.IndexOf('=');
                Assert.That(eq, Is.GreaterThan(0), "Malformed line: " + line);
                names[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }

            var b = GameBalance.CreatePrototypeDefaults();
            var keys = new List<string> { "sector.landing" };
            keys.AddRange(b.Sectors.Select(x => "sector." + x.Id));
            keys.AddRange(b.DebrisTypes.Select(x => "debris." + x.Id));
            keys.AddRange(b.WreckTypes.Select(x => "wreck." + x.Id));
            keys.AddRange(b.Upgrades.Select(x => "upgrade." + x.Id));
            keys.AddRange(b.Research.Components.Select(x => "component." + x.Id)); // M12
            keys.AddRange(b.Research.Techs.Select(x => "tech." + x.Id));
            keys.AddRange(b.Research.Techs.Select(x => "techdesc." + x.Id));
            foreach (string key in keys)
            {
                Assert.That(names.ContainsKey(key), Is.True, "No English name for " + key);
                Assert.That(names[key].Any(c => c >= 'Ѐ' && c <= 'ӿ'), Is.False, key);
            }

            Assert.That(names.Keys.Except(keys), Is.Empty, "Names for items that the config does not have.");
        }
    }
}

using System.Linq;
using NUnit.Framework;
using SpaceCleaner.EditorTools;
using SpaceCleaner.Gameplay;
using UnityEditor;
using UnityEngine;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>
    /// Localization / typography audit of every string the game builds (UiText + balance names), both languages,
    /// plus the notification queue rules. Excluded from the .NET project (needs UnityEngine).
    /// </summary>
    public class UiTextAuditTests
    {
        [SetUp]
        public void SetUp() => GameSettings.UseInMemoryDefaults(true);

        [TearDown]
        public void TearDown() => GameSettings.UseInMemoryDefaults(false);

        private static System.Collections.Generic.List<LocalizationAudit.Issue> Issues()
        {
            var font = AssetDatabase.LoadAssetAtPath<Font>(LocalizationAuditCommand.FontPath);
            return LocalizationAudit.Check(LocalizationAudit.Collect(), font);
        }

        [Test]
        public void TheAudit_SeesThousandsOfStrings_InBothLanguages()
        {
            var entries = LocalizationAudit.Collect();
            Assert.That(entries.Count, Is.GreaterThan(700)); // ~800 per language after unused strings were removed
            Assert.That(entries.Count(e => e.Ru != null && e.En != null), Is.EqualTo(entries.Count), "every key exists in both languages");
        }

        [TestCase("throws")]
        [TestCase("missing")]
        [TestCase("empty")]
        [TestCase("placeholder")]
        [TestCase("raw-id")]
        [TestCase("debug-or-raw")]
        [TestCase("glyph-missing")]
        [TestCase("cyrillic-in-en")]
        [TestCase("latin-in-ru")]
        [TestCase("missing-translation")]
        [TestCase("ru-quotes")]
        [TestCase("space-before-punctuation")]
        [TestCase("edge-space")]
        public void NoStringHas(string kind)
        {
            var found = Issues().Where(i => i.Kind.StartsWith(kind)).Select(i => i.ToString()).Take(25).ToList();
            Assert.That(found, Is.Empty, string.Join("\n", found));
        }

        [Test]
        public void TheUiFont_HasEveryCyrillicLetter_AndTheTypographicMarks()
        {
            var font = AssetDatabase.LoadAssetAtPath<Font>(LocalizationAuditCommand.FontPath);
            Assert.That(font, Is.Not.Null, "Play-Regular.ttf (SIL OFL) is in Art/Fonts");
            string needed = "АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдеёжзийклмнопрстуфхцчшщъыьэюя«»—–…×№₂°%";
            foreach (char c in needed)
            {
                Assert.That(font.HasCharacter(c), Is.True, "missing glyph " + c);
            }
        }

        [Test]
        public void Notifications_ShowAtMostTwo_ImportantFirst_RepeatsMerge()
        {
            var q = new NotificationQueue();
            q.Post("Куплено: Магнит", false, 4f, 0f);
            q.Post("Куплено: Плазменный резак", false, 4f, 0f);
            q.Post("Кислород на исходе!", true, 4f, 0f);
            q.Post("Куплено: Магнит", false, 4f, 0.1f);
            q.Tick(0.2f);
            Assert.That(q.Visible.Count, Is.EqualTo(2));
            Assert.That(q.Visible.Any(n => n.Important), Is.True, "the warning jumps the queue");
            Assert.That(q.All.Count, Is.EqualTo(3), "the repeat merged, nothing duplicated");
            Assert.That(q.All.First(n => n.Text.StartsWith("Куплено: Магнит")).Count, Is.EqualTo(2));

            // the waiting one is shown when a slot frees, and gets its own full time
            q.Tick(30f);
            Assert.That(q.Visible.Count, Is.EqualTo(1));
            float shownAt = q.Visible[0].ShownAt;
            Assert.That(shownAt, Is.EqualTo(30f));
            q.Tick(31f);
            Assert.That(q.Visible.Count, Is.EqualTo(1), "still up: its time counts from when it appeared");
        }

        [Test]
        public void RussianNameFixes_ApplyOnScreen_AndLeaveTheConfigDataAlone()
        {
            var b = SpaceCleaner.Core.GameBalance.CreatePrototypeDefaults();
            var original = LocalizedNames.Capture(b);
            Assert.That(original["tech.t_cargo_5"], Is.EqualTo("Грузовой отсек «Баржа»"), "the data keeps its saved name");

            LocalizedNames.Apply(b, original, GameLanguage.Russian);
            var shown = LocalizedNames.Capture(b);
            Assert.That(shown["tech.t_cargo_5"], Is.EqualTo("Трюм «Баржа»"));
            Assert.That(shown["upgrade.capacity_5"], Is.EqualTo("Трюм «Баржа»"));
            Assert.That(shown["techdesc.t_lamp_1"], Is.EqualTo("Дальнобойный фонарь на шлеме."));

            LocalizedNames.Apply(b, original, GameLanguage.English);
            Assert.That(LocalizedNames.Capture(b)["tech.t_cargo_5"], Is.EqualTo("Hold “Barge”"));
        }

        [Test]
        public void MagnetStatus_NamesWhatItPulls_WithTheRightRussianForm()
        {
            var keep = GameSettings.Language;
            try
            {
                GameSettings.Language = GameLanguage.Russian;
                Assert.That(UiText.MagnetStatus(1), Is.EqualTo("Магнит: тянет 1 обломок"));
                Assert.That(UiText.MagnetStatus(3), Is.EqualTo("Магнит: тянет 3 обломка"));
                Assert.That(UiText.MagnetStatus(12), Is.EqualTo("Магнит: тянет 12 обломков"));
            }
            finally
            {
                GameSettings.Language = keep;
            }
        }

        [Test]
        public void Notifications_ACriticalMessage_PushesOthersOff()
        {
            var q = new NotificationQueue();
            q.Post("Радио: длинное сюжетное сообщение", true, 9f, 0f);
            q.Post("Открыт новый сектор", true, 9f, 0f);
            q.Tick(0f);
            q.Post("Вы погибли. Груз потерян.", false, 7f, 1f, critical: true);
            q.Tick(1f);
            q.Tick(1f + NotificationQueue.FadeSeconds + 0.05f);
            Assert.That(q.Visible.Any(n => n.Critical), Is.True, "the death message is on screen within a fade");
        }
        [Test]
        public void Notifications_CriticalHasItsOwnLane_ShownAtOnce_WithoutCuttingTheTwoOrdinary()
        {
            // M15.1: ordinary messages top right (≤ 2), critical in the centre lane, one at a time
            var q = new NotificationQueue();
            q.Post("one", false, 9f, 0f);
            q.Post("two", false, 9f, 0f);
            q.Post("three waits", false, 9f, 0f);
            q.Tick(0f);
            q.Post("death", false, 7f, 1f, critical: true);
            q.Post("second critical waits", false, 7f, 1f, critical: true);
            q.Tick(1f);
            Assert.That(q.Visible.Count(n => n.Critical), Is.EqualTo(1), "one critical at a time, at once");
            Assert.That(q.Visible.Count(n => !n.Critical), Is.EqualTo(2), "the ordinary two stay");
            Assert.That(q.Visible.Any(n => n.Text == "three waits"), Is.False);
        }

        [Test]
        public void Notifications_LongTextsStayLonger_AndTheQueueIsBounded()
        {
            Assert.That(NotificationQueue.ReadingSeconds(new string('а', 160), 4f), Is.GreaterThan(9f));
            Assert.That(NotificationQueue.ReadingSeconds("Груз полон", 4f), Is.EqualTo(4f));
            var q = new NotificationQueue();
            for (int i = 0; i < 20; i++)
            {
                q.Post("Сообщение " + i, false, 4f, 0f);
            }

            Assert.That(q.All.Count, Is.LessThanOrEqualTo(NotificationQueue.MaxQueued));
        }
    }
}

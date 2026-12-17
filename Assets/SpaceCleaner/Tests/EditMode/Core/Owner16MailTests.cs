using System.Collections.Generic;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>
    /// Owner requirements 7 and 8: mailbox categories and importance, arrival time, archive that can never hide a decision,
    /// everything persisted, and saves made before these fields still load.
    /// </summary>
    public class Owner16MailTests
    {
        private const string Mail = @"
@message vega_note
channel = terminal
from = ВЕГА
title = Shift report
text:
Report.

@message letter
channel = letter
from = Mum
title = Hi
text:
Hello.

@message box
channel = blackbox
when = never
text:
Static.

@message tech
channel = terminal
from = Ship systems
title = Filters
category = technical
text:
Filters.

@message ask
channel = radio
from = ВЕГА
title = Question
when = read vega_note
text:
Yes or no?
choice yes = Yes | flag:yes
choice no = No | flag:no
";

        private static StoryDirector Director(out GameSession s)
        {
            var errors = new List<string>();
            var db = StoryDatabase.Parse(Mail, errors);
            Assert.That(errors, Is.Empty);
            s = GameSession.CreateNew(TestBalances.TinySectors());
            return new StoryDirector(s, db);
        }

        [Test]
        public void Categories_FollowChannelAndSender_AndTheFileCanSetThem()
        {
            var db = StoryDatabase.Parse(Mail, new List<string>());
            Assert.That(MailCategories.Of(db.FindMessage("vega_note")), Is.EqualTo(MailCategory.Vega));
            Assert.That(MailCategories.Of(db.FindMessage("letter")), Is.EqualTo(MailCategory.Personal));
            Assert.That(MailCategories.Of(db.FindMessage("box")), Is.EqualTo(MailCategory.Intercepted));
            Assert.That(MailCategories.Of(db.FindMessage("tech")), Is.EqualTo(MailCategory.Technical));
            Assert.That(MailCategories.IsImportant(db.FindMessage("ask")), Is.True, "a decision is always important");
            Assert.That(MailCategories.IsImportant(db.FindMessage("letter")), Is.False);
        }

        [Test]
        public void UnknownCategory_IsAReportedError()
        {
            var errors = new List<string>();
            StoryDatabase.Parse("@message x\ncategory = gossip\ntext:\nx\n", errors);
            Assert.That(errors, Has.Count.EqualTo(1));
        }

        [Test]
        public void Arrival_IsTimed_AndArchiveNeverHidesAnUnansweredQuestion()
        {
            var d = Director(out var s);
            s.Tick(90, true);
            d.Update();
            Assert.That(s.Story.DeliveredAt["vega_note"], Is.EqualTo(90).Within(1));
            Assert.That(d.Archive("vega_note"), Is.False, "unread mail stays in the inbox");
            d.MarkRead("vega_note");
            Assert.That(d.Archive("vega_note"), Is.True);
            Assert.That(d.Archive("vega_note"), Is.False, "once");
            d.Update();
            d.MarkRead("ask");
            Assert.That(d.Archive("ask"), Is.False, "an answer is still due");
            d.Choose("ask", "yes");
            Assert.That(d.Archive("ask"), Is.True);
            Assert.That(d.Unarchive("ask"), Is.True);
            Assert.That(s.Story.Read.Contains("vega_note"), Is.True, "archived mail stays read: conditions on 'read' are unaffected");
        }

        [Test]
        public void TimesAndArchive_SurviveSaving()
        {
            var d = Director(out var s);
            s.Tick(130, true);
            d.Update();
            d.MarkRead("vega_note");
            d.Archive("vega_note");
            d.Update(); // reading delivers the follow-up before the save, as in the game (story ticks every second)
            string text = SaveSerializer.Serialize(s.CreateSaveData(default, "t"));
            Assert.That(SaveSerializer.TryDeserialize(text, out var data, out string error), Is.True, error);
            var r = GameSession.TryRestore(TestBalances.TinySectors(), data, out error);
            Assert.That(error, Is.Null.Or.Empty);
            Assert.That(r.Story.DeliveredAt["vega_note"], Is.EqualTo(130).Within(1));
            Assert.That(r.Story.Archived.Contains("vega_note"), Is.True);
            var d2 = new StoryDirector(r, StoryDatabase.Parse(Mail, new List<string>()));
            Assert.That(d2.Update(), Is.Zero, "nothing arrives twice");
        }

        [Test]
        public void OlderSave_WithoutTheNewKeys_StillLoads()
        {
            var d = Director(out var s);
            s.Tick(10, true);
            d.Update();
            string text = SaveSerializer.Serialize(s.CreateSaveData(default, "t"));
            var body = new System.Text.StringBuilder();
            foreach (var line in text.Split('\n'))
            {
                if (line.Length > 0 && !line.StartsWith("story.times=") && !line.StartsWith("story.archived=") && !line.StartsWith("checksum="))
                {
                    body.Append(line).Append('\n');
                }
            }

            string old = body + "checksum=" + SaveSerializer.Checksum(body.ToString()) + "\n"; // an honest older file, correctly signed
            Assert.That(SaveSerializer.TryDeserialize(old, out var data, out string error), Is.True, error);
            var r = GameSession.TryRestore(TestBalances.TinySectors(), data, out error);
            Assert.That(error, Is.Null.Or.Empty);
            Assert.That(r.Story.Delivered, Is.EqualTo(s.Story.Delivered));
            Assert.That(r.Story.DeliveredAt, Is.Empty, "unknown time, not a made-up one");
        }
    }
}

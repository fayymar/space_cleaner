using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SpaceCleaner.Core;
using SpaceCleaner.Core.V2;

namespace SpaceCleaner.Tests.V2
{
    /// <summary>Letters on the wrist computer: texts, order, pauses, answers, saving.</summary>
    public class V2MailTests
    {
        private static StoryDatabase Load(string file)
        {
            string dir = TestContext.CurrentContext.TestDirectory;
            for (var d = new DirectoryInfo(dir); d != null; d = d.Parent)
            {
                string path = Path.Combine(d.FullName, "Assets", "SpaceCleaner", "Resources", "Story", file);
                if (File.Exists(path))
                {
                    var errors = new List<string>();
                    var db = StoryDatabase.Parse(File.ReadAllText(path), errors);
                    Assert.That(errors, Is.Empty, file);
                    return db;
                }
            }

            // inside Unity the test directory may lie elsewhere: the working directory is the project
            var e = new List<string>();
            var fromProject = StoryDatabase.Parse(File.ReadAllText(Path.Combine("Assets", "SpaceCleaner", "Resources", "Story", file)), e);
            Assert.That(e, Is.Empty, file);
            return fromProject;
        }

        private static V2Game NewGame(ulong seed = 5) => new V2Game(V2WorldConfig.Default(seed));

        private static void Clear(V2Game g, int sector, int count)
        {
            var ids = Enumerable.Range(0, g.Specs.Length).Where(id => g.Sectors.SectorOf[id] == sector && g.Ledger.IsInField(id)).Take(count).ToList();
            foreach (int id in ids)
            {
                Assert.That(g.Ledger.TryPickUp(id, 1), Is.True);
            }

            g.DeliverAll(ids, 1);
        }

        /// <summary>Plays on without doing anything; returns what arrives.</summary>
        private static List<string> Wait(V2Game g, V2Mail mail, double seconds, bool free = true)
        {
            var got = new List<string>();
            for (double t = 0; t < seconds; t += 0.5)
            {
                g.Advance(0.5);
                var m = mail.Tick(0.5, free);
                if (m != null)
                {
                    got.Add(m.Id);
                }
            }

            return got;
        }

        [Test]
        public void BothLanguages_HaveTheSameLetters_ConditionsAndAnswers()
        {
            var ru = Load("v2_mail_ru.txt");
            var en = Load("v2_mail_en.txt");
            string Shape(StoryMessage m) => m.Id + "|" + m.Channel + "|" + string.Join(";", m.When) + "|"
                                            + string.Join(";", m.Options.Select(o => o.Id + string.Join(",", o.Relations) + string.Join(",", o.SetFlags)));
            Assert.That(en.Messages.Select(Shape), Is.EqualTo(ru.Messages.Select(Shape)));
            Assert.That(ru.Messages, Is.Not.Empty);
            Assert.That(ru.Secrets.Count + ru.Endings.Count, Is.Zero, "no secrets and no other endings in this version");
        }

        [Test]
        public void EveryCondition_IsOneThisVersionKnows_AndNoAnswerPays()
        {
            var g = NewGame();
            foreach (var m in Load("v2_mail_ru.txt").Messages)
            {
                Assert.That(m.From, Is.Not.Empty, m.Id);
                Assert.That(m.Title, Is.Not.Empty, m.Id);
                foreach (var c in m.When)
                {
                    Assert.That(new[] { "minutes", "clean", "fuel", "upgrade", "unlocked", "sector", "read", "choice", "flag", "relation" }, Does.Contain(c.Kind), m.Id);
                    if (c.Kind == "upgrade")
                    {
                        Assert.That(g.Catalog.Find(c.Arg), Is.Not.Null, m.Id + ": " + c.Arg);
                    }

                    if (c.Kind == "unlocked" || c.Kind == "sector")
                    {
                        Assert.That(V2Mail.SectorIndex(c.Arg), Is.GreaterThanOrEqualTo(0), m.Id + ": " + c.Arg);
                    }
                }

                Assert.That(m.Options.Sum(o => o.Credits), Is.Zero, m.Id);
                Assert.That(m.Options.Count, Is.LessThanOrEqualTo(3), m.Id + ": the screen has room for three answers");
            }
        }

        [Test]
        public void FirstMinutes_ContractThenMira_OneAtATime()
        {
            var g = NewGame();
            var mail = new V2Mail(g, Load("v2_mail_ru.txt"));
            Assert.That(Wait(g, mail, 10), Is.Empty);
            Assert.That(Wait(g, mail, 10), Is.EqualTo(new[] { "contract_update" }));
            Clear(g, 0, 200);
            Assert.That(Wait(g, mail, V2Mail.GapSeconds - 15), Is.Empty, "the pause between two letters");
            Assert.That(Wait(g, mail, 30), Is.EqualTo(new[] { "first_burn" }));
            Assert.That(Wait(g, mail, 360), Is.EqualTo(new[] { "letter_mira_1" }));
            Assert.That(mail.UnreadCount, Is.EqualTo(3));
            Assert.That(mail.NewestUnread.Id, Is.EqualTo("letter_mira_1"));
        }

        [Test]
        public void NothingArrives_WhileTheScreenIsTaken_NorRightAfter()
        {
            var g = NewGame();
            var mail = new V2Mail(g, Load("v2_mail_ru.txt"));
            Assert.That(Wait(g, mail, 120, free: false), Is.Empty, "cutscene, shop, PDA");
            Assert.That(Wait(g, mail, V2Mail.CalmSeconds - 1), Is.Empty);
            Assert.That(Wait(g, mail, 3), Is.EqualTo(new[] { "contract_update" }));
        }

        [Test]
        public void Answer_IsFinal_IsRemembered_AndPaysNothing()
        {
            var g = NewGame();
            var mail = new V2Mail(g, Load("v2_mail_ru.txt"));
            Assert.That(mail.Answer("letter_mira_2", "truth"), Is.False, "it has not arrived");
            mail.Deliver(mail.Letters.FindMessage("letter_mira_2"));
            long credits = g.Wallet.CreditsCents;
            Assert.That(mail.Answer("letter_mira_2", "nonsense"), Is.False);
            Assert.That(mail.Answer("letter_mira_2", "truth"), Is.True);
            Assert.That(mail.Answer("letter_mira_2", "calm"), Is.False);
            Assert.That(mail.IsRead("letter_mira_2"), Is.True);
            Assert.That(mail.HasFlag("promised_mira"), Is.True);
            Assert.That(mail.Relation("family"), Is.EqualTo(1));
            Assert.That(g.Wallet.CreditsCents, Is.EqualTo(credits));
        }

        [Test]
        public void Save_KeepsLettersAndAnswers_AndNothingArrivesTwice()
        {
            var g = NewGame();
            var mail = new V2Mail(g, Load("v2_mail_ru.txt"));
            Wait(g, mail, 400);
            Assert.That(mail.Answer("letter_mira_1", "stars"), Is.True);
            Assert.That(V2SaveCodec.TryDecode(V2SaveCodec.Encode(g.CaptureSave()), out var d, out string error), Is.True, error);
            var back = V2Game.TryRestore(d, out error);
            Assert.That(back, Is.Not.Null, error);
            var again = new V2Mail(back, Load("v2_mail_en.txt"));
            Assert.That(again.State.Delivered, Is.EqualTo(mail.State.Delivered));
            Assert.That(again.UnreadCount, Is.EqualTo(mail.UnreadCount));
            Assert.That(again.AnswerTo(again.Letters.FindMessage("letter_mira_1"))?.Id, Is.EqualTo("stars"));
            Assert.That(again.Relation("family"), Is.EqualTo(1));
            Assert.That(Wait(back, again, 200), Is.Empty);
        }

        [Test]
        public void Save2007_LoadsWithAnEmptyMailbox_AndKeepsItsSector()
        {
            var g = NewGame();
            Clear(g, 0, (int)(g.Sectors.Size[0] * 0.6) + 1);
            new V2Mail(g, Load("v2_mail_ru.txt")).DeliverNext();
            var d = g.CaptureSave();
            d.SchemaVersion = V2SaveData.Schema2007;
            d.CurrentSector = 1;
            Assert.That(V2SaveCodec.TryDecode(V2SaveCodec.Encode(d), out var read, out string error), Is.True, error);
            var back = V2Game.TryRestore(read, out error);
            Assert.That(back, Is.Not.Null, error);
            Assert.That(back.CurrentSector, Is.EqualTo(1));
            Assert.That(back.Mail.Delivered, Is.Empty);
        }

        [Test]
        public void SectorLetters_ComeWithTheSector_AlsoInARunWithoutSectors()
        {
            var g = NewGame();
            var open = Load("v2_mail_ru.txt").FindMessage("bonus_graveyard").When;
            var mail = new V2Mail(g, Load("v2_mail_ru.txt"));
            Clear(g, 0, (int)(g.Sectors.Size[0] * 0.59));
            Assert.That(mail.AllHold(open), Is.False);
            Clear(g, 0, (int)(g.Sectors.Size[0] * 0.02));
            Assert.That(mail.AllHold(open), Is.True);

            var old = new V2Game(V2WorldConfig.Default(6)) { LayoutVersion = 2 };
            var oldMail = new V2Mail(old, Load("v2_mail_ru.txt"));
            Assert.That(oldMail.AllHold(open), Is.False);
            var ids = Enumerable.Range(0, 7300).ToList();
            ids.ForEach(id => old.Ledger.TryPickUp(id, 1));
            old.DeliverAll(ids, 1);
            Assert.That(oldMail.AllHold(open), Is.True, "7 200 of 100 000 = 60 % of the landing zone");
            Assert.That(oldMail.AllHold(Load("v2_mail_ru.txt").FindMessage("belt_memo").When), Is.False);
        }

        [Test]
        public void DamagedLetterRecords_NeverBlockTheMailbox()
        {
            var g = NewGame();
            g.Advance(60);
            var d = g.CaptureSave();
            d.Letters.Add(new V2LetterRecord { Id = "contract_update", At = 1e12, Answer = "gone" });
            d.Letters.Add(new V2LetterRecord { Id = "contract_update", At = 1 });
            d.Letters.Add(new V2LetterRecord { Id = "removed_letter", At = double.NaN });
            var back = V2Game.TryRestore(d, out string error);
            Assert.That(back, Is.Not.Null, error);
            var mail = new V2Mail(back, Load("v2_mail_ru.txt"));
            Assert.That(mail.Arrived().Count, Is.EqualTo(1));
            Assert.That(mail.UnreadCount, Is.EqualTo(1));
            Clear(back, 0, 200);
            Assert.That(Wait(back, mail, V2Mail.GapSeconds + 10), Is.EqualTo(new[] { "first_burn" }));
        }
    }
}

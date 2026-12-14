using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>M7: story file format, messages, choices, black boxes and endings (logic only).</summary>
    public class StoryFileTests
    {
        /// <summary>Finds the real story file from the test's working folder (Unity: project root; dotnet: bin folder).</summary>
        public static string ReadRealStory(string file = "story_ru.txt")
        {
            foreach (var start in new[] { Directory.GetCurrentDirectory(), TestContext.CurrentContext.TestDirectory })
            {
                var dir = new DirectoryInfo(start);
                while (dir != null)
                {
                    string path = Path.Combine(dir.FullName, "Assets", "SpaceCleaner", "Resources", "Story", file);
                    if (File.Exists(path))
                    {
                        return File.ReadAllText(path);
                    }

                    dir = dir.Parent;
                }
            }

            Assert.Fail("Story file not found: " + file);
            return null;
        }

        [Test]
        public void RealStory_ParsesWithoutErrors()
        {
            var errors = new List<string>();
            var db = StoryDatabase.Parse(ReadRealStory(), errors);
            Assert.That(errors, Is.Empty);
            Assert.That(db.Messages.Count, Is.GreaterThanOrEqualTo(15));
            Assert.That(db.Secrets.Count, Is.EqualTo(4));
            Assert.That(db.Endings.Count, Is.GreaterThanOrEqualTo(5));
            Assert.That(db.Endings.Exists(e => e.When.Count == 0), Is.True, "A fallback ending exists.");
            Assert.That(db.FindMessage("intro").Channel, Is.EqualTo(StoryChannel.Radio));
            Assert.That(db.FindMessage("blackbox_1").OnlyFromSecret, Is.True);
            Assert.That(db.FindMessage("evidence_choice").Options.Count, Is.EqualTo(3));
        }

        [Test]
        public void RealStory_SecretsLieInSectorsOfTheDefaults()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            var db = StoryDatabase.Parse(ReadRealStory(), new List<string>());
            foreach (var secret in db.Secrets)
            {
                bool known = secret.SectorId == StoryDatabase.LandingSectorId || b.Sectors.Exists(x => x.Id == secret.SectorId);
                Assert.That(known, Is.True, secret.Id);
                var sector = b.Sectors.Find(x => x.Id == secret.SectorId);
                float reach = sector != null ? Math.Max(sector.RadiusMeters, sector.HalfHeightMeters) : b.Field.OuterRadius + 30f;
                Assert.That(secret.Offset.Magnitude, Is.LessThan(reach), secret.Id + " lies within its sector.");
            }
        }

        [Test]
        public void Parser_ReportsProblemsWithLineNumbers()
        {
            const string text = "@message a\nchannel = fax\nwhen = minutes >= ; flag\nmood = sad\ntext:\nhi\n@message a\ntext:\nagain\n@ending e\ntitle = E\nwhen = flag x\ntext:\nbye\n@secret s\nmessage = nope\n";
            var errors = new List<string>();
            StoryDatabase.Parse(text, errors);
            Assert.That(errors, Has.Some.Contains("line 2").And.Contains("channel"));
            Assert.That(errors, Has.Some.Contains("line 3"));
            Assert.That(errors, Has.Some.Contains("line 4").And.Contains("mood"));
            Assert.That(errors, Has.Some.Contains("Duplicate message id 'a'"));
            Assert.That(errors, Has.Some.Contains("No fallback ending"));
            Assert.That(errors, Has.Some.Contains("unknown message 'nope'"));
        }

        [Test]
        public void Parser_ReadsChoicesAndEffects()
        {
            const string text = "@message m\ntext:\nQuestion?\nchoice yes = Да | family+2 corp-1 credits+500 flag:said_yes\nchoice no = Нет\n@ending f\ntitle = F\ntext:\nend\n";
            var errors = new List<string>();
            var db = StoryDatabase.Parse(text, errors);
            Assert.That(errors, Is.Empty);
            var yes = db.FindMessage("m").Options[0];
            Assert.That(yes.Text, Is.EqualTo("Да"));
            Assert.That(yes.Relations["family"], Is.EqualTo(2));
            Assert.That(yes.Relations["corp"], Is.EqualTo(-1));
            Assert.That(yes.Credits, Is.EqualTo(500));
            Assert.That(yes.SetFlags, Is.EqualTo(new[] { "said_yes" }));
            Assert.That(db.FindMessage("m").Text, Is.EqualTo("Question?"));
        }
    }

    public class StoryDirectorTests
    {
        private const string MiniStory = @"
@message hello
channel = radio
when = minutes >= 0.05
text:
Hello.

@message ask
channel = letter
when = read hello
text:
How are you?
choice good = Good | family+1 flag:good
choice bad = Bad | corp+1 credits+100

@message after_good
when = flag good
text:
Glad to hear.

@secret box
sector = landing
position = 10, 0, 0
message = box_msg

@secret far_box
sector = alpha
position = 3, 0, 0
message = far_msg

@message box_msg
channel = blackbox
when = never
text:
Recording.

@message far_msg
channel = blackbox
when = never
text:
Far recording.

@message two_found
when = secrets >= 2
text:
Two!

@ending clean
title = Clean
priority = 100
when = clean >= 100%
text:
All clean.

@ending kind
title = Kind
priority = 10
when = family >= 1
text:
Kind end.

@ending plain
title = Plain
text:
Plain end.
";

        private static StoryDirector Director(out GameSession session)
        {
            var errors = new List<string>();
            var db = StoryDatabase.Parse(MiniStory, errors);
            Assert.That(errors, Is.Empty);
            session = GameSession.CreateNew(TestBalances.TinySectors());
            return new StoryDirector(session, db);
        }

        [Test]
        public void Messages_ArriveWhenTheirConditionsHold()
        {
            var d = Director(out var s);
            var got = new List<string>();
            d.MessageDelivered += m => got.Add(m.Id);
            Assert.That(d.Update(), Is.Zero);
            s.Tick(5, true);
            d.Update();
            Assert.That(got, Is.EqualTo(new[] { "hello" }));
            Assert.That(d.UnreadCount, Is.EqualTo(1));
            d.MarkRead("hello");
            d.Update();
            Assert.That(got, Is.EqualTo(new[] { "hello", "ask" }));
            Assert.That(d.PendingChoice.Id, Is.EqualTo("ask"));
            d.Update();
            Assert.That(got.Count, Is.EqualTo(2), "Each message comes once.");
        }

        [Test]
        public void Choice_SetsFlagsRelationsAndCredits_Once()
        {
            var d = Director(out var s);
            s.Tick(5, true);
            d.Update();
            d.MarkRead("hello");
            d.Update();
            Assert.That(d.Choose("ask", "nope"), Is.False);
            Assert.That(d.Choose("hello", "good"), Is.False, "No choice there.");
            Assert.That(d.Choose("ask", "good"), Is.True);
            Assert.That(d.Choose("ask", "bad"), Is.False, "Decided already.");
            Assert.That(d.GetRelation("family"), Is.EqualTo(1));
            Assert.That(d.HasFlag("good"), Is.True);
            Assert.That(s.Story.IsDelivered("after_good"), Is.True, "Choosing triggers follow-ups at once.");
            Assert.That(d.PendingChoice, Is.Null);

            var d2 = Director(out var s2);
            s2.Tick(5, true);
            d2.Update();
            d2.MarkRead("hello");
            d2.Update();
            long credits = s2.Wallet.Credits;
            d2.Choose("ask", "bad");
            Assert.That(s2.Wallet.Credits, Is.EqualTo(credits + 100));
            Assert.That(d2.GetRelation("corp"), Is.EqualTo(1));
        }

        [Test]
        public void Story_SurvivesSaving_AndRelationsAreRebuilt()
        {
            var d = Director(out var s);
            s.Tick(5, true);
            d.Update();
            d.MarkRead("hello");
            d.Update();
            d.Choose("ask", "good");
            d.FindSecret("box");

            string text = SaveSerializer.Serialize(s.CreateSaveData(default, "t"));
            Assert.That(SaveSerializer.TryDeserialize(text, out var data, out string error), Is.True, error);
            var restored = GameSession.TryRestore(TestBalances.TinySectors(), data, out error);
            Assert.That(error, Is.Null.Or.Empty);
            var d2 = new StoryDirector(restored, StoryDatabase.Parse(MiniStory, new List<string>()));
            Assert.That(restored.Story.Delivered, Is.EqualTo(s.Story.Delivered));
            Assert.That(restored.Story.Read.SetEquals(s.Story.Read), Is.True);
            Assert.That(restored.Story.Choices["ask"], Is.EqualTo("good"));
            Assert.That(d2.GetRelation("family"), Is.EqualTo(1));
            Assert.That(d2.HasFlag("good"), Is.True);
            Assert.That(d2.IsSecretFound("box"), Is.True);
            Assert.That(d2.Update(), Is.Zero, "Nothing arrives twice after loading.");
        }

        [Test]
        public void BlackBoxes_DeliverTheirRecording_OnlyInOpenSectors()
        {
            var d = Director(out var s);
            Assert.That(d.FindSecret("far_box"), Is.Null, "Sector alpha is still closed.");
            var m = d.FindSecret("box");
            Assert.That(m.Id, Is.EqualTo("box_msg"));
            Assert.That(d.FindSecret("box"), Is.Null, "Found once.");
            Assert.That(d.SecretsFound, Is.EqualTo(1));
            Assert.That(d.SecretPosition(d.Database.FindSecret("box")).X, Is.EqualTo(10f));

            s.ForceUnlockAllSectors();
            Assert.That(d.FindSecret("far_box").Id, Is.EqualTo("far_msg"));
            Assert.That(s.Story.IsDelivered("two_found"), Is.True);
            var far = d.SecretPosition(d.Database.FindSecret("far_box"));
            Assert.That(far.Z, Is.EqualTo(s.GetSectorCenter(1).Z));
            d.Update();
            Assert.That(s.Story.IsDelivered("box_msg") && s.Story.IsDelivered("far_msg"), Is.True);
            Assert.That(d.Update(), Is.Zero, "Black-box messages never come by trigger.");
        }

        [Test]
        public void Ending_IsTheHighestPriorityThatHolds()
        {
            var d = Director(out var s);
            Assert.That(d.EvaluateEnding().Id, Is.EqualTo("plain"));
            s.Tick(5, true);
            d.Update();
            d.MarkRead("hello");
            d.Update();
            d.Choose("ask", "good");
            Assert.That(d.EvaluateEnding().Id, Is.EqualTo("kind"));

            // Clean everything: the special ending wins.
            s.ForceUnlockAllSectors();
            s.Inventory.TryRaiseCapacity(1_000_000);
            for (int id = 0; id < s.Ledger.Count; id++)
            {
                s.TryCollect(id);
            }

            s.RecycleCarried();
            Assert.That(s.CleanedFraction, Is.EqualTo(1.0));
            Assert.That(d.EvaluateEnding().Id, Is.EqualTo("clean"));
            d.MarkEndingSeen("clean");
            d.MarkEndingSeen("clean");
            d.MarkEndingSeen("nope");
            Assert.That(s.Story.EndingsSeen, Is.EqualTo(new[] { "clean" }));
        }

        [Test]
        public void Ending_PriorityWins_NotFileOrder()
        {
            const string text = @"
@ending low
title = Low
text:
Fallback.

@ending high
title = High
priority = 5
when = minutes >= 0
text:
High.
";
            var errors = new List<string>();
            var db = StoryDatabase.Parse(text, errors);
            Assert.That(errors, Is.Empty);
            var d = new StoryDirector(GameSession.CreateNew(TestBalances.TinySectors()), db);
            Assert.That(d.EvaluateEnding().Id, Is.EqualTo("high"));
        }

        [Test]
        public void Migration_FromM4_LowersTheWayHome_UnlessTheOwnerChangedIt()
        {
            var m4 = BalanceMigration.M4Defaults();
            Assert.That(m4.FuelReturnTarget, Is.EqualTo(1_000_000));
            Assert.That(BalanceMigration.Migrate(m4, 4, new List<string>()).FuelReturnTarget, Is.EqualTo(GameBalance.CreatePrototypeDefaults().FuelReturnTarget));
            Assert.That(GameBalance.CreatePrototypeDefaults().FuelReturnTarget, Is.LessThan(1_000_000));
            m4.FuelReturnTarget = 77_000;
            Assert.That(BalanceMigration.Migrate(m4, 4, new List<string>()).FuelReturnTarget, Is.EqualTo(77_000));
        }

        [Test]
        public void ReturnHome_NeedsTheFuelTarget()
        {
            var d = Director(out var s);
            Assert.That(d.CanReturnHome, Is.False);
            s.Wallet.TryAdd(ResourceKind.Fuel, s.Balance.FuelReturnTarget);
            Assert.That(d.CanReturnHome, Is.True);
        }

        [Test]
        public void RealStory_PlaysThroughToTheExposureEnding()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            var s = GameSession.CreateNew(b);
            var d = new StoryDirector(s, StoryDatabase.Parse(StoryFileTests.ReadRealStory(), new List<string>()));
            s.Tick(10, true);
            d.Update();
            Assert.That(s.Story.IsDelivered("intro"), Is.True);
            Assert.That(d.EvaluateEnding().Id, Is.EqualTo("just_home"));

            s.ForceUnlockAllSectors();
            foreach (var secret in d.Database.Secrets)
            {
                Assert.That(d.FindSecret(secret.Id), Is.Not.Null, secret.Id);
            }

            Assert.That(d.Choose("irina_contact", "talk"), Is.True);
            Assert.That(s.Story.IsDelivered("evidence_choice"), Is.True);
            Assert.That(s.Story.IsDelivered("vega_offer"), Is.False, "Only without Irina.");
            Assert.That(d.Choose("evidence_choice", "publish"), Is.True);
            Assert.That(d.EvaluateEnding().Id, Is.EqualTo("exposure"));
        }
    }

    public class StorySaveTests
    {
        [Test]
        public void Serializer_RejectsUnsafeStoryIds()
        {
            var s = GameSession.CreateNew(TestBalances.Tiny());
            var data = s.CreateSaveData(default, "t");
            data.StoryDelivered.Add("ok_id");
            string text = SaveSerializer.Serialize(data);
            Assert.That(text, Does.Contain("story.delivered=ok_id"));
            string bad = text.Replace("story.delivered=ok_id", "story.delivered=ok_id,bad id!");
            int cut = bad.LastIndexOf("checksum=", StringComparison.Ordinal);
            bad = bad.Substring(0, cut) + "checksum=" + SaveSerializer.Checksum(bad.Substring(0, cut)) + "\n";
            Assert.That(SaveSerializer.TryDeserialize(bad, out _, out string error), Is.False);
            Assert.That(error, Does.Contain("story"));
        }

        [Test]
        public void OldSave_WithoutStory_LoadsWithAnEmptyStory()
        {
            var s = GameSession.CreateNew(TestBalances.Tiny());
            string text = SaveSerializer.Serialize(s.CreateSaveData(default, "t"));
            var lines = new List<string>(text.Split('\n'));
            lines.RemoveAll(l => l.StartsWith("story.", StringComparison.Ordinal) || l.StartsWith("checksum=", StringComparison.Ordinal));
            string body = string.Join("\n", lines).TrimEnd('\n') + "\n";
            body = body.Replace("schema=" + SaveData.CurrentSchemaVersion, "schema=4");
            string old = body + "checksum=" + SaveSerializer.Checksum(body) + "\n";
            Assert.That(SaveSerializer.TryDeserialize(old, out var data, out string error), Is.True, error);
            var r = GameSession.TryRestore(TestBalances.Tiny(), data, out error);
            Assert.That(error, Is.Null.Or.Empty);
            Assert.That(r.Story.Delivered, Is.Empty);
        }

        [Test]
        public void Validate_RejectsAWayHomeThatCannotBeFuelled()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            Assert.That(b.FuelReturnTarget, Is.EqualTo(550_000)); // data version 9 (M14: ten times more debris)
            b.FuelReturnTarget = 10_000_000;
            Assert.That(b.Validate(), Has.Some.Contains("way home"));
        }
    }
}

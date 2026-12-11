using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>M10: the achievement list is consistent with the config and the story.</summary>
    public class AchievementTests
    {
        [Test]
        public void Ids_AreUniqueAndSteamFriendly()
        {
            var ids = AchievementCatalog.All.Select(a => a.Id).ToList();
            Assert.That(ids, Is.Unique);
            foreach (var a in AchievementCatalog.All)
            {
                Assert.That(a.Id.All(c => (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_'), Is.True, a.Id);
                Assert.That(a.NameRu, Is.Not.Empty, a.Id);
                Assert.That(a.NameEn, Is.Not.Empty, a.Id);
            }
        }

        [Test]
        public void FreshGame_HasNone_AndTheyFollowProgress()
        {
            var s = GameSession.CreateNew(TestBalances.Tiny());
            Assert.That(AchievementCatalog.Evaluate(s), Is.Empty);
            Assert.That(s.TryCollect(0), Is.EqualTo(CollectOutcome.Collected));
            s.RecycleCarried();
            Assert.That(AchievementCatalog.Evaluate(s), Is.EqualTo(new[] { "FIRST_BURN" }));
            s.Story.EndingsSeen.Add("exposure");
            Assert.That(AchievementCatalog.Evaluate(s), Does.Contain("ENDING_ANY").And.Contain("ENDING_EXPOSURE"));
        }

        [Test]
        public void EndingAchievements_MatchTheStoryEndings()
        {
            var errors = new List<string>();
            var db = StoryDatabase.Parse(StoryFileTests.ReadRealStory(), errors);
            Assert.That(errors, Is.Empty);
            Assert.That(db.Endings.Count, Is.EqualTo(AchievementCatalog.EndingCount), "The loop below is not empty.");
            foreach (var ending in db.Endings.Where(e => e.Id != "just_home"))
            {
                var s = GameSession.CreateNew(TestBalances.Tiny());
                s.Story.EndingsSeen.Add(ending.Id);
                var earned = AchievementCatalog.Evaluate(s);
                Assert.That(earned.Count(id => id.StartsWith("ENDING_") && id != "ENDING_ANY"), Is.EqualTo(1), "An achievement for ending " + ending.Id);
            }

            var all = GameSession.CreateNew(TestBalances.Tiny());
            all.Story.EndingsSeen.AddRange(db.Endings.Select(e => e.Id));
            Assert.That(AchievementCatalog.Evaluate(all), Does.Contain("ALL_ENDINGS"));
        }

        [Test]
        public void SectorAchievements_UseRealSectorIds()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            var s = GameSession.CreateNew(b);
            s.ForceUnlockAllSectors();
            var earned = AchievementCatalog.Evaluate(s);
            Assert.That(earned, Does.Contain("GRAVEYARD_OPEN").And.Contain("BELT_OPEN"));
        }
    }
}

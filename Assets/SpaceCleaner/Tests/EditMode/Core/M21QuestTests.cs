using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>M21: quest states, progress from authoritative state, rewards paid once, tracking limits, save.</summary>
    public sealed class M21QuestTests
    {
        private static GameSession NewSession() => GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());

        private static void RecycleUnits(GameSession s, long units)
        {
            s.SetCapsuleLocation(CapsuleLocation.DebrisField);
            long done = 0;
            for (int id = 0; id < s.SmallDebrisCount && done < units; id++)
            {
                if (s.Ledger.GetLocation(id) != DebrisLocation.World)
                {
                    continue;
                }

                var r = s.TryCollect(id);
                if (r == CollectOutcome.InventoryFull)
                {
                    done += s.RecycleCarried().Units;
                    r = s.TryCollect(id);
                }
            }

            done += s.Inventory.IsEmpty ? 0 : s.RecycleCarried().Units;
        }

        [Test]
        public void DefaultCatalogue_IsValid_AndEveryReferenceExists()
        {
            var s = NewSession();
            var cat = QuestCatalog.CreateDefaults();
            Assert.That(cat.Validate(), Is.Empty);
            foreach (var q in cat.Quests)
            {
                if (q.SectorId != null && q.SectorId != StoryDatabase.LandingSectorId)
                {
                    Assert.That(s.FindSector(q.SectorId), Is.GreaterThan(0), q.Id + " sector");
                }

                if (q.Objective == QuestObjectiveKind.HoldComponents)
                {
                    Assert.That(s.Research.FindComponentIndex(q.TargetId), Is.GreaterThanOrEqualTo(0), q.Id + " component");
                }

                if (q.RewardComponentId != null)
                {
                    Assert.That(s.Research.FindComponentIndex(q.RewardComponentId), Is.GreaterThanOrEqualTo(0), q.Id + " reward component");
                }

                // owner requirement 11: field-work quests reference real signals, sites and finds
                if (q.Objective == QuestObjectiveKind.InvestigateSignal)
                {
                    Assert.That(s.Exploration.FindSignal(q.TargetId), Is.Not.Null, q.Id + " signal");
                }

                if (q.Objective == QuestObjectiveKind.SurveySite || q.Objective == QuestObjectiveKind.RestoreSystem)
                {
                    Assert.That(s.Exploration.FindSite(q.TargetId), Is.Not.Null, q.Id + " site");
                }

                if (q.Objective == QuestObjectiveKind.RecoverFind)
                {
                    Assert.That(s.Exploration.Sites.Exists(site => site.Finds.Exists(f => f.Id == q.TargetId)), Is.True, q.Id + " find");
                }

                if (q.Objective == QuestObjectiveKind.ResearchTech)
                {
                    Assert.That(s.Research.FindTech(q.TargetId), Is.Not.Null, q.Id + " tech");
                }
            }

            Assert.That(cat.Quests.Select(q => q.Category).Distinct().Count(), Is.GreaterThanOrEqualTo(3));
        }

        [Test]
        public void StoryQuest_IsAcceptedAtOnce_CountsEarlierWork_AndPaysExactlyOnce()
        {
            var s = NewSession();
            RecycleUnits(s, 80); // before the quest system even ticked
            long credits = s.Wallet.Credits;
            s.TickQuests(); // unlocked + accepted
            s.TickQuests(); // complete (earlier work counts)
            Assert.That(s.GetQuestStatus("q_story_first_batch"), Is.EqualTo(QuestStatus.Completed));
            long paid = s.Wallet.Credits - credits;
            Assert.That(paid, Is.EqualTo(s.QuestCatalog.Find("q_story_first_batch").RewardCredits));
            for (int i = 0; i < 5; i++)
            {
                s.TickQuests();
            }

            Assert.That(s.Wallet.Credits - credits, Is.GreaterThanOrEqualTo(paid));
            Assert.That(s.GetQuestStatus("q_story_first_batch"), Is.EqualTo(QuestStatus.Completed), "never re-opened, never paid twice");
        }

        [Test]
        public void Contract_WaitsForAnAnswer_DeclineHasNoPenalty_AndCountsOnlyAfterSigning()
        {
            var s = NewSession();
            RecycleUnits(s, 80);
            s.TickQuests();
            s.TickQuests();
            s.TickQuests();
            Assert.That(s.GetQuestStatus("c_scrap_quota"), Is.EqualTo(QuestStatus.Available));
            long credits = s.Wallet.Credits;
            Assert.That(s.DeclineQuest("c_scrap_quota"), Is.EqualTo(QuestOutcome.Ok));
            Assert.That(s.Wallet.Credits, Is.EqualTo(credits), "no penalty");
            Assert.That(s.AcceptQuest("c_scrap_quota"), Is.EqualTo(QuestOutcome.Ok), "a declined contract can be taken later");
            Assert.That(s.GetQuestProgress("c_scrap_quota").current, Is.Zero, "units recycled before signing do not count");
            RecycleUnits(s, 40);
            Assert.That(s.GetQuestProgress("c_scrap_quota").current, Is.GreaterThan(0));
        }

        [Test]
        public void Tracking_OnePrimaryAndAtMostThreeSecondary()
        {
            var cat = new QuestCatalog();
            for (int i = 0; i < 6; i++)
            {
                cat.Quests.Add(new QuestDefinition
                {
                    Id = "t" + i, Category = QuestCategory.Contract, Objective = QuestObjectiveKind.HaveFuel, Amount = 1_000_000_000,
                    TitleRu = "т", TitleEn = "t", TextRu = "т", TextEn = "t",
                });
            }

            var s = NewSession();
            s.SetQuestCatalog(cat);
            s.TickQuests();
            for (int i = 0; i < 6; i++)
            {
                Assert.That(s.AcceptQuest("t" + i), Is.EqualTo(QuestOutcome.Ok));
            }

            Assert.That(s.PrimaryQuest, Is.EqualTo("t0"));
            Assert.That(s.SecondaryQuests.Count, Is.EqualTo(GameSession.MaxSecondaryTracked));
            Assert.That(s.TrackQuest("t5", false), Is.EqualTo(QuestOutcome.TrackLimit));
            Assert.That(s.TrackQuest("t5", true), Is.EqualTo(QuestOutcome.Ok));
            Assert.That(s.PrimaryQuest, Is.EqualTo("t5"));
            Assert.That(s.SecondaryQuests.Count, Is.LessThanOrEqualTo(GameSession.MaxSecondaryTracked));
        }

        [Test]
        public void AContractTheWorldCannotSatisfy_IsNeverOffered()
        {
            var s = NewSession();
            var cat = new QuestCatalog();
            cat.Quests.Add(new QuestDefinition
            {
                Id = "too_much", Category = QuestCategory.Contract, Objective = QuestObjectiveKind.RecycleUnits, Amount = s.Ledger.TotalUnits + 1,
                TitleRu = "т", TitleEn = "t", TextRu = "т", TextEn = "t",
            });
            s.SetQuestCatalog(cat);
            s.TickQuests();
            Assert.That(s.GetQuestStatus("too_much"), Is.EqualTo(QuestStatus.Locked), "no respawn: more than the world holds is never offered");
        }

        [Test]
        public void Quests_SurviveSaveAndLoad_WithoutPayingAgain()
        {
            var s = NewSession();
            RecycleUnits(s, 80);
            s.TickQuests();
            s.TickQuests();
            s.TickQuests();
            s.AcceptQuest("c_scrap_quota");
            string text = SaveSerializer.Serialize(s.CreateSaveData(default, "0.5.0"));
            Assert.That(SaveSerializer.TryDeserialize(text, out var data, out string error), Is.True, error);
            var r = GameSession.TryRestore(GameBalance.CreatePrototypeDefaults(), data, out error);
            Assert.That(r, Is.Not.Null, error);
            Assert.That(r.GetQuestStatus("q_story_first_batch"), Is.EqualTo(QuestStatus.Completed));
            Assert.That(r.GetQuestStatus("c_scrap_quota"), Is.EqualTo(QuestStatus.Active));
            Assert.That(r.GetQuestProgress("c_scrap_quota"), Is.EqualTo(s.GetQuestProgress("c_scrap_quota")));
            long credits = r.Wallet.Credits;
            r.TickQuests();
            Assert.That(r.GetQuestStatus("q_story_first_batch"), Is.EqualTo(QuestStatus.Completed));
            Assert.That(r.Wallet.Credits, Is.EqualTo(credits), "the completed quest is not paid again after loading");
        }
    }
}

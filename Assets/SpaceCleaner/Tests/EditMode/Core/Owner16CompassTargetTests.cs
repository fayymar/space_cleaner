using System.Collections.Generic;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>
    /// Owner requirement 1: the compass shows tracked quests, intercepted signals and known sites — and never reveals what the
    /// player has not found (an SOS points at the search area, not at the hulk).
    /// </summary>
    public class Owner16CompassTargetTests
    {
        private const string Sos = "sig_kestrel_sos";
        private const string Pod = "site_kestrel_pod";

        private static GameSession World(bool withCleanQuest = false)
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            s.ForceUnlockAllSectors();
            var cat = new QuestCatalog();
            cat.Quests.Add(new QuestDefinition
            {
                Id = "q_story_belt", Category = QuestCategory.Story, Objective = QuestObjectiveKind.ReachSector, SectorId = "satellite_belt",
                CountsEarlierProgress = true, TitleRu = "т", TitleEn = "t", TextRu = "т", TextEn = "t",
            });
            if (withCleanQuest)
            {
                cat.Quests.Add(new QuestDefinition
                {
                    Id = "q_clean_belt", Category = QuestCategory.Story, Objective = QuestObjectiveKind.CleanSector, SectorId = "satellite_belt",
                    Amount = 900, TitleRu = "Очистить пояс", TitleEn = "Clean the belt", TextRu = "т", TextEn = "t",
                });
            }

            s.SetQuestCatalog(cat);
            s.TickQuests();
            s.TickQuests();
            return s;
        }

        private static List<NavTarget> Targets(GameSession s, int sector)
        {
            var list = new List<NavTarget>();
            s.CollectObjectiveTargets(sector, list, (ru, en) => en);
            return list;
        }

        private static Float3 SitePos(GameSession s)
        {
            var p = s.Exploration.FindSite(Pod);
            return new Float3(p.X, p.Y, p.Z);
        }

        [Test]
        public void NothingUnheard_IsShown()
        {
            var s = World();
            int belt = s.FindSector("satellite_belt");
            Assert.That(Targets(s, belt).FindAll(t => t.Kind == NavTargetKind.Signal || t.Kind == NavTargetKind.Site), Is.Empty);
        }

        [Test]
        public void InterceptedSos_PointsAtTheSearchArea_NotAtTheSite_AndOnlyInItsSector()
        {
            var s = World();
            s.TickSignals();
            int belt = s.FindSector("satellite_belt");
            var here = Targets(s, belt);
            var sig = here.Find(t => t.Kind == NavTargetKind.Signal);
            Assert.That(sig.Kind, Is.EqualTo(NavTargetKind.Signal), "one signal marker");
            Assert.That((sig.Position - s.SignalSearchCentre(Sos)).Magnitude, Is.LessThan(0.01f));
            Assert.That((sig.Position - SitePos(s)).Magnitude, Is.GreaterThan(1f), "the hulk is not given away");
            Assert.That(here.Exists(t => t.Kind == NavTargetKind.Site), Is.False);
            Assert.That(Targets(s, 0).Exists(t => t.Kind == NavTargetKind.Signal), Is.False, "another sector shows nothing");
        }

        [Test]
        public void FoundSite_ReplacesTheSignal_WhileItStillHoldsAFind()
        {
            var s = World();
            s.TickSignals();
            int belt = s.FindSector("satellite_belt");
            s.ReportExplorerPosition(belt, SitePos(s));
            var here = Targets(s, belt);
            Assert.That(here.Exists(t => t.Kind == NavTargetKind.Signal), Is.False, "the search is over");
            var site = here.Find(t => t.Kind == NavTargetKind.Site);
            Assert.That(site.Kind, Is.EqualTo(NavTargetKind.Site));
            Assert.That((site.Position - SitePos(s)).Magnitude, Is.LessThan(0.01f));
            Assert.That(site.Label, Is.EqualTo("Escape pod Kestrel-4"));
        }

        [Test]
        public void TrackedQuest_InAnotherSector_PointsAtThatSector_AndKeysAreStable()
        {
            var s = World(withCleanQuest: true);
            int belt = s.FindSector("satellite_belt");
            Assert.That(s.GetQuestStatus("q_clean_belt"), Is.EqualTo(QuestStatus.Active));
            var fromHome = Targets(s, 0).FindAll(t => t.Kind == NavTargetKind.Quest);
            Assert.That(fromHome.Count, Is.EqualTo(1));
            Assert.That((fromHome[0].Position - s.GetSectorCenter(belt)).Magnitude, Is.LessThan(0.01f));
            Assert.That(fromHome[0].Label, Is.EqualTo("Clean the belt"));
            Assert.That(Targets(s, 0)[0].Key, Is.EqualTo(fromHome[0].Key), "the same key every rebuild (no flicker)");
            Assert.That(Targets(s, belt).Exists(t => t.Kind == NavTargetKind.Quest), Is.False, "already there: no arrow");
        }

        [Test]
        public void NewKinds_HaveAPriorityAndALabel()
        {
            foreach (var k in new[] { NavTargetKind.Quest, NavTargetKind.Signal, NavTargetKind.Site })
            {
                Assert.That(CompassMath.Important(k), Is.True, k.ToString());
                Assert.That(CompassMath.PriorityOf(k, false), Is.GreaterThan(CompassMath.PriorityOf(NavTargetKind.MotherShip, false)), k.ToString());
                Assert.That(CompassMath.PriorityOf(k, false), Is.LessThan(CompassMath.PriorityOf(NavTargetKind.Capsule, false)), k.ToString());
            }
        }
    }
}

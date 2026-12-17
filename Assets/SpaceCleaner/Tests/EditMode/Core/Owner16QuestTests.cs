using System.Collections.Generic;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>
    /// Owner requirements 11 and 13: field-work quests (investigate a signal, restore a system, recover lost cargo) read the
    /// exploration state, unlock one after another, pay exactly once, survive saving, and point the compass at the derelict.
    /// </summary>
    public class Owner16QuestTests
    {
        private const string Pod = "site_kestrel_pod";

        private static GameSession World()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            s.ForceUnlockAllSectors();
            var defaults = QuestCatalog.CreateDefaults();
            var cat = new QuestCatalog();
            cat.Quests.Add(new QuestDefinition
            {
                Id = "q_story_belt", Category = QuestCategory.Story, Objective = QuestObjectiveKind.ReachSector, SectorId = "satellite_belt",
                CountsEarlierProgress = true, TitleRu = "т", TitleEn = "t", TextRu = "т", TextEn = "t",
            });
            foreach (string id in new[] { "e_kestrel_sos", "e_kestrel_power", "e_kestrel_locker" })
            {
                cat.Quests.Add(defaults.Find(id));
            }

            s.SetQuestCatalog(cat);
            s.TickQuests();
            s.TickQuests();
            s.TickSignals();
            return s;
        }

        private static Float3 SitePos(GameSession s)
        {
            var p = s.Exploration.FindSite(Pod);
            return new Float3(p.X, p.Y, p.Z);
        }

        [Test]
        public void DefaultCatalogue_StaysValid_WithTheNewQuests()
        {
            Assert.That(QuestCatalog.CreateDefaults().Validate(), Is.Empty);
        }

        [Test]
        public void Chain_SignalThenPowerThenCargo_PaysEachOnce()
        {
            var s = World();
            Assert.That(s.GetQuestStatus("e_kestrel_sos"), Is.EqualTo(QuestStatus.Available), "offered, not forced");
            Assert.That(s.AcceptQuest("e_kestrel_sos"), Is.EqualTo(QuestOutcome.Ok));
            long credits = s.Wallet.Credits;

            int belt = s.FindSector("satellite_belt");
            s.ReportExplorerPosition(belt, SitePos(s));
            s.TickQuests();
            Assert.That(s.GetQuestStatus("e_kestrel_sos"), Is.EqualTo(QuestStatus.Completed));
            Assert.That(s.Wallet.Credits, Is.EqualTo(credits + 3_000));

            s.TickQuests();
            Assert.That(s.GetQuestStatus("e_kestrel_power"), Is.EqualTo(QuestStatus.Available));
            s.AcceptQuest("e_kestrel_power");
            s.TickQuests();
            Assert.That(s.GetQuestStatus("e_kestrel_power"), Is.EqualTo(QuestStatus.Active), "power is still off");
            s.DebugAddComponents("energy_core", 1);
            Assert.That(s.TryRepair(Pod, SiteSystems.Power), Is.EqualTo(SiteOutcome.Ok));
            s.TickQuests();
            Assert.That(s.GetQuestStatus("e_kestrel_power"), Is.EqualTo(QuestStatus.Completed));

            s.TickQuests();
            s.AcceptQuest("e_kestrel_locker");
            Assert.That(s.TryTakeFind(Pod, "find_kestrel_locker"), Is.EqualTo(SiteOutcome.Ok));
            long before = s.Wallet.Credits;
            s.TickQuests();
            s.TickQuests();
            Assert.That(s.GetQuestStatus("e_kestrel_locker"), Is.EqualTo(QuestStatus.Completed));
            Assert.That(s.Wallet.Credits, Is.EqualTo(before + 1_500), "paid once, not on every tick");

            string text = SaveSerializer.Serialize(s.CreateSaveData(default, "t"));
            Assert.That(SaveSerializer.TryDeserialize(text, out var data, out string error), Is.True, error);
            var r = GameSession.TryRestore(GameBalance.CreatePrototypeDefaults(), data, out error);
            Assert.That(error, Is.Null.Or.Empty);
            r.SetQuestCatalog(s.QuestCatalog);
            long after = r.Wallet.Credits;
            r.TickQuests();
            Assert.That(r.Wallet.Credits, Is.EqualTo(after), "no second payout after loading");
        }

        [Test]
        public void TrackedFieldQuest_PointsAtTheDerelict_OnceItIsKnown()
        {
            var s = World();
            s.AcceptQuest("e_kestrel_sos");
            int belt = s.FindSector("satellite_belt");
            var list = new List<NavTarget>();
            s.CollectObjectiveTargets(belt, list, (ru, en) => en);
            Assert.That(list.Exists(t => t.Kind == NavTargetKind.Quest), Is.False, "the pod is not known yet: only the search area");
            Assert.That(list.Exists(t => t.Kind == NavTargetKind.Signal), Is.True);

            list.Clear();
            s.CollectObjectiveTargets(0, list, (ru, en) => en);
            var far = list.Find(t => t.Kind == NavTargetKind.Quest);
            Assert.That((far.Position - s.GetSectorCenter(belt)).Magnitude, Is.LessThan(0.01f), "from home: the belt");
        }
    }
}

using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>M21 signals and the M22 vertical-slice site: heard once, found by searching, systems independent, finds once.</summary>
    public sealed class M22ExplorationTests
    {
        private const string Sos = "sig_kestrel_sos";
        private const string Pod = "site_kestrel_pod";

        private static GameSession World()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            s.ForceUnlockAllSectors();
            // the signal follows the "further from home" story quest: complete the chain directly
            var cat = new QuestCatalog();
            cat.Quests.Add(new QuestDefinition
            {
                Id = "q_story_belt", Category = QuestCategory.Story, Objective = QuestObjectiveKind.ReachSector, SectorId = "satellite_belt",
                CountsEarlierProgress = true, TitleRu = "т", TitleEn = "t", TextRu = "т", TextEn = "t",
            });
            cat.Quests.Add(new QuestDefinition
            {
                Id = "q_story_first_batch", Category = QuestCategory.Story, Objective = QuestObjectiveKind.ReachSector, SectorId = "satellite_belt",
                CountsEarlierProgress = true, TitleRu = "т", TitleEn = "t", TextRu = "т", TextEn = "t",
            });
            s.SetQuestCatalog(cat);
            s.TickQuests();
            s.TickQuests();
            return s;
        }

        private static Float3 SitePos(GameSession s) { var p = s.Exploration.FindSite(Pod); return new Float3(p.X, p.Y, p.Z); }

        [Test]
        public void Catalogue_IsValid()
        {
            Assert.That(ExplorationCatalog.CreateDefaults().Validate(), Is.Empty);
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            foreach (var site in s.Exploration.Sites)
            {
                Assert.That(s.FindSector(site.SectorId), Is.GreaterThan(0), site.Id);
            }
        }

        [Test]
        public void Sos_IsHeardOnce_AndFoundOnlyBySearchingNearby()
        {
            var s = World();
            int heard = 0;
            s.SignalChanged += (sig, st) => { if (sig.Id == Sos && st == SignalStatus.Intercepted) heard++; };
            for (int i = 0; i < 5; i++)
            {
                s.TickSignals();
            }

            Assert.That(heard, Is.EqualTo(1), "one notice, never repeated");
            Assert.That(s.GetSignalStatus(Sos), Is.EqualTo(SignalStatus.Intercepted));
            int belt = s.FindSector("satellite_belt");
            var centre = s.SignalSearchCentre(Sos);
            Assert.That((centre - SitePos(s)).Magnitude, Is.LessThanOrEqualTo(s.Exploration.FindSignal(Sos).SearchRadius), "the search area contains the site");
            Assert.That((centre - SitePos(s)).Magnitude, Is.GreaterThan(1f), "but does not give it away");

            s.ReportExplorerPosition(belt, SitePos(s) + new Float3(200, 0, 0));
            Assert.That(s.IsSiteFound(Pod), Is.False);
            s.ReportExplorerPosition(belt, SitePos(s) + new Float3(10, 0, 0));
            Assert.That(s.IsSiteFound(Pod), Is.True);
            Assert.That(s.GetSignalStatus(Sos), Is.EqualTo(SignalStatus.Resolved));
        }

        [Test]
        public void Systems_AreIndependent_AndPowerComesFirst()
        {
            var s = World();
            s.TickSignals();
            s.ReportExplorerPosition(s.FindSector("satellite_belt"), SitePos(s));
            Assert.That(s.TryRepair(Pod, SiteSystems.Lights), Is.EqualTo(SiteOutcome.NeedsSystem));
            Assert.That(s.TryRepair(Pod, SiteSystems.Power), Is.EqualTo(SiteOutcome.NeedsComponent));
            s.DebugAddComponents("energy_core", 1);
            Assert.That(s.TryRepair(Pod, SiteSystems.Power), Is.EqualTo(SiteOutcome.Ok));
            Assert.That(s.GetComponentCount("energy_core"), Is.Zero, "the component is spent");
            Assert.That(s.GetSiteSystems(Pod), Is.EqualTo(SiteSystems.Power), "power alone: no lights, no air, no gravity");
            Assert.That(s.TryRepair(Pod, SiteSystems.Power), Is.EqualTo(SiteOutcome.AlreadyDone));
            Assert.That(s.TryRepair(Pod, SiteSystems.Lights), Is.EqualTo(SiteOutcome.Ok));
            Assert.That(s.GetSiteSystems(Pod) & SiteSystems.Gravity, Is.EqualTo(SiteSystems.None));
        }

        [Test]
        public void Finds_AreTakenOnce_EvenAcrossSaveAndLoad()
        {
            var s = World();
            s.TickSignals();
            s.ReportExplorerPosition(s.FindSector("satellite_belt"), SitePos(s));
            Assert.That(s.TryTakeFind(Pod, "find_kestrel_locker"), Is.EqualTo(SiteOutcome.NeedsSystem), "the locker is sealed without power");
            Assert.That(s.TryTakeFind(Pod, "find_kestrel_log"), Is.EqualTo(SiteOutcome.Ok));
            Assert.That(s.Archive, Does.Contain("find_kestrel_log"));
            s.DebugAddComponents("energy_core", 1);
            s.TryRepair(Pod, SiteSystems.Power);
            long credits = s.Wallet.Credits;
            Assert.That(s.TryTakeFind(Pod, "find_kestrel_locker"), Is.EqualTo(SiteOutcome.Ok));
            Assert.That(s.Wallet.Credits - credits, Is.EqualTo(2_500));
            Assert.That(s.TryTakeFind(Pod, "find_kestrel_locker"), Is.EqualTo(SiteOutcome.AlreadyDone));

            string text = SaveSerializer.Serialize(s.CreateSaveData(default, "0.5.0"));
            Assert.That(SaveSerializer.TryDeserialize(text, out var data, out string error), Is.True, error);
            var r = GameSession.TryRestore(GameBalance.CreatePrototypeDefaults(), data, out error);
            Assert.That(r, Is.Not.Null, error);
            Assert.That(r.IsSiteFound(Pod), Is.True);
            Assert.That(r.GetSiteSystems(Pod), Is.EqualTo(SiteSystems.Power));
            Assert.That(r.TryTakeFind(Pod, "find_kestrel_locker"), Is.EqualTo(SiteOutcome.AlreadyDone), "never handed out again after loading");
            Assert.That(r.Archive, Does.Contain("find_kestrel_log"));
            Assert.That(r.GetSignalStatus(Sos), Is.EqualTo(SignalStatus.Resolved));
        }
    }
}

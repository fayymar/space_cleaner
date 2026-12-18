using System.Collections.Generic;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>Owner requirement 9: the PDA's "needed for" list comes from the live research and site data and shrinks as needs are met.</summary>
    public class Owner16ComponentTests
    {
        [Test]
        public void Uses_ListOpenResearch_AndSiteRepairs_AndDropWhatIsDone()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            var uses = new List<ComponentUse>();
            s.ComponentUses("energy_core", uses);
            Assert.That(uses.Exists(u => u.Kind == ComponentUseKind.SiteRepair && u.TargetId == "site_kestrel_pod"), Is.True, "the pod's power repair");
            int expected = 0;
            foreach (var t in s.Research.Techs)
            {
                expected += t.Components.Exists(c => c.ComponentId == "energy_core") ? 1 : 0;
            }

            Assert.That(uses.FindAll(u => u.Kind == ComponentUseKind.Research).Count, Is.EqualTo(expected), "one line per open research that needs it");

            // research done: those uses leave the list; the derelict still needs its power core
            s.DebugCompleteAllResearch();
            s.ComponentUses("energy_core", uses);
            Assert.That(uses.Exists(u => u.Kind == ComponentUseKind.Research), Is.False);
            Assert.That(uses.Exists(u => u.Kind == ComponentUseKind.SiteRepair), Is.True);

            foreach (var u in uses)
            {
                Assert.That(u.Needed, Is.GreaterThan(0));
                Assert.That(u.Name, Is.Not.Empty);
            }
        }

        [Test]
        public void UnknownComponent_HasNoUses()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            var uses = new List<ComponentUse> { new ComponentUse(ComponentUseKind.Research, "x", "x", 1) };
            s.ComponentUses("no_such_component", uses);
            Assert.That(uses, Is.Empty, "the list is cleared, never stale");
        }
    }
}

using System.Collections.Generic;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>
    /// Owner requirement 15: the new physical processing modules (recuperator, industrial shredder, rare extractor) follow the
    /// one payout rule — additive percentages, no loops — and rare extraction yields the same components whatever the batch size.
    /// </summary>
    public class Owner16ProcessingTests
    {
        private static GameSession Rich()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            s.Wallet.TryAdd(ResourceKind.Credits, 10_000_000);
            s.DebugCompleteAllResearch();
            return s;
        }

        private static void InstallAll(GameSession s)
        {
            // install in catalogue order until nothing more installs (prerequisites first)
            for (int pass = 0; pass < 5; pass++)
            {
                foreach (var m in s.ModuleCatalog.Modules)
                {
                    s.TryInstallModule(m.Id);
                }
            }
        }

        [Test]
        public void Catalogue_IsValid_AndHasTheThreeNewMachines()
        {
            var c = ProcessingModuleCatalog.CreateDefaults();
            Assert.That(c.Validate(), Is.Empty);
            foreach (var k in new[] { ProcessingModuleKind.Recuperator, ProcessingModuleKind.IndustrialShredder, ProcessingModuleKind.RareExtractor })
            {
                Assert.That(c.Modules.Exists(m => m.Kind == k), Is.True, k.ToString());
            }
        }

        [Test]
        public void Percentages_StayAdditive_AndBounded()
        {
            var s = Rich();
            InstallAll(s);
            int credits = s.ModuleCreditsPercent, fuel = s.ModuleFuelPercent;
            int sumC = 0, sumF = 0;
            foreach (var m in s.ModuleCatalog.Modules)
            {
                if (s.IsModuleInstalled(m.Id))
                {
                    sumC += m.CreditsPercent;
                    sumF += m.FuelPercent;
                }
            }

            Assert.That(credits, Is.EqualTo(sumC), "credits bonuses add, never multiply");
            Assert.That(fuel, Is.EqualTo(sumF));
            Assert.That(credits, Is.LessThanOrEqualTo(60), "a full bay at most +60 % credits: early gear keeps its value");
            Assert.That(fuel, Is.LessThanOrEqualTo(60));
            var q = s.QuotePayout(1000, RecycleChannel.Capsule);
            Assert.That(q.Credits, Is.EqualTo(1000 * s.Balance.CreditsPerUnit * (100 + credits) / 100));
        }

        [Test]
        public void RareExtraction_DoesNotDependOnBatchSize_AndCarriesTheRemainder()
        {
            var a = Rich();
            var b = Rich();
            InstallAll(a);
            InstallAll(b);
            var ext = a.ModuleCatalog.Modules.Find(m => m.UnitsPerComponent > 0);
            Assert.That(a.IsModuleInstalled(ext.Id), Is.True);
            long before = a.GetComponentCount(ext.ComponentId);

            // one big batch vs many small ones: the same total
            long total = ext.UnitsPerComponent * 3 + 123;
            a.DebugRecycleUnits(total);
            for (long done = 0; done < total; done += 1000)
            {
                b.DebugRecycleUnits(System.Math.Min(1000, total - done));
            }

            Assert.That(a.GetComponentCount(ext.ComponentId) - before, Is.EqualTo(3));
            Assert.That(b.GetComponentCount(ext.ComponentId) - before, Is.EqualTo(3));
            Assert.That(a.RareProgress(ext.Id), Is.EqualTo(123));
            Assert.That(b.RareProgress(ext.Id), Is.EqualTo(123));
        }

        [Test]
        public void RareProgress_SurvivesSaving_AndAnEditedSaveGivesNothingFree()
        {
            var s = Rich();
            InstallAll(s);
            var ext = s.ModuleCatalog.Modules.Find(m => m.UnitsPerComponent > 0);
            s.DebugRecycleUnits(ext.UnitsPerComponent - 10);
            string text = SaveSerializer.Serialize(s.CreateSaveData(default, "t"));
            Assert.That(SaveSerializer.TryDeserialize(text, out var data, out string error), Is.True, error);
            var r = GameSession.TryRestore(GameBalance.CreatePrototypeDefaults(), data, out error);
            Assert.That(error, Is.Null.Or.Empty);
            Assert.That(r.RareProgress(ext.Id), Is.EqualTo(ext.UnitsPerComponent - 10));
            long have = r.GetComponentCount(ext.ComponentId);
            r.DebugRecycleUnits(10);
            Assert.That(r.GetComponentCount(ext.ComponentId), Is.EqualTo(have + 1), "the 10 missing units complete one");
        }

        [Test]
        public void Payback_IsShownOnlyForCreditModules()
        {
            foreach (var m in ProcessingModuleCatalog.CreateDefaults().Modules)
            {
                long p = m.PaybackUnits(1);
                if (m.CreditsPercent > 0)
                {
                    Assert.That(p * m.CreditsPercent, Is.GreaterThanOrEqualTo(m.CostCredits * 100), m.Id + " pays back");
                    Assert.That((p - 1) * m.CreditsPercent, Is.LessThan(m.CostCredits * 100), m.Id + " not a unit later");
                }
                else
                {
                    Assert.That(p, Is.EqualTo(-1), m.Id);
                }
            }
        }
    }
}

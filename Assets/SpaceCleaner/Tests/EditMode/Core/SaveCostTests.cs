using System;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>
    /// M14.1: autosaves of a late game froze the player for 0.2–1.5 s. Every stored piece re-hashed its sector's whole
    /// layout (a string of every slot) through <see cref="SectorLayout.Fingerprint"/>; dozens of full GCs per save.
    /// </summary>
    public sealed class SaveCostTests
    {
        [Test]
        public void Fingerprint_IsComputedOnce_AndStaysTheSame()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            for (int k = 1; k < s.SectorCount; k++)
            {
                var layout = s.GetSectorLayout(k);
                ulong first = layout.Fingerprint();
                bool same = true;
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 500; i++)
                {
                    same &= layout.Fingerprint() == first;
                }

                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                Assert.That(same, Is.True, "the fingerprint is stable");
                Assert.That(allocated, Is.LessThan(64 * 1024), "sector " + k + ": 500 fingerprints must not rebuild the layout string");
            }
        }

        [Test]
        public void Fingerprint_MatchesAFreshLayoutOfTheSameConfig()
        {
            var a = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            var b = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            for (int k = 1; k < a.SectorCount; k++)
            {
                a.GetSectorLayout(k).Fingerprint();
                Assert.That(a.GetSectorLayout(k).Fingerprint(), Is.EqualTo(b.GetSectorLayout(k).Fingerprint()));
            }
        }
    }
}

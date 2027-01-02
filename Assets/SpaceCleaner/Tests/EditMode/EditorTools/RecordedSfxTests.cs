using NUnit.Framework;
using SpaceCleaner.Gameplay;
using UnityEngine;

namespace SpaceCleaner.Tests.EditMode
{
    /// <summary>Full pass B: recorded CC0 sounds replace the synthesised clip of their kind; designed signals stay synthetic.</summary>
    public sealed class RecordedSfxTests
    {
        [Test]
        public void RecordedClips_LoadPerKind_SignalsStaySynthetic()
        {
            var go = new GameObject("sfx_test");
            try
            {
                var sfx = go.AddComponent<ProceduralSfx>();
                Assert.That(sfx.RecordedCount(SfxKind.Pickup), Is.EqualTo(2), "two pickup variants");
                Assert.That(sfx.RecordedCount(SfxKind.HatchLock), Is.EqualTo(1));
                Assert.That(sfx.RecordedCount(SfxKind.Deposit), Is.EqualTo(1), "the recycler delivery sound chosen by the owner");
                Assert.That(sfx.RecordedCount(SfxKind.StormAlarm), Is.EqualTo(0), "alarms keep the designed synthetic signal");
                Assert.That(sfx.RecordedCount(SfxKind.Radio), Is.EqualTo(0));
                Assert.That(sfx.RecordedCount(SfxKind.MailChime), Is.EqualTo(0));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void EverySoundFolder_IsCredited()
        {
            Assert.That(System.Linq.Enumerable.Any(CreditsCatalog.All, CreditsCatalog.IsSound), Is.True, "the recorded sound packs are listed in Credits.txt");
            Assert.That(CreditsCatalog.Shipped(null).Exists(CreditsCatalog.IsSound), Is.True, "sounds ship in every build, overlay or not");
        }
    }
}

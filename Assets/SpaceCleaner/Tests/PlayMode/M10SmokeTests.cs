using System.Collections;
using NUnit.Framework;
using SpaceCleaner.Core;
using SpaceCleaner.Gameplay;
using UnityEngine;
using UnityEngine.TestTools;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>M10: achievements reach the (offline) platform once, with a message. No store SDK is involved.</summary>
    public class M10SmokeTests : PrototypeWorldFixture
    {
        [UnityTest]
        public IEnumerator Achievements_AreReportedOnce()
        {
            yield return BuildWorld();
            var bridge = Root.Platform;
            Assert.That(bridge, Is.Not.Null);
            Assert.That(bridge.Services.Name, Is.EqualTo("Offline"));
            Assert.That(bridge.CheckNow(), Is.Zero, "Nothing earned in a fresh game.");

            Assert.That(Root.TryCollectDebris(0), Is.EqualTo(CollectOutcome.Collected));
            Root.RecycleCarried();
            Assert.That(bridge.CheckNow(), Is.EqualTo(1));
            Assert.That(bridge.Services.IsAchievementUnlocked("FIRST_BURN"), Is.True);
            Assert.That(Root.Messages, Has.Some.Matches<GameRoot.Message>(m => m.Text.Contains("Первая тонна")));
            Assert.That(bridge.CheckNow(), Is.Zero, "Reported only once.");
        }
    }
}

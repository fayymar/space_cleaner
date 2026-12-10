using System.Collections;
using NUnit.Framework;
using SpaceCleaner.Core;
using SpaceCleaner.Gameplay;
using UnityEngine;
using UnityEngine.TestTools;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>M6 in a running world: radiation, debris streams and darkness of the far sectors.</summary>
    public class M6SmokeTests : PrototypeWorldFixture
    {
        private const int Belt = 2;

        private void FloatInBelt()
        {
            var c = Root.Session.GetSectorCenter(Belt);
            Root.Player.Teleport(new Vector3(c.X, c.Y, c.Z) + new Vector3(0f, 0f, -40f), 0f, 0f);
            Root.Session.Oxygen.FillToMax();
        }

        [UnityTest]
        public IEnumerator Belt_IsDark_AndRadioactive()
        {
            yield return BuildWorld();
            Assert.That(Root.Hazards, Is.Not.Null, "Created at runtime for older scenes.");
            float before = Root.Hazards.LightFactor;
            FloatInBelt();
            yield return WaitUntil(() => Root.CurrentSector == Belt, 2f, "player in the belt");
            yield return WaitSeconds(0.5f);
            Assert.That(Root.Session.RadiationDose, Is.GreaterThan(0), "Dose grows outside.");
            Time.timeScale = 6f;
            yield return WaitSeconds(3f);
            Time.timeScale = 1f;
            Assert.That(Root.Hazards.LightFactor, Is.LessThan(before), "The sun fades in the dark belt.");
            Assert.That(Root.Messages, Has.Some.Matches<GameRoot.Message>(m => m.Text.Contains("радиация")));
        }

        [UnityTest]
        public IEnumerator RadiationDeath_RespawnsInTheCapsule_WithTheRightMessage()
        {
            yield return BuildWorld();
            FloatInBelt();
            yield return WaitUntil(() => Root.CurrentSector == Belt, 2f, "player in the belt");
            Root.Session.SetRadiationDose(0.999);
            yield return WaitUntil(() => Root.Session.Deaths > 0, 3f, "death by radiation");
            Assert.That(Root.Session.LastDeathCause, Is.EqualTo(DeathCause.Radiation));
            Assert.That(Root.Messages, Has.Some.Matches<GameRoot.Message>(m => m.Text.Contains("радиации")));
            yield return null;
            Assert.That(Root.PlayerInCapsule, Is.True);
        }

        [UnityTest]
        public IEnumerator DebrisStream_ShowsStreaks_AndWarns()
        {
            yield return BuildWorld();
            FloatInBelt();
            yield return WaitUntil(() => Root.CurrentSector == Belt, 2f, "player in the belt");
            Root.Session.Oxygen.SetCapacity(100_000);
            Root.Session.Oxygen.FillToMax();
            Root.Session.ForceUnlockAllSectors();
            Time.timeScale = 20f;
            yield return WaitUntil(() => Root.Session.GetStormState(Belt).Phase == StormPhase.Active, 45f, "a debris stream"); // game seconds: the first stream starts ~31 s in
            Time.timeScale = 1f;
            yield return null;
            Assert.That(Root.Hazards.ActiveStreaks, Is.GreaterThan(10));
            Assert.That(Root.Messages, Has.Some.Matches<GameRoot.Message>(m => m.Text.Contains("Поток обломков")));
        }

        [UnityTest]
        public IEnumerator LampUpgrade_ReachesFurther()
        {
            yield return BuildWorld();
            var lamp = Root.Flashlight.GetComponent<Light>();
            yield return null;
            float before = lamp.range;
            Root.Session.Wallet.TryAdd(ResourceKind.Credits, 10_000);
            Assert.That(Root.Session.TryPurchaseBranch(UpgradeEffectKind.FlashlightTier), Is.EqualTo(PurchaseOutcome.Purchased));
            yield return null;
            Assert.That(lamp.range, Is.GreaterThan(before));
        }
    }
}

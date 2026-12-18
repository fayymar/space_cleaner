using System.Collections;
using NUnit.Framework;
using SpaceCleaner.Core;
using SpaceCleaner.Gameplay;
using UnityEngine;
using UnityEngine.TestTools;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>
    /// Owner requirement 4: the intro cards of a new game. They freeze the world, Esc skips them, reading them through ends in
    /// the same state as skipping, and the story (VEGA's greeting, the contract amendment) follows either way.
    /// </summary>
    public class Owner16IntroSmokeTests : PrototypeWorldFixture
    {
        [TearDown]
        public void ResetIntroFlag() => GameRoot.ForceIntro = false;

        [UnityTest]
        public IEnumerator SandboxRuns_NeverShowTheIntro()
        {
            yield return BuildWorld();
            Root.StartNewGame();
            yield return null;
            Assert.That(Root.IntroOpen, Is.False, "automated runs with a sandbox save folder start playing at once");
        }

        [UnityTest]
        public IEnumerator NewGame_ShowsTheCards_FreezesTheWorld_AndReadingThemThroughHandsOverControl()
        {
            yield return BuildWorld();
            GameRoot.ForceIntro = true;
            Root.StartNewGame();
            yield return null;
            Assert.That(Root.IntroOpen, Is.True);
            Assert.That(Root.IntroPage, Is.EqualTo(0));
            Assert.That(Time.timeScale, Is.EqualTo(0f), "the world waits");
            Assert.That(Root.IsModalOpen, Is.True, "tools and HUD stand aside");
            Root.SetPdaOpen(true);
            Assert.That(Root.PdaOpen, Is.False, "no PDA over the intro");

            for (int i = 0; i < GameRoot.IntroPageCount; i++)
            {
                Assert.That(Root.IntroOpen, Is.True, "card " + i);
                Root.NextIntroPage();
            }

            Assert.That(Root.IntroOpen, Is.False);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            yield return WaitUntil(() => Root.Session.Story.IsDelivered("intro"), 10f, "VEGA's greeting after the cards");
        }

        [UnityTest]
        public IEnumerator Esc_SkipsTheIntro_AndTheStoryStillFollows()
        {
            yield return BuildWorld();
            GameRoot.ForceIntro = true;
            Root.StartNewGame();
            yield return null;
            Assert.That(Root.IntroOpen, Is.True);
            Press(new PlayerInputFrame { PausePressed = true });
            yield return null;
            yield return null;
            Assert.That(Root.IntroOpen, Is.False, "Esc skips");
            Assert.That(Root.IsPaused, Is.False, "the same Esc did not also open the pause menu");
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            yield return WaitUntil(() => Root.Session.Story.IsDelivered("contract_update"), 60f, "the contract amendment");
            Assert.That(Root.Session.Story.IsDelivered("intro"), Is.True, "VEGA's greeting came first");
        }
    }
}

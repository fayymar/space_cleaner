using System.Collections;
using NUnit.Framework;
using SpaceCleaner.Core;
using SpaceCleaner.Gameplay;
using UnityEngine;
using UnityEngine.TestTools;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>
    /// M15.2–M22 runtime: the wrist comes up for the PDA (real time), rebound keys change the hints, quests tick in the
    /// running game, the helmet mix ducks music under the radio, and an exploration site appears only after its signal.
    /// </summary>
    public class M15_2SmokeTests : PrototypeWorldFixture
    {
        [UnityTest]
        public IEnumerator Pda_RaisesTheLeftWrist_OnTheRealClock()
        {
            yield return BuildWorld();
            var vm = Object.FindAnyObjectByType<ToolViewModel>();
            Assume.That(vm, Is.Not.Null);
            Root.SetPdaOpen(true);
            float t0 = Time.unscaledTime;
            while (vm.PdaRaise < 0.999f && Time.unscaledTime - t0 < 2f)
            {
                yield return null;
            }

            Assert.That(vm.PdaRaise, Is.EqualTo(1f).Within(0.001f), "the wrist is up although the world runs at x0.2");
            Assert.That(Time.unscaledTime - t0, Is.LessThan(ToolViewModel.PdaRaiseSeconds + 0.5f), "raised in about its real-time duration");
            Root.SetPdaOpen(false);
            t0 = Time.unscaledTime;
            while (vm.PdaRaise > 0.001f && Time.unscaledTime - t0 < 2f)
            {
                yield return null;
            }

            Assert.That(vm.PdaRaise, Is.EqualTo(0f).Within(0.001f), "lowered again");
        }

        [UnityTest]
        public IEnumerator Rebinding_ChangesTheHints_AndResetRestoresThem()
        {
            yield return BuildWorld();
            var interact = InputBindings.Find("interact");
            Assume.That(interact, Is.Not.Null);
            // the fixture uses a scripted input source; build a real one so the bindings attach
            GameSettings.UseInMemoryDefaults(true); // never touch real PlayerPrefs from a test
            var live = new InputSystemPlayerInput();
            try
            {
                Assert.That(InputBindings.Apply(interact, "<Keyboard>/f"), Is.EqualTo(RebindResult.Conflict), "F is the scanner: refused");
                Assert.That(InputBindings.Apply(interact, "<Keyboard>/r"), Is.EqualTo(RebindResult.Changed));
                Assert.That(InputBindings.Display("E"), Is.EqualTo("R"), InputBindings.DebugState());
                Assert.That(UiText.HatchOpenPrompt, Does.StartWith("[R]"), "hint text follows the new key");
                InputBindings.ResetAll();
                Assert.That(InputBindings.Display("E"), Is.EqualTo("E"));
                Assert.That(UiText.HatchOpenPrompt, Does.StartWith("[E]"));
            }
            finally
            {
                InputBindings.ResetAll();
                live.Dispose();
                GameSettings.UseInMemoryDefaults(false);
            }
        }

        [UnityTest]
        public IEnumerator Quests_TickInTheRunningGame()
        {
            yield return BuildWorld();
            yield return WaitSeconds(0.6f);
            Assert.That(Root.Session.GetQuestStatus("q_story_first_batch"), Is.EqualTo(QuestStatus.Active), "the first story assignment starts by itself");
            Assert.That(Root.Session.PrimaryQuest, Is.EqualTo("q_story_first_batch"));
        }

        [UnityTest]
        public IEnumerator RadioDucksTheMusic_AndRestoresIt()
        {
            yield return BuildWorld();
            AudioMix.Reset();
            var sfx = Object.FindAnyObjectByType<ProceduralSfx>();
            Assume.That(sfx, Is.Not.Null);
            sfx.Play(SfxKind.Radio);
            yield return WaitSeconds(0.3f);
            Assert.That(AudioMix.DuckLevel, Is.LessThan(0.5f), "music steps back under the radio");
            yield return WaitSeconds(2.5f);
            Assert.That(AudioMix.DuckLevel, Is.GreaterThan(0.95f), "and comes back after it");
        }

        [UnityTest]
        public IEnumerator ExplorationSite_AppearsOnlyAfterItsSignal()
        {
            yield return BuildWorld();
            yield return WaitSeconds(0.8f);
            Assert.That(Root.SiteView, Is.Not.Null);
            Assert.That(Root.SiteView.BuiltCount, Is.Zero, "nothing is revealed before the signal");
        }
    }
}

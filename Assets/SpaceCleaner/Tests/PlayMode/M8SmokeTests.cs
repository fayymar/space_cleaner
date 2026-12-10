using System.Collections;
using NUnit.Framework;
using SpaceCleaner.Gameplay;
using UnityEngine;
using UnityEngine.TestTools;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>M8 in a running world: settings, language switch, music. Settings stay in memory (see the fixture).</summary>
    public class M8SmokeTests : PrototypeWorldFixture
    {
        [UnityTest]
        public IEnumerator Tests_SkipTheTitleScreen_AndMusicPlays()
        {
            yield return BuildWorld();
            Assert.That(Root.TitleOpen, Is.False, "Automated runs start playing at once.");
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(Root.Music, Is.Not.Null);
            Assert.That(Root.Music.IsPlaying, Is.True);
            var samples = AmbientMusic.Render();
            Assert.That(samples.Length, Is.GreaterThan(22050 * 20));
            float max = 0f, maxStep = 0f;
            bool finite = true;
            for (int i = 0; i < samples.Length; i++)
            {
                finite &= !float.IsNaN(samples[i]) && !float.IsInfinity(samples[i]);
                max = Mathf.Max(max, Mathf.Abs(samples[i]));
                if (i > 0)
                {
                    maxStep = Mathf.Max(maxStep, Mathf.Abs(samples[i] - samples[i - 1]));
                }
            }

            Assert.That(finite, Is.True);
            Assert.That(max, Is.InRange(0.05f, 1f), "Audible and not clipping.");
            float seam = Mathf.Abs(samples[0] - samples[samples.Length - 1]);
            Assert.That(seam, Is.LessThanOrEqualTo(maxStep * 1.1f), "The loop joins like any two neighbouring samples (no click).");
        }

        [UnityTest]
        public IEnumerator Language_SwitchesNamesAndStory_AndBack()
        {
            yield return BuildWorld();
            Assert.That(Root.Session.GetSectorName(0), Is.EqualTo("Зона высадки"));
            string ruIntro = Root.Story.Database.FindMessage("intro").Text;

            GameSettings.Language = GameLanguage.English;
            yield return null;
            Assert.That(Root.Session.GetSectorName(0), Is.EqualTo("Landing Zone"));
            Assert.That(Root.Session.GetSectorName(1), Is.EqualTo("Rocket Graveyard"));
            Assert.That(Root.Story.Database.FindMessage("intro").Text, Does.StartWith("Good morning"));
            Assert.That(UiText.Paused, Is.EqualTo("PAUSED"));

            GameSettings.Language = GameLanguage.Russian;
            yield return null;
            Assert.That(Root.Session.GetSectorName(0), Is.EqualTo("Зона высадки"));
            Assert.That(Root.Story.Database.FindMessage("intro").Text, Is.EqualTo(ruIntro));
        }

        [UnityTest]
        public IEnumerator StoryProgress_SurvivesALanguageSwitch()
        {
            yield return BuildWorld();
            Root.Session.Story.Delivered.Add("corp_survey");
            Assert.That(Root.ChooseStoryOption("corp_survey", "honest"), Is.True);
            GameSettings.Language = GameLanguage.English;
            yield return null;
            Assert.That(Root.Story.HasFlag("honest_survey"), Is.True, "Flags are rebuilt from the saved choices.");
            Assert.That(Root.Story.GetRelation("corp"), Is.EqualTo(-1));
            GameSettings.Language = GameLanguage.Russian;
        }

        [UnityTest]
        public IEnumerator FieldOfView_AndPauseSettings_Apply()
        {
            yield return BuildWorld();
            var cam = Root.Player.Head.GetComponent<Camera>();
            GameSettings.FieldOfView = 90f;
            yield return null;
            Assert.That(cam.fieldOfView, Is.EqualTo(90f).Within(0.01f));

            Root.SetPaused(true);
            Root.SetSettingsOpen(true);
            Assert.That(Root.SettingsOpen, Is.True);
            Press(new PlayerInputFrame { PausePressed = true });
            yield return null;
            yield return null;
            Assert.That(Root.SettingsOpen, Is.False, "Esc closes the settings first.");
            Assert.That(Root.IsPaused, Is.True, "...and keeps the pause menu.");
            Root.SetPaused(false);
        }
    }
}

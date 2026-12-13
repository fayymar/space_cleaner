using NUnit.Framework;
using SpaceCleaner.Core;
using SpaceCleaner.Gameplay;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>M12 Unity-side logic without a world: the F key classifier, settings, texts in both languages.</summary>
    public class M12UnityTests
    {
        [Test]
        public void ShortPress_IsATap_OnRelease()
        {
            var f = new TapHoldClassifier { HoldSeconds = 0.45f };
            Assert.That(f.Update(true, true, 0.016f), Is.EqualTo(TapHoldClassifier.Result.None));
            Assert.That(f.Update(true, false, 0.1f), Is.EqualTo(TapHoldClassifier.Result.None));
            Assert.That(f.Update(false, false, 0.016f), Is.EqualTo(TapHoldClassifier.Result.Tap));
            Assert.That(f.Update(false, false, 0.016f), Is.EqualTo(TapHoldClassifier.Result.None));
        }

        [Test]
        public void LongPress_IsOneHold_WhileHeld_AndNoTapAfterIt()
        {
            var f = new TapHoldClassifier { HoldSeconds = 0.45f };
            f.Update(true, true, 0.016f);
            int holds = 0;
            for (int i = 0; i < 60; i++)
            {
                holds += f.Update(true, false, 0.016f) == TapHoldClassifier.Result.Hold ? 1 : 0;
            }

            Assert.That(holds, Is.EqualTo(1));
            Assert.That(f.Update(false, false, 0.016f), Is.EqualTo(TapHoldClassifier.Result.None), "No tap after a hold.");
        }

        [Test]
        public void ThresholdIsRespected_AndSubFramePressesAreTaps()
        {
            var f = new TapHoldClassifier { HoldSeconds = 1f };
            f.Update(true, true, 0f);
            for (int i = 0; i < 5; i++)
            {
                Assert.That(f.Update(true, false, 0.19f), Is.EqualTo(TapHoldClassifier.Result.None));
            }

            Assert.That(f.Update(true, false, 0.1f), Is.EqualTo(TapHoldClassifier.Result.Hold));
            f.Update(false, false, 0f);
            Assert.That(f.Update(false, true, 0.016f), Is.EqualTo(TapHoldClassifier.Result.Tap), "Down and up between two frames.");
        }

        [Test]
        public void ScannerSettings_AreClampedAndKept()
        {
            GameSettings.UseInMemoryDefaults(true);
            try
            {
                Assert.That(GameSettings.LongPressSeconds, Is.EqualTo(GameSettings.DefaultLongPress));
                GameSettings.LongPressSeconds = 9f;
                Assert.That(GameSettings.LongPressSeconds, Is.EqualTo(GameSettings.MaxLongPress));
                GameSettings.ScanEffectIntensity = float.NaN;
                Assert.That(GameSettings.ScanEffectIntensity, Is.EqualTo(1f));
                GameSettings.ReducedFlashes = true;
                GameSettings.ScanDebrisMarkers = false;
                Assert.That(GameSettings.ReducedFlashes && !GameSettings.ScanDebrisMarkers, Is.True);
                GameSettings.ResetAll();
                Assert.That(GameSettings.ReducedFlashes, Is.False);
            }
            finally
            {
                GameSettings.UseInMemoryDefaults(false);
            }
        }

        [Test]
        public void M12Texts_ExistInBothLanguages()
        {
            GameSettings.UseInMemoryDefaults(true);
            try
            {
                foreach (var language in new[] { GameLanguage.Russian, GameLanguage.English })
                {
                    GameSettings.Language = language;
                    foreach (TechStatus st in System.Enum.GetValues(typeof(TechStatus)))
                    {
                        Assert.That(UiText.StatusName(st), Is.Not.Empty);
                    }

                    foreach (TechBranch b in System.Enum.GetValues(typeof(TechBranch)))
                    {
                        Assert.That(UiText.BranchName(b), Is.Not.Empty);
                    }

                    foreach (FlightCheck c in System.Enum.GetValues(typeof(FlightCheck)))
                    {
                        Assert.That(UiText.FlightRefused(c), Is.Not.Empty);
                    }

                    Assert.That(UiText.Duration(150), Is.EqualTo(language == GameLanguage.English ? "2 min 30 s" : "2 мин 30 с"));
                    Assert.That(UiText.PurchaseFailed(PurchaseOutcome.ResearchRequired), Is.Not.EqualTo(UiText.PurchaseFailed(PurchaseOutcome.UnknownUpgrade)));
                    Assert.That(UiText.ControlsTable, Has.Some.Matches<string[]>(row => row[0].StartsWith("F")));
                }
            }
            finally
            {
                GameSettings.UseInMemoryDefaults(false);
            }
        }
    }
}

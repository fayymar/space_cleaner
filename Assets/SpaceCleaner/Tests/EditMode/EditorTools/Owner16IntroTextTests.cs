using NUnit.Framework;
using SpaceCleaner.Gameplay;

namespace SpaceCleaner.Tests.EditorTools
{
    /// <summary>Owner requirement 4: every intro card has a title and a text in both languages, without edge spaces.</summary>
    public class Owner16IntroTextTests
    {
        [Test]
        public void EveryIntroCard_HasTitleAndText_InRussianAndEnglish()
        {
            GameSettings.UseInMemoryDefaults(true);
            var lang = GameSettings.Language;
            try
            {
                foreach (var l in new[] { GameLanguage.Russian, GameLanguage.English })
                {
                    GameSettings.Language = l;
                    for (int page = 0; page < GameRoot.IntroPageCount; page++)
                    {
                        string title = UiText.IntroTitle(page), body = UiText.IntroBody(page);
                        Assert.That(title, Is.Not.Null.And.Not.Empty, $"title {page} {l}");
                        Assert.That(body.Length, Is.GreaterThan(60), $"text {page} {l}");
                        Assert.That(title.Trim(), Is.EqualTo(title), $"title {page} {l}");
                        Assert.That(body.Trim(), Is.EqualTo(body), $"text {page} {l}");
                    }

                    Assert.That(UiText.IntroTitle(0), Is.Not.EqualTo(UiText.IntroTitle(GameRoot.IntroPageCount - 1)), "cards differ");
                    Assert.That(UiText.IntroSkip, Is.Not.Empty);
                    Assert.That(UiText.IntroStart, Is.Not.EqualTo(UiText.IntroNext));
                }
            }
            finally
            {
                GameSettings.Language = lang;
                GameSettings.UseInMemoryDefaults(false);
            }
        }
    }
}

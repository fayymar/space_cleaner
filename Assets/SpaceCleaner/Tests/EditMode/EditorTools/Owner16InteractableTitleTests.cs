using System;
using NUnit.Framework;
using SpaceCleaner.Gameplay;

namespace SpaceCleaner.Tests.EditorTools
{
    /// <summary>
    /// Owner requirement 5: every interactable type of the game shows a name line above its [E] action — its own title or one from
    /// the shared table — in both languages. Walks all types, so a new interactable without a name fails here.
    /// </summary>
    public class Owner16InteractableTitleTests
    {
        [Test]
        public void EveryInteractableType_HasANameLine_InRussianAndEnglish()
        {
            GameSettings.UseInMemoryDefaults(true); // switching the language must never touch the stored settings
            int checkedTypes = 0;
            foreach (var t in typeof(IInteractable).Assembly.GetTypes())
            {
                if (!typeof(IInteractable).IsAssignableFrom(t) || t.IsInterface || t.IsAbstract || t == typeof(DebrisPiece))
                {
                    continue; // debris has its own title (the piece's name)
                }

                checkedTypes++;
                if (typeof(IInteractableTitle).IsAssignableFrom(t))
                {
                    continue;
                }

                var lang = GameSettings.Language;
                try
                {
                    foreach (var l in new[] { GameLanguage.Russian, GameLanguage.English })
                    {
                        GameSettings.Language = l;
                        Assert.That(UiText.InteractableTitle(t.Name), Is.Not.Null.And.Not.Empty, t.Name + " " + l);
                        Assert.That(UiText.HasInteractableTitle(t.Name), Is.True, t.Name + " needs its own name, not the neutral fallback");
                    }
                }
                finally
                {
                    GameSettings.Language = lang;
                }
            }

            Assert.That(checkedTypes, Is.GreaterThanOrEqualTo(12));
        }

        [Test]
        public void PdaSections_AndTheirIcons_StayInStep()
        {
            // regression (found by the RU/EN smoke run of the build): a new PDA section without an icon entry threw in OnGUI,
            // a path no batch test draws
            Assert.That(HudView.PdaTabIconsMatch, Is.True);
        }
    }
}

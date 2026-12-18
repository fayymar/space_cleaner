using System.Collections;
using NUnit.Framework;
using SpaceCleaner.Gameplay;
using UnityEngine.TestTools;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>Credits screen: opens from the pause menu, Esc closes it back to the pause menu, unpausing closes it.</summary>
    public class CreditsSmokeTests : PrototypeWorldFixture
    {
        [UnityTest]
        public IEnumerator Credits_OpenFromPause_EscReturnsToPauseMenu()
        {
            yield return BuildWorld();
            Assert.That(Root.CreditsOpen, Is.False);
            Root.SetCreditsOpen(true);
            Assert.That(Root.CreditsOpen, Is.False, "Only from the title screen or the pause menu.");

            Root.SetPaused(true);
            Root.SetCreditsOpen(true);
            Assert.That(Root.CreditsOpen, Is.True);
            var shipped = CreditsCatalog.Shipped(CreditsCatalog.ShippedOverlay());
            Assert.That(shipped.Exists(i => i.Id == CreditsCatalog.AlwaysId), Is.True, "The font is always credited.");
            Assert.That(CreditsCatalog.MissingFor(CreditsCatalog.ShippedOverlay()), Is.Empty, "Every shipped model source is credited.");
            yield return null;

            Press(new PlayerInputFrame { PausePressed = true });
            yield return null;
            yield return null;
            Assert.That(Root.CreditsOpen, Is.False, "Esc closes the credits first.");
            Assert.That(Root.IsPaused, Is.True, "...and keeps the pause menu.");

            Root.SetCreditsOpen(true);
            Root.SetPaused(false);
            Assert.That(Root.CreditsOpen, Is.False, "Resuming the game closes the credits.");
        }
    }
}

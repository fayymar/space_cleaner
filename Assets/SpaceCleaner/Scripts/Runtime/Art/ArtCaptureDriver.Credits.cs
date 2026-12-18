using System.Collections;

namespace SpaceCleaner.Gameplay
{
    /// <summary>Credits screen frames (-sc-scenario credits): the pause menu with the new entry, then the credits page.</summary>
    public sealed partial class ArtCaptureDriver
    {
        private IEnumerator CreditsShots(GameRoot root, string tag)
        {
            if (root.TitleOpen)
            {
                root.CloseTitle();
            }

            yield return Frames(60);
            root.SetPaused(true);
            yield return Frames(10);
            yield return Shot("credits_01_pause_" + tag);
            root.SetCreditsOpen(true);
            yield return Frames(10);
            yield return Shot("credits_02_page_" + tag);
            System.IO.File.AppendAllText(System.IO.Path.Combine(_dir, "credits_report.txt"),
                "[Credits] " + tag + " listed " + CreditsCatalog.Shipped(CreditsCatalog.ShippedOverlay()).Count + " entries, missing " +
                string.Join(",", CreditsCatalog.MissingFor(CreditsCatalog.ShippedOverlay())) + System.Environment.NewLine);
            root.SetCreditsOpen(false);
            root.SetPaused(false);
        }
    }
}

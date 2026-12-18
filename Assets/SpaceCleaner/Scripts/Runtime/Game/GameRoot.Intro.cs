using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Owner requirement 4: the story intro of a NEW game: a few full-screen cards (the Orbitex advert, the contract
    /// promises, waking up in the capsule) before control is handed over. The rest of the intro is the existing game:
    /// VEGA's greeting (story "intro"), the contract amendment (story "contract_update"), the tutorial hints and the
    /// first quest. The cards set no flags and change no state, so skipping them (Esc or the button) cannot break the
    /// tutorial, progression or story conditions: everything after them runs the same either way.
    /// Shown only for a new game started by the player (title "New game" or the confirmed dialog), never for a loaded
    /// save, and never in automated runs with a sandbox save folder unless <see cref="ForceIntro"/> is set.
    /// The world is frozen (time scale 0) while a card is up.
    /// </summary>
    public sealed partial class GameRoot
    {
        /// <summary>Number of intro cards.</summary>
        public const int IntroPageCount = 3;

        /// <summary>Tests and art capture: show the intro even with a sandbox save folder.</summary>
        public static bool ForceIntro;

        /// <summary>The intro plays for real players (default save folder) or when forced.</summary>
        public static bool IntroEnabled => ForceIntro || string.IsNullOrEmpty(SaveDirectoryOverride);

        /// <summary>The intro card on screen (0-based), or -1.</summary>
        public int IntroPage { get; private set; } = -1;

        public bool IntroOpen => IntroPage >= 0;

        /// <summary>Starts the intro (no-op when disabled). Called when a new game begins.</summary>
        public void OpenIntro()
        {
            if (!IntroEnabled || Session == null)
            {
                return;
            }

            IntroPage = 0;
            PdaOpen = false;
            InventoryOpen = false;
            ApplyTimeScale();
            UpdateInputMode();
        }

        /// <summary>Next card; the last one hands over control.</summary>
        public void NextIntroPage()
        {
            if (!IntroOpen)
            {
                return;
            }

            Play(SfxKind.Click);
            if (IntroPage + 1 >= IntroPageCount)
            {
                CloseIntro();
            }
            else
            {
                IntroPage++;
            }
        }

        /// <summary>Skips the rest of the intro. Same end state as reading every card.</summary>
        public void SkipIntro()
        {
            if (IntroOpen)
            {
                Play(SfxKind.Click);
                CloseIntro();
            }
        }

        private void CloseIntro()
        {
            IntroPage = -1;
            ApplyTimeScale();
            UpdateInputMode();
        }

        /// <summary>Update while the intro is up: Esc skips; the cards themselves take Space / Enter / clicks.</summary>
        private bool TickIntro(in PlayerInputFrame frame)
        {
            if (!IntroOpen)
            {
                return false;
            }

            if (frame.PausePressed)
            {
                SkipIntro();
            }

            return true;
        }
    }
}

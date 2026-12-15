using SpaceCleaner.Core;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M14.1 experiments that need a fresh world (not approved balance): the start-zone density presets A–D. Used by the
    /// QA build's panel and by the capture / measurement tools; the player build never calls them.
    /// </summary>
    public sealed partial class GameRoot
    {
        /// <summary>Start-zone preset of the running world ('A' = the shipped layout).</summary>
        public char StartZonePreset { get; private set; } = 'A';

        /// <summary>QA build: the start-zone preset the world is created with at launch (its saves belong to it).</summary>
        public static char BootStartZone { get; set; } = 'A';

        /// <summary>QA build: the world is created with the experimental fourth sector (M15 feature flag).</summary>
        public static bool BootEndgame { get; set; }

        /// <summary>True when this world has the experimental Great Orbital Junkyard.</summary>
        public bool EndgameEnabled { get; private set; }

        private EndgameView _endgameView;

        /// <summary>The aggregates' view exists only in a world with the experimental sector.</summary>
        private void EnsureExperimentViews()
        {
            if (Session != null && Session.Endgame != null && _endgameView == null)
            {
                _endgameView = EndgameView.Create(this);
            }
        }

        private GameBalance ApplyBootExperiments(GameBalance balance)
        {
            StartZonePreset = char.ToUpperInvariant(BootStartZone);
            EndgameEnabled = BootEndgame;
            return Experiments(balance);
        }

        private GameBalance Experiments(GameBalance balance)
        {
            var b = StartZonePreset == 'A' ? balance : StartZonePresets.Apply(balance, StartZonePreset);
            return EndgameEnabled ? EndgameExperiment.WithSector(b) : b;
        }

        /// <summary>Deletes this game's save and starts a new game in a world with the given start-zone preset.</summary>
        public void RestartWithStartZone(char preset) => RestartWith(preset, EndgameEnabled);

        /// <summary>Deletes this game's save and starts a new game with the given experiments.</summary>
        public void RestartWith(char preset, bool endgame)
        {
            StartZonePreset = char.ToUpperInvariant(preset);
            EndgameEnabled = endgame;
            _balance = Experiments(ResolveBalance(config));
            _originalNames = LocalizedNames.Capture(_balance);
            StartNewGame();
        }
    }
}

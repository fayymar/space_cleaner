namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Full pass D: one place for the visual QA overrides (capsule/ship stage kits, processing bay module count) used by
    /// acceptance captures and tests. They are honoured ONLY while <see cref="Active"/> is set — by
    /// <see cref="ArtCaptureDriver"/> (-sc-capture, a throw-away save) or by a test — so a forgotten override can never
    /// change what a normal game shows. <see cref="ResetAll"/> runs on every new game and load as a second guard.
    /// </summary>
    public static class QaOverrides
    {
        private static int _capsuleStage;
        private static int _shipStage;
        private static int _bayModules = -1;

        /// <summary>True only in a QA capture run or a test that sets it.</summary>
        public static bool Active { get; set; }

        /// <summary>Capsule stage kit to show (1..4), 0 = follow the game.</summary>
        public static int CapsuleStage
        {
            get => Active ? _capsuleStage : 0;
            set => _capsuleStage = value;
        }

        /// <summary>Mother ship stage kit to show (1..4), 0 = follow the game.</summary>
        public static int ShipStage
        {
            get => Active ? _shipStage : 0;
            set => _shipStage = value;
        }

        /// <summary>Processing bay: show this many modules (catalog order), -1 = follow the game.</summary>
        public static int BayModules
        {
            get => Active ? _bayModules : -1;
            set => _bayModules = value;
        }

        /// <summary>Clears every override value (the <see cref="Active"/> flag stays as the run mode decided).</summary>
        public static void ResetAll()
        {
            _capsuleStage = 0;
            _shipStage = 0;
            _bayModules = -1;
        }
    }
}

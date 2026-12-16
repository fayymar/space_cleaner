using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Designer-editable settings asset. Holds the pure <see cref="GameBalance"/> (economy, oxygen,
    /// debris field) plus feel settings that only matter to the Unity layer (mouse, reach, flight, walking, autopilot).
    /// Edit it in the Inspector: Assets/SpaceCleaner/Generated/Config/SpaceCleanerConfig.asset.
    /// </summary>
    [CreateAssetMenu(fileName = "SpaceCleanerConfig", menuName = "Space Cleaner/Config", order = 0)]
    public sealed class SpaceCleanerConfig : ScriptableObject
    {
        [Tooltip("Economy, oxygen, inventory and debris field. Prototype hypotheses, see docs/BALANCE.md.")]
        [SerializeField] private GameBalance balance = GameBalance.CreatePrototypeDefaults();

        [Tooltip("Jetpack feel.")]
        [SerializeField] private FlightSettings flight = new FlightSettings();

        [Tooltip("Walking with artificial gravity inside the mother ship.")]
        [SerializeField] private WalkSettings walk = new WalkSettings();

        [Header("Travel")]
        [Tooltip("Seconds the capsule autopilot takes between the debris field and the mother ship.")]
        [SerializeField, Range(1f, 60f)] private float autopilotSeconds = 9.6f;

        [Tooltip("Extra autopilot seconds per kilometre beyond the first 400 m (flights to far sectors take longer).")]
        [SerializeField, Range(0f, 30f)] private float autopilotSecondsPerKm = 3.2f;

        [Header("Look")]
        [Tooltip("Degrees of rotation per pixel of mouse movement.")]
        [SerializeField, Range(0.01f, 1f)] private float mouseSensitivity = 0.12f;

        [Header("Interaction")]
        [Tooltip("How far (metres) the player can grab debris or use stations.")]
        [SerializeField, Range(1f, 15f)] private float interactRange = 5f;

        [Tooltip("Aim assist radius (metres) of the interaction ray. Bigger = easier to grab small bolts.")]
        [SerializeField, Range(0f, 1f)] private float interactAimRadius = 0.3f;

        [Tooltip("Seconds a grabbed piece takes to fly into the suit.")]
        [SerializeField, Range(0.05f, 1.5f)] private float collectFlightSeconds = 0.3f;

        [Header("PDA")]
        [Tooltip("M16: world time scale while the wrist PDA is open (master plan: five times slower = 0.2).")]
        [SerializeField, Range(0.05f, 1f)] private float pdaTimeScale = 0.2f;

        [Header("Saving")]
        [Tooltip("Autosave interval in seconds (0 = only on events: recycle, purchase, death, quit).")]
        [SerializeField, Min(0f)] private float autosaveIntervalSeconds = 60f;

        // Data format version of this asset (see BalanceMigration). Assets saved before the field
        // existed read as 0 and are migrated by the generator (on disk) or GameRoot (in memory).
        [SerializeField, HideInInspector] private int dataVersion;

        public GameBalance Balance => balance;
        public FlightSettings Flight => flight;
        public WalkSettings Walk => walk;
        public float AutopilotSeconds => autopilotSeconds;
        public float PdaTimeScale => pdaTimeScale <= 0f ? 0.2f : pdaTimeScale;
        public float AutopilotSecondsPerKm => autopilotSecondsPerKm;
        public int DataVersion => dataVersion;
        public float MouseSensitivity => mouseSensitivity;
        public float InteractRange => interactRange;
        public float InteractAimRadius => interactAimRadius;
        public float CollectFlightSeconds => collectFlightSeconds;
        public float AutosaveIntervalSeconds => autosaveIntervalSeconds;

        /// <summary>Creates an in-memory config with prototype defaults (tests, fallback).</summary>
        public static SpaceCleanerConfig CreateDefault()
        {
            var config = CreateInstance<SpaceCleanerConfig>();
            config.name = "SpaceCleanerConfig (runtime default)";
            config.dataVersion = BalanceMigration.CurrentVersion;
            return config;
        }

        /// <summary>Marks the asset as up to date with the current data format (after creating or migrating it).</summary>
        public void MarkCurrentDataVersion() => dataVersion = BalanceMigration.CurrentVersion;

        /// <summary>Changes the autopilot duration (tests and debug tools).</summary>
        public void SetAutopilotSeconds(float seconds) => autopilotSeconds = Mathf.Max(0.05f, seconds);

        /// <summary>Changes the per-kilometre autopilot time (tests and debug tools).</summary>
        public void SetAutopilotSecondsPerKm(float seconds) => autopilotSecondsPerKm = Mathf.Max(0f, seconds);

        /// <summary>Replaces the balance (tests and debug tools).</summary>
        public void SetBalance(GameBalance newBalance)
        {
            balance = newBalance ?? GameBalance.CreatePrototypeDefaults();
        }

        // Called by Unity when the asset is created from the Create menu: a new asset is current.
        private void Reset() => dataVersion = BalanceMigration.CurrentVersion;

        private void OnValidate()
        {
            if (balance == null)
            {
                balance = GameBalance.CreatePrototypeDefaults();
            }

            if (flight == null)
            {
                flight = new FlightSettings();
            }

            if (walk == null)
            {
                walk = new WalkSettings();
            }
        }
    }
}

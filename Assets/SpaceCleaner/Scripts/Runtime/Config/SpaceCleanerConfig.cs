using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Designer-editable settings asset. Holds the pure <see cref="GameBalance"/> (economy, oxygen,
    /// debris field) plus feel settings that only matter to the Unity layer (mouse, reach, flight).
    /// Edit it in the Inspector: Assets/SpaceCleaner/Generated/Config/SpaceCleanerConfig.asset.
    /// </summary>
    [CreateAssetMenu(fileName = "SpaceCleanerConfig", menuName = "Space Cleaner/Config", order = 0)]
    public sealed class SpaceCleanerConfig : ScriptableObject
    {
        [Tooltip("Economy, oxygen, inventory and debris field. Prototype hypotheses, see docs/BALANCE.md.")]
        [SerializeField] private GameBalance balance = GameBalance.CreatePrototypeDefaults();

        [Tooltip("Jetpack feel.")]
        [SerializeField] private FlightSettings flight = new FlightSettings();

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

        [Header("Saving")]
        [Tooltip("Autosave interval in seconds (0 = only on events: recycle, purchase, death, quit).")]
        [SerializeField, Min(0f)] private float autosaveIntervalSeconds = 60f;

        public GameBalance Balance => balance;
        public FlightSettings Flight => flight;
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
            return config;
        }

        /// <summary>Replaces the balance (tests and debug tools).</summary>
        public void SetBalance(GameBalance newBalance)
        {
            balance = newBalance ?? GameBalance.CreatePrototypeDefaults();
        }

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
        }
    }
}

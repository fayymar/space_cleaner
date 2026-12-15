using SpaceCleaner.Core;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Pilot console in front of the capsule seat. M15.1: E launches the autopilot directly; the M4 flight-map
    /// menu is no longer opened from here (the physical launch lever model is M19).
    /// </summary>
    public sealed class PilotConsole : UnityEngine.MonoBehaviour, IInteractable
    {
        public bool CanInteract(GameRoot root) => root != null && root.Session != null && !root.IsTraveling;

        /// <summary>
        /// The prompt names what the autopilot can do from here (same rule as <see cref="GameSession.CheckFlight"/>):
        /// back to the mother ship from a sector, to the chosen sector from the ship, or why it cannot fly yet.
        /// The same rule decides what E does (see Interact).
        /// </summary>
        public string GetPrompt(GameRoot root)
        {
            var s = root != null ? root.Session : null;
            if (s == null)
            {
                return UiText.NavigationPrompt;
            }

            if (s.CapsuleLocation != CapsuleLocation.MotherShip)
            {
                return UiText.AutopilotPromptToShip;
            }

            int target = s.NextFlightTarget;
            if (target >= 0)
            {
                return UiText.AutopilotPromptToSector(root.PlaceName(target));
            }

            return s.DestinationSector != GameSession.NoDestination && s.CheckFlight(s.DestinationSector) == FlightCheck.DestinationLocked
                ? UiText.FlightRefused(FlightCheck.DestinationLocked)
                : UiText.AutopilotPromptNoDestination;
        }

        /// <summary>
        /// M15.1: one context action, no menu. E launches straight to the only allowed destination (the prompt
        /// names it before the press): from a sector the ship, from the ship the sector chosen on the strategic
        /// table. Not allowed → the existing refusal message and sound from <see cref="GameRoot.StartAutopilotTo"/>.
        /// Flight rules are unchanged; a short lock-out stops a double press from launching twice.
        /// </summary>
        public void Interact(GameRoot root)
        {
            var s = root != null ? root.Session : null;
            if (s == null || root.IsTraveling || UnityEngine.Time.unscaledTime < _readyAt)
            {
                return;
            }

            int target = s.NextFlightTarget;
            if (target == -2)
            {
                target = s.DestinationSector; // refused: StartAutopilotTo explains why
            }

            if (root.StartAutopilotTo(target))
            {
                _readyAt = UnityEngine.Time.unscaledTime + RelaunchLockSeconds;
            }
        }

        /// <summary>After a launch the console ignores E for this long (arrival + accidental repeat).</summary>
        public const float RelaunchLockSeconds = 1.5f;

        private float _readyAt;
    }
}

using SpaceCleaner.Core;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Pilot console in front of the capsule seat. E opens the flight map (M4): the mother ship and
    /// every sector with its state; choosing an open one starts the autopilot.
    /// </summary>
    public sealed class PilotConsole : UnityEngine.MonoBehaviour, IInteractable
    {
        public bool CanInteract(GameRoot root) => root != null && root.Session != null && !root.IsTraveling;

        /// <summary>
        /// The prompt names what the autopilot can do from here (same rule as <see cref="GameSession.CheckFlight"/>):
        /// back to the mother ship from a sector, to the chosen sector from the ship, or why it cannot fly yet.
        /// Text only: E opens the console in every case, exactly as before.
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

        public void Interact(GameRoot root) => root.SetNavigationOpen(true);
    }
}

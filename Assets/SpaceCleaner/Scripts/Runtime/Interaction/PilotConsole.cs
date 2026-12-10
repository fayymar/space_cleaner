namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Pilot console in front of the capsule seat. E opens the flight map (M4): the mother ship and
    /// every sector with its state; choosing an open one starts the autopilot.
    /// </summary>
    public sealed class PilotConsole : UnityEngine.MonoBehaviour, IInteractable
    {
        public bool CanInteract(GameRoot root) => root != null && root.Session != null && !root.IsTraveling;

        public string GetPrompt(GameRoot root) => UiText.NavigationPrompt;

        public void Interact(GameRoot root) => root.SetNavigationOpen(true);
    }
}

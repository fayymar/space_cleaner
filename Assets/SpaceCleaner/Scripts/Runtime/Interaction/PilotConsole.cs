using SpaceCleaner.Core;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Pilot console in front of the capsule seat. E starts the autopilot to the other destination:
    /// from the debris field to the mother ship and back.
    /// </summary>
    public sealed class PilotConsole : UnityEngine.MonoBehaviour, IInteractable
    {
        public bool CanInteract(GameRoot root) => root != null && root.Session != null && !root.IsTraveling;

        public string GetPrompt(GameRoot root) => UiText.AutopilotPrompt(NextDestination(root));

        public void Interact(GameRoot root) => root.StartAutopilot(NextDestination(root));

        public static CapsuleLocation NextDestination(GameRoot root)
        {
            return root.Session.CapsuleLocation == CapsuleLocation.DebrisField ? CapsuleLocation.MotherShip : CapsuleLocation.DebrisField;
        }
    }
}

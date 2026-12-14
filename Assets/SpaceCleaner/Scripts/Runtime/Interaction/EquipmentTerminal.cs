using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>M13: the ship's equipment and automation terminal. E opens the loadout / automation window.</summary>
    public sealed class EquipmentTerminal : MonoBehaviour, IInteractable
    {
        public bool CanInteract(GameRoot root) => root != null && root.Session != null && !root.EquipmentOpen;

        public string GetPrompt(GameRoot root) => UiText.EquipmentTerminalPrompt;

        public void Interact(GameRoot root) => root.SetEquipmentOpen(true);
    }
}

using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>Upgrade shop on the mother ship. E opens the shop window (three branches, three levels each).</summary>
    public sealed class ShopTerminal : MonoBehaviour, IInteractable
    {
        public bool CanInteract(GameRoot root) => root != null && root.Session != null && !root.ShopOpen;

        public string GetPrompt(GameRoot root) => UiText.ShopPrompt;

        public void Interact(GameRoot root) => root.SetShopOpen(true);
    }
}

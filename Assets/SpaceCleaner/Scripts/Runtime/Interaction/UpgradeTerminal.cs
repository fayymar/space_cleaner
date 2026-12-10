using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>Capsule terminal that sells the next available upgrade (M1: one capacity upgrade).</summary>
    public sealed class UpgradeTerminal : MonoBehaviour, IInteractable
    {
        public bool CanInteract(GameRoot root) => root != null && root.Session != null;

        public string GetPrompt(GameRoot root)
        {
            var next = root.Session.NextAvailableUpgrade();
            if (next == null)
            {
                return UiText.TerminalAllOwnedPrompt;
            }

            return UiText.TerminalPrompt(next.DisplayName, next.CostCredits, root.Session.Wallet.Credits >= next.CostCredits);
        }

        public void Interact(GameRoot root) => root.TryBuyNextUpgrade();
    }
}

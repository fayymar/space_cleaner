namespace SpaceCleaner.Gameplay
{
    /// <summary>Something the player can use by looking at it and pressing E / left mouse button.</summary>
    public interface IInteractable
    {
        /// <summary>Whether using it right now makes sense (e.g. debris still floating).</summary>
        bool CanInteract(GameRoot root);

        /// <summary>Short hint shown under the crosshair, e.g. "[E] Подобрать: Болт".</summary>
        string GetPrompt(GameRoot root);

        void Interact(GameRoot root);
    }
}

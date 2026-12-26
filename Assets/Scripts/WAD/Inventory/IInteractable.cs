namespace WAD.Inventory
{
    /// <summary>
    /// Shared interface for everything the player can interact with using 'F'
    /// (loot, magazines, corpses, stations, NPCs, loose weapons).
    /// </summary>
    public interface IInteractable
    {
        string InteractionPrompt { get; }
        void Interact(PlayerInteraction interactor);
    }
}
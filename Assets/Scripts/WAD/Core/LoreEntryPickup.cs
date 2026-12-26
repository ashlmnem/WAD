using UnityEngine;
using WAD.Core;
using WAD.Inventory;

namespace WAD.Core
{
    /// <summary>
    /// World object for a collectible lore note (item 8). Collected with 'F':
    /// registers the entry in LoreManager (persisted for the run), shows the
    /// note text, and plays its audio. The object then disappears.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class LoreEntryPickup : MonoBehaviour, IInteractable
    {
        [Tooltip("The actual content of this note.")]
        public LoreEntrySO loreEntry;

        [Tooltip("Interaction prompt text.")]
        public string promptLabel = "Pick up note";

        public string InteractionPrompt => loreEntry != null ? $"{promptLabel}: {loreEntry.title}" : promptLabel;

        public void Interact(PlayerInteraction interactor)
        {
            if (loreEntry == null) return;

            var loreManager = FindFirstObjectByType<LoreManager>();
            if (loreManager != null && loreManager.IsCollected(loreEntry.loreId))
            {
                // Already collected: show the text again, but do nothing else.
                if (LoreEntryDisplay.Instance != null) LoreEntryDisplay.Instance.Show(loreEntry);
                return;
            }

            if (LoreEntryDisplay.Instance != null) LoreEntryDisplay.Instance.Show(loreEntry);

            if (loreManager != null)
            {
                bool registered = loreManager.RegisterCollection(loreEntry);
                if (registered) Destroy(gameObject);
            }
            else
            {
                Debug.LogWarning("[LoreEntryPickup] No LoreManager found - the entry will not be saved for this run.");
                Destroy(gameObject);
            }
        }
    }
}
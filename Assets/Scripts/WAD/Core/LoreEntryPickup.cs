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
        [Tooltip("Der eigentliche Inhalt dieser Notiz.")]
        public LoreEntrySO loreEntry;

        [Tooltip("Interaktions-Prompt-Text (Rechtshin-Reaktion).")]
        public string promptLabel = "Notiz aufnehmen";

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
                Debug.LogWarning("[LoreEntryPickup] Kein LoreManager gefunden - Eintrag wird im Run nicht gespeichert.");
                Destroy(gameObject);
            }
        }
    }
}
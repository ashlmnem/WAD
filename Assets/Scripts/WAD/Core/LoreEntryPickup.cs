using UnityEngine;
using WAD.Core;
using WAD.Inventory;

namespace WAD.Core
{
    /// <summary>
    /// Weltobjekt einer sammelbaren Lore-Notiz (Punkt 8). Wird mit 'F' eingesammelt:
    /// registriert den Eintrag im LoreManager (persistiert im Run), zeigt den
    /// Notiz-Text an und spielt das Audio. Danach verschwindet das Objekt.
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
                // Bereits gesammelt: zeigt weiterhin den Text an, tut sonst nichts.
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
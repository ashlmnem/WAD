using UnityEngine;

namespace WAD.Core
{
    /// <summary>
    /// Collectibility for "Lore Entry" (item 8). An entry consists of a title,
    /// readable text, and optional audio. It is collected from the world object
    /// (LoreEntryPickup) with 'F' and permanently retained for the run
    /// (LoreManager). Create in the Editor via: Assets > Create > WAD > Lore Entry.
    /// </summary>
    [CreateAssetMenu(fileName = "LoreEntry_", menuName = "WAD/Lore Entry")]
    public class LoreEntrySO : ScriptableObject
    {
        [Tooltip("Unique ID (letters, digits, and underscores only). Once collected, the entry remains saved for the run.")]
        public string loreId;
        public string title;
        [TextArea(5, 20)] public string body;
        [Tooltip("Whether the entry's audio cannot be skipped when collected.")]
        public bool audioUnskippable = true;

        [Header("Audio (optional)")]
        [Tooltip("Narrated audio file. If set, it plays when the entry is collected.")]
        public AudioClip narratorClip;

        [Tooltip("Short inventory/HUD preview.")]
        public Sprite icon;
    }
}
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
        [Tooltip("Eindeutige ID (nur Buchstaben/Ziffern/Unterstrich). Einmal gesammelt bleibt der Eintrag im Run gespeichert.")]
        public string loreId;
        public string title;
        [TextArea(5, 20)] public string body;
        [Tooltip("Ob das Audio des Eintrags beim Einsammeln nicht uebersprungen werden kann.")]
        public bool audioUnskippable = true;

        [Header("Audio (optional)")]
        [Tooltip("Gesprochene/zugehoerte Audio-Datei. Falls gesetzt, wird sie beim Einsammeln abgespielt.")]
        public AudioClip narratorClip;

        [Tooltip("Kurze Vorschau im Inventar/HUD.")]
        public Sprite icon;
    }
}
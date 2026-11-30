using UnityEngine;

namespace WAD.Core
{
    /// <summary>
    /// Sammelbarkeit "Lore-Eintrag" (Punkt 8). Ein Eintrag besteht aus Titel,
    /// lesbarem Text und optionalem Audio. Wird per 'F' als Weltobjekt
    /// (LoreEntryPickup) eingesammelt und dauerhaft im Run festgehalten
    /// (LoreManager). Im Editor erstellen via: Assets > Create > WAD > Lore Entry.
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
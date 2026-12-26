using UnityEngine;

namespace WAD.Weapons
{
    /// <summary>
    /// Broad class of a magazine. Used only for UI/catalog filtering and grouping
    /// in the Inspector; actual function depends on baseCapacity and ammoType.
    /// </summary>
    public enum MagazineClass
    {
        Standard,
        Short,
        Extended,
        Drum,
        Box,
        Belt,
        Speedloader,
        Internal
    }

    /// <summary>
    /// A specific MAGAZINE TYPE (not an ammunition type!) - for example, "Glock 17 Mag",
    /// "STANAG 30rd", or "Drum Mag 75rd". Multiple weapons can list the same
    /// MagazineTypeSO as compatible.
    ///
    /// For a new magazine (drum, short, long, etc.), simply create another
    /// asset of this type and add it to MagazineCatalogSO. It will then
    /// automatically be usable as world loot, a reserve magazine, and a magazine attachment.
    /// No code is needed.
    ///
    /// Create it in the Editor via: Assets > Create > WAD > Magazine Type
    /// </summary>
    [CreateAssetMenu(fileName = "MagType_", menuName = "WAD/Magazine Type")]
    public class MagazineTypeSO : ScriptableObject
    {
        [Header("Identifikation")]
        public string magazineTypeId;
        public string displayName;
        public Sprite icon;

        [TextArea(2, 4)]
        [Tooltip("Kurzbeschreibung fuer das Inspect-Fenster (V)")]
        public string description;

        [Header("Einordnung")]
        public MagazineClass magazineClass = MagazineClass.Standard;

        [Header("Munition & Kapazitaet")]
        [Tooltip("Bestimmt das Kaliber. Waffen, die dieses Kaliber laden, akzeptieren das Magazin automatisch.")]
        public AmmoTypeSO ammoType;
        [Min(1)] public int baseCapacity = 15;

        [Header("Gewicht")]
        [Tooltip("Leergewicht des Magazins in kg (ohne Patronen)")]
        public float emptyWeightKg = 0.15f;

        [Header("Handling-Auswirkung (optional)")]
        [Tooltip("Multiplikator fuer die Nachladedauer. Trommelmagazine z.B. 1.3 (langsamer).")]
        [Min(0.1f)] public float reloadTimeMultiplier = 1f;
        [Tooltip("Multiplikator fuer die Waffenstreuung durch das Gewicht. Schwere Magazine z.B. 1.05.")]
        [Min(0.1f)] public float spreadMultiplier = 1f;

        [Header("Weltmodell")]
        [Tooltip("Wie dieses Magazin aussieht, wenn es lose in der Welt liegt")]
        public GameObject groundModelPrefab;

        [Header("Als Waffen-Attachment (MagPoint-Rail)")]
        [Tooltip("Wenn gesetzt, kann dieses Magazin zusaetzlich als Attachment montiert werden (AttachmentSO, Kategorie Magazine).")]
        public GameObject attachmentVisualPrefab;

        /// <summary> Does this magazine fit the specified caliber? </summary>
        public bool IsSameCaliber(AmmoTypeSO other) => other != null && ammoType == other;

        /// <summary> Display name including capacity, for UI lists. </summary>
        public string DisplayNameWithCapacity =>
            string.IsNullOrEmpty(displayName) ? $"{name} ({baseCapacity})" : $"{displayName} ({baseCapacity})";
    }
}

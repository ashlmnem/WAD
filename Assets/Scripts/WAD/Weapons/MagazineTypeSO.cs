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
        [Header("Identification")]
        public string magazineTypeId;
        public string displayName;
        public Sprite icon;

        [TextArea(2, 4)]
        [Tooltip("Short description for the Inspect window (V)")]
        public string description;

        [Header("Classification")]
        public MagazineClass magazineClass = MagazineClass.Standard;

        [Header("Ammunition & Capacity")]
        [Tooltip("Determines the caliber. Weapons that load this caliber accept the magazine automatically.")]
        public AmmoTypeSO ammoType;
        [Min(1)] public int baseCapacity = 15;

        [Header("Weight")]
        [Tooltip("Empty magazine weight in kg (without rounds)")]
        public float emptyWeightKg = 0.15f;

        [Header("Handling Impact (optional)")]
        [Tooltip("Multiplier for reload duration. Drum magazines, for example, use 1.3 (slower).")]
        [Min(0.1f)] public float reloadTimeMultiplier = 1f;
        [Tooltip("Multiplier for weapon spread caused by weight. Heavy magazines, for example, use 1.05.")]
        [Min(0.1f)] public float spreadMultiplier = 1f;

        [Header("World Model")]
        [Tooltip("How this magazine appears when lying loose in the world")]
        public GameObject groundModelPrefab;

        [Header("As Weapon Attachment (MagPoint-Rail)")]
        [Tooltip("When set, this magazine can also be mounted as an attachment (AttachmentSO, category Magazine).")]
        public GameObject attachmentVisualPrefab;

        /// <summary> Does this magazine fit the specified caliber? </summary>
        public bool IsSameCaliber(AmmoTypeSO other) => other != null && ammoType == other;

        /// <summary> Display name including capacity, for UI lists. </summary>
        public string DisplayNameWithCapacity =>
            string.IsNullOrEmpty(displayName) ? $"{name} ({baseCapacity})" : $"{displayName} ({baseCapacity})";
    }
}

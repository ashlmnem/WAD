using UnityEngine;
using WAD.Inventory;

namespace WAD.Weapons
{
    /// <summary>
    /// Ammunition type definition (caliber). Create it in the Editor via:
    /// Assets > Create > WAD > Ammo Type
    ///
    /// It implements IInteractable... no, IInventoryItem: loose rounds
    /// are tracked as a stackable item in the inventory.
    /// </summary>
    [CreateAssetMenu(fileName = "Ammo_", menuName = "WAD/Ammo Type")]
    public class AmmoTypeSO : ScriptableObject, IInventoryItem
    {
        public string ammoId;
        public string displayName;

        [Header("Ballistics")]
        public float baseDamage = 35f;
        public float penetrationFactor = 1f;
        public float muzzleVelocity = 400f;

        [Header("Weight")]
        public float weightPerRoundGrams = 12f;

        [Header("Visuals")]
        public GameObject tracerPrefab;
        public GameObject impactVFXPrefab;
        [Tooltip("Nach wie vielen Sekunden der Einschlags-Effekt zerstoert wird (Sicherheitsnetz, falls das VFX-Prefab sich nicht selbst aufraeumt)")]
        public float impactVFXLifetime = 4f;
        [Tooltip("Physische Huelse, die nach jedem Schuss ausgeworfen wird (Punkt: Huelsenauswurf-System) - je Kaliber ein eigenes Modell/Groesse")]
        public GameObject casingPrefab;
        public Sprite icon;

        // --- IInventoryItem (loose rounds, stackable) ---
        public string ItemId => ammoId;
        public string DisplayName => displayName;
        public float WeightKgPerUnit => weightPerRoundGrams / 1000f;
        public bool Stackable => true;
        public int MaxStackSize => 60;
        public Sprite Icon => icon;
    }
}
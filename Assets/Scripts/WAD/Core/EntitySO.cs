using UnityEngine;
using WAD.Inventory;

namespace WAD.Core
{
    /// <summary>
    /// Base data object for an Entity (e.g. Entity-001srp, Entity-003mn).
    /// Create in the Editor via: Assets > Create > WAD > Entity
    ///
    /// The actual special logic (e.g. "turns into M27 after the first shot",
    /// "calls helicopter") does NOT belong here, but in dedicated MonoBehaviour
    /// components on the world object or weapon prefab. This SO is only
    /// the data instance for identification and inventory display.
    ///
    /// Implements IInventoryItem so entities can be used directly by the generic
    /// inventory system (see InventoryManager).
    /// </summary>
    [CreateAssetMenu(fileName = "Entity_", menuName = "WAD/Entity")]
    public class EntitySO : ScriptableObject, IInventoryItem
    {
        [Header("Identification")]
        public string entityId;          // e.g. "Entity-001srp"
        public string displayName;       // e.g. "Handheld Flare Gun"
        [TextArea(3, 8)]
        public string description;

        [Header("Assignment")]
        public int discoveredOnLevel = 1;

        [Header("Visuals")]
        public GameObject worldPrefab;   // Pickup prefab in the world
        public Sprite icon;              // Inventory icon

        public enum EntityCategory
        {
            Weapon,
            Tool,
            Consumable,
            LevelExit,
            Anomalous
        }
        public EntityCategory category;

        [Header("Exit Function (if applicable)")]
        public bool canTriggerLevelExit;
        [Tooltip("If this entity directly triggers an exit, which target level index should it use?")]
        public int exitTargetLevelIndex = -1;

        [Header("Equippable Weapon (if Category = Weapon)")]
        [Tooltip("Prefab with WeaponController (and optionally Entity001srp or another component); it is taken into the hand from the inventory when used")]
        public GameObject equipablePrefab;

        [Header("Inventory")]
        public float weightKg = 1f;
        [Tooltip("Most entities are unique and cannot be stacked; manually enable exceptions")]
        public bool stackable = false;
        public int maxStackSize = 1;

        // --- IInventoryItem ---
        public string ItemId => entityId;
        public string DisplayName => displayName;
        public float WeightKgPerUnit => weightKg;
        public bool Stackable => stackable;
        public int MaxStackSize => maxStackSize;
        public Sprite Icon => icon;
    }
}
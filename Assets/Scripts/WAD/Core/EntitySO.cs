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
        [Header("Identifikation")]
        public string entityId;          // e.g. "Entity-001srp"
        public string displayName;       // e.g. "Handheld Flare Gun"
        [TextArea(3, 8)]
        public string description;

        [Header("Zuordnung")]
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

        [Header("Exit-Funktion (falls zutreffend)")]
        public bool canTriggerLevelExit;
        [Tooltip("Falls diese Entity direkt einen Exit ausloest, welcher Ziel-Level-Index?")]
        public int exitTargetLevelIndex = -1;

        [Header("Ausruestbare Waffe (falls Category = Weapon)")]
        [Tooltip("Prefab mit WeaponController (+ ggf. Entity001srp o.ae.) drauf - wird beim 'Benutzen' aus dem Inventar in die Hand genommen")]
        public GameObject equipablePrefab;

        [Header("Inventar")]
        public float weightKg = 1f;
        [Tooltip("Die meisten Entities sind Unikate (nicht stapelbar) - Ausnahmen manuell aktivieren")]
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
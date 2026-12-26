using UnityEngine;

namespace WAD.Inventory
{
    /// <summary>
    /// Shared interface for everything that can exist as a stack in the inventory:
    /// EntitySO, AmmoTypeSO (loose ammunition), and generic ItemSO (food, medkits,
    /// NVGs, etc.) all implement it.
    ///
    /// Weapons themselves (WeaponController instances) do NOT go through this
    /// interface; they continue to use PlayerWeaponHolder because they are not stackable items.
    /// </summary>
    public interface IInventoryItem
    {
        string ItemId { get; }
        string DisplayName { get; }
        float WeightKgPerUnit { get; }
        bool Stackable { get; }
        int MaxStackSize { get; }
        Sprite Icon { get; }
    }
}
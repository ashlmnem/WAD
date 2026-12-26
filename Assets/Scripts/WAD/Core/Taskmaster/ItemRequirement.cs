using UnityEngine;
using WAD.Inventory;
using WAD.Weapons;

namespace WAD.Core
{
    /// <summary>
    /// One item and quantity - shared by Taskmaster quests and combat jet repairs
    /// to avoid duplicating data structures.
    /// </summary>
    [System.Serializable]
    public class ItemRequirement
    {
        [Tooltip("Inventar-Item (EntitySO/AmmoTypeSO/ItemSO) oder MagazineTypeSO")]
        public Object itemAsset;
        public int quantity = 1;

        public IInventoryItem Item => itemAsset as IInventoryItem;
        public MagazineTypeSO MagazineType => itemAsset as MagazineTypeSO;
    }
}

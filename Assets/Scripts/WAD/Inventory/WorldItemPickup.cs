using UnityEngine;

namespace WAD.Inventory
{
    /// <summary>
    /// Attached to every collectible loot object in the world (food, ammunition,
    /// entities). References the associated SO (EntitySO / AmmoTypeSO / ItemSO)
    /// through the shared IInventoryItem interface.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class WorldItemPickup : MonoBehaviour, IInteractable
    {
        [Tooltip("EntitySO, AmmoTypeSO oder ItemSO - alle implementieren IInventoryItem")]
        public UnityEngine.Object itemAsset;
        public int quantity = 1;

        /// <summary> Triggered shortly before destruction when the player picks up the item (for example, so spawners can remember it). </summary>
        public event System.Action<WorldItemPickup> PickedUp;

        public IInventoryItem Item => itemAsset as IInventoryItem;

        public string InteractionPrompt => $"F - {Item?.DisplayName} aufheben";

        public void Interact(PlayerInteraction interactor)
        {
            TryPickUp(interactor.inventory);
        }

        public bool TryPickUp(InventoryManager inventory)
        {
            if (Item == null)
            {
                Debug.LogWarning($"[WorldItemPickup] {name}: itemAsset implementiert kein IInventoryItem.");
                return false;
            }

            if (inventory == null) return false;

            bool added = inventory.AddItem(Item, quantity);
            if (added)
            {
                PickedUp?.Invoke(this);
                Destroy(gameObject);
            }
            return added;
        }
    }
}
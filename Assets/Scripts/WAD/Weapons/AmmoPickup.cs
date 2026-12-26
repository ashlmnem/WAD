using UnityEngine;
using WAD.Inventory;

namespace WAD.Weapons
{
    /// <summary>
    /// Collectible loose ammunition (item 9). When picked up with 'F', the
    /// rounds are first added to the least-full reserve magazines of all
    /// equipped weapons in this caliber group; anything that does not fit
    /// goes into the inventory as a stackable item.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class AmmoPickup : MonoBehaviour, IInteractable
    {
        [Tooltip("Kaliber dieser Patronen.")]
        public AmmoTypeSO ammoType;

        [Tooltip("Anzahl Patronen in dieser Packung.")]
        public int rounds = 20;

        [Tooltip("Prompt-Text fuer die Interaktion.")]
        public string promptLabel = "Munition aufnehmen";

        public static event System.Action<AmmoPickup> PickedUp;

        public string InteractionPrompt => ammoType != null
            ? $"F - {promptLabel}: {rounds}x {ammoType.displayName}"
            : $"F - {promptLabel}";

        public void Interact(PlayerInteraction interactor)
        {
            if (ammoType == null) return;
            if (rounds <= 0) { Destroy(gameObject); return; }

            // 1) Refill reserve magazines of the caliber group first.
            int roundsIntoReserves = AmmoReloadService.FillReserveMagazines(interactor.weaponHolder, ammoType, rounds);

            // 2) Anything that does not fit in reserve magazines is stacked in the backpack as loose ammunition.
            int leftover = rounds - roundsIntoReserves;
            if (leftover > 0 && interactor.inventory != null)
            {
                interactor.inventory.AddItem(ammoType, leftover);
            }

            // 3) Feedback and cleanup.
            PickedUp?.Invoke(this);
            Destroy(gameObject);
        }
    }
}
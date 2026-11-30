using UnityEngine;
using WAD.Inventory;

namespace WAD.Weapons
{
    /// <summary>
    /// Sammelbare lose Munition (Punkt 9). Beim Aufheben mit 'F' wird die
    /// Patronenmenge zuerst in die am wenigsten vollen Reserve-Magazine aller
    /// ausgeruesteten Waffen dieser Kalibergruppe gefuellt; was nicht hineinpasst,
    /// landet stapelbar im Inventar.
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

            // 1) Zuert Reserve-Magazine der Kalibergruppe nachfuellen.
            int roundsIntoReserves = AmmoReloadService.FillReserveMagazines(interactor.weaponHolder, ammoType, rounds);

            // 2) Was nicht in Reserve-Magazine passt, stapelt im Rucksack als lose Munition.
            int leftover = rounds - roundsIntoReserves;
            if (leftover > 0 && interactor.inventory != null)
            {
                interactor.inventory.AddItem(ammoType, leftover);
            }

            // 3) Feedback + aufraeumen.
            PickedUp?.Invoke(this);
            Destroy(gameObject);
        }
    }
}
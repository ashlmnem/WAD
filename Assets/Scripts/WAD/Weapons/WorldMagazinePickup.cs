using UnityEngine;
using WAD.Weapons;

namespace WAD.Inventory
{
    /// <summary>
    /// Attached to a magazine object in the world. It now references a
    /// MagazineTypeSO (items 6+7+8). When picked up, it checks which
    /// equipped weapon accepts this TYPE (no longer only "the same ammunition
    /// type," but explicitly through WeaponSO.compatibleMagazineTypes).
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class WorldMagazinePickup : MonoBehaviour, IInteractable
    {
        [Header("Magazine Type")]
        public MagazineTypeSO magazineType;
        [Tooltip("-1 = full. Otherwise, the exact number of rounds in this found magazine.")]
        public int currentRounds = -1;

        /// <summary> Raised shortly before destruction when the magazine is picked up. </summary>
        public event System.Action<WorldMagazinePickup> PickedUp;

        public string InteractionPrompt => $"F - Pick up magazine ({magazineType?.displayName})";

        public void Interact(PlayerInteraction interactor)
        {
            TryPickUp(interactor.weaponHolder);
        }

        public bool TryPickUp(PlayerWeaponHolder weaponHolder)
        {
            if (weaponHolder == null || magazineType == null) return false;

            foreach (var weapon in weaponHolder.equippedWeapons)
            {
                if (weapon != null && weapon.weaponData != null && weapon.weaponData.AcceptsMagazine(magazineType))
                {
                    var magazine = new Magazine(magazineType, currentRounds);
                    weapon.reserveMagazines.Add(magazine);
                    weapon.NotifyAmmoChanged(); // Update the HUD immediately, not only on the next shot
                    PickedUp?.Invoke(this);
                    Destroy(gameObject);
                    return true;
                }
            }

            return false;
        }
    }
}
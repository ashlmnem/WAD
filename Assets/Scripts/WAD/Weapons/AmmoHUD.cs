using UnityEngine;
using UnityEngine.UI;
using WAD.Weapons;

namespace WAD.Weapons.UI
{
    /// <summary>
    /// Simple HUD display "12 / 45" (loaded magazine / total reserve ammunition).
    /// Attach it to a Text UI element in a HUD canvas and assign weaponHolder.
    /// It automatically binds to the currently active weapon.
    /// </summary>
    public class AmmoHUD : MonoBehaviour
    {
        [Header("References")]
        public PlayerWeaponHolder weaponHolder;
        public Text ammoText;

        private WeaponController currentlySubscribed;

        private void Update()
        {
            WeaponController active = weaponHolder != null ? weaponHolder.GetActiveWeapon() : null;

            if (active != currentlySubscribed)
            {
                if (currentlySubscribed != null) currentlySubscribed.OnAmmoChanged -= UpdateText;
                if (active != null)
                {
                    active.OnAmmoChanged += UpdateText;
                    // Immediately display the current counts
                    int current = active.loadedMagazine != null ? active.loadedMagazine.currentRounds : 0;
                    int reserve = 0;
                    foreach (var mag in active.reserveMagazines) reserve += mag.currentRounds;
                    UpdateText(current, reserve);
                }
                else
                {
                    if (ammoText != null) ammoText.text = "";
                }
                currentlySubscribed = active;
            }
        }

        private void OnDestroy()
        {
            // Without unsubscribing, the handler remained attached to a destroyed weapon
            // (delegate leak).
            if (currentlySubscribed != null)
            {
                currentlySubscribed.OnAmmoChanged -= UpdateText;
                currentlySubscribed = null;
            }
        }

        private void UpdateText(int current, int reserve)
        {
            if (ammoText != null) ammoText.text = $"{current} / {reserve}";
        }
    }
}

using UnityEngine;
using UnityEngine.UI;
using WAD.Weapons;

namespace WAD.Inventory
{
    /// <summary>
    /// Displays the equipped weapons (PlayerWeaponHolder.equippedWeapons) as
    /// a simple text list in the inventory panel.
    /// </summary>
    public class EquippedWeaponsUI : MonoBehaviour
    {
        public PlayerWeaponHolder weaponHolder;
        public Text weaponListText;

        private void Update()
        {
            if (weaponHolder == null || weaponListText == null) return;

            if (weaponHolder.equippedWeapons.Count == 0)
            {
                weaponListText.text = "Keine Waffen ausgerüstet";
                return;
            }

            string result = "";
            if (weaponHolder.IsCassetteHeld)
                result = "[3] Music Cassette\n";
            for (int i = 0; i < weaponHolder.equippedWeapons.Count; i++)
            {
                var weapon = weaponHolder.equippedWeapons[i];
                if (weapon == null || weapon.weaponData == null) continue;

                int current = weapon.loadedMagazine != null ? weapon.loadedMagazine.currentRounds : 0;
                // Capacity now comes from the actually loaded magazine (it can differ
                // from the base capacity through attachments or magazine-type changes).
                // Falls back to the weapon's default magazine type if nothing is loaded.
                int capacity = weapon.loadedMagazine != null
                    ? weapon.loadedMagazine.capacity
                    : (weapon.weaponData.DefaultMagazineType != null ? weapon.weaponData.DefaultMagazineType.baseCapacity : 0);

                result += $"[{i + 1}] {weapon.weaponData.displayName} ({current}/{capacity})\n";
            }
            weaponListText.text = result;
        }
    }
}


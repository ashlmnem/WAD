using System.Collections.Generic;
using UnityEngine;

namespace WAD.Weapons
{
    /// <summary>
    /// Service for item 9: load ammunition into reserve magazines.
    ///
    /// 'FillReserveMagazines' distributes rounds of a caliber across the least-full
    /// reserve magazines of ALL equipped weapons that use this magazine/ammunition
    /// type. It returns the number of rounds consumed so a caller can place the remainder
    /// elsewhere when no space remains (for example, as a stackable inventory item).
    /// </summary>
    public static class AmmoReloadService
    {
        /// <summary>
        /// Fills the least-full compatible reserve magazines with
        /// 'amount' rounds. Returns the number of rounds actually consumed.
        /// </summary>
        public static int FillReserveMagazines(PlayerWeaponHolder weaponHolder, AmmoTypeSO ammo, int amount)
        {
            if (weaponHolder == null || ammo == null || amount <= 0) return 0;

            List<Magazine> reserves = CollectFillableReserves(weaponHolder.equippedWeapons, ammo);

            int remaining = amount;
            foreach (var mag in reserves)
            {
                if (remaining <= 0) break;
                int space = mag.capacity - mag.currentRounds;
                if (space <= 0) continue;

                int toAdd = Mathf.Min(space, remaining);
                mag.currentRounds += toAdd;
                remaining -= toAdd;
            }

            int used = amount - remaining;

            // Update the HUD immediately (ammunition display/feedback).
            if (used > 0)
            {
                foreach (var weapon in weaponHolder.equippedWeapons)
                {
                    if (weapon != null) weapon.NotifyAmmoChanged();
                }
            }

            return used;
        }

        /// <summary>
        /// Loads loose ammunition from the inventory into ALL magazines of equipped
        /// weapons that fit the caliber of the round - first into the LOADED
        /// (active) magazine, then into reserve magazines (emptiest first).
        /// Consumes exactly as many rounds as can actually be loaded.
        /// Returns the consumed amount (0 = nothing loaded).
        /// </summary>
        public static int LoadAmmoFromInventory(WAD.Inventory.InventoryManager inventory,
            PlayerWeaponHolder weaponHolder, AmmoTypeSO ammo)
        {
            if (inventory == null || weaponHolder == null || ammo == null) return 0;

            int available = inventory.GetQuantity(ammo.ItemId);
            if (available <= 0) return 0;

            var targets = new List<Magazine>();

            // 1) Loaded magazine first (only when compatible).
            if (weaponHolder.equippedWeapons != null)
            {
                foreach (var weapon in weaponHolder.equippedWeapons)
                {
                    if (weapon == null) continue;
                    if (weapon.loadedMagazine != null && !weapon.loadedMagazine.IsFull
                        && MagTypeMatches(weapon.loadedMagazine, ammo))
                    {
                        targets.Add(weapon.loadedMagazine);
                    }
                }
            }

            // 2) Reserve magazines (emptiest first).
            targets.AddRange(CollectFillableReserves(weaponHolder.equippedWeapons, ammo));

            int requested = Mathf.Min(available, 999);
            int remaining = requested;
            foreach (var mag in targets)
            {
                if (remaining <= 0) break;
                int space = mag.capacity - mag.currentRounds;
                if (space <= 0) continue;
                int toAdd = Mathf.Min(space, remaining);
                mag.currentRounds += toAdd;
                remaining -= toAdd;
            }

            int used = requested - remaining;
            if (used <= 0) return 0;

            // Remove only the rounds actually consumed from the inventory.
            inventory.RemoveItem(ammo.ItemId, used);

            foreach (var weapon in weaponHolder.equippedWeapons)
            {
                if (weapon != null) weapon.NotifyAmmoChanged();
            }

            return used;
        }

        private static bool MagTypeMatches(Magazine mag, AmmoTypeSO ammo)
        {
            return mag != null && mag.ammoType != null && mag.ammoType == ammo;
        }

        /// <summary>
        /// Collects all non-full reserve magazines whose type matches the given
        /// caliber, ordered by fill amount (fewest rounds first),
        /// so the emptiest magazines are filled first.
        /// </summary>
        private static List<Magazine> CollectFillableReserves(IList<WeaponController> weapons, AmmoTypeSO ammo)
        {
            var result = new List<Magazine>();

            if (weapons == null) return result;

            foreach (var weapon in weapons)
            {
                if (weapon == null || weapon.reserveMagazines == null) continue;

                foreach (var mag in weapon.reserveMagazines)
                {
                    if (mag == null || mag.IsFull) continue;
                    if (mag.ammoType == null || mag.ammoType != ammo) continue;

                    result.Add(mag);
                }
            }

            result.Sort((a, b) => a.currentRounds.CompareTo(b.currentRounds));
            return result;
        }
    }
}
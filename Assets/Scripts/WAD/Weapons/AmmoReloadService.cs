using System.Collections.Generic;
using UnityEngine;

namespace WAD.Weapons
{
    /// <summary>
    /// Dienst fuer Punkt 9: Munition in Reserve-Magazine nachladen.
    ///
    /// 'FillReserveMagazines' verteilt Patronen eines Kalibers auf die am
    /// wenigsten vollen Reserve-Magazine ALLER ausgeruesteten Waffen, die diesen
    /// Magazin-/Munitionstyp verwenden. Gibt die verbrauchte Patronenzahl zurueck,
    /// damit ein Aufrufer den Rest (falls kein Platz mehr frei ist) woanders
    /// unterbringen kann (z.B. stapelbar im Inventar).
    /// </summary>
    public static class AmmoReloadService
    {
        /// <summary>
        /// Fuellt die am wenigsten vollen, kompatiblen Reserve-Magazine mit
        /// 'amount' Patronen. Liefert die tatsaechlich verbrauchten Patronen.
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

            // HUD unmittelbar aktualisieren (Munitionsanzeige/Rueckmeldung).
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
        /// Laedt lose Munition aus dem Inventar in ALLE Magazine der ausgeruesteten
        /// Waffen, die zu dem Kaliber der Patrone passen - zuerst in das GELADENE
        /// (aktive) Magazin, danach in die Reserve-Magazine (leerste zuerst).
        /// Verbraucht genau so viele Patronen, wie tatsaechlich aufgenommen werden
        /// konnten. Liefert die verbrauchte Anzahl zurueck (0 = nichts geladen).
        /// </summary>
        public static int LoadAmmoFromInventory(WAD.Inventory.InventoryManager inventory,
            PlayerWeaponHolder weaponHolder, AmmoTypeSO ammo)
        {
            if (inventory == null || weaponHolder == null || ammo == null) return 0;

            int available = inventory.GetQuantity(ammo.ItemId);
            if (available <= 0) return 0;

            var targets = new List<Magazine>();

            // 1) GELADENES Magazin zuerst (nur wenn kompatibel & volles Thema des Features).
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

            // 2) Reserve-Magazine (leerste zuerst).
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

            // Nur die tatsaechlich verbrauchten Patronen aus dem Inventar ziehen.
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
        /// Sammelt alle nicht-vollen Reserve-Magazine, deren Typ zum gegebenen
        /// Kaliber passt, geordnet nach Fuellmenge (wenigste Patronen zuerst),
        /// damit zuerst die leersten Magazine befuellt werden.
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
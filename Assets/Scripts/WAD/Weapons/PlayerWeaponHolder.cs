using System.Collections.Generic;
using UnityEngine;
using WAD.Player;

namespace WAD.Weapons
{
    /// <summary>
    /// Verwaltet die aktuell ausgeruesteten Waffen (max. 2 Slots).
    /// Setzt konsequent WeaponController.SetEquipped(), damit lose in der
    /// Welt liegende Waffen NICHT auf Spieler-Eingaben reagieren, bevor sie
    /// tatsaechlich aufgehoben wurden.
    /// </summary>
    public class PlayerWeaponHolder : MonoBehaviour
    {
        [Header("Referenzen")]
        public Transform weaponSocket;
        public TarkovMovementController movementController;
        public Camera playerCamera;
        public FirstPersonCameraLook cameraLook;
        [Tooltip("Optional. Wird fuer Blindfeuer an die Waffe durchgereicht; falls leer, wird es gesucht.")]
        public PlayerLean playerLean;

        [Header("Slots")]
        public int maxWeaponSlots = 2;

        [Header("Ausgeruestete Waffen")]
        public List<WeaponController> equippedWeapons = new List<WeaponController>();
        private int activeWeaponIndex = -1;

        private void Start()
        {
            // Faengt auch manuell im Inspector vorbefuellte 'Equipped Weapons'-
            // Eintraege ab (z.B. zum schnellen Testen). EquipWeaponAtIndex(0)
            // setzt SetEquipped(true) nur auf die aktivierte Waffe und false auf
            // die Uebrigen - vorher hatten ALLEN SetEquipped(true), sodass eine
            // reaktivierte inaktive Waffe trotzdem auf Eingaben reagiert haette.
            if (equippedWeapons.Count > 0)
            {
                EquipWeaponAtIndex(0);
            }
        }

        private void Update()
        {
            HandleWeaponSwitchInput();
        }

        private void HandleWeaponSwitchInput()
        {
            if (Input.GetKeyDown(KeyCode.Alpha1)) EquipWeaponAtIndex(0);
            if (Input.GetKeyDown(KeyCode.Alpha2)) EquipWeaponAtIndex(1);
        }

        public void EquipWeaponAtIndex(int index)
        {
            if (index < 0 || index >= equippedWeapons.Count) return;
            if (index == activeWeaponIndex) return;

            foreach (var weapon in equippedWeapons)
            {
                if (weapon == null) continue;
                weapon.gameObject.SetActive(false);
                weapon.SetEquipped(false);
            }

            activeWeaponIndex = index;
            var active = equippedWeapons[activeWeaponIndex];
            if (active == null)
            {
                Debug.LogWarning($"[PlayerWeaponHolder] Leerer Eintrag in 'Equipped Weapons' an Index {index} - bitte im Inspector bereinigen.");
                return;
            }
            active.gameObject.SetActive(true);
            active.SetEquipped(true);
            active.playerCamera = playerCamera;
            active.movementController = movementController;
        }

        /// <summary>
        /// Fuegt eine neu gefundene/aufgenommene Waffe hinzu. Ist bereits die
        /// maximale Slot-Anzahl erreicht, wird zuerst die aktuell aktive
        /// Waffe am Boden vor dem Spieler abgelegt (bleibt aufsammelbar).
        /// </summary>
        public void PickUpWeapon(WeaponController weapon)
        {
            if (weapon == null) return;

            if (equippedWeapons.Count >= maxWeaponSlots)
            {
                int dropIndex = activeWeaponIndex >= 0 ? activeWeaponIndex : 0;
                DropWeapon(dropIndex);
            }

            if (weaponSocket != null)
            {
                weapon.transform.SetParent(weaponSocket);
                weapon.transform.localPosition = Vector3.zero;
                weapon.transform.localRotation = Quaternion.identity;
            }
            else
            {
                Debug.LogWarning($"[PlayerWeaponHolder:{name}] 'Weapon Socket' ist nicht zugewiesen - die Waffe bleibt an ihrer aktuellen Position.", this);
            }
            weapon.gameObject.SetActive(false);
            weapon.SetEquipped(true); // ab jetzt reagiert sie auf Eingaben (sobald aktiv geschaltet)

            WireRuntimeReferences(weapon);

            equippedWeapons.Add(weapon);
            EquipWeaponAtIndex(equippedWeapons.Count - 1);
        }

        /// <summary>
        /// Verknuepft alle Referenzen, die NICHT im Waffen-Prefab selbst
        /// gespeichert werden koennen, weil sie auf spezifische Szenen-Objekte
        /// (Spieler-Kamera etc.) zeigen - Prefab-Assets duerfen so etwas nicht
        /// dauerhaft referenzieren. Wird bei JEDEM Ausruesten automatisch
        /// aufgerufen, egal ob die Waffe frisch gefunden, aus dem Inventar
        /// benutzt oder durch Entity-001srp-Transformation entstanden ist.
        /// </summary>
        private void WireRuntimeReferences(WeaponController weapon)
        {
            // Kamera-Look: wird sowohl vom Recoil (WeaponRecoil) als auch von der
            // Nachlade-Kamera-Animation (WeaponController.TriggerReloadAnimation)
            // gebraucht. Ohne diese Zeile bliebe WeaponController.cameraLook null
            // und die Nachlade-Animation wuerde nie abgespielt.
            if (weapon.cameraLook == null)
            {
                weapon.cameraLook = cameraLook;
            }

            // WeaponAttachmentManager sitzt bei mehreren Waffen-Prefabs auf
            // DEMSELBEN GameObject, war aber im Feld 'attachments' nicht
            // zugewiesen - dadurch wurden Optik-Spread, Recoil-Multiplikator,
            // ADS-FOV und Zielpunkt der Optik komplett ignoriert.
            if (weapon.attachments == null)
            {
                weapon.SetAttachmentManager(weapon.GetComponent<WAD.Weapons.Attachments.WeaponAttachmentManager>());
            }

            // Blindfeuer braucht den Lean-Zustand des Spielers.
            if (weapon.playerLean == null && playerLean == null)
            {
                playerLean = GetComponentInChildren<PlayerLean>();
            }
            if (weapon.playerLean == null)
            {
                weapon.playerLean = playerLean;
            }

            var recoil = weapon.GetComponent<WAD.Weapons.WeaponRecoil>();
            if (recoil != null && recoil.cameraLook == null)
            {
                recoil.cameraLook = cameraLook;
            }

            var entitySrp = weapon.GetComponent<WAD.Entities.Entity001srp>();
            if (entitySrp != null)
            {
                entitySrp.AutoWireReferences(this);
            }
        }

        /// <summary>
        /// Entfernt eine Waffe aus den Slots, OHNE sie in der Welt abzulegen.
        /// Gedacht fuer Waffen, die sich selbst ersetzen/zerstoeren (z.B.
        /// Entity-001srp) - ohne das blieb der zerstoerte Flare-Gun-Eintrag als
        /// Fake-Null in 'equippedWeapons' liegen und belegte dauerhaft einen Slot.
        /// </summary>
        public void RemoveWeapon(WeaponController weapon)
        {
            if (weapon == null) return;

            int index = equippedWeapons.IndexOf(weapon);
            if (index < 0) return;

            equippedWeapons.RemoveAt(index);

            // Indizes nach dem entfernten Eintrag verschieben sich.
            if (activeWeaponIndex > index) activeWeaponIndex--;
            else if (activeWeaponIndex == index) activeWeaponIndex = -1;

            if (equippedWeapons.Count > 0 && activeWeaponIndex < 0)
            {
                EquipWeaponAtIndex(0);
            }
        }

        /// <summary> Legt eine ausgeruestete Waffe am Boden ab - bleibt in der Welt aufsammelbar, reagiert danach wieder NICHT auf Eingaben. </summary>
        public void DropWeapon(int index)
        {
            if (index < 0 || index >= equippedWeapons.Count) return;

            var weapon = equippedWeapons[index];
            equippedWeapons.RemoveAt(index);

            if (weapon == null) return;

            weapon.transform.SetParent(null);
            weapon.transform.position = transform.position + transform.forward * 1f;
            weapon.gameObject.SetActive(true);
            weapon.SetEquipped(false); // liegt jetzt nur noch als Loot rum, reagiert nicht mehr auf Eingaben

            if (weapon.GetComponent<Collider>() == null)
            {
                var col = weapon.gameObject.AddComponent<BoxCollider>();
                col.size = Vector3.one * 0.2f;
            }

            activeWeaponIndex = -1;
            if (equippedWeapons.Count > 0)
            {
                EquipWeaponAtIndex(0);
            }
        }

        public WeaponController GetActiveWeapon()
        {
            if (activeWeaponIndex < 0 || activeWeaponIndex >= equippedWeapons.Count) return null;
            return equippedWeapons[activeWeaponIndex];
        }

        public float GetTotalEquippedWeaponsWeightKg()
        {
            float total = 0f;
            foreach (var weapon in equippedWeapons)
            {
                if (weapon == null) continue;
                total += weapon.GetTotalWeightKg();
            }
            return total;
        }

        public int CountMagazines(MagazineTypeSO magazineType)
        {
            if (magazineType == null) return 0;

            int count = 0;
            foreach (WeaponController weapon in equippedWeapons)
            {
                if (weapon == null) continue;
                if (weapon.loadedMagazine != null && weapon.loadedMagazine.magazineType == magazineType) count++;

                if (weapon.reserveMagazines == null) continue;
                foreach (Magazine magazine in weapon.reserveMagazines)
                {
                    if (magazine != null && magazine.magazineType == magazineType) count++;
                }
            }

            return count;
        }

        public int RemoveMagazines(MagazineTypeSO magazineType, int amount)
        {
            if (magazineType == null || amount <= 0) return 0;

            int removed = 0;
            foreach (WeaponController weapon in equippedWeapons)
            {
                if (weapon == null || removed >= amount) continue;

                if (weapon.reserveMagazines != null)
                {
                    for (int i = weapon.reserveMagazines.Count - 1; i >= 0 && removed < amount; i--)
                    {
                        Magazine magazine = weapon.reserveMagazines[i];
                        if (magazine == null || magazine.magazineType != magazineType) continue;
                        weapon.reserveMagazines.RemoveAt(i);
                        removed++;
                    }
                }

                if (removed < amount && weapon.loadedMagazine != null && weapon.loadedMagazine.magazineType == magazineType)
                {
                    weapon.loadedMagazine = null;
                    removed++;
                }

                weapon.NotifyAmmoChanged();
            }

            return removed;
        }

        public bool CanAcceptMagazine(MagazineTypeSO magazineType)
        {
            if (magazineType == null || equippedWeapons == null) return false;
            foreach (WeaponController weapon in equippedWeapons)
            {
                if (weapon != null && weapon.weaponData != null && weapon.weaponData.AcceptsMagazine(magazineType)) return true;
            }
            return false;
        }

        public int AddReserveMagazines(MagazineTypeSO magazineType, int amount)
        {
            if (amount <= 0 || !CanAcceptMagazine(magazineType)) return 0;

            foreach (WeaponController weapon in equippedWeapons)
            {
                if (weapon == null || weapon.weaponData == null || !weapon.weaponData.AcceptsMagazine(magazineType)) continue;
                if (weapon.reserveMagazines == null) weapon.reserveMagazines = new List<Magazine>();

                for (int i = 0; i < amount; i++) weapon.reserveMagazines.Add(new Magazine(magazineType));
                weapon.NotifyAmmoChanged();
                return amount;
            }

            return 0;
        }
    }
}
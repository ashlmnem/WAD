using System.Collections.Generic;
using UnityEngine;
using WAD.Player;
using WAD.Inventory;
using WAD.Radio;

namespace WAD.Weapons
{
    /// <summary>
    /// Manages the currently equipped weapons (maximum 2 slots).
    /// Consistently calls WeaponController.SetEquipped() so weapons lying loose
    /// in the world do not react to player input until they are actually picked up.
    /// </summary>
    public class PlayerWeaponHolder : MonoBehaviour
    {
        [Header("Referenzen")]
        public Transform weaponSocket;
        public TarkovMovementController movementController;
        public Camera playerCamera;
        public FirstPersonCameraLook cameraLook;
        [Header("Slot 3 - Cassette")]
        [Tooltip("Child transform under which the held cassette prefab is placed.")]
        public Transform cassetteSocket;
        [Tooltip("Optional. Wird fuer Blindfeuer an die Waffe durchgereicht; falls leer, wird es gesucht.")]
        public PlayerLean playerLean;

        [Header("Slots")]
        public int maxWeaponSlots = 2;

        [Header("Ausgeruestete Waffen")]
        public List<WeaponController> equippedWeapons = new List<WeaponController>();
        private int activeWeaponIndex = -1;
        private int weaponIndexBeforeCassette = -1;
        private MusicCassetteSO heldCassette;
        private GameObject heldCassetteInstance;
        public bool IsCassetteHeld => heldCassette != null || heldCassetteInstance != null;

        private void Start()
        {
            // Also handles manually prefilled 'Equipped Weapons' entries in the Inspector
            // (for example, for quick testing). EquipWeaponAtIndex(0) sets
            // SetEquipped(true) only on the active weapon and false on the others.
            // Previously ALL weapons had SetEquipped(true), allowing a reactivated
            // inactive weapon to react to input.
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
            if (Input.GetKeyDown(KeyCode.Alpha3)) ToggleCassetteSlot();
        }

        public void EquipWeaponAtIndex(int index)
        {
            if (heldCassette != null || heldCassetteInstance != null)
            {
                UnequipCassetteSlot(false);
            }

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

        public MusicCassetteSO GetHeldCassette() => heldCassette;

        public void ConsumeHeldCassette()
        {
            heldCassette = null;
            if (heldCassetteInstance != null)
            {
                Destroy(heldCassetteInstance);
                heldCassetteInstance = null;
            }

            if (weaponIndexBeforeCassette >= 0)
            {
                int restoreIndex = weaponIndexBeforeCassette;
                weaponIndexBeforeCassette = -1;
                activeWeaponIndex = -1;
                EquipWeaponAtIndex(restoreIndex);
            }
        }

        public void ToggleCassetteSlot()
        {
            if (heldCassette != null || heldCassetteInstance != null)
            {
                UnequipCassetteSlot(true);
                return;
            }

            var inventory = GetComponent<InventoryManager>();
            if (inventory == null)
                inventory = FindFirstObjectByType<InventoryManager>();

            if (inventory == null) return;

            InventoryStack cassetteStack = inventory.stacks.Find(
                stack => stack?.itemAsset is MusicCassetteSO);
            if (cassetteStack?.itemAsset is not MusicCassetteSO cassette) return;

            EquipCassette(cassette);
        }

        public bool EquipCassette(MusicCassetteSO cassette)
        {
            if (cassette == null) return false;
            if (heldCassette != null || heldCassetteInstance != null)
            {
                UnequipCassetteSlot(false);
            }

            weaponIndexBeforeCassette = activeWeaponIndex >= 0 ? activeWeaponIndex : 0;
            activeWeaponIndex = -1;

            foreach (var weapon in equippedWeapons)
            {
                if (weapon == null) continue;
                weapon.gameObject.SetActive(false);
                weapon.SetEquipped(false);
            }

            heldCassette = cassette;
            if (cassette.heldPrefab != null)
            {
                Transform parent = cassetteSocket != null ? cassetteSocket : weaponSocket;
                heldCassetteInstance = parent != null
                    ? Instantiate(cassette.heldPrefab, parent)
                    : Instantiate(cassette.heldPrefab);
            }
            else
            {
                heldCassetteInstance = new GameObject("HeldCassette");
                if (cassetteSocket != null)
                    heldCassetteInstance.transform.SetParent(cassetteSocket, false);
                heldCassetteInstance.transform.localPosition = Vector3.zero;
                heldCassetteInstance.transform.localScale = Vector3.one * 0.15f;
                heldCassetteInstance.AddComponent<BoxCollider>().enabled = false;
            }

            return true;
        }

        private void UnequipCassetteSlot(bool restoreWeapon)
        {
            heldCassette = null;
            if (heldCassetteInstance != null)
            {
                Destroy(heldCassetteInstance);
                heldCassetteInstance = null;
            }

            if (weaponIndexBeforeCassette >= 0)
            {
                int restoreIndex = weaponIndexBeforeCassette;
                weaponIndexBeforeCassette = -1;
                activeWeaponIndex = -1;
                if (restoreWeapon) EquipWeaponAtIndex(restoreIndex);
            }
        }

        /// <summary>
        /// Adds a newly found/picked-up weapon. If the maximum slot count is
        /// already reached, the currently active weapon is first dropped on
        /// the ground in front of the player (and remains collectible).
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
            weapon.SetEquipped(true); // from now on, it reacts to input once activated

            WireRuntimeReferences(weapon);

            equippedWeapons.Add(weapon);
            EquipWeaponAtIndex(equippedWeapons.Count - 1);
        }

        /// <summary>
        /// Links all references that cannot be stored in the weapon prefab itself
        /// because they point to scene-specific objects (player camera, etc.).
        /// Prefab assets must not permanently reference such objects. It is called
        /// automatically whenever ANY weapon is equipped, whether newly found,
        /// used from the inventory, or created by an Entity-001srp transformation.
        /// </summary>
        private void WireRuntimeReferences(WeaponController weapon)
        {
            // Camera look: used by recoil (WeaponRecoil) and reload camera animation
            // (WeaponController.TriggerReloadAnimation). Without this line,
            // WeaponController.cameraLook would remain null and reload animation would never play.
            if (weapon.cameraLook == null)
            {
                weapon.cameraLook = cameraLook;
            }

            // Several weapon prefabs have WeaponAttachmentManager on the SAME
            // GameObject, but it was not assigned to the 'attachments' field.
            // As a result, optic spread, recoil multiplier, ADS FOV, and aim point were ignored.
            if (weapon.attachments == null)
            {
                weapon.SetAttachmentManager(weapon.GetComponent<WAD.Weapons.Attachments.WeaponAttachmentManager>());
            }

            // Blind fire needs the player's lean state.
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
        /// Removes a weapon from the slots WITHOUT dropping it into the world.
        /// Intended for weapons that replace/destroy themselves (for example,
        /// Entity-001srp). Without this, a destroyed flare-gun entry remained
        /// as a fake null in 'equippedWeapons' and permanently occupied a slot.
        /// </summary>
        public void RemoveWeapon(WeaponController weapon)
        {
            if (weapon == null) return;

            int index = equippedWeapons.IndexOf(weapon);
            if (index < 0) return;

            equippedWeapons.RemoveAt(index);

            // Indices shift after the removed entry.
            if (activeWeaponIndex > index) activeWeaponIndex--;
            else if (activeWeaponIndex == index) activeWeaponIndex = -1;

            if (equippedWeapons.Count > 0 && activeWeaponIndex < 0)
            {
                EquipWeaponAtIndex(0);
            }
        }

        /// <summary> Drops an equipped weapon to the ground - it remains collectible and stops reacting to input. </summary>
        public void DropWeapon(int index)
        {
            if (index < 0 || index >= equippedWeapons.Count) return;

            var weapon = equippedWeapons[index];
            equippedWeapons.RemoveAt(index);

            if (weapon == null) return;

            weapon.transform.SetParent(null);
            weapon.transform.position = transform.position + transform.forward * 1f;
            weapon.gameObject.SetActive(true);
            weapon.SetEquipped(false); // now it is only loot and no longer reacts to input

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
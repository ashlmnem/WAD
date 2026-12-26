using System.Collections.Generic;
using UnityEngine;
using WAD.Procedural;
using WAD.Weapons;

namespace WAD.Inventory
{
    /// <summary>
    /// Automatically added by EnemyController.Die(). Rolls loot from a LootTableSO
    /// once on death, plus an optional weapon. The player searches it through
    /// interaction (see PlayerInteraction); everything goes into the inventory,
    /// or the weapon is equipped directly.
    /// </summary>
    public class CorpseSearchable : MonoBehaviour, IInteractable
    {
        public LootTableSO lootTable;
        public WeaponSO droppedWeapon;
        [Range(0f, 1f)] public float droppedWeaponChance = 0.5f;
        [Tooltip("Existing enemy weapon instance. Preserves its randomized attachments and magazine state.")]
        public WeaponController droppedWeaponInstance;

        [Tooltip("Falls du ein fertiges Waffen-Weltmodell-Prefab hast (mit WeaponController drauf)")]
        public GameObject droppedWeaponWorldPrefab;

        private readonly List<(IInventoryItem item, int quantity)> rolledLoot = new List<(IInventoryItem, int)>();
        private bool weaponRolled;
        private bool hasBeenSearched;

        public bool HasWeapon => weaponRolled;
        public string InteractionPrompt => "F - Durchsuchen";

        public void Interact(PlayerInteraction interactor)
        {
            Search(interactor.inventory, interactor.weaponHolder);
        }

        /// <summary> Called once on death (see EnemyController.SpawnLootableCorpse). </summary>
        public void RollLoot()
        {
            if (lootTable != null)
            {
                // Up to three item rolls per corpse, like small "pockets"
                var rng = new System.Random(GetInstanceID());
                int rolls = rng.Next(1, 4);

                for (int i = 0; i < rolls; i++)
                {
                    var entry = lootTable.RollWeighted(rng);
                    if (entry?.itemAsset is IInventoryItem item)
                    {
                        // Random.Next(min, maxExclusive) throws an ArgumentOutOfRangeException
                        // if the LootTable accidentally has minQuantity > maxQuantity.
                        int lo = Mathf.Min(entry.minQuantity, entry.maxQuantity);
                        int hi = Mathf.Max(entry.minQuantity, entry.maxQuantity);
                        int qty = rng.Next(lo, hi + 1);
                        rolledLoot.Add((item, qty));
                    }
                }
            }

            if ((droppedWeaponInstance != null || droppedWeapon != null) && Random.value <= droppedWeaponChance)
            {
                weaponRolled = true;
            }
        }

        /// <summary> Collects ammunition from the magazines of the supplied weapon as
        /// stackable loot so the player can take it into the inventory by searching
        /// after the kill. Called by EnemyController on death. </summary>
        public void AddMagazineAmmoLoot(WeaponController weapon)
        {
            if (weapon == null) return;

            // Stack collected ammunition by caliber (do not stack each magazine separately).
            var stacked = new Dictionary<AmmoTypeSO, int>();
            void Collect(Magazine mag)
            {
                if (mag == null) return;
                int count = mag.currentRounds;
                if (count <= 0 || mag.ammoType == null) return;
                if (stacked.ContainsKey(mag.ammoType)) stacked[mag.ammoType] += count;
                else stacked[mag.ammoType] = count;
            }
            if (weapon.loadedMagazine != null) Collect(weapon.loadedMagazine);
            if (weapon.reserveMagazines != null)
                foreach (var mag in weapon.reserveMagazines) Collect(mag);

            foreach (var kv in stacked)
            {
                if (kv.Key == null || kv.Value <= 0) continue;
                // Clamp stacking to MaxStackSize so real magazines are handled correctly.
                int qty = kv.Value;
                while (qty > 0)
                {
                    int take = Mathf.Min(qty, Mathf.Max(1, kv.Key.MaxStackSize));
                    rolledLoot.Add((kv.Key, take));
                    qty -= take;
                }
            }
        }

        /// <summary> Called by PlayerInteraction when the player presses 'F' on the corpse. </summary>
        public void Search(InventoryManager inventory, WAD.Weapons.PlayerWeaponHolder weaponHolder)
        {
            if (hasBeenSearched) return;
            hasBeenSearched = true;

            if (inventory != null)
            {
                foreach (var (item, quantity) in rolledLoot)
                {
                    inventory.AddItem(item, quantity);
                }
            }

            if (weaponRolled && droppedWeapon != null && weaponHolder != null)
            {
                WeaponController controller = droppedWeaponInstance;
                if (controller == null)
                {
                    GameObject prefab = droppedWeaponWorldPrefab != null
                        ? droppedWeaponWorldPrefab
                        : droppedWeapon.worldModelPrefab;
                    if (prefab != null)
                    {
                        GameObject weaponObject = Instantiate(prefab, transform.position, transform.rotation);
                        controller = weaponObject.GetComponentInChildren<WeaponController>(true);
                    }
                }

                if (controller != null)
                {
                    controller.weaponData = droppedWeapon;
                    EnsureUsableMagazine(controller);
                    weaponHolder.PickUpWeapon(controller);
                }
                else
                {
                    // IMPORTANT: hasBeenSearched remains true. The loot items were already
                    // added to the inventory above; resetting the flag would distribute the
                    // entire loot list again on the next 'F' press (infinite duplicates).
                    // Without a usable weapon-type prefab, the weapon itself is lost.
                    Debug.LogWarning($"[CorpseSearchable:{name}] Weapon '{droppedWeapon.displayName}' has no usable world prefab.", this);
                }
            }

            Debug.Log($"[CorpseSearchable] Durchsucht: {rolledLoot.Count} Item-Stacks{(weaponRolled ? " + Waffe" : "")}.");

            Destroy(gameObject);
        }

        private static void EnsureUsableMagazine(WeaponController controller)
        {
            if (controller.weaponData == null) return;

            MagazineTypeSO defaultMagazine = controller.weaponData.DefaultMagazineType;
            if (controller.loadedMagazine == null || controller.loadedMagazine.magazineType == null ||
                controller.loadedMagazine.ammoType == null)
            {
                controller.loadedMagazine = defaultMagazine != null ? new Magazine(defaultMagazine) : null;
            }

            if (controller.reserveMagazines == null) controller.reserveMagazines = new List<Magazine>();
            controller.reserveMagazines.RemoveAll(magazine => magazine == null);

            bool hasReserve = false;
            foreach (Magazine magazine in controller.reserveMagazines)
            {
                if (magazine != null && !magazine.IsEmpty && controller.weaponData.AcceptsMagazine(magazine.magazineType))
                {
                    hasReserve = true;
                    break;
                }
            }

            if (!hasReserve && defaultMagazine != null) controller.reserveMagazines.Add(new Magazine(defaultMagazine));
        }
    }
}
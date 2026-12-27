using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using WAD.Core;
using WAD.Weapons;

namespace WAD.Inventory.UI
{
    /// <summary>
    /// Reconstruction (v2). Displays InventoryManager.stacks as a list. Toggle with Tab.
    /// </summary>
    public class InventoryUIController : MonoBehaviour
    {
        [Header("References")]
        public InventoryManager inventory;
        public GameObject panelRoot;
        public Transform contentParent;
        public GameObject slotPrefab;

        [Header("Status Display")]
        public Text weightText;
        [Tooltip("Optional small status or notification text (for example, 'Magazine loaded: +25x 7.62x39').")]
        public Text statusText;

        [Header("Status Messages")]
        [Tooltip("{rounds} and {ammo} are replaced.")]
        public string ammoLoadedMessage = "Magazines loaded: +{rounds}x {ammo}";
        [Tooltip("{ammo} is replaced.")]
        public string ammoNotLoadedMessage = "No weapon chambered for '{ammo}' or all magazines are full.";
        [Tooltip("{cassette} is replaced.")]
        public string cassetteInsertedMessage = "Cassette inserted into slot 3: {cassette}";

        [Header("Controls")]
        public KeyCode toggleKey = KeyCode.Tab;

        [Tooltip("Loads inventory ammunition into weapon magazines. Resolved to the player's WeaponHolder at startup.")]
        public PlayerWeaponHolder weaponHolder;

        private readonly List<GameObject> spawnedSlots = new List<GameObject>();
        private bool isOpen;

        /// <summary>
        /// True while any inventory panel is open. This lets WeaponController
        /// block firing, aiming, and reloading while the player is clicking in
        /// the inventory; previously, clicking a slot fired a shot.
        /// </summary>
        public static bool IsOpen { get; private set; }

        private bool isDuplicate;

        /// <summary>
        /// The same script was attached to the canvas prefab and, as a legacy remnant,
        /// to the player prefab. Both controlled the same panels; the player copy also
        /// had an invalid 'Slot Prefab' reference in the shooting range (warning:
        /// "Slot Prefab is not assigned") and remained without slots. There is now
        /// exactly one active instance, preferably one attached to a canvas.
        /// </summary>
        private void Awake()
        {
            var all = FindObjectsByType<InventoryUIController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (all.Length < 2) return;

            InventoryUIController winner = null;
            foreach (var candidate in all)
            {
                if (winner == null || IsPreferredOver(candidate, winner)) winner = candidate;
            }

            // Retire all other instances, including ones that have already been running
            // (for example, if the canvas is created after the player).
            foreach (var candidate in all)
            {
                if (candidate != winner) candidate.RetireAsDuplicate();
            }
        }

        private void RetireAsDuplicate()
        {
            if (isDuplicate) return;

            isDuplicate = true;
            enabled = false; // Prevents Start/Update
            Destroy(this);
        }

        private static bool IsPreferredOver(InventoryUIController a, InventoryUIController b)
        {
            bool aInCanvas = a.GetComponentInParent<Canvas>(true) != null;
            bool bInCanvas = b.GetComponentInParent<Canvas>(true) != null;
            if (aInCanvas != bInCanvas) return aInCanvas;

            return a.GetInstanceID() < b.GetInstanceID();
        }

        private void Start()
        {
            if (isDuplicate) return;

            ResolveMissingReferences();

            if (inventory != null)
            {
                inventory.OnInventoryChanged += RebuildSlots;
            }
            else
            {
                Debug.LogWarning($"[InventoryUI:{name}] No InventoryManager found - the inventory display will remain empty.");
            }

            SetOpen(false);

            // First frame: the inventory MUST be closed. 'SetOpen(false)' returns early
            // if isOpen is already false, which would leave the panel in its prefab
            // visibility (sometimes active) and the inventory open at spawn (and the
            // first Tab press would appear to do nothing, requiring two Tab presses to
            // close it). Therefore, force both visibility and the UI gate to "closed" here.
            UiPanelVisibility.Set(panelRoot, false, this);
            if (!isOpen)
            {
                isOpen = false;
                IsOpen = AnyOtherOpen();
            }

            RebuildSlots();
        }

        /// <summary>
        /// The UI is in the canvas prefab, while the InventoryManager is on the player.
        /// This reference therefore cannot be stored in the prefab; without this
        /// fallback, 'inventory' remained null and no slot was ever created.
        /// </summary>
        private void ResolveMissingReferences()
        {
            if (inventory == null) inventory = FindFirstObjectByType<InventoryManager>();
            if (weaponHolder == null && inventory != null) weaponHolder = inventory.weaponHolder;

            if (panelRoot == null)
            {
                Debug.LogWarning($"[InventoryUI:{name}] 'Panel Root' is not assigned - Tab cannot show or hide the panel.");
            }

            if (contentParent == null)
            {
                Debug.LogWarning($"[InventoryUI:{name}] 'Content Parent' is not assigned - no slots can be created.");
            }

            if (slotPrefab == null)
            {
                Debug.LogWarning($"[InventoryUI:{name}] 'Slot Prefab' is not assigned - no slots can be created.");
            }
        }

        private void OnDestroy()
        {
            if (inventory != null) inventory.OnInventoryChanged -= RebuildSlots;

            // Do not set "IsOpen = false" globally; remove only this panel's own
            // contribution (there may be more than one panel).
            if (isOpen)
            {
                isOpen = false;
                IsOpen = AnyOtherOpen();
            }
        }

        private void Update()
        {
            if (Input.GetKeyDown(toggleKey))
            {
                SetOpen(!isOpen);
            }
        }

        private void SetOpen(bool open)
        {
            if (open == isOpen) return;
            isOpen = open;

            if (open) WAD.Player.PlayerControlGate.Push();
            else WAD.Player.PlayerControlGate.Pop();

            // If this script is attached to the panel itself, the panel must not be
            // disabled with SetActive(false); otherwise Update() would never run again
            // and Tab would no longer open it.
            UiPanelVisibility.Set(panelRoot, open, this);

            Cursor.lockState = open ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = open;

            IsOpen = open || AnyOtherOpen();

            if (open) RebuildSlots();
        }

        private bool AnyOtherOpen()
        {
            foreach (var other in FindObjectsByType<InventoryUIController>(FindObjectsSortMode.None))
            {
                if (other != this && other.isOpen) return true;
            }
            return false;
        }

        private void HandleSlotClicked(string itemId)
        {
            // Load loose ammunition from the inventory into the magazines of a compatible
            // equipped weapon (same caliber). Find the inventory stack by ammunition type
            // and transfer it through AmmoReloadService to loaded and reserve magazines.
            // Load only if there is a weapon with a compatible magazine and available ammunition.
            if (inventory != null && weaponHolder != null)
            {
                var stack = inventory.stacks.Find(s => s.Item != null && s.Item.ItemId == itemId);
                if (stack?.itemAsset is WAD.Weapons.AmmoTypeSO ammo)
                {
                    int used = WAD.Weapons.AmmoReloadService.LoadAmmoFromInventory(inventory, weaponHolder, ammo);
                    if (used > 0)
                    {
                        ShowStatus(ammoLoadedMessage
                            .Replace("{rounds}", used.ToString())
                            .Replace("{ammo}", ammo.displayName));
                        return;
                    }
                    ShowStatus(ammoNotLoadedMessage.Replace("{ammo}", ammo.displayName));
                    return;
                }
            }

            var cassetteStack = inventory != null
                ? inventory.stacks.Find(s => s.Item != null && s.Item.ItemId == itemId)
                : null;
            if (cassetteStack?.itemAsset is WAD.Radio.MusicCassetteSO cassette && weaponHolder != null)
            {
                weaponHolder.EquipCassette(cassette);
                ShowStatus(cassetteInsertedMessage.Replace("{cassette}", cassette.DisplayName));
                return;
            }

            inventory?.UseItem(itemId);
        }

        public void ShowStatus(string message)
        {
            if (statusText != null) statusText.text = message;
            else Debug.Log($"[InventoryUI] {message}");
        }

        private void RebuildSlots()
        {
            foreach (var slot in spawnedSlots) Destroy(slot);
            spawnedSlots.Clear();

            if (inventory == null || contentParent == null || slotPrefab == null) return;

            float totalWeight = 0f;

            foreach (var stack in inventory.stacks)
            {
                if (stack.Item == null) continue;

                GameObject slotObj = Instantiate(slotPrefab, contentParent);
                var slotUI = slotObj.GetComponent<InventorySlotUI>();
                slotUI?.Setup(stack.Item, stack.quantity, HandleSlotClicked);

                spawnedSlots.Add(slotObj);
                totalWeight += stack.Item.WeightKgPerUnit * stack.quantity;
            }

            if (weightText != null)
            {
                weightText.text = $"{totalWeight:F1} / {inventory.backpackCapacityKg:F0} kg";
            }
        }
    }
}
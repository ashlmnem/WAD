using System;
using System.Collections.Generic;
using UnityEngine;
using WAD.Radio;

namespace WAD.Inventory
{
    public enum ChestType { Level, Hideout }

    [Serializable]
    public class HideoutChestEntry
    {
        public string itemId;
        public int quantity;
    }

    [Serializable]
    public class HideoutChestSave
    {
        public List<HideoutChestEntry> entries = new List<HideoutChestEntry>();
    }

    [RequireComponent(typeof(Collider))]
    public class ChestController : MonoBehaviour, IInteractable
    {
        private static readonly Dictionary<string, HideoutChestSave> sharedHideoutInventories = new Dictionary<string, HideoutChestSave>();
        [Header("Chest Type")]
        public ChestType chestType = ChestType.Level;
        [Tooltip("Required only for Hideout chests. All Hideout chests with this ID share one inventory.")]
        public string sharedHideoutId = "HideoutChest";

        [Header("Inventory")]
        [Tooltip("Starting inventory is applied once per Level chest instance.")]
        public List<InventoryStack> startingInventory = new List<InventoryStack>();
        public float capacityKg = 100f;

        [Header("Interaction")]
        [Min(1f)] public float openRange = 3f;

        [Header("UI")]
        public Vector2 uiPosition = new Vector2(20f, 20f);
        public Vector2 uiSize = new Vector2(520f, 420f);

        private readonly List<InventoryStack> stacks = new List<InventoryStack>();
        private readonly Dictionary<string, IInventoryItem> resolvedItems = new Dictionary<string, IInventoryItem>();
        private bool isOpen;
        private bool controlLocked;
        private CursorLockMode previousCursorLock;
        private bool previousCursorVisible;
        private InventoryManager playerInventory;

        public IReadOnlyList<InventoryStack> Stacks => stacks;
        public float WeightKg
        {
            get
            {
                float weight = 0f;
                foreach (var stack in stacks)
                    if (stack?.Item != null) weight += stack.Item.WeightKgPerUnit * stack.quantity;
                return weight;
            }
        }

        public string InteractionPrompt => isOpen ? "F - Close chest" : "F - Open chest";

        private void Awake()
        {
            if (chestType == ChestType.Hideout)
            {
                LoadHideoutInventory();
            }
            else
            {
                CloneStartingInventory();
            }
        }

        private void CloneStartingInventory()
        {
            stacks.Clear();
            foreach (var entry in startingInventory)
            {
                if (entry?.Item == null || entry.quantity <= 0) continue;
                AddItem(entry.Item, entry.quantity);
            }
        }

        private void Update()
        {
            if (!isOpen) return;

            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.F))
                CloseChest();
        }

        private void OnGUI()
        {
            if (!isOpen) return;

            Rect area = new Rect(uiPosition.x, uiPosition.y, uiSize.x, uiSize.y);
            GUI.Box(area, chestType == ChestType.Hideout ? "HIDEOUT CHEST" : "LEVEL CHEST");

            float y = area.y + 32f;
            GUI.Label(new Rect(area.x + 12f, y, area.width - 24f, 22f),
                $"Chest: {WeightKg:F1} / {capacityKg:F1} kg");
            y += 30f;

            GUI.Label(new Rect(area.x + 12f, y, (area.width - 36f) * 0.5f, 22f), "Chest");
            GUI.Label(new Rect(area.x + 12f + (area.width - 36f) * 0.5f + 12f, y,
                (area.width - 36f) * 0.5f, 22f), "Player");
            y += 26f;

            float columnWidth = (area.width - 36f) * 0.5f;
            for (int i = 0; i < stacks.Count; i++)
            {
                var stack = stacks[i];
                if (stack?.Item == null) continue;

                Rect left = new Rect(area.x + 12f, y + i * 28f, columnWidth, 24f);
                if (GUI.Button(left, $"Take 1: {stack.Item.DisplayName} x{stack.quantity}"))
                    TransferOneToPlayer(stack.Item.ItemId);
            }

            if (playerInventory != null)
            {
                for (int i = 0; i < playerInventory.stacks.Count; i++)
                {
                    var stack = playerInventory.stacks[i];
                    if (stack?.Item == null) continue;

                    float x = area.x + 12f + columnWidth + 12f;
                    Rect right = new Rect(x, y + i * 28f, columnWidth, 24f);
                    if (GUI.Button(right, $"Store 1: {stack.Item.DisplayName} x{stack.quantity}"))
                        TransferOneToChest(stack.Item.ItemId);
                }
            }

            Rect close = new Rect(area.x + area.width - 90f, area.y + area.height - 32f, 78f, 24f);
            if (GUI.Button(close, "Close"))
                CloseChest();
        }

        public void Interact(PlayerInteraction interactor)
        {
            if (interactor == null) return;
            playerInventory = interactor.inventory;

            if (isOpen) CloseChest();
            else OpenChest();
        }

        private void OpenChest()
        {
            if (isOpen) return;

            isOpen = true;
            controlLocked = true;
            WAD.Player.PlayerControlGate.Push();

            previousCursorLock = Cursor.lockState;
            previousCursorVisible = Cursor.visible;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void CloseChest()
        {
            if (!isOpen) return;

            isOpen = false;
            if (controlLocked)
            {
                controlLocked = false;
                WAD.Player.PlayerControlGate.Pop();
            }

            Cursor.lockState = previousCursorLock;
            Cursor.visible = previousCursorVisible;
        }

        private void OnDisable()
        {
            if (controlLocked) CloseChest();
        }

        public bool AddItem(IInventoryItem item, int amount = 1)
        {
            if (item == null || amount <= 0) return false;
            if (WeightKg + item.WeightKgPerUnit * amount > capacityKg) return false;

            int maxStack = Mathf.Max(1, item.MaxStackSize);
            if (item.Stackable)
            {
                foreach (var stack in stacks)
                {
                    if (stack?.Item == null || stack.Item.ItemId != item.ItemId || stack.quantity >= maxStack) continue;
                    int space = maxStack - stack.quantity;
                    int moved = Mathf.Min(space, amount);
                    stack.quantity += moved;
                    amount -= moved;
                    if (amount <= 0)
                    {
                        InventoryChanged();
                        return true;
                    }
                }
            }

            while (amount > 0)
            {
                int quantity = item.Stackable ? Mathf.Min(amount, maxStack) : 1;
                stacks.Add(new InventoryStack { itemAsset = item as UnityEngine.Object, quantity = quantity });
                amount -= quantity;
            }

            InventoryChanged();
            return true;
        }

        public bool RemoveItem(string itemId, int amount = 1)
        {
            if (amount <= 0) return false;
            int remaining = amount;

            for (int i = stacks.Count - 1; i >= 0 && remaining > 0; i--)
            {
                var stack = stacks[i];
                if (stack?.Item == null || stack.Item.ItemId != itemId) continue;
                int moved = Mathf.Min(stack.quantity, remaining);
                stack.quantity -= moved;
                remaining -= moved;
                if (stack.quantity <= 0) stacks.RemoveAt(i);
            }

            if (remaining > 0) return false;
            InventoryChanged();
            return true;
        }

        public int GetQuantity(string itemId)
        {
            int total = 0;
            foreach (var stack in stacks)
                if (stack?.Item != null && stack.Item.ItemId == itemId) total += stack.quantity;
            return total;
        }

        public bool TryTakeTo(InventoryManager inventory, string itemId, int amount = 1)
        {
            if (inventory == null) return false;
            IInventoryItem item = null;
            foreach (var stack in stacks)
            {
                if (stack?.Item != null && stack.Item.ItemId == itemId)
                {
                    item = stack.Item;
                    break;
                }
            }

            if (item == null || GetQuantity(itemId) < amount) return false;
            if (!inventory.AddItem(item, amount)) return false;
            return RemoveItem(itemId, amount);
        }

        public bool TryStoreFrom(InventoryManager inventory, string itemId, int amount = 1)
        {
            if (inventory == null || inventory.GetQuantity(itemId) < amount) return false;
            IInventoryItem item = null;
            foreach (var stack in inventory.stacks)
            {
                if (stack?.Item != null && stack.Item.ItemId == itemId)
                {
                    item = stack.Item;
                    break;
                }
            }

            if (item == null || !AddItem(item, amount)) return false;
            return inventory.RemoveItem(itemId, amount);
        }

        private void TransferOneToPlayer(string itemId)
        {
            TryTakeTo(playerInventory, itemId, 1);
        }

        private void TransferOneToChest(string itemId)
        {
            TryStoreFrom(playerInventory, itemId, 1);
        }

        private void InventoryChanged()
        {
            if (chestType == ChestType.Hideout) SaveHideoutInventory();
        }

        private void LoadHideoutInventory()
        {
            stacks.Clear();
            string key = GetSaveKey();
            if (sharedHideoutInventories.TryGetValue(key, out var cachedSave) && cachedSave != null)
            {
                ResolveItems();
                foreach (var entry in cachedSave.entries)
                {
                    if (entry == null || entry.quantity <= 0) continue;
                    if (resolvedItems.TryGetValue(entry.itemId, out var cachedItem))
                        AddItemWithoutSave(cachedItem, entry.quantity);
                }
                return;
            }

            if (!PlayerPrefs.HasKey(key))
            {
                CloneStartingInventory();
                if (stacks.Count > 0)
                {
                    SaveHideoutInventory();
                }
                return;
            }

            string json = PlayerPrefs.GetString(key, "");
            HideoutChestSave save = null;
            try { save = JsonUtility.FromJson<HideoutChestSave>(json); }
            catch { save = null; }
            if (save == null)
            {
                sharedHideoutInventories.TryGetValue(key, out save);
            }
            if (save == null)
            {
                CloneStartingInventory();
                if (stacks.Count > 0) SaveHideoutInventory();
                return;
            }

            if (save.entries.Count == 0 && startingInventory.Count > 0)
            {
                CloneStartingInventory();
                SaveHideoutInventory();
                return;
            }

            sharedHideoutInventories[key] = save;
            ResolveItems();
            foreach (var entry in save.entries)
            {
                if (entry == null || entry.quantity <= 0) continue;
                if (resolvedItems.TryGetValue(entry.itemId, out var item))
                    AddItemWithoutSave(item, entry.quantity);
            }
        }

        private void AddItemWithoutSave(IInventoryItem item, int amount)
        {
            if (item == null || amount <= 0) return;
            int maxStack = Mathf.Max(1, item.MaxStackSize);
            while (amount > 0)
            {
                int quantity = item.Stackable ? Mathf.Min(amount, maxStack) : 1;
                stacks.Add(new InventoryStack { itemAsset = item as UnityEngine.Object, quantity = quantity });
                amount -= quantity;
            }
        }

        private void SaveHideoutInventory()
        {
            var save = new HideoutChestSave();
            foreach (var stack in stacks)
            {
                if (stack?.Item == null) continue;
                save.entries.Add(new HideoutChestEntry { itemId = stack.Item.ItemId, quantity = stack.quantity });
            }

            string key = GetSaveKey();
            sharedHideoutInventories[key] = save;
            foreach (var chest in FindObjectsByType<ChestController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (chest != this && chest.chestType == ChestType.Hideout && chest.GetSaveKey() == key)
                    chest.RefreshFromSharedSave(save);
            }

            PlayerPrefs.SetString(key, JsonUtility.ToJson(save));
            PlayerPrefs.Save();
        }

        private void ResolveItems()
        {
            resolvedItems.Clear();
            foreach (var asset in Resources.FindObjectsOfTypeAll<ScriptableObject>())
            {
                if (asset is IInventoryItem item && !string.IsNullOrEmpty(item.ItemId))
                    resolvedItems[item.ItemId] = item;
            }
        }

        private void RefreshFromSharedSave(HideoutChestSave save)
        {
            stacks.Clear();
            ResolveItems();
            if (save == null) return;
            foreach (var entry in save.entries)
            {
                if (entry == null || entry.quantity <= 0) continue;
                if (resolvedItems.TryGetValue(entry.itemId, out var item))
                    AddItemWithoutSave(item, entry.quantity);
            }
        }

        private string GetSaveKey()
        {
            string id = string.IsNullOrEmpty(sharedHideoutId) ? name : sharedHideoutId;
            return "WAD_HideoutChest_" + id;
        }
    }
}

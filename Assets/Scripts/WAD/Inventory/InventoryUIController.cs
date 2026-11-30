using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using WAD.Core;
using WAD.Weapons;

namespace WAD.Inventory.UI
{
    /// <summary>
    /// NEUBAU (v2). Zeigt InventoryManager.stacks als Liste an. Toggle per Tab.
    /// </summary>
    public class InventoryUIController : MonoBehaviour
    {
        [Header("Referenzen")]
        public InventoryManager inventory;
        public GameObject panelRoot;
        public Transform contentParent;
        public GameObject slotPrefab;

        [Header("Info-Anzeige")]
        public Text weightText;
        [Tooltip("Optional: kleine Status-/Hinweistext-Anzeige (z.B. 'Magazin geladen: +25x 7.62x39').")]
        public Text statusText;

        [Header("Steuerung")]
        public KeyCode toggleKey = KeyCode.Tab;

        [Tooltip("Zum Laden von Inventar-Munition in Waffen-Magazine. Wird beim Start auf den WeaponHolder des Spielers aufgeloest.")]
        public PlayerWeaponHolder weaponHolder;

        private readonly List<GameObject> spawnedSlots = new List<GameObject>();
        private bool isOpen;

        /// <summary>
        /// True, solange irgendein Inventar-Panel offen ist. WeaponController
        /// blockiert damit Schiessen/Zielen/Nachladen, waehrend der Spieler im
        /// Inventar klickt - vorher feuerte ein Klick auf einen Slot einen Schuss.
        /// </summary>
        public static bool IsOpen { get; private set; }

        private bool isDuplicate;

        /// <summary>
        /// Dasselbe Skript liegt im Canvas-Prefab UND (als Altlast) auf dem Spieler-Prefab. Beide
        /// bedienten dieselben Panels; die Spieler-Kopie hatte in der ShootingRange zudem einen
        /// ungueltigen 'Slot Prefab'-Verweis (Warnung "Slot Prefab ist nicht zugewiesen") und blieb
        /// ohne Slots. Es gibt jetzt genau EINE aktive Instanz: bevorzugt die, die in einem Canvas liegt.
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

            // Alle anderen Instanzen ausmustern - auch solche, die schon laenger laufen
            // (z.B. wenn das Canvas erst nach dem Spieler erzeugt wird).
            foreach (var candidate in all)
            {
                if (candidate != winner) candidate.RetireAsDuplicate();
            }
        }

        private void RetireAsDuplicate()
        {
            if (isDuplicate) return;

            isDuplicate = true;
            enabled = false; // verhindert Start/Update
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
                Debug.LogWarning($"[InventoryUI:{name}] Kein InventoryManager gefunden - die Inventar-Anzeige bleibt leer.");
            }

            SetOpen(false);

            // Erster Frame: das Inventar MUSS zu sein. 'SetOpen(false)' kehrt frueh
            // zurueck, wenn isOpen bereits false ist - dann bliebe das Panel in seiner
            // Prefab-Sichtbarkeit (manchmal aktiv) und das Inventar waere trotzdem beim
            // Spawn offen (und der erste Tab wuerde nur scheinbar nichts tun, zwei Tabs
            // erst schliessen). Daher hier die Sichtbarkeit + den UI-Gate-Zustand hart
            // auf "zu" setzen.
            UiPanelVisibility.Set(panelRoot, false, this);
            if (!isOpen)
            {
                isOpen = false;
                IsOpen = AnyOtherOpen();
            }

            RebuildSlots();
        }

        /// <summary>
        /// Die UI liegt im Canvas-Prefab, der InventoryManager aber auf dem Spieler.
        /// Diese Referenz kann deshalb nicht im Prefab gespeichert werden; ohne
        /// diesen Fallback blieb 'inventory' null und es wurde nie ein Slot erzeugt.
        /// </summary>
        private void ResolveMissingReferences()
        {
            if (inventory == null) inventory = FindFirstObjectByType<InventoryManager>();
            if (weaponHolder == null && inventory != null) weaponHolder = inventory.weaponHolder;

            if (panelRoot == null)
            {
                Debug.LogWarning($"[InventoryUI:{name}] 'Panel Root' ist nicht zugewiesen - Tab kann kein Panel ein-/ausblenden.");
            }

            if (contentParent == null)
            {
                Debug.LogWarning($"[InventoryUI:{name}] 'Content Parent' ist nicht zugewiesen - es koennen keine Slots erzeugt werden.");
            }

            if (slotPrefab == null)
            {
                Debug.LogWarning($"[InventoryUI:{name}] 'Slot Prefab' ist nicht zugewiesen - es koennen keine Slots erzeugt werden.");
            }
        }

        private void OnDestroy()
        {
            if (inventory != null) inventory.OnInventoryChanged -= RebuildSlots;

            // Nicht "IsOpen = false" pauschal, sondern nur den eigenen Beitrag
            // zuruecknehmen (es koennte mehr als ein Panel geben).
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

            // Sitzt dieses Skript selbst auf dem Panel, darf das Panel nicht per SetActive(false)
            // deaktiviert werden - sonst laeuft Update() nie wieder und Tab oeffnet nichts mehr.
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
            // Lose Munition aus dem Inventar in die Magazine einer passenden
            // ausgeruesteten Waffe laden (gleiches Kaliber). Dazu den Inventar-
            // Stack nach dem Ammo-Typ suchen und via AmmoReloadService in das
            // geladene + Reserve-Magazin verlagern. Nur Laden, wenn wir eine
            // Waffe mit passendem Magazin haben UND aufnehmbare Patronen.
            if (inventory != null && weaponHolder != null)
            {
                var stack = inventory.stacks.Find(s => s.Item != null && s.Item.ItemId == itemId);
                if (stack?.itemAsset is WAD.Weapons.AmmoTypeSO ammo)
                {
                    int used = WAD.Weapons.AmmoReloadService.LoadAmmoFromInventory(inventory, weaponHolder, ammo);
                    if (used > 0)
                    {
                        ShowStatus($"Magazin geladen: +25x {ammo.displayName}");
                        return;
                    }
                    ShowStatus($"Keine Waffe mit Kaliber '{ammo.displayName}' vorhanden oder Magazine voll.");
                    return;
                }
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
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using WAD.Core;
using WAD.Weapons;

namespace WAD.Weapons.UI
{
    /// <summary>
    /// Displays ammunition information ONLY while 'V' is held.
    ///
    /// Displays:
    ///  - loaded magazine (type, fill level, capacity)
    ///  - ALL reserve magazines individually with type name and fill level
    ///  - optionally the complete magazine catalog (all magazine types existing
    ///    in the game) in a scrollable window
    ///
    /// Requirements for the list: a 'content' Transform with LayoutGroup
    /// and an optional row prefab. Without a prefab, simple text rows
    /// are generated automatically.
    /// </summary>
    public class WeaponInspectUI : MonoBehaviour
    {
        [Header("References")]
        public PlayerWeaponHolder weaponHolder;
        public GameObject panelRoot;
        public Text weaponNameText;
        public Text ammoTypeText;
        public Text magazineFillText;
        public Text reserveMagazinesText;
        public KeyCode inspectKey = KeyCode.V;

        [Header("Reserve Magazine List (scrollbar)")]
        [Tooltip("Parent inside the ScrollView, with VerticalLayoutGroup and ContentSizeFitter")]
        public Transform reserveListContent;
        [Tooltip("Optional row prefab. Empty = text rows are generated automatically.")]
        public GameObject reserveEntryPrefab;
        [Tooltip("Rebuild the list only when the weapon changes (reduces work)")]
        public bool rebuildOnlyOnWeaponChange = true;

        [Header("Magazine Catalog (optional)")]
        [Tooltip("Catalog of all magazine types in the game. Empty = the catalog area stays empty.")]
        public MagazineCatalogSO magazineCatalog;
        [Tooltip("Parent for the catalog list (dedicated ScrollView)")]
        public Transform catalogListContent;
        [Tooltip("Show only magazine types that fit the current weapon")]
        public bool filterCatalogToWeapon = true;

        [Header("Text Templates")]
        public string noMagazineLabel = "No magazine loaded";
        public string noReserveLabel = "No reserve magazines";
        public string capacityUnknown = "-";

        private readonly List<GameObject> spawnedRows = new List<GameObject>();
        private readonly List<GameObject> spawnedCatalogRows = new List<GameObject>();
        private WeaponController lastBuiltFor;

        private bool isDuplicate;
        private bool? lastVisible;

        /// <summary>
        /// As with the inventory: the script exists in both the canvas prefab and player prefab.
        /// Two instances control the same panel; the one on the canvas wins.
        /// </summary>
        private void Awake()
        {
            var all = FindObjectsByType<WeaponInspectUI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (all.Length < 2) return;

            WeaponInspectUI winner = null;
            foreach (var candidate in all)
            {
                if (winner == null || IsPreferredOver(candidate, winner)) winner = candidate;
            }

            foreach (var candidate in all)
            {
                if (candidate != winner) candidate.RetireAsDuplicate();
            }
        }

        private void RetireAsDuplicate()
        {
            if (isDuplicate) return;

            isDuplicate = true;
            enabled = false;
            Destroy(this);
        }

        private static bool IsPreferredOver(WeaponInspectUI a, WeaponInspectUI b)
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
            SetPanelVisible(false);
        }

        private void OnDestroy()
        {
            ClearRows(spawnedRows);
            ClearRows(spawnedCatalogRows);
        }

        /// <summary>
        /// This script is on the player prefab, but the display text elements are
        /// in the canvas prefab. Unity cannot store such a cross-prefab reference,
        /// so all fields remained empty and 'V' showed nothing. This searches the canvas at runtime.
        /// </summary>
        private void ResolveMissingReferences()
        {
            if (weaponHolder == null) weaponHolder = FindFirstObjectByType<PlayerWeaponHolder>();

            if (weaponNameText == null) weaponNameText = FindTextByName("Text_WeaponName");
            if (ammoTypeText == null) ammoTypeText = FindTextByName("Text_AmmoType");
            if (magazineFillText == null) magazineFillText = FindTextByName("Text_MagFill");
            if (reserveMagazinesText == null) reserveMagazinesText = FindTextByName("Text_ReserveMags");

            // Determine the panel automatically: common parent of all discovered text elements.
            // Previously, the search climbed to the hierarchy root if no object was named "InspectPanel...",
            // then it disabled the ENTIRE canvas: HUD, reticle, magazine display, inventory.
            if (panelRoot == null)
            {
                Transform common = FindCommonParent(weaponNameText, ammoTypeText, magazineFillText, reserveMagazinesText);

                if (common != null && !UiPanelVisibility.IsRootCanvas(common.gameObject))
                {
                    panelRoot = common.gameObject;
                }
            }

            if (weaponNameText == null)
            {
                Debug.LogWarning($"[WeaponInspectUI:{name}] No HUD text elements found - 'V' shows nothing. " +
                             "Expected Text elements named Text_WeaponName/Text_AmmoType/Text_MagFill/Text_ReserveMags.");
            }
        }

        private void Update()
        {
            bool holdingInspect = Input.GetKey(inspectKey);

            if (holdingInspect)
            {
                SetPanelVisible(true);
                RefreshDisplay();
            }
            else
            {
                SetPanelVisible(false);
            }
        }

        private void SetPanelVisible(bool visible)
        {
            if (lastVisible.HasValue && lastVisible.Value == visible) return;
            lastVisible = visible;

            // If this script is on the panel itself, hide it with CanvasGroup instead of SetActive.
            UiPanelVisibility.Set(panelRoot, visible, this);
        }

        /// <summary> Nearest common parent of all supplied non-null elements. </summary>
        private static Transform FindCommonParent(params Text[] texts)
        {
            Transform common = null;

            foreach (var text in texts)
            {
                if (text == null) continue;

                if (common == null)
                {
                    common = text.transform;
                    continue;
                }

                while (common != null && !text.transform.IsChildOf(common)) common = common.parent;
                if (common == null) return null;
            }

            // Only one text element was found: its parent (not the element itself) is the panel.
            if (common != null && common.GetComponent<Text>() != null) common = common.parent;

            return common;
        }

        private void RefreshDisplay()
        {
            WeaponController active = weaponHolder != null ? weaponHolder.GetActiveWeapon() : null;

            if (active == null || active.weaponData == null)
            {
                if (weaponNameText != null) weaponNameText.text = "";
                if (ammoTypeText != null) ammoTypeText.text = noMagazineLabel;
                if (magazineFillText != null) magazineFillText.text = capacityUnknown;
                if (reserveMagazinesText != null) reserveMagazinesText.text = noReserveLabel;
                ClearRows(spawnedRows);
                lastBuiltFor = null;
                return;
            }

            if (weaponNameText != null) weaponNameText.text = active.weaponData.displayName;

            // --- Loaded Magazine ---
            if (active.loadedMagazine != null && active.loadedMagazine.magazineType != null)
            {
                var mt = active.loadedMagazine.magazineType;
                if (ammoTypeText != null) ammoTypeText.text = mt.displayName;
                if (magazineFillText != null)
                    magazineFillText.text = $"{active.loadedMagazine.currentRounds} / {mt.baseCapacity}";
            }
            else if (active.loadedMagazine != null)
            {
                if (ammoTypeText != null)                 ammoTypeText.text = "(Magazine type missing!)";
                if (magazineFillText != null)
                    magazineFillText.text = $"{active.loadedMagazine.currentRounds} / {capacityUnknown}";
            }
            else
            {
                if (ammoTypeText != null) ammoTypeText.text = noMagazineLabel;
                if (magazineFillText != null) magazineFillText.text = capacityUnknown;
            }

            // --- Reserve as simple text ---
            if (reserveMagazinesText != null)
            {
                if (active.reserveMagazines.Count == 0)
                {
                    reserveMagazinesText.text = noReserveLabel;
                }
                else
                {
                    string list = "";
                    foreach (var mag in active.reserveMagazines)
                    {
                        if (mag == null) continue;
                        string magName = mag.magazineType != null ? mag.magazineType.displayName : "(Typ fehlt)";
                        int cap = mag.magazineType != null ? mag.magazineType.baseCapacity : 0;
                        list += $"{magName}: {mag.currentRounds}/{cap}\n";
                    }
                    reserveMagazinesText.text = list.TrimEnd();
                }
            }

            // --- Scrollable List ---
            if (reserveListContent != null)
            {
                if (!rebuildOnlyOnWeaponChange || lastBuiltFor != active)
                {
                    BuildReserveList(active);
                    BuildCatalogList(active);
                    lastBuiltFor = active;
                }
            }
        }

        private void BuildReserveList(WeaponController active)
        {
            ClearRows(spawnedRows);

            if (active == null) return;

            foreach (var mag in active.reserveMagazines)
            {
                if (mag == null) continue;

                string magName = mag.magazineType != null ? mag.magazineType.displayName : "(Typ fehlt)";
                int cap = mag.magazineType != null ? mag.magazineType.baseCapacity : 0;
                string weight = mag.magazineType != null ? $"{mag.GetWeightKg():F2} kg" : "";
                Color color = mag.currentRounds <= 0 ? new Color(0.75f, 0.35f, 0.35f) : Color.white;

                SpawnRow(reserveListContent, spawnedRows, $"{magName}  {mag.currentRounds}/{cap}  {weight}", color);
            }
        }

        private void BuildCatalogList(WeaponController active)
        {
            ClearRows(spawnedCatalogRows);

            if (catalogListContent == null || magazineCatalog == null || active == null) return;

            List<MagazineTypeSO> entries = filterCatalogToWeapon
                ? magazineCatalog.GetMagazinesForWeapon(active.weaponData)
                : magazineCatalog.allMagazineTypes;

            foreach (var mt in entries)
            {
                if (mt == null) continue;

                // Mark whether this type is currently in the inventory
                bool inReserve = false;
                foreach (var held in active.reserveMagazines)
                {
                    if (held != null && held.magazineType == mt) { inReserve = true; break; }
                }

                string label = $"{mt.displayName}  ({mt.baseCapacity})  [{mt.magazineClass}]";
                Color color = inReserve ? Color.white : new Color(0.6f, 0.6f, 0.6f);

                SpawnRow(catalogListContent, spawnedCatalogRows, label, color);
            }
        }

        private void SpawnRow(Transform parent, List<GameObject> registry, string text, Color color)
        {
            if (parent == null) return;

            GameObject row;
            if (reserveEntryPrefab != null)
            {
                row = Instantiate(reserveEntryPrefab, parent);
                var label = row.GetComponentInChildren<Text>();
                if (label != null) { label.text = text; label.color = color; }
            }
            else
            {
                // Without a prefab: generate a simple text row automatically
                row = new GameObject("Row", typeof(RectTransform), typeof(Text));
                row.transform.SetParent(parent, false);

                var t = row.GetComponent<Text>();
                t.text = text;
                t.color = color;
                t.fontSize = 16;
                t.alignment = TextAnchor.MiddleLeft;

                var rect = row.GetComponent<RectTransform>();
                rect.sizeDelta = new Vector2(0f, 22f);
            }

            registry.Add(row);
        }

        private static void ClearRows(List<GameObject> registry)
        {
            foreach (var row in registry)
            {
                if (row != null) Destroy(row);
            }
            registry.Clear();
        }

        /// <summary> Searches for a text element whose GameObject has this name (including inactive objects). </summary>
        private static Text FindTextByName(string exactName)
        {
            foreach (var text in FindObjectsByType<Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (text != null && string.Equals(text.name, exactName, System.StringComparison.OrdinalIgnoreCase))
                {
                    return text;
                }
            }
            return null;
        }
    }
}

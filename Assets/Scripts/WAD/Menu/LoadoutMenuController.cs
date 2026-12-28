using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WAD.Weapons;
using WAD.Weapons.Attachments;

namespace WAD.Menu
{
    [System.Serializable]
    public class AttachmentSlotUIBinding
    {
        [Tooltip("Must exactly match the 'Rail Id' on the weapon prefab, for example 'UpperReceiverRail'")]
        public string railId;
        public AttachmentSO[] options;
        public Text label;
    }

    /// <summary>
    /// Controls the loadout screen in the main menu: cycle through weapons and
    /// attachments per rail; the 3D preview updates live.
    /// </summary>
    public class LoadoutMenuController : MonoBehaviour
    {
        [Header("Available Weapons")]
        public WeaponSO[] availableWeapons;
        private int currentWeaponIndex;

        [Header("3D Preview")]
        public Transform previewPedestal;
        public LayerMask previewLayer;
        private GameObject currentPreviewInstance;
        private WeaponAttachmentManager previewAttachmentManager;

        [Header("UI")]
        public TMP_Text weaponNameText;
        public TMP_Text weaponStatsText;

        [Header("Attachment Rail UI (one entry per rail)")]
        public List<AttachmentSlotUIBinding> attachmentSlotBindings = new();

        private void Start()
        {
            if (availableWeapons == null || availableWeapons.Length == 0)
            {
                Debug.LogWarning("[LoadoutMenu] 'Available Weapons' is empty - the loadout menu cannot display anything.");
                return;
            }

            ShowWeapon(0);
        }

        // Both buttons call these methods directly. Without the length check,
        // '% availableWeapons.Length' throws a DivideByZeroException (or
        // NullReferenceException when null) before ShowWeapon reaches its own guard.
        public void NextWeapon()
        {
            if (availableWeapons == null || availableWeapons.Length == 0) return;
            ShowWeapon((currentWeaponIndex + 1) % availableWeapons.Length);
        }

        public void PreviousWeapon()
        {
            if (availableWeapons == null || availableWeapons.Length == 0) return;
            ShowWeapon((currentWeaponIndex - 1 + availableWeapons.Length) % availableWeapons.Length);
        }

        private void ShowWeapon(int index)
        {
            if (availableWeapons == null || availableWeapons.Length == 0) return;
            currentWeaponIndex = index;
            WeaponSO weapon = availableWeapons[currentWeaponIndex];
            if (weapon == null)
            {
                Debug.LogWarning($"[LoadoutMenu] Empty entry in 'Available Weapons' at index {currentWeaponIndex}.");
                return;
            }

            if (currentPreviewInstance != null) Destroy(currentPreviewInstance);

            GameObject prefabToShow = weapon.worldModelPrefab != null ? weapon.worldModelPrefab : weapon.viewmodelPrefab;
            if (prefabToShow != null && previewPedestal != null)
            {
                currentPreviewInstance = Instantiate(prefabToShow, previewPedestal.position, previewPedestal.rotation, previewPedestal);
                previewAttachmentManager = currentPreviewInstance.GetComponent<WeaponAttachmentManager>();
                if (previewAttachmentManager == null)
                {
                    Debug.LogWarning($"[LoadoutMenu] {weapon.displayName}: Prefab has no WeaponAttachmentManager with configured rail mounts.");
                }

                SetLayerRecursively(currentPreviewInstance, LayerMaskToLayerIndex(previewLayer));
            }
            else if (prefabToShow == null)
            {
                Debug.LogWarning($"[LoadoutMenu] {weapon.displayName}: neither World Model Prefab nor Viewmodel Prefab is assigned - 3D preview unavailable.");
            }

            if (weaponNameText != null) weaponNameText.text = weapon.displayName;
            if (weaponStatsText != null)
            {
                int magCapacity = weapon.DefaultMagazineType != null ? weapon.DefaultMagazineType.baseCapacity : 0;
                weaponStatsText.text = $"RPM: {weapon.roundsPerMinute} Magazine: {magCapacity} Weight: {weapon.weightKg:F1}kg";
            }

            if (WeaponLoadoutManager.Instance != null && previewAttachmentManager != null)
            {
                foreach (var binding in attachmentSlotBindings)
                {
                    var saved = WeaponLoadoutManager.Instance.GetAttachment(binding.railId);
                    if (saved != null && saved.IsCompatibleWith(weapon))
                    {
                        previewAttachmentManager.EquipAttachment(binding.railId, saved);
                    }
                    RefreshSlotLabel(binding);
                }
            }
        }

        public void CycleAttachment(string railId, int direction)
        {
            var binding = attachmentSlotBindings.Find(b => b.railId == railId);
            if (binding == null)
            {
                Debug.LogWarning($"[LoadoutMenu] No Attachment Slot Binding found for rail '{railId}' - add an entry in the Inspector.");
                return;
            }
            if (binding.options == null || binding.options.Length == 0)
            {
                Debug.LogWarning($"[LoadoutMenu] Binding for rail '{railId}' has no 'Options' assigned.");
                return;
            }
            if (WeaponLoadoutManager.Instance == null)
            {
                Debug.LogWarning("[LoadoutMenu] WeaponLoadoutManager.Instance is null - is the manager object present as a root object in the scene?");
                return;
            }

            if (availableWeapons == null || currentWeaponIndex < 0 || currentWeaponIndex >= availableWeapons.Length)
            {
                Debug.LogWarning("[LoadoutMenu] 'Available Weapons' is empty or the selection is invalid - attachment changes are unavailable.");
                return;
            }

            WeaponSO currentWeapon = availableWeapons[currentWeaponIndex];
            List<AttachmentSO> compatible = new() { null };
            foreach (var option in binding.options)
            {
                if (option.IsCompatibleWith(currentWeapon)) compatible.Add(option);
            }

            AttachmentSO current = WeaponLoadoutManager.Instance.GetAttachment(railId);
            int currentIndex = compatible.IndexOf(current);
            int nextIndex = (currentIndex + direction + compatible.Count) % compatible.Count;
            AttachmentSO next = compatible[nextIndex];

            WeaponLoadoutManager.Instance.SetAttachment(railId, next);

            if (previewAttachmentManager != null)
            {
                previewAttachmentManager.EquipAttachment(railId, next);
            }

            RefreshSlotLabel(binding);
        }

        private static int LayerMaskToLayerIndex(LayerMask mask)
        {
            int value = mask.value;
            if (value == 0) return -1;
            for (int i = 0; i < 32; i++)
            {
                if ((value & (1 << i)) != 0) return i;
            }
            return -1;
        }

        private static void SetLayerRecursively(GameObject obj, int layer)
        {
            if (layer < 0) return;
            obj.layer = layer;
            foreach (Transform child in obj.transform)
            {
                SetLayerRecursively(child.gameObject, layer);
            }
        }

        private void RefreshSlotLabel(AttachmentSlotUIBinding binding)
        {
            if (binding.label == null) return;
            var current = WeaponLoadoutManager.Instance != null ? WeaponLoadoutManager.Instance.GetAttachment(binding.railId) : null;
            binding.label.text = current != null ? current.displayName : "-- leer --";
        }

        public void CycleUpperReceiverRail(int direction) => CycleAttachment("UpperReceiverRail", direction);
        public void CycleMuzzlePoint(int direction) => CycleAttachment("MuzzlePoint", direction);
        public void CycleStockPoint(int direction) => CycleAttachment("StockPoint", direction);
        public void CycleMagPoint(int direction) => CycleAttachment("MagPoint", direction);
        public void CycleHandguardLowerRail(int direction) => CycleAttachment("HandguardLowerRail", direction);
        public void CycleHandguardUpperRail(int direction) => CycleAttachment("HandguardUpperRail", direction);

        public void ConfirmSelection()
        {
            if (WeaponLoadoutManager.Instance == null) return;
            if (availableWeapons == null || currentWeaponIndex < 0 || currentWeaponIndex >= availableWeapons.Length)
            {
                Debug.LogWarning("[LoadoutMenu] 'Available Weapons' is empty - no selection is possible.");
                return;
            }

            WeaponSO selected = availableWeapons[currentWeaponIndex];
            WeaponLoadoutManager.Instance.selectedWeapon = selected;
            Debug.Log($"[LoadoutMenu] Selected: {selected.displayName}");
        }
    }
}


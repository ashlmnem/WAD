using UnityEngine;
using WAD.Weapons;
using WAD.Weapons.Attachments;
using WAD.Player;

namespace WAD.Menu
{
    /// <summary>
    /// Place this in the level scene (e.g. beside LevelMusicStarter). At startup,
    /// it reads the selection from WeaponLoadoutManager and equips the player
    /// accordingly. If no loadout was selected (e.g. testing the level scene
    /// directly without going through the main menu), nothing happens.
    /// </summary>
    public class LoadoutApplier : MonoBehaviour
    {
        public PlayerWeaponHolder weaponHolder;
        public FirstPersonCameraLook cameraLook;
        [Tooltip("Empty base prefab with a WeaponController to which weaponData is applied")]
        public GameObject weaponControllerBasePrefab;

        private void Start()
        {
            if (weaponHolder == null)
            {
                Debug.LogWarning("[LoadoutApplier] 'Weapon Holder' is not assigned - the loadout cannot be applied.");
                return;
            }

            if (WeaponLoadoutManager.Instance == null || WeaponLoadoutManager.Instance.selectedWeapon == null)
            {
                Debug.Log("[LoadoutApplier] No loadout selected - the player starts without a preconfigured weapon.");
                return;
            }

            SpawnAndEquip(WeaponLoadoutManager.Instance.selectedWeapon);
        }

        private void SpawnAndEquip(WeaponSO weaponData)
        {
            // Fallback: weaponData.viewmodelPrefab is the normal case. Only if
            // neither that nor the base prefab is set is there nothing to build;
            // Instantiate(null) would throw an ArgumentException.
            GameObject sourcePrefab = weaponData.viewmodelPrefab != null
                ? weaponData.viewmodelPrefab
                : weaponControllerBasePrefab;

            if (sourcePrefab == null)
            {
                Debug.LogWarning($"[LoadoutApplier] Neither the 'Viewmodel Prefab' for '{weaponData.name}' nor " +
                                 "a 'Weapon Controller Base Prefab' is assigned - the weapon cannot be created.");
                return;
            }

            GameObject instance = Instantiate(sourcePrefab);

            var controller = instance.GetComponent<WeaponController>();
            if (controller == null) controller = instance.AddComponent<WeaponController>();
            controller.weaponData = weaponData;

            var attachManager = instance.GetComponent<WeaponAttachmentManager>();
            if (attachManager != null)
            {
                controller.attachments = attachManager;
                WeaponLoadoutManager.Instance.ApplyTo(attachManager);
            }

            // WeaponRecoil needs a camera reference. When placed manually
            // in the scene, you previously set it by hand in the Inspector;
            // that is missing at runtime, so assign it explicitly here:
            var recoil = instance.GetComponent<WeaponRecoil>();
            if (recoil != null && cameraLook != null)
            {
                recoil.cameraLook = cameraLook;
            }

            // For the same reason: the reload camera animation in WeaponController.
            if (controller.cameraLook == null)
            {
                controller.cameraLook = cameraLook;
            }

            weaponHolder.PickUpWeapon(controller);
        }
    }
}
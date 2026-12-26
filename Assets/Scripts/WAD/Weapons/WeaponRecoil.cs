using UnityEngine;
using WAD.Player;

namespace WAD.Weapons
{
    /// <summary>
    /// Connects WeaponController.OnFired to FirstPersonCameraLook.ApplyRecoilKick.
    /// It is placed on the same object as WeaponController (the weapon viewmodel).
    /// </summary>
    [RequireComponent(typeof(WeaponController))]
    public class WeaponRecoil : MonoBehaviour
    {
        public FirstPersonCameraLook cameraLook;

        private WeaponController weaponController;

        private void Awake()
        {
            weaponController = GetComponent<WeaponController>();
        }

        private void OnEnable()
        {
            weaponController.OnFired += HandleFired;
        }

        private void OnDisable()
        {
            weaponController.OnFired -= HandleFired;
        }

        private void HandleFired()
        {
            if (cameraLook == null || weaponController.weaponData == null) return;

            float verticalKick = weaponController.weaponData.recoilPerShot;
            float horizontalKick = Random.Range(
                -weaponController.weaponData.horizontalRecoilPerShot,
                weaponController.weaponData.horizontalRecoilPerShot);

            // While aiming (ADS), recoil is noticeably easier to control
            float adsMultiplier = weaponController.IsAiming ? 0.6f : 1f;

            cameraLook.ApplyRecoilKick(verticalKick * adsMultiplier, horizontalKick * adsMultiplier);
        }
    }
}
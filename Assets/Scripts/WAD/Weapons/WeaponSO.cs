using UnityEngine;
using System.Collections.Generic;

namespace WAD.Weapons
{
    public enum FireMode
    {
        Semi,
        FullAuto,
        BoltAction
    }

    /// <summary>
    /// Weapon data object. Create it in the Editor via: Assets > Create > WAD > Weapon
    /// </summary>
    [CreateAssetMenu(fileName = "Weapon_", menuName = "WAD/Weapon")]
    public class WeaponSO : ScriptableObject
    {
        [Header("Identifikation")]
        public string weaponId;
        public string displayName;
        public GameObject viewmodelPrefab;
        public GameObject worldModelPrefab;

        [Header("Firing Behavior")]
        public FireMode fireMode = FireMode.Semi;
        public float roundsPerMinute = 600f;
        public float boltActionCycleTime = 1.2f;

        [Header("Compatible Magazines")]
        [Tooltip("Liste aller Magazin-Typen, die diese Waffe laden kann - der erste Eintrag ist der Standard beim Erstausruesten. Mehrere Waffen koennen denselben MagazineTypeSO in ihrer Liste haben (z.B. Staccato-9 + M27 teilen sich das gleiche Magazin).")]
        public List<MagazineTypeSO> compatibleMagazineTypes = new List<MagazineTypeSO>();
        public MagazineTypeSO DefaultMagazineType => compatibleMagazineTypes.Count > 0 ? compatibleMagazineTypes[0] : null;

        /// <summary>
        /// Does this weapon accept the magazine?
        /// It checks the explicit list first (special cases such as shared magazines),
        /// then caliber, so new magazine types (drum, short, long) work
        /// automatically without adding them here.
        /// </summary>
        public bool AcceptsMagazine(MagazineTypeSO type)
        {
            if (type == null) return false;
            if (compatibleMagazineTypes.Contains(type)) return true;

            // Caliber match: the same AmmoTypeSO is compatible
            foreach (var compatible in compatibleMagazineTypes)
            {
                if (compatible != null && compatible.ammoType != null && compatible.ammoType == type.ammoType)
                {
                    return true;
                }
            }
            return false;
        }

        [Header("Reloading")]
        public float reloadTimeSeconds = 2.2f;
        public bool requiresChamberAfterReload = false;

        [Header("Accuracy & Recoil")]
        public float baseSpreadDegrees = 0.08f;
        public float adsSpreadDegrees = 0.3f;
        public float recoilPerShot = 1.8f;
        public float horizontalRecoilPerShot = 0.4f;
        public float recoilRecoverySpeed = 4f;

        [Header("Range")]
        public float maxRange = 300f;
        public AnimationCurve damageFalloff = AnimationCurve.Linear(0f, 1f, 300f, 0.4f);

        [Header("Weight")]
        public float weightKg = 3.2f;

        [Header("ADS")]
        public float adsFOV = 45f;
        public float adsTransitionSpeed = 8f;

        [Header("Animation")]
        public WeaponAnimationProfile animationProfile;

        [Header("Hand-Pose (Punkt 1)")]
        [Tooltip("Basis-Hand-Pose dieser Waffe: pro-Bone Position/Rotation je Waffe. Wird von einem montierten Anbauteil-Pose ueberschrieben, falls vorhanden.")]
        public WeaponHandPose weaponBasePose;

        [Header("VFX & Sound")]
        public GameObject muzzleFlashPrefab;
        public AudioClip fireSound;
        public AudioClip dryFireSound;
        public AudioClip reloadSound;

        public float SecondsBetweenShots => 60f / Mathf.Max(1f, roundsPerMinute);
    }
}


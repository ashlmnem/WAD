using UnityEngine;
using WAD.Weapons;

namespace WAD.Weapons.Attachments
{
    /// <summary>
    /// A weapon attachment. Create it in the Editor via:
    /// Assets > Create > WAD > Attachment
    /// </summary>
    [CreateAssetMenu(fileName = "Attachment_", menuName = "WAD/Attachment")]
    public class AttachmentSO : ScriptableObject
    {
        [Header("Identification")]
        public string attachmentId;
        public string displayName;
        public Sprite icon;
        public AttachmentCategory category;

        [Header("Visuals")]
        public GameObject visualPrefab;

        [Header("Hand Pose (Point 1)")]
        [Tooltip("Is this hand pose activated when this attachment is mounted? Overrides the base weapon pose (for example, left hand on the foregrip). Empty = no override.")]
        public WeaponHandPose attachmentPoseOverride;

        [Header("Stat Modifiers (multiplicative, 1 = no change)")]
        public float recoilMultiplier = 1f;
        public float spreadMultiplier = 1f;
        public float adsSpeedMultiplier = 1f;
        public float adsFOVOverride = 0f;

        [Header("Magazine-specific (only when Category = Magazine, Point 8)")]
        [Tooltip("Mounting this attachment switches the currently loaded magazine type (for example, drum instead of standard) - leave empty for non-magazine attachments")]
        public MagazineTypeSO magazineTypeOverride;

        [Header("Laser (only when Category = Laser)")]
        public Color laserColor = Color.red;
        [Min(0.1f)] public float laserRange = 50f;
        [Min(0.001f)] public float laserWidth = 0.01f;
        public KeyCode laserToggleKey = KeyCode.L;
        public bool laserOnByDefault;
        [Tooltip("Optional child name on the attachment prefab from which the beam originates. Empty = prefab root.")]
        public string laserOriginName;
        public Vector3 laserOriginOffset;
        public Vector3 laserLocalDirection = Vector3.forward;
        [Tooltip("Hip-fire ray is offset by this amount below the visible laser point. 0 = identical impact point.")]
        [Min(0f)] public float laserHipfireImpactOffset = 0.02f;

        [Header("Weight")]
        public float weightKg = 0.2f;

        [Header("Compatibility")]
        [Tooltip("Empty = compatible with all weapons. Otherwise, only with the weapons listed here.")]
        public WeaponSO[] compatibleWeapons;

        public bool IsCompatibleWith(WeaponSO weapon)
        {
            if (compatibleWeapons == null || compatibleWeapons.Length == 0) return true;
            foreach (var w in compatibleWeapons)
            {
                if (w == weapon) return true;
            }
            return false;
        }
    }
}
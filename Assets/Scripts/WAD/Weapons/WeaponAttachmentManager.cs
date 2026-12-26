using System.Collections.Generic;
using UnityEngine;

namespace WAD.Weapons.Attachments
{
    /// <summary>
    /// Attached to the same object as WeaponController. Manages mounted
    /// attachments PER RAIL and provides aggregated stat multipliers.
    /// </summary>
    public class WeaponAttachmentManager : MonoBehaviour
    {
        [Header("Rail Mounts (physical attachment points)")]
        public List<RailMount> railMounts = new List<RailMount>();

        private readonly Dictionary<string, AttachmentSO> equippedByRail = new Dictionary<string, AttachmentSO>();
        private readonly Dictionary<string, GameObject> spawnedVisuals = new Dictionary<string, GameObject>();
        private bool loggedMissingAimPoint;

        public event System.Action OnAttachmentsChanged;

        public RailMount GetRail(string railId) => railMounts.Find(r => r.railId == railId);
        public AttachmentSO GetEquipped(string railId) => equippedByRail.TryGetValue(railId, out var a) ? a : null;

        public bool EquipAttachment(string railId, AttachmentSO attachment)
        {
            var rail = GetRail(railId);
            if (rail == null)
            {
                Debug.LogWarning($"[WeaponAttachmentManager:{gameObject.name}] Rail '{railId}' does not exist.");
                return false;
            }

            if (attachment != null && !rail.Accepts(attachment.category))
            {
                Debug.LogWarning($"[WeaponAttachmentManager:{gameObject.name}] Rail '{railId}' does not accept category '{attachment.category}'.");
                return false;
            }

            // Check weapon compatibility (if restricted in the attachment)
            if (attachment != null)
            {
                var weapon = GetComponent<WeaponController>();
                if (weapon != null && weapon.weaponData != null && !attachment.IsCompatibleWith(weapon.weaponData))
                {
                    Debug.LogWarning($"[WeaponAttachmentManager:{gameObject.name}] '{attachment.displayName}' is not compatible with '{weapon.weaponData.displayName}'.");
                    return false;
                }
            }

            RemoveAttachmentInternal(railId);

            if (attachment == null)
            {
                OnAttachmentsChanged?.Invoke();
                return true;
            }

            equippedByRail[railId] = attachment;

            if (attachment.visualPrefab != null)
            {
                Vector3 pos = rail.mountTransform != null ? rail.mountTransform.position : transform.position;
                Quaternion rot = rail.mountTransform != null ? rail.mountTransform.rotation : transform.rotation;
                Transform parent = rail.mountTransform != null ? rail.mountTransform : transform;

                if (rail.mountTransform == null)
                {
                    Debug.LogWarning($"[WeaponAttachmentManager:{gameObject.name}] Rail '{railId}' has no Mount Transform - " +
                                     $"'{attachment.displayName}' is attached at the weapon root and will likely sit incorrectly. " +
                                     "Please assign a mounting point in the weapon prefab.");
                }

                GameObject visual = Instantiate(attachment.visualPrefab, pos, rot, parent);
                spawnedVisuals[railId] = visual;

                if (attachment.category == AttachmentCategory.Laser)
                {
                    // GetComponentInChildren: in some optic/laser prefabs the controller
                    // sits deeper than the visual root. A root check would miss it
                    // and duplicate it.
                    var laser = visual.GetComponentInChildren<LaserAttachmentController>(true);
                    if (laser == null) laser = visual.AddComponent<LaserAttachmentController>();
                    laser.Configure(attachment, GetComponent<WeaponController>(), visual.transform);
                }
            }
            else
            {
                Debug.LogWarning($"[WeaponAttachmentManager:{gameObject.name}] '{attachment.displayName}' has no visual prefab.");
            }

            OnAttachmentsChanged?.Invoke();
            return true;
        }

        public void RemoveAttachment(string railId)
        {
            RemoveAttachmentInternal(railId);
            OnAttachmentsChanged?.Invoke();
        }

        /// <summary>
        /// Removes an attachment WITHOUT raising the Changed event.
        /// Used internally so a swap raises the event only ONCE. Previously,
        /// WeaponController.ApplyMagazineTypeOverride ran twice and could lose rounds.
        /// </summary>
        private void RemoveAttachmentInternal(string railId)
        {
            if (spawnedVisuals.TryGetValue(railId, out var visual) && visual != null)
            {
                Destroy(visual);
            }
            spawnedVisuals.Remove(railId);
            equippedByRail.Remove(railId);
        }

        public float GetRecoilMultiplier() => Aggregate(a => a.recoilMultiplier);
        public float GetSpreadMultiplier() => Aggregate(a => a.spreadMultiplier);
        public float GetADSSpeedMultiplier() => Aggregate(a => a.adsSpeedMultiplier);

        public float GetADSFOVOverride()
        {
            foreach (var a in equippedByRail.Values)
            {
                if (a.category == AttachmentCategory.Optic && a.adsFOVOverride > 0f) return a.adsFOVOverride;
            }
            return 0f;
        }

        public MagazineTypeSO GetMagazineTypeOverride()
        {
            foreach (var a in equippedByRail.Values)
            {
                if (a.category == AttachmentCategory.Magazine && a.magazineTypeOverride != null) return a.magazineTypeOverride;
            }
            return null;
        }

        public LaserAttachmentController GetActiveLaser()
        {
            foreach (GameObject visual in spawnedVisuals.Values)
            {
                if (visual == null || !visual.activeInHierarchy) continue;
                var laser = visual.GetComponentInChildren<LaserAttachmentController>(true);
                if (laser != null) return laser;
            }
            return null;
        }

        /// <summary>
        /// Returns the active hand pose (item 1): the pose of the first mounted
        /// attachment with 'attachmentPoseOverride'. If none defines a pose,
        /// it returns null and the caller falls back to the weapon base pose.
        /// </summary>
        public WeaponHandPose GetHandPoseOverride()
        {
            foreach (var kvp in equippedByRail)
            {
                var a = kvp.Value;
                if (a != null && a.attachmentPoseOverride != null) return a.attachmentPoseOverride;
            }
            return null;
        }

        /// <summary>
        /// Finds the "ADS_AimPoint" of the currently mounted optic - even if it
        /// is DEEPER in the optic hierarchy.
        ///
        /// IMPORTANT: Optic prefabs are themselves prefab instances (for example, T-1 with
        /// a riser). Their root transform is "stripped" during instantiation,
        /// leaving the actual optic model one level below the visual root and placing
        /// "ADS_AimPoint" on the second level.
        /// Transform.Find() searches only DIRECT children, so it returned NULL.
        /// The weapon fell back to the open sight and aiming went through the
        /// rear/front sights instead of the optic.
        /// </summary>
        public Transform GetOpticAimPoint()
        {
            string opticRailId = FindOpticRailId();
            if (opticRailId == null) return null; // no optic mounted - no error, simply no aim point

            if (!spawnedVisuals.TryGetValue(opticRailId, out var visual) || visual == null) return null;

            Transform aimPoint = FindDescendant(visual.transform, "ADS_AimPoint");

            if (aimPoint == null)
            {
                // Log only ONCE - this method runs every frame while aiming
                // (previously: console spam each frame).
                if (!loggedMissingAimPoint)
                {
                    loggedMissingAimPoint = true;
                    GameObject prefab = equippedByRail.TryGetValue(opticRailId, out var so) ? (so != null ? so.visualPrefab : null) : null;
                    Debug.LogWarning($"[WeaponAttachmentManager:{gameObject.name}] Optic '{(prefab != null ? prefab.name : opticRailId)}' has no child point 'ADS_AimPoint' - " +
                                     "ADS continues to aim using the open sight. Please create a point with exactly this name in the optic prefab.");
                }
            }
            else
            {
                loggedMissingAimPoint = false;
            }

            return aimPoint;
        }

        /// <summary>
        /// Root of the mounted optic model (its origin lies on the sight centerline
        /// for all optics), or null if no optic is mounted.
        /// </summary>
        public Transform GetOpticVisualRoot()
        {
            string opticRailId = FindOpticRailId();
            if (opticRailId == null) return null;

            return spawnedVisuals.TryGetValue(opticRailId, out var visual) && visual != null ? visual.transform : null;
        }

        /// <summary> Recursive search for a child point (Transform.Find searches only direct children). </summary>
        private static Transform FindDescendant(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;

            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDescendant(root.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        private string FindOpticRailId()
        {
            foreach (var kvp in equippedByRail)
            {
                if (kvp.Value.category == AttachmentCategory.Optic) return kvp.Key;
            }
            return null;
        }

        public float GetTotalWeightBonusKg()
        {
            float total = 0f;
            foreach (var a in equippedByRail.Values) total += a.weightKg;
            return total;
        }

        private float Aggregate(System.Func<AttachmentSO, float> selector)
        {
            float result = 1f;
            foreach (var a in equippedByRail.Values) result *= selector(a);
            return result;
        }
    }
}

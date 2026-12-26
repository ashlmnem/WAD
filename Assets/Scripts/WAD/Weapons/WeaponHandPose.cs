using System;
using System.Collections.Generic;
using UnityEngine;

namespace WAD.Weapons
{
    /// <summary>
    /// Per-bone hand pose for a weapon or attachment (item 1:
    /// "Hands move with the weapon and can be adjusted per bone - per weapon
    /// and per attachment").
    ///
    /// Each pose consists of two sub-slots (right/left hand). Each slot
    /// references a bone name on the weapon model (for example, "R_Hand",
    /// "R_forearm", or "hand_r") and provides position and rotation for that bone.
    /// For modeled grip-slot transforms (approach A), the slot itself can instead
    /// be used directly (empty slotBoneName and values assigned to the slot).
    ///
    /// Used by 'WeaponSO' as a paraphrase for the weapon and by 'AttachmentSO'
    /// as an override: when an attachment with a pose is mounted, its pose
    /// takes precedence over the weapon base pose.
    /// </summary>
    [Serializable]
    public class WeaponHandPose
    {
        [Serializable]
        public class HandBonePose
        {
            [Tooltip("Name of the target bone on the weapon model (for example, 'R_Hand', 'R_forearm', or 'Wrist_R'). Empty = no bone, slot basis only.")]
            public string boneName = "";

            [Header("Position")]
            public Vector3 localPosition = Vector3.zero;
            [Header("Rotation")]
            public Vector3 localEulerAngles = Vector3.zero;

            [Header("Optional Slot Offset (added to slot/ArmPoint values)")]
            public Vector3 slotPositionOffset = Vector3.zero;
            public Vector3 slotEulerOffset = Vector3.zero;

            [Tooltip("Where this bone is anchored in the rig. $(weapon) = directly on the weapon root, $(slot) = current hand slot/ArmPoint.")]
            public string parentTarget = "$weapon";
        }

        public List<HandBonePose> rightHandBones = new List<HandBonePose>();
        public List<HandBonePose> leftHandBones = new List<HandBonePose>();

        /// <summary>
        /// Returns the pose for the given bone name (or null).
        /// </summary>
        public HandBonePose GetRightBone(string boneName)
        {
            if (string.IsNullOrEmpty(boneName)) return null;
            foreach (var b in rightHandBones) if (b != null && b.boneName == boneName) return b;
            return null;
        }

        public HandBonePose GetLeftBone(string boneName)
        {
            if (string.IsNullOrEmpty(boneName)) return null;
            foreach (var b in leftHandBones) if (b != null && b.boneName == boneName) return b;
            return null;
        }
    }
}
using System;
using System.Collections.Generic;
using UnityEngine;

namespace WAD.Weapons
{
    /// <summary>
    /// Pro-Bone Hand-Pose fuer eine Waffe oder ein Anbauteil (Punkt 1:
    /// "Haende bewegen sich mit der Waffe, pro Bone justierbar - je Waffe und
    /// je Anbauteil").
    ///
    /// Jede Pose besteht aus zwei Teil-Slots (rechte/linke Hand). Jeder Slot
    /// referenziert einen Bone-Namen am Waffenmodell (z.B. "R_Hand", "R_forearm",
    /// "hand_r") und gibt Position + Rotation fuer genau dieses Bone an.
    /// Fuer modellierte Griff-Slot-Transforms (Weg A) kann stattdessen der
    /// Slot direkt gesetzt werden (slotBoneName leer + Werte auf den Slot).
    ///
    /// Wird von 'WeaponSO' als 'paraphrase zur Waffe' und von 'AttachmentSO'
    /// als 'Override' genutzt: ist ein Anbauteil mit Pose montiert, gewinnt
    /// dessen Pose gegen die Waffen-Basis-Pose.
    /// </summary>
    [Serializable]
    public class WeaponHandPose
    {
        [Serializable]
        public class HandBonePose
        {
            [Tooltip("Name des Target-Bones am Waffenmodell (z.B. 'R_Hand', 'R_forearm', 'Wrist_R'). Leer = kein Bone, nur Slot-Basis.")]
            public string boneName = "";

            [Header("Position")]
            public Vector3 localPosition = Vector3.zero;
            [Header("Rotation")]
            public Vector3 localEulerAngles = Vector3.zero;

            [Header("Optionaler Slot-Offset (zu den Slot-/ArmPoint-Werten addiert)")]
            public Vector3 slotPositionOffset = Vector3.zero;
            public Vector3 slotEulerOffset = Vector3.zero;

            [Tooltip("Wo dieser Bone im Rig verankert ist. $(weapon) = direkt am Waffen-Root, $(slot) = aktueller Hand-Slot/ArmPoint.")]
            public string parentTarget = "$weapon";
        }

        public List<HandBonePose> rightHandBones = new List<HandBonePose>();
        public List<HandBonePose> leftHandBones = new List<HandBonePose>();

        /// <summary>
        /// Liefert die Pose fuer den gegebenen Bone-Namen (oder null).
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
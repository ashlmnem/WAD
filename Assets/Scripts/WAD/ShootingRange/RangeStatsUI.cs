using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using WAD.Weapons;

namespace WAD.ShootingRange
{
    /// <summary>
    /// Simple hit statistics for the shooting range: counts global shots
    /// (through WeaponController.GlobalOnFired) and hits (through all
    /// ShootingRangeTarget objects in the scene), and shows hit accuracy.
    /// </summary>
    public class RangeStatsUI : MonoBehaviour
    {
        public Text statsText;

        private int shotsFired;
        private int hits;

        /// <summary>
        /// Keeps exactly the targets that were subscribed to. Previously, OnDisable
        /// queried the scene again, leaving handlers attached to targets that were
        /// created or destroyed during runtime.
        /// </summary>
        private readonly List<ShootingRangeTarget> subscribedTargets = new List<ShootingRangeTarget>();

        private void OnEnable()
        {
            WeaponController.GlobalOnFired += HandleShotFired;

            foreach (var target in FindObjectsByType<ShootingRangeTarget>(FindObjectsSortMode.None))
            {
                if (target == null) continue;
                target.OnHit += HandleTargetHit;
                subscribedTargets.Add(target);
            }
        }

        private void OnDisable()
        {
            WeaponController.GlobalOnFired -= HandleShotFired;

            foreach (var target in subscribedTargets)
            {
                if (target != null) target.OnHit -= HandleTargetHit;
            }
            subscribedTargets.Clear();
        }

        private void HandleShotFired()
        {
            shotsFired++;
            RefreshText();
        }

        private void HandleTargetHit(ShootingRangeTarget target)
        {
            hits++;
            RefreshText();
        }

        private void RefreshText()
        {
            if (statsText == null) return;

            float accuracy = shotsFired > 0 ? (100f * hits / shotsFired) : 0f;
            statsText.text = $"Schüsse: {shotsFired}   Treffer: {hits}   Genauigkeit: {accuracy:F0}%";
        }

        /// <summary> For a "Reset" button in the range UI. </summary>
        public void ResetStats()
        {
            shotsFired = 0;
            hits = 0;
            RefreshText();
        }
    }
}

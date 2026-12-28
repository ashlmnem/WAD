using System.Collections;
using UnityEngine;
using WAD.Weapons;

namespace WAD.ShootingRange
{
    /// <summary>
    /// Simple shooting-range target: it tips over when hit and resets after
    /// a short while. Deliberately independent of the limb-health system,
    /// since this is for target practice rather than real combat.
    /// </summary>
    public class ShootingRangeTarget : MonoBehaviour, IDamageable
    {
        [Header("Response")]
        public Transform visualPivot; // the tipping model (child object)
        public float fallDuration = 0.2f;
        public float resetAfterSeconds = 3f;
        public AudioClip hitSound;

        [Header("Hit Statistics (for HUD/results)")]
        public int totalHits;
        public float lastHitDamage;

        private AudioSource audioSource;
        private bool isDown;

        /// <summary>
        /// Initial model rotation, cached in Awake. The reset phase previously
        /// used Quaternion.identity, so a target whose model did not start at
        /// identity would twist further with every hit.
        /// </summary>
        private Quaternion initialLocalRotation = Quaternion.identity;

        public event System.Action<ShootingRangeTarget> OnHit;

        private void Awake()
        {
            audioSource = GetComponent<AudioSource>();
            if (visualPivot != null) initialLocalRotation = visualPivot.localRotation;
        }

        public void ApplyDamage(float amount, Vector3 hitPoint, Vector3 hitDirection)
        {
            Debug.Log("apply damage");
            totalHits++;
            lastHitDamage = amount;
            Debug.Log($"[ShootingRangeTarget:{gameObject.name}] Hit registered! Damage: {amount}, isDown={isDown}, visualPivot={(visualPivot != null ? visualPivot.name : "NULL")}");
            OnHit?.Invoke(this);

            if (audioSource != null && hitSound != null) audioSource.PlayOneShot(hitSound);

            // StartCoroutine throws when the object is inactive.
            if (!isDown && isActiveAndEnabled)
            {
                StartCoroutine(FallAndResetRoutine());
            }
        }

        private IEnumerator FallAndResetRoutine()
        {
            isDown = true;

            if (visualPivot != null)
            {
                Quaternion startRot = visualPivot.localRotation;
                Quaternion downRot = startRot * Quaternion.Euler(-85f, 0f, 0f);

                float t = 0f;
                while (t < fallDuration)
                {
                    t += Time.deltaTime;
                    visualPivot.localRotation = Quaternion.Slerp(startRot, downRot, t / fallDuration);
                    yield return null;
                }
            }

            yield return new WaitForSeconds(resetAfterSeconds);

            if (visualPivot != null)
            {
                Quaternion downRot = visualPivot.localRotation;

                float t = 0f;
                while (t < fallDuration)
                {
                    t += Time.deltaTime;
                    visualPivot.localRotation = Quaternion.Slerp(downRot, initialLocalRotation, t / fallDuration);
                    yield return null;
                }

                // Correct floating-point rounding errors in the interpolation.
                visualPivot.localRotation = initialLocalRotation;
            }

            isDown = false;
        }
    }
}
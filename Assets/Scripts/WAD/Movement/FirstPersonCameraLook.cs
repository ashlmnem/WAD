using System.Collections;
using UnityEngine;

namespace WAD.Player
{
    /// <summary>
    /// Camera rotation separated from body rotation (standard FPS pattern).
    /// Attached to the camera itself; playerBody is the root object containing
    /// the CharacterController (see TarkovMovementController).
    /// </summary>
    public class FirstPersonCameraLook : MonoBehaviour
    {
        [Header("Referenzen")]
        public Transform playerBody;

        [Header("Sensitivity")]
        public float mouseSensitivity = 150f;
        [Tooltip("Multiplied by ADS/weapon systems (for example, 0.5 while aiming)")]
        public float sensitivityMultiplier = 1f;

        [Header("Pitch-Limits")]
        public float minPitch = -85f;
        public float maxPitch = 85f;

        [Header("Sway (slight weapon movement while moving - optional; the weapon system attaches here)")]
        public bool enableLookSmoothing = true;
        public float lookSmoothTime = 0.03f;

        [Header("Recoil")]
        [Tooltip("How quickly the recoil offset returns to 0")]
        public float recoilRecoverySpeed = 6f;
        private float recoilPitchOffset;
        private float recoilYawOffset;

        [Header("Reload Camera Animation")]
        [Tooltip("How far the camera tilts downward during reload (degrees)")]
        public float reloadTiltDegrees = 6f;
        [Tooltip("Sideways tilt during reload (degrees; positive value = camera tilts sideways)")]
        public float reloadRollDegrees = 3f;
        [Tooltip("Duration of the reload motion when no custom value is supplied (seconds)")]
        public float defaultReloadAnimationDuration = 1.5f;

        private float pitch;
        private float yaw;
        private Vector2 currentLookVelocity;
        private Vector2 smoothedInput;

        // Active reload animation. Applied as an additive pitch/roll offset
        // so it does not overwrite mouse input or recoil.
        private Coroutine reloadAnimationRoutine;
        private float reloadPitchOffset;
        private float reloadRollOffset;

        public void SyncLookToCurrentPose()
        {
            if (playerBody != null) yaw = playerBody.localEulerAngles.y;

            float currentPitch = transform.localEulerAngles.x;
            pitch = currentPitch > 180f ? currentPitch - 360f : currentPitch;
            smoothedInput = Vector2.zero;
            currentLookVelocity = Vector2.zero;
        }

        private void Start()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        private void Update()
        {
            // Look only when the cursor is locked AND no menu/inventory is open:
            // while any UI blocks player control, the mouse must not continue
            // rotating the camera; otherwise it keeps rotating in the background
            // and "drifts" after closing.
            bool locked = Cursor.lockState == CursorLockMode.Locked;
            if (!locked || PlayerControlGate.IsBlocked)
            {
                // When unlocking (menu/inventory open), reset all smoothed mouse values
                // so no residual value drives the camera after relocking
                // (the "floating" camera effect).
                smoothedInput = Vector2.zero;
                currentLookVelocity = Vector2.zero;
                return;
            }

            float mouseX = Input.GetAxisRaw("Mouse X") * mouseSensitivity * sensitivityMultiplier * Time.deltaTime;
            float mouseY = Input.GetAxisRaw("Mouse Y") * mouseSensitivity * sensitivityMultiplier * Time.deltaTime;

            Vector2 targetInput = new Vector2(mouseX, mouseY);

            if (enableLookSmoothing)
            {
                smoothedInput = Vector2.SmoothDamp(smoothedInput, targetInput, ref currentLookVelocity, lookSmoothTime);
            }
            else
            {
                smoothedInput = targetInput;
            }

            yaw += smoothedInput.x;
            pitch -= smoothedInput.y;
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);

            // Recoil settles independently of mouse input
            recoilPitchOffset = Mathf.Lerp(recoilPitchOffset, 0f, recoilRecoverySpeed * Time.deltaTime);
            recoilYawOffset = Mathf.Lerp(recoilYawOffset, 0f, recoilRecoverySpeed * Time.deltaTime);

            float finalPitch = Mathf.Clamp(pitch + recoilPitchOffset + reloadPitchOffset, minPitch - 20f, maxPitch);
            transform.localRotation = Quaternion.Euler(finalPitch, 0f, reloadRollOffset);

            if (playerBody != null)
            {
                playerBody.localRotation = Quaternion.Euler(0f, yaw + recoilYawOffset, 0f);
            }
        }

        /// <summary> Called by WeaponRecoil when firing: kicks the camera upward and slightly sideways. </summary>
        public void ApplyRecoilKick(float pitchKickDegrees, float yawKickDegrees)
        {
            recoilPitchOffset -= pitchKickDegrees; // negative = camera tilts upward
            recoilYawOffset += yawKickDegrees;
        }

        /// <summary>
        /// Called by WeaponController while reloading. Briefly lowers and tilts
        /// the camera sideways (view toward the magazine), then smoothly returns
        /// it to its starting position.
        /// </summary>
        /// <param name="duration">Total duration. &lt;= 0 uses defaultReloadAnimationDuration.</param>
        public void TriggerReloadAnimation(float duration = 0f)
        {
            float total = duration > 0f ? duration : defaultReloadAnimationDuration;
            if (total <= 0f) return;

            // Replace an active reload cleanly instead of stacking it.
            if (reloadAnimationRoutine != null) StopCoroutine(reloadAnimationRoutine);
            reloadAnimationRoutine = StartCoroutine(ReloadAnimationRoutine(total));
        }

        private IEnumerator ReloadAnimationRoutine(float duration)
        {
            // The view lowers during the first half of reload and rises again
            // during the second half. The sine window provides smooth transitions
            // without abrupt direction changes.
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float window = Mathf.Sin(t * Mathf.PI); // 0 -> 1 -> 0

                reloadPitchOffset = -reloadTiltDegrees * window;
                reloadRollOffset = reloadRollDegrees * window;

                yield return null;
            }

            reloadPitchOffset = 0f;
            reloadRollOffset = 0f;
            reloadAnimationRoutine = null;
        }
    }
}

using UnityEngine;

namespace WAD.Player
{
    /// <summary>
    /// Tactical leaning around corners (Q = left, E = right), as in Tarkov/Insurgency.
    /// It does NOT move the entire player body, only the camera and pivot,
    /// so collisions can be checked separately (no clipping through walls).
    ///
    /// Setup: attached to a "LeanPivot" object between the player root and
    /// camera: Player > LeanPivot > Main Camera.
    /// </summary>
    public class PlayerLean : MonoBehaviour
    {
        [Header("References")]
        [Tooltip("The pivot that is actually tilted/shifted (parent of the camera)")]
        public Transform leanPivot;
        public Transform playerRoot;

        [Header("Settings")]
        public float leanAngle = 15f;
        public float leanSideOffset = 0.5f;
        public float leanSpeed = 8f;

        [Header("Obstruction Check")]
        public float obstructionCheckRadius = 0.3f;
        public LayerMask obstructionLayers = ~0;

        private float targetLeanDirection; // -1 left, 0 neutral, 1 right
        private float currentLeanAmount;    // 0 to 1, smoothed

        /// <summary> True once a noticeable lean is active - used as the basis for blind fire (item 7). </summary>
        public bool IsLeaning => Mathf.Abs(currentLeanAmount) > 0.3f;

        private void Update()
        {
            // UI (inventory/Taskmaster) open: do not lean and do not continue
            // tilting the pivot. Residual lean would otherwise make the camera
            // (a child of LeanPivot) visibly float while the menu is open.
            if (PlayerControlGate.IsBlocked) return;

            HandleLeanInput();
            ApplyLean();
        }

        private void HandleLeanInput()
        {
            bool leanLeft = Input.GetKey(KeyCode.Q);
            bool leanRight = Input.GetKey(KeyCode.E);

            if (leanLeft && !leanRight) targetLeanDirection = -1f;
            else if (leanRight && !leanLeft) targetLeanDirection = 1f;
            else targetLeanDirection = 0f;

            // If an obstacle is in the desired direction, do not lean further
            if (targetLeanDirection != 0f && IsObstructed(targetLeanDirection))
            {
                targetLeanDirection = 0f;
            }
        }

        private bool IsObstructed(float direction)
        {
            if (playerRoot == null) return false;

            Vector3 sideDirection = playerRoot.right * direction;
            Vector3 origin = leanPivot.position;

            return Physics.SphereCast(origin, obstructionCheckRadius, sideDirection,
                out _, leanSideOffset, obstructionLayers);
        }

        private void ApplyLean()
        {
            currentLeanAmount = Mathf.Lerp(currentLeanAmount, targetLeanDirection, leanSpeed * Time.deltaTime);

            float zRotation = -currentLeanAmount * leanAngle;
            float xOffset = currentLeanAmount * leanSideOffset;

            leanPivot.localRotation = Quaternion.Euler(0f, 0f, zRotation);
            leanPivot.localPosition = new Vector3(xOffset, leanPivot.localPosition.y, leanPivot.localPosition.z);
        }
    }
}
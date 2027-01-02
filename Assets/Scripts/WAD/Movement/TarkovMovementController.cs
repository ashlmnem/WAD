using UnityEngine;
using WAD.UI;

namespace WAD.Player
{
    /// <summary>
    /// Realistic tactical movement controller (Tarkov reference):
    /// - Inertial acceleration/deceleration instead of instant full speed
    /// - Carry weight reduces speed, sprint stamina, and jump force
    /// - Limited sprint stamina with regeneration (slower at high weight)
    /// - Crouching reduces speed and (later) footstep noise radius
    /// - ADS state (set by the weapon system) slows movement further
    ///
    /// Requires a CharacterController component on the same object.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class TarkovMovementController : MonoBehaviour
    {
        [Header("References")]
        public Transform cameraTransform;

        [Header("Base values (m/s)")]
        public float walkSpeed = 2.8f;
        public float sprintSpeed = 5.2f;
        public float crouchSpeed = 1.4f;
        public float adsSpeedMultiplier = 0.5f;

        [Header("Inertia")]
        [Tooltip("How quickly current speed approaches target speed. Lower = heavier/inertial.")]
        public float acceleration = 4f;
        public float deceleration = 6f;

        [Header("Jump & Gravity")]
        public float jumpHeight = 0.5f; // intentionally low - no arcade bunny hopping
        public float gravity = -18f;

        [Header("Camera Height (Standing/Crouching)")]
        public float standingCameraHeight = 1.6f;
        public float crouchingCameraHeight = 0.9f;
        public float cameraHeightTransitionSpeed = 8f;

        [Header("Collider Height (Standing/Crouching)")]
        public float standingControllerHeight = 1.8f;
        public float crouchingControllerHeight = 1.1f;
        public float controllerHeightTransitionSpeed = 8f;

        [Header("Weight System")]
        [Tooltip("Current carried weight in kg - set by the inventory system")]
        public float currentWeight = 15f;
        [Tooltip("Noticeable slowdown begins at this weight")]
        public float weightThreshold = 20f;
        [Tooltip("Maximum carry weight - beyond this, movement is nearly impossible")]
        public float maxWeight = 40f;
        [Range(0f, 1f)]
        [Tooltip("How strongly excess weight affects movement speed")]
        public float weightSpeedPenaltyFactor = 0.6f;

        [Header("Stamina (Sprint)")]
        public float maxStamina = 100f;
        public float staminaDrainPerSecond = 14f;
        public float staminaRegenPerSecond = 8f;
        [Tooltip("Sprint cannot restart below this value (prevents sprint stuttering when stamina is nearly empty)")]
        public float minStaminaToStartSprint = 10f;

        private CharacterController controller;
        private Vector3 currentVelocity;      // horizontal, smoothed velocity
        private float verticalVelocity;
        private float currentStamina;
        private bool isSprintingHeld;
        private bool isCrouching;
        private bool canSprint = true;

        // Set by the weapon system (ADS = Aiming Down Sights)
        [HideInInspector] public bool isAiming;

        public float CurrentStamina => currentStamina;
        public float MaxStamina => maxStamina;
        public bool IsSprinting { get; private set; }
        public bool IsCrouching => isCrouching;

        /// <summary> Current horizontal speed in m/s (for camera animation, audio, and HUD). </summary>
        public float CurrentSpeed => currentVelocity.magnitude;

        /// <summary> Desired speed for this frame in m/s. </summary>
        public float TargetSpeed => CalculateTargetSpeed(GetMoveInput());

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            currentStamina = maxStamina;
        }

        private void Update()
        {
            // Inventory/menu open: player reads/clicks - no movement; otherwise
            // inertia would keep the player gliding while the camera (with a free cursor)
            // is frozen, creating a joystick/flight-like feel.
            if (PlayerControlGate.IsBlocked)
            {
                currentVelocity = Vector3.Lerp(currentVelocity, Vector3.zero, deceleration * Time.deltaTime);
                verticalVelocity = 0f; // no residual gravity to make the camera drift
                return;
            }

            HandleCrouchInput();
            HandleSprintInput();

            Vector3 moveInput = GetMoveInput();
            float targetSpeed = CalculateTargetSpeed(moveInput);

            Vector3 targetVelocity = moveInput * targetSpeed;
            float rate = (targetVelocity.magnitude > currentVelocity.magnitude) ? acceleration : deceleration;
            currentVelocity = Vector3.Lerp(currentVelocity, targetVelocity, rate * Time.deltaTime);

            HandleStamina(moveInput);
            HandleJumpAndGravity();
            UpdateCameraHeight();
            UpdateControllerHeight();

            Vector3 motion = currentVelocity * Time.deltaTime + Vector3.up * verticalVelocity * Time.deltaTime;
            controller.Move(motion);
        }

        private Vector3 GetMoveInput()
        {
            float x = Input.GetAxisRaw("Horizontal");
            float z = Input.GetAxisRaw("Vertical");
            Vector3 input = (transform.right * x + transform.forward * z);
            return input.sqrMagnitude > 1f ? input.normalized : input;
        }

        private void HandleCrouchInput()
        {
            if (Input.GetKeyDown(KeyCode.LeftControl))
            {
                // Stand only when there is space above. Otherwise, the player
                // could get stuck in the ceiling (depenetration would launch them away).
                if (isCrouching && !HasHeadroomToStand()) return;

                isCrouching = !isCrouching;
                // Height/center are no longer set instantly; they are smoothly
                // adjusted in UpdateControllerHeight(), preventing a collision
                // depenetration jump when standing up.
            }
        }

        private static readonly RaycastHit[] headroomHits = new RaycastHit[8];

        private bool HasHeadroomToStand()
        {
            float missingHeight = standingControllerHeight - controller.height;
            if (missingHeight <= 0.01f) return true;

            float radius = controller.radius * 0.9f;
            Vector3 origin = transform.position + Vector3.up * Mathf.Max(radius, controller.height - radius);

            int count = Physics.SphereCastNonAlloc(origin, radius, Vector3.up, headroomHits,
                missingHeight + 0.05f, ~0, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                // Self colliders (hitboxes, weapon, camera) do not count as ceiling
                if (headroomHits[i].collider.transform.root == transform.root) continue;
                return false;
            }

            return true;
        }

        private void UpdateControllerHeight()
        {
            float targetHeight = isCrouching ? crouchingControllerHeight : standingControllerHeight;
            float newHeight = Mathf.Lerp(controller.height, targetHeight, controllerHeightTransitionSpeed * Time.deltaTime);

            controller.height = newHeight;
            // Center remains at height/2 so the capsule bottom stays at 0.
            // The feet remain fixed while only the head rises/lowers, preventing sinking.
            controller.center = new Vector3(0f, newHeight * 0.5f, 0f);
        }

        private void HandleSprintInput()
        {
            isSprintingHeld = Input.GetKey(KeyCode.LeftShift) && !isCrouching && !isAiming;

            if (!isSprintingHeld)
            {
                IsSprinting = false;
                return;
            }

            if (!IsSprinting)
            {
                // Sprint may start only when enough stamina is available
                if (currentStamina >= minStaminaToStartSprint && canSprint)
                {
                    IsSprinting = true;
                }
            }
            else if (currentStamina <= 0f)
            {
                IsSprinting = false;
                canSprint = false; // must recover before sprinting again
            }
        }

        private float CalculateTargetSpeed(Vector3 moveInput)
        {
            if (moveInput.sqrMagnitude < 0.01f) return 0f;

            float baseSpeed;
            if (isCrouching) baseSpeed = crouchSpeed;
            else if (IsSprinting) baseSpeed = sprintSpeed;
            else baseSpeed = walkSpeed;

            baseSpeed *= GetWeightSpeedMultiplier();

            if (isAiming) baseSpeed *= adsSpeedMultiplier;

            return baseSpeed;
        }

        /// <summary>
        /// Below weightThreshold: no penalty.
        /// Between threshold and maxWeight: linearly decreases to (1 - weightSpeedPenaltyFactor).
        /// Above maxWeight: heavily penalized (near standstill), simulating overload.
        /// </summary>
        private float GetWeightSpeedMultiplier()
        {
            if (currentWeight <= weightThreshold) return 1f;

            if (currentWeight >= maxWeight)
            {
                return Mathf.Max(0.05f, 1f - weightSpeedPenaltyFactor - 0.2f);
            }

            // Use InverseLerp instead of manual division: if
            // maxWeight == weightThreshold, it does not produce NaN (which would
            // destroy the transform through controller.Move(NaN)).
            float t = Mathf.InverseLerp(weightThreshold, maxWeight, currentWeight);
            return Mathf.Lerp(1f, 1f - weightSpeedPenaltyFactor, t);
        }

        private void HandleStamina(Vector3 moveInput)
        {
            if (IsSprinting && moveInput.sqrMagnitude > 0.01f)
            {
                // Higher weight = faster stamina loss
                float weightDrainMultiplier = Mathf.Lerp(1f, 1.8f, Mathf.InverseLerp(weightThreshold, maxWeight, currentWeight));
                currentStamina -= staminaDrainPerSecond * weightDrainMultiplier * Time.deltaTime;
                currentStamina = Mathf.Max(0f, currentStamina);
            }
            else
            {
                // Regeneration is slower at high weight
                float weightRegenMultiplier = Mathf.Lerp(1f, 0.5f, Mathf.InverseLerp(weightThreshold, maxWeight, currentWeight));
                currentStamina += staminaRegenPerSecond * weightRegenMultiplier * Time.deltaTime;
                currentStamina = Mathf.Min(maxStamina, currentStamina);

                if (currentStamina >= minStaminaToStartSprint)
                {
                    canSprint = true;
                }
            }
        }

        private void UpdateCameraHeight()
        {
            if (cameraTransform == null) return;

            float targetHeight = isCrouching ? crouchingCameraHeight : standingCameraHeight;
            Vector3 localPos = cameraTransform.localPosition;
            localPos.y = Mathf.Lerp(localPos.y, targetHeight, cameraHeightTransitionSpeed * Time.deltaTime);
            cameraTransform.localPosition = localPos;
        }

        private void HandleJumpAndGravity()
        {
            if (controller.isGrounded)
            {
                if (verticalVelocity < 0f) verticalVelocity = -2f;                 // Keeps the character attached to the ground

                bool canJump = currentWeight < maxWeight && currentStamina > 15f;
                //if (WadInputSystem.Instance.jump_btn_reference.action.WasPressedThisFrame() && canJump && !isCrouching)
                //{
                //    verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
                //    currentStamina = Mathf.Max(0f, currentStamina - 10f); // Jumping costs stamina, as in Tarkov
                //}
            }
            else
            {
                verticalVelocity += gravity * Time.deltaTime;
            }
        }
    }
}
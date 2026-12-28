using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using WAD.Player;
using WAD.Weapons.Attachments;
using WAD.Enemies;
using WAD.Inventory.UI;
using WAD.UI;
using UnityEngine.InputSystem.LowLevel;

namespace WAD.Weapons
{
    /// <summary>
    /// Controls one currently equipped weapon.
    /// </summary>
    // Animation composition (deterministic order):
    //   Animator (scripted clips) -> WeaponController.LateUpdate: ADS lerp
    //   -> procedural offset (top layer) -> FirstPersonArmsRig
    //   (arms follow but no longer write to the weapon root).
    // Both run simultaneously and cannot overwrite each other
    // because only ONE script now writes to the transform.
    [DefaultExecutionOrder(50)]
    public class WeaponController : MonoBehaviour, WAD.Inventory.IInteractable
    {
        private Transform tr;

        [Header("Data")]
        public WeaponSO weaponData;

        [Header("References")]
        public Transform muzzlePoint;
        public Camera playerCamera;
        public TarkovMovementController movementController;
        public FirstPersonCameraLook cameraLook; // for reload camera animation
        public WeaponAttachmentManager attachments;
        public PlayerLean playerLean;
        public WAD.Weapons.Casings.ShellCasingEjector casingEjector;

        [Header("Ammunition")]
        public Magazine loadedMagazine;
        public List<Magazine> reserveMagazines = new List<Magazine>();

        [Header("Layer")]
        public LayerMask hittableLayers = ~0;

        [Header("Audio")]
        public AudioSource audioSource;

        [Header("Animation")]
        public Animator animator;
        public WeaponAnimationProfile animationProfile;
        public string fireHipAnimTrigger = "Fire_Hip";
        public string fireADSAnimTrigger = "Fire_ADS";
        public string emptyReloadAnimTrigger = "Reload_Empty";
        public string partialReloadAnimTrigger = "Reload_Partial";
        public string boltCycleAnimTrigger = "BoltCycle";
        public string inspectAnimTrigger = "Inspect";
        public string idleAnimTrigger = "Idle";
        public string isAimingBoolParam = "IsAiming";

        [Header("Blind Fire")]
        public float blindFireSpreadMultiplier = 5f;

        [Header("Near-Miss Detection")]
        public float nearMissDetectionRadius = 0.6f;
        [Header("AI Hearing")]
        [Min(0f)] public float gunshotNoiseRadius = 150f;

        [Header("Recoil")]
        [Min(0f)] public float maxRecoilAccumulated = 8f;

        [Header("Model Correction")]
        public Transform modelRoot;
        public Vector3 modelRotationOffsetEuler = Vector3.zero;

        [Header("Canted Aiming - Key B")]
        [Tooltip("WeaponSocket tilted during canted aiming. Empty = automatically use the weapon parent (set by PlayerWeaponHolder).")]
        public Transform weaponSocket;
        [Tooltip("Sideways tilt angle in degrees used for canted aiming. 45 = classic canted alignment for a weapon with a side laser/marker.")]
        [Range(0f, 90f)] public float cantedAimAngleDegrees = 45f;
        [Tooltip("While canted aiming is active, the barrel-to-crosshair correction (hip-fire adjustment) is disabled and shots follow the actual tilted barrel axis so bullets follow the laser. Default OFF (false) keeps hip-fire aim precision converging on the reticle in canted mode; since pure roll around the barrel axis does not change shot direction, the correction remains useful there.")]
        public bool cantedSuppressesMuzzleAlignment = false;
        [Tooltip("Speed at which the weapon tilts into canted alignment (higher = stiffer).")]
        public float cantedAimSmooth = 12f;
        [Tooltip("Key that toggles canted aiming.")]
        public KeyCode cantedAimKey = KeyCode.B;
        [Tooltip("Key for chamber loading on bolt-action weapons (previously B, now X so B is available for canted aiming).")]
        public KeyCode boltCycleKey = KeyCode.X;

        [Header("Wall/Corner Reaction (Weapon Tuck + Corner Peek)")]
        [Tooltip("When a wall collider enters the weapon's handling area, pulls the weapon into the lower corner (right/down) and lowers the barrel instead of raising it toward the sky. Prevents the barrel from pointing at the camera/face or through a very close wall.")]
        public bool useWallReaction = true;
        [Tooltip("Enable the corner-peek function? Near a corner or wall edge, the barrel automatically reaches around it (shifted sideways and tilted), allowing blind fire around the corner.")]
        public bool useCornerPeek = true;
        [Tooltip("Distance (m) in front of the camera checked for a wall. Larger values make the weapon react earlier.")]
        [Min(0.3f)] public float wallProbeDistance = 1.3f;
        [Tooltip("Radius (m) of probe colliders so sideways-overlapping wall surfaces (stairs, crates) are detected.")]
        [Min(0.05f)] public float wallProbeRadius = 0.22f;
        [Tooltip("Layers treated as walls (default = all except Ignore Raycast = custom layer 2).")]
        public LayerMask wallLayers = ~0;
        [Tooltip("Forward reaction strength (0..1) at which the weapon is pulled into the lower corner. 0 = even with the slightest wall contact.")]
        [Range(0f, 1f)] public float tuckThreshold = 0.45f;
        [Tooltip("How far the weapon moves down into the lower corner during corner tuck (m).")]
        [Min(0f)] public float tuckDownAmount = 0.22f;
        [Tooltip("How far the weapon moves sideways into the corner during corner tuck (m).")]
        [Min(0f)] public float tuckSideAmount = 0.16f;
        [Tooltip("Measure of how strongly the barrel is tilted down/diagonally during corner tuck (0..1).")]
        [Range(0f, 1f)] public float tuckPitchAmount = 0.65f;
        [Tooltip("Side angle (degrees) from the forward view toward left/front or right/front used for corner probes. Determines when a side edge counts as a 'corner'.")]
        [Range(10f, 60f)] public float cornerProbeAngle = 32f;
        [Tooltip("How far the weapon shifts sideways around the edge during corner peek (m).")]
        [Min(0f)] public float peekSideAmount = 0.28f;
        [Tooltip("Desired minimum distance of the weapon from a wall detected directly ahead.")]
        [Min(0f)] public float wallClearanceDistance = 0.8f;
        [Tooltip("Maximum backward movement of the WeaponSocket for wall avoidance.")]
        [Min(0f)] public float maxWallPullback = 0.65f;
        [Tooltip("Distance around MuzzlePoint within which a real wall collider counts as contact.")]
        [Min(0.005f)] public float muzzleWallRadius = 0.035f;
        [Tooltip("Additional socket offset when MuzzlePoint is directly inside geometry.")]
        [Min(0f)] public float muzzleWallPullback = 0.45f;
        [Tooltip("How strongly the barrel is angled toward the surrounding edge sideways during corner peek (0..1).")]
        [Range(0f, 1f)] public float peekTiltAmount = 0.9f;
        [Tooltip("During an active wall/corner reaction, the barrel-to-crosshair correction is DISABLED so the barrel remains pointed around the corner rather than at the screen center.")]
        public bool suppressMuzzleAlignWhenReacting = true;
        [Tooltip("How quickly the weapon reacts as the player approaches/leaves (higher = stiffer).")]
        public float wallReactionSmooth = 10f;

        [Header("Firing Aim Correction")]
        [Tooltip("Keeps the active optic or iron-sight aim point on the camera centerline during a firing clip.")]
        public bool keepAimPointAlignedDuringFire = true;
        [Min(0f)] public float fireAimCorrectionDuration = 0.25f;
        [Min(0f)] public float maxFireAimCorrection = 0.35f;

        [Header("Animation Composition (Scripted + Procedural Simultaneously)")]
        [Tooltip("How strongly the procedural weapon offset (idle/bobbing from the profile) is damped while a scripted clip is running (reload, inspect, etc.). 1 = full strength, 0 = paused. Both still run simultaneously; the offset simply overlays the clip.")]
        [Range(0f, 1f)]
        public float proceduralScaleDuringScriptedClip = 0.5f;
        [Tooltip("Apply the procedural offset completely to the clip during an active scripted clip (recommended), or skip it entirely.")]
        public bool applyProceduralOnTopOfScriptedClip = true;

        [Header("ADS Alignment (XM607-Style)")]
        [Tooltip("Default aim point (rear/front sight) when no optic with its own 'ADS_AimPoint' is mounted - child transform on the weapon root. IMPORTANT: assign it to every weapon, not only weapons with optics!")]
        public Transform defaultIronSightAimPoint;
        public float adsPositionLerpSpeed = 10f;
        [Tooltip("Aligns the optic exactly to the screen center sideways while aiming: the sideways component of 'ADS_AimPoint' is discarded and replaced by the optic model's centerline. Prevents the weapon from appearing offset when the aim point is a few millimeters away from the center in the optic prefab. Enable only if the weapon optic mount is on the weapon centerline.")]
        public bool autoCenterOpticLaterally = true;
        [Tooltip("Rotates the weapon exactly toward the camera viewing direction while aiming (sight axis = camera forward, up = camera up). Weapon mesh frame: +Y forward, +Z up.")]
        public bool alignRotationOnADS = true;
        [Tooltip("Model axis (in model-root space) that should point forward while aiming (= sight line/barrel direction). Weapon mesh frame: +Y.")]
        public Vector3 sightForwardAxis = Vector3.up;
        [Tooltip("Model axis (in model-root space) that should point upward while aiming. Weapon mesh frame: +Z.")]
        public Vector3 sightUpAxis = Vector3.forward;
        [Tooltip("Camera field of view (FOV) when NOT aiming. Previously fixed at 60.")]
        public float hipFOV = 60f;

        [Header("Camera Near Clip (prevents weapon clipping while aiming)")]
        [Tooltip("Minimum allowed camera near-clipping plane while aiming. If the optic/barrel comes closer to the lens than this distance during ADS, it was clipped by the near plane. A small value (for example, 0.005-0.02) keeps the weapon visible without clipping through the near plane.")]
        [Min(0.001f)] public float safeNearClipPlane = 0.01f;
        [Tooltip("Near-clipping plane restored when aiming ends (camera base value).")]
        [Min(0.001f)] public float hipNearClipPlane = 0.3f;

        [Header("Muzzle/Aim Precision (Barrel-to-Crosshair)")]
        [Tooltip("Enables the system: the camera defines a target point every frame (where the screen center is aimed), and the weapon rotates around a hold point so the muzzle (MuzzlePoint, barrel axis) points exactly at that point. Shots originate from the barrel and hit the screen center instead of being offset by parallax.")]
        public bool enableMuzzleAlignment = true;
        [Tooltip("Distance used to search for the target point. If the screen center hits a wall or another surface within this range, that hit point is used; otherwise, the point at this distance along the view ray is used.")]
        [Min(2f)] public float muzzleAlignDistance = 30f;
        [Tooltip("Maximum rotation angle (degrees) the weapon may apply from its rest pose toward the target point. 0 = unlimited.")]
        [Min(0f)] public float muzzleAlignMaxAngle = 0f;
        [Tooltip("Barrel-direction fallback: local axis of MuzzlePoint if no model root can be resolved. The primary source is the model-root sight line (sightForwardAxis, convention +Y).")]
        public Vector3 muzzleForwardLocalAxis = Vector3.up;
        [Tooltip("Enables an automatic self-test that checks over several frames whether the screen-center ray and barrel ray from MuzzlePoint end at the same point, then logs the angular error. Debug only - disable in builds.")]
        public bool enableMuzzleAccuracySelfTest = false;
        [Tooltip("Layers used by the screen-center aim ray (default = everything).")]
        public LayerMask aimTargetLayers = ~0;
        [Tooltip("Overall muzzle-correction strength (0..1). 1 = barrel exactly at the target point, <1 = partially aligned.")]
        [Range(0f, 1f)] public float muzzleAlignStrength = 1f;

        // --- State ---
        private float lastFireTime = -999f;
        private float lastDryFireTime = -999f;
        [Tooltip("Minimum interval between two dry-fire click sounds")]
        public float dryFireCooldown = 0.25f;
        private bool isReloading;
        private bool isChamberedRoundReady = true;
        private float currentRecoilAccumulated;
        private float proceduralTime;
        private Vector3 appliedProceduralPosition;
        private Quaternion appliedProceduralRotation = Quaternion.identity;
        private bool loggedMissingWeaponData;
        private bool searchedForIronSightAimPoint;
        private Transform cachedIronSightAimPoint;

        // --- Canted aiming (Key B): tilt weapon 45 degrees sideways and enable laser ---
        private bool cantedInputHeld;          // B pressed (toggle-debounced)
        private bool isCanted;                 // current target state (settled)
        private bool laserWasOnBeforeCant;     // laser state before canting (for restoration)
        private float currentCantAmount;       // 0..1, smoothed-frozen tilt amount
        private float lastAppliedNearClip = -1f; // last near-clipping plane applied (for restoration)
        private Quaternion socketBaseLocalRotation = Quaternion.identity; // socket resting rotation

        // --- Animation composition: base pose ---
        // Values come from the prefab when equipped. The Animator may leave it
        // (scripted clips); ADS lerp and procedural offset are applied
        // ON TOP - all three can run simultaneously.
        private bool basePoseInitialized;
        private Vector3 baseLocalPosition;
        private Quaternion baseLocalRotation = Quaternion.identity;
        public bool isEquipped { get; private set; }
        public bool IsAiming { get; private set; }
        public bool IsReloadingPublic => isReloading;
        public WeaponAnimationProfile ActiveAnimationProfile => animationProfile != null
            ? animationProfile
            : weaponData != null ? weaponData.animationProfile : null;

        /// <summary> Total rounds in all reserve magazines (for HUD/Inspect). </summary>
        public int ReserveRoundsTotal
        {
            get
            {
                int total = 0;
                foreach (var mag in reserveMagazines) total += mag.currentRounds;
                return total;
            }
        }

        /// <summary> Effective reload duration including the magazine multiplier (drum magazines reload more slowly). </summary>
        public float EffectiveReloadSeconds
        {
            get
            {
                if (weaponData == null) return 0f;

                float mult = loadedMagazine != null && loadedMagazine.magazineType != null
                    ? loadedMagazine.magazineType.reloadTimeMultiplier
                    : 1f;

                return weaponData.reloadTimeSeconds * Mathf.Max(0.1f, mult);
            }
        }

        public event System.Action<int, int> OnAmmoChanged;
        public event System.Action OnFired;
        public static event System.Action GlobalOnFired;

        public string InteractionPrompt => $"F - {weaponData?.displayName} aufheben";

        public void Interact(WAD.Inventory.PlayerInteraction interactor)
        {
            interactor.weaponHolder?.PickUpWeapon(this);
        }

        /// <summary> Called by PlayerWeaponHolder - prevents loose weapons in the world from reacting to input. </summary>
        public void SetEquipped(bool equipped)
        {
            isEquipped = equipped;
            // When dropping it, reset any active canted aim so the socket returns
            // to its resting tilt and any enabled laser turns off instead of
            // remaining active on the dropped weapon.
            if (!equipped)
            {
                if (isCanted) ResetCantedState();
                ResolveWeaponSocket();
                if (weaponSocket != null && cachedWeaponSocket == weaponSocket)
                {
                    weaponSocket.localPosition = socketBaseLocalPosition;
                    weaponSocket.localRotation = socketBaseLocalRotation;
                }
                currentWallPullback = 0f;
                currentForwardHitDistance = float.PositiveInfinity;
                currentWallNormal = Vector3.zero;
                wallSocketLocalOffset = Vector3.zero;
                wallSocketRotation = Quaternion.identity;
                currentForwardTuck = 0f;
                currentPeekAmount = 0f;
                fireAimCorrectionUntil = 0f;
            }
        }

        private void ResetCantedState()
        {
            isCanted = false;
            cantedInputHeld = false;
            currentCantAmount = 0f;
            OnCantedEnded();
        }

        public void SetAttachmentManager(WeaponAttachmentManager manager)
        {
            if (attachments == manager) return;

            if (attachments != null) attachments.OnAttachmentsChanged -= ApplyMagazineTypeOverride;
            attachments = manager;

            if (attachments != null)
            {
                attachments.OnAttachmentsChanged += ApplyMagazineTypeOverride;
                ApplyMagazineTypeOverride();
            }
        }

        private void Awake()
        {
            tr = transform;

            if (modelRoot != null)
            {
                modelRoot.localRotation = Quaternion.Euler(modelRotationOffsetEuler);
            }

            EnsureAudioSource();

            if (attachments == null) attachments = GetComponent<WeaponAttachmentManager>();
            if (attachments != null) attachments.OnAttachmentsChanged += ApplyMagazineTypeOverride;
        }

        /// <summary>
        /// Ensures that an AudioSource exists for shot, reload, and click sounds.
        /// This matters for weapons whose prefabs do not include an AudioSource
        /// (for example M1911 or XM607), which would otherwise remain completely
        /// silent even when WeaponSO assigns clips.
        /// </summary>
        private void EnsureAudioSource()
        {
            if (audioSource == null) audioSource = GetComponent<AudioSource>();

            if (audioSource == null)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
                // Disable PlayOnAwake; otherwise Unity warns because no clip is assigned.
                audioSource.playOnAwake = false;
                audioSource.spatialBlend = 0f; // weapon sounds are close 2D sounds to the player
            }
        }

        private Quaternion lastAppliedAdsRotation = Quaternion.identity;
        private Vector3 lastAppliedAdsPosition;
        private bool lastWasAiming;

        // Procedural offset applied to the root in the PREVIOUS frame.
        // Used to compose the new offset as a DELTA so an active scripted clip
        // (reload/inspect/fire, binding the root) is not overwritten. Instead,
        // the sway difference is layered on top. Both run simultaneously.
        private Vector3 lastAppliedSwayPosition = Vector3.zero;
        private float currentForwardTuck;   // 0..1, smoothed frontal-wall reaction (corner tuck)
        private float currentPeekAmount;    // 0..1, smoothed corner-peek strength
        private float currentWallPullback;
        private float currentForwardHitDistance = float.PositiveInfinity;
        private Vector3 currentWallNormal = Vector3.zero;
        private Vector3 wallSocketLocalOffset = Vector3.zero;
        private Quaternion wallSocketRotation = Quaternion.identity;
        private float currentPeekSign;      // -1/+1, open side (+1 = camera-right)
        private float lockedPeekSign = 1f;  // hysteresis: side frozen during an active corner reaction
        private bool sideLocked;            // true while a reaction is active (no flicker)
        private Quaternion lastAppliedSwayRotation = Quaternion.identity;
        private Transform cachedWeaponSocket;
        private Vector3 socketBaseLocalPosition;
        private float fireAimCorrectionUntil;
        private static readonly Collider[] muzzleCollisionBuffer = new Collider[32];

        private void OnEnable()
        {
            if (animator != null && !string.IsNullOrEmpty(idleAnimTrigger))
            {
                animator.SetTrigger(idleAnimTrigger);
            }

            // Automatic precision self-test (debug only): checks over several
            // frames whether the screen-center ray and barrel ray from
            // MuzzlePoint end at the same point. Logs the angular error.
            if (enableMuzzleAccuracySelfTest)
            {
                StartCoroutine(MuzzleAccuracySelfTest());
            }

            if (basePoseInitialized)
            {
                // When reactivating (weapon switch back), restore the saved
                // base pose: the Animator may have left the weapon at the final
                // value of the last clip while inactive.
                // Reset the procedural offset so the first subtraction in LateUpdate
                // does not remove anything from the base pose.
                transform.localPosition = baseLocalPosition;
                transform.localRotation = baseLocalRotation;
                appliedProceduralPosition = Vector3.zero;
                appliedProceduralRotation = Quaternion.identity;
            }
        }

        private void OnDisable()
        {
            // During weapon switching, the GameObject is disabled with SetActive(false).
            // Active coroutines are then permanently terminated and do NOT
            // resume on reactivation. Without cleanup, 'isReloading' remained
            // true forever and the weapon could never fire, reload, or aim again.
            StopAllCoroutines();
            isReloading = false;
        }

        private void OnDestroy()
        {
            if (attachments != null)
            {
                attachments.OnAttachmentsChanged -= ApplyMagazineTypeOverride;
            }
        }

        /// <summary>
        /// Saves the current local pose as the base (prefab values while equipped)
        /// and resets the procedural offset. Called by PlayerWeaponHolder whenever
        /// ANY weapon is equipped, so the Animator starts from a clean base and
        /// scripted and procedural animation blend cleanly.
        /// </summary>
        public void CaptureBasePose()
        {
            baseLocalPosition = transform.localPosition;
            baseLocalRotation = transform.localRotation;
            basePoseInitialized = true;
            appliedProceduralPosition = Vector3.zero;
            appliedProceduralRotation = Quaternion.identity;
        }

        private void ApplyMagazineTypeOverride()
        {
            if (attachments == null || loadedMagazine == null) return;

            MagazineTypeSO overrideType = attachments.GetMagazineTypeOverride();
            MagazineTypeSO targetType = overrideType != null ? overrideType : weaponData?.DefaultMagazineType;

            if (targetType != null && loadedMagazine.magazineType != targetType)
            {
                int oldRounds = loadedMagazine.currentRounds;
                loadedMagazine.magazineType = targetType;
                loadedMagazine.currentRounds = Mathf.Min(oldRounds, targetType.baseCapacity);
                NotifyAmmoChanged();
            }
        }

        private void Update()
        {
            if (weaponData != null) RecoverRecoil();

            // UI open (inventory/Taskmaster): weapon cannot fire, aim,
            // reload, or look; the weapon root is frozen so the view does not "float".
            if (PlayerControlGate.IsBlocked)
            {
                IsAiming = false;
                return;
            }

            if (!isEquipped) return;

            if (weaponData == null)
            {
                if (!loggedMissingWeaponData)
                {
                    Debug.LogWarning($"[WeaponController:{gameObject.name}] 'Weapon Data' is not assigned.");
                    loggedMissingWeaponData = true;
                }
                return;
            }

            HandleAimInput();
            HandleCantedAimInput();
            HandleFireInput();
            HandleReloadInput();
            HandleBoltActionInput();
            HandleInspectInput();
        }

        /// <summary>
        /// LateUpdate instead of Update: it is guaranteed to run AFTER the Animator
        /// evaluates this frame. Layer composition:
        ///
        ///   1) Base pose (prefab values when equipped); the Animator may leave
        ///      it and return.
        ///   2) Scripted clip (Animator), written on top of the base.
        ///   3) ADS alignment, lerping toward the target pose while IsAiming.
        ///   4) Procedural offset (idle/bobbing), placed ABOVE all other
        ///      layers. Scripted and procedural motion therefore run
        ///      simultaneously without replacing or interrupting each other.
        /// </summary>
        private void LateUpdate()
        {
            if (!isEquipped || weaponData == null) return;

            if (!basePoseInitialized) CaptureBasePose();

            // UI open: freeze the weapon at its base pose (no sway/bob/ADS);
            // otherwise the foreground weapon drifts and the view "floats".
            if (PlayerControlGate.IsBlocked)
            {
                lastWasAiming = false;
                lastAppliedSwayPosition = Vector3.zero;
                lastAppliedSwayRotation = Quaternion.identity;
                transform.localPosition = baseLocalPosition;
                transform.localRotation = baseLocalRotation;
                return;
            }

            // 3) ADS: lerp from the BASE pose to the target pose (not
            //    from the current value, which would bake the procedural
            //    offset into the ADS pose).
            if (IsAiming)
            {
                ComputeADSTarget(out Vector3 targetPos, out Quaternion targetRot, out bool alignRotation);
                float lerp = 1f - Mathf.Exp(-adsPositionLerpSpeed * Time.deltaTime);
                lastAppliedAdsPosition = Vector3.Lerp(lastAppliedAdsPosition, targetPos, lerp);
                lastAppliedAdsRotation = Quaternion.Slerp(lastAppliedAdsRotation, targetRot, lerp);
                if (!alignRotation) lastAppliedAdsRotation = baseLocalRotation;
                lastWasAiming = true;
            }
            else if (lastWasAiming)
            {
                // Leaving ADS: lerp from the last target pose back
                // to the base pose (no jump).
                float lerp = 1f - Mathf.Exp(-adsPositionLerpSpeed * Time.deltaTime);
                lastAppliedAdsPosition = Vector3.Lerp(lastAppliedAdsPosition, baseLocalPosition, lerp);
                lastAppliedAdsRotation = Quaternion.Slerp(lastAppliedAdsRotation, baseLocalRotation, lerp);
                if (Vector3.SqrMagnitude(lastAppliedAdsPosition - baseLocalPosition) < 1e-8f &&
                    Quaternion.Angle(lastAppliedAdsRotation, baseLocalRotation) < 0.01f)
                {
                    lastWasAiming = false;
                }
            }
            else
            {
                lastAppliedAdsPosition = baseLocalPosition;
                lastAppliedAdsRotation = baseLocalRotation;
            }

            // 4) Recalculate the procedural offset.
            ApplyProceduralAnimation();
            Vector3 swayPos = appliedProceduralPosition;
            Quaternion swayRot = appliedProceduralRotation;

            // IMPORTANT - "both at once": if a scripted clip or transition
            // (reload/inspect/fire binding the root) is active, do not overwrite
            // the root with an absolute value, or it would cut through the clip.
            // Instead, apply only the sway difference from the previous frame
            // to the current Animator-written value. The clip remains intact,
            // with sway layered additively on top.
            if (AnimatorScriptedActive())
            {
                transform.localPosition += swayPos - lastAppliedSwayPosition;
                Quaternion swayDelta = swayRot * Quaternion.Inverse(lastAppliedSwayRotation);
                transform.localRotation = transform.localRotation * swayDelta;
            }
            else
            {
                // No scripted clip: the root is at the ADS/base pose, with sway
                // applied absolutely on top. (ADS is the resting pose while aiming.)
                Vector3 rootTargetPos = lastWasAiming || IsAiming ? lastAppliedAdsPosition : baseLocalPosition;
                Quaternion rootTargetRot = lastWasAiming || IsAiming ? lastAppliedAdsRotation : baseLocalRotation;
                transform.localPosition = rootTargetPos + swayPos;
                transform.localRotation = rootTargetRot * swayRot;
            }

            // --- Wall/corner reaction: ALWAYS additive on the composed root.
            // Frontal wall -> move weapon into the lower corner (not upward or toward the face).
            // Left/right corner -> angle the barrel around the edge (blind fire).
            ApplyWallReaction();

            // --- Canted aiming (Key B): tilts the ENTIRE weapon at the WeaponSocket,
            // not on the weapon itself. Socket motion is uncanted, and all
            // procedural/scripted weapon animation (children of the socket) tilts with it,
            // leaving fire animation untouched - only the weapon body rotates sideways
            // (45 degrees) and the laser turns on.
            ApplyCantedAimToSocket();

            // --- Muzzle/aim precision: ...
            // Suppressed while (a) a strong wall/corner reaction rotates the barrel
            // away or around the corner, or (b) canted aiming (B) points the barrel
            // and laser toward the canted target - otherwise the correction would
            // rotate peek/canted barrel aim back toward the screen center.
            bool cantedNow = isCanted && cantedSuppressesMuzzleAlignment;
            if (!cantedNow && (!suppressMuzzleAlignWhenReacting || CurrentWallReaction() < 0.35f))
                ApplyMuzzleAlignment();

            if (Time.time <= fireAimCorrectionUntil)
                ApplyFiringAimPointCorrection();

            lastAppliedSwayPosition = swayPos;
            lastAppliedSwayRotation = swayRot;
        }

        /// <summary> Detects the wall/corner context around the camera and returns a smoothed
        /// per-frame reaction:
        ///   currentForwardTuck  (0..1) - frontal wall: pull weapon into the lower corner.
        ///   currentPeekSign      (-1/+1) - direction of the open side (camera +right).
        ///   currentPeekAmount    (0..1) - corner: angle barrel around the edge.
        /// All probes are filtered by layer (Ignore-Raycast/Layer 2 = own weapon).
        /// </summary>
        private void ComputeWallReaction()
        {
            if (playerCamera == null) playerCamera = Camera.main;
            Transform camT = playerCamera != null ? playerCamera.transform : transform;

            LayerMask mask = wallLayers;
            // Never treat the own weapon layer (Ignore-Raycast = 2) as a wall,
            // preventing self-triggering against the weapon/frame mesh.
            mask &= ~(1 << 2);
            if (mask.value == 0) mask = wallLayers;

            Vector3 f = camT.forward;
            Vector3 r = camT.right;
            Vector3 u = camT.up;

            // Frontal probe: hitFrac 0..1, 1 = full length clear.
            float forwardHitFrac = 1f;
            float forwardHitDistance = wallProbeDistance;
            if (mask.value != 0 && Physics.SphereCast(camT.position, wallProbeRadius, f,
                                   out RaycastHit hitFwd, wallProbeDistance, mask, QueryTriggerInteraction.Ignore))
            {
                forwardHitFrac = Mathf.Clamp01(hitFwd.distance / wallProbeDistance);
                forwardHitDistance = hitFwd.distance;
                currentWallNormal = hitFwd.normal.sqrMagnitude > 0.001f
                    ? hitFwd.normal.normalized
                    : Vector3.zero;
            }
            else
            {
                forwardHitDistance = wallProbeDistance;
                currentWallNormal = Vector3.zero;
            }
            currentForwardHitDistance = forwardHitDistance;

            // Corner probes: diagonally left/front and right/front. When they hit
            // early while the front remains clear, a sharp edge/corner is present.
            float cornerRad = cornerProbeAngle * Mathf.Deg2Rad;
            Vector3 dirL = Vector3.RotateTowards(f, -r, cornerRad, 0f);
            Vector3 dirR = Vector3.RotateTowards(f, r, cornerRad, 0f);
            float sideL = 0f, sideR = 0f;
            if (mask.value != 0 && Physics.SphereCast(camT.position, wallProbeRadius, dirL,
                                   out RaycastHit hitL, wallProbeDistance, mask, QueryTriggerInteraction.Ignore))
                sideL = Mathf.Clamp01(1f - hitL.distance / wallProbeDistance);
            if (mask.value != 0 && Physics.SphereCast(camT.position, wallProbeRadius, dirR,
                                   out RaycastHit hitR, wallProbeDistance, mask, QueryTriggerInteraction.Ignore))
                sideR = Mathf.Clamp01(1f - hitR.distance / wallProbeDistance);

            // Frontal tuck: 0 = clear, 1 = wall very close.
            float fwdTarget = Mathf.Clamp01(1f - forwardHitFrac);

            // Corner only when there is room to look around it (otherwise tuck
            // takes over): room = forwardHitFrac and one side is clearly blocked.
            // The open side is the clear side opposite the edge.
            float room = forwardHitFrac;
            float sideBlocked = Mathf.Max(sideL, sideR);
            bool isCorner = useCornerPeek && forwardHitFrac > 0.35f && sideBlocked > 0.5f;
            float corrAmount = isCorner ? Mathf.Clamp01((sideBlocked - 0.5f) * 2f) * room : 0f;
            // +1 = angle barrel toward camera-right (open side right), -1 left.
            float corrSign = (sideL >= sideR) ? 1f : -1f;
            if (sideL <= 0.001f && sideR <= 0.001f) corrSign = 1f;

            currentForwardTuck = Mathf.Lerp(currentForwardTuck, fwdTarget, Time.deltaTime * wallReactionSmooth);
            currentPeekAmount = Mathf.Lerp(currentPeekAmount, corrAmount, Time.deltaTime * wallReactionSmooth);
            currentPeekSign = Mathf.Lerp(currentPeekSign, corrSign, Mathf.Clamp01(Time.deltaTime * wallReactionSmooth));
            float pullbackTarget = useWallReaction
                ? Mathf.Clamp(wallClearanceDistance - forwardHitDistance, 0f, maxWallPullback)
                : 0f;
            currentWallPullback = Mathf.Lerp(currentWallPullback, pullbackTarget,
                1f - Mathf.Exp(-wallReactionSmooth * Time.deltaTime));

            if (!useWallReaction) currentForwardTuck = 0f;
            if (!useCornerPeek) currentPeekAmount = 0f;
        }

        /// <summary> Overall reaction strength (0..1) for suppressing barrel-to-crosshair
        /// correction: the stronger the weapon turns around a corner or out of the way,
        /// the more firmly the barrel must keep pointing there. </summary>
        private float CurrentWallReaction() => Mathf.Max(currentForwardTuck, currentPeekAmount);

        /// <summary> Applies the wall/corner reaction additively and in a simplified way
        /// after the sway pose:
        ///  - Frontal wall: move weapon into the LOWER corner and tilt the barrel
        ///    down/sideways (never toward the face or through the wall).
        ///  - Left/right corner: move weapon toward the open side and angle the barrel
        ///    around the edge -> blind firing around the corner.
        /// Stability (no chaotic rotation):
        ///  - Starts from freshly composed localPosition/localRotation every frame
        ///    (root*sway). A single camera-space offset (pitch + yaw) is applied,
        ///    with no cumulative FromToRotation or oscillation.
        ///  - Side choice (+1 = open side right) is hysteresis-locked: once the
        ///    reaction activates, the side remains fixed until it fully fades,
        ///    preventing frame-to-frame left/right flicker from swinging the barrel. </summary>
        private void ApplyWallReaction()
        {
            ComputeWallReaction();

            // One-shot clips own the weapon root and must also own the socket's
            // wall/corner offset for their duration. Mixing reload/fire/inspect
            // animation writes with frame-by-frame wall transforms causes visible
            // jitter, especially on weapons with unusual imported model frames.
            if (AnimatorScriptedActive())
            {
                wallSocketLocalOffset = Vector3.zero;
                wallSocketRotation = Quaternion.identity;
                currentForwardTuck = Mathf.MoveTowards(currentForwardTuck, 0f, wallReactionSmooth * Time.deltaTime);
                currentPeekAmount = Mathf.MoveTowards(currentPeekAmount, 0f, wallReactionSmooth * Time.deltaTime);
                ApplyWallSocketOffset();
                return;
            }
            float tuck = currentForwardTuck;
            float peek = currentPeekAmount;
            float react = Mathf.Max(tuck, peek);

            // Let the reaction fade; release side lock only after it disappears
            // so the barrel does not swing backward before reaching the rest position.
            if (react <= 0.001f)
            {
                if (sideLocked)
                {
                    sideLocked = false;
                    currentPeekSign = 0f; // neutral center for the next corner
                }
                wallSocketLocalOffset = Vector3.zero;
                wallSocketRotation = Quaternion.identity;
                ApplyWallSocketOffset();
                return;
            }

            Transform camT = playerCamera != null ? playerCamera.transform : transform;
            Vector3 camRight = camT.right;
            Vector3 camDown = -camT.up;

            // ---- Hysteresis: freeze the side once the reaction is clearly active.
            if (!sideLocked && react > 0.35f)
            {
                lockedPeekSign = (currentPeekSign >= 0f) ? 1f : -1f;
                sideLocked = true;
            }
            float sign = sideLocked ? lockedPeekSign : ((currentPeekSign >= 0f) ? 1f : -1f);

            // Wall/corner pose is socket-local and never rotates the weapon root.
            // This keeps reload/fire/inspect clips intact and prevents wall, canted,
            // and procedural animation layers from writing the same transform.
            wallSocketRotation = Quaternion.Euler(
                -Mathf.Clamp01(peek) * peekTiltAmount * 6f,
                Mathf.Clamp01(peek) * peekTiltAmount * 40f * sign,
                0f);

            ResolveWeaponSocket();
            if (weaponSocket != null && weaponSocket.parent != null)
            {
                Vector3 socketDown = weaponSocket.parent.InverseTransformDirection(camDown);
                Vector3 socketRight = weaponSocket.parent.InverseTransformDirection(camRight);
                Vector3 socketOffset = socketDown * (tuck * tuckDownAmount + peek * tuckDownAmount * 0.3f);
                socketOffset += socketRight * ((tuck * tuckSideAmount * 0.5f + peek * peekSideAmount) * sign);

                wallSocketLocalOffset = socketOffset;
            }

            ApplyWallSocketOffset();
        }

        private void ApplyWallSocketOffset()
        {
            ResolveWeaponSocket();
            if (weaponSocket == null || weaponSocket.parent == null) return;

            Transform camT = playerCamera != null ? playerCamera.transform : null;
            Vector3 worldOffset = camT != null ? -camT.forward * currentWallPullback : Vector3.zero;

            // Extremely close walls may begin inside the probe sphere. Use the
            // surface normal as an additional separation vector, not a socket rotation,
            // so the weapon cannot continuously pitch toward the player's face.
            if (currentWallNormal.sqrMagnitude > 0.001f)
            {
                float normalSeparation = Mathf.Clamp01((wallClearanceDistance - currentForwardHitDistance) / Mathf.Max(0.001f, wallClearanceDistance));
                worldOffset += currentWallNormal * (normalSeparation * maxWallPullback * 0.75f);
            }

            // Direct MuzzlePoint collision is authoritative. This is checked separately
            // from camera probes so an over/under-rotated socket cannot put the barrel
            // inside a wall. Push the socket away from the closest wall surface.
            if (muzzlePoint != null)
            {
                int hitCount = Physics.OverlapSphereNonAlloc(muzzlePoint.position, muzzleWallRadius,
                    muzzleCollisionBuffer, wallLayers, QueryTriggerInteraction.Ignore);

                Vector3 muzzlePush = Vector3.zero;
                for (int i = 0; i < hitCount; i++)
                {
                    Collider collider = muzzleCollisionBuffer[i];
                    if (collider == null || collider.transform.root == transform.root) continue;

                    // Collider.ClosestPoint is limited to box/sphere/capsule and
                    // convex mesh colliders. Terrain, Wheel, and CharacterController
                    // colliders must use their bounds/raycast surface instead.
                    Vector3 closest;
                    if (collider is BoxCollider || collider is SphereCollider || collider is CapsuleCollider)
                    {
                        closest = collider.ClosestPoint(muzzlePoint.position);
                    }
                    else if (collider is MeshCollider meshCollider && meshCollider.convex)
                    {
                        closest = meshCollider.ClosestPoint(muzzlePoint.position);
                    }
                    else
                    {
                        // Use the closest point on the axis-aligned bounds as a
                        // conservative surface approximation for unsupported types.
                        closest = collider.bounds.ClosestPoint(muzzlePoint.position);
                    }

                    Vector3 away = muzzlePoint.position - closest;
                    float distance = away.magnitude;
                    if (distance <= muzzleWallRadius)
                    {
                        Vector3 direction = distance > 0.001f
                            ? away / distance
                            : (camT != null ? -camT.forward : -transform.forward);
                        muzzlePush += direction * (muzzleWallRadius - distance + muzzleWallPullback * 0.25f);
                    }
                }

                if (muzzlePush.sqrMagnitude > 0.0001f)
                    worldOffset += Vector3.ClampMagnitude(muzzlePush, muzzleWallPullback);
            }

            worldOffset = Vector3.ClampMagnitude(worldOffset, maxWallPullback);
            weaponSocket.localPosition = socketBaseLocalPosition + wallSocketLocalOffset
                + weaponSocket.parent.InverseTransformVector(worldOffset);
        }

        private void ApplyFiringAimPointCorrection()
        {
            if (!keepAimPointAlignedDuringFire || playerCamera == null) return;
            ResolveWeaponSocket();
            if (weaponSocket == null) return;

            Transform aimPoint = ResolveSightAimPoint();
            if (aimPoint == null) return;

            Ray centerRay = playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Vector3 toAimPoint = aimPoint.position - centerRay.origin;
            float depth = Vector3.Dot(toAimPoint, centerRay.direction);
            if (depth <= 0f) return;

            Vector3 pointOnSightLine = centerRay.origin + centerRay.direction * depth;
            Vector3 correction = Vector3.ProjectOnPlane(pointOnSightLine - aimPoint.position, centerRay.direction);
            correction = Vector3.ClampMagnitude(correction, maxFireAimCorrection);
            weaponSocket.position += correction;
        }

        // ====================================================================
        //  MUZZLE/AIM PRECISION  (Barrel-to-Crosshair)
        //
        //  Idea: the weapon sits below and offset from the camera. If shots came
        //  from the camera, they would hit the screen center, but they come from
        //  MuzzlePoint (the barrel). The camera-to-muzzle vector differs from
        //  the view direction, so without correction the impact would remain
        //  offset sideways/vertically (parallax). This system solves that by:
        //    1. calculating the target through the camera view ray
        //       (screen center => wall point or muzzleAlignDistance),
        //    2. rotating the weapon around a hold point (rear sight/optic ADS point)
        //       so the barrel (muzzleForwardLocalAxis at MuzzlePoint) aims exactly
        //       at that target.
        //  Then firing from the barrel hits the screen center exactly.
        // ====================================================================
        /// <summary> Camera screen-center target point: the point aimed at by
        /// the center of the reticle. </summary>
        private Vector3 ComputeScreenAimPoint()
        {
            if (playerCamera == null) playerCamera = Camera.main;

            if (playerCamera == null)
            {
                return transform.position + transform.forward * muzzleAlignDistance;
            }

            Transform camT = playerCamera.transform;
            Vector3 rayOrigin = camT.position;
            Vector3 rayDir = camT.forward;

            // Reticle point: either a wall/object within range or the point exactly
            // muzzleAlignDistance along the view ray.
            Vector3 aimPoint;
            if (Physics.Raycast(rayOrigin, rayDir, out RaycastHit hit, muzzleAlignDistance, aimTargetLayers,
                                QueryTriggerInteraction.Ignore))
                aimPoint = hit.point;
            else
                aimPoint = rayOrigin + rayDir * muzzleAlignDistance;

            return aimPoint;
        }

        /// <summary> Current barrel direction in world space along the sight line
        /// of the model root. </summary>
        private Vector3 GetMuzzleBarrelAxis()
        {
            // Barrel direction = sight line of the model root (sightForwardAxis) - the
            // SAME convention also used by ADS alignment (ComputeSightAligned).
            // MuzzlePoint is only an anchor at the barrel tip; its own local coordinate
            // system does NOT necessarily follow the +Y model convention (it deviates
            // on the AKM and previously rotated the weapon wrong during hip fire).
            // A separate muzzle configuration is therefore unreliable; the axis comes
            // from the model root.
            Transform frame = modelRoot != null ? modelRoot : ResolveModelRootFromGeometry();
            if (frame != null)
            {
                Vector3 forward = frame.TransformDirection(sightForwardAxis);
                if (forward.sqrMagnitude > 1e-6f) return forward.normalized;
            }
            // Fallback: muzzle-frame setting (only if no model root is available).
            if (muzzlePoint != null)
                return muzzlePoint.TransformDirection(muzzleForwardLocalAxis).normalized;
            return transform.forward;
        }

        /// <summary> Rotates the weapon additively so the barrel (MuzzlePoint) points exactly
        /// at the screen-center target. Residual parallax is smoothly corrected
        /// around the hold point (rear sight/optic). </summary>
        private void ApplyMuzzleAlignment()
        {
            if (!enableMuzzleAlignment) return;
            // ONLY for hip fire (not aiming): ADS sights/optics already point
            // the barrel at the screen center, and extra correction would distort
            // the already exact ADS pose. This feature therefore applies only
            // to hip-fire shots.
            if (IsAiming) return;
            if (muzzlePoint == null) return;
            // Do not correct during scripted clips (reload/inspect/fire), otherwise
            // the absolute animation pose would be cut through and accumulate.
            if (AnimatorScriptedActive()) return;

            Vector3 aimPoint = ComputeScreenAimPoint();

            Vector3 barrel = GetMuzzleBarrelAxis();
            Vector3 mz = muzzlePoint.position;
            Vector3 toTarget = aimPoint - mz;
            if (toTarget.sqrMagnitude < 0.0001f) return;

            Vector3 desiredDir = toTarget.normalized;

            // An imported-model frame can be wrong by 180 degrees. Never snap the
            // complete weapon over a full reversal; such a frame mismatch is better
            // left to hip-fire than visually shaking in every frame.
            float fullAxisAngle = Vector3.Angle(barrel, desiredDir);
            if (fullAxisAngle > 120f) return;

            // Limit the rotated angle? 0 = unlimited.
            float angle = Vector3.Angle(barrel, desiredDir);
            if (muzzleAlignMaxAngle > 0f && angle > muzzleAlignMaxAngle)
            {
                // Clamp to the limit: blend toward the target direction;
                // follow. For full screen-center precision, typically 0 = off.
                desiredDir = Vector3.Slerp(barrel, desiredDir, muzzleAlignMaxAngle / Mathf.Max(angle, 0.001f)).normalized;
            }

            // Target rotation (world space): moves the barrel from 'barrel' to 'desiredDir'.
            Quaternion desiredDelta;
            if (angle < 0.0001f) desiredDelta = Quaternion.identity;
            else desiredDelta = Quaternion.FromToRotation(barrel, desiredDir);

            // Rotate around the MUZZLE POINT (not around the rear sight/optic). This keeps
            // MuzzlePoint fixed, so the target vector (aimPoint - muzzle) remains invariant.
            // FromToRotation points the barrel exactly at the target in one step
            // (residual parallax = 0, no floating residual error from pivoting around another hold point).
            Transform parent = transform.parent;
            Vector3 pivotWorld = mz;
            // Current world pose of the root.
            Vector3 rootWorldPos = transform.position;
            Quaternion rootWorldRot = transform.rotation;

            // strength: damp it visibly through the 0..1 configuration (default 1 = exact).
            Quaternion delta = Quaternion.Slerp(Quaternion.identity, desiredDelta, muzzleAlignStrength);

            // New world rotation around the pivot:
            Vector3 newPos = pivotWorld + delta * (rootWorldPos - pivotWorld);
            Quaternion newRot = delta * rootWorldRot;

            // Transform back into the parent’s local coordinate system.
            if (parent != null)
            {
                transform.localPosition = Quaternion.Inverse(parent.rotation) * (newPos - parent.position);
                transform.localRotation = Quaternion.Inverse(parent.rotation) * newRot;
            }
            else
            {
                transform.position = newPos;
                transform.rotation = newRot;
            }
        }

        #region Canted Aiming (Sideways-Tilted Weapon via WeaponSocket)

        private void ResolveWeaponSocket()
        {
            Transform candidate = weaponSocket != null ? weaponSocket : transform.parent;
            if (candidate == null) return;

            if (cachedWeaponSocket != candidate)
            {
                cachedWeaponSocket = candidate;
                weaponSocket = candidate;
                socketBaseLocalPosition = candidate.localPosition;
                socketBaseLocalRotation = candidate.localRotation;
            }
        }

        /// <summary> B is pressed: tilt the entire weapon 45 degrees sideways at the
        /// WeaponSocket and enable the laser, if present, for sideways aiming/fire. </summary>
        private void OnCantedStarted()
        {
            ResolveWeaponSocket();
            LaserAttachmentController laser = GetActiveLaser();
            if (laser != null)
            {
                laserWasOnBeforeCant = laser.IsOn;
                laser.SetLaserEnabled(true);
            }
        }

        /// <summary> B released: return the weapon to its resting tilt and restore
        /// the laser to its pre-cant state. </summary>
        private void OnCantedEnded()
        {
            LaserAttachmentController laser = GetActiveLaser();
            if (laser != null)
            {
                laser.SetLaserEnabled(laserWasOnBeforeCant);
                laserWasOnBeforeCant = false;
            }
        }

        private LaserAttachmentController GetActiveLaser()
        {
            if (attachments != null) return attachments.GetActiveLaser();
            return null;
        }

        /// <summary> Applies the canted tilt to the WeaponSocket (not the weapon itself).
        /// currentCantAmount (0..1) is exponentially smoothed for soft canting and
        /// return motion. Rotation occurs around the socket's local forward axis
        /// (camera forward), so the weapon tilts sideways without changing view direction. </summary>
        private void ApplyCantedAimToSocket()
        {
            if (weaponSocket == null) ResolveWeaponSocket();
            if (weaponSocket == null) return;

            // Preserve the active clip's pose instead of moving the socket while
            // reload/fire/inspect animation owns the weapon hierarchy.
            if (AnimatorScriptedActive()) return;

            float targetAmount = isCanted ? 1f : 0f;
            // Exponential smoothing is frame-independent and avoids overshoot.
            float step = 1f - Mathf.Exp(-cantedAimSmooth * Time.deltaTime);
            currentCantAmount = Mathf.MoveTowards(currentCantAmount, targetAmount, step);
            if (Mathf.Approximately(currentCantAmount, 0f) && !isCanted) currentCantAmount = 0f;

            // Socket resting tilt (usually identity) plus the 45-degree canted roll.
            // IMPORTANT - tilt axis: because WeaponRoot conventionally uses "+Y = barrel/forward"
            // (sightForwardAxis = Vector3.up) and WeaponRoot is identity beneath the socket,
            // the socket-local +Y axis points along the barrel (= model forward).
            // Canted roll MUST rotate around this barrel axis (socket-local +Y), so the
            // weapon tilts sideways and the sights rotate sideways. Rotation around +Z
            // (= model up/camera aim axis at identity) would instead pitch the muzzle up/down.
            Quaternion cantRotation = Quaternion.AngleAxis(currentCantAmount * cantedAimAngleDegrees, Vector3.up);
            // Compose canted roll and wall/corner pitch-yaw in the socket only.
            weaponSocket.localRotation = socketBaseLocalRotation * cantRotation * wallSocketRotation;
        }

        #endregion

        /// <summary> Automatic self-test: over ~120 frames, checks whether
        /// Barrel ray (muzzle -> target) and the screen-center ray end at the same
        /// points, and logs the angular error. Only with
        /// enableMuzzleAccuracySelfTest aktiv. </summary>
        private System.Collections.IEnumerator MuzzleAccuracySelfTest()
        {
            int frames = 200;
            float worstErrorDeg = 0f;
            float crosshairMissMeters = 0f;
            string lastLog = "";

            for (int f = 0; f < frames; f++)
            {
                yield return null; // wait one frame (pose composition is complete)

                if (muzzlePoint == null || playerCamera == null)
                {
                    playerCamera = playerCamera == null ? Camera.main : playerCamera;
                    if (muzzlePoint == null) continue;
                }

                Vector3 aimPoint = ComputeScreenAimPoint();
                Vector3 barrel = GetMuzzleBarrelAxis();
                Vector3 mz = muzzlePoint.position;
                Vector3 toTarget = aimPoint - mz;
                if (toTarget.sqrMagnitude < 0.0001f) continue;

                float err = Vector3.Angle(barrel, toTarget.normalized);
                // Distance by which the impact would miss the target:
                float miss = Mathf.Tan(err * Mathf.Deg2Rad) * Vector3.Distance(mz, aimPoint);

                if (err > worstErrorDeg) worstErrorDeg = err;
                if (miss > crosshairMissMeters) crosshairMissMeters = miss;

                // Log only every 20 frames to avoid console spam.
                if (f % 20 == 0)
                    lastLog = $"[SelfTest] Frame {f}: Angular error {err:F4}° (offset at target: {miss * 100f:F2} cm)";
            }

            UnityEngine.Debug.Log($"[MuzzleAlign-SelfTest] COMPLETE. Worst angular error {worstErrorDeg:F5}°; " +
                                  $"Worst offset at target {crosshairMissMeters * 100f:F2} cm.\n" +
                                  $"IDEAL: < ~0.05° or < 1 cm at 30 m.\nLast line: {lastLog}");
            enableMuzzleAccuracySelfTest = false;
        }

        /// <summary>
        /// Determines whether the Animator is currently playing a scripted clip
        /// (reload, inspect, fire, etc.) that moves the root and must not be
        /// overwritten by the procedural absolute value.
        /// A running idle loop does not count as a clip.
        /// </summary>
        private bool AnimatorScriptedActive()
        {
            if (animator == null) return false;
            for (int layer = 0; layer < animator.layerCount; layer++)
            {
                if (animator.IsInTransition(layer)) return true;
                var info = animator.GetCurrentAnimatorStateInfo(layer);
                // normalizedTime between ~0 and 1 means the state is playing
                // a one-shot clip (reload/inspect). An idle loop continually
                // resets near 0; this threshold filters out most of it.
                if (info.normalizedTime > 0.05f && info.normalizedTime < 0.95f) return true;
            }
            return false;
        }

        /// <summary>
        /// Calculates the procedural offset pose (idle/bobbing) WITHOUT writing it
        /// directly to the root. The result is stored in appliedProcedural*
        /// and applied on top of the remaining layers in LateUpdate.
        /// </summary>
        private void ApplyProceduralAnimation()
        {
            var profile = ActiveAnimationProfile;
            if (profile == null)
            {
                appliedProceduralPosition = Vector3.zero;
                appliedProceduralRotation = Quaternion.identity;
                return;
            }

            proceduralTime += Time.deltaTime;
            float speed = movementController != null ? movementController.CurrentSpeed : 0f;
            float movement = Mathf.Clamp01(speed / 4.5f);
            float phase = proceduralTime * Mathf.PI * 2f * profile.weaponMotionFrequency;
            float adsFactor = IsAiming ? 1f - profile.adsMotionDampening : 1f;

            Vector3 idlePosition = new Vector3(
                Mathf.Sin(phase * 0.5f) * profile.weaponIdlePosition.x,
                Mathf.Sin(phase) * profile.weaponIdlePosition.y,
                Mathf.Cos(phase * 0.5f) * profile.weaponIdlePosition.z);
            Vector3 movementPosition = new Vector3(
                Mathf.Sin(phase) * profile.weaponMovementPosition.x,
                Mathf.Abs(Mathf.Sin(phase)) * profile.weaponMovementPosition.y,
                Mathf.Cos(phase) * profile.weaponMovementPosition.z) * movement;

            Vector3 idleRotation = new Vector3(
                Mathf.Sin(phase * 0.5f) * profile.weaponIdleRotation.x,
                Mathf.Sin(phase * 0.35f) * profile.weaponIdleRotation.y,
                Mathf.Cos(phase * 0.5f) * profile.weaponIdleRotation.z);
            Vector3 movementRotation = new Vector3(
                Mathf.Sin(phase) * profile.weaponMovementRotation.x,
                0f,
                Mathf.Cos(phase) * profile.weaponMovementRotation.z) * movement;

            appliedProceduralPosition = (idlePosition + movementPosition) * adsFactor;
            appliedProceduralRotation = Quaternion.Euler((idleRotation + movementRotation) * adsFactor);

            // A scripted clip is running (for example, reload) or the Animator is
            // in a transition: damp the offset so the clip remains visible -
            // but NEVER replaces the clip. Both continue to run simultaneously.
            if (applyProceduralOnTopOfScriptedClip && AnimatorScriptedActive())
            {
                appliedProceduralPosition *= proceduralScaleDuringScriptedClip;
                appliedProceduralRotation = Quaternion.Slerp(Quaternion.identity, appliedProceduralRotation, proceduralScaleDuringScriptedClip);
            }

            // NO direct writes to the root anymore - LateUpdate performs that
            // so the offset remains above the ADS/base layer.
        }

        private bool IsBlindFiring => playerLean != null && playerLean.IsLeaning && !IsAiming;

        private void HandleAimInput()
        {
            IsAiming =
                WadInputSystem.Instance.aim_btn_reference.action.IsPressed() &&
                !isReloading &&
                !InventoryUIController.IsOpen;
            if (movementController != null)
            {
                movementController.isAiming = IsAiming;
            }

            if (animator != null && !string.IsNullOrEmpty(isAimingBoolParam))
            {
                animator.SetBool(isAimingBoolParam, IsAiming);
            }

            if (playerCamera != null)
            {
                float baseFOV = attachments != null && attachments.GetADSFOVOverride() > 0f
                    ? attachments.GetADSFOVOverride() : weaponData.adsFOV;
                float targetFOV = IsAiming ? baseFOV : hipFOV;

                float adsSpeedMult = attachments != null ? attachments.GetADSSpeedMultiplier() : 1f;
                playerCamera.fieldOfView = Mathf.Lerp(playerCamera.fieldOfView, targetFOV,
                    Time.deltaTime * weaponData.adsTransitionSpeed * adsSpeedMult);

                // Reduce the near-clipping plane while aiming so nearby
                // optics/weapons are never clipped. Hip fire restores the base value.
                // Write only when the value changes,
                // to avoid unnecessary camera invalidation.
                float desiredNearClip = IsAiming ? safeNearClipPlane : hipNearClipPlane;
                if (!Mathf.Approximately(playerCamera.nearClipPlane, desiredNearClip))
                {
                    playerCamera.nearClipPlane = desiredNearClip;
                    lastAppliedNearClip = desiredNearClip;
                }
            }
        }

        /// <summary>
        /// Calculates the ADS target pose relative to the BASE pose (not the
        /// current pose), preventing the procedural offset from baking into
        /// the target pose. Does NOT write to the root.
        /// </summary>
        private void ComputeADSTarget(out Vector3 targetLocalPosition, out Quaternion targetLocalRotation, out bool alignRotation)
        {
            targetLocalPosition = baseLocalPosition;
            targetLocalRotation = baseLocalRotation;
            alignRotation = alignRotationOnADS;

            if (playerCamera == null || transform.parent == null) return;

            Transform opticAimPoint = attachments != null ? attachments.GetOpticAimPoint() : null;
            Transform aimPoint = opticAimPoint;
            Transform opticCenterline = null;

            if (opticAimPoint != null && autoCenterOpticLaterally)
            {
                opticCenterline = attachments.GetOpticVisualRoot();
            }

            if (aimPoint == null) aimPoint = ResolveSightAimPoint();

            if (IsAiming && aimPoint != null)
            {
                Vector3 originalLocalPos = transform.localPosition;
                Quaternion originalLocalRot = transform.localRotation;

                // First determine the target rotation and temporarily apply it for
                // position calculation, since the aim-point position depends on weapon rotation.
                if (alignRotation)
                {
                    targetLocalRotation = ComputeSightAlignedLocalRotation();
                    transform.localRotation = targetLocalRotation;
                }

                transform.localPosition = baseLocalPosition;

                Vector3 aimWorldPosition = aimPoint.position;

                if (opticCenterline != null)
                {
                    // Correct only the lateral component (depth = eye distance and height remain as configured).
                    Vector3 right = transform.right;
                    aimWorldPosition += right * Vector3.Dot(opticCenterline.position - aimWorldPosition, right);
                }

                Vector3 worldOffsetNeeded = playerCamera.transform.position - aimWorldPosition;
                Vector3 localOffsetNeeded = transform.parent.InverseTransformVector(worldOffsetNeeded);

                transform.localPosition = originalLocalPos;
                transform.localRotation = originalLocalRot;
                targetLocalPosition = localOffsetNeeded;
            }
        }

        /// <summary>
        /// Local rotation (relative to WeaponSocket) where the weapon sight axis and up axis
        /// match the camera forward/up axes exactly.
        /// </summary>
        private Quaternion ComputeSightAlignedLocalRotation()
        {
            Transform frame = modelRoot != null ? modelRoot : ResolveModelRootFromGeometry();

            Vector3 forward = frame.TransformDirection(sightForwardAxis);
            Vector3 up = frame.TransformDirection(sightUpAxis);

            if (forward.sqrMagnitude < 1e-6f || up.sqrMagnitude < 1e-6f || Mathf.Abs(Vector3.Dot(forward.normalized, up.normalized)) > 0.999f)
            {
                return transform.localRotation; // invalid axis configuration: change nothing
            }

            Quaternion modelFrame = Quaternion.LookRotation(forward, up);
            Quaternion cameraFrame = Quaternion.LookRotation(playerCamera.transform.forward, playerCamera.transform.up);

            Quaternion targetWorld = cameraFrame * Quaternion.Inverse(modelFrame) * transform.rotation;
            return Quaternion.Inverse(transform.parent.rotation) * targetWorld;
        }

        /// <summary>
        /// If 'modelRoot' was not assigned in the Inspector (for example, on the G3),
        /// derive the weapon-specific axis frame from the geometry so the sight axis
        /// still aligns with the camera. The aim point (sight) is used as the reference,
        /// otherwise the root itself.
        /// </summary>
        private Transform ResolveModelRootFromGeometry()
        {
            // The real model root is a child of this container (the root carrying
            // actual mesh orientation). If it cannot be identified, keep the container itself.
            Transform aimPoint = ResolveSightAimPoint();

            if (aimPoint != null)
            {
                Transform parentModel = aimPoint.parent;
                if (parentModel != null) return parentModel;
            }

            return transform;
        }

        private Transform ResolveSightAimPoint()
        {
            Transform opticAimPoint = attachments != null ? attachments.GetOpticAimPoint() : null;
            if (opticAimPoint != null) return opticAimPoint;
            if (defaultIronSightAimPoint != null) return defaultIronSightAimPoint;

            if (!searchedForIronSightAimPoint)
            {
                searchedForIronSightAimPoint = true;
                Transform[] descendants = GetComponentsInChildren<Transform>(true);
                foreach (Transform child in descendants)
                {
                    if (child != transform && child.name == "IronSightAimPoint")
                    {
                        cachedIronSightAimPoint = child;
                        break;
                    }
                }
            }

            return cachedIronSightAimPoint;
        }

        private void HandleFireInput()
        {
            if (!Application.isFocused) return;
            if (InventoryUIController.IsOpen) return; // do not fire while the inventory is open

            bool wantsToFire = weaponData.fireMode == FireMode.FullAuto
                ? WadInputSystem.Instance.fire_btn_reference.action.IsPressed()
                : WadInputSystem.Instance.aim_btn_reference.action.WasPressedThisFrame();

            // MouseButton.Forward;
            // KeyCode.A;

            if (!wantsToFire) return;
            TryFire();
        }

        private void HandleReloadInput()
        {
            if (InventoryUIController.IsOpen) return;

            if (WadInputSystem.Instance.reload_btn_reference.action.WasPressedThisFrame() && !isReloading)
            {
                TryReload();
            }
        }

        private void HandleBoltActionInput()
        {
            if (weaponData.fireMode != FireMode.BoltAction) return;

            if (!isReloading && !isChamberedRoundReady && Input.GetKeyDown(boltCycleKey))
            {
                StartCoroutine(CycleBoltRoutine());
            }
        }

        private void HandleInspectInput()
        {
            if (WadInputSystem.Instance.inspect_btn_reference.action.WasPressedThisFrame() &&
                animator != null &&
                !string.IsNullOrEmpty(inspectAnimTrigger))
            {
                animator.SetTrigger(inspectAnimTrigger);
            }
        }

        private void HandleCantedAimInput()
        {
            if (weaponData == null) return;
            // Do not switch during reload or another interruption,
            // preventing the cant pose from colliding with reload animation.
            if (isReloading) return;

            bool wantsCant = Input.GetKey(cantedAimKey);
            if (wantsCant != cantedInputHeld)
            {
                cantedInputHeld = wantsCant;
                if (wantsCant != isCanted)
                {
                    isCanted = wantsCant;
                    if (isCanted) OnCantedStarted();
                    else OnCantedEnded();
                }
            }
        }

        private bool TryPlayRandomAnimation(System.Collections.Generic.List<AnimationClip> clips)
        {
            if (animator == null || clips == null || clips.Count == 0) return false;

            int firstIndex = Random.Range(0, clips.Count);
            for (int i = 0; i < clips.Count; i++)
            {
                AnimationClip clip = clips[(firstIndex + i) % clips.Count];
                if (clip == null) continue;

                int stateHash = Animator.StringToHash(clip.name);
                if (!animator.HasState(0, stateHash)) continue;

                animator.Play(stateHash, 0, 0f);
                return true;
            }

            return false;
        }

        public void TryFire()
        {
            if (isReloading) return;
            if (weaponData.fireMode == FireMode.BoltAction && !isChamberedRoundReady) return;
            if (Time.time - lastFireTime < weaponData.SecondsBetweenShots) return;

            if (loadedMagazine == null || loadedMagazine.IsEmpty)
            {
                PlayDryFireSound();
                return;
            }

            if (loadedMagazine.ammoType == null)
            {
                Debug.LogWarning($"[WeaponController:{gameObject.name}] The loaded magazine has no 'Ammo Type' assigned.");
                PlayDryFireSound();
                return;
            }

            loadedMagazine.TryConsumeRound();
            lastFireTime = Time.time;
            fireAimCorrectionUntil = Time.time + fireAimCorrectionDuration;

            FireRaycast();
            ApplyRecoil();
            NotifyAmmoChanged();
            OnFired?.Invoke();
            GlobalOnFired?.Invoke();
            EnemyNoiseStimulus.Emit(muzzlePoint != null ? muzzlePoint.position : transform.position,
                gunshotNoiseRadius, transform.root);

            if (weaponData.fireMode == FireMode.BoltAction)
            {
                isChamberedRoundReady = false;
            }
        }

        public bool TryFireAt(Vector3 targetPoint, float spreadMultiplier = 1f, float spreadDegreesOverride = -1f)
        {
            if (weaponData == null || !isActiveAndEnabled || isReloading) return false;
            if (weaponData.fireMode == FireMode.BoltAction && !isChamberedRoundReady) return false;
            if (Time.time - lastFireTime < weaponData.SecondsBetweenShots) return false;

            if (loadedMagazine == null || loadedMagazine.IsEmpty)
            {
                PlayDryFireSound();
                TryReload();
                return false;
            }

            if (loadedMagazine.ammoType == null)
            {
                PlayDryFireSound();
                return false;
            }

            Vector3 origin = muzzlePoint != null ? muzzlePoint.position : transform.position;
            if ((targetPoint - origin).sqrMagnitude < 0.0001f) return false;

            loadedMagazine.TryConsumeRound();
            lastFireTime = Time.time;
            fireAimCorrectionUntil = Time.time + fireAimCorrectionDuration;
            FireRaycastAt(origin, targetPoint, spreadMultiplier, spreadDegreesOverride);
            ApplyRecoil(0.2f);
            NotifyAmmoChanged();
            OnFired?.Invoke();
            GlobalOnFired?.Invoke();
            EnemyNoiseStimulus.Emit(origin, gunshotNoiseRadius, transform.root);

            if (weaponData.fireMode == FireMode.BoltAction)
            {
                isChamberedRoundReady = false;
                StartCoroutine(CycleBoltRoutine());
            }

            return true;
        }

        private void FireRaycast()
        {
            if (playerCamera == null) return;

            // SHOTS COME FROM THE BARREL (MuzzlePoint), not from the camera.
            // Muzzle-to-target precision rotates the barrel so it points exactly at
            // point at the screen-center target. We therefore fire from MuzzlePoint
            // this point - the impact is then exactly on the screen center,
            // even when the muzzle is offset from the camera (parallax correction).
            Vector3 origin = muzzlePoint != null ? muzzlePoint.position : transform.position;

            // Canted angle (B): the weapon is tilted sideways. Because cant roll around
            // the barrel axis does NOT change shot direction:
            // if hip-fire barrel-to-crosshair correction is active (default),
            // aim normally at the reticle. Only with
            // cantedSuppressesMuzzleAlignment = true do shots follow the visible
            // barrel/laser axis.
            if (isCanted && cantedSuppressesMuzzleAlignment && muzzlePoint != null)
            {
                Vector3 cantedDir = GetMuzzleBarrelAxis();
                if (cantedDir.sqrMagnitude > 1e-6f)
                {
                    FireRaycastFrom(origin, cantedDir, false, 1f, -1f, skipShooterHit: true);
                    return;
                }
            }

            // Screen-center target through the camera view ray.
            Vector3 aimPoint = ComputeScreenAimPoint();
            Vector3 direction = (aimPoint - origin).normalized;

            // skipShooterHit: ray starts in the barrel (inside the own weapon mesh),
            // so it must NOT hit the own weapon/player. Spread selection remains
            // tied to ignoreShooter='Hip/ADS' semantics (below false -> normal spread).
            FireRaycastFrom(origin, direction, false, 1f, -1f, skipShooterHit: true);
        }

        private void FireRaycastAt(Vector3 origin, Vector3 targetPoint, float spreadMultiplier, float spreadDegreesOverride = -1f)
        {
            FireRaycastFrom(origin, (targetPoint - origin).normalized, true, spreadMultiplier, spreadDegreesOverride);
        }

        private void FireRaycastFrom(Vector3 origin, Vector3 forward, bool ignoreShooter, float spreadMultiplier, float spreadDegreesOverride = -1f, bool skipShooterHit = false)
        {
            if (loadedMagazine == null || loadedMagazine.ammoType == null) return;

            // Direct degree spread override (for AI shooters): when supplied,
            // it determines the actual spread in degrees (hit exact, miss offset),
            // instead of acting only as a multiplier on baseSpreadDegrees.
            float spread;
            if (spreadDegreesOverride >= 0f)
            {
                spread = spreadDegreesOverride;
            }
            else
            {
                spread = !ignoreShooter && IsAiming ? weaponData.adsSpreadDegrees : weaponData.baseSpreadDegrees;
                spread += currentRecoilAccumulated * (ignoreShooter ? 0.03f : 0.3f);

                float attachmentSpreadMult = attachments != null ? attachments.GetSpreadMultiplier() : 1f;
                spread *= attachmentSpreadMult * (ignoreShooter ? Mathf.Max(0f, spreadMultiplier) : 1f);

                if (!ignoreShooter && IsBlindFiring) spread *= blindFireSpreadMultiplier;
            }

            Vector3 direction = ApplySpread(forward, spread);

            Debug.DrawRay(origin, direction * weaponData.maxRange, Color.red, 0.5f);

            Vector3 impactPoint = origin + direction * weaponData.maxRange;
            Collider primaryHitCollider = null;

            bool didHit;
            RaycastHit hit = default;
            if (ignoreShooter || skipShooterHit)
            {
                // skipShooterHit = shot starts at MuzzlePoint (inside the own weapon mesh):
                // skip the own weapon/player so the ray does not immediately
                // hit the barrel/model. Spread selection below remains tied to ignoreShooter
                // (hip/ADS spread intact).
                didHit = RaycastIgnoringShooter(origin, direction, out hit);
                Debug.Log($"did hit: {didHit}");
            }
            else
            {
                didHit = Physics.Raycast(origin, direction, out hit, weaponData.maxRange, hittableLayers,
                    QueryTriggerInteraction.Ignore);
            }

            if (didHit)
            {
                Debug.Log("did hit");
                impactPoint = hit.point;
                primaryHitCollider = hit.collider;
                float distance = hit.distance;
                float falloff = weaponData.damageFalloff.Evaluate(distance);
                float damage = loadedMagazine.ammoType.baseDamage * falloff;

                var damageable = hit.collider.GetComponentInParent<IDamageable>();
                damageable?.ApplyDamage(damage, hit.point, direction);

                if (loadedMagazine.ammoType.impactVFXPrefab != null)
                {
                    GameObject impactVfx = Instantiate(loadedMagazine.ammoType.impactVFXPrefab, hit.point,
                        Quaternion.LookRotation(hit.normal));
                    Destroy(impactVfx, Mathf.Max(0.5f, loadedMagazine.ammoType.impactVFXLifetime));
                }
            }

            if (!ignoreShooter) NotifyNearMisses(origin, direction, weaponData.maxRange, primaryHitCollider);

            if (weaponData.muzzleFlashPrefab != null && muzzlePoint != null)
            {
                GameObject flash = Instantiate(weaponData.muzzleFlashPrefab, muzzlePoint.position, muzzlePoint.rotation, muzzlePoint);
                Destroy(flash, 0.15f);
            }

            if (loadedMagazine.ammoType.tracerPrefab != null && muzzlePoint != null)
            {
                GameObject tracerObj = Instantiate(loadedMagazine.ammoType.tracerPrefab, muzzlePoint.position, Quaternion.identity);
                var tracer = tracerObj.GetComponent<Tracer>();
                if (tracer == null) tracer = tracerObj.AddComponent<Tracer>();
                tracer.Init(muzzlePoint.position, impactPoint, loadedMagazine.ammoType.muzzleVelocity);
            }

            if (audioSource != null && weaponData.fireSound != null)
            {
                audioSource.PlayOneShot(weaponData.fireSound);
            }

            if (casingEjector != null && loadedMagazine.ammoType.casingPrefab != null)
            {
                casingEjector.EjectCasing(loadedMagazine.ammoType.casingPrefab);
            }

            var profile = ActiveAnimationProfile;
            bool animationPlayed = profile != null && TryPlayRandomAnimation(profile.firingAnimations);
            if (!animationPlayed && animator != null)
            {
                string trigger = IsAiming ? fireADSAnimTrigger : fireHipAnimTrigger;
                if (!string.IsNullOrEmpty(trigger)) animator.SetTrigger(trigger);
            }
        }

        private readonly RaycastHit[] shooterRaycastBuffer = new RaycastHit[32];

        private bool RaycastIgnoringShooter(Vector3 origin, Vector3 direction, out RaycastHit closestHit)
        {
            int hitCount = Physics.RaycastNonAlloc(origin, direction, shooterRaycastBuffer, weaponData.maxRange,
                hittableLayers, QueryTriggerInteraction.Ignore);
            float closestDistance = float.PositiveInfinity;
            closestHit = default;
            bool foundHit = false;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit candidate = shooterRaycastBuffer[i];
                if (candidate.collider == null || candidate.collider.transform == tr) continue;
                if (candidate.distance >= closestDistance) continue;

                closestDistance = candidate.distance;
                closestHit = candidate;
                foundHit = true;
            }

            return foundHit;
        }

        // Reused buffers: SphereCastAll allocates a new array per shot (GC spikes during full auto).
        private static readonly RaycastHit[] nearMissBuffer = new RaycastHit[64];
        private static readonly HashSet<EnemyController> nearMissEnemies = new HashSet<EnemyController>();

        private void NotifyNearMisses(Vector3 origin, Vector3 direction, float maxRange, Collider primaryHitCollider)
        {
            int count = Physics.SphereCastNonAlloc(origin, nearMissDetectionRadius, direction, nearMissBuffer,
                maxRange, hittableLayers, QueryTriggerInteraction.Ignore);

            nearMissEnemies.Clear();

            for (int i = 0; i < count; i++)
            {
                Collider col = nearMissBuffer[i].collider;
                if (col == null) continue;
                if (primaryHitCollider != null && col.transform.root == primaryHitCollider.transform.root) continue;

                var enemy = col.GetComponentInParent<EnemyController>();
                if (enemy == null || !nearMissEnemies.Add(enemy)) continue; // one notification per enemy (it may have multiple hitboxes)

                var suppression = enemy.GetComponent<EnemySuppressionController>();
                if (suppression != null) suppression.NotifyNearMiss();
            }
        }

        private Vector3 ApplySpread(Vector3 forward, float spreadDegrees)
        {
            float x = Random.Range(-spreadDegrees, spreadDegrees);
            float y = Random.Range(-spreadDegrees, spreadDegrees);
            Quaternion spreadRotation = Quaternion.Euler(y, x, 0f);
            return spreadRotation * forward;
        }

        private void ApplyRecoil(float recoilScale = 1f)
        {
            float mult = attachments != null ? attachments.GetRecoilMultiplier() : 1f;
            currentRecoilAccumulated = Mathf.Min(maxRecoilAccumulated,
                currentRecoilAccumulated + weaponData.recoilPerShot * mult * Mathf.Max(0f, recoilScale));
        }

        private void RecoverRecoil()
        {
            currentRecoilAccumulated = Mathf.Max(0f,
                currentRecoilAccumulated - weaponData.recoilRecoverySpeed * Time.deltaTime);
        }

        public void TryReload()
        {
            if (isReloading || weaponData == null) return;

            Magazine bestReserve = FindBestReserveMagazine();
            if (bestReserve == null || bestReserve == loadedMagazine) return;

            StartCoroutine(ReloadRoutine(bestReserve));
        }

        private Magazine FindBestReserveMagazine()
        {
            Magazine best = null;
            foreach (var mag in reserveMagazines)
            {
                if (mag == null || mag.IsEmpty) continue;
                if (weaponData != null && !weaponData.AcceptsMagazine(mag.magazineType)) continue;
                if (best == null || mag.currentRounds > best.currentRounds) best = mag;
            }
            return best;
        }

        private IEnumerator ReloadRoutine(Magazine newMagazine)
        {
            isReloading = true;

            if (audioSource != null && weaponData.reloadSound != null)
            {
                audioSource.PlayOneShot(weaponData.reloadSound);
            }

            bool wasEmpty = loadedMagazine == null || loadedMagazine.IsEmpty;
            var profile = ActiveAnimationProfile;
            bool animationPlayed = profile != null && TryPlayRandomAnimation(profile.reloadAnimations);
            if (!animationPlayed && animator != null)
            {
                string trigger = wasEmpty ? emptyReloadAnimTrigger : partialReloadAnimTrigger;
                if (!string.IsNullOrEmpty(trigger)) animator.SetTrigger(trigger);
            }

            // Tie duration to the actual reload time (including magazine multiplier,
            // for example drum magazines) so camera motion and magazine swap
            // finish simultaneously.
            float reloadSeconds = EffectiveReloadSeconds;

            cameraLook?.TriggerReloadAnimation(reloadSeconds);

            yield return new WaitForSeconds(reloadSeconds);

            if (loadedMagazine != null && !loadedMagazine.IsEmpty)
            {
                reserveMagazines.Add(loadedMagazine);
            }

            reserveMagazines.Remove(newMagazine);
            loadedMagazine = newMagazine;

            if (weaponData.requiresChamberAfterReload)
            {
                isChamberedRoundReady = false;
            }

            isReloading = false;
            NotifyAmmoChanged();
        }

        private IEnumerator CycleBoltRoutine()
        {
            isReloading = true;

            if (animator != null && !string.IsNullOrEmpty(boltCycleAnimTrigger))
            {
                animator.SetTrigger(boltCycleAnimTrigger);
            }

            yield return new WaitForSeconds(weaponData.boltActionCycleTime);
            isChamberedRoundReady = true;
            isReloading = false;
        }

        /// <summary> Public so systems such as WorldMagazinePickup can update the HUD after pickup. </summary>
        public void NotifyAmmoChanged()
        {
            int reserveTotal = 0;
            foreach (var mag in reserveMagazines) reserveTotal += mag.currentRounds;
            int current = loadedMagazine != null ? loadedMagazine.currentRounds : 0;
            OnAmmoChanged?.Invoke(current, reserveTotal);
        }

        private void PlayDryFireSound()
        {
            // Without cooldown, full auto with an empty magazine would start
            // another click sound every frame (sound spam).
            if (Time.time - lastDryFireTime < dryFireCooldown) return;
            lastDryFireTime = Time.time;

            if (audioSource != null && weaponData.dryFireSound != null)
            {
                audioSource.PlayOneShot(weaponData.dryFireSound);
            }
        }

        public float GetTotalWeightKg()
        {
            float total = weaponData != null ? weaponData.weightKg : 0f;
            if (loadedMagazine != null) total += loadedMagazine.GetWeightKg();
            foreach (var mag in reserveMagazines) total += mag.GetWeightKg();
            if (attachments != null) total += attachments.GetTotalWeightBonusKg();
            return total;
        }
    }

    public interface IDamageable
    {
        void ApplyDamage(float amount, Vector3 hitPoint, Vector3 hitDirection);
    }
}

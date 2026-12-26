using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using WAD.Core;
using WAD.Enemies;
using WAD.Inventory;
using WAD.Player;
using WAD.Weapons;

namespace WAD.Entities
{
    /// <summary>
    /// Controls the arrival, pickup, and exit flight of a helicopter summoned
    /// by Entity-001srp after the flare shot. The player is NEVER parented;
    /// the model and camera remain untouched:
    ///
    ///   FLYING_IN      - The helicopter appears far to the SOUTH (spawn from Entity001srp)
    ///                    and approaches the player after `arrivalDelay`.
    ///   FIRE_SUPPORT   - The helicopter hovers above the player and attacks
    ///                    the attacking Death Insurgency group. It does NOT land
    ///                    until that group is completely defeated.
    ///   APPROACHING    - After the group is defeated, the helicopter descends to `approachHeight`
    ///                    (landing animation/sound); the player may now board.
    ///   BOARDING       - When the player stands within `seatRadius` of the seat point
    ///                    and presses F, movement is disabled and position follows
    ///                    `seatOffset`/`seatPoint` each frame
    ///                    (NO SetParent - model and camera remain untouched).
    ///   FLYING_TO_EXIT - The helicopter climbs to `cruiseAltitude` and flies to the target
    ///                    (northExitPoint or boardPos + flightDirection*distance).
    ///   ROPE_DESCENT   - Above the target, the helicopter lowers a rope; the
    ///                    player slides down it to the ground.
    ///   DONE           - Ground reached and exitCondition.MarkUsed() is triggered.
    ///
    /// All values are configurable in the Inspector; no code is needed.
    /// </summary>
    public class HelicopterExtractionController : MonoBehaviour, IInteractable
    {
        public enum ExtractionState
        {
            FlyingIn,
            FireSupportHold,
            Approaching,
            Boarding,
            FlyingToExit,
            RopeDescent,
            PostDropSupport,
            FlyingAway,
            Done
        }

        [Header("Anflug von Sueden")]
        [Tooltip("Verzoegerung nach dem Spawn, bis der Heli auf den Spieler zufliegt.")]
        public float arrivalDelay = 8f;
        [Tooltip("Fluggeschwindigkeit beim Anflug von Sueden.")]
        public float approachFlySpeed = 30f;
        [Tooltip("Hoehe, in der der Heli waehrend der Feuerunterstuetzung schwebt (ueber dem Boden).")]
        public float fireSupportAltitude = 45f;
        [Min(1f)] public float fireSupportOrbitRadius = 45f;
        [Min(0f)] public float fireSupportOrbitDegreesPerSecond = 14f;
        [Min(0.1f)] public float fireSupportOrbitCatchupSpeed = 18f;

        [Header("Sitz-/Einstiegspunkt")]
        [Tooltip("Optional: ein Child-Transform am Heli, an dem der Spieler 'sitzt'. Leer = seatOffset relativ zum Heli-Root.")]
        public Transform seatPoint;
        [Tooltip("Versatz des Sitzpunktes relativ zum Heli-Root (nur wenn seatPoint leer ist). (0,0,-2) haengt den Spieler z.B. aussen hinter die Tuer.")]
        public Vector3 seatOffset = new Vector3(0f, -1.5f, -2f);
        [Tooltip("Radius (NUR horizontal), in dem der Spieler am Sitzpunkt stehen muss, damit die F-Aufforderung erscheint.")]
        public float seatRadius = 3f;
        [Tooltip("Abstand des festen Landepunkts VOR dem Spieler (in Anflugrichtung vom Sueden). Der Heli setzt dort auf und folgt dem Spieler NICHT mehr.")]
        public float landingOffset = 7f;
        [Tooltip("Hoehe, auf die der Heli zum Einsteigen herabgleitet (Bodenbezug).")]
        public float approachHeight = 5f;
        [Tooltip("Geschwindigkeit des Lande-/Abstiegs zur Boarding-Hoehe.")]
        public float descendSpeed = 6f;

        [Header("Flug zum Ziel / Drop-Off")]
        [Tooltip("Ziel(nord)-Punkt. Leer = automatisch aus boardPos + flightDirection * flightDistance berechnet.")]
        public Transform northExitPoint;
        [Tooltip("Fallback-Richtung (nur wenn northExitPoint leer ist).")]
        public Vector3 flightDirection = Vector3.forward;
        [Tooltip("Fallback-Flugweite (nur wenn northExitPoint leer ist).")]
        public float flightDistance = 1500f;
        [Tooltip("Der Absetzpunkt liegt seitlich/entlang der Flugrichtung in diesem Abstand zum Exit-Marker.")]
        [Range(5f, 10f)] public float landingOffsetFromExit = 7f;
        [Tooltip("Fluggeschwindigkeit.")]
        public float flySpeed = 30f;
        [Tooltip("Kreuzfahrt-Hoehe fuer den langen Flug.")]
        public float cruiseAltitude = 120f;
        [Tooltip("Abstand zum Zielpunkt, bei dem der Heli zum Seil-Abstieg uebergeht.")]
        public float arrivalDistance = 12f;
        [Tooltip("Wie schnell sich der Heli beim Ankommen auf ruhige Schwebehoehe (ropeHoverHeight) gleiten laesst. Groesser = schnelleres/strafferes Setzen, kein Schueteln.")]
        public float arrivalSettleSpeed = 3f;

        [Header("Seil-Rutsch (Drop-Off)")]
        [Tooltip("Hoehe, in der der Heli ueber dem Drop-Punkt haengt, waehrend der Spieler am Seil abrutscht.")]
        public float ropeHoverHeight = 30f;
        [Tooltip("Dauer des Abrutschens am Seil (Sekunden).")]
        public float slideDuration = 3f;
        [Min(0f)] public float ropeInteractionRange = 3f;
        [Min(0f)] public float postDropSupportSeconds = 30f;
        [Min(10f)] public float flyAwayDistance = 500f;
        [Min(1f)] public float flyAwayClimbSpeed = 12f;
        [Tooltip("Optional: visuelles Seil-Objekt (Child). Wird beim Rope-Descent eingeblendet.")]
        public GameObject ropeVisual;
        [Tooltip("Seil-Pivot: Punkt am Heli, an dem das Seil haengt (z.B. Rueckentuer). Das Seil wird von hier automatisch bis zum echten Boden gestreckt. Wenn leer, wird der Seil-Pivot selbst als Anschlagpunkt verwendet.")]
        public Transform ropeAttachPoint;
        [Tooltip("Seil beim Abrutschen automatisch so strecken, dass es vom Seil-Pivot bis zum echten Boden reicht. Deaktivieren, wenn das Seil-Modell die volle Laenge bereits fest mitbringt.")]
        public bool autostretchRope = true;
        [Tooltip("Lokale Achse, entlang derer das Seil verlaueft/gestreckt wird. (0,-1,0) = haengt senkrecht von der Helituer nach unten.")]
        public Vector3 ropeScaleAxis = Vector3.down;

        [Header("Feuerunterstuetzungs-/Gate-Gruppe")]
        [Tooltip("Aktiviert die Lande-Blockade: der Heli landet erst, wenn die Insurgentengruppe besiegt ist. Von Entity001srp gesetzt.")]
        public bool landingGateEnabled = false;
        [Tooltip("Die Gruppe von Death-Insurgency-Gegnern, die die Landung blockiert. Von Entity001srp gesetzt.")]
        public List<EnemyController> insurgentGroup = new List<EnemyController>();

        [Header("Ziele / Exit")]
        [Tooltip("Exit-Bedingung (EntityUseExit), die am Ziel getriggert wird. Von Entity001srp gesetzt.")]
        public EntityUseExit exitCondition;

        [Header("Landungs-Animation/-Ton")]
        [Tooltip("Optional: Animator, in dem beim Landen 'Landing Trigger' bzw. 'In Flight' (Flug) gesetzt wird.")]
        public Animator heliAnimator;
        [Tooltip("Animator-Triggers für Landung (besetzter Zustand).")]
        public string landingAnimTrigger = "Landing";
        [Tooltip("Animator-Trigger für Flug (Abflug).")]
        public string inFlightAnimTrigger = "";
        [Tooltip("Optional: AudioSource, die die Engine-/Klingen-Wind-Karussell-Sounds abspielt.")]
        public AudioSource engineAudioSource;
        [Tooltip("Optional: AudioClip beim Landen.")]
        public AudioClip landingAudioClip;
        [Tooltip("Optional: AudioClip beim Abflug.")]
        public AudioClip takeoffAudioClip;

        private ExtractionState state = ExtractionState.FlyingIn;
        private Transform player;
        private TarkovMovementController movementController;
        private CharacterController playerController;
        private Vector3 hoverPos;
        private Vector3 exitPoint;
        private float stateTimer;
        private bool isSeated;
        private bool hasTriggeredLanding;
        private bool hasTriggeredTakeoff;
        private bool sliding;
        private float slideTimer;
        private float orbitAngle;
        private bool insurgentSpawnCompleted;
        private Vector3 slideStartPosition;
        private Vector3 flyAwayStartPosition;
        private PlayerWeaponHolder seatedWeaponHolder;
        private WeaponController seatedWeapon;
        private bool seatedWeaponWasEquipped;

        // Rope stretching (autostretchRope): caches the base state internally so that
        // a parent or public localScale on the rope does not distort measurement.
        private Vector3 ropeBaseLocalScale = Vector3.one;
        private Vector3 ropeBaseLocalPosition;
        private float ropeBaseLength;
        private bool ropeMeasureDone;

        // Fixed landing point (determined once at startup): the helicopter approaches
        // this point, lands there, and does not follow the player. This prevents the
        // helicopter from landing directly on the player's head and carrying the camera/player.
        // Landing-gate combat and fire support remain separate from the player position.
        private Vector3 fixedLandingSpot;
        private bool landingSpotReady;

        public ExtractionState State => state;
        public bool IsSeated => isSeated;
        public string InteractionPrompt => state switch
        {
            ExtractionState.Boarding when !isSeated => "F - In den Helikopter einsteigen",
            ExtractionState.RopeDescent when !sliding => "F - Am Seil abseilen",
            _ => string.Empty
        };

        private void Start()
        {
            if (player == null) player = FindPlayer();
            movementController = player != null ? player.GetComponent<TarkovMovementController>() : null;
            playerController = player != null ? player.GetComponent<CharacterController>() : null;

            // The helicopter is moved purely kinematically/through animation (transform.position per
            // frame). Its large decorative colliders (for example, rotors longer than a house wall)
            // are NOT solid bodies. As static colliders they would interfere with
            // helicopter collider handling:
            //  - Large child colliders (fuselage shape, rotors over 20 m, etc.) become triggers,
            //    preventing them from entering the contact resolver against terrain/buildings
            //    during fast kinematic movement (transform.position) and causing vibration
            //    (which would shake the rope descent). They remain available to raycasts.
            //  - The ROOT collider (if present) remains solid (not a trigger):
            //    this gives the helicopter detectable collision/mass and prevents the player
            //    from walking through its outer hull. Since the helicopter has NO Rigidbody,
            //    the root collider is static and does not create its own vibration.)
            //    Example: if the helicopter is added to triggers last, the root collider
            //    is reset to solid afterward.
            var localColliders = GetComponentsInChildren<Collider>();
            for (int i = 0; i < localColliders.Length; i++) localColliders[i].isTrigger = true;
            // Restore the root collider to solid (the player can already see this one):
            Collider rootCol = GetComponent<Collider>();
            if (rootCol != null) rootCol.isTrigger = false;

            hoverPos = ComputeHoverPosition(transform.position);
            exitPoint = ComputeExitPoint();

            // Determine the fixed landing point once: close to the player but offset
            // forward ("in the visible/boarding direction"), on valid ground. The helicopter
            // approaches this point and stays there instead of following the player.
            ComputeFixedLandingSpot();

            if (engineAudioSource != null && engineAudioSource.clip != null) engineAudioSource.Play();
            stateTimer = arrivalDelay;

            if (ropeVisual != null) ropeVisual.SetActive(false);
        }

        private void Update()
        {
            if (player == null && state != ExtractionState.Done) player = FindPlayer();

            switch (state)
            {
                case ExtractionState.FlyingIn: TickFlyingIn(); break;
                case ExtractionState.FireSupportHold: TickFireSupportHold(); break;
                case ExtractionState.Approaching: TickApproaching(); break;
                case ExtractionState.Boarding: TickBoarding(); break;
                case ExtractionState.FlyingToExit: TickFlyingToExit(); break;
                case ExtractionState.RopeDescent: TickRopeDescent(); break;
                case ExtractionState.PostDropSupport: TickPostDropSupport(); break;
                case ExtractionState.FlyingAway: TickFlyingAway(); break;
            }
        }

        public void Interact(PlayerInteraction interactor)
        {
            if (interactor == null) return;
            if (state == ExtractionState.Boarding && !isSeated && PlayerNearSeat())
            {
                BecomeSeated();
            }
            else if (state == ExtractionState.RopeDescent && !sliding && PlayerNearRope())
            {
                BeginRopeSlide();
            }
        }

        #region Approach + Fire Support Gate

        private void TickFlyingIn()
        {
            stateTimer -= Time.deltaTime;
            if (stateTimer > 0f) return;

            // Approach from the south: move horizontally toward the hover point above the player.
            if (player == null) player = FindPlayer();
            if (player == null) { hoverPos = ComputeHoverPosition(transform.position); return; }

            hoverPos = ComputeHoverPosition(player.position);

            Vector3 target = new Vector3(hoverPos.x, hoverPos.y, hoverPos.z);
            transform.position = Vector3.MoveTowards(transform.position, target, approachFlySpeed * Time.deltaTime);

            // Check horizontal distance against "arrived at target" without a square root.
            if (FlatSqrDistance(transform.position, target) < 16f) // 4^2
            {
                state = ExtractionState.FireSupportHold;
            }
        }

        private void TickFireSupportHold()
        {
            if (player != null)
            {
                orbitAngle = (orbitAngle + fireSupportOrbitDegreesPerSecond * Time.deltaTime) % 360f;
                Vector3 center = ComputeHoverPosition(player.position);
                float angle = orbitAngle * Mathf.Deg2Rad;
                Vector3 orbitOffset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * fireSupportOrbitRadius;
                Vector3 target = center + orbitOffset;
                transform.position = Vector3.MoveTowards(transform.position, target,
                    fireSupportOrbitCatchupSpeed * Time.deltaTime);

                Vector3 lookDirection = center - transform.position;
                if (lookDirection.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.Slerp(transform.rotation,
                        Quaternion.LookRotation(lookDirection), 1f - Mathf.Exp(-2f * Time.deltaTime));
            }

            // Hovers and provides fire support. It does NOT land until the entire
            // insurgent group is defeated. If no group is assigned,
            // it proceeds immediately (defensive fallback).
            if (!IsGroupDefeated()) return;

            state = ExtractionState.Approaching;
            hasTriggeredLanding = false;
        }

        private bool IsGroupDefeated()
        {
            // Always allow landing when no landing gate is active (no insurgent combat configured).
            if (!landingGateEnabled) return true;

            if (!insurgentSpawnCompleted) return false;

            if (insurgentGroup == null) return true;

            // Clean up references to assigned enemies; while a living member remains,
            // the gate stays closed. (Destroyed GameObjects are removed; defeated enemies
            // have CurrentState == Dead.)
            insurgentGroup.RemoveAll(g => g == null);
            insurgentGroup.RemoveAll(g => g.CurrentState == EnemyState.Dead);

            return insurgentGroup.Count == 0;
        }

        #endregion

        #region Landing / Boarding (Seat Point, NO Parenting)

        private void TickApproaching()
        {
            // Trigger the landing animation/sound exactly once.
            if (!hasTriggeredLanding)
            {
                hasTriggeredLanding = true;
                TriggerLandingAnim(true);
                PlayClip(landingAudioClip);
            }

            // Descend to approachHeight above the player.
            if (player == null) player = FindPlayer();
            Vector3 target = ComputeApproachPosition();
            transform.position = Vector3.MoveTowards(transform.position, target, descendSpeed * Time.deltaTime);

            if ((transform.position - target).sqrMagnitude < 1f) // <1m, sqrt-frei
            {
                state = ExtractionState.Boarding;
                stateTimer = 0f;
            }
        }

        private void TickBoarding()
        {
            // The helicopter REMAINS at its fixed landing point and does NOT follow the player.
            // Apply only gentle corrections so it does not sink into the ground or an obstacle.
            if (player != null)
            {
                Vector3 holdTarget = ComputeApproachPosition();
                Vector3 smoothTarget = Vector3.Lerp(transform.position, holdTarget, 4f * Time.deltaTime);
                // Do not drift vertically; center horizontally on the hold point.
                Vector3 flatHold = new Vector3(holdTarget.x, smoothTarget.y, holdTarget.z);
                transform.position = flatHold;
            }

            if (isSeated)
            {
                FollowSeatPoint();
                return;
            }

            // If the player is close enough to the seat position, show the F prompt and allow boarding.
            // The helicopter WAITS at its landing point until the player boards (F).
            // It NEVER flies away empty; boarding is the only way to start the transfer.
            // Without seat contact, it simply keeps hovering instead of abandoning the player.
            if (PlayerNearSeat())
            {
                if (Input.GetKeyDown(KeyCode.F)) BecomeSeated();
            }
        }

        /// <summary>The F prompt is rendered by the OnGUI layer.</summary>
        private bool PlayerNearSeat()
        {
            if (player == null) return false;
            Vector3 seatPos = SeatWorldPosition();
            Vector2 p = new Vector2(player.position.x, player.position.z);
            Vector2 s = new Vector2(seatPos.x, seatPos.z);
            return (p - s).sqrMagnitude <= seatRadius * seatRadius;
        }

        private void BecomeSeated()
        {
            if (player == null) player = FindPlayer();
            if (player == null) return;

            // Block movement WITHOUT reparenting the transform.
            if (movementController == null) movementController = player.GetComponent<TarkovMovementController>();
            if (movementController != null) movementController.enabled = false;
            if (playerController == null) playerController = player.GetComponent<CharacterController>();
            if (playerController != null) playerController.enabled = false;

            seatedWeaponHolder = player.GetComponentInChildren<PlayerWeaponHolder>(true);
            seatedWeapon = seatedWeaponHolder != null ? seatedWeaponHolder.GetActiveWeapon() : null;
            seatedWeaponWasEquipped = seatedWeapon != null && seatedWeapon.isEquipped;
            if (seatedWeaponWasEquipped) seatedWeapon.SetEquipped(false);
            if (seatedWeaponHolder != null) seatedWeaponHolder.enabled = false;

            isSeated = true;

            // The flight starts on boarding (recalculate the exit target relative to
            // the boarding position if northExitPoint is not set).
            exitPoint = ComputeExitPoint();
            Vector3 landingDirection = flightDirection.normalized;
            if (landingDirection.sqrMagnitude < 0.001f) landingDirection = Vector3.forward;
            exitPoint = ProjectToGround(exitPoint + landingDirection * landingOffsetFromExit);
            state = ExtractionState.FlyingToExit;
            BeginFlightAnim();
        }

        private void ExitSeat()
        {
            // Restore player movement (at drop-off or when F is pressed again).
            isSeated = false;
            if (movementController != null) movementController.enabled = true;
            if (playerController != null) playerController.enabled = true;
            if (seatedWeaponHolder != null) seatedWeaponHolder.enabled = true;
            if (seatedWeaponWasEquipped && seatedWeapon != null) seatedWeapon.SetEquipped(true);
            seatedWeapon = null;
            seatedWeaponHolder = null;
            seatedWeaponWasEquipped = false;
        }

        /// <summary>Moves the seated player to follow the seat position every frame without parenting.</summary>
        private void FollowSeatPoint()
        {
            if (player == null) return;

            Vector3 seatPos = SeatWorldPosition();
            // Follow gently so the camera/model do not jitter.
            player.position = Vector3.Lerp(player.position, seatPos, 10f * Time.deltaTime);
            SetGroundContact(player.position);
        }

        private Vector3 SeatWorldPosition()
        {
            if (seatPoint != null) return seatPoint.position;
            return transform.TransformPoint(seatOffset);
        }

        #endregion

        #region Flug zum Ziel + Seil-Rutsch (Drop-Off)

        private void TickFlyingToExit()
        {
            // While seated, the player follows the helicopter.
            if (isSeated) FollowSeatPoint();

            // 1) Climb to cruise altitude.
            if (transform.position.y < cruiseAltitude)
            {
                float y = Mathf.MoveTowards(transform.position.y, cruiseAltitude, flySpeed * Time.deltaTime);
                Vector3 pos = transform.position;
                pos.y = y;
                transform.position = pos;
                return;
            }

            // Horizontal distance to the exit (X/Z only), calculated once per frame without a square root.
            float hDistSqr = FlatSqrDistance(transform.position, exitPoint);
            float arrivalDistanceSqr = arrivalDistance * arrivalDistance;

            // 2) While outside the arrival radius, approach the target horizontally
            // above the exit. Stop once inside it, otherwise horizontal/cruise
            // movement would fight the descent adjustment every frame
            // (MoveTowards sets y toward cruiseAltitude while descent resets it to
            // ropeHoverHeight), causing vibration at the target.
            if (hDistSqr > arrivalDistanceSqr)
            {
                Vector3 cruiseTarget = new Vector3(exitPoint.x, cruiseAltitude, exitPoint.z);
                transform.position = Vector3.MoveTowards(transform.position, cruiseTarget, flySpeed * Time.deltaTime);
            }

            // 3) Once above the target, descend smoothly to ropeHoverHeight above the
            // drop point. Smooth with an exponential curve and snap exactly at the end
            // (no oscillation around the ±1 m threshold or shaking). Recalculate target
            // height against the real ground below the exit every frame (not against
            // the exitPoint.y saved when boarding), keeping the helicopter above real
            // terrain and clear of height differences.
            if (hDistSqr <= arrivalDistanceSqr)
            {
                float groundAtExit = RealGroundY(exitPoint);
                float targetY = groundAtExit + ropeHoverHeight;
                Vector3 pos = transform.position;
                float newY = Mathf.Lerp(pos.y, targetY, 1f - Mathf.Exp(-arrivalSettleSpeed * Time.deltaTime));
                if (Mathf.Abs(newY - targetY) <= 1f)
                {
                    newY = targetY;
                    pos.y = targetY;
                    transform.position = pos;
                    // The helicopter reaches this state only while the player is seated;
                    // it never flies away empty, so proceed directly to rope descent.
                    state = ExtractionState.RopeDescent;
                    ExcitingRope();
                    return;
                }
                pos.y = newY;
                transform.position = pos;
            }
        }

        private void ExcitingRope()
        {
            // Lower the rope. Descent begins only after interaction.
            if (ropeVisual == null)
            {
                ropeVisual = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                ropeVisual.name = "HelicopterRope";
                ropeVisual.transform.SetParent(transform, false);
                ropeVisual.transform.localPosition = Vector3.zero;
                ropeVisual.transform.localScale = new Vector3(0.05f, 2f, 0.05f);
            }

            if (ropeVisual != null)
            {
                ropeVisual.SetActive(true);
                Collider ropeCollider = ropeVisual.GetComponent<Collider>();
                if (ropeCollider == null) ropeCollider = ropeVisual.AddComponent<CapsuleCollider>();
                ropeCollider.isTrigger = true;
                AutostretchRope();
            }

            sliding = false;
            slideTimer = 0f;
        }

        private bool PlayerNearRope()
        {
            if (player == null) return false;

            // The pilot remains at the helicopter seat when the drop-off is reached.
            // Requiring the player to be at the rope anchor would leave them up to
            // 30 m away from it and make the prompt unreachable.
            if (isSeated) return PlayerNearSeat();

            Vector3 ropePosition = ropeAttachPoint != null
                ? ropeAttachPoint.position
                : ropeVisual != null ? ropeVisual.transform.position : exitPoint;
            float range = Mathf.Max(ropeInteractionRange, seatRadius);
            return (player.position - ropePosition).sqrMagnitude <= range * range;
        }

        private void BeginRopeSlide()
        {
            if (player == null) return;

            sliding = true;
            slideTimer = 0f;
            slideStartPosition = player.position;

            // Move the player onto the rope line immediately; direct movement is
            // intentionally used while the CharacterController is disabled.
            Vector3 ropeTop = ropeAttachPoint != null ? ropeAttachPoint.position : exitPoint;
            player.position = new Vector3(ropeTop.x, player.position.y, ropeTop.z);
        }

        // Stretches the rope from the rope pivot (ropeAttachPoint, or the rope transform
        // itself if empty) to the real ground below the drop point. Ground height is
        // measured with a raycast so the rope never ends in midair over an edge or gap.
        //
        // The rope model uses a center pivot (for example, a capsule). Its midpoint is
        // placed between the attachment point and ground, then stretched along the rope
        // axis only as much as required. Thus the rope always ends exactly at the pivot
        // and ground, regardless of helicopter movement or prefab placement.
        private void AutostretchRope()
        {
            if (!autostretchRope || ropeVisual == null) return;
            Transform ropeXform = ropeVisual.transform;

            if (!ropeMeasureDone)
            {
                ropeBaseLocalScale = ropeXform.localScale;
                ropeBaseLocalPosition = ropeXform.localPosition;
                Renderer rend = ropeVisual.GetComponentInChildren<Renderer>();
                if (rend != null)
                {
                    Vector3 axis = ropeScaleAxis.normalized;
                    ropeBaseLength = Mathf.Abs(Vector3.Dot(rend.bounds.size, axis));
                }
                if (ropeBaseLength < 0.001f) ropeBaseLength = 1f;
                ropeMeasureDone = true;
            }

            // Upper attachment position (rope pivot) and real ground below the drop point.
            Vector3 top = (ropeAttachPoint != null) ? ropeAttachPoint.position : ropeXform.position;
            float groundY = RealGroundY(exitPoint);
            float needed = Mathf.Max(0.2f, top.y - groundY);

            // Rope midpoint sits exactly between attachment point and ground.
            Vector3 mid = new Vector3(top.x, top.y - needed * 0.5f, top.z);

            // Scale only the dominant component of the rope axis by needed/base;
            // leave the other components unchanged.
            Vector3 local = ropeBaseLocalScale;
            float ax = Mathf.Abs(ropeScaleAxis.x);
            float ay = Mathf.Abs(ropeScaleAxis.y);
            float az = Mathf.Abs(ropeScaleAxis.z);
            float factor = needed / ropeBaseLength;
            if (ax >= ay && ax >= az)      local.x *= factor;
            else if (ay >= az)             local.y *= factor;
            else                           local.z *= factor;

            ropeXform.localScale = local;
            ropeXform.position = mid;
        }

        private void TickRopeDescent()
        {
            if (!sliding)
            {
                // Direct seat interaction: no camera raycast/range is required,
                // because the seated player is much farther than normal interaction range
                // from the rope visual below the helicopter.
                if (isSeated && PlayerNearRope() && Input.GetKeyDown(KeyCode.F))
                    BeginRopeSlide();

                if (ropeVisual != null)
                {
                    ropeVisual.SetActive(true);
                    AutostretchRope();
                }

                return;
            }

            // Keep the rope stretched to the ground throughout the slide
            // (it may require re-stretching when height changes or movement is corrected).
            if (ropeVisual != null && ropeVisual.activeSelf) AutostretchRope();

            if (player == null) player = FindPlayer();

            // Move the player down the rope: interpolate height while keeping the player
            // horizontally at the rope position (above the exit point). The ground target
            // is raycast every frame so the player never slides through a hole or off an edge.
            slideTimer += Time.deltaTime;
            float t = Mathf.Clamp01(slideTimer / Mathf.Max(0.1f, slideDuration));
            float groundY = RealGroundY(exitPoint);

            if (player != null)
            {
                Vector3 dropPos = new Vector3(exitPoint.x,
                    Mathf.Lerp(slideStartPosition.y, groundY, t), exitPoint.z);
                player.position = dropPos;
                SetGroundContact(player.position);
            }

            if (t >= 1f)
            {
                // Ground reached: let the player exit and unlock the exit.
                ExitSeat();
                if (ropeVisual != null) ropeVisual.SetActive(false);
                state = ExtractionState.PostDropSupport;
                stateTimer = postDropSupportSeconds;
            }
        }

        private void TickPostDropSupport()
        {
            stateTimer -= Time.deltaTime;
            if (stateTimer > 0f) return;

            flyAwayStartPosition = transform.position;
            state = ExtractionState.FlyingAway;
            BeginFlightAnim();
        }

        private void TickFlyingAway()
        {
            Vector3 direction = flightDirection.normalized;
            if (direction.sqrMagnitude < 0.001f) direction = Vector3.forward;
            transform.position += (direction * flySpeed + Vector3.up * flyAwayClimbSpeed) * Time.deltaTime;

            if ((transform.position - flyAwayStartPosition).sqrMagnitude < flyAwayDistance * flyAwayDistance) return;

            state = ExtractionState.Done;
            exitCondition?.MarkUsed();
            Destroy(gameObject, 2f);
        }

        #endregion

        #region Hilfen / Animation / Ton

        private void BeginFlightAnim()
        {
            if (!hasTriggeredTakeoff)
            {
                hasTriggeredTakeoff = true;
                TriggerLandingAnim(false);
                PlayClip(takeoffAudioClip);
            }
        }

        private void TriggerLandingAnim(bool landing)
        {
            if (heliAnimator == null) return;
            if (landing && !string.IsNullOrEmpty(landingAnimTrigger)) heliAnimator.SetTrigger(landingAnimTrigger);
            if (!landing && !string.IsNullOrEmpty(inFlightAnimTrigger)) heliAnimator.SetTrigger(inFlightAnimTrigger);
        }

        private void PlayClip(AudioClip clip)
        {
            if (clip == null || engineAudioSource == null) return;
            engineAudioSource.PlayOneShot(clip);
        }

        private Vector3 ComputeApproachPosition()
        {
            // FIXED landing point: the helicopter approaches a point close to (but NOT on)
            // the player once and stays there instead of following the player.
            // This prevents the aircraft from landing directly on the player's head.
            if (landingSpotReady)
            {
                Vector3 ground = ProjectToGround(fixedLandingSpot);
                return ground + Vector3.up * approachHeight;
            }

            // Fallback (if Start() has not run yet): determine the fixed point immediately.
            ComputeFixedLandingSpot();
            if (landingSpotReady)
            {
                Vector3 ground = ProjectToGround(fixedLandingSpot);
                return ground + Vector3.up * approachHeight;
            }

            return transform.position;
        }

        /// <summary>Squared horizontal (X/Z) distance between two points.
        /// Uses no square root for distance comparisons in flight loops, saving one
        /// floating-point root per frame in the critical helicopter flight state.</summary>
        private float FlatSqrDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return dx * dx + dz * dz;
        }

        /// <summary>Determines the fixed landing point once: close to the player but
        /// offset by landingOffset in the approach direction (from the south), on valid
        /// ground. The helicopter lands beside the player, not on them.</summary>
        private void ComputeFixedLandingSpot()
        {
            Vector3 basePos = player != null ? player.position : transform.position;
            Vector3 ground = ProjectToGround(basePos);

            // Approach direction is the direction from which the helicopter arrives (south, +flightDirection).
            // The landing point is placed ahead of the player in that direction so the door/seating
            // area remains accessible to the player.
            Vector3 dir = flightDirection.normalized;
            if (dir.sqrMagnitude < 0.001f) dir = Vector3.forward;

            // Project onto the ground so the point is actually at ground level.
            Vector3 spot = ground + dir * Mathf.Max(0f, landingOffset);
            fixedLandingSpot = ProjectToGround(spot);
            landingSpotReady = true;
        }

        /// <summary>Hover point at fire-support altitude above a ground position.</summary>
        private Vector3 ComputeHoverPosition(Vector3 worldPos)
        {
            Vector3 ground = ProjectToGround(worldPos);
            return ground + Vector3.up * fireSupportAltitude;
        }

        private Vector3 ComputeExitPoint()
        {
            if (northExitPoint != null) return northExitPoint.position;
            Vector3 ground = ProjectToGround(transform.position);
            return ground + flightDirection.normalized * flightDistance;
        }

        private Vector3 ProjectToGround(Vector3 approx)
        {
            if (Physics.Raycast(approx, Vector3.down, out RaycastHit hit, 400f, ~0, QueryTriggerInteraction.Ignore))
                return hit.point;
            return approx;
        }

        /// <summary>Gets the real ground height at a position (downward raycast).
        /// Returns approx.y when no ground is found, never lower than the player.</summary>
        private float RealGroundY(Vector3 approx)
        {
            if (Physics.Raycast(approx, Vector3.down, out RaycastHit hit, 400f, ~0, QueryTriggerInteraction.Ignore))
                return hit.point.y;
            return approx.y;
        }

        /// <summary>Keeps the player level on the ground (preventing the player from
        /// lifting into the air or falling through the ground while sliding or following),
        /// placing the player on real ground (or retaining its height if no ground is found).</summary>
        private void SetGroundContact(Vector3 prepared)
        {
            if (player == null) return;

            // Search for nearby ground (1.2 m) first, then land gently.
            if (Physics.Raycast(prepared + Vector3.up * 0.5f, Vector3.down, out RaycastHit nearHit,
                                1.2f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (nearHit.transform.root != player.root)
                {
                    player.position = new Vector3(prepared.x, nearHit.point.y + 0.01f, prepared.z);
                    return;
                }
            }

            // No ground within 1.2 m: the player must NEVER fall.
            // The CharacterController remains enabled while we only move horizontally
            // and use real ground. With no ground, keep the player at the seat position
            // (boarding state); TickRopeDescent sets it to RealGroundY only when exiting.
            // Do not change this behavior, avoiding unwanted sinking.
        }

        private Transform FindPlayer()
        {
            var movement = FindFirstObjectByType<TarkovMovementController>();
            return movement != null ? movement.transform : null;
        }

        // Reusable buffer for spawn reachability checks
        // (NavMesh.CalculatePath). Prevents allocation per candidate/frame.
        // Do NOT create it as a field initializer: the NavMeshPath constructor calls
        // Unity API (InitializeNavMeshPath), which is forbidden in a MonoBehaviour
        // constructor or field initializer ("UnityException") and could break the
        // helicopter on instantiation. Initialize it in Awake() instead.
        private NavMeshPath spawnCheckPath;

        private void Awake()
        {
            spawnCheckPath = new NavMeshPath();
        }

        /// <summary>Spawns the attacking Death Insurgency group after a short
        /// delay and registers it as the landing gate (insurgentGroup) and
        /// fire-support target. Called by Entity001srp and run here on the helicopter,
        /// so the group survives even if the flare gun that called it is destroyed
        /// immediately afterward. See the caller.</summary>
        public void StartInsurgentGroupSpawn(GameObject prefab, int count, Vector3 center,
            Transform playerTrans, float spawnDistance, float spread, float delay,
            HelicopterFireSupport fireSupport)
        {
            landingGateEnabled = true;
            insurgentSpawnCompleted = false;
            StartCoroutine(SpawnInsurgentGroupRoutine(prefab, count, center, playerTrans,
                spawnDistance, spread, delay, fireSupport));
        }

        private IEnumerator SpawnInsurgentGroupRoutine(GameObject prefab, int count, Vector3 center,
            Transform playerTrans, float spawnDistance, float spread, float delay,
            HelicopterFireSupport fireSupport)
        {
            if (prefab == null || count <= 0)
            {
                insurgentGroup.Clear();
                insurgentSpawnCompleted = true;
                yield break;
            }
            if (delay > 0f) yield return new WaitForSeconds(delay);

            // Defensive check: the NavMesh buffer must exist, otherwise every
            // reachability check throws an NRE and the group fails to spawn.
            if (spawnCheckPath == null) spawnCheckPath = new NavMeshPath();

            // Every enemy MUST spawn on reachable, walkable terrain:
            // if rawPos ('center + forward*spawnDistance') lies inside a house,
            // its NavMeshAgent may not be on the mesh (or it may be unreachable from
            // the player), so SetDestination fails. The enemy then stands forever
            // and cannot be engaged through walls. First find a valid position
            // (NavMesh + open air + path to the player).
            var group = new List<EnemyController>(count);
            Transform playerFind = FindPlayer();
            Vector3 playerPos = playerTrans != null
                ? playerTrans.position
                : (playerFind != null ? playerFind.position : center);

            // Apply the open-air check only when the PLAYER is under open sky.
            // If the player is inside a house, a ceiling would cover every nearby
            // candidate and reject all of them, potentially falling back to the raw
            // position (possibly inside the house). In that case NavMesh plus a complete
            // path to the player is sufficient.
            bool playerHasOpenSky = !Physics.Raycast(
                playerPos + Vector3.up * 0.5f, Vector3.up, 25f, -1);

            for (int i = 0; i < count; i++)
            {
                Vector3 offset = Random.insideUnitSphere * spread;
                offset.y = 0f;
                // Required minimum distance from the player: the group should appear clearly
                // outside the spawn ring, not directly at the flare position.
                // spawnDistance is never reduced and is expanded only if needed.
                float effectiveDistance = Mathf.Max(1f, spawnDistance);
                Vector3 rawPos = center + Vector3.forward * effectiveDistance + offset;

                // The NavMesh/reachability fallback must NEVER pull the spawn back toward
                // the player. MinDist is a hard minimum distance.
                float minRing = effectiveDistance * 0.85f;
                Vector3 spawnPos = FindNavMeshSpawnPosition(rawPos, center, playerPos,
                    effectiveDistance, spread, playerHasOpenSky);

                // A non-finite or off-mesh fallback means this sample could not be
                // resolved safely. Skip this instance instead of spawning an agent
                // into a broken position.
                if (!float.IsFinite(spawnPos.x) || !float.IsFinite(spawnPos.y) || !float.IsFinite(spawnPos.z))
                    continue;

                // Final defense: even if the fallback returns a position too close to
                // the player (half-circle or sampling error), push it outward so the
                // player never appears inside the group.
                if (playerPos.y > -9000f)
                {
                    Vector3 fromPlayer = spawnPos - playerPos;
                    fromPlayer.y = 0f;
                    float pr = fromPlayer.magnitude;
                    if (pr < minRing && pr > 0.0001f)
                    {
                        spawnPos = playerPos + fromPlayer * (minRing / pr);
                        // XZ now has the correct ring; project Y onto the NavMesh ground.
                        if (NavMesh.SamplePosition(spawnPos, out NavMeshHit groundHit, 20f, NavMesh.AllAreas))
                            spawnPos = groundHit.position;
                    }
                }

                var instance = Object.Instantiate(prefab, spawnPos, Quaternion.identity);
                if (instance == null) continue;

                var enemy = instance.GetComponent<EnemyController>();
                if (enemy != null)
                {
                    group.Add(enemy);
                    if (playerTrans != null) enemy.ForceEngagePlayer(playerTrans);
                }
            }

            insurgentGroup = group;
            landingGateEnabled = true;
            insurgentSpawnCompleted = true;
            if (fireSupport != null) fireSupport.targetOverride = group;
        }

        /// <summary>
        /// Finds a valid insurgent spawn position. A position is valid only if
        /// (a) it lies on the NavMesh, (b) it is under open sky (no wall or ceiling
        /// above), and (c) it has a complete NavMesh path to the player.
        /// Otherwise the enemy could remain inside a house and be impossible to
        /// reach through walls. Search the preferred raw position first, then
        /// concentric spirals inward from the spawn ring. Fall back to the raw
        /// position rather than spawning nowhere.
        /// </summary>
        private Vector3 FindNavMeshSpawnPosition(Vector3 rawPos, Vector3 spawnCenter, Vector3 playerPos,
            float spawnDistance, float spread, bool playerHasOpenSky)
        {
            Vector3 candidate = rawPos;
            if (AcceptSpawnCandidate(candidate, playerPos, spread, playerHasOpenSky))
                return candidate;

            // Spiral: search outside or just beyond the spawn ring. The group
            // must remain clearly far from the player and never pull inward toward
            // the player. The smallest radius is the full spawn distance, then expand
            // outward only. (Earlier radii dropped to 0.3x = ~30 m, placing the group
            // directly at the flare position.)
            float[] radii = {
                spawnDistance,
                spawnDistance * 1.15f,
                spawnDistance * 1.3f,
                spawnDistance * 1.5f
            };
            foreach (float r in radii)
            {
                if (r <= 0f) continue;
                Vector3 basePos = spawnCenter + Vector3.forward * r;
                for (int t = 0; t < 5; t++)
                {
                    Vector3 offset = Random.insideUnitSphere * spread;
                    offset.y = 0f;
                    candidate = basePos + offset;
                    if (AcceptSpawnCandidate(candidate, playerPos, spread, playerHasOpenSky))
                        return candidate;
                }
            }

            // Last-resort: still never return an off-mesh position. Search a larger
            // ring and keep the closest NavMesh point, otherwise keep the current
            // spawn center. This prevents agents being trapped or falling to origin.
            if (NavMesh.SamplePosition(rawPos, out NavMeshHit fallbackHit, Mathf.Max(20f, spread * 4f), NavMesh.AllAreas))
            {
                Debug.LogWarning("[HelicopterExtractionController] Kein freier Insurgenten-Spawnpfad gefunden - naechsten NavMesh-Punkt verwendet.");
                return fallbackHit.position;
            }

            if (NavMesh.SamplePosition(playerPos, out NavMeshHit playerNavHit, 50f, NavMesh.AllAreas))
            {
                Vector3 away = playerNavHit.position - playerPos;
                away.y = 0f;
                if (away.sqrMagnitude < 1f) away = Vector3.forward;
                Vector3 playerFallback = playerNavHit.position + away.normalized * Mathf.Max(10f, spawnDistance * 0.5f);
                if (NavMesh.SamplePosition(playerFallback, out NavMeshHit ringHit, 50f, NavMesh.AllAreas))
                    return ringHit.position;
            }

            Debug.LogError("[HelicopterExtractionController] Kein NavMesh im Insurgenten-Spawnbereich - Gruppe wird nicht gespawnt.");
            return Vector3.negativeInfinity;
        }

        /// <summary>True if the position is walkable, under open sky, and reachable
        /// from the player.</summary>
        private bool AcceptSpawnCandidate(Vector3 candidate, Vector3 playerPos, float spread,
            bool playerHasOpenSky)
        {
            // (a) Be on the NavMesh (sample the nearest point).
            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, spread, NavMesh.AllAreas))
                return false;

            // (b) Keep open air above the candidate, preventing spawns inside
            // enclosed houses or under ceilings. Apply this only when the player
            // is themselves under open sky (otherwise every candidate could be under
            // a ceiling and rejected). -1 checks every layer.
            if (playerHasOpenSky)
            {
                Vector3 probe = hit.position + Vector3.up * 0.5f;
                if (Physics.Raycast(probe, Vector3.up, 25f, -1))
                    return false;
            }

            // (c) Require a complete path to the player, excluding disconnected or
            // enclosed areas the agent could never enter.
            // Defensive null check: if Awake() has not initialized the buffer for
            // some reason, do not calculate against an empty buffer (it would throw an NRE).
            if (spawnCheckPath == null) spawnCheckPath = new NavMeshPath();
            NavMesh.CalculatePath(hit.position, playerPos, NavMesh.AllAreas, spawnCheckPath);
            return spawnCheckPath.status == NavMeshPathStatus.PathComplete;
        }

        #endregion

        #region OnGUI (Eingestiegen-Aufforderung) + Gizmos

        private void OnGUI()
        {
            if (state == ExtractionState.Boarding && !isSeated && PlayerNearSeat())
            {
                DrawInteractionPrompt("Druecke [F] um in den Helikopter einzusteigen");
                return;
            }

            if (state != ExtractionState.RopeDescent || sliding || !isSeated) return;
            if (player == null) return;

            DrawInteractionPrompt("Druecke [F] um am Seil abseilen");
        }

        private static void DrawInteractionPrompt(string message)
        {
            GUIStyle style = new GUIStyle(GUI.skin.label)
            {
                fontSize = 22,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            style.normal.textColor = Color.yellow;

            float w = 500f;
            GUI.Label(new Rect((Screen.width - w) * 0.5f, Screen.height * 0.55f, w, 40f),
                      message, style);
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0f, 0.8f, 1f, 0.5f);
            Vector3 seat = seatPoint != null ? seatPoint.position : transform.TransformPoint(seatOffset);
            Gizmos.DrawWireSphere(seat, seatRadius);

            if (northExitPoint != null)
            {
                Gizmos.color = Color.green;
                Gizmos.DrawLine(transform.position, northExitPoint.position);
            }
        }
#endif

        #endregion
    }
}
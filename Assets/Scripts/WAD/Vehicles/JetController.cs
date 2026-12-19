using System.Collections;
using UnityEngine;
using WAD.Feedback;
using WAD.Inventory;
using WAD.Player;

namespace WAD.Vehicles
{
    /// <summary>
    /// Ein reparierbarer, vom Spieler fliegbarer Jet.
    ///
    /// Ablauf:
    ///  1) Spieler repariert den Jet (JetRepairSystem) - die benoetigten Teile
    ///     sind pro Exemplar zufaellig.
    ///  2) Interaktion uebernimmt die Kontrolle: Triebwerke fahren hoch
    ///     (Startsequenz mit Sound/Animation), dann fliegt der Spieler frei.
    ///  3) Erneute Interaktion steigt aus; der Spieler wird neben dem Jet abgesetzt.
    ///
    /// Alle Sounds/Animationen laufen ueber den ActionFeedbackPlayer auf
    /// demselben Objekt - dort im Inspector eintragen, kein Code noetig.
    /// </summary>
    [RequireComponent(typeof(ActionFeedbackPlayer))]
    public class JetController : MonoBehaviour, WAD.Inventory.IInteractable
    {
        public enum JetState { Parked, StartingUp, Ready, Flying, ShuttingDown }

        [Header("Daten")]
        public JetFlightProfile flightProfile;

        [Header("Referenzen")]
        [Tooltip("Das sichtbare Flugzeugmodell (wird fuer Animationen geneigt/gerollt)")]
        public Transform visualRoot;
        [Tooltip("Punkt, an dem die Kamera im Cockpit sitzt (leer = cameraLocalOffset wird benutzt)")]
        public Transform cockpitCameraPoint;
        [Tooltip("Punkt fuer Triebwerks-VFX (Duese)")]
        public Transform thrusterPoint;
        [Tooltip("Leer = automatisch gesucht")]
        public JetRepairSystem repairSystem;
        [Tooltip("Waffen des Jets (MGs, Raketen). Optional.")]
        public JetWeaponSystem weaponSystem;

        [Header("Kollision")]
        public LayerMask collisionLayers = ~0;
        [Tooltip("Layer, die beim Flug ignoriert werden (z.B. der Spieler selbst)")]
        public LayerMask ignoreLayers;

        [Header("Verhalten")]
        [Tooltip("Beim Aussteigen den Spieler neben dem Jet absetzen")]
        public bool placePlayerOnExit = true;
        [Tooltip("Wie weit neben dem Jet der Spieler abgesetzt wird")]
        public float exitOffsetDistance = 4f;
        [Tooltip("Triebwerk laeuft weiter, wenn der Spieler aussteigt")]
        public bool keepEngineRunningAfterExit = false;
        [Tooltip("Beim Einsteigen gutgeschriebener Treibstoff (0 = spoetere Belohnung allein). Startwert des Jets.")]
        public float startingFuelReserve = 120f;

        [Header("Laufzeit-Sperrung (intern)")]
        [Tooltip("Waehrend true: keine Flug-Steuerung und kein Aussteigen (wird vom JetCutsceneTrigger gesetzt)")]
        public bool controlLocked = false;

        [Header("Tastenbelegung")]
        public KeyCode interactExitKey = KeyCode.F;
        public KeyCode throttleUpKey = KeyCode.W;
        public KeyCode throttleDownKey = KeyCode.S;
        public KeyCode pitchUpKey = KeyCode.UpArrow;
        public KeyCode pitchDownKey = KeyCode.DownArrow;
        public KeyCode yawLeftKey = KeyCode.A;
        public KeyCode yawRightKey = KeyCode.D;
        public KeyCode rollLeftKey = KeyCode.Q;
        public KeyCode rollRightKey = KeyCode.E;
        public KeyCode ascendKey = KeyCode.Space;
        public KeyCode descendKey = KeyCode.LeftControl;
        public KeyCode afterburnerKey = KeyCode.LeftShift;

        // --- Zustand ---
        private ActionFeedbackPlayer feedback;
        private JetState state = JetState.Parked;
        private PlayerInteraction currentPilot;
        private Camera pilotCamera;
        private float originalCameraFOV;
        private FirstPersonCameraLook pilotLook;
        private Transform originalPilotParent;
        private Vector3 originalPilotLocalScale;
        private bool pilotLookWasEnabled;
        private TarkovMovementController pilotMovement;
        private CharacterController pilotCharacterController;

        private float throttle;              // 0..1
        private Vector3 controlInput;        // x = roll, y = pitch, z = yaw
        private float verticalInput;         // -1..1
        private float currentSpeed;
        private bool afterburnerActive;
        private bool afterburnerWasActive;
        private bool verticalMode;
        private bool wasAirborne;
        private static readonly RaycastHit[] flightCollisionBuffer = new RaycastHit[32];

        public JetState State => state;
        public bool IsFlyable => state == JetState.Ready || state == JetState.Flying;
        public bool IsPiloted => currentPilot != null;

        /// <summary> Wird ausgeloest, sobald der Spieler einsteigt (fuer Cutscenes/Trigger). </summary>
        public event System.Action<JetController> OnPilotEntered;
        /// <summary> Wird ausgeloest, sobald der Spieler aussteigt. </summary>
        public event System.Action<JetController> OnPilotExited;
        /// <summary> Wird ausgeloest, wenn die Triebwerke hochgefahren sind und der Jet flugbereit ist. </summary>
        public event System.Action<JetController> OnReadyToFly;

        public string InteractionPrompt
        {
            get
            {
                if (repairSystem != null && !repairSystem.IsRepaired) return repairSystem.GetRepairPrompt();
                if (state == JetState.Flying) return $"{interactExitKey} - Aussteigen";
                if (state == JetState.Parked || state == JetState.Ready) return $"{interactExitKey} - Einsteigen";
                return "Triebwerke laufen...";
            }
        }

        private void Awake()
        {
            feedback = GetComponent<ActionFeedbackPlayer>();
            if (repairSystem == null) repairSystem = GetComponentInChildren<JetRepairSystem>(true);
            if (weaponSystem == null) weaponSystem = GetComponentInChildren<JetWeaponSystem>(true);
        }

        public void Interact(PlayerInteraction interactor)
        {
            if (interactor == null) return;

            if (state == JetState.Flying)
            {
                ExitJet();
                return;
            }

            if (repairSystem != null && !repairSystem.IsRepaired)
            {
                repairSystem.TryDeliverParts(interactor.inventory);
                return;
            }

            if (state == JetState.Parked || state == JetState.Ready)
            {
                EnterJet(interactor);
            }
        }

        // ------------------------------------------------------------------
        //  Ein-/Aussteigen
        // ------------------------------------------------------------------

        public void EnterJet(PlayerInteraction pilot)
        {
            if (currentPilot != null) return;
            if (repairSystem != null && !repairSystem.IsRepaired) return;

            currentPilot = pilot;
            if (startingFuelReserve > 0f && WAD.Core.RunStateManager.Instance != null)
            {
                // Einmalige Grundausstattung beim Einsteigen (fliegt sofort los,
                // auch wenn noch keine Treibstoff-Belohnung verdient wurde).
                WAD.Core.RunStateManager.Instance.AddFuel(startingFuelReserve);
                startingFuelReserve = 0f; // nur einmal gutschreiben
            }
            pilotCamera = pilot.playerCamera != null ? pilot.playerCamera : Camera.main;

            pilotLook = pilot.GetComponentInChildren<FirstPersonCameraLook>();
            pilotMovement = pilot.GetComponent<TarkovMovementController>();
            pilotCharacterController = pilot.GetComponent<CharacterController>();

            originalPilotParent = pilot.transform.parent;
            originalPilotLocalScale = pilot.transform.localScale;
            pilotLookWasEnabled = pilotLook != null && pilotLook.enabled;

            Vector3 cameraOffset = pilotCamera != null
                ? pilot.transform.InverseTransformVector(pilotCamera.transform.position - pilot.transform.position)
                : Vector3.zero;

            if (pilotCharacterController != null) pilotCharacterController.enabled = false;

            // Keep the player and camera in the Jet's frame so both travel together.
            pilot.transform.SetParent(transform, worldPositionStays: true);
            pilot.transform.localRotation = Quaternion.identity;

            if (pilotCamera != null)
            {
                Vector3 seatCameraPosition = cockpitCameraPoint != null
                    ? cockpitCameraPoint.position
                    : transform.TransformPoint(flightProfile != null ? flightProfile.cameraLocalOffset : Vector3.zero);
                pilot.transform.position = seatCameraPosition - pilot.transform.rotation * cameraOffset;
                originalCameraFOV = pilotCamera.fieldOfView;
                pilotCamera.fieldOfView = flightProfile != null ? flightProfile.cameraFOV : 70f;
            }

            // Keep camera input active, but synchronize its accumulated yaw/pitch
            // after moving the player under the Jet.
            if (pilotLook != null) pilotLook.SyncLookToCurrentPose();

            if (pilotMovement != null) pilotMovement.enabled = false;

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            OnPilotEntered?.Invoke(this);

            StartCoroutine(StartupSequence());
        }

        private IEnumerator StartupSequence()
        {
            state = JetState.StartingUp;
            PlayFeedback(ActionId.JetEngineStart);

            float duration = flightProfile != null ? flightProfile.engineStartupSeconds : 4f;
            float t = 0f;

            // Triebwerksschleife starten und mit der Startsequenz hochfahren
            feedback?.StartLoop(ActionId.JetEngineLoop);

            while (t < duration)
            {
                t += Time.unscaledDeltaTime;

                float spinUp = duration > 0f ? Mathf.Clamp01(t / duration) : 1f;

                // Drehzahl: Sound-Lautstaerke/Tonhoehe folgen, VFX-Slot kann hier andocken
                feedback?.SetLoopIntensity(spinUp * (throttle * 0.6f + 0.4f));

                yield return null;
            }

            state = JetState.Ready;
            feedback?.SetLoopIntensity(Mathf.Max(0.25f, throttle * 0.6f + 0.4f));
            OnReadyToFly?.Invoke(this);
        }

        public void ExitJet()
        {
            if (currentPilot == null) return;
            if (state == JetState.ShuttingDown) return;

            StartCoroutine(ShutdownSequence());
        }

        private IEnumerator ShutdownSequence()
        {
            state = JetState.ShuttingDown;

            PlayFeedback(ActionId.JetEngineShutdown);

            float duration = keepEngineRunningAfterExit ? 0f : (flightProfile != null ? flightProfile.engineShutdownSeconds : 2f);
            if (duration > 0f) yield return new WaitForSecondsRealtime(duration);

            // Triebwerksschleife ausblenden (laueft weiter, wenn der Motor laufen soll)
            if (!keepEngineRunningAfterExit) feedback?.StopLoop();

            if (pilotLook != null) pilotLook.enabled = false;
            if (pilotCharacterController != null) pilotCharacterController.enabled = false;

            // Restore the player's hierarchy before placing them beside the Jet.
            if (placePlayerOnExit && currentPilot != null)
            {
                Vector3 exitPos = FindSafeExitPosition();
                currentPilot.transform.SetParent(originalPilotParent, worldPositionStays: true);
                if (originalPilotParent != null) currentPilot.transform.localScale = originalPilotLocalScale;
                currentPilot.transform.position = exitPos;
            }
            else if (currentPilot != null)
            {
                currentPilot.transform.SetParent(originalPilotParent, worldPositionStays: true);
            }

            if (pilotCamera != null) pilotCamera.fieldOfView = originalCameraFOV;
            if (pilotCharacterController != null) pilotCharacterController.enabled = true;

            if (pilotMovement != null) pilotMovement.enabled = true;
            if (pilotLook != null)
            {
                pilotLook.SyncLookToCurrentPose();
                pilotLook.enabled = pilotLookWasEnabled;
            }

            currentPilot = null;
            throttle = 0f;
            currentSpeed = 0f;
            controlLocked = false;
            verticalMode = false;
            state = keepEngineRunningAfterExit ? JetState.Ready : JetState.Parked;

            PlayFeedback(ActionId.WeaponHolster);
            OnPilotExited?.Invoke(this);
        }

        private Vector3 FindSafeExitPosition()
        {
            Vector3 start = transform.position;
            Vector3[] dirs =
            {
                transform.right, -transform.right, transform.forward, -transform.forward
            };

            foreach (var dir in dirs)
            {
                Vector3 candidate = start + dir.normalized * exitOffsetDistance + Vector3.up * 1.5f;

                // Boden darunter suchen
                if (Physics.Raycast(candidate + Vector3.up * 5f, Vector3.down, out RaycastHit hit, 30f, collisionLayers & ~ignoreLayers))
                {
                    candidate = hit.point + Vector3.up * 1.1f;
                }

                // Frei?
                if (!Physics.CheckSphere(candidate, 0.6f, collisionLayers & ~ignoreLayers))
                {
                    return candidate;
                }
            }

            return start + Vector3.up * 3f;
        }

        // ------------------------------------------------------------------
        //  Flug
        // ------------------------------------------------------------------

        private void Update()
        {
            if (currentPilot == null) return;
            if (controlLocked) return; // Cutscene laeuft: Steuer erst spaeter uebergeben

            if (state == JetState.Ready || state == JetState.Flying)
            {
                ReadInput();
                if (Input.GetKeyDown(interactExitKey)) ExitJet();
            }

            if (weaponSystem != null && currentPilot != null && (state == JetState.Ready || state == JetState.Flying))
            {
                weaponSystem.TickPilotInput();
            }
        }

        private void FixedUpdate()
        {
            if (currentPilot == null) return;
            if (state != JetState.Ready && state != JetState.Flying) return;

            ApplyFlight(Time.fixedDeltaTime);
        }

        private void OnGUI()
        {
            if (!IsPiloted || controlLocked) return;

            float panelWidth = 330f;
            Rect panel = new Rect(20f, 20f, panelWidth, 210f);
            GUI.Box(panel, "JET CONTROLS");

            GUIStyle style = new GUIStyle(GUI.skin.label)
            {
                fontSize = 16,
                normal = { textColor = Color.white }
            };

            string hud = "Throttle: " + Mathf.RoundToInt(throttle * 100f) + "%\n";
            hud += "Speed: " + Mathf.RoundToInt(currentSpeed) + " m/s\n";
            hud += "W/S  Throttle Up / Down\n";
            hud += "Up/Down  Pitch\n";
            hud += "A/D  Yaw\n";
            hud += "Q/E  Roll\n";
            hud += "Space/Ctrl  Ascend / Descend\n";
            hud += "Shift  Afterburner\n";
            hud += interactExitKey + "  Exit Jet";

            GUI.Label(new Rect(panel.x + 12f, panel.y + 30f, panelWidth - 24f, 170f), hud, style);
        }

        private void ReadInput()
        {
            float throttleAxis = 0f;
            if (Input.GetKey(throttleUpKey)) throttleAxis += 1f;
            if (Input.GetKey(throttleDownKey)) throttleAxis -= 1f;
            float targetThrottle = Mathf.Clamp01(throttle + throttleAxis);
            float throttleResponse = flightProfile != null ? flightProfile.throttleResponse : 0.8f;
            throttle = Mathf.MoveTowards(throttle, targetThrottle, Mathf.Max(0.01f, throttleResponse) * Time.deltaTime);

            float pitch = 0f;
            if (Input.GetKey(pitchDownKey)) pitch += 1f;
            if (Input.GetKey(pitchUpKey)) pitch -= 1f;

            float yaw = 0f;
            if (Input.GetKey(yawRightKey)) yaw += 1f;
            if (Input.GetKey(yawLeftKey)) yaw -= 1f;

            if (pilotCamera != null)
            {
                Vector3 cameraDirection = transform.InverseTransformDirection(pilotCamera.transform.forward);
                pitch -= cameraDirection.y;
                yaw += cameraDirection.x;
            }

            float roll = 0f;
            if (Input.GetKey(rollRightKey)) roll += 1f;
            if (Input.GetKey(rollLeftKey)) roll -= 1f;

            float response = flightProfile != null ? flightProfile.controlResponse : 3.5f;
            Vector3 targetControl = new Vector3(Mathf.Clamp(roll, -1f, 1f), Mathf.Clamp(pitch, -1f, 1f), Mathf.Clamp(yaw, -1f, 1f));
            controlInput = Vector3.Lerp(controlInput, targetControl, response * Time.deltaTime);

            verticalInput = 0f;
            if (Input.GetKey(ascendKey)) verticalInput += 1f;
            if (Input.GetKey(descendKey)) verticalInput -= 1f;

            afterburnerActive = Input.GetKey(afterburnerKey);

            // Nachbrenner nur beim Einschalten melden, nicht jeden Frame
            if (afterburnerActive != afterburnerWasActive)
            {
                afterburnerWasActive = afterburnerActive;
                if (afterburnerActive) PlayFeedback(ActionId.JetAfterburner);
            }

            // VTOL nur wenn erlaubt und (fast) stillstanden oder im Senkrechtmodus
            verticalMode = flightProfile != null && flightProfile.canVerticalTakeOff && (verticalMode || currentSpeed < 20f);
            if (flightProfile != null && !flightProfile.canVerticalTakeOff) verticalMode = false;
        }

        private void ApplyFlight(float dt)
        {
            var p = flightProfile;
            if (p == null) return;

            if (state == JetState.Ready) state = JetState.Flying;

            // --- Rotation (Flugzeugachse, relativ zum eigenen Raum) ---
            float pitchDelta = controlInput.y * p.pitchRate * dt;
            float yawDelta = controlInput.z * p.yawRate * dt;
            float rollDelta = controlInput.x * p.rollRate * dt;

            transform.Rotate(Vector3.right, pitchDelta, Space.Self);
            transform.Rotate(Vector3.up, yawDelta, Space.Self);

            // Roll ueber das visuelle Modell, damit die Kamera nicht mitkippt (angenehmer)
            if (visualRoot != null)
            {
                Vector3 euler = visualRoot.localEulerAngles;
                euler.z = Mathf.LerpAngle(euler.z, -controlInput.x * 60f, p.controlResponse * dt);
                visualRoot.localEulerAngles = euler;
            }

            // --- Geschwindigkeit ---
            float thrust = p.baseThrust * throttle;
            if (afterburnerActive) thrust *= p.afterburnerMultiplier;

            currentSpeed = Mathf.MoveTowards(currentSpeed, p.maxForwardSpeed * throttle, thrust * dt);
            currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, p.brakeAcceleration * dt * (throttle <= 0.01f ? 1f : 0f));

            // --- Position ---
            Vector3 velocity = transform.forward * currentSpeed;

            // Schwerkraft wirkt, abhaengig von der Vorwaertsfahrt (Auftrieb)
            float lift = Mathf.InverseLerp(0f, p.takeoffSpeed, currentSpeed);
            float gravityEffect = p.gravityInfluence * (1f - lift);
            velocity += Vector3.down * 9.81f * gravityEffect;

            // Vertikaler Schub (VTOL)
            if (verticalMode && p.verticalThrust > 0f)
            {
                velocity += Vector3.up * verticalInput * p.verticalThrust;
            }

            Vector3 motion = velocity * dt;

            // --- Kollision ---
            if (motion.sqrMagnitude > 0.0001f)
            {
                LayerMask mask = collisionLayers & ~ignoreLayers;
                if (TryGetFlightCollision(motion.normalized, motion.magnitude, mask, out RaycastHit hit))
                {
                    bool groundContact = hit.normal.y >= 0.55f && Vector3.Dot(motion, hit.normal) < 0f
                        && currentSpeed <= p.crashSpeedThreshold;
                    Vector3 clippedMotion = motion.normalized * Mathf.Max(0f, hit.distance - 0.02f);
                    transform.position += clippedMotion;

                    if (groundContact)
                    {
                        if (wasAirborne) PlayFeedback(ActionId.JetLanding);
                        wasAirborne = false;
                        if (throttle <= 0.05f)
                        {
                            currentSpeed = 0f;
                        }
                        else
                        {
                            Vector3 remainingMotion = motion - clippedMotion;
                            transform.position += Vector3.ProjectOnPlane(remainingMotion, hit.normal);
                        }
                    }
                    else
                    {
                        PlayFeedback(ActionId.JetCrash);
                        currentSpeed *= currentSpeed > p.crashSpeedThreshold ? 0.2f : 0.5f;
                    }
                    return;
                }
            }

            transform.position += motion;

            // --- Abheben / Landen erkennen ---
            UpdateAirborneState(p);

            // --- Treibstoff ---
            ConsumeFuel(dt, p);
        }

        private bool TryGetFlightCollision(Vector3 direction, float distance, LayerMask mask, out RaycastHit closestHit)
        {
            int hitCount = Physics.SphereCastNonAlloc(transform.position, flightProfile.collisionRadius, direction,
                flightCollisionBuffer, distance, mask, QueryTriggerInteraction.Ignore);

            closestHit = default;
            float closestDistance = float.PositiveInfinity;
            bool foundHit = false;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit candidate = flightCollisionBuffer[i];
                if (candidate.collider == null || candidate.collider.transform.root == transform.root) continue;
                if (candidate.distance >= closestDistance) continue;

                closestDistance = candidate.distance;
                closestHit = candidate;
                foundHit = true;
            }

            return foundHit;
        }

        /// <summary>
        /// Meldet Abheben und Landung genau einmal, damit die zugehoerigen
        /// Sound-/Animations-Slots nicht jeden Frame feuern.
        /// </summary>
        private void UpdateAirborneState(JetFlightProfile p)
        {
            bool grounded = Physics.Raycast(transform.position, Vector3.down, out _, p.groundProximity * 2f, collisionLayers & ~ignoreLayers);

            if (wasAirborne && grounded)
            {
                PlayFeedback(ActionId.JetLanding);
                wasAirborne = false;
            }
            else if (!wasAirborne && !grounded)
            {
                PlayFeedback(ActionId.JetTakeoff);
                wasAirborne = true;
            }

            // Triebwerksschleife folgt dem Schub
            feedback?.SetLoopIntensity(Mathf.Max(0.25f, throttle * 0.6f + 0.4f));
        }

        private void ConsumeFuel(float dt, JetFlightProfile p)
        {
            if (p.fuelBurnPerSecond <= 0f) return;

            var run = WAD.Core.RunStateManager.Instance;
            if (run == null) return;

            float burn = p.fuelBurnPerSecond * throttle * dt;
            if (afterburnerActive && p.afterburnerBurnsExtra) burn *= p.afterburnerMultiplier;

            if (burn <= 0f) return;

            // Treibstoff ist ein WEICHER Vorrat: Sinkt er unter 0 (Startwert 0,
            // keiner verdient), verliert der Jet NICHT den gesamten Schub -
            // sonst "haengt" er nur noch senkrecht in der Luft statt zu fliegen.
            // Ohne Treibstoff fliesst er normal weiter, nur der Nachbrenner
            // bleibt gesperrt, solange der Vorrat leer ist.
            run.jetFuel = Mathf.Max(0f, run.jetFuel - burn);

            // Nachbrenner nur mit Treibstoff
            if (run.jetFuel <= 0f && afterburnerActive) afterburnerActive = false;
        }

        private void PlayFeedback(ActionId action)
        {
            feedback?.Play(action);
        }

        /// <summary> Von aussen (z.B. Waffensystem) genutzter Zugriff auf den Feedback-Player. </summary>
        public void PlayAction(ActionId action) => PlayFeedback(action);

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            float radius = flightProfile != null ? flightProfile.collisionRadius : 3f;
            Gizmos.DrawWireSphere(transform.position, radius);

            Vector3 camOffset = cockpitCameraPoint != null ? cockpitCameraPoint.position : transform.position + (flightProfile != null ? flightProfile.cameraLocalOffset : Vector3.up * 1.6f);
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireCube(camOffset, Vector3.one * 0.3f);
            Gizmos.DrawLine(transform.position, camOffset);
        }
    }
}

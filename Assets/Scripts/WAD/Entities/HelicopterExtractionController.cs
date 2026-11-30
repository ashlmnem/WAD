using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using WAD.Core;
using WAD.Enemies;
using WAD.Player;

namespace WAD.Entities
{
    /// <summary>
    /// Regelt den Absturz-/Abhol-/Exit-Flug eines Helikopters, den Entity-001srp
    /// nach dem Leuchtraketen-Schuss ruft. Neuer Ablauf (Spieler wird NIE
    /// geparentet - sein Modell/Kamera bleibt unangetastet):
    ///
    ///   FLYING_IN      - Der Heli erscheint weit im SÜDEN (Spawn in Entity001srp)
    ///                    und fliegt mit `arrivalDelay` Verzoegerung auf den Spieler zu.
    ///   FIRE_SUPPORT   - Der Heli schwebt hoch ueber dem Spieler und beschiest
    ///                    die angreifende Death-Insurgency-Gruppe. Er lander NICHT,
    ///                    solange diese Gruppe nicht restlos besiegt ist.
    ///   APPROACHING    - Gruppe besiegt: der Heli sinkt auf `approachHeight` herab
    ///                    (Landungs-Animation/-Ton), ab jetzt kann der Spieler einsteigen.
    ///   BOARDING       - Sobald der Spieler innerhalb `seatRadius` am Sitzpunkt
    ///                    steht und F drueckt, wird er versetzt: Bewegung deaktiviert,
    ///                    jede Frame folgt seine Position dem `seatOffset`/`seatPoint`
    ///                    (KEIN SetParent - Modell und Kamera bleiben unversehrt).
    ///   FLYING_TO_EXIT - Der Heli steigt auf `cruiseAltitude`, fliegt zum Zielpunkt
    ///                    (northExitPoint oder boardPos + flightDirection*distance).
    ///   ROPE_DESCENT   - Ueber dem Ziel haengt der Heli ein Seil herunter; der
    ///                    Spieler rutscht daran zum Boden ab.
    ///   DONE           - Boden erreicht, exitCondition.MarkUsed() ist ausgeloest.
    ///
    /// Alle Werte sind im Inspector einstellbar; kein Code noetig.
    /// </summary>
    public class HelicopterExtractionController : MonoBehaviour
    {
        public enum ExtractionState
        {
            FlyingIn,
            FireSupportHold,
            Approaching,
            Boarding,
            FlyingToExit,
            RopeDescent,
            Done
        }

        [Header("Anflug von Sueden")]
        [Tooltip("Verzoegerung nach dem Spawn, bis der Heli auf den Spieler zufliegt.")]
        public float arrivalDelay = 8f;
        [Tooltip("Fluggeschwindigkeit beim Anflug von Sueden.")]
        public float approachFlySpeed = 30f;
        [Tooltip("Hoehe, in der der Heli waehrend der Feuerunterstuetzung schwebt (ueber dem Boden).")]
        public float fireSupportAltitude = 45f;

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
        public float flightDistance = 350f;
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

        // Seil-Dehnung (autostretchRope): intern gecachter Basis-Zustand, damit ein
        // Elternteil/öffentlicher localScale des Seils nicht beim Messen verfaelscht wird.
        private Vector3 ropeBaseLocalScale = Vector3.one;
        private Vector3 ropeBaseLocalPosition;
        private float ropeBaseLength;
        private bool ropeMeasureDone;

        // Fester Landepunkt (einmal bei Start bestimmt): der Heli naehert sich diesem
        // Punkt, setzt dort auf und folgt dem Spieler NICHT. Verhindert, dass der Heli
        // "auf dem Kopf" des Spielers landet und die Kamera/den Spieler mitnimmt.
        // Landing-Gate-Kampf und Feuerunterstuetzung laufen separat vom Spieler-Punkt.
        private Vector3 fixedLandingSpot;
        private bool landingSpotReady;

        public ExtractionState State => state;
        public bool IsSeated => isSeated;

        private void Start()
        {
            if (player == null) player = FindPlayer();
            movementController = player != null ? player.GetComponent<TarkovMovementController>() : null;
            playerController = player != null ? player.GetComponent<CharacterController>() : null;

            // Der Heli wird rein kinematisch/animiert bewegt (transform.position pro
            // Frame). Seine grossen Deko-Kollider (Rotor laenger als eine Hauswand)
            // sind KEINE Solid-Bodies - als statische Collider wuerden sie beim
            // Heli-Collider-Handling:
            //  - Grosse Child-Collider (Rumpf-Form, Rotor >20m usw.) werden Trigger,
            //    damit sie nicht beim schnellen kinematischen Bewegen (transform.position)
            //    mit Terrain/Gebaeuden in den Kontakt-Resolver geraten und den Heli
            //    zum Vibrieren bringen (= kein Schueteln beim Seil-Abstieg), aber fuer
            //    Raycasts jederzeit tatsaechlich vorhanden bleiben.
            //  - Der ROOT-Collider (falls vorhanden) bleibt dagegen FEST (kein Trigger):
            //    so hat der Heli spuerbar eine Kollision/Masse und der Spieler kann
            //    nicht durch die wohlige Hueille laufen. Da der Heli KEIN Rigidbody hat,
            //    ist der Root-Collider statisch und erzeugt kein eigenes Schueteln.)
            //    Beispiel: Wird der Heli (falls vorhanden) zuletzt auf Trigger gesetzt,
            //    so wird der Root-Collider danach wieder auf fest zurueckgesetzt.
            var localColliders = GetComponentsInChildren<Collider>();
            for (int i = 0; i < localColliders.Length; i++) localColliders[i].isTrigger = true;
            // Root-Collider wieder fest machen (diesen hat der Spieler bereits sichtbar):
            Collider rootCol = GetComponent<Collider>();
            if (rootCol != null) rootCol.isTrigger = false;

            hoverPos = ComputeHoverPosition(transform.position);
            exitPoint = ComputeExitPoint();

            // FESTEN Landepunkt einmal bestimmen: nah am Spieler, aber versetzt nach
            // vorn ("in Sicht-/Einstiegsrichtung"), auf validem Boden. Der Heli steuert
            // diesen Punkt an und bleibt dort - er folgt dem Spieler nicht mehr.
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
            }
        }

        #region Anflug + Feuerunterstuetzungs-Gate

        private void TickFlyingIn()
        {
            stateTimer -= Time.deltaTime;
            if (stateTimer > 0f) return;

            // Anflug von Sueden: horizontal auf den Hoverpunkt ueber dem Spieler zu.
            if (player == null) player = FindPlayer();
            if (player == null) { hoverPos = ComputeHoverPosition(transform.position); return; }

            hoverPos = ComputeHoverPosition(player.position);

            Vector3 target = new Vector3(hoverPos.x, hoverPos.y, hoverPos.z);
            transform.position = Vector3.MoveTowards(transform.position, target, approachFlySpeed * Time.deltaTime);

            // Flach-Distanz (sqrt-frei) gegen "am Ziel angekommen" pruefen.
            if (FlatSqrDistance(transform.position, target) < 16f) // 4^2
            {
                state = ExtractionState.FireSupportHold;
            }
        }

        private void TickFireSupportHold()
        {
            // Schwebt und gibt Feuerunterstuetzung. Landet NICHT, bis die ganze
            // Insurgenten-Gruppe besiegt ist. Falls keine Gruppe gesetzt ist,
            // darf er sofort weiter (robust).
            if (!IsGroupDefeated()) return;

            state = ExtractionState.Approaching;
            hasTriggeredLanding = false;
        }

        private bool IsGroupDefeated()
        {
            // Ohne aktives Lande-Gate immer erlaubt (kein Insurgenten-Kampf konfiguriert).
            if (!landingGateEnabled) return true;

            // Gate AEIN, aber Gruppe noch nicht erzeugt/leer -> weiter warten, damit
            // der Heli nicht landet, bevor die Gruppe gespawnt ist.
            if (insurgentGroup == null || insurgentGroup.Count == 0) return false;

            // Referenzen auf zugruende gerichtete Gegner bereinigen; solange noch
            // ein lebender dabei ist, ist das Gate geschlossen. (Zerstoerte Go entfernt,
            // Getoetete haben CurrentState == Dead.)
            insurgentGroup.RemoveAll(g => g == null);
            insurgentGroup.RemoveAll(g => g.CurrentState == EnemyState.Dead);

            return insurgentGroup.Count == 0;
        }

        #endregion

        #region Landen / Einsteigen (Sitzpunkt, KEIN Parenting)

        private void TickApproaching()
        {
            // Landungs-Animation/-Ton genau einmal ausloesen.
            if (!hasTriggeredLanding)
            {
                hasTriggeredLanding = true;
                TriggerLandingAnim(true);
                PlayClip(landingAudioClip);
            }

            // Sinkt auf approachHeight ueber dem Spieler herab.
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
            // Der Heli BLEIBT an seinem festen Landepunkt stehen und folgt dem Spieler
            // NICHT. Nur sanft nachfuehren, damit er nicht im Boden oder Weg einsinkt.
            if (player != null)
            {
                Vector3 holdTarget = ComputeApproachPosition();
                Vector3 smoothTarget = Vector3.Lerp(transform.position, holdTarget, 4f * Time.deltaTime);
                // Vertikal nicht abrutschen, horizontal auf den Haltepunkt zentrieren.
                Vector3 flatHold = new Vector3(holdTarget.x, smoothTarget.y, holdTarget.z);
                transform.position = flatHold;
            }

            if (isSeated)
            {
                FollowSeatPoint();
                return;
            }

            // Ist der Spieler nah genug bei der Sitz-Stelle -> F-Aufforderung + Einsteigen.
            // Wichtig: Der Heli WARTET so lange an seinem Landepunkt, bis der Spieler
            // eingestiegen ist (F). Er fliegt NIE leer davon - das Einsteigen ist der
            // einzige Weg, den Transfer zu starten. Ohne Sitzkontakt bleibt er einfach
            // schweben, statt den Spieler stehen zu lassen.
            if (PlayerNearSeat())
            {
                if (Input.GetKeyDown(KeyCode.F)) BecomeSeated();
            }
        }

        /// <summary> F-Prompt wird in der OnGUI-Schicht gezeichnet. </summary>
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

            // Bewegung blockieren, OHNE den Transform zu reparentieren.
            if (movementController == null) movementController = player.GetComponent<TarkovMovementController>();
            if (movementController != null) movementController.enabled = false;
            if (playerController == null) playerController = player.GetComponent<CharacterController>();
            if (playerController != null) playerController.enabled = false;

            isSeated = true;

            // Beim Einsteigen geht der Flug los (Exit-Ziel frisch relativ zur
            // Einstiegsposition setzen, falls kein northExitPoint gesetzt ist).
            exitPoint = ComputeExitPoint();
            state = ExtractionState.FlyingToExit;
            BeginFlightAnim();
        }

        private void ExitSeat()
        {
            // Spieler wieder frei bewegen (beim Drop-Off oder durch erneutes F).
            isSeated = false;
            if (movementController != null) movementController.enabled = true;
            if (playerController != null) playerController.enabled = true;
        }

        /// <summary> Laesst den (gesessenen) Spieler jede Frame der Sitz-Stelle folgen - ohne Parenting. </summary>
        private void FollowSeatPoint()
        {
            if (player == null) return;

            Vector3 seatPos = SeatWorldPosition();
            // Sanft nachziehen, damit Kamera/Modell nicht ruckeln.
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
            // Solange der Spieler sitzt, folgt er dem Heli.
            if (isSeated) FollowSeatPoint();

            // 1) Steigen auf Kreuzfahrt-Hoehe.
            if (transform.position.y < cruiseAltitude)
            {
                float y = Mathf.MoveTowards(transform.position.y, cruiseAltitude, flySpeed * Time.deltaTime);
                Vector3 pos = transform.position;
                pos.y = y;
                transform.position = pos;
                return;
            }

            // Horizontaler Abstand zum Exit (nur X/Z) - einmal pro Frame, sqrt-frei.
            float hDistSqr = FlatSqrDistance(transform.position, exitPoint);
            float arrivalDistanceSqr = arrivalDistance * arrivalDistance;

            // 2) Solange noch NICHT im Ankunftsradius: horizontal dem Ziel (ueber
            // dem Exit) naehern. Sobald drin, NICHT mehr weiterfahren - sonst kaempft
            // die horizontale/y-Kreuzfahrt jeden Frame mit dem Abstiegssetzen unten
            // (MoveTowards schraubt y Richtung cruiseAltitude, unten zurueck auf
            // ropeHoverHeight) und der Heli vibriert am Zielpunkt.
            if (hDistSqr > arrivalDistanceSqr)
            {
                Vector3 cruiseTarget = new Vector3(exitPoint.x, cruiseAltitude, exitPoint.z);
                transform.position = Vector3.MoveTowards(transform.position, cruiseTarget, flySpeed * Time.deltaTime);
            }

            // 3) Ueber dem Ziel angekommen: geschmeidig auf ropeHoverHeight ueber dem
            // Drop-Punkt absenken. Exponentiell glaetten und am Ende exakt fangen
            // (kein Oszillieren um die +/-1m-Schwelle = kein Schueteln). Die Ziel-Hoehe
            // wird JEDEN Frame an den echten Boden unter dem Exit gekoppelt (nicht an
            // den beim Einsteigen gespeicherten exitPoint.y) - so schwebt der Heli
            // immer ueber realem Terrain und kollidiert nicht mit Hoehenunterschieden.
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
                    // (Der Heli ist hier NUR, wenn der Spieler tatsaechlich sitzt -
                    // er fliegt nie leer davon. Deshalb direkt zum Seil-Rutsch.)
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
            // Seil herunterhaengen + Abrutsch-Zustand starten.
            if (ropeVisual != null)
            {
                ropeVisual.SetActive(true);
                AutostretchRope();
            }
            sliding = true;
            slideTimer = 0f;
        }

        // Dehnt das Seil so, dass es vom Seil-Pivot (ropeAttachPoint; wenn leer der
        // Seil-Position selbst) bis zum echten Boden unter dem Drop-Punkt reicht. Die
        // reale Bodenhoehe wird per Raycast ermittelt, damit das Seil nie ueber einer
        // Kante/Luecke "in der Luft endet".
        //
        // Das Seil-Modell ist ein Center-Pivot-Objekt (z.B. Capsule): der
        // Seilmittelpunkt wird auf (Anschlagpunkt + Boden) / 2 gesetzt und das Seil
        // entlang der Seilachse genau so viel wie noetig gestreckt. So haengt das
        // Seil immer exakt oben am Seil-Pivot und unten am Boden, egal wie der
        // Heli schwebt oder wo das Modell im Prefab steht.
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

            // Obere Anschlagposition (Seil-Pivot) und echter Boden unter dem Drop-Punkt.
            Vector3 top = (ropeAttachPoint != null) ? ropeAttachPoint.position : ropeXform.position;
            float groundY = RealGroundY(exitPoint);
            float needed = Mathf.Max(0.2f, top.y - groundY);

            // Seil-Mittelpunkt haengt genau zwischen Anschlagpunkt und Boden.
            Vector3 mid = new Vector3(top.x, top.y - needed * 0.5f, top.z);

            // Skaliere nur die dominante Komponente der Seilachse um den Faktor
            // Benoetigt/Basis; die anderen Komponenten bleiben unveraendert.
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
                // Warten, bis der Spieler (z.B. nach erneutem F) rutschen kann.
                return;
            }

            // Seil waehrend des Rutschens stets bis zum Boden gestreckt halten
            // (naechtigt bei groesseren Hoehenaenderungen / Nachsetzen).
            if (ropeVisual != null && ropeVisual.activeSelf) AutostretchRope();

            if (player == null) player = FindPlayer();

            // Spieler gleitet am Seil hinab: Hoehe interpolieren, horizontal haelt
            // er dort, wo das Seil haengt (ueber dem Exit-Punkt). Der Bodenzielwert
            // wird JEDEN Frame per Raycast auf echten Boden ermittelt, damit er nie
            // durch ein Loch/ueber einer Kante ins Leere rutscht.
            slideTimer += Time.deltaTime;
            float t = Mathf.Clamp01(slideTimer / Mathf.Max(0.1f, slideDuration));
            float seatY = SeatWorldPosition().y;
            float groundY = RealGroundY(exitPoint);

            if (player != null)
            {
                Vector3 dropPos = new Vector3(exitPoint.x, Mathf.Lerp(seatY, groundY, t), exitPoint.z);
                player.position = dropPos;
                SetGroundContact(player.position);
            }

            if (t >= 1f)
            {
                // Boden erreicht: aussteigen lassen und Exit freigeben.
                ExitSeat();
                if (ropeVisual != null) ropeVisual.SetActive(false);
                state = ExtractionState.Done;
                exitCondition?.MarkUsed();
            }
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
            // FESTER Landepunkt: der Heli steuert einmalig einen Punkt nah (aber NICHT
            // auf) dem Spieler an und bleibt dort, statt den Spieler zu verfolgen.
            // Das verhindert, dass die Maschine "auf dem Kopf" des Spielers landet.
            if (landingSpotReady)
            {
                Vector3 ground = ProjectToGround(fixedLandingSpot);
                return ground + Vector3.up * approachHeight;
            }

            // Fallback (falls Start() noch nicht lief): fester Punkt sofort bestimmen.
            ComputeFixedLandingSpot();
            if (landingSpotReady)
            {
                Vector3 ground = ProjectToGround(fixedLandingSpot);
                return ground + Vector3.up * approachHeight;
            }

            return transform.position;
        }

        /// <summary> Quadrierte horizontale (X/Z) Distanz zwischen zwei Punkten -
        /// sqrt-frei, fuer Distanzvergleiche in heissen Flug-Loops (spart eine
        /// Floating-Point-Wurzel pro Frame im kritischen Heli-Flugzustand). </summary>
        private float FlatSqrDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return dx * dx + dz * dz;
        }

        /// <summary> Bestimmt den festen Landepunkt EINMAL: nahe am Spieler, aber um
        /// landingOffset in Anflugrichtung (vom Sueden) versetzt, auf validem Boden.
        /// So landet der Heli 'neben' dem Spieler, nicht auf ihm. </summary>
        private void ComputeFixedLandingSpot()
        {
            Vector3 basePos = player != null ? player.position : transform.position;
            Vector3 ground = ProjectToGround(basePos);

            // Anflugrichtung = Richtung, aus der der Heli kommt (suedlich, +flightDirection).
            // Landepunkt liegt VOR dem Spieler in dieser Richtung, damit die Tuer/der
            // Sitzplan vom Spieler aus erreichbar bleibt.
            Vector3 dir = flightDirection.normalized;
            if (dir.sqrMagnitude < 0.001f) dir = Vector3.forward;

            // Auf den Boden projizieren, damit der Punkt wirklich am Boden liegt.
            Vector3 spot = ground + dir * Mathf.Max(0f, landingOffset);
            fixedLandingSpot = ProjectToGround(spot);
            landingSpotReady = true;
        }

        /// <summary> Hoverpunkt in Feuerunterstuetzungs-Hoehe ueber einem Bodenpunkt. </summary>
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

        /// <summary> Ermittelt die echte Bodenhoehe an einer Stelle (Raycast nach unten).
        /// Liefert approx.y, wenn kein Boden gefunden wird - nie tiefer als der Spieler. </summary>
        private float RealGroundY(Vector3 approx)
        {
            if (Physics.Raycast(approx, Vector3.down, out RaycastHit hit, 400f, ~0, QueryTriggerInteraction.Ignore))
                return hit.point.y;
            return approx.y;
        }

        /// <summary> HLT den Spieler waagerecht am Boden (verhindert, dass er beim
        /// Seil/Folgen in die Luft kippt oder durch den Boden faellt), indem er den
        /// Spieler IMMER auf echten Boden (bzw. seine Hoehe, wenn kein Boden da ist)
        /// positioniert. </summary>
        private void SetGroundContact(Vector3 prepared)
        {
            if (player == null) return;

            // Erst nahen Boden (1.2m) suchen - dann sanft aufsetzen.
            if (Physics.Raycast(prepared + Vector3.up * 0.5f, Vector3.down, out RaycastHit nearHit,
                                1.2f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (nearHit.transform.root != player.root)
                {
                    player.position = new Vector3(prepared.x, nearHit.point.y + 0.01f, prepared.z);
                    return;
                }
            }

            // Kein Boden in 1.2m: nur dann? Nein - der Spieler darf NIEMALS fallen.
            // Der Character Controller bleibt eingeschaltet, solange wir nur horizontal
            // und mit echtem Boden arbeiten. Ohne Boden schwebt er am Sitzpunkt weiter
            // (gehoert zum "Sitzen"); erst beim Aussteigen setzt TickRopeDescent ihn
            // auf RealGroundY. Hier nichts Aendern, damit kein Absacken entsteht.
        }

        private Transform FindPlayer()
        {
            var movement = FindFirstObjectByType<TarkovMovementController>();
            return movement != null ? movement.transform : null;
        }

        // Wiederverwendeter Puffer fuer die Spawn-Erreichbarkeits-Pruefung
        // (NavMesh.CalculatePath). Vermeidet Allokation pro Kandidaten/Frame.
        // NICHT als Feld-Initialisierer anlegen: der NavMeshPath-Konstruktor ruft
        // Unity-API (InitializeNavMeshPath), das in einer MonoBehaviour-Ctor-/
        // Feld-Initialisierung verboten ist ("UnityException") und den Heli beim
        // Instantiate kaputt macht. Initialisierung erfolgt stattdessen in Awake().
        private NavMeshPath spawnCheckPath;

        private void Awake()
        {
            spawnCheckPath = new NavMeshPath();
        }

        /// <summary> Spawnt die angreifende Death-Insurgency-Gruppe nach kurzer
        /// Verzoegerung und registriert sie als Lande-Gate (insurgentGroup) sowie
        /// als Feuerunterstuetzungs-Ziel. Wird von Entity001srp aufgerufen und
        /// laeuft HIER (auf dem Heli), damit die Gruppe ueberlebt, selbst wenn die
        /// Flare-Gun. das ruft, sofort zerstoert wird. Siehe Aufrufer. </summary>
        public void StartInsurgentGroupSpawn(GameObject prefab, int count, Vector3 center,
            Transform playerTrans, float spawnDistance, float spread, float delay,
            HelicopterFireSupport fireSupport)
        {
            StartCoroutine(SpawnInsurgentGroupRoutine(prefab, count, center, playerTrans,
                spawnDistance, spread, delay, fireSupport));
        }

        private IEnumerator SpawnInsurgentGroupRoutine(GameObject prefab, int count, Vector3 center,
            Transform playerTrans, float spawnDistance, float spread, float delay,
            HelicopterFireSupport fireSupport)
        {
            if (prefab == null || count <= 0) yield break;
            if (delay > 0f) yield return new WaitForSeconds(delay);

            // Defensive: der NavMesh-Puffer darf nie fehlen, sonst wirft jede
            // Erreichbarkeitspruefung eine NRE und die Gruppe spat - nie.
            if (spawnCheckPath == null) spawnCheckPath = new NavMeshPath();

            // Jeder Gegner MUSS auf gangbarem, erreichbarem Terrain spawnen:
            // laegt der Rohe-Pos 'center + forward*spawnDistance' z.B. in einem
            // Haus, ist sein NavMeshAgent nicht auf dem Mesh (oder er ist vom
            // Spieler aus nicht erreichbar) und jede SetDestination scheitert -
            // der Gegner steht dann fuer immer still und keiner kann durch die
            // Waende hindurchschiessen. Deshalb zuerst eine gueltige Position
            // suchen (NavMesh + freie Luft + Weg zum Spieler).
            var group = new List<EnemyController>(count);
            Transform playerFind = FindPlayer();
            Vector3 playerPos = playerTrans != null
                ? playerTrans.position
                : (playerFind != null ? playerFind.position : center);

            // Freie-Luft-Pruefung gilt nur, wenn der SPIELER selbst unter freiem
            // Himmel steht. Steht er in einem Haus, waere die Decke ueber jedem
            // Kandidaten in seiner Nahe - alle Kandidaten wuerden abgelehnt und
            // die Rohe-Pos (mglw. im Haus) wuerde als Fallback genommen. Dafur
            // reichen dann NavMesh + kompletter Weg zum Spieler.
            bool playerHasOpenSky = !Physics.Raycast(
                playerPos + Vector3.up * 0.5f, Vector3.up, 25f, -1);

            for (int i = 0; i < count; i++)
            {
                Vector3 offset = Random.insideUnitSphere * spread;
                offset.y = 0f;
                Vector3 rawPos = center + Vector3.forward * spawnDistance + offset;
                Vector3 spawnPos = FindNavMeshSpawnPosition(rawPos, center, playerPos, spawnDistance, spread, playerHasOpenSky);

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
            if (fireSupport != null) fireSupport.targetOverride = group;
        }

        /// <summary>
        /// Findet eine gueltige Insurgenten-Spawn-Position. Eine Position gilt nur,
        /// wenn sie (a) auf dem NavMesh liegt, (b) unter freiem Himmel ist (keine
        /// Wand/Wanne ueber dem Kopf) und (c) einen kompletten NavMesh-Weg zum
        /// Spieler hat - sonst wuerde der Gegner in einem Haus stehen und weder
        /// losruesten koennen, noch k o n n t e man ihn durch die Waende nicht
        /// erreichen. Suche: erst die Wunsch-Rohe-Pos, danach konzentrische
        /// Spiralen vom Spawn-Ring nach innen. Fallback: Rohe-Pos (besser spawnen
        /// als nie).
        /// </summary>
        private Vector3 FindNavMeshSpawnPosition(Vector3 rawPos, Vector3 spawnCenter, Vector3 playerPos,
            float spawnDistance, float spread, bool playerHasOpenSky)
        {
            Vector3 candidate = rawPos;
            if (AcceptSpawnCandidate(candidate, playerPos, spread, playerHasOpenSky))
                return candidate;

            // Spirale: mehrere Radien von der vollen Spawn-Distanz nach innen.
            float[] radii = { spawnDistance, spawnDistance * 0.75f, spawnDistance * 0.5f, spawnDistance * 0.3f };
            foreach (float r in radii)
            {
                if (r <= 0f) continue;
                Vector3 basePos = spawnCenter + Vector3.forward * r;
                for (int t = 0; t < 4; t++)
                {
                    Vector3 offset = Random.insideUnitSphere * spread;
                    offset.y = 0f;
                    candidate = basePos + offset;
                    if (AcceptSpawnCandidate(candidate, playerPos, spread, playerHasOpenSky))
                        return candidate;
                }
            }

            Debug.LogWarning("[HelicopterExtractionController] Kein gueltiger Insurgenten-Spawn (NavMesh + freie Luft + Weg zum Spieler) in der Nahe - Gegner an Rohe-Pos gespawnt. NavMesh-Abdeckung in dieser Zone pruefen.");
            return rawPos;
        }

        /// <summary> True, wenn die Position gangbar, unter freiem Himmel und zum
        /// Spieler erreichbar ist. </summary>
        private bool AcceptSpawnCandidate(Vector3 candidate, Vector3 playerPos, float spread,
            bool playerHasOpenSky)
        {
            // (a) Auf dem NavMesh sein (naechsten Punkt nehmen).
            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, spread, NavMesh.AllAreas))
                return false;

            // (b) Freie Luft ueber dem Kopf - schliesst Spawns in geschlossenen
            // Hausern/Decken aus. NUR wenn der Spieler selbst unter freiem Himmel
            // steht (sonst waere die Decke ueber ALLEN Kandidaten und alle wuerden
            // abgelehnt -> Fallback in die Waende). -1 = alle Layer pruefen.
            if (playerHasOpenSky)
            {
                Vector3 probe = hit.position + Vector3.up * 0.5f;
                if (Physics.Raycast(probe, Vector3.up, 25f, -1))
                    return false;
            }

            // (c) Kompletter Weg zum Spieler - schliesst abgebaute/geschlossene
            // Gebiete aus, in die der Agent nie hineinfindet.
            // Defensive Null-Prüfung: wird Awake() aus irgendeinem Grund noch nicht
            // ausgeführt, nie gegen einen leeren Puffer rechnen (sonst NRE).
            if (spawnCheckPath == null) spawnCheckPath = new NavMeshPath();
            NavMesh.CalculatePath(hit.position, playerPos, NavMesh.AllAreas, spawnCheckPath);
            return spawnCheckPath.status == NavMeshPathStatus.PathComplete;
        }

        #endregion

        #region OnGUI (Eingestiegen-Aufforderung) + Gizmos

        private void OnGUI()
        {
            // Erst im Boarding-Zustand und wenn der Spieler noch nicht sitzt eine
            // klare Aufforderung anzeigen.
            if (state != ExtractionState.Boarding) return;
            if (isSeated) return;
            if (!PlayerNearSeat()) return;
            if (player == null) return;

            GUIStyle style = new GUIStyle(GUI.skin.label)
            {
                fontSize = 22,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            style.normal.textColor = Color.yellow;

            float w = 500f;
            GUI.Label(new Rect((Screen.width - w) * 0.5f, Screen.height * 0.55f, w, 40f),
                      "Druecke [F] um am Helikopter einzusteigen", style);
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
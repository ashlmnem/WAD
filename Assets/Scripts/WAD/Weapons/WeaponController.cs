using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using WAD.Player;
using WAD.Weapons.Attachments;
using WAD.Enemies;
using WAD.Inventory.UI;

namespace WAD.Weapons
{
    /// <summary>
    /// Steuert eine einzelne, aktuell ausgeruestete Waffe.
    /// </summary>
    // Animationskomposition (Deterministische Reihenfolge):
    //   Animator (Scripted-Clips) -> WeaponController.LateUpdate:ADS-Lerp
    //   -> prozeduraler Offset (oberste Schicht) -> FirstPersonArmsRig
    //   (Arme folgen, schreibt NICHT mehr an die Waffen-Wurzel).
    // Beide laufen GLEICHZEITIG und koennen sich nicht gegenseitig
    // ueberschreiben, weil nur noch EIN Skript pro Transform schreibet.
    [DefaultExecutionOrder(50)]
    public class WeaponController : MonoBehaviour, WAD.Inventory.IInteractable
    {
        [Header("Daten")]
        public WeaponSO weaponData;

        [Header("Referenzen")]
        public Transform muzzlePoint;
        public Camera playerCamera;
        public TarkovMovementController movementController;
        public FirstPersonCameraLook cameraLook; // fuer Reload-Kamera-Animation
        public WeaponAttachmentManager attachments;
        public PlayerLean playerLean;
        public WAD.Weapons.Casings.ShellCasingEjector casingEjector;

        [Header("Munition")]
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

        [Header("Blindfeuer")]
        public float blindFireSpreadMultiplier = 5f;

        [Header("Near-Miss-Erkennung")]
        public float nearMissDetectionRadius = 0.6f;
        [Header("AI-Hoerbarkeit")]
        [Min(0f)] public float gunshotNoiseRadius = 150f;

        [Header("Rueckstoss")]
        [Min(0f)] public float maxRecoilAccumulated = 8f;

        [Header("Modell-Korrektur")]
        public Transform modelRoot;
        public Vector3 modelRotationOffsetEuler = Vector3.zero;

        [Header("Kanadiertes Zielen (Canted Aim) - Taste B")]
        [Tooltip("WeaponSocket, der beim canted Aiming gekippt wird. Leer = automatisch der Parent der Waffe (wird von PlayerWeaponHolder gesetzt).")]
        public Transform weaponSocket;
        [Tooltip("Seitlicher Kippwinkel in Grad, um den die Waffe beim canted Aiming rotiert wird. 45 = klassische canted-Ausrichtung fuer eine Waffe mit Seitenlaser/Marke.")]
        [Range(0f, 90f)] public float cantedAimAngleDegrees = 45f;
        [Tooltip("Während des canted Aiming deaktiviert, wird die Barrel-to-Crosshair-Korrektur (Hipfire-Adjustment) AUS und es wird entlang der echten (gekippten) Laufachse geschossen, damit Kugeln dem Laser folgen. Standard AUS (false), damit die Hipfire-Zielpräzision auch im canted Modus auf das Fadenkreuz konvergiert; da eine reine Rollung um die Laufachse die Schussrichtung nicht aendert, bleibt die Korrektur dort sinnvoll.")]
        public bool cantedSuppressesMuzzleAlignment = false;
        [Tooltip("Geschwindigkeit, mit der die Waffe in die canted-Ausrichtung kippt (groesser = steifer).")]
        public float cantedAimSmooth = 12f;
        [Tooltip("Taste, die das canted Aiming umschaltet.")]
        public KeyCode cantedAimKey = KeyCode.B;
        [Tooltip("Taste fuer das Nachladen der Kammer bei Bolzen-Nachladewaffen (war B, jetzt X, damit B fuer canted Aiming frei ist).")]
        public KeyCode boltCycleKey = KeyCode.X;

        [Header("Wand-/Ecken-Reaktion (Weapon Tuck + Corner Peek)")]
        [Tooltip("Sobald ein Wand-Collider in den Halte-Vorraum der Waffe ragt, wird die Waffe in die untere Ecke (rechts/unten) gezogen und der Lauf dorthin abgesenkt, statt hochgehoben und zum Himmel gedreht zu werden. Behebt, dass der Lauf bei sehr naher Wand zur Kamera/Gesicht zeigt oder durch die Wand scheint.")]
        public bool useWallReaction = true;
        [Tooltip("Soll die Ecke-Peek-Funktion aktiv sein? Beim Nahekommen eines Ecke/Wandkante ragt der Lauf automatisch um die Kante herum (seitlich verschoben + angestellt), sodass das blinde Schiessen um die Ecke moeglich ist.")]
        public bool useCornerPeek = true;
        [Tooltip("Wie weit (m) von der Kamera nach vorne auf eine Wand geprueft wird. Je groesser, desto frueher reagiert die Waffe.")]
        [Min(0.3f)] public float wallProbeDistance = 1.3f;
        [Tooltip("Radius (m) der Sonden-Collider, damit auch sich seitlich ueberlappende Wandflaechen (Treppen, Kisten) erfasst werden.")]
        [Min(0.05f)] public float wallProbeRadius = 0.22f;
        [Tooltip("Layer, die als Wand gelten (Standard = alle ausser Ignore-Raycast = eigener Layer 2).")]
        public LayerMask wallLayers = ~0;
        [Tooltip("Ab welcher Vorwaerts-Reaktionsstaerke (0..1) die Waffe in die untere Ecke gezogen wird. 0 = schon bei kleinstem Wandkontakt.")]
        [Range(0f, 1f)] public float tuckThreshold = 0.45f;
        [Tooltip("Wie weit die Waffe beim Ecke-Tuck nach unten in die untere Ecke gefahren wird (m).")]
        [Min(0f)] public float tuckDownAmount = 0.22f;
        [Tooltip("Wie weit die Waffe beim Ecke-Tuck seitlich in die Ecke geschoben wird (m).")]
        [Min(0f)] public float tuckSideAmount = 0.16f;
        [Tooltip("Masse, wie stark der Lauf beim Ecke-Tuck nach unten/schraeg geneigt wird (0..1).")]
        [Range(0f, 1f)] public float tuckPitchAmount = 0.65f;
        [Tooltip("Seitlicher Winkel (Grad) vom Blick nach links/vorn bzw. rechts/vorn, unter dem die Ecke-Sonden auslaufen. Bestimmt, ab wann eine Kante seitlich als 'Ecke' gilt.")]
        [Range(10f, 60f)] public float cornerProbeAngle = 32f;
        [Tooltip("Wie weit die Waffe beim Corner-Peek seitlich um die Kante herumgeschoben wird (m).")]
        [Min(0f)] public float peekSideAmount = 0.28f;
        [Tooltip("Gewuenster Mindestabstand der Waffe von einer frontal erkannten Wand.")]
        [Min(0f)] public float wallClearanceDistance = 0.8f;
        [Tooltip("Maximale Rueckwaertsbewegung des WeaponSockets zur Wandvermeidung.")]
        [Min(0f)] public float maxWallPullback = 0.65f;
        [Tooltip("Abstand um MuzzlePoint, in dem ein echter Wand-Collider als Kontakt gilt.")]
        [Min(0.005f)] public float muzzleWallRadius = 0.035f;
        [Tooltip("Zusatzlicher Socket-Abstand, wenn MuzzlePoint direkt in Geometrie steckt.")]
        [Min(0f)] public float muzzleWallPullback = 0.45f;
        [Tooltip("Wie stark der Lauf beim Corner-Peek in die Umgebungskante (seitlich) angestellt wird (0..1).")]
        [Range(0f, 1f)] public float peekTiltAmount = 0.9f;
        [Tooltip("Waehrend einer aktiven Wand-/Ecken-Reaktion wird die Barrel-to-Crosshair-Korrektur DEAKTIVIERT, damit der Lauf um die Ecke (und nicht zur Bildmitte) zeigen bleibt.")]
        public bool suppressMuzzleAlignWhenReacting = true;
        [Tooltip("Wie schnell die Waffe beim Nahekommen/Entfernen reagiert (je groesser desto steifer).")]
        public float wallReactionSmooth = 10f;

        [Header("Feuer-Visierkorrektur")]
        [Tooltip("Hae lt den aktiven Optik- oder Eisenzielpunkt waehrend eines Schussclips auf der Kameramittellinie.")]
        public bool keepAimPointAlignedDuringFire = true;
        [Min(0f)] public float fireAimCorrectionDuration = 0.25f;
        [Min(0f)] public float maxFireAimCorrection = 0.35f;

        [Header("Animations-Komposition (Scripted + prozedural gleichzeitig)")]
        [Tooltip("Wie stark der prozedurale Waffen-Offset (Idle/Wippen aus dem Profile) gedämpft wird, solange ein Scripted-Clip läuft (Nachladen, Inspect etc.). 1 = volle Stärke, 0 = pausiert. Beide laufen weiterhin GLEICHZEITIG, der Offset liegt einfach über dem Clip.")]
        [Range(0f, 1f)]
        public float proceduralScaleDuringScriptedClip = 0.5f;
        [Tooltip("Prozeduraler Offset während eines aktiven Scripted-Clips vollständig AUF den Clip legen (empfohlen) oder komplett überspringen.")]
        public bool applyProceduralOnTopOfScriptedClip = true;

        [Header("ADS-Ausrichtung (XM607-Style)")]
        [Tooltip("Standard-Zielpunkt (Kimme/Korn), falls keine Optik mit eigenem 'ADS_AimPoint' montiert ist - Kind-Transform am Waffen-Root. WICHTIG: bei JEDER Waffe zuweisen, nicht nur bei Waffen mit Optik!")]
        public Transform defaultIronSightAimPoint;
        public float adsPositionLerpSpeed = 10f;
        [Tooltip("Richtet beim Zielen die Optik seitlich exakt an der Bildmitte aus: der seitliche Anteil des 'ADS_AimPoint' wird verworfen und durch die Mittellinie des Optik-Modells ersetzt. Behebt, dass die Waffe seitlich versetzt wirkt, wenn der Aim Point im Optik-Prefab um Millimeter neben der Mitte sitzt. Nur aktivieren, wenn der Optik-Montagepunkt der Waffe auf ihrer Mittellinie liegt.")]
        public bool autoCenterOpticLaterally = true;
        [Tooltip("Dreht die Waffe beim Zielen exakt in Blickrichtung der Kamera (Visierachse = Kamera-Vorwaerts, Oben = Kamera-Oben). Mesh-Frame der Waffen: +Y vor, +Z oben.")]
        public bool alignRotationOnADS = true;
        [Tooltip("Achse des Modells (im Modell-Root-Raum), die beim Zielen nach VORN zeigen soll (= Visierlinie/Laufrichtung). Mesh-Frame der Waffen: +Y.")]
        public Vector3 sightForwardAxis = Vector3.up;
        [Tooltip("Achse des Modells (im Modell-Root-Raum), die beim Zielen nach OBEN zeigen soll. Mesh-Frame der Waffen: +Z.")]
        public Vector3 sightUpAxis = Vector3.forward;
        [Tooltip("Sichtfeld (FOV) der Kamera, wenn NICHT gezielt wird. Vorher fest auf 60 verdrahtet.")]
        public float hipFOV = 60f;

        [Header("Kamera-Nahclip (verhindert Clipping der Waffe beim Zielen)")]
        [Tooltip("Kleinstzulaessige Near-Clipping-Plane der Kamera beim Zielen. Wenn die Optik/der Lauf beim ADS naeher als diese Distanz an die Linse reicht, wurde er am Near-Clip abgeschnitten. Ein kleiner Wert (z.B. 0.005-0.02) haelt die Waffe sichtbar, ohne sie durch die Near-Plane zu clippen.")]
        [Min(0.001f)] public float safeNearClipPlane = 0.01f;
        [Tooltip("Near-Clipping-Plane, auf die zurueckgesetzt wird, wenn nicht mehr gezielt wird (Basiswert der Kamera).")]
        [Min(0.001f)] public float hipNearClipPlane = 0.3f;

        [Header("Mündungs-/Zielpräzision (Barrel-to-Crosshair)")]
        [Tooltip("Aktiviert das System: Die Kamera definiert jeden Frame einen Zielpunkt (dort, wo die Bildmitte hinzeigt), und die Waffe wird so um einen Haltepunkt gedreht, dass die Mündung (MuzzlePoint, Laufachse) EXAKT auf diesen Punkt zielt. Schüsse kommen dann aus dem Lauf, treffen aber genau die Bildmitte statt daneben zu parasallaxen.")]
        public bool enableMuzzleAlignment = true;
        [Tooltip("Distanz, bis zu der der Zielpunkt gesucht wird. Trifft die Bildmitte eine Wand/etwas innerhalb dieser Reichweite, wird der Trefferpunkt genommen; sonst der Punkt in dieser Entfernung entlang des Blickstrahls.")]
        [Min(2f)] public float muzzleAlignDistance = 30f;
        [Tooltip("Maximaler Drehwinkel (Grad), den die Waffe aus ihrer Ruhepose auf den Zielpunkt nachführen darf. 0 = unbegrenzt.")]
        [Min(0f)] public float muzzleAlignMaxAngle = 0f;
        [Tooltip("Laufrichtung-Fallback: lokale Achse des MuzzlePoint, wenn kein Modell-Root aufloesbar ist. Die primäre Quelle ist die Visierlinie des Modell-Roots (sightForwardAxis, Konvention +Y).")]
        public Vector3 muzzleForwardLocalAxis = Vector3.up;
        [Tooltip("Verdrahtet einen automatischen Selbsttest: der prüft über mehrere Frames, ob der Bildmittelpunkt-Strahl und der Laufstrahl (aus dem MuzzlePoint) am selben Punkt enden, und loggt den Winkelfehler. NUR zum Debuggen - im Build aus.")]
        public bool enableMuzzleAccuracySelfTest = false;
        [Tooltip("Layer, die für den Bildmittelpunkt-Zielstrahl gelten (Standard = alles).")]
        public LayerMask aimTargetLayers = ~0;
        [Tooltip("Stärke der Mündungs-Korrektur insgesamt (0..1). 1 = Lauf exakt auf den Zielpunkt, <1 = nur teilweise ausgerichtet.")]
        [Range(0f, 1f)] public float muzzleAlignStrength = 1f;

        // --- Zustand ---
        private float lastFireTime = -999f;
        private float lastDryFireTime = -999f;
        [Tooltip("Mindestabstand zwischen zwei Klick-Sounds bei leerem Magazin")]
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

        // --- Canted Aiming (Taste B): Waffe 45 Grad seitlich kippen + Laser an ---
        private bool cantedInputHeld;          // B gedrueckt (toogle-entprellt)
        private bool isCanted;                 // aktueller Zielzustand (eingeschwungen)
        private bool laserWasOnBeforeCant;     // Laserzustand vor dem Kanten (fuer Rueckstellung)
        private float currentCantAmount;       // 0..1, eingefroren-geglätteter Kippgrad
        private float lastAppliedNearClip = -1f; // zuletzt gesetzte Near-Clipping-Plane (fuer Wiederherstellung)
        private Quaternion socketBaseLocalRotation = Quaternion.identity; // Ruhe-Kippung des Sockets

        // --- Animationskomposition: Basis-Pose ---
        // Werten aus dem Prefab beim Ausruesten. Der Animator darf sie verlassen
        // (Scripted-Clips), der ADS-Lerp und der prozedurale Offset legen sich
        // DARUEBER - alle drei koennen gleichzeitig laufen.
        private bool basePoseInitialized;
        private Vector3 baseLocalPosition;
        private Quaternion baseLocalRotation = Quaternion.identity;
        public bool isEquipped { get; private set; }
        public bool IsAiming { get; private set; }
        public bool IsReloadingPublic => isReloading;
        public WeaponAnimationProfile ActiveAnimationProfile => animationProfile != null
            ? animationProfile
            : weaponData != null ? weaponData.animationProfile : null;

        /// <summary> Gesamtanzahl Patronen in allen Reserve-Magazinen (fuer HUD/Inspect). </summary>
        public int ReserveRoundsTotal
        {
            get
            {
                int total = 0;
                foreach (var mag in reserveMagazines) total += mag.currentRounds;
                return total;
            }
        }

        /// <summary> Effektive Nachladedauer inkl. Magazin-Multiplikator (Trommelmagazine sind langsamer). </summary>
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

        /// <summary> Von PlayerWeaponHolder aufgerufen - verhindert, dass lose in der Welt liegende Waffen auf Eingaben reagieren. </summary>
        public void SetEquipped(bool equipped)
        {
            isEquipped = equipped;
            // Beim Ablegen eine noch aktive Canted-Ausrichtung zuruecksetzen, damit
            // der Socket in seine Ruhe-Kippung zurueckkehrt und ein evtl. eingeschalteter
            // Laser wieder ausgeht, statt an der liegenden Waffe aktiv zu bleiben.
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
            if (modelRoot != null)
            {
                modelRoot.localRotation = Quaternion.Euler(modelRotationOffsetEuler);
            }

            EnsureAudioSource();

            if (attachments == null) attachments = GetComponent<WeaponAttachmentManager>();
            if (attachments != null) attachments.OnAttachmentsChanged += ApplyMagazineTypeOverride;
        }

        /// <summary>
        /// Stellt sicher, dass eine AudioSource zum Abspielen der Schuss-/
        /// Nachlade-/Klick-Sounds existiert. Wichtig fuer Waffen, deren Prefab
        /// gar keine AudioSource mitbringt (z.B. M1911, XM607) - die waren
        /// sonst komplett stumm, obwohl WeaponSO die Clips zuweist.
        /// </summary>
        private void EnsureAudioSource()
        {
            if (audioSource == null) audioSource = GetComponent<AudioSource>();

            if (audioSource == null)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
                // PlayOnAwake aus: sonst warnt Unity, weil kein Clip gesetzt ist.
                audioSource.playOnAwake = false;
                audioSource.spatialBlend = 0f; // Waffen-Sounds sind am Spieler ohnehin 2D-nah
            }
        }

        private Quaternion lastAppliedAdsRotation = Quaternion.identity;
        private Vector3 lastAppliedAdsPosition;
        private bool lastWasAiming;

        // Prozeduraler Offset, der im VORHERIGEN Frame auf die Root gelegt
        // wurde. Wird gebraucht, um den neuen Offset als DELTA zu komponieren,
        // damit ein aktiver Scripted-Clip (Reload/Inspect/Fire, bindet die
        // Root) NICHT ueberschrieben, sondern die Sway-Differenz DARAUF gelegt
        // wird. Beide laufen damit gleichzeitig, ohne einander zu ersetzen.
        private Vector3 lastAppliedSwayPosition = Vector3.zero;
        private float currentForwardTuck;   // 0..1, geglaettete Frontal-Wand Reaktion (Ecke-Tuck)
        private float currentPeekAmount;    // 0..1, geglaettete Corner-Peek Staerke
        private float currentWallPullback;
        private float currentForwardHitDistance = float.PositiveInfinity;
        private Vector3 currentWallNormal = Vector3.zero;
        private Vector3 wallSocketLocalOffset = Vector3.zero;
        private Quaternion wallSocketRotation = Quaternion.identity;
        private float currentPeekSign;      // -1/+1, offene Seite (+1 = camera-right)
        private float lockedPeekSign = 1f;  // Hysterese: Seite waehrend einer aktiven Ecke-Reaktion eingefroren
        private bool sideLocked;            // true, solange eine Reaktion aktiv ist (kein Flackern)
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

            // Automatischer Präzisions-Selbsttest (nur Debug): prüft über einige
            // Frames, ob der Bildmittelpunkt-Strahl und der Laufstrahl aus dem
            // MuzzlePoint am selben Punkt enden. Loggt den Winkelfehler.
            if (enableMuzzleAccuracySelfTest)
            {
                StartCoroutine(MuzzleAccuracySelfTest());
            }

            if (basePoseInitialized)
            {
                // Beim Re-Aktivieren (Waffenwechsel zurueck) die gespeicherte
                // Basis wiederherstellen: der Animator kann im inaktiven Zustand
                // die Waffe am Zielwert des letzten Clips stehen gelassen haben.
                // Den prozeduralen Offset zuruecksetzen, damit die erste
                // Subtraktion im LateUpdate nichts von der Basis abzieht.
                transform.localPosition = baseLocalPosition;
                transform.localRotation = baseLocalRotation;
                appliedProceduralPosition = Vector3.zero;
                appliedProceduralRotation = Quaternion.identity;
            }
        }

        private void OnDisable()
        {
            // Beim Waffenwechsel wird das GameObject per SetActive(false)
            // deaktiviert - laufende Coroutinen werden dabei endgueltig beendet
            // und laufen beim Wiederaktivieren NICHT weiter. Ohne dieses
            // Aufraeumen blieb 'isReloading' fuer immer true und die Waffe
            // konnte danach nie wieder schiessen, nachladen oder zielen.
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
        /// Speichert die aktuelle lokale Pose als Basis (Prefab-Werte beim
        /// Ausruesten) und setzt den prozeduralen Offset zurueck. Wird vom
        /// PlayerWeaponHolder bei JEDEM Ausruesten aufgerufen, damit der
        /// Animator wieder von einer sauberen Basis aus laeuft und sich
        /// Scripted- und prozedurale Animation sauber ueberschichten.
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

            // UI offen (Inventar/Taskmaster): Waffe nicht schiessen, zielen,
            // nachladen oder schauen - der Waffen-Root wird eingefroren, damit
            // die Sicht nicht "schwebt".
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
                    Debug.LogWarning($"[WeaponController:{gameObject.name}] 'Weapon Data' ist nicht zugewiesen.");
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
        /// LATE Update statt Update: laeuft garantiert NACH der Animator-
        /// Auswertung dieses Frames. Komposition der Schichten:
        ///
        ///   1) Basis-Pose (Prefab-Werte beim Ausruesten) - der Animator darf
        ///      sie verlassen und wieder zurueckkommen.
        ///   2) Scripted-Clip (Animator) - schreibt auf die Basis auf.
        ///   3) ADS-Ausrichtung - lerpt in die Ziel-Pose, wenn IsAiming.
        ///   4) Prozeduraler Offset (Idle/Wippen) - liegt ALLE anderen
        ///      Schichten OBERHALB. Scripted und prozedural laufen damit
        ///      GLEICHZEITIG, ohne einander zu ersetzen oder zu unterbrechen.
        /// </summary>
        private void LateUpdate()
        {
            if (!isEquipped || weaponData == null) return;

            if (!basePoseInitialized) CaptureBasePose();

            // UI offen: Waffe auf der Basis-Pose einfrieren (kein Sway/Bob/ADS),
            // sonst driftet das Waffen-Teil im Vordergrund und die Sicht "schwebt".
            if (PlayerControlGate.IsBlocked)
            {
                lastWasAiming = false;
                lastAppliedSwayPosition = Vector3.zero;
                lastAppliedSwayRotation = Quaternion.identity;
                transform.localPosition = baseLocalPosition;
                transform.localRotation = baseLocalRotation;
                return;
            }

            // 3) ADS: von der BASIS-Pose aus in die Ziel-Pose lerpren (nicht
            //    vom aktuellen Wert - sonst wuerde sich der prozedurale
            //    Offset in die ADS-Pose einbrennen).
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
                // Aus dem ADS heraus: von der zuletzt angepeilten Pose zurueck
                // zur Basis lerpren (kein Sprung).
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

            // 4) Prozeduraler Offset NEU berechnen.
            ApplyProceduralAnimation();
            Vector3 swayPos = appliedProceduralPosition;
            Quaternion swayRot = appliedProceduralRotation;

            // WICHTIG - "Beides gleichzeitig": Laeuft gerade ein Scripted-Clip
            // oder ein Uebergang (Reload/Inspect/Fire bindet die Root), so
            // UEBERSCHREIBEN wir die Root NICHT mit einem Absolutwert - der
            // Clip wuerde sonst unterlaufen. Stattdessen legen wir nur die
            // Sway-DIFFERENZ gegenueber dem letzten Frame auf den aktuellen
            // (vom Animator geschriebenen) Wert. Der Clip bleibt voll erhalten,
            // die Sway liegt additiv darueber.
            if (AnimatorScriptedActive())
            {
                transform.localPosition += swayPos - lastAppliedSwayPosition;
                Quaternion swayDelta = swayRot * Quaternion.Inverse(lastAppliedSwayRotation);
                transform.localRotation = transform.localRotation * swayDelta;
            }
            else
            {
                // Kein Scripted-Clip: Root steht auf ADS-/Basis-Pose, Sway
                // absolut darueber. (ADS ist die Ruhe-Pose beim Zielen.)
                Vector3 rootTargetPos = lastWasAiming || IsAiming ? lastAppliedAdsPosition : baseLocalPosition;
                Quaternion rootTargetRot = lastWasAiming || IsAiming ? lastAppliedAdsRotation : baseLocalRotation;
                transform.localPosition = rootTargetPos + swayPos;
                transform.localRotation = rootTargetRot * swayRot;
            }

            // --- Wand-/Ecken-Reaktion: läuft IMMER additiv auf dem komponierten Root.
            // Frontal-Wand -> Waffe in die untere Ecke (nicht hoch, nicht zum Gesicht),
            // Ecke links/rechts -> Lauf um die Kante herum anstellen (Blindfeuer).
            ApplyWallReaction();

            // --- Canted Aiming (Taste B): kippt die GESAMTE Waffe am WeaponSocket,
            // nicht an der Waffe selbst. Da Socket-Bewegungen UNCANTED sind und alle
            // prozeduralen/scripted Animationen der Waffe (Kinder des Sockets) mitkippen,
            // bleibt die Fire-Animation unangetastet - es dreht sich nur das Gehaeuse
            // (45 Grad seitlich) plus der Laser wird eingeschaltet.
            ApplyCantedAimToSocket();

            // --- Mündungs-/Zielpräzision: ...
            // Wird unterdrückt, während (a) eine starke Wand-/Ecken-Reaktion den Lauf
            // wegdreht/um die Ecke stellt, oder (b) das canted Aiming (B) den Lauf samt
            // Laser dorthin zeigt, wohin die gekippte Waffe zielt - sonst würde die
            // Korrektur Peek-/Canted-Lauf zurück zur Bildmitte drehen.
            bool cantedNow = isCanted && cantedSuppressesMuzzleAlignment;
            if (!cantedNow && (!suppressMuzzleAlignWhenReacting || CurrentWallReaction() < 0.35f))
                ApplyMuzzleAlignment();

            if (Time.time <= fireAimCorrectionUntil)
                ApplyFiringAimPointCorrection();

            lastAppliedSwayPosition = swayPos;
            lastAppliedSwayRotation = swayRot;
        }

        /// <summary> Erkennt den Wand-/Ecken-Kontext um die Kamera und liefert je Frame
        /// eine geglaettete Reaktion:
        ///   currentForwardTuck  (0..1) - Wand frontal: Waffe in die untere Ecke ziehen.
        ///   currentPeekSign      (-1/+1) - Richtung der offenen Seite (camera +right).
        ///   currentPeekAmount    (0..1) - Ecke: Lauf um die Kante herum anstellen.
        /// Alle Sonden sind murks-und-layer-exklusiv (Ignorier-Layer 2 = Eigenwaffe).
        /// </summary>
        private void ComputeWallReaction()
        {
            if (playerCamera == null) playerCamera = Camera.main;
            Transform camT = playerCamera != null ? playerCamera.transform : transform;

            LayerMask mask = wallLayers;
            // Eigener Layer (Ignore-Raycast = 2) nie als "Wand" werten, damit es
            // kein Selbsttriggern gegen das eigene Waffen/Rahm-Mesh gibt.
            mask &= ~(1 << 2);
            if (mask.value == 0) mask = wallLayers;

            Vector3 f = camT.forward;
            Vector3 r = camT.right;
            Vector3 u = camT.up;

            // Frontal-Sonde: hitFrac 0..1, 1 = ganze Laenge frei.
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

            // Ecken-Sonden: schraeg links/vorn und rechts/vorn. Treffen diese sehr
            // frueh waehrend vorn frei ist, steht dort eine scharfe Kante (Ecke).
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

            // Frontal-Tuck: 0 = frei, 1 = Wand ganz nah.
            float fwdTarget = Mathf.Clamp01(1f - forwardHitFrac);

            // Ecke nur, wenn vorn noch Raum zum "Um-die-Ecke-gucken" besteht (sonst
            // uebernimmt der Tuck): raum = forwardHitFrac; und eine Seite deutlich
            // blockiert. Die offene Seite ist die freie (gegenueber der Kante).
            float room = forwardHitFrac;
            float sideBlocked = Mathf.Max(sideL, sideR);
            bool isCorner = useCornerPeek && forwardHitFrac > 0.35f && sideBlocked > 0.5f;
            float corrAmount = isCorner ? Mathf.Clamp01((sideBlocked - 0.5f) * 2f) * room : 0f;
            // +1 = Lauf nach camera-right anstellen (offene Seite rechts), -1 links.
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

        /// <summary> Gesamt-Reaktionsstaerke (0..1) fuer die Unterdrueckung der
        /// Barrel-to-Crosshair-Korrektur: je staerker die Waffe um eine Ecke/aus dem
        /// Weg gedreht wird, desto eher muss der Lauf dort weiter zeigen bleiben. </summary>
        private float CurrentWallReaction() => Mathf.Max(currentForwardTuck, currentPeekAmount);

        /// <summary> Wendet die Wand-/Ecken-Reaktion additiv und VEREINFACHEND an, nach der
        /// Sway-Pose:
        ///  - Wand frontal: Waffe in die UNTERE Ecke geschoben, der Lauf nach
        ///    unten-seitlich geneigt (nie zum Gesicht, nie durch die Wand).
        ///  - Ecke links/rechts: Waffe zur offenen Seite geschoben, der Lauf um die
        ///    Kante angestellt -> blindes Schiessen um die Ecke.
        /// Stabilität (kein chaotisches Rotieren):
        ///  - Ausgang sind die JEDEN FRAME frisch komponierten localPosition/
        ///    localRotation (Root*Sway). Darauf wird EINMAL ein Kamera-Raum-Offset
        ///    (Nicken + Gieren) angewandt - keine kumulative FromToRotation über
        ///    Frames hinweg, kein Aufschaukeln.
        ///  - Die Seitenwahl (+1 = offene Seite rechts) ist per Hysterese gesperrt:
        ///    sobald die Reaktion aktiv wird, wird die Seite eingefroren und erst
        ///    beim vollstaendigen Ausklingen wieder freigegeben -> kein Frame-zu-
        ///    Frame-Flackern links/rechts, das den Lauf pendeln liess. </summary>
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

            // Reaktion ausklingen lassen; Seiten-Sperre erst nach dem Verschwinden
            // freigeben, damit der Lauf vor dem Ruhe-Punkt nicht zurueckpendelt.
            if (react <= 0.001f)
            {
                if (sideLocked)
                {
                    sideLocked = false;
                    currentPeekSign = 0f; // neutrale Mitte fuer die naechste Ecke
                }
                wallSocketLocalOffset = Vector3.zero;
                wallSocketRotation = Quaternion.identity;
                ApplyWallSocketOffset();
                return;
            }

            Transform camT = playerCamera != null ? playerCamera.transform : transform;
            Vector3 camRight = camT.right;
            Vector3 camDown = -camT.up;

            // ---- Hysterese: Seite einfrieren, sobald die Reaktion klar aktiv ist.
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

            // Extremely close walls may start inside the probe sphere. Use the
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
        //  MÜNDUNGS-/ZIELPRÄZISION  (Barrel-to-Crosshair)
        //
        //  Idee: Die Waffe sitzt versetzt unter der Kamera. Wenn der Schuss aus
        //  der Kamera käme, träfe er die Bildmitte; ab sofort kommt er aber aus
        //  dem MuzzlePoint (Lauf). Der Vektor Kamera->Mündung ist von der
        //  Blickrichtung entfernt -> ohne Korrektur sässe der Einschlag immer
        //  seitlich/vertikal versetzt (Parallaxe). Dieses System löst das, indem
        //  es jeden Frame:
        //    1. den Zielpunkt über den Kamera-Blickstrahl berechnet
        //       (Bildmitte => Punkt auf einer Wand bzw. in muzzleAlignDistance),
        //    2. die Waffe um einen Haltepunkt (Kimme/Optik-ADSPunkt = Bildmitte)
        //       dreht, sodass der Lauf (muzzleForwardLocalAxis am MuzzlePoint)
        //       exakt auf diesen Zielpunkt zeigt.
        //  Danach trifft ein Feuer (aus dem Lauf) exakt die Bildmitte.
        // ====================================================================
        /// <summary> Bildmittelpunkt-Zielpunkt der Kamera: Punkt, den die Mitte
        /// des Fadenkreuzes "anvisiert". </summary>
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

            // Fadenkreuz-Punkt: entweder eine Wand/Objekt innerhalb der Reichweite
            // oder der Punkt exakt in muzzleAlignDistance entlang des Blickstrahls.
            Vector3 aimPoint;
            if (Physics.Raycast(rayOrigin, rayDir, out RaycastHit hit, muzzleAlignDistance, aimTargetLayers,
                                QueryTriggerInteraction.Ignore))
                aimPoint = hit.point;
            else
                aimPoint = rayOrigin + rayDir * muzzleAlignDistance;

            return aimPoint;
        }

        /// <summary> Aktuelle Laufrichtung (Welt) entlang der Visierlinie des
        /// Modell-Roots. </summary>
        private Vector3 GetMuzzleBarrelAxis()
        {
            // Laufrichtung = Visierlinie des Modell-Roots (sightForwardAxis) - die
            // SELBE Konvention, die auch die ADS-Ausrichtung (ComputeSightAligned)
            // benutzt. Der MuzzlePoint ist nur ein Anker auf der Laufspitze; sein
            // eigenes lokales Koordinatensystem folgt NICHT zwingend der +Y-Modell-
            // Konvention (beim AKM weicht es ab, was die Waffe beim Hip-Fire in die
            // falsche Richtung gedreht hat). Eine separate Konfig ueber den Muzzle
            // ist daher unzuverlaessig - die Achse kommt aus dem Modell-Root.
            Transform frame = modelRoot != null ? modelRoot : ResolveModelRootFromGeometry();
            if (frame != null)
            {
                Vector3 forward = frame.TransformDirection(sightForwardAxis);
                if (forward.sqrMagnitude > 1e-6f) return forward.normalized;
            }
            // Fallback: Muzzle-Frame-Einstellung (nur falls kein Modell-Root aufloesbar).
            if (muzzlePoint != null)
                return muzzlePoint.TransformDirection(muzzleForwardLocalAxis).normalized;
            return transform.forward;
        }

        /// <summary> Dreht die Waffe additiv so, dass der Lauf (MuzzlePoint) exakt
        /// auf den Bildmittelpunkt-Zielpunkt zeigt. Basis: Probe-Rotation des
        /// Transforms um den Haltepunkt (Kimme/Optik), einmal angewandt; die
        /// Restparallaxe wird geglättet nachgeführt. </summary>
        private void ApplyMuzzleAlignment()
        {
            if (!enableMuzzleAlignment) return;
            // NUR beim Hip-Fire (nicht beim Zielen): beim ADS richtet die Optik/Kimme
            // den Lauf virtuell selbst auf die Bildmitte, und das Nachdrehen wuerde
            // die (bereits exakt ausgerichtete) ADS-Pose verfaelschen. Das Feature
            // greift deshalb ausschliesslich beim Schiessen aus der Huefte.
            if (IsAiming) return;
            if (muzzlePoint == null) return;
            // Waehrend Scripted-Clips (Reload/Inspect/Fire) nicht nachdrehen, sonst
            // wuerde die absolute Animationspose unterlaufen und aufkumulieren.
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

            // Rotierter Winkel begrenzen? 0 = unbegrenzt erlaubt.
            float angle = Vector3.Angle(barrel, desiredDir);
            if (muzzleAlignMaxAngle > 0f && angle > muzzleAlignMaxAngle)
            {
                // Nur bis zum Limit pendeln: Zielrichtung klammern, die Waffe
                // nachführen. Für volle Bildmitte-Präzision typischerweise 0 = aus.
                desiredDir = Vector3.Slerp(barrel, desiredDir, muzzleAlignMaxAngle / Mathf.Max(angle, 0.001f)).normalized;
            }

            // Soll-Drehung (Weltraum): bringt den Lauf von 'barrel' auf 'desiredDir'.
            Quaternion desiredDelta;
            if (angle < 0.0001f) desiredDelta = Quaternion.identity;
            else desiredDelta = Quaternion.FromToRotation(barrel, desiredDir);

            // Um den MUENDUNGSPUNKT drehen (nicht um die Kimme/Optik). Weil die
            // Schleuse so exakt ist: der MuzzlePoint bleibt beim Drehen fest, also ist
            // der Zielvektor (aimPoint - Mündung) invariant und die volle
            // FromToRotation richtet den Lauf in einem Schritt EXAKT auf den
            // Zielpunkt aus (Restparallaxe = 0, kein schwebender Residuum-Fehler, den
            // ein um einen anderen Haltepunkt drehendes Pivot erzeugen wuerde).
            Transform parent = transform.parent;
            Vector3 pivotWorld = mz;
            // Aktuelle Welt-Pose des Roots.
            Vector3 rootWorldPos = transform.position;
            Quaternion rootWorldRot = transform.rotation;

            // Stärke: mit der Konfig erkennbar 0..1 dämpfen (default 1 = exakt).
            Quaternion delta = Quaternion.Slerp(Quaternion.identity, desiredDelta, muzzleAlignStrength);

            // Neue Welt-Rotation um den Pivot:
            Vector3 newPos = pivotWorld + delta * (rootWorldPos - pivotWorld);
            Quaternion newRot = delta * rootWorldRot;

            // Zurück ins lokale Koordinatensystem des Parents legen.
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

        #region Canted Aiming (Seitlich gekippte Waffe via WeaponSocket)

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

        /// <summary> B wird gedrueckt: die gesamte Waffe wird am WeaponSocket 45 Grad
        /// seitlich gekippt und der Laser (falls vorhanden) fuer das seitlich Zielen
        /// und Feuern eingeschaltet. </summary>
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

        /// <summary> B losgelassen: Waffe zurueck in die Ruhe-Kippung drehen und den
        /// Laser in seinen Vor-Kant-Zustand zurueckversetzen. </summary>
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

        /// <summary> Wendet die canted-Kippung auf den WeaponSocket an (nicht auf die
        /// Waffe selbst). currentCantAmount (0..1) ist exponentiell gelaettet, damit
        /// das Einknicken weich ist und beim Loslassen zurueckschwingt. Die Rotation
        /// erfolgt um die lokale Vorwaertsachse des Sockets (die Kamera-Vorwaerts-achse),
        /// damit die Waffe seitlich gekippt, aber die Blickrichtung unveraendert bleibt. </summary>
        private void ApplyCantedAimToSocket()
        {
            if (weaponSocket == null) ResolveWeaponSocket();
            if (weaponSocket == null) return;

            // Preserve the active clip's pose instead of moving the socket while
            // reload/fire/inspect animation owns the weapon hierarchy.
            if (AnimatorScriptedActive()) return;

            float targetAmount = isCanted ? 1f : 0f;
            // Exponential-Glaettung ist frameunabhaengig und kreiselfrei (kein Overshoot).
            float step = 1f - Mathf.Exp(-cantedAimSmooth * Time.deltaTime);
            currentCantAmount = Mathf.MoveTowards(currentCantAmount, targetAmount, step);
            if (Mathf.Approximately(currentCantAmount, 0f) && !isCanted) currentCantAmount = 0f;

            // Socket-Ruhe-Kippung (meist identity) sowie die 45-Grad-Canted-Rollung.
            // WICHTIG - Kippachse: Da das WeaponRoot per Konvention "+Y = Lauf/forward"
            // ist (sightForwardAxis = Vector3.up) und der WeaponRoot lokal auf identity
            // unter dem Socket haengt, zeigt die SOCKET-lokale +Y-Achse entlang des
            // Laufs (= model forward). Eine Canted-Rollung MUSS um diese Laufachse
            // (Socket-lokal +Y) rotieren, damit sich die Waffe SEITLICH neigt und die
            // Kimme/Korn zur Seite kippt. Eine Rollung um +Z (= model up / Kameraziel-
            // achse bei identity) wuerde stattdessen die Nase hoch/runter kippen.
            Quaternion cantRotation = Quaternion.AngleAxis(currentCantAmount * cantedAimAngleDegrees, Vector3.up);
            // Compose canted roll and wall/corner pitch-yaw in the socket only.
            weaponSocket.localRotation = socketBaseLocalRotation * cantRotation * wallSocketRotation;
        }

        #endregion

        /// <summary> Automatischer Selbsttest: über ~120 Frames wird geprüft, ob der
        /// Laufstrahl (Muzzle->Zielpunkt) und der Bildmittelpunkt-Strahl am selben
        /// Punkt enden, und der Winkelfehler geloggt. Nur mit
        /// enableMuzzleAccuracySelfTest aktiv. </summary>
        private System.Collections.IEnumerator MuzzleAccuracySelfTest()
        {
            int frames = 200;
            float worstErrorDeg = 0f;
            float crosshairMissMeters = 0f;
            string lastLog = "";

            for (int f = 0; f < frames; f++)
            {
                yield return null; // warte einen Frame (Pose ist fertig komponiert)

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
                // Abstand, um den der Einschlag am Ziel "daneben" liegen würde:
                float miss = Mathf.Tan(err * Mathf.Deg2Rad) * Vector3.Distance(mz, aimPoint);

                if (err > worstErrorDeg) worstErrorDeg = err;
                if (miss > crosshairMissMeters) crosshairMissMeters = miss;

                // Nur alle 20 Frames loggen, um die Konsole nicht zu spammen.
                if (f % 20 == 0)
                    lastLog = $"[SelbstTest] Frame {f}: Winkelfehler {err:F4}° (daneben am Ziel: {miss * 100f:F2} cm)";
            }

            UnityEngine.Debug.Log($"[MuzzleAlign-SelfTest] FERTIG. Schlimmster Winkelfehler {worstErrorDeg:F5}°; " +
                                  $"schlimmste Abweichung am Ziel {crosshairMissMeters * 100f:F2} cm.\n" +
                                  $"IDEAL: < ~0,05° bzw. < 1 cm auf 30 m.\nLetzte Zeile: {lastLog}");
            enableMuzzleAccuracySelfTest = false;
        }

        /// <summary>
        /// Ermittelt, ob der Animator gerade einen Scripted-Clip (Reload,
        /// Inspect, Fire o.ae.) ausspielt - also etwas, das die Root bewegt
        /// und das NICHT vom prozeduralen Absolutwert ueberschrieben werden
        /// darf. Ein laufender Idle-Loop zaehlt NICHT als Clip.
        /// </summary>
        private bool AnimatorScriptedActive()
        {
            if (animator == null) return false;
            for (int layer = 0; layer < animator.layerCount; layer++)
            {
                if (animator.IsInTransition(layer)) return true;
                var info = animator.GetCurrentAnimatorStateInfo(layer);
                // normalizedTime zwischen ~0 und 1 bedeutet: der State spielt
                // gerade einen One-Shot-Clip (Reload/Inspect) ab. Ein Idle-Loop
                // springt staendig auf 0 zurueck; der pragmatische Schwellwert
                // filtert den Grossteil davon heraus.
                if (info.normalizedTime > 0.05f && info.normalizedTime < 0.95f) return true;
            }
            return false;
        }

        /// <summary>
        /// Berechnet die prozedurale Offset-Pose (Idle/Wippen) OHNE sie direkt
        /// auf die Root zu schreiben. Das Ergebnis wird in appliedProcedural*
        /// gelegt und im LateUpdate AUF die uebrigen Schichten gelegt.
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

            // Scripted-Clip läuft (z.B. Nachladen) oder der Animator ist in
            // einem Übergang: Offset dämpfen, damit der Clip sichtbar bleibt -
            // aber NIE den Clip ersetzen. Beide laufen weiterhin gleichzeitig.
            if (applyProceduralOnTopOfScriptedClip && AnimatorScriptedActive())
            {
                appliedProceduralPosition *= proceduralScaleDuringScriptedClip;
                appliedProceduralRotation = Quaternion.Slerp(Quaternion.identity, appliedProceduralRotation, proceduralScaleDuringScriptedClip);
            }

            // KEIN direktes Schreiben auf die Root mehr - das macht LateUpdate,
            // damit der Offset ueber der ADS-/Basis-Schicht liegt.
        }

        private bool IsBlindFiring => playerLean != null && playerLean.IsLeaning && !IsAiming;

        private void HandleAimInput()
        {
            IsAiming = Input.GetMouseButton(1) && !isReloading && !InventoryUIController.IsOpen;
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

                // Near-Clipping-Plane beim Zielen verkleinern, damit die (nahe gerueckte)
                // Optik/Waffe nie am Near-Clip abgeschnitten wird. Beim Hip-Fire wird der
                // Basiswert wiederhergestellt. Nur schreiben, wenn sich der Wert aendert,
                // um unnötige Camera-Invalidierung zu vermeiden.
                float desiredNearClip = IsAiming ? safeNearClipPlane : hipNearClipPlane;
                if (!Mathf.Approximately(playerCamera.nearClipPlane, desiredNearClip))
                {
                    playerCamera.nearClipPlane = desiredNearClip;
                    lastAppliedNearClip = desiredNearClip;
                }
            }
        }

        /// <summary>
        /// Berechnet die ADS-Ziel-Pose relativ zur BASIS-Pose (nicht zur
        /// aktuellen, damit der prozedurale Offset nicht in die Ziel-Pose
        /// einbrennt). Schreibt NICHT auf die Root.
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

                // Zuerst die Zielrotation bestimmen und fuer die Positionsberechnung temporaer anwenden -
                // die Position des Aim Points haengt von der Waffenrotation ab.
                if (alignRotation)
                {
                    targetLocalRotation = ComputeSightAlignedLocalRotation();
                    transform.localRotation = targetLocalRotation;
                }

                transform.localPosition = baseLocalPosition;

                Vector3 aimWorldPosition = aimPoint.position;

                if (opticCenterline != null)
                {
                    // Nur die SEITLICHE Komponente korrigieren (Tiefe = Augenabstand und Hoehe bleiben wie eingestellt).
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
        /// Lokale Rotation (relativ zum WeaponSocket), bei der Visierachse und Oben-Achse der Waffe
        /// exakt mit Vorwaerts/Oben der Kamera uebereinstimmen.
        /// </summary>
        private Quaternion ComputeSightAlignedLocalRotation()
        {
            Transform frame = modelRoot != null ? modelRoot : ResolveModelRootFromGeometry();

            Vector3 forward = frame.TransformDirection(sightForwardAxis);
            Vector3 up = frame.TransformDirection(sightUpAxis);

            if (forward.sqrMagnitude < 1e-6f || up.sqrMagnitude < 1e-6f || Mathf.Abs(Vector3.Dot(forward.normalized, up.normalized)) > 0.999f)
            {
                return transform.localRotation; // ungueltige Achsen-Einstellung: nichts veraendern
            }

            Quaternion modelFrame = Quaternion.LookRotation(forward, up);
            Quaternion cameraFrame = Quaternion.LookRotation(playerCamera.transform.forward, playerCamera.transform.up);

            Quaternion targetWorld = cameraFrame * Quaternion.Inverse(modelFrame) * transform.rotation;
            return Quaternion.Inverse(transform.parent.rotation) * targetWorld;
        }

        /// <summary>
        /// Wenn 'modelRoot' nicht in der Inspektor gesetzt wurde (z.B. beim G3),
        /// wird der waffen-spezifische Achsenrahmen aus der GeomeStrie abgeleitet,
        /// damit die Visierachse trotzdem mit der Kamera zusammenfaellt. Basis ist
        /// der Aim-Point (Visier) als Referenz auf der Waffe, sonst der Root selbst.
        /// </summary>
        private Transform ResolveModelRootFromGeometry()
        {
            // Der echte Modell-Root ist ein Kind dieses Containers (der Root, der die
            // reale Mesh-Orientierung traegt). Fall dafuer nicht eindeutig, bleibt der
            // Container selbst.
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
            if (InventoryUIController.IsOpen) return; // nicht schiessen, waehrend das Inventar offen ist

            bool wantsToFire = weaponData.fireMode == FireMode.FullAuto
                ? Input.GetMouseButton(0)
                : Input.GetMouseButtonDown(0);

            if (!wantsToFire) return;
            TryFire();
        }

        private void HandleReloadInput()
        {
            if (InventoryUIController.IsOpen) return;

            if (Input.GetKeyDown(KeyCode.R) && !isReloading)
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
            if (Input.GetKeyDown(KeyCode.V) && animator != null && !string.IsNullOrEmpty(inspectAnimTrigger))
            {
                animator.SetTrigger(inspectAnimTrigger);
            }
        }

        private void HandleCantedAimInput()
        {
            if (weaponData == null) return;
            // Nicht waehrend eines Reloads/anderer Unterbrechungen umschalten, damit
            // die Kipp-Pose nicht mit der Reload-Animation kollidiert.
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
                Debug.LogWarning($"[WeaponController:{gameObject.name}] Geladenes Magazin hat keinen 'Ammo Type' zugewiesen.");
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

            // SCHÜSSE AUS DEM LAUF (MuzzlePoint), nicht mehr aus der Kamera.
            // Die Mündungs-Zielpräzision richtet den Lauf so aus, dass er exakt auf
            // den Bildmittelpunkt-Zielpunkt zeigt. Wir feuern also vom MuzzlePoint
            // auf diesen Punkt - der Einschlag sitzt dann exakt auf der Bildmitte,
            // auch wenn die Mündung versetzt zur Kamera liegt (Parallaxen-Korrektur).
            Vector3 origin = muzzlePoint != null ? muzzlePoint.position : transform.position;

            // Kanadierter-Winkel (B): die Waffe ist seitlich gekippt. Da die
            // Cant-Rollung um die Laufachse die Schussrichtung NICHT aendert, gilt:
            // wenn die Hipfire-Barrel-to-Crosshair-Korrektur aktiv ist (Standard),
            // zielen wir wie gewohnt auf das Fadenkreuz. Nur mit
            // cantedSuppressesMuzzleAlignment = true wird stattdessen fest entlang
            // der (mit dem Laser sichtbaren) Laufachse geschiessen.
            if (isCanted && cantedSuppressesMuzzleAlignment && muzzlePoint != null)
            {
                Vector3 cantedDir = GetMuzzleBarrelAxis();
                if (cantedDir.sqrMagnitude > 1e-6f)
                {
                    FireRaycastFrom(origin, cantedDir, false, 1f, -1f, skipShooterHit: true);
                    return;
                }
            }

            // Zielpunkt der Bildmitte über den Kamera-Blickstrahl.
            Vector3 aimPoint = ComputeScreenAimPoint();
            Vector3 direction = (aimPoint - origin).normalized;

            // skipShooterHit: Strahl startet im Lauf (im eigenen Waffen-Mesh) - daher
            // NICHT die eigene Waffe/den Spieler treffen. Die Streuwahl bleibt an
            // ignoreShooter='Hip/ADS'-Semantik gebunden (unten false -> normale Spread).
            FireRaycastFrom(origin, direction, false, 1f, -1f, skipShooterHit: true);
        }

        private void FireRaycastAt(Vector3 origin, Vector3 targetPoint, float spreadMultiplier, float spreadDegreesOverride = -1f)
        {
            FireRaycastFrom(origin, (targetPoint - origin).normalized, true, spreadMultiplier, spreadDegreesOverride);
        }

        private void FireRaycastFrom(Vector3 origin, Vector3 forward, bool ignoreShooter, float spreadMultiplier, float spreadDegreesOverride = -1f, bool skipShooterHit = false)
        {
            if (loadedMagazine == null || loadedMagazine.ammoType == null) return;

            // Direkter Grad-Streu-Override (fuer KI-Schuetzen): wenn angegeben, bestimmt
            // er die tatsaechliche Streuung in Grad (Treffer exakt, Fehlschuss daneben),
            // statt nur ein Multiplikator auf baseSpreadDegrees zu sein.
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
                // skipShooterHit = Schuss startet im MuzzlePoint (im eigenen Waffen-Mesh):
                // die eigene Waffe/den Spieler ueberspringen, damit der Strahl nicht
                // sofort am eigenen Lauf/Modell haengenbleibt. Die Streu-Wahl weiter
                // unten bleibt an ignoreShooter gekoppelt (Hip/ADS-Spread intakt).
                didHit = RaycastIgnoringShooter(origin, direction, out hit);
            }
            else
            {
                didHit = Physics.Raycast(origin, direction, out hit, weaponData.maxRange, hittableLayers,
                    QueryTriggerInteraction.Ignore);
            }

            if (didHit)
            {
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
                if (candidate.collider == null || candidate.collider.transform.root == transform.root) continue;
                if (candidate.distance >= closestDistance) continue;

                closestDistance = candidate.distance;
                closestHit = candidate;
                foundHit = true;
            }

            return foundHit;
        }

        // Wiederverwendete Puffer: SphereCastAll alloziert pro Schuss ein neues Array (GC-Spikes bei Vollauto).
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
                if (enemy == null || !nearMissEnemies.Add(enemy)) continue; // pro Gegner nur EINE Meldung (er hat mehrere Hitboxen)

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

            // Dauer an die echte Nachladezeit koppeln (inkl. Magazin-Multiplikator,
            // z.B. Trommelmagazine), damit Kamera-Bewegung und Magazinwechsel
            // synchron enden.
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

        /// <summary> Oeffentlich, damit z.B. WorldMagazinePickup das HUD nach dem Aufsammeln aktualisieren kann. </summary>
        public void NotifyAmmoChanged()
        {
            int reserveTotal = 0;
            foreach (var mag in reserveMagazines) reserveTotal += mag.currentRounds;
            int current = loadedMagazine != null ? loadedMagazine.currentRounds : 0;
            OnAmmoChanged?.Invoke(current, reserveTotal);
        }

        private void PlayDryFireSound()
        {
            // Ohne Cooldown wurde bei Vollautomatik mit leerem Magazin JEDEN
            // Frame ein weiterer Klick-Sound gestartet (Sound-Spam).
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

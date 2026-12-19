using System.Collections.Generic;
using UnityEngine;
using WAD.Combat;
using WAD.Enemies;
using WAD.Weapons;
using WAD.Vehicles;

namespace WAD.Entities
{
    /// <summary>
    /// Feuerunterstuetzung fuer den von Entity-001srp gerufenen Helikopter.
    /// Der Heli schwebt in Hoehe ueber dem Spieler, folgt ihm langsam und
    /// beschiest nahe Sicht-Gegner mit Feuerstoessen (echter Schaden ueber
    /// LimbHealthSystem + optischer Trace-Impakt). Liefert damit den
    /// "Fire Support"-Teil der Entity-Anforderung; den Transport zur
    /// Nord-Exit-Szene uebernimmt weiterhin die LinkedExit-Trigger-Logik.
    ///
    /// Einfach auf das 'Heli'-Prefab legen - alle Werte haben sinnvolle Defaults.
    /// </summary>
    public class HelicopterFireSupport : MonoBehaviour
    {
        private AudioSource gunAudio;
        private float lastGunshotTime;

        [Header("Schweben/Verhalten")]
        [Tooltip("Schwebehoehe ueber dem Boden.")]
        public float hoverHeight = 45f;
        [Tooltip("Session-Dauer, danach signed der Heli ab. 0 = bleibt dauerhaft.")]
        public float lifetime = 0f;
        [Tooltip("Wie schnell er der Spielerposition nachschwebt (klein = stabil).")]
        public float followLerp = 2.5f;

        [Header("Feuerunterstuetzung")]
        [Tooltip("Reichweite, innerhalb der Gegner beschossen werden.")]
        public float engagementRadius = 65f;
        [Tooltip("Sekunden zwischen zwei Feuerstoessen.")]
        public float burstInterval = 1.6f;
        [Tooltip("Laenge eines Feuerstosses in Sekunden.")]
        public float burstDuration = 0.4f;
        [Tooltip("Schaden pro Einzeltreffer.")]
        public float shotDamage = 5f;
        [Tooltip("Schussrate innerhalb eines Stosses (Schuesse/Sek).")]
        public float shotsPerSecond = 12f;
        [Tooltip("Reserve-Munition (bei 0 stoppt der Beschuss).")]
        public float totalAmmo = 250f;
        [Tooltip("Welche Sphere-Kollisionen (Capsule/Collider) als Zielobjekte dienen.")]
        public bool ignoreWalls = false;

        [Header("Raketenunterstuetzung")]
        public bool enableRocketSupport = true;
        public GameObject rocketPrefab;
        public Transform rocketMuzzle;
        [Min(0)] public int rocketCount = 8;
        [Min(0.5f)] public float rocketInterval = 7f;
        [Min(1f)] public float rocketSpeed = 100f;
        [Min(0f)] public float rocketExplosionRadius = 7f;
        [Min(0f)] public float rocketExplosionDamage = 90f;
        [Range(0f, 1f)] public float rocketHomingStrength = 0.65f;
        [Tooltip("Bei einer aktiven Extraktion steht die Unterstuetzung unbegrenzt zur Verfuegung.")]
        public bool unlimitedAmmoDuringExtraction = true;

        [Header("Passagier-Maschinengewehr")]
        public Transform sideGunMuzzle;
        public Vector3 sideGunLocalOffset = new Vector3(3f, 1f, 0f);
        public KeyCode sideGunFireKey = KeyCode.Mouse0;
        [Min(1f)] public float sideGunRoundsPerMinute = 650f;
        [Min(0f)] public float sideGunDamage = 12f;
        [Min(1f)] public float sideGunRange = 900f;
        [Min(0)] public int sideGunAmmo = 500;
        public LayerMask sideGunLayers = ~0;

        [Header("Trace-Impakt")]
        [Tooltip("Kleines Prefab, das beim Treffer kurz auf dem Ziel erscheint (optional). Leer = kein Trace-Impakt.")]
        public GameObject tracerImpactPrefab;

        [Header("Audio")]
        [Tooltip("Schuss-Sound der Bordkanone. 3D abgespielt am Heli -> der Spieler hoert, aus welcher Richtung die Feuerunterstuetzung kommt.")]
        public AudioClip gunshotSound;
        [Tooltip("Min. Sekunden zwischen zwei Schuss-Sounds (verhindert ueberladene Salven).")]
        public float gunshotSoundInterval = 0.09f;
        [Range(0f, 1f)] public float gunshotVolume = 0.6f;

        [Header("Referenzen")]
        [Tooltip("Der Spieler. Leer = automatisch gesucht.")]
        public Transform player;
        [Header("Zielvorgabe (Insurgency-Gruppe)")]
        [Tooltip("Nur diese Gegner werden bevorzugt beschossen (zugewiesen vom Heli-Controller nach dem Raketen-Anruf). Leer = alle nahen Feinde.")]
        public List<EnemyController> targetOverride = new List<EnemyController>();
        [Tooltip("Reichweite fuer 'targetOverride' (meist groesser als engagementRadius, damit der Heli die angreifende Gruppe auch staendig/aus der Hoehe trifft).")]
        public float overrideEngagementRadius = 220f;

        private Transform root;
        private HelicopterExtractionController extraction;
        private float ammo;
        private float nextBurstTime;
        private float burstEndTime;
        private float nextShotInBurstTime;
        private float aliveTime;
        private float nextRocketTime;
        private float nextPassengerShotTime;
        private int rocketsRemaining;
        private int passengerAmmoRemaining;
        private Camera playerCamera;
        private Transform currentTarget;
        private static readonly Collider[] overlapBuffer = new Collider[64];
        private static readonly RaycastHit[] sideGunHitBuffer = new RaycastHit[32];
        private readonly List<Transform> fireList = new List<Transform>();

        private void Awake()
        {
            root = transform;
            extraction = GetComponentInParent<HelicopterExtractionController>(true);
        }

        private void Start()
        {
            if (player == null) player = FindPlayer();
            ammo = totalAmmo;
            rocketsRemaining = rocketCount;
            passengerAmmoRemaining = sideGunAmmo;
            playerCamera = player != null ? player.GetComponentInChildren<Camera>(true) : Camera.main;

            // Laesst der Heli eine Exit-Flugeinheit, uebernimmt DIESE die Position
            // (Abstieg/Flug). Dann hier KEINEN serienmaessigen Schwebe-Teleport setzen.
            if (extraction == null && player != null) root.position = FollowHoverPoint(player);
        }

        private void Update()
        {
            if (player == null) return;

            // Falls die Exit-Einheit erst zur Laufzeit (per AddComponent) ergaenzt wurde,
            // nachziehen, damit sie die Position uebernimmt und nicht dieser doppelt lenkt.
            if (extraction == null) extraction = GetComponentInParent<HelicopterExtractionController>(true);

            aliveTime += Time.deltaTime;
            if (lifetime > 0f && aliveTime >= lifetime && extraction == null)
            {
                Destroy(gameObject);
                return;
            }

            // Position NUR selbst steuern, wenn keine Exit-Flugeinheit aktiv ist.
            // Sonst wuerde sie mit einer haengenden hohen Schwebe den Abstieg/
            // Einsteig-/Exit-Flug des Spielers zerstoeren.
            if (extraction == null)
                root.position = Vector3.Lerp(root.position, FollowHoverPoint(player), followLerp * Time.deltaTime);

            if (extraction != null && extraction.IsSeated &&
                extraction.State == HelicopterExtractionController.ExtractionState.FlyingToExit)
                TickPassengerGun();

            if (unlimitedAmmoDuringExtraction && extraction != null)
            {
                if (ammo <= 0f) ammo = Mathf.Max(1f, totalAmmo);
                if (rocketsRemaining <= 0) rocketsRemaining = Mathf.Max(1, rocketCount);
            }

            if (ammo > 0f) TickMachineGunSupport();
            if (enableRocketSupport && rocketsRemaining > 0 && currentTarget != null && Time.time >= nextRocketTime)
                FireSupportRocket(currentTarget);
        }

        private void TickMachineGunSupport()
        {

            if (Time.time >= nextBurstTime)
            {
                currentTarget = AcquireTarget();
                if (currentTarget != null)
                {
                    nextBurstTime = Time.time + burstInterval;
                    burstEndTime = Time.time + burstDuration;
                    nextShotInBurstTime = Time.time;
                }
                else
                {
                    // kein Ziel: bald erneut suchen
                    nextBurstTime = Time.time + 0.5f;
                }
            }

            if (currentTarget != null && Time.time < burstEndTime && Time.time >= nextShotInBurstTime)
            {
                nextShotInBurstTime = Time.time + (1f / Mathf.Max(1f, shotsPerSecond));
                FireRoundAt(currentTarget);
            }
        }

        private void FireSupportRocket(Transform target)
        {
            if (target == null) return;

            nextRocketTime = Time.time + Mathf.Max(0.5f, rocketInterval);
            rocketsRemaining--;

            if (target == null || !target.gameObject.activeInHierarchy) return;

            Transform muzzle = rocketMuzzle != null ? rocketMuzzle : root;
            if (muzzle == null) return;

            Vector3 direction = (target.position - muzzle.position).normalized;
            if (direction.sqrMagnitude < 0.001f) direction = root.forward;

            GameObject rocketObject;
            if (rocketPrefab != null)
            {
                rocketObject = Instantiate(rocketPrefab, muzzle.position, Quaternion.LookRotation(direction));
            }
            else
            {
                rocketObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                rocketObject.name = "HelicopterSupportRocket";
                rocketObject.transform.position = muzzle.position;
                rocketObject.transform.localScale = Vector3.one * 0.25f;
                rocketObject.transform.rotation = Quaternion.LookRotation(direction);
            }

            if (rocketObject == null) return;

            // JetRocket requires a supported Collider. Prefabs can also contain
            // renderer-only placeholders (for example TracerPlaceholder), so add
            // a small trigger sphere before the projectile component.
            Collider rocketCollider = rocketObject.GetComponentInChildren<Collider>();
            if (rocketCollider == null)
            {
                SphereCollider sphere = rocketObject.AddComponent<SphereCollider>();
                sphere.radius = 0.25f;
                sphere.isTrigger = true;
            }
            else
            {
                rocketCollider.isTrigger = true;
            }

            JetRocket rocket = rocketObject.GetComponent<JetRocket>();
            if (rocket == null) rocket = rocketObject.AddComponent<JetRocket>();
            if (rocket == null) { Destroy(rocketObject); return; }
            rocket.Init(direction, rocketSpeed, rocketExplosionRadius, rocketExplosionDamage,
                rocketHomingStrength, ~0, gameObject);
        }

        private void TickPassengerGun()
        {
            if (sideGunFireKey == KeyCode.None || !Input.GetKey(sideGunFireKey) ||
                Time.time < nextPassengerShotTime || passengerAmmoRemaining <= 0)
                return;

            Camera aimCamera = playerCamera != null ? playerCamera : Camera.main;
            if (aimCamera == null) return;

            nextPassengerShotTime = Time.time + 60f / Mathf.Max(1f, sideGunRoundsPerMinute);
            passengerAmmoRemaining--;

            Ray cameraRay = aimCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Vector3 aimPoint = cameraRay.origin + cameraRay.direction * sideGunRange;
            Vector3 origin = sideGunMuzzle != null ? sideGunMuzzle.position : root.TransformPoint(sideGunLocalOffset);
            Vector3 direction = (aimPoint - origin).normalized;
            int hitCount = Physics.RaycastNonAlloc(origin, direction, sideGunHitBuffer,
                sideGunRange, sideGunLayers, QueryTriggerInteraction.Ignore);

            int closestIndex = -1;
            float closestDistance = float.PositiveInfinity;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = sideGunHitBuffer[i];
                if (hit.collider == null || hit.collider.transform.root == transform.root ||
                    (player != null && hit.collider.transform.root == player.root) || hit.distance >= closestDistance)
                    continue;

                closestIndex = i;
                closestDistance = hit.distance;
            }

            if (closestIndex < 0) return;
            RaycastHit targetHit = sideGunHitBuffer[closestIndex];
            var damageable = targetHit.collider.GetComponentInParent<IDamageable>();
            damageable?.ApplyDamage(sideGunDamage, targetHit.point, direction);
            PlayGunshot();
        }

        private void FireRoundAt(Transform target)
        {
            if (target == null || ammo <= 0f) return;

            Vector3 origin = root.position + root.up * 0f;
            Vector3 direction = (target.position - origin).normalized;
            // Wand-Check bis zum Ziel selbst (statt fix auf engagementRadius), damit
            // auch ueber weite Distanz (targetOverride bei 200m) korrekt beschossen wird.
            float checkDistance = Vector3.Distance(origin, target.position);

            // Ziel-Gruppe (targetOverride): KEIN Hard-Wall-Block.
            // Die Maschine schwebt in Hoehe ueber dem Ziel; die abfallende Gerade kreuzt
            // dabei Terrain/Gebaeude zwischen Heli und Ziel. Das ist KEIN Fehlschuss -
            // die Burst ruft von oben herunter. Fuer Designate-Ziele daher nur den
            // Schuss zulassen, ohne die Mauer-Blockade auf them Gelaeufe.
            bool isDesignated = false;
            if (targetOverride != null)
            {
                for (int i = 0; i < targetOverride.Count; i++)
                {
                    if (targetOverride[i] != null && targetOverride[i].transform == target)
                    { isDesignated = true; break; }
                }
            }

            if (!ignoreWalls && !isDesignated &&
                Physics.Raycast(origin, direction, out RaycastHit wall, checkDistance, ~0, QueryTriggerInteraction.Ignore))
            {
                // Treffen wir diese Mauer, gilt der Schuss als blockiert.
                if (wall.collider.transform.root != target.root &&
                    wall.collider.GetComponentInParent<LimbHealthSystem>() == null)
                {
                    ammo -= 1f;
                    return;
                }
            }

            // Echten Schaden am Ziel-Limb-System verursachen.
            var limbSystem = target.GetComponentInParent<LimbHealthSystem>();
            if (limbSystem != null)
            {
                LimbType limb = RandomLimb();
                limbSystem.ApplyDamageToLimb(limb, shotDamage);
            }

            ammo -= 1f;

            // Kurzer sichtbarer Trace-Impakt erzeugen. Start = Mündung des Helis,
            // Ziel = getroffener Punkt. Mit gesetztem Start/Ende fliegt der Tracer
            // einmal durch und zerstoert sich damit selbst (kein Leak mehr).
            SpawnTraceImpact(origin, target.position);

            PlayGunshot();
        }

        /// <summary> Schuss-Sound am Heli, 3D -> der Spieler hoert die Richtung,
        /// aus der die Feuerunterstuetzung kommt. Gedaempft alle paar Schuss, damit
        /// eine Salve nicht wie ein ununterscheidbares Rauschen klingt. </summary>
        private void PlayGunshot()
        {
            if (gunshotSound == null) return;

            // Min-Abstand zwischen den Schuss-Sounds, sonst ueberlappen sich die
            // Einzelschuesse bei schneller Folge ununterscheidbar.
            float now = Time.time;
            if (now - lastGunshotTime < gunshotSoundInterval) return;
            lastGunshotTime = now;

            if (gunAudio == null)
            {
                gunAudio = gameObject.AddComponent<AudioSource>();
                gunAudio.playOnAwake = false;
                gunAudio.spatialBlend = 1f;    // 3D -> Richtung/Entfernung hoerbar
                gunAudio.volume = Mathf.Clamp01(gunshotVolume);
                gunAudio.pitch = 1f;
                gunAudio.minDistance = 25f;
                gunAudio.maxDistance = 220f;
            }
            gunAudio.pitch = Random.Range(0.96f, 1.04f);
            gunAudio.PlayOneShot(gunshotSound, Mathf.Clamp01(gunshotVolume));
        }

        private void SpawnTraceImpact(Vector3 from, Vector3 to)
        {
            if (tracerImpactPrefab == null) return;
            GameObject go = Instantiate(tracerImpactPrefab, from, Quaternion.identity);
            Tracer tracer = go != null ? go.GetComponent<Tracer>() : null;
            if (tracer != null)
            {
                // Kurze, gut sichtbare Leuchtspur vom Heli bis zum Ziel.
                tracer.Init(from, to, 260f);
            }
            else if (go != null)
            {
                // Harte Absicherung: selbst ohne Tracer-Skript darf das Objekt nie
                // dauerhaft liegenbleiben (Perf.-Leck bei Dauerschuss).
                Destroy(go, 1.5f);
            }
        }

        private LimbType RandomLimb()
        {
            var limbs = new[] { LimbType.Head, LimbType.Thorax, LimbType.LeftArm, LimbType.RightArm, LimbType.LeftLeg, LimbType.RightLeg };
            return limbs[Random.Range(0, limbs.Length)];
        }

        private Transform AcquireTarget()
        {
            // Mit gesetzter Zielvorgabe wird NUR auf diese Gruppe geschossen
            // (z.B. die angreifende Death Insurgency), bis sie besiegt ist.
            if (targetOverride != null && targetOverride.Count > 0)
            {
                CleanupOverride();
                return AcquireFromOverride();
            }

            Transform best = null;
            float bestScore = float.MaxValue;
            Vector3 from = root.position;

            int hits = Physics.OverlapSphereNonAlloc(from, engagementRadius, overlapBuffer,
                ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
            {
                var col = overlapBuffer[i];
                var limb = col.GetComponentInParent<LimbHealthSystem>();
                if (limb == null || limb.IsDead) continue;
                if (player != null && limb.transform.root == player.root) continue;

                float dist = Vector3.Distance(from, col.transform.position);
                if (dist > engagementRadius) continue;

                // Kein striktes Line-of-Sight hier: die Maschine schwebt in grosser
                // Hoehe ueber dem Ziel, so besiegt die Gerade zu einem weiter entfernten
                // Boden-Ziel fast IMMER Terrain/Decken. Ein solcher Block wuerde jeden
                // Beschuss verhindern. Der echte Wand-Check passiert pro Schuss in
                // FireRoundAt (blockiert nur harte Hindernisse, die NICHT das Ziel sind).
                float score = dist * (1f + Random.value);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = limb.transform;
                }
            }

            return best;
        }

        /// <summary> Beseitigt tote/zerstoerte Eintraege der Zielvorgabe. </summary>
        private void CleanupOverride()
        {
            targetOverride.RemoveAll(t => t == null);
            targetOverride.RemoveAll(t => t.CurrentState == WAD.Enemies.EnemyState.Dead);
        }

        private Transform AcquireFromOverride()
        {
            Transform best = null;
            float bestScore = float.MaxValue;
            Vector3 from = root.position;

            for (int i = 0; i < targetOverride.Count; i++)
            {
                var enemy = targetOverride[i];
                if (enemy == null || enemy.CurrentState == WAD.Enemies.EnemyState.Dead) continue;

                var limb = enemy.GetComponentInParent<LimbHealthSystem>();
                if (limb == null || limb.IsDead) continue;
                if (player != null && limb.transform.root == player.root) continue;

                float dist = Vector3.Distance(from, enemy.transform.position);
                if (dist > overrideEngagementRadius) continue;

                // Wie oben: KEIN striktes Line-of-Sight. Aus der Schwebehoehe ist die
                // Sichtlinie zu einem weit entfernten Boden-Ziel praktisch nie frei -
                // so wuerde die Ziel-Gruppe (im Fokus-Modus/targetOverride) nie
                // beschossen. Der echte Wand-Check folgt pro Schuss in FireRoundAt.
                float score = dist * (1f + Random.value);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = limb.transform;
                }
            }

            return best;
        }

        private Vector3 FollowHoverPoint(Transform anchor)
        {
            Vector3 ground = anchor.position;
            if (Physics.Raycast(ground, Vector3.down, out RaycastHit hit, 300f, ~0, QueryTriggerInteraction.Ignore))
                ground = hit.point;
            return ground + Vector3.up * hoverHeight;
        }

        private Transform FindPlayer()
        {
            var movement = FindFirstObjectByType<WAD.Player.TarkovMovementController>();
            return movement != null ? movement.transform : null;
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.8f, 0.6f, 0.1f, 0.25f);
            Gizmos.DrawWireSphere(transform.position, engagementRadius);
            if (currentTarget != null)
            {
                Gizmos.color = Color.red;
                Gizmos.DrawLine(transform.position, currentTarget.position);
            }
        }
#endif
    }
}
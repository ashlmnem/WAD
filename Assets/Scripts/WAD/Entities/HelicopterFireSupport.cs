using System.Collections.Generic;
using UnityEngine;
using WAD.Combat;
using WAD.Enemies;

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
        [Header("Schweben/Verhalten")]
        [Tooltip("Schwebehoehe ueber dem Boden.")]
        public float hoverHeight = 45f;
        [Tooltip("Session-Dauer, danach signed der Heli ab. 0 = bleibt dauerhaft.")]
        public float lifetime = 90f;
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

        [Header("Trace-Impakt")]
        [Tooltip("Kleines Prefab, das beim Treffer kurz auf dem Ziel erscheint (optional). Leer = kein Trace-Impakt.")]
        public GameObject tracerImpactPrefab;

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
        private Transform currentTarget;
        private static readonly Collider[] overlapBuffer = new Collider[64];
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
            if (lifetime > 0f && aliveTime >= lifetime)
            {
                if (extraction == null) { Destroy(gameObject); return; }

                // Solange eine Exit-Flugeinheit mit aktivem Lande-Gate laeuft (die
                // Insurgentengruppe noch nicht besiegt), NIE deaktivieren - der Heli
                // muss weiter Feuerunterstuetzung geben.
                if (extraction.landingGateEnabled && extraction.insurgentGroup != null && extraction.insurgentGroup.Count > 0)
                    aliveTime = lifetime - 1f;
                else
                {
                    // Kein laufender Gate-Kampf mehr: nach Lebensdauer abschalten,
                    // aber den Spieler-Exit nie mitten im Flug abbrechen.
                    enabled = false;
                    return;
                }
            }

            // Position NUR selbst steuern, wenn keine Exit-Flugeinheit aktiv ist.
            // Sonst wuerde sie mit einer haengenden hohen Schwebe den Abstieg/
            // Einsteig-/Exit-Flug des Spielers zerstoeren.
            if (extraction == null)
                root.position = Vector3.Lerp(root.position, FollowHoverPoint(player), followLerp * Time.deltaTime);

            if (ammo <= 0f) return;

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

            // Kurzer sichtbarer Trace-Impakt erzeugen.
            SpawnTraceImpact(target.position);
        }

        private void SpawnTraceImpact(Vector3 point)
        {
            if (tracerImpactPrefab == null) return;
            Instantiate(tracerImpactPrefab, point, Quaternion.identity);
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
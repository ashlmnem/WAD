using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using WAD.Weapons;
using WAD.Combat;

namespace WAD.Enemies
{
    public enum EnemyState { Patrol, Investigate, Chase, Attack, Dead }

    /// <summary>
    /// Generisches Gegner-Grundgeruest, wiederverwendbar fuer alle Gegnertypen.
    /// Gesundheit laeuft jetzt komplett ueber LimbHealthSystem (Punkt 6) -
    /// dieses Skript implementiert selbst KEIN IDamageable mehr, sondern
    /// reagiert auf die Events des LimbHealthSystem.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    [RequireComponent(typeof(LimbHealthSystem))]
    public class EnemyController : MonoBehaviour
    {
        [Header("Wahrnehmung")]
        public float sightRange = 25f;
        public float attackRange = 15f;
        [Tooltip("Bewaffnete Gegner greifen/schiessen bis zu dieser Distanz an (melee bleibt bei attackRange). 0 = nutzt weaponLoadout.longRangeDistance, sonst 80.")]
        [Min(0f)] public float shootRange = 0f;
        [Tooltip("Wie lange der Gegner die letzte bekannte Spielerposition noch verfolgt, bevor er aufgibt")]
        [Min(0.5f)] public float loseTargetSeconds = 10f;
        public LayerMask playerLayer;
        public LayerMask obstructionLayers;

        [Header("Geraeusch-Wahrnehmung")]
        [Min(0f)] public float hearingRange = 160f;
        [Min(0f)] public float investigateDuration = 8f;
        [Min(0f)] public float investigateSearchRadius = 7f;
        [Min(0.1f)] public float investigateSearchInterval = 1.5f;

        [Header("Patrol")]
        public Transform[] patrolPoints;
        private int currentPatrolIndex;
        public float patrolWaitSeconds = 3f;
        private float patrolWaitTimer;

        [Header("Angriff")]
        public float damagePerHit = 15f;
        public float attackCooldown = 1.2f;
        private float lastAttackTime = -999f;

        // Leichtes taktisches Strafing beim Abfeuern (nur Nicht-Cover-AI).
        private float strafeTimer;
        private float strafeDuration;
        private Vector3 strafeDirection;

        [Header("Erweiterte KI (Punkt 9)")]
        public bool useCoverAI = true;
        public WAD.Procedural.LootTableSO deathLootTable;
        public WeaponSO droppedWeapon;
        [Range(0f, 1f)] public float droppedWeaponChance = 0.5f;
        public GameObject corpseLootPrefab;

        [Header("Gruppen-Anforderung (z.B. Death Insurgency)")]
        public bool requireGroupToAttack = false;
        public int minGroupSize = 2;
        public float groupCheckRadius = 15f;
        public LayerMask sameTypeLayer;

        [Header("Limb-Effekte")]
        [Tooltip("Geschwindigkeits-Multiplikator, wenn ein Bein zerstoert ist")]
        [Range(0.1f, 1f)] public float legDestroyedSpeedMultiplier = 0.4f;

        private NavMeshAgent agent;
        private LimbHealthSystem limbHealth;
        private EnemyWeaponLoadout weaponLoadout;
        private Transform playerTransform;
        private EnemyState state = EnemyState.Patrol;
        private float baseAgentSpeed;

        // Letzte Position, an der der Spieler tatsaechlich gesehen wurde.
        // Verhindert, dass der Gegner den Spieler durch Waende hindurch "spuert".
        private Vector3 lastKnownPlayerPosition;
        private float lastSeenTime = -999f;
        private float investigateUntil;
        private float nextInvestigationSearchTime;
        private Vector3 investigatePosition;

        // Leichte Ziel-Geschwindigkeitsrueckverfolgung (fuer Vorhalt/Fuehrung des
        // Waffensystems auf ein bewegtes Ziel aus grosser Distanz).
        private Vector3 knownPlayerVelocity;
        private Vector3 lastSampledPlayerPosition;
        private float lastPlayerSampleTime;
        public bool HasPlayerVelocityData { get; private set; }
        public Vector3 EstimatedPlayerVelocity
        {
            get
            {
                if (playerTransform == null) return Vector3.zero;
                SamplePlayerVelocity();
                return HasPlayerVelocityData ? knownPlayerVelocity : Vector3.zero;
            }
        }

        // Aufrufbar von aussen (z.B. EnemyWeaponLoadout), um die aktuelle Zielbewegung
        // zu messen und fuer die Schussfuehrung bereitzustellen.
        private void SamplePlayerVelocity()
        {
            if (playerTransform == null) return;
            Vector3 now = playerTransform.position;
            float t = Time.time;
            float dt = t - lastPlayerSampleTime;
            if (dt > 0.05f && Vector3.Distance(now, lastSampledPlayerPosition) > 0.01f)
            {
                knownPlayerVelocity = (now - lastSampledPlayerPosition) / dt;
                knownPlayerVelocity.y = 0f;
                HasPlayerVelocityData = true;
                lastSampledPlayerPosition = now;
                lastPlayerSampleTime = t;
            }
        }

        [Header("Wander-Fallback (falls keine Patrol Points gesetzt sind)")]
        public float wanderRadius = 15f;
        public float wanderWaitSeconds = 4f;
        private float wanderWaitTimer;

        public event System.Action<EnemyController> OnDeath;
        public event System.Action<EnemyController> OnSpottedPlayer;
        public event System.Action<EnemyController, float> OnDamaged; // (this, damageAmount)

        public EnemyState CurrentState => state;
        public bool IsEngagingPlayer => state == EnemyState.Chase || state == EnemyState.Attack;
        public Transform PlayerTransform => playerTransform;

        /// <summary> Effektive Angriffsreichweite: Melee-Gegner = attackRange,
        /// bewaffnete Gegner feuern aus grosser Entfernung (shootRange bzw. die
        /// lange Reichweite des Waffen-Loadouts). Wird bei der Zustands-Entscheidung
        /// anstelle von attackRange verwendet, damit Bewaffnete auch weit entfernt
        /// zuverlaessig in den Angriffs-Zustand wechseln. </summary>
        public float EffectiveEngageRange
        {
            get
            {
                if (weaponLoadout != null && weaponLoadout.HasWeapon)
                {
                    if (shootRange > 1f) return shootRange;
                    if (weaponLoadout.longRangeDistance > 1f) return weaponLoadout.longRangeDistance;
                    return 80f; // Standard-Schussreichweite
                }
                return attackRange;
            }
        }

        private void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            limbHealth = GetComponent<LimbHealthSystem>();
            weaponLoadout = GetComponent<EnemyWeaponLoadout>();
            baseAgentSpeed = agent.speed;
        }

        private void OnEnable()
        {
            if (limbHealth != null)
            {
                limbHealth.OnDied += HandleDied;
                limbHealth.OnLimbDamaged += HandleLimbDamaged;
                limbHealth.OnLimbDestroyed += HandleLimbDestroyed;
            }
            EnemyNoiseStimulus.Emitted += HandleHeardNoise;

            // Ersten Pfad sofort anfordern: ohne Ziel ist 'remainingDistance'
            // unendlich, wodurch die Ankunftspruefung in TickPatrol/TickWander
            // nie wahr wurde und der Gegner nie einen ersten Patrouillenpunkt
            // anlief (er stand still, bis er den Spieler entdeckte).
            if (agent != null && agent.isOnNavMesh && state != EnemyState.Dead)
            {
                RequestPatrolDestination();
            }
        }

        private void OnDisable()
        {
            if (limbHealth != null)
            {
                limbHealth.OnDied -= HandleDied;
                limbHealth.OnLimbDamaged -= HandleLimbDamaged;
                limbHealth.OnLimbDestroyed -= HandleLimbDestroyed;
            }
            EnemyNoiseStimulus.Emitted -= HandleHeardNoise;
        }

        /// <summary> Fordert sofort ein (erstes) Patrouillen-/Wanderziel an. </summary>
        private void RequestPatrolDestination()
        {
            if (patrolPoints != null && patrolPoints.Length > 0)
            {
                Transform point = patrolPoints[currentPatrolIndex];
                if (point != null) SetDestinationSafe(point.position);
                return;
            }

            Vector3 randomDirection = Random.insideUnitSphere * wanderRadius;
            randomDirection += transform.position;

            if (NavMesh.SamplePosition(randomDirection, out NavMeshHit hit, wanderRadius, NavMesh.AllAreas))
            {
                SetDestinationSafe(hit.position);
            }
        }

        // Wahrnehmung muss nicht jeden Frame laufen: ein Check alle ~0.15 s reicht (und ist pro Gegner
        // zufaellig versetzt, damit nicht alle Gegner im selben Frame rechnen).
        private const float DetectionInterval = 0.15f;
        private float nextDetectionTime;
        private static readonly Collider[] detectionBuffer = new Collider[128];

        private void Update()
        {
            if (state == EnemyState.Dead) return;

            if (Time.time >= nextDetectionTime)
            {
                nextDetectionTime = Time.time + DetectionInterval * Random.Range(0.8f, 1.2f);
                UpdatePlayerDetection();
            }

            switch (state)
            {
                case EnemyState.Patrol: TickPatrol(); break;
                case EnemyState.Investigate: TickInvestigate(); break;
                case EnemyState.Chase: EnsureOnNavMesh(); TickChase(); break;
                case EnemyState.Attack: EnsureOnNavMesh(); TickAttack(); break;
            }
        }

        private void HandleHeardNoise(Vector3 position, float audibleRadius, Transform source)
        {
            if (state == EnemyState.Dead || (source != null && source.root == transform.root)) return;

            float range = Mathf.Min(hearingRange, audibleRadius);
            if ((position - transform.position).sqrMagnitude > range * range) return;

            if (IsEngagingPlayer)
            {
                if (Time.time - lastSeenTime > DetectionInterval)
                {
                    lastKnownPlayerPosition = position;
                    lastSeenTime = Time.time;
                }
                return;
            }

            playerTransform = null;
            investigatePosition = position;
            investigateUntil = Time.time + investigateDuration;
            nextInvestigationSearchTime = 0f;
            state = EnemyState.Investigate;
            SetDestinationSafe(position);
            GetComponent<EnemyAudio>()?.NotifyAlerted();
        }

        private void TickInvestigate()
        {
            if (Time.time >= investigateUntil)
            {
                state = EnemyState.Patrol;
                RequestPatrolDestination();
                return;
            }

            if (!HasArrived() || Time.time < nextInvestigationSearchTime) return;
            nextInvestigationSearchTime = Time.time + investigateSearchInterval;

            Vector2 offset = Random.insideUnitCircle * investigateSearchRadius;
            Vector3 candidate = investigatePosition + new Vector3(offset.x, 0f, offset.y);
            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, investigateSearchRadius, NavMesh.AllAreas))
            {
                SetDestinationSafe(hit.position);
            }
        }

        // ---- Wahrnehmung ----
        private void UpdatePlayerDetection()
        {
            int hitCount = Physics.OverlapSphereNonAlloc(transform.position, sightRange, detectionBuffer, playerLayer,
                QueryTriggerInteraction.Ignore);

            Transform candidate = null;
            for (int i = 0; i < hitCount; i++)
            {
                var h = detectionBuffer[i];
                if (h == null) continue;
                if (h.transform.root == transform.root) continue; // niemals sich selbst als "Spieler" erkennen
                if (h.GetComponentInParent<EnemyController>() != null) continue; // niemals andere Gegner als "Spieler" erkennen
                candidate = h.transform;
                break;
            }

            // Kein Spieler in Reichweite ODER keine Sichtlinie: Ziel nach einer
            // Gnadenfrist aufgeben. Vorher hat ein einzelner Fehlschlag den
            // Zustand NICHT zurueckgesetzt - der Gegner verfolgte den Spieler
            // dadurch mit perfektem Wissen durch Waende hindurch.
            if (candidate == null || !HasLineOfSight(candidate))
            {
                if (IsEngagingPlayer && Time.time - lastSeenTime > loseTargetSeconds)
                {
                    state = EnemyState.Patrol;
                    playerTransform = null;
                }
                return;
            }

            bool wasEngaging = IsEngagingPlayer;

            playerTransform = candidate;
            lastKnownPlayerPosition = candidate.position;
            lastSeenTime = Time.time;

            // Zielgeschwindigkeit neu starten.
            HasPlayerVelocityData = false;
            knownPlayerVelocity = Vector3.zero;
            lastSampledPlayerPosition = candidate.position;
            lastPlayerSampleTime = Time.time;

            float distance = Vector3.Distance(transform.position, playerTransform.position);

            state = distance <= EffectiveEngageRange ? EnemyState.Attack : EnemyState.Chase;

            if (!wasEngaging) OnSpottedPlayer?.Invoke(this);
        }

        private bool HasLineOfSight(Transform target)
        {
            Vector3 origin = transform.position + Vector3.up * 1.5f;
            Vector3 targetPos = target.position + Vector3.up * 1.5f;
            Vector3 direction = targetPos - origin;

            if (Physics.Raycast(origin, direction.normalized, out RaycastHit hit, direction.magnitude,
                    obstructionLayers, QueryTriggerInteraction.Ignore))
            {
                return false;
            }
            return true;
        }

        /// <summary>
        /// Erreicht der Agent sein Ziel? WICHTIG: 'remainingDistance' ist
        /// UNENDLICH, solange kein Pfad berechnet wurde (Unity-Doku), und der
        /// Agent bleibt innerhalb seiner eigenen 'stoppingDistance' stehen.
        /// Ein fester Vergleich wie '&lt; 0.5f' ist deshalb NIE erfuellbar, wenn
        /// stoppingDistance >= 0.5 ist (im Projekt: 1.5).
        /// </summary>
        private bool HasArrived()
        {
            if (agent.pathPending) return false;
            if (!agent.hasPath) return true;                       // kein Pfad -> neues Ziel anfordern
            if (agent.pathStatus != NavMeshPathStatus.PathComplete) return true; // unerreichbar -> neues Ziel

            return agent.remainingDistance <= agent.stoppingDistance + 0.25f;
        }

        /// <summary> Setzt ein Ziel nur, wenn der Agent gueltig auf dem NavMesh liegt. </summary>
        private bool SetDestinationSafe(Vector3 destination)
        {
            if (!agent.isOnNavMesh || !agent.isActiveAndEnabled) return false;

            return agent.SetDestination(destination);
        }

        // ---- Patrol ----
        private void TickPatrol()
        {
            if (patrolPoints == null || patrolPoints.Length == 0)
            {
                TickWander();
                return;
            }

            if (!HasArrived()) return;

            patrolWaitTimer += Time.deltaTime;
            if (patrolWaitTimer < patrolWaitSeconds) return;

            patrolWaitTimer = 0f;
            currentPatrolIndex = (currentPatrolIndex + 1) % patrolPoints.Length;

            Transform point = patrolPoints[currentPatrolIndex];
            if (point != null) SetDestinationSafe(point.position);
        }

        private void TickWander()
        {
            if (!HasArrived()) return;

            wanderWaitTimer += Time.deltaTime;
            if (wanderWaitTimer < wanderWaitSeconds) return;

            wanderWaitTimer = 0f;
            Vector3 randomDirection = Random.insideUnitSphere * wanderRadius;
            randomDirection += transform.position;

            if (NavMesh.SamplePosition(randomDirection, out NavMeshHit hit, wanderRadius, NavMesh.AllAreas))
            {
                SetDestinationSafe(hit.position);
            }
        }

        // ---- Chase ----
        private void TickChase()
        {
            if (playerTransform == null) { state = EnemyState.Patrol; return; }

            // Bei aktivem Cover-AI besitzt EnemyCombatAI das Ziel des Agenten -
            // sonst ueberschreiben sich beide Skripte jeden Frame.
            if (useCoverAI) return;

            // Nur die zuletzt GESEHENE Position anlaufen, nicht die Live-Position.
            Vector3 destination = Time.time - lastSeenTime <= loseTargetSeconds
                ? lastKnownPlayerPosition
                : playerTransform.position;

            SetDestinationSafe(destination);
        }

        // ---- Attack ----
        private void TickAttack()
        {
            if (useCoverAI) return;

            if (playerTransform == null) { state = EnemyState.Patrol; return; }

            // Nicht durch Waende schiessen: ohne aktuelle Sichtlinie kein Angriff.
            if (!HasLineOfSight(playerTransform)) return;

            if (requireGroupToAttack && !HasEnoughGroupNearby())
            {
                SetDestinationSafe(transform.position);
                return;
            }

            SetDestinationSafe(transform.position);

            // Leichtes taktisches Strafing: bewaffnete Gegner treten gelegentlich einen
            // Schritt zur Seite, statt reglos zu stehen. Spärlich und kurz, damit sie
            // weiterhin gut zu treffen bleiben (Kampf bleibt gewinnbar).
            StrafeWhileFiring();

            transform.LookAt(new Vector3(playerTransform.position.x, transform.position.y, playerTransform.position.z));

            if (weaponLoadout != null && weaponLoadout.HasWeapon)
            {
                weaponLoadout.FireAt(GetPlayerAimPoint());
                return;
            }

            if (Time.time - lastAttackTime >= attackCooldown)
            {
                lastAttackTime = Time.time;
                PerformAttack();
            }
        }

        /// <summary> Leichtes taktisches Seitwaerts-Treten waehrend des Feuerns, damit
        /// bewaffnete Gegner nicht reglos stehen. Spärlich und kurz (nur Navigation,
        /// kein Dodge), damit der Kampf gewinnbar bleibt. </summary>
        private void StrafeWhileFiring()
        {
            if (weaponLoadout == null || !weaponLoadout.HasWeapon) return;
            if (agent == null || !agent.isOnNavMesh) return;

            strafeTimer += Time.deltaTime;

            if (strafeTimer > strafeDuration)
            {
                // Neue kurze Strafing-Bewegung beginnen - nur in ~40% der Faelle,
                // damit nicht pausenlos getanzt (und unbestreffbar) wird.
                if (Random.value < 0.4f)
                {
                    float duration = Random.Range(0.5f, 1.1f);
                    strafeDuration = duration;
                    strafeTimer = 0f;

                    Vector3 toPlayer = playerTransform != null
                        ? (playerTransform.position - transform.position).normalized
                        : transform.forward;
                    Vector3 right = Vector3.Cross(Vector3.up, toPlayer).normalized;
                    float side = Random.value < 0.5f ? -1f : 1f;
                    strafeDirection = right * side * Random.Range(2f, 4f);
                }
                else
                {
                    return; // Bleib stehen und feuere weiter.
                }
            }

            // Agent waehrend der Bewegung an den Seitwaerts-Punkt schicken,
            // danach (strafeTimer >= strafeDuration) wieder stoppen.
            Vector3 target = transform.position + strafeDirection;
            if (strafeTimer <= strafeDuration)
            {
                if (NavMesh.SamplePosition(target, out NavMeshHit sdHit, 2f, NavMesh.AllAreas))
                    SetDestinationSafe(sdHit.position);
            }
            else
            {
                SetDestinationSafe(transform.position);
            }
        }

        public void ExecuteAttack()
        {
            if (weaponLoadout != null && weaponLoadout.HasWeapon)
            {
                if (playerTransform != null) weaponLoadout.FireAt(GetPlayerAimPoint());
                return;
            }

            if (Time.time - lastAttackTime < attackCooldown) return;
            lastAttackTime = Time.time;
            PerformAttack();
        }

        public void ExecuteSuppressiveFire(Vector3 targetPoint, float spreadMultiplier)
        {
            if (weaponLoadout != null && weaponLoadout.HasWeapon)
            {
                weaponLoadout.FireAt(targetPoint, spreadMultiplier);
            }
        }

        public Vector3 GetPlayerAimPoint()
        {
            if (playerTransform == null) return transform.position;

            var targetHealth = playerTransform != null
                ? playerTransform.GetComponentInParent<LimbHealthSystem>()
                : null;

            return targetHealth != null ? targetHealth.transform.position : playerTransform.position;
        }

        /// <summary> Von EnemySuppressionController: versetzt den Gegner sofort in Kampfbereitschaft (Punkt 8). </summary>
        public void ForceEngagement()
        {
            if (state == EnemyState.Patrol) state = EnemyState.Chase;
        }

        /// <summary>
        /// Laesst den Gegner sofort ein konkretes Ziel (z.B. den Spieler) angreifen,
        /// ohne auf Sichtkontakt warten zu muessen. Ausgeloest z.B. vom Helikopter-
        /// Controller fuer die Spur erzwungener Feuerkaempfe (Death-Insurgency-Gruppe).
        /// Wird 'target' uebergeben, ersetzt das vor allem das sonst private
        /// 'playerTransform' - damit laeuft auch TickChase/TickAttack ohne natuerliche
        /// Wahrnehmung.
        /// </summary>
        public void ForceEngagePlayer(Transform target)
        {
            if (state == EnemyState.Dead) return;
            if (target == null) { ForceEngagement(); return; }

            // Rettungs-Anker: wenn der Gegner versehentlich AUSSERHALB des NavMesh
            // spawnt (z.B. in einem Haus), ist der Agent 'nicht auf dem Mesh' und
            // koennte niemals losruesten - er wuerde fuer immer stillstehen. Deshalb
            // hier direkt auf den naechsten gangbaren Punkt teleportieren.
            if (agent != null && !agent.isOnNavMesh)
            {
                if (NavMesh.SamplePosition(transform.position, out NavMeshHit rescueHit, 50f, NavMesh.AllAreas))
                {
                    agent.Warp(rescueHit.position);
                    transform.position = rescueHit.position;
                }
            }

            playerTransform = target;
            lastKnownPlayerPosition = target.position;
            lastSeenTime = Time.time;

            // Zielgeschwindigkeit neu starten (keinen uralten Sample-Wert verwenden).
            HasPlayerVelocityData = false;
            knownPlayerVelocity = Vector3.zero;
            lastSampledPlayerPosition = target.position;
            lastPlayerSampleTime = Time.time;

            float distance = Vector3.Distance(transform.position, target.position);
            state = distance <= EffectiveEngageRange ? EnemyState.Attack : EnemyState.Chase;

            if (agent != null && agent.isOnNavMesh) agent.isStopped = false;
        }

        /// <summary> Stellt sicher, dass der Agent tatsaechlich auf dem NavMesh sitzt
        /// (sonst scheitert jede SetDestination stumm und der Gegner friert ein).
        /// Wird beim Erreichen von Chase/Attack aufgerufen. </summary>
        private void EnsureOnNavMesh()
        {
            if (agent == null) return;
            if (agent.isOnNavMesh) { agent.isStopped = false; return; }

            if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 80f, NavMesh.AllAreas))
            {
                agent.Warp(hit.position);
                transform.position = hit.position;
                agent.isStopped = false;
            }
        }

        /// <summary>
        /// Zaehlt ANDERE Gegner in der Naehe. Vorher wurden schlicht die
        /// Collider der Abfrage gezaehlt - dazu gehoerten die eigenen
        /// Hitbox-Collider (alle auf dem Enemy-Layer), wodurch die Pruefung
        /// mit minGroupSize = 1 immer wahr war und die Gruppen-Anforderung
        /// der "Death Insurgency" nie etwas bewirkt hat.
        /// </summary>
        private static readonly HashSet<EnemyController> groupBuffer = new HashSet<EnemyController>();

        private bool HasEnoughGroupNearby()
        {
            int count = Physics.OverlapSphereNonAlloc(transform.position, groupCheckRadius, detectionBuffer, sameTypeLayer,
                QueryTriggerInteraction.Ignore);

            groupBuffer.Clear();
            for (int i = 0; i < count; i++)
            {
                var other = detectionBuffer[i] != null ? detectionBuffer[i].GetComponentInParent<EnemyController>() : null;
                if (other != null && other != this) groupBuffer.Add(other);
            }
            var others = groupBuffer;

            return others.Count >= minGroupSize;
        }

        /// <summary>
        /// Nahkampf-/einfacher Angriff trifft pauschal den Thorax (kein Raycast
        /// gegen konkrete Hitboxen noetig fuer diese Art von Angriff).
        /// Die Reichweite wird hier ERNEUT geprueft: EnemyCombatAI ruft
        /// ExecuteAttack() aus der Deckung heraus auf, ohne selbst eine
        /// Distanzpruefung zu machen - ohne diesen Guard traf der Gegner
        /// ueber die gesamte Karte.
        /// </summary>
        protected virtual void PerformAttack()
        {
            if (playerTransform == null) return;

            if (Vector3.Distance(transform.position, playerTransform.position) > attackRange)
            {
                return;
            }

            var targetLimbSystem = playerTransform.GetComponentInParent<LimbHealthSystem>();
            targetLimbSystem?.ApplyDamageToLimb(LimbType.Thorax, damagePerHit);
        }

        // ---- Limb-System-Events ----
        private void HandleLimbDamaged(LimbType limb, float amount)
        {
            OnDamaged?.Invoke(this, amount);

            if (state == EnemyState.Patrol)
            {
                state = EnemyState.Chase;
            }
        }

        private void HandleLimbDestroyed(LimbType limb)
        {
            if (limb == LimbType.LeftLeg || limb == LimbType.RightLeg)
            {
                agent.speed = baseAgentSpeed * legDestroyedSpeedMultiplier;
            }
        }

        private void HandleDied()
        {
            if (state == EnemyState.Dead) return;
            state = EnemyState.Dead;

            if (agent != null && agent.isOnNavMesh) agent.isStopped = true;

            // Kill-Zaehler fuer Taskmaster-Aufgaben fuehren
            WAD.Core.RunStateManager.Instance?.RegisterKill();

            OnDeath?.Invoke(this);

            SpawnLootableCorpse();

            // Destroy(this) hat zuvor EnemyCombatAI/EnemyAudio/SuppressionController
            // mit einer zerstoerten EnemyController-Referenz weiterlaufen lassen
            // (und EnemyCombatAI gab seine Deckung nie frei).
            var combatAI = GetComponent<EnemyCombatAI>();
            if (combatAI != null) combatAI.enabled = false;

            var suppression = GetComponent<EnemySuppressionController>();
            if (suppression != null) suppression.enabled = false;

            if (agent != null) agent.enabled = false;
            enabled = false;
        }

        private void SpawnLootableCorpse()
        {
            GameObject corpseObj = corpseLootPrefab != null
                ? Instantiate(corpseLootPrefab, transform.position, transform.rotation)
                : gameObject;

            if (corpseObj.GetComponent<Collider>() == null)
            {
                var corpseCollider = corpseObj.AddComponent<CapsuleCollider>();
                corpseCollider.center = Vector3.up * 0.9f;
                corpseCollider.height = 1.8f;
                corpseCollider.radius = 0.4f;
            }

            var searchable = corpseObj.GetComponent<WAD.Inventory.CorpseSearchable>();
            if (searchable == null) searchable = corpseObj.AddComponent<WAD.Inventory.CorpseSearchable>();
            if (searchable == null)
            {
                Debug.LogError($"[EnemyController:{name}] Failed to add CorpseSearchable to corpse '{corpseObj.name}'.", corpseObj);
                return;
            }

            searchable.lootTable = deathLootTable;
            searchable.droppedWeaponInstance = weaponLoadout != null ? weaponLoadout.EquippedWeapon : null;
            searchable.droppedWeapon = weaponLoadout != null && weaponLoadout.SelectedWeapon != null
                ? weaponLoadout.SelectedWeapon
                : droppedWeapon;
            searchable.droppedWeaponWorldPrefab = searchable.droppedWeapon != null
                ? searchable.droppedWeapon.worldModelPrefab
                : null;
            searchable.droppedWeaponChance = searchable.droppedWeaponInstance != null ? 1f : droppedWeaponChance;
            searchable.RollLoot();
            // Rest-Munition aus den Magazinen der Waffe als Loot bereitstellen.
            searchable.AddMagazineAmmoLoot(weaponLoadout != null ? weaponLoadout.EquippedWeapon : null);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, sightRange);
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, attackRange);
        }
    }

}
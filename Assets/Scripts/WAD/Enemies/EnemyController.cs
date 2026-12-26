using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using WAD.Weapons;
using WAD.Combat;

namespace WAD.Enemies
{
    public enum EnemyState { Patrol, Investigate, Chase, Attack, Dead }

    /// <summary>
    /// Generic enemy foundation reusable for all enemy types.
    /// Health now runs entirely through LimbHealthSystem (point 6);
    /// this script does NOT implement IDamageable itself but reacts
    /// to LimbHealthSystem events.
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

        // Light tactical strafing while firing (non-cover AI only).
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

        // Last position where the player was actually seen.
        // Prevents the enemy from "sensing" the player through walls.
        private Vector3 lastKnownPlayerPosition;
        private float lastSeenTime = -999f;
        private float investigateUntil;
        private float nextInvestigationSearchTime;
        private Vector3 investigatePosition;

        // Light target velocity tracking (for lead/aim of the
        // weapon system against a moving target at long distance).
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

        // Callable externally (for example, by EnemyWeaponLoadout) to measure
        // current target movement for shot-leading.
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

        /// <summary>Effective attack range: melee enemies use attackRange;
        /// armed enemies fire at long distance (shootRange or the weapon loadout's
        /// long range). Used during state decisions instead of attackRange so armed
        /// enemies can engage at long distance.
        /// reliably transition into the attack state.</summary>
        public float EffectiveEngageRange
        {
            get
            {
                if (weaponLoadout != null && weaponLoadout.HasWeapon)
                {
                    if (shootRange > 1f) return shootRange;
                    if (weaponLoadout.longRangeDistance > 1f) return weaponLoadout.longRangeDistance;
                    return 80f; // Default firing range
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

            // Automatically enable the radio-hunting behavior. The feature needs
            // no scene wiring: every enemy can investigate and destroy active radios.
            if (GetComponent<EnemyRadioBehavior>() == null)
                gameObject.AddComponent<EnemyRadioBehavior>();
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

            // Request the first path immediately: without a target, remainingDistance
            // is infinite, so arrival checks in TickPatrol/TickWander never succeeded
            // and the enemy never reached an initial patrol point (it stood still until
            // it detected the player).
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

        /// <summary>Immediately requests an initial patrol/wander target.</summary>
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

        // Perception does not need to run every frame: a check every ~0.15 s is enough
        // (with a random offset per enemy so they do not all calculate on the same frame).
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

        // ---- Perception ----
        private void UpdatePlayerDetection()
        {
            int hitCount = Physics.OverlapSphereNonAlloc(transform.position, sightRange, detectionBuffer, playerLayer,
                QueryTriggerInteraction.Ignore);

            Transform candidate = null;
            for (int i = 0; i < hitCount; i++)
            {
                var h = detectionBuffer[i];
                if (h == null) continue;
                if (h.transform.root == transform.root) continue; // never recognize itself as the player
                if (h.GetComponentInParent<EnemyController>() != null) continue; // never recognize another enemy as the player
                candidate = h.transform;
                break;
            }

            // No player in range or no line of sight: abandon the target after a grace period.
            // Previously, a single failed check did not reset state, so the enemy
            // chased the player with perfect knowledge through walls.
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

            // Restart target velocity sampling.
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
        /// Has the agent reached its target? IMPORTANT: remainingDistance is
        /// INFINITE until a path has been calculated (Unity documentation), and
        /// the agent remains inside its own 'stoppingDistance'.
        /// A fixed comparison such as '&lt; 0.5f' is therefore never achievable
        /// when stoppingDistance >= 0.5 (1.5 in this project).
        /// </summary>
        private bool HasArrived()
        {
            if (agent.pathPending) return false;
            if (!agent.hasPath) return true;                       // no path -> request a new target
            if (agent.pathStatus != NavMeshPathStatus.PathComplete) return true; // unreachable -> request a new target

            return agent.remainingDistance <= agent.stoppingDistance + 0.25f;
        }

        /// <summary>Sets a target only when the agent is validly positioned on the NavMesh.</summary>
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

            // With cover AI active, EnemyCombatAI owns the agent target.
            // otherwise both scripts would overwrite each other every frame.
            if (useCoverAI) return;

            // Approach only the LAST SEEN position, not the live position.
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

            // Do not fire through walls: without an active sightline, no attack.
            if (!HasLineOfSight(playerTransform)) return;

            if (requireGroupToAttack && !HasEnoughGroupNearby())
            {
                SetDestinationSafe(transform.position);
                return;
            }

            SetDestinationSafe(transform.position);

            // Light tactical strafing: armed enemies occasionally step sideways
            // instead of standing still. It is sparse and brief, so enemies
            // remain hittable and the fight stays winnable.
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

        /// <summary>Light tactical sidestepping while firing so armed enemies do not
        /// stand motionless. Sparse and brief (navigation only, no dodge), keeping
        /// the fight winnable.</summary>
        private void StrafeWhileFiring()
        {
            if (weaponLoadout == null || !weaponLoadout.HasWeapon) return;
            if (agent == null || !agent.isOnNavMesh) return;

            strafeTimer += Time.deltaTime;

            if (strafeTimer > strafeDuration)
            {
                // Start a new short strafing move in only ~40% of cases,
                // preventing constant dancing (and impossible-to-hit behavior).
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
                    return; // Stop moving and continue firing.
                }
            }

            // Move the agent toward the sidestep point during the strafing action,
            // then stop again once (strafeTimer >= strafeDuration).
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

        /// <summary>Called by EnemySuppressionController to place the enemy in combat readiness immediately (point 8).</summary>
        public void ForceEngagement()
        {
            if (state == EnemyState.Patrol) state = EnemyState.Chase;
        }

        /// <summary>
        /// Forces the enemy to immediately attack a specific target (for example, the player)
        /// without waiting for line of sight. Triggered by the helicopter controller
        /// for forced firefights (Death Insurgency group).
        /// When 'target' is supplied, it replaces the otherwise private
        /// 'playerTransform', allowing TickChase/TickAttack to run without natural
        /// natural perception.
        /// </summary>
        public void ForceEngagePlayer(Transform target)
        {
            if (state == EnemyState.Dead) return;
            if (target == null) { ForceEngagement(); return; }

            // Rescue anchor: if the enemy accidentally spawns OUTSIDE the NavMesh
            // (for example, inside a house), the agent is "off mesh" and could never
            // move. It would stand forever, so teleport it directly to the nearest
            // walkable point.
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

            // Restart target velocity sampling without reusing an old sample.
            HasPlayerVelocityData = false;
            knownPlayerVelocity = Vector3.zero;
            lastSampledPlayerPosition = target.position;
            lastPlayerSampleTime = Time.time;

            float distance = Vector3.Distance(transform.position, target.position);
            state = distance <= EffectiveEngageRange ? EnemyState.Attack : EnemyState.Chase;

            if (agent != null && agent.isOnNavMesh) agent.isStopped = false;
        }

        /// <summary>Ensures the agent is actually placed on the NavMesh
        /// (otherwise SetDestination silently fails and the enemy freezes).
        /// Called when entering Chase/Attack.</summary>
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
        /// Counts OTHER nearby enemies. Previously the overlap colliders were counted
        /// directly, including the enemy's own hitbox colliders (all on the Enemy layer).
        /// That made the check with minGroupSize = 1 always true, so the group requirement
        /// for "Death Insurgency" never worked.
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
        /// Melee/simple attacks hit the thorax broadly (no raycast against
        /// specific hitboxes is needed for this attack type).
        /// Range is checked again here: EnemyCombatAI calls ExecuteAttack() from
        /// cover without performing its own distance check. Without this guard,
        /// the enemy could hit across the entire map.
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

            // Track kill counts for Taskmaster objectives.
            WAD.Core.RunStateManager.Instance?.RegisterKill();

            OnDeath?.Invoke(this);

            SpawnLootableCorpse();

            // Destroy(this) previously left EnemyCombatAI, EnemyAudio, and SuppressionController
            // running with a destroyed EnemyController reference
            // (and EnemyCombatAI never released its cover).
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
            // Leave remaining ammunition from the weapon magazines as loot.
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
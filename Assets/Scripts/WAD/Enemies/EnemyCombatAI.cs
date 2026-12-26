using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace WAD.Enemies
{
    public enum CombatSubState { Advancing, InCover, SuppressiveFire }

    /// <summary>
    /// Replaces (when EnemyController.useCoverAI is true) the simple "stand still
    /// and shoot" logic with:
    ///
    /// 1) Cover hopping: periodically moves to a free nearby CoverPoint
    ///    instead of remaining in the open
    /// 2) Suppressive fire: when the player briefly breaks line of sight
    ///    (behind cover), the enemy still fires toward the last known position
    ///    to keep the player under pressure
    ///
    /// Deliberately simplified (no full "best cover based on firing angle"
    /// pathfinding); sufficient and performant for this project's scope.
    /// </summary>
    [RequireComponent(typeof(EnemyController))]
    [RequireComponent(typeof(NavMeshAgent))]
    public class EnemyCombatAI : MonoBehaviour
    {
        [Header("Cover Search")]
        public float coverSearchRadius = 20f;
        public float minTimeInCover = 3f;
        public float maxTimeInCover = 7f;
        public LayerMask coverLayer;

        [Header("Suppressive Fire")]
        public float loseSightGraceTime = 1.5f; // Time without sight before switching to Suppressive Fire
        public float suppressiveFireDuration = 4f;
        public float suppressiveFireCooldown = 2f;
        [Min(1f)] public float suppressiveSpreadMultiplier = 3f;

        [Header("Aggressive Rush")]
        [Tooltip("Instead of standing and firing, the enemy constantly rushes toward the player while firing. Off = old defensive behavior (advances only beyond EffectiveEngageRange; otherwise seeks cover).")]
        public bool useAggressiveRush = true;
        [Tooltip("Maximum distance the enemy closes to during a rush before stopping and firing.")]
        [Min(1f)] public float rushStopDistance = 6f;

        [Header("Corner Slicing")]
        public bool useCornerSlicing = true;
        [Min(0.1f)] public float cornerSliceDistance = 1.1f;
        [Min(0.1f)] public float cornerSliceInterval = 0.55f;
        [Min(0.1f)] public float cornerSliceNavSampleRadius = 1.5f;

        private EnemyController enemy;
        private NavMeshAgent agent;

        private CombatSubState subState = CombatSubState.Advancing;
        private CoverPoint currentCover;
        private float nextCoverSwitchTime;

        private Vector3 lastKnownPlayerPosition;
        private float timeWithoutSight;
        private float suppressiveFireTimer;
        private float lastSuppressiveShotTime;
        private float nextCornerSliceTime;
        private NavMeshPath cornerPath;
        private readonly Vector3[] cornerCandidates = new Vector3[2];

        // 'Stuck' detection: if the agent barely moves despite having a target and sight
        // (for example, trapped in wall geometry), warp it to the nearest
        // walkable point instead of leaving it frozen forever.
        private float stuckCheckTimer;
        private Vector3 stuckCheckPosition;
        private float stuckTime;
        [Tooltip("Time in seconds without movement after which the enemy is considered stuck and warped to a new position.")]
        public float stuckRecoveryTime = 3f;

        private void Awake()
        {
            enemy = GetComponent<EnemyController>();
            agent = GetComponent<NavMeshAgent>();
            cornerPath = new NavMeshPath();
        }

        private void OnEnable()
        {
            // When reactivated (for example, an enemy from a pool), start clean,
            // otherwise an old timestamp keeps the enemy in SuppressiveFire.
            timeWithoutSight = 0f;
            subState = CombatSubState.Advancing;

            // LAST KNOWN POSITION = own spawn position instead of (0,0,0).
            // Otherwise an enemy with no initial sight would search the world origin,
            // which also left it standing still.
            lastKnownPlayerPosition = transform.position;
            stuckCheckPosition = transform.position;
        }

        /// <summary>Stuck detection: when the enemy can see the player but does not move
        /// After stuckRecoveryTime, the agent is warped to the nearest NavMesh point
        /// and the target is reset. This recovers enemies trapped in wall geometry.
        /// Check every 0.5 s; 'nearStop' (enemy already very close) counts as a
        /// valid standstill, not as stuck.</summary>
        private void CheckStuckRecovery(bool hasSight)
        {
            if (!agent.isActiveAndEnabled || !agent.isOnNavMesh) return;

            stuckCheckTimer += Time.deltaTime;
            if (stuckCheckTimer < 0.5f) return;
            stuckCheckTimer = 0f;

            float moved = Vector3.Distance(transform.position, stuckCheckPosition);
            stuckCheckPosition = transform.position;

            bool nearStop = false;
            if (hasSight && enemy.PlayerTransform != null)
                nearStop = Vector3.Distance(transform.position, enemy.PlayerTransform.position) <= rushStopDistance + 1f;

            if (moved < 0.25f && !nearStop)
            {
                stuckTime += 0.5f;
                if (stuckTime >= stuckRecoveryTime)
                {
                    stuckTime = 0f;
                    agent.ResetPath();
                    if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit,
                            stuckRecoveryWarpRadius, NavMesh.AllAreas))
                    {
                        agent.Warp(hit.position);
                        transform.position = hit.position;
                    }
                    SetDestinationSafe(enemy.PlayerTransform != null
                        ? enemy.PlayerTransform.position : lastKnownPlayerPosition);
                }
            }
            else
            {
                stuckTime = 0f;
            }
        }

        [Tooltip("Search radius in meters around the enemy for a stuck-state recovery warp.")]
        public float stuckRecoveryWarpRadius = 12f;

        private void Update()
        {
            if (!enemy.useCoverAI) return;

            // Reset state when leaving combat (otherwise
            // keep the 'timeWithoutSight' counter running past early Update exits
            // (otherwise the enemy would not reset after the next sight loss).
            // immediately in SuppressiveFire).
            if (enemy.CurrentState != EnemyState.Attack && enemy.CurrentState != EnemyState.Chase)
            {
                if (currentCover != null) { currentCover.occupiedBy = null; currentCover = null; }
                subState = CombatSubState.Advancing;
                timeWithoutSight = 0f;
                return;
            }

            if (enemy.PlayerTransform == null) return;

            bool hasSight = HasLineOfSightToPlayer();

            if (hasSight)
            {
                lastKnownPlayerPosition = enemy.PlayerTransform.position;
                timeWithoutSight = 0f;
                if (subState == CombatSubState.SuppressiveFire) subState = CombatSubState.Advancing;
            }
            else
            {
                timeWithoutSight += Time.deltaTime;
                if (timeWithoutSight >= loseSightGraceTime && subState != CombatSubState.SuppressiveFire)
                {
                    subState = CombatSubState.SuppressiveFire;
                    suppressiveFireTimer = 0f;
                }
            }

            switch (subState)
            {
                case CombatSubState.Advancing: TickAdvancing(hasSight); break;
                case CombatSubState.InCover: TickInCover(hasSight); break;
                case CombatSubState.SuppressiveFire: TickSuppressiveFire(); break;
            }

            CheckStuckRecovery(hasSight);
        }

        private bool HasLineOfSightToPlayer()
        {
            Vector3 origin = transform.position + Vector3.up * 1.5f;
            Vector3 targetPos = enemy.PlayerTransform.position + Vector3.up * 1.5f;
            Vector3 direction = targetPos - origin;

            return !Physics.Raycast(origin, direction.normalized, direction.magnitude,
                enemy.obstructionLayers, QueryTriggerInteraction.Ignore);
        }

        // ---- Advancing: normally aim toward the player, then seek cover occasionally ----
        private void TickAdvancing(bool hasSight)
        {
            if (hasSight)
            {
                Transform target = enemy.PlayerTransform;
                if (target == null) return;
                Vector3 playerPos = target.position;
                float distance = Vector3.Distance(transform.position, playerPos);

                // AGGRESSIVE: do not stop and shoot; continuously close the gap
                // to the player while firing. Stop only very close (rushStopDistance),
                // skipping cover searches.
                if (useAggressiveRush)
                {
                    FaceTarget(playerPos);
                    if (distance > rushStopDistance)
                    {
                        SetDestinationSafe(playerPos);               // continuously advance
                        if (distance <= enemy.EffectiveEngageRange)
                            FaceAndFire();                           // fire while closing in
                    }
                    else
                    {
                        FaceAndFire();                               // at close range: stop and fire
                    }
                    return;                                          // no cover fallback during the rush
                }

                // Defensive (useAggressiveRush disabled): legacy behavior.
                if (distance > enemy.EffectiveEngageRange)
                {
                    SetDestinationSafe(playerPos);
                    FaceTarget(playerPos);
                }
                else
                {
                    FaceAndFire();
                }
            }
            else if (Time.time >= nextCornerSliceTime)
            {
                nextCornerSliceTime = Time.time + cornerSliceInterval;
                if (!TrySliceCorner()) SetDestinationSafe(lastKnownPlayerPosition);
            }

            if (Time.time >= nextCoverSwitchTime)
            {
                TryMoveToNewCover();
            }
        }

        private void TryMoveToNewCover()
        {
            CoverPoint best = FindNearestFreeCover();
            if (best == null)
            {
                // Set the timestamp anyway; otherwise the OverlapSphere
                // check runs every frame while no cover is in range.
                nextCoverSwitchTime = Time.time + Random.Range(minTimeInCover, maxTimeInCover);
                return;
            }

            if (currentCover != null) currentCover.occupiedBy = null;

            currentCover = best;
            currentCover.occupiedBy = enemy;
            SetDestinationSafe(currentCover.transform.position);
            subState = CombatSubState.InCover;
            nextCoverSwitchTime = Time.time + Random.Range(minTimeInCover, maxTimeInCover);
        }

        /// <summary>Set the target only when the agent is validly positioned on the NavMesh.</summary>
        private bool SetDestinationSafe(Vector3 destination)
        {
            if (!agent.isOnNavMesh || !agent.isActiveAndEnabled) return false;
            return agent.SetDestination(destination);
        }

        /// <summary>See EnemyController.HasArrived; remainingDistance is infinite without a valid path.</summary>
        private bool HasArrived()
        {
            if (agent.pathPending) return false;
            if (!agent.hasPath) return true;
            if (agent.pathStatus != NavMeshPathStatus.PathComplete) return true;

            return agent.remainingDistance <= agent.stoppingDistance + 0.25f;
        }

        private CoverPoint FindNearestFreeCover()
        {
            Collider[] hits = Physics.OverlapSphere(transform.position, coverSearchRadius, coverLayer);
            CoverPoint nearest = null;
            float nearestDist = float.MaxValue;

            foreach (var hit in hits)
            {
                var cover = hit.GetComponentInParent<CoverPoint>();
                if (cover == null || cover.IsOccupied) continue;

                float dist = Vector3.Distance(transform.position, cover.transform.position);
                float exposurePenalty = 0f;
                if (enemy.PlayerTransform != null)
                {
                    Vector3 coverEye = cover.transform.position + Vector3.up * 1.5f;
                    Vector3 playerEye = enemy.PlayerTransform.position + Vector3.up * 1.5f;
                    bool exposed = !Physics.Linecast(coverEye, playerEye, enemy.obstructionLayers,
                        QueryTriggerInteraction.Ignore);
                    if (exposed) exposurePenalty = coverSearchRadius * 0.75f;
                }

                float score = dist + exposurePenalty;
                if (score < nearestDist)
                {
                    nearestDist = score;
                    nearest = cover;
                }
            }
            return nearest;
        }

        // ---- InCover: wait until at the target, then fire and eventually choose new cover ----
        private void TickInCover(bool hasSight)
        {
            bool arrived = HasArrived();

            if (arrived && hasSight)
            {
                FaceAndFire();
            }

            if (Time.time >= nextCoverSwitchTime)
            {
                subState = CombatSubState.Advancing;
                if (currentCover != null) { currentCover.occupiedBy = null; currentCover = null; }
            }
        }

        // ---- Suppressive Fire: fire at the last known position despite no line of sight ----
        private void TickSuppressiveFire()
        {
            suppressiveFireTimer += Time.deltaTime;
            if (suppressiveFireTimer >= suppressiveFireDuration)
            {
                subState = CombatSubState.Advancing;
                return;
            }

            transform.LookAt(new Vector3(lastKnownPlayerPosition.x, transform.position.y, lastKnownPlayerPosition.z));

            if (Time.time >= nextCornerSliceTime)
            {
                nextCornerSliceTime = Time.time + cornerSliceInterval;
                if (!TrySliceCorner()) SetDestinationSafe(lastKnownPlayerPosition);
            }

            if (Time.time - lastSuppressiveShotTime >= suppressiveFireCooldown)
            {
                lastSuppressiveShotTime = Time.time;
                enemy.ExecuteSuppressiveFire(lastKnownPlayerPosition, suppressiveSpreadMultiplier);
            }
        }

        private bool TrySliceCorner()
        {
            if (!useCornerSlicing || !agent.isActiveAndEnabled || !agent.isOnNavMesh) return false;

            Vector3 towardTarget = lastKnownPlayerPosition - transform.position;
            towardTarget.y = 0f;
            if (towardTarget.sqrMagnitude < 0.01f) return false;
            towardTarget.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, towardTarget).normalized;
            cornerCandidates[0] = transform.position + side * cornerSliceDistance + towardTarget * 0.35f;
            cornerCandidates[1] = transform.position - side * cornerSliceDistance + towardTarget * 0.35f;

            Vector3 bestPosition = Vector3.zero;
            float bestScore = float.PositiveInfinity;
            bool found = false;

            foreach (Vector3 candidate in cornerCandidates)
            {
                if (!NavMesh.SamplePosition(candidate, out NavMeshHit navHit, cornerSliceNavSampleRadius, NavMesh.AllAreas)) continue;
                if (!agent.CalculatePath(navHit.position, cornerPath) || cornerPath.status != NavMeshPathStatus.PathComplete) continue;

                Vector3 eye = navHit.position + Vector3.up * 1.5f;
                Vector3 target = lastKnownPlayerPosition + Vector3.up * 1.4f;
                bool visible = !Physics.Linecast(eye, target, enemy.obstructionLayers, QueryTriggerInteraction.Ignore);
                float score = Vector3.Distance(transform.position, navHit.position) +
                    (visible ? 0f : cornerSliceDistance * 2f);

                if (score >= bestScore) continue;
                bestScore = score;
                bestPosition = navHit.position;
                found = true;
            }

            return found && SetDestinationSafe(bestPosition);
        }

        private void FaceAndFire()
        {
            if (enemy.PlayerTransform == null) return;

            // Do not fire through walls: cover does not automatically imply line of sight.
            if (!HasLineOfSightToPlayer()) return;

            // Armed enemies use their configured firing range;
            // unarmed enemies remain limited to melee range.
            if (Vector3.Distance(transform.position, enemy.PlayerTransform.position) > enemy.EffectiveEngageRange) return;

            FaceTarget(enemy.PlayerTransform.position);
            enemy.ExecuteAttack();
        }

        private void FaceTarget(Vector3 targetPosition)
        {
            Vector3 direction = targetPosition - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(direction);
        }

        /// <summary>
        /// Called by EnemySuppressionController (point 8): forces immediate
        /// retreat to the nearest cover and blind fire, regardless of the current state.
        /// </summary>
        public void ForceSuppressed(float duration)
        {
            CoverPoint best = FindNearestFreeCover();
            if (best != null)
            {
                if (currentCover != null) currentCover.occupiedBy = null;
                currentCover = best;
                currentCover.occupiedBy = enemy;
                SetDestinationSafe(currentCover.transform.position);
            }

            subState = CombatSubState.SuppressiveFire;
            suppressiveFireTimer = suppressiveFireDuration - Mathf.Min(duration, suppressiveFireDuration);
            lastKnownPlayerPosition = enemy.PlayerTransform != null ? enemy.PlayerTransform.position : transform.position;
        }

        private void OnDestroy()
        {
            if (currentCover != null) currentCover.occupiedBy = null;
        }
    }
}
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace WAD.Enemies
{
    public enum CombatSubState { Advancing, InCover, SuppressiveFire }

    /// <summary>
    /// Ersetzt (bei EnemyController.useCoverAI = true) die simple "stehenbleiben
    /// und schiessen"-Logik durch:
    ///
    /// 1) Cover-Hopping: wechselt periodisch zu einer freien CoverPoint-Position
    ///    in der Naehe, statt frei im offenen Feld stehen zu bleiben
    /// 2) Suppressive Fire: wenn der Spieler kurzzeitig keine Sichtlinie hat
    ///    (hinter Deckung), feuert der Gegner trotzdem in Richtung der letzten
    ///    bekannten Position, um den Spieler unter Druck zu halten
    ///
    /// Bewusst vereinfacht (kein echtes "beste Deckung basierend auf Schusswinkel"-
    /// Pathfinding) - fuer den Umfang des Projekts ausreichend und performant.
    /// </summary>
    [RequireComponent(typeof(EnemyController))]
    [RequireComponent(typeof(NavMeshAgent))]
    public class EnemyCombatAI : MonoBehaviour
    {
        [Header("Cover-Suche")]
        public float coverSearchRadius = 20f;
        public float minTimeInCover = 3f;
        public float maxTimeInCover = 7f;
        public LayerMask coverLayer;

        [Header("Suppressive Fire")]
        public float loseSightGraceTime = 1.5f; // Zeit ohne Sichtlinie, bevor auf Suppressive Fire umgeschaltet wird
        public float suppressiveFireDuration = 4f;
        public float suppressiveFireCooldown = 2f;
        [Min(1f)] public float suppressiveSpreadMultiplier = 3f;

        [Header("Agressiver Rush")]
        [Tooltip("Statt 'stehen bleiben und schiessen' stuerzt sich der Gegner staendig zum Spieler vor und feuert dabei. Aus = altes defensives Verhalten (ruckt erst ab EffectiveEngageRange, sucht sonst Deckung).")]
        public bool useAggressiveRush = true;
        [Tooltip("Distanz, auf die der Gegner beim Rush maximal heranrueckt, bevor er feststeht und feuert.")]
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

        // 'Stuck'-Erkennung: wenn der Agent trotz Ziel und Sicht sich ueber eine
        // Zeit kaum bewegt (z.B. in Wand-Geometrie eingeklemmt), wird er auf den
        // naechsten gangbaren Punkt gewarpt - sonst friert er fuer immer ein.
        private float stuckCheckTimer;
        private Vector3 stuckCheckPosition;
        private float stuckTime;
        [Tooltip("Zeit (Sekunden) ohne Bewegung, nach der der Gegner als 'stuck' gilt und neu gewarpt wird.")]
        public float stuckRecoveryTime = 3f;

        private void Awake()
        {
            enemy = GetComponent<EnemyController>();
            agent = GetComponent<NavMeshAgent>();
            cornerPath = new NavMeshPath();
        }

        private void OnEnable()
        {
            // Beim Wiederaktivieren (z.B. gegner aus dem Pool) sauber starten,
            // sonst haelt ein alter Zeitstempel den Gegner in SuppressiveFire.
            timeWithoutSight = 0f;
            subState = CombatSubState.Advancing;

            // LETZTE BEKANNTE POSITION = eigene Spawn-Position statt (0,0,0).
            // Ohne das wuerde ein Gegner ohne Anfangssicht auf den Ursprung der
            // Welt losruesten und dort feststellen - auch das war 'stehen still'.
            lastKnownPlayerPosition = transform.position;
            stuckCheckPosition = transform.position;
        }

        /// <summary> Stuck-Erkennung: bei Sicht zum Spieler aber ohne jede Bewegung
        /// ueber stuckRecoveryTime wird der Agent auf den naechsten NavMesh-Punkt
        /// gewarpt und das Ziel neu gesetzt. Heilt Gegner, die in Wand-Geometrie
        /// eingeklemmt sind. Alle 0.5s eine Probe; 'nearStop' (Gegner schon ganz
        /// nah) zaehlt als zulae ssige Standpause, nicht als Stuck. </summary>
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

        [Tooltip("Suchradius (Meter) fuer den Stuck-Rettungs-Warp um den Gegner herum.")]
        public float stuckRecoveryWarpRadius = 12f;

        private void Update()
        {
            if (!enemy.useCoverAI) return;

            // Beim Verlassen des Kampfes Zustand zuruecksetzen (vorher lief der
            // 'timeWithoutSight'-Zaehler unbegrenzt weiter, weil Update frueh
            // ausgestiegen ist - der Gegner ging beim naechsten Sichtverlust
            // sofort in SuppressiveFire).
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

        // ---- Advancing: normal in Richtung/auf den Spieler zielen, danach ab und zu Deckung suchen ----
        private void TickAdvancing(bool hasSight)
        {
            if (hasSight)
            {
                Transform target = enemy.PlayerTransform;
                if (target == null) return;
                Vector3 playerPos = target.position;
                float distance = Vector3.Distance(transform.position, playerPos);

                // AGGRESSIV: nicht stehen bleiben und schiessen, sondern die Luecke
                // zum Spieler UNUNTERBROCHEN schliessen und dabei feuern. Ersteht
                // erst ganz nah (rushStopDistance). Deckungssuche wird dabei uebersprungen.
                if (useAggressiveRush)
                {
                    FaceTarget(playerPos);
                    if (distance > rushStopDistance)
                    {
                        SetDestinationSafe(playerPos);               // staendig vorruecken
                        if (distance <= enemy.EffectiveEngageRange)
                            FaceAndFire();                           // im Anflug schon schiessen
                    }
                    else
                    {
                        FaceAndFire();                               // ganz nah: feststellen & feuern
                    }
                    return;                                          // kein Cover-Rueckzug beim Rush
                }

                // Defensiv (useAggressiveRush aus): altes Verhalten.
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
                // Zeitstempel trotzdem setzen - sonst laeuft die OverlapSphere-
                // Abfrage JEDEN Frame, wenn keine Deckung in Reichweite ist.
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

        /// <summary> Ziel nur setzen, wenn der Agent gueltig auf dem NavMesh liegt. </summary>
        private bool SetDestinationSafe(Vector3 destination)
        {
            if (!agent.isOnNavMesh || !agent.isActiveAndEnabled) return false;
            return agent.SetDestination(destination);
        }

        /// <summary> Siehe EnemyController.HasArrived - 'remainingDistance' ist ohne Pfad unendlich. </summary>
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

        // ---- InCover: warten bis am Ziel, dann feuern, danach irgendwann neue Deckung ----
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

        // ---- Suppressive Fire: auf letzte bekannte Position feuern, obwohl kein Sichtkontakt ----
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

            // Kein Feuern durch Waende: Deckung bedeutet nicht automatisch Sicht.
            if (!HasLineOfSightToPlayer()) return;

            // Bewaffnete Gegner nutzen ihre konfigurierte Schussreichweite;
            // unbewaffnete Gegner bleiben auf ihre Nahkampfreichweite begrenzt.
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
        /// Von EnemySuppressionController aufgerufen (Punkt 8): erzwingt sofortige
        /// Flucht zur naechsten Deckung + Blindfeuer, unabhaengig vom aktuellen Zustand.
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
using UnityEngine;
using UnityEngine.AI;
using WAD.Radio;

namespace WAD.Enemies
{
    [RequireComponent(typeof(EnemyController))]
    [RequireComponent(typeof(NavMeshAgent))]
    [RequireComponent(typeof(EnemyWeaponLoadout))]
    public class EnemyRadioBehavior : MonoBehaviour
    {
        [Min(1f)] public float radioHearRange = 45f;
        [Min(0.5f)] public float radioDestructionRange = 25f;
        [Min(0.1f)] public float decisionInterval = 0.25f;

        private EnemyController enemy;
        private NavMeshAgent agent;
        private EnemyWeaponLoadout weaponLoadout;
        private RadioController targetRadio;
        private float nextDecisionTime;

        private void Awake()
        {
            enemy = GetComponent<EnemyController>();
            agent = GetComponent<NavMeshAgent>();
            weaponLoadout = GetComponent<EnemyWeaponLoadout>();
        }

        private void Update()
        {
            if (enemy == null || enemy.CurrentState == EnemyState.Dead) return;
            if (Time.time < nextDecisionTime) return;
            nextDecisionTime = Time.time + decisionInterval;

            if (enemy.IsEngagingPlayer) return;

            RadioController nearest = FindNearestRadio();
            if (nearest == null)
            {
                targetRadio = null;
                return;
            }

            targetRadio = nearest;
            Vector3 radioPosition = targetRadio.transform.position;
            float distance = Vector3.Distance(transform.position, radioPosition);

            if (agent != null && agent.isOnNavMesh)
            {
                if (distance > Mathf.Min(radioDestructionRange, radioHearRange * 0.55f))
                {
                    agent.isStopped = false;
                    agent.SetDestination(radioPosition);
                }
                else
                {
                    agent.isStopped = true;
                }
            }

            if (distance <= radioDestructionRange && HasLineOfSight(radioPosition))
            {
                Vector3 direction = radioPosition - transform.position;
                direction.y = 0f;
                if (direction.sqrMagnitude > 0.001f)
                    transform.rotation = Quaternion.LookRotation(direction);

                weaponLoadout?.FireAt(radioPosition + Vector3.up * 0.8f);
            }
        }

        private RadioController FindNearestRadio()
        {
            RadioController nearest = null;
            float nearestDistance = radioHearRange;

            foreach (var radio in RadioController.ActiveRadios)
            {
                if (radio == null || !radio.IsOn || radio.IsDestroyed) continue;
                float distance = Vector3.Distance(transform.position, radio.transform.position);
                if (distance >= nearestDistance) continue;
                nearestDistance = distance;
                nearest = radio;
            }

            return nearest;
        }

        private bool HasLineOfSight(Vector3 target)
        {
            Vector3 origin = transform.position + Vector3.up * 1.5f;
            Vector3 targetPoint = target + Vector3.up * 0.8f;
            return !Physics.Linecast(origin, targetPoint, enemy.obstructionLayers,
                QueryTriggerInteraction.Ignore);
        }

        public void ClearRadioTarget()
        {
            targetRadio = null;
        }
    }
}

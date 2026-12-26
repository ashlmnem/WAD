using UnityEngine;
using UnityEngine.AI;

namespace WAD.Taskmaster
{
    /// <summary>
    /// Places the Taskmaster once at level start at a random NavMesh-accessible
    /// location within a radius of the player spawn point. Waits briefly so
    /// surrounding chunks/NavMesh data exist first (see ChunkNavMeshBaker).
    /// </summary>
    public class TaskmasterSpawner : MonoBehaviour
    {
        public GameObject taskmasterPrefab;
        public Transform playerSpawnPoint;
        public float minDistance = 40f;
        public float maxDistance = 800f;
        public float spawnDelay = 2f;
        [Tooltip("Wie oft ein zufaelliger Punkt probiert wird, bevor aufgegeben wird")]
        public int maxAttempts = 20;
        [Tooltip("ProceduralGridGenerator der Szene (für die Level-Ausdehnung). Leer = gesucht.")]
        public WAD.Procedural.ProceduralGridGenerator gridGenerator;

        private void Awake()
        {
            if (gridGenerator == null) gridGenerator = FindFirstObjectByType<WAD.Procedural.ProceduralGridGenerator>();
        }

        private void Start()
        {
            Invoke(nameof(TrySpawn), spawnDelay);
        }

        private void TrySpawn()
        {
            if (taskmasterPrefab == null && (gridGenerator == null || playerSpawnPoint == null)) return;
            if (playerSpawnPoint == null && gridGenerator != null) playerSpawnPoint = gridGenerator.transform;

            // The level is a procedural chunk grid around the player: the spawn radius
            // is limited to the LOADED area. Outside it, no NavMesh/chunk exists,
            // so 'SamplePosition' would never find a point and the Taskmaster would be missing.
            float maxDist = gridGenerator != null ? gridGenerator.SpawnHalfExtent : maxDistance;
            float effectiveMin = Mathf.Min(minDistance, maxDist * 0.4f);

            for (int i = 0; i < maxAttempts; i++)
            {
                Vector2 randomDir = Random.insideUnitCircle.normalized;
                float distance = Random.Range(effectiveMin, maxDist);
                Vector3 candidate = playerSpawnPoint.position + new Vector3(randomDir.x, 0f, randomDir.y) * distance;

                if (NavMesh.SamplePosition(candidate, out NavMeshHit navHit, 25f, NavMesh.AllAreas))
                {
                    Instantiate(taskmasterPrefab, navHit.position, Quaternion.identity);
                    Debug.Log($"[TaskmasterSpawner] Taskmaster gespawnt bei {navHit.position}, Distanz {distance:F0}m.");
                    return;
                }
            }

            // Fallback: place it directly at the player spawn (NavMesh almost certainly
            // exists there) inside the chunk scene so it can be reached.
            Debug.LogWarning("[TaskmasterSpawner] Kein NavMesh-Punkt im Radius gefunden - Taskmaster direkt beim Spieler-Spawn positioniert.");
            if (playerSpawnPoint != null)
            {
                Vector3 near = playerSpawnPoint.position;
                if (NavMesh.SamplePosition(near, out NavMeshHit navNear, 50f, NavMesh.AllAreas)) near = navNear.position;
                Instantiate(taskmasterPrefab, near, Quaternion.identity);
            }
        }
    }
}

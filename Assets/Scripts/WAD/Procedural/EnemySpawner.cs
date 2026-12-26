using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using WAD.Procedural;

namespace WAD.Enemies
{
    /// <summary>
    /// Subscribes to ProceduralGridGenerator.OnChunkSpawned and distributes enemies at
    /// EnemySpawnPoint markers—with deliberate limits so the world
    /// does not feel overcrowded:
    ///
    /// 1) spawnChance: not every point gets an enemy
    /// 2) maxActiveEnemies: global limit across the ENTIRE world at once
    /// 3) minDistanceFromPlayer: no spawn directly beside the player
    ///
    /// Cleanup: enemies (and corpses) belong to their chunk and are removed with
    /// it. Previously, they remained in the void after the chunk despawned
    /// (NavMesh gone → agent errors) but still counted toward the
    /// limit. Defeated enemies do not return when the chunk is entered again.
    /// </summary>
    [RequireComponent(typeof(ProceduralGridGenerator))]
    public class EnemySpawner : MonoBehaviour
    {
        [Header("References")]
        public ProceduralGridGenerator gridGenerator;
        public Transform player;
        public GameObject[] enemyPrefabs; // e.g. Death Insurgency prefab variants

        [Header("Frequency")]
        [Range(0f, 1f)]
        [Tooltip("Chance per spawn point that an enemy appears at all")]
        public float spawnChance = 0.25f;
        [Tooltip("Absolute limit on enemies that may exist simultaneously throughout the entire world")]
        public int maxActiveEnemies = 12;
        [Tooltip("Minimum distance from the player when spawning so nothing appears directly in front")]
        public float minDistanceFromPlayer = 20f;

        [Header("Seed")]
        public int enemySeed = 99999;

        [Header("Delay")]
        [Tooltip("Short delay after chunk spawning (the NavMesh is baked synchronously by the ProceduralGridGenerator). 0 = in the same frame.")]
        public float spawnDelayAfterChunk = 0.1f;

        private readonly List<EnemyController> activeEnemies = new List<EnemyController>();

        // Chunk object -> current coordinate (only while the chunk is active)
        private readonly Dictionary<GameObject, Vector2Int> chunkCoords = new Dictionary<GameObject, Vector2Int>();

        // Chunk coordinate -> spawned enemy objects (living and defeated)
        private readonly Dictionary<Vector2Int, List<GameObject>> enemiesByCoord = new Dictionary<Vector2Int, List<GameObject>>();

        // Chunk coordinate -> indices of spawn points whose enemies have already been defeated
        private readonly Dictionary<Vector2Int, HashSet<int>> killedPoints = new Dictionary<Vector2Int, HashSet<int>>();

        private void Reset()
        {
            gridGenerator = GetComponent<ProceduralGridGenerator>();
        }

        private void OnEnable()
        {
            if (gridGenerator == null) return;

            gridGenerator.OnChunkSpawned += HandleChunkSpawned;
            gridGenerator.OnChunkDespawned += HandleChunkDespawned;
        }

        private void OnDisable()
        {
            if (gridGenerator == null) return;

            gridGenerator.OnChunkSpawned -= HandleChunkSpawned;
            gridGenerator.OnChunkDespawned -= HandleChunkDespawned;
        }

        private void HandleChunkSpawned(GameObject chunk, Vector2Int coord)
        {
            chunkCoords[chunk] = coord;

            if (enemyPrefabs == null || enemyPrefabs.Length == 0) return;

            StartCoroutine(DelayedSpawnCheck(chunk, coord));
        }

        private void HandleChunkDespawned(GameObject chunk, Vector2Int coord)
        {
            chunkCoords.Remove(chunk);

            if (!enemiesByCoord.TryGetValue(coord, out var list)) return;

            foreach (var obj in list)
            {
                if (obj == null) continue;

                var enemy = obj.GetComponent<EnemyController>();
                if (enemy != null) activeEnemies.Remove(enemy);

                Destroy(obj);
            }

            enemiesByCoord.Remove(coord);
        }

        private IEnumerator DelayedSpawnCheck(GameObject chunk, Vector2Int coord)
        {
            if (spawnDelayAfterChunk > 0f) yield return new WaitForSeconds(spawnDelayAfterChunk);
            else yield return null;

            // Has the chunk since despawned or been recycled for another coordinate?
            if (chunk == null || !chunk.activeInHierarchy) yield break;
            if (!chunkCoords.TryGetValue(chunk, out Vector2Int currentCoord) || currentCoord != coord) yield break;

            // Prevent duplicate spawning (e.g. the chunk despawns and respawns within the wait period)
            if (enemiesByCoord.ContainsKey(coord)) yield break;

            var spawnPoints = chunk.GetComponentsInChildren<EnemySpawnPoint>(true);
            if (spawnPoints.Length == 0) yield break;

            System.Random rng = new System.Random(gridGenerator.GetChunkSeed(enemySeed, coord));
            killedPoints.TryGetValue(coord, out HashSet<int> killed);

            for (int i = 0; i < spawnPoints.Length; i++)
            {
                // ALWAYS draw random rolls so the remaining points stay stable,
                // even if a point is skipped due to the limit, distance, or a defeated enemy.
                bool rolledSpawn = rng.NextDouble() <= spawnChance;
                int prefabIndex = rng.Next(0, enemyPrefabs.Length);

                if (!rolledSpawn) continue;
                if (killed != null && killed.Contains(i)) continue;

                CleanupDeadReferences();
                if (activeEnemies.Count >= maxActiveEnemies) break; // global limit reached

                var point = spawnPoints[i];
                if (player != null && Vector3.Distance(point.transform.position, player.position) < minDistanceFromPlayer)
                    continue; // too close to the player

                SpawnEnemyAt(point.transform, enemyPrefabs[prefabIndex], coord, i);
            }
        }

        private void SpawnEnemyAt(Transform point, GameObject prefab, Vector2Int coord, int pointIndex)
        {
            if (prefab == null) return;

            GameObject instance = Instantiate(prefab, point.position, point.rotation);

            if (!enemiesByCoord.TryGetValue(coord, out var list))
            {
                list = new List<GameObject>();
                enemiesByCoord[coord] = list;
            }
            list.Add(instance);

            var enemy = instance.GetComponent<EnemyController>();
            if (enemy == null) return;

            activeEnemies.Add(enemy);
            enemy.OnDeath += e =>
            {
                activeEnemies.Remove(e);
                MarkKilled(coord, pointIndex);
            };
        }

        private void MarkKilled(Vector2Int coord, int pointIndex)
        {
            if (!killedPoints.TryGetValue(coord, out var set))
            {
                set = new HashSet<int>();
                killedPoints[coord] = set;
            }

            set.Add(pointIndex);
        }

        private void CleanupDeadReferences()
        {
            activeEnemies.RemoveAll(e => e == null);
        }
    }
}

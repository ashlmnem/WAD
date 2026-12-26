using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using WAD.Procedural;

namespace WAD.Vehicles
{
    /// <summary>
    /// Distributes jets randomly throughout the world (multiple instances
    /// across different areas). Attach this script once to the level scene,
    /// and it spawns the configured number of jets at random reachable
    /// points at startup.
    ///
    /// Each jet receives its own random seed, so every
    /// instance requires different spare parts.
    /// </summary>
    public class JetSpawner : MonoBehaviour
    {
        [Header("Jets")]
        [Tooltip("Base prefab(s) for the repairable jet. Multiple prefabs are chosen randomly.")]
        public GameObject[] jetPrefabs = System.Array.Empty<GameObject>();

        [Tooltip("How many jets appear in this level (random number between Min and Max)")]
        public Vector2Int spawnCountRange = new Vector2Int(1, 2);
        [Tooltip("Procedural grid to wait for before searching for ground. Empty = find one in the scene.")]
        public ProceduralGridGenerator gridGenerator;
        [Min(0f)] public float worldReadyTimeout = 8f;

        [Header("Placement")]
        [Tooltip("Center of the random search. Empty = this object.")]
        public Transform spawnAreaCenter;
        [Tooltip("Radius around the center in which jets are placed")]
        public float spawnAreaRadius = 400f;
        [Tooltip("Minimum distance from the player at startup (jets should be discoverable)")]
        public float minDistanceFromPlayer = 80f;
        [Tooltip("Minimum distance between two jets")]
        public float minDistanceBetweenJets = 60f;
        [Tooltip("Maximum slope on which a jet may stand (degrees)")]
        public float maxGroundSlope = 12f;

        [Header("Ground Search")]
        [Tooltip("Layers on which the ground is searched")]
        public LayerMask groundLayers = ~0;
        [Tooltip("Height from which the raycast searches downward")]
        public float raycastStartHeight = 200f;
        [Tooltip("Height of the jet root point above the found ground")]
        public float heightAboveGround = 0.4f;
        [Tooltip("Maximum number of attempts per jet")]
        public int placementAttempts = 60;

        [Header("Randomness")]
        [Tooltip("Fixed seed for reproducible placement. 0 = random.")]
        public int randomSeed = 0;
        [Tooltip("Should the jets be created as children of this object?")]
        public bool parentToThis = true;

        [Header("Spare Parts per Jet")]
        [Tooltip("Seed range for the jets' random repair requirements")]
        public Vector2Int repairSeedRange = new Vector2Int(1, 999999);

        [Header("Debug")]
        public bool logPlacements = true;

        private readonly List<Vector3> placedPositions = new List<Vector3>();
        private bool worldHasSpawnedChunk;

        private void Awake()
        {
            if (gridGenerator == null) gridGenerator = GetComponent<ProceduralGridGenerator>();
            if (gridGenerator == null) gridGenerator = FindFirstObjectByType<ProceduralGridGenerator>();
        }

        private void OnEnable()
        {
            if (gridGenerator != null) gridGenerator.OnChunkSpawned += HandleChunkSpawned;
        }

        private void OnDisable()
        {
            if (gridGenerator != null) gridGenerator.OnChunkSpawned -= HandleChunkSpawned;
        }

        private void Start()
        {
            if (gridGenerator == null)
            {
                SpawnJets();
                return;
            }

            StartCoroutine(SpawnWhenWorldIsReady());
        }

        private void HandleChunkSpawned(GameObject chunk, Vector2Int coord)
        {
            worldHasSpawnedChunk = true;
        }

        private IEnumerator SpawnWhenWorldIsReady()
        {
            float elapsed = 0f;
            while (!worldHasSpawnedChunk && elapsed < worldReadyTimeout)
            {
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            yield return null;
            SpawnJets();
        }

        /// <summary>Can also be triggered manually (for example, by a button or key).</summary>
        [ContextMenu("Spawn Jets Now")]
        public void SpawnJets()
        {
            if (jetPrefabs == null || jetPrefabs.Length == 0)
            {
                Debug.LogWarning($"[JetSpawner:{name}] No jet prefabs assigned - nothing will be created.");
                return;
            }

            Transform player = FindPlayerTransform();
            Vector3 center = spawnAreaCenter != null
                ? spawnAreaCenter.position
                : player != null ? player.position : transform.position;
            var rng = randomSeed != 0 ? new System.Random(randomSeed) : new System.Random();

            int minCount = Mathf.Clamp(Mathf.Min(spawnCountRange.x, spawnCountRange.y), 0, 32);
            int maxCount = Mathf.Clamp(Mathf.Max(spawnCountRange.x, spawnCountRange.y), minCount, 32);
            int count = rng.Next(minCount, maxCount + 1);
            placedPositions.Clear();

            int spawned = 0;
            for (int i = 0; i < count; i++)
            {
                if (TryFindPlacement(rng, center, player, out Vector3 position, out Quaternion rotation))
                {
                    GameObject prefab = SelectValidPrefab(rng);
                    if (prefab == null) continue;

                    GameObject jet = Instantiate(prefab, position, rotation, parentToThis ? transform : null);
                    jet.name = $"{prefab.name}_Instance{i + 1}";

                    // Set a separate repair seed so each jet requires different parts.
                    var repair = jet.GetComponentInChildren<JetRepairSystem>(true);
                    if (repair != null)
                    {
                        int minSeed = Mathf.Min(repairSeedRange.x, repairSeedRange.y);
                        int maxSeed = Mathf.Max(repairSeedRange.x, repairSeedRange.y);
                        repair.randomSeed = rng.Next(minSeed, maxSeed == int.MaxValue ? maxSeed : maxSeed + 1);
                        repair.RollRequirements();
                    }

                    placedPositions.Add(position);
                    spawned++;

                    if (logPlacements) Debug.Log($"[JetSpawner] Jet {i + 1}/{count} placed at {position}.");
                }
                else if (logPlacements)
                {
                    Debug.LogWarning($"[JetSpawner] No valid placement found for jet {i + 1}/{count}. " +
                                     "Increase the radius, check ground layers, or lower minDistanceFromPlayer.");
                }
            }

            Debug.Log($"[JetSpawner:{name}] Created {spawned} of {count} jets.");
        }

        private GameObject SelectValidPrefab(System.Random rng)
        {
            GameObject selected = null;
            int validCount = 0;

            foreach (GameObject prefab in jetPrefabs)
            {
                if (prefab == null || prefab.GetComponentInChildren<JetController>(true) == null) continue;

                validCount++;
                if (rng.Next(0, validCount) == 0) selected = prefab;
            }

            if (selected == null)
            {
                Debug.LogWarning($"[JetSpawner:{name}] No configured prefab contains a JetController.", this);
            }

            return selected;
        }

        private bool TryFindPlacement(System.Random rng, Vector3 center, Transform player, out Vector3 position, out Quaternion rotation)
        {
            for (int attempt = 0; attempt < placementAttempts; attempt++)
            {
                // Distribute across the ENTIRE loaded chunk grid instead of clustering
                // around the player spawn (point 4: jets throughout the level).
                Vector3 candidate;
                if (gridGenerator != null)
                {
                    candidate = gridGenerator.GetRandomGridCoordinate(rng);
                }
                else
                {
                    float angle = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                    float radius = Mathf.Sqrt((float)rng.NextDouble()) * spawnAreaRadius;
                    candidate = center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                }

                // Check the distance from the player.
                if (player != null && Vector3.Distance(candidate, player.position) < minDistanceFromPlayer) continue;

                // Check the distance from other jets.
                bool tooClose = false;
                foreach (var other in placedPositions)
                {
                    if (Vector3.Distance(candidate, other) < minDistanceBetweenJets) { tooClose = true; break; }
                }
                if (tooClose) continue;

                // Find the ground.
                Vector3 rayStart = candidate + Vector3.up * raycastStartHeight;
                if (!Physics.Raycast(rayStart, Vector3.down, out RaycastHit hit,
                    Mathf.Max(1f, raycastStartHeight * 2f), groundLayers, QueryTriggerInteraction.Ignore))
                {
                    continue;
                }

                // Check the slope.
                float slope = Vector3.Angle(hit.normal, Vector3.up);
                if (slope > maxGroundSlope) continue;

                position = hit.point + Vector3.up * Mathf.Max(0f, heightAboveGround);
                rotation = Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f);
                return true;
            }

            position = Vector3.zero;
            rotation = Quaternion.identity;
            return false;
        }

        private Transform FindPlayerTransform()
        {
            var movement = FindFirstObjectByType<WAD.Player.TarkovMovementController>();
            return movement != null ? movement.transform : null;
        }

        private void OnDrawGizmosSelected()
        {
            Vector3 center = spawnAreaCenter != null ? spawnAreaCenter.position : transform.position;
            Gizmos.color = new Color(0.2f, 0.6f, 1f, 0.35f);
            Gizmos.DrawWireSphere(center, spawnAreaRadius);

            Gizmos.color = Color.green;
            foreach (var pos in placedPositions) Gizmos.DrawWireCube(pos, Vector3.one * 3f);
        }
    }
}

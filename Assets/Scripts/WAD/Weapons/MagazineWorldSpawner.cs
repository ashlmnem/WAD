using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using WAD.Inventory;
using WAD.Procedural;

namespace WAD.Weapons
{
    /// <summary>
    /// Distributes magazines as world loot throughout the environment. It supplements
    /// the existing MagazineSpawner (which attaches to chunk markers) with
    /// free, random placement in the level - similar to JetSpawner.
    ///
    /// Place an empty object in the level scene, assign a catalog, and
    /// configure the count/caliber. No code is needed.
    /// </summary>
    public class MagazineWorldSpawner : MonoBehaviour
    {
        [Header("Source")]
        [Tooltip("Procedural grid to wait for before searching for ground. Empty = find one in the scene.")]
        public ProceduralGridGenerator gridGenerator;
        [Min(0f)] public float worldReadyTimeout = 8f;
        [Tooltip("Catalog of all magazine types. Empty = search automatically.")]
        public MagazineCatalogSO magazineCatalog;
        [Tooltip("Alternative: fixed list of magazine types (overrides the catalog)")]
        public List<MagazineTypeSO> specificMagazineTypes = new List<MagazineTypeSO>();

        [Header("Count")]
        [Tooltip("How many magazines appear in the level")]
        public Vector2Int spawnCountRange = new Vector2Int(4, 8);
        [Min(0)] public int maxSpawnCount = 64;

        [Header("Placement")]
        public Transform spawnAreaCenter;
        public float spawnAreaRadius = 300f;
        [Tooltip("Minimum distance from the player at the start")]
        public float minDistanceFromPlayer = 20f;
        [Tooltip("Minimum distance between two magazines")]
        public float minDistanceBetweenMagazines = 8f;
        [Tooltip("Maximum ground slope (degrees)")]
        public float maxGroundSlope = 30f;
        [Tooltip("Prevents the magazine from sinking into the ground")]
        public float heightAboveGround = 0.1f;

        [Header("Ground Search")]
        public LayerMask groundLayers = ~0;
        public float raycastStartHeight = 150f;
        public int placementAttempts = 40;

        [Header("Caliber Filter (optional)")]
        [Tooltip("Place only magazines of these calibers. Empty = all.")]
        public List<AmmoTypeSO> allowedCalibers = new List<AmmoTypeSO>();
        [Tooltip("Place only magazines of these broad classes. Empty = all.")]
        public List<MagazineClass> allowedClasses = new List<MagazineClass>();

        [Header("Contents")]
        [Tooltip("Create magazines with random fill levels (-1 = always full)")]
        public bool randomRounds = false;
        [Range(0f, 1f)] public float minFillFraction = 0.3f;

        [Header("Random")]
        [Tooltip("Fixed seed for reproducible placement. 0 = random.")]
        public int randomSeed = 0;
        public bool parentToThis = true;
        public bool logPlacements = false;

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
                SpawnMagazines();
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
            SpawnMagazines();
        }

        [ContextMenu("Spawn Magazines Now")]
        public void SpawnMagazines()
        {
            if (magazineCatalog == null) magazineCatalog = MagazineCatalogSO.Instance;
            if (specificMagazineTypes == null) specificMagazineTypes = new List<MagazineTypeSO>();
            if (magazineCatalog == null && specificMagazineTypes.Count == 0)
            {
                Debug.LogWarning($"[MagazineWorldSpawner:{name}] Neither a catalog nor fixed magazine types are assigned - nothing will be created. " +
                                 "Please set 'Magazine Catalog' in the Inspector.");
                return;
            }

            var rng = randomSeed != 0 ? new System.Random(randomSeed) : new System.Random();
            Transform player = FindPlayerTransform();
            Vector3 center = spawnAreaCenter != null
                ? spawnAreaCenter.position
                : player != null ? player.position : transform.position;

            var pool = BuildPool();
            if (pool.Count == 0)
            {
                Debug.LogWarning($"[MagazineWorldSpawner:{name}] The magazine pool is empty (are the caliber/class filters too strict?).");
                return;
            }

            int safeMaximum = Mathf.Clamp(maxSpawnCount, 0, 128);
            int upperBound = Mathf.Clamp(Mathf.Max(spawnCountRange.x, spawnCountRange.y), 0, safeMaximum);
            int lowerBound = Mathf.Clamp(Mathf.Min(spawnCountRange.x, spawnCountRange.y), 0, upperBound);
            int count = rng.Next(lowerBound, upperBound + 1);
            var placed = new List<Vector3>();
            int spawned = 0;

            for (int i = 0; i < count; i++)
            {
                if (!TryFindPlacement(rng, center, player, placed, out Vector3 position, out Quaternion rotation)) continue;

                MagazineTypeSO type = pool[rng.Next(pool.Count)];
                GameObject pickup = CreatePickup(type, position, rotation, rng);
                if (pickup == null) continue;

                if (parentToThis) pickup.transform.SetParent(transform, true);

                placed.Add(position);
                spawned++;
            }

            Debug.Log($"[MagazineWorldSpawner:{name}] Placed {spawned} of {count} magazines.");
        }

        /// <summary> Builds the selection list from the catalog or fixed list, including filters. </summary>
        private List<MagazineTypeSO> BuildPool()
        {
            var pool = new List<MagazineTypeSO>();

            IEnumerable<MagazineTypeSO> source = specificMagazineTypes.Count > 0
                ? specificMagazineTypes
                : (magazineCatalog != null && magazineCatalog.allMagazineTypes != null
                    ? magazineCatalog.allMagazineTypes
                    : new List<MagazineTypeSO>());

            foreach (var mag in source)
            {
                if (mag == null) continue;
                if (mag.groundModelPrefab == null) continue; // without a model it is not visible or collectible

                if (allowedCalibers.Count > 0 && !allowedCalibers.Contains(mag.ammoType)) continue;
                if (allowedClasses.Count > 0 && !allowedClasses.Contains(mag.magazineClass)) continue;

                pool.Add(mag);
            }

            return pool;
        }

        /// <summary>
        /// Creates a collectible magazine from the ground-model prefab.
        /// If the prefab already has a WorldMagazinePickup, only the
        /// magazine type is set; otherwise the component and collider are added.
        /// </summary>
        private GameObject CreatePickup(MagazineTypeSO type, Vector3 position, Quaternion rotation, System.Random rng)
        {
            if (type.groundModelPrefab == null) return null;

            GameObject instance = Instantiate(type.groundModelPrefab, position, rotation);

            // GetComponentInChildren(true) also finds inactive children.
            // Without it, a deactivated pickup would remain unusable.
            var pickup = instance.GetComponentInChildren<WorldMagazinePickup>(true);
            if (pickup == null)
            {
                pickup = instance.AddComponent<WorldMagazinePickup>();
            }

            pickup.magazineType = type;

            // Ensure a collider; otherwise the view raycast cannot hit anything
            if (pickup.GetComponentInChildren<Collider>(true) == null && instance.GetComponentInChildren<Collider>(true) == null)
            {
                var col = instance.AddComponent<BoxCollider>();
                col.size = Vector3.one * 0.15f;
            }

            if (randomRounds)
            {
                float fill = Mathf.Lerp(minFillFraction, 1f, (float)rng.NextDouble());
                pickup.currentRounds = Mathf.Max(1, Mathf.RoundToInt(type.baseCapacity * fill));
            }
            else
            {
                pickup.currentRounds = -1; // full
            }

            if (logPlacements) Debug.Log($"[MagazineWorldSpawner] '{type.displayName}' placed at {position}.");

            return instance;
        }

        private bool TryFindPlacement(System.Random rng, Vector3 center, Transform player, List<Vector3> placed, out Vector3 position, out Quaternion rotation)
        {
            for (int attempt = 0; attempt < placementAttempts; attempt++)
            {
                Vector3 candidate;

                // Distribute across the ENTIRE loaded chunk grid instead of clustering
                // magazines around the player spawn (item 4: magazines throughout the level).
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

                if (player != null && Vector3.Distance(candidate, player.position) < minDistanceFromPlayer) continue;

                bool tooClose = false;
                foreach (var other in placed)
                {
                    if (Vector3.Distance(candidate, other) < minDistanceBetweenMagazines) { tooClose = true; break; }
                }
                if (tooClose) continue;

                Vector3 rayStart = candidate + Vector3.up * raycastStartHeight;
                if (!Physics.Raycast(rayStart, Vector3.down, out RaycastHit hit,
                    Mathf.Max(1f, raycastStartHeight * 2f), groundLayers, QueryTriggerInteraction.Ignore)) continue;

                if (Vector3.Angle(hit.normal, Vector3.up) > maxGroundSlope) continue;

                position = hit.point + Vector3.up * heightAboveGround;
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
            Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.3f);
            Gizmos.DrawWireSphere(center, spawnAreaRadius);
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using Unity.AI.Navigation;

namespace WAD.Procedural
{
    /// <summary>
    /// Chunk-based procedural world.
    /// Creates chunks around the player, automatically assigns the layer, and
    /// bakes ONE NavMesh per chunk instance (when reused from the
    /// pool, it is only moved, not recalculated).
    ///
    /// Performance:
    /// - Only chunks within the 'immediateRadiusInChunks' radius are created immediately;
    ///   all farther chunks are spread across multiple frames
    ///   ('maxChunksPerFrame') instead of baking up to 49 chunks and NavMeshes in one frame.
    /// - Chunk instances are pooled and are not baked again when reused.
    /// </summary>
    public class ProceduralGridGenerator : MonoBehaviour
    {
        [Header("Referenzen")]
        public Transform player;

        [Header("Grid Einstellungen")]
        public float chunkSize = 50f;
        public int viewDistanceInChunks = 3;
        public float updateInterval = 0.5f;

        [Header("Performance")]
        [Tooltip("Chunks bis zu diesem Abstand (in Chunks) zum Spieler werden sofort erzeugt, der Rest verteilt ueber mehrere Frames.")]
        public int immediateRadiusInChunks = 1;
        [Tooltip("Maximale Anzahl nachgeladener Chunks pro Frame (jeder Chunk kostet ein NavMesh-Baking, solange keine gepoolte Instanz frei ist).")]
        [Min(1)] public int maxChunksPerFrame = 1;

        [Header("Seed")]
        [Tooltip("Wird verwendet, wenn 'Randomize Seed On Start' aus ist (z.B. zum Debuggen eines bestimmten Levels).")]
        public int worldSeed = 12345;
        [Tooltip("Jeder Start (= jeder Run) erzeugt eine neue Welt. Der gewuerfelte Seed steht im Log.")]
        public bool randomizeSeedOnStart = true;

        [Header("Chunk Prefabs")]
        public List<WeightedChunkPrefab> chunkPrefabs = new List<WeightedChunkPrefab>();

        /// <summary> The seed actually used by this level (basis for chunks, loot, and enemies). </summary>
        public int ActiveSeed { get; private set; }

        /// <summary>
        /// Half the side length of the loaded chunk grid around the player, in world units.
        /// Used by world spawners to distribute loot across the ENTIRE level
        /// instead of clustering it around the player spawn.
        /// </summary>
        public float SpawnHalfExtent => Mathf.Max(1f, viewDistanceInChunks) * chunkSize;

        /// <summary>
        /// Returns a random world coordinate (XZ), uniformly distributed across the loaded
        /// chunk grid around the player. Uses the current player position as the center,
        /// so loot stays distributed throughout the loaded level if the player
        /// has moved. Fallback: zero.
        /// </summary>
        public Vector3 GetRandomGridCoordinate(System.Random rng)
        {
            Vector3 center = player != null ? player.position : transform.position;
            float half = SpawnHalfExtent;
            float x = center.x + (float)((rng.NextDouble() * 2.0 - 1.0) * half);
            float z = center.z + (float)((rng.NextDouble() * 2.0 - 1.0) * half);
            return new Vector3(x, center.y, z);
        }

        private readonly Dictionary<Vector2Int, GameObject> activeChunks = new Dictionary<Vector2Int, GameObject>();
        private readonly Dictionary<int, Queue<GameObject>> pools = new Dictionary<int, Queue<GameObject>>();

        private readonly List<Vector2Int> spawnQueue = new List<Vector2Int>();
        private readonly HashSet<Vector2Int> queued = new HashSet<Vector2Int>();
        private readonly HashSet<Vector2Int> neededChunks = new HashSet<Vector2Int>();
        private readonly List<Vector2Int> removeBuffer = new List<Vector2Int>();

        private float timeSinceLastUpdate;
        private Vector2Int lastPlayerChunk;
        private bool initialized;

        /// <summary> Raised AFTER activating, positioning, and baking a chunk. </summary>
        public event System.Action<GameObject, Vector2Int> OnChunkSpawned;

        /// <summary> Raised immediately BEFORE a chunk is deactivated (clean up enemies and loot). </summary>
        public event System.Action<GameObject, Vector2Int> OnChunkDespawned;

        private void Awake()
        {
            ActiveSeed = randomizeSeedOnStart ? Random.Range(1, int.MaxValue) : worldSeed;
            Debug.Log($"[ProceduralGridGenerator] Welt-Seed: {ActiveSeed}");
        }

        private void Update()
        {
            if (player == null) return;

            timeSinceLastUpdate += Time.deltaTime;

            if (timeSinceLastUpdate >= updateInterval)
            {
                timeSinceLastUpdate = 0f;

                Vector2Int currentChunk = WorldToChunkCoord(player.position);

                if (!initialized || currentChunk != lastPlayerChunk)
                {
                    initialized = true;
                    lastPlayerChunk = currentChunk;
                    RefreshChunks(currentChunk);
                }
            }

            ProcessSpawnQueue();
        }

        private Vector2Int WorldToChunkCoord(Vector3 position)
        {
            return new Vector2Int(
                Mathf.FloorToInt(position.x / chunkSize),
                Mathf.FloorToInt(position.z / chunkSize));
        }

        private static int ChebyshevDistance(Vector2Int a, Vector2Int b)
        {
            return Mathf.Max(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y));
        }

        private void RefreshChunks(Vector2Int centerChunk)
        {
            neededChunks.Clear();

            for (int x = -viewDistanceInChunks; x <= viewDistanceInChunks; x++)
            {
                for (int z = -viewDistanceInChunks; z <= viewDistanceInChunks; z++)
                {
                    Vector2Int coord = new Vector2Int(centerChunk.x + x, centerChunk.y + z);
                    neededChunks.Add(coord);

                    if (activeChunks.ContainsKey(coord)) continue;

                    if (ChebyshevDistance(coord, centerChunk) <= immediateRadiusInChunks)
                    {
                        SpawnChunk(coord);
                    }
                    else if (queued.Add(coord))
                    {
                        spawnQueue.Add(coord);
                    }
                }
            }

            // Return chunks that are no longer needed to the pool
            removeBuffer.Clear();
            foreach (var pair in activeChunks)
            {
                if (!neededChunks.Contains(pair.Key)) removeBuffer.Add(pair.Key);
            }

            foreach (Vector2Int coord in removeBuffer) DespawnChunk(coord);

            // Remove stale entries from the queue and sort the remaining
            // entries by distance: nearby chunks first.
            spawnQueue.RemoveAll(c =>
            {
                bool stale = !neededChunks.Contains(c) || activeChunks.ContainsKey(c);
                if (stale) queued.Remove(c);
                return stale;
            });

            spawnQueue.Sort((a, b) => ChebyshevDistance(a, centerChunk).CompareTo(ChebyshevDistance(b, centerChunk)));
        }

        private void ProcessSpawnQueue()
        {
            int budget = Mathf.Max(1, maxChunksPerFrame);

            while (budget > 0 && spawnQueue.Count > 0)
            {
                Vector2Int coord = spawnQueue[0];
                spawnQueue.RemoveAt(0);
                queued.Remove(coord);

                if (activeChunks.ContainsKey(coord) || !neededChunks.Contains(coord)) continue;

                SpawnChunk(coord);
                budget--;
            }
        }

        private void SpawnChunk(Vector2Int coord)
        {
            int index = SelectPrefabIndexForCoord(coord);
            if (index < 0) return;

            Vector3 position = new Vector3(coord.x * chunkSize, 0f, coord.y * chunkSize);

            GameObject chunk = GetFromPool(index, position);
            if (chunk == null) return;

            chunk.transform.position = position;
            if (!chunk.activeSelf) chunk.SetActive(true);

            activeChunks[coord] = chunk;

            OnChunkSpawned?.Invoke(chunk, coord);
        }

        private void DespawnChunk(Vector2Int coord)
        {
            if (!activeChunks.TryGetValue(coord, out GameObject chunk)) return;

            activeChunks.Remove(coord);

            OnChunkDespawned?.Invoke(chunk, coord);

            chunk.SetActive(false);

            int index = 0;
            var tag = chunk.GetComponent<ChunkPrefabTag>();
            if (tag != null) index = tag.prefabIndex;

            if (!pools.TryGetValue(index, out Queue<GameObject> pool))
            {
                pool = new Queue<GameObject>();
                pools[index] = pool;
            }

            pool.Enqueue(chunk);
        }

        private GameObject GetFromPool(int index, Vector3 position)
        {
            if (pools.TryGetValue(index, out Queue<GameObject> pool))
            {
                while (pool.Count > 0)
                {
                    GameObject pooled = pool.Dequeue();
                    if (pooled != null) return pooled;
                }
            }

            GameObject prefab = chunkPrefabs[index].prefab;
            if (prefab == null)
            {
                Debug.LogWarning($"[ProceduralGridGenerator] Chunk-Prefab an Index {index} ist nicht zugewiesen.");
                return null;
            }

            // Create directly at the target position: otherwise, Awake/OnEnable for the chunk
            // components run at the origin and the NavMesh would be
            // registered before the chunk was moved.
            GameObject instance = Instantiate(prefab, position, prefab.transform.rotation, transform);

            var tag = instance.GetComponent<ChunkPrefabTag>();
            if (tag == null) tag = instance.AddComponent<ChunkPrefabTag>();
            tag.prefabIndex = index;

            AssignChunkLayer(instance);
            BuildChunkNavMesh(instance);

            return instance;
        }

        // =====================================================
        // LAYER SYSTEM (once per chunk instance)
        // =====================================================

        private void AssignChunkLayer(GameObject chunk)
        {
            string layerName = null;

            // Prefer the component on the prefab (robust against renaming) ...
            var layerComponent = chunk.GetComponent<ProceduralChunkLayer>();
            if (layerComponent != null)
            {
                layerName = layerComponent.layerType.ToString();
            }
            else
            {
                // ... otherwise, use the prefab name as before.
                string name = chunk.name.Replace("(Clone)", "").Trim();
                switch (name)
                {
                    case "Chunk_BuildingBlock": layerName = "BuildingBlock"; break;
                    case "Chunk_Crossroad": layerName = "Crossroad"; break;
                    case "Chunk_SmallBase": layerName = "SmallBase"; break;
                    case "Chunk_StraightRoad": layerName = "StraightRoad"; break;
                }
            }

            int layer = layerName != null ? LayerMask.NameToLayer(layerName) : -1;

            if (layer == -1)
            {
                Debug.LogWarning($"[ProceduralGridGenerator] Kein Layer fuer Chunk '{chunk.name}' gefunden.");
                return;
            }

            SetLayerRecursive(chunk, layer);
        }

        private static void SetLayerRecursive(GameObject obj, int layer)
        {
            obj.layer = layer;

            foreach (Transform child in obj.transform)
            {
                SetLayerRecursive(child.gameObject, layer);
            }
        }

        // =====================================================
        // CHUNK NAVMESH (once per chunk instance)
        // =====================================================

        private static void BuildChunkNavMesh(GameObject chunk)
        {
            NavMeshSurface surface = chunk.GetComponent<NavMeshSurface>();
            if (surface == null) surface = chunk.AddComponent<NavMeshSurface>();

            surface.collectObjects = CollectObjects.Children;

            // Collider-based instead of mesh-based geometry: avoids
            // "does not allow read access" for meshes without Read/Write Enabled
            // (e.g. imported models such as "Mag" and "Houses")
            surface.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders;

            Physics.SyncTransforms();
            surface.BuildNavMesh();
        }

        // =====================================================
        // RANDOM
        // =====================================================

        private int SelectPrefabIndexForCoord(Vector2Int coord)
        {
            if (chunkPrefabs.Count == 0) return -1;

            System.Random rng = new System.Random(GetChunkSeed(0, coord));

            float total = 0f;
            foreach (var entry in chunkPrefabs) total += Mathf.Max(0f, entry.weight);

            if (total <= 0f) return 0;

            float roll = (float)rng.NextDouble() * total;
            float current = 0f;
            int lastValid = 0;

            for (int i = 0; i < chunkPrefabs.Count; i++)
            {
                float w = Mathf.Max(0f, chunkPrefabs[i].weight);
                if (w <= 0f) continue;

                lastValid = i;
                current += w;

                if (roll < current) return i;
            }

            return lastValid;
        }

        /// <summary>
        /// Deterministic seed for a chunk. 'salt' separates the random streams
        /// (chunk selection, loot, enemies) from one another; the world seed always flows in.
        /// </summary>
        public int GetChunkSeed(int salt, Vector2Int coord)
        {
            unchecked
            {
                int hash = ActiveSeed ^ salt;
                hash = hash * 486187739 + coord.x;
                hash = hash * 486187739 + coord.y;

                // Avalanche step: nearby coordinates would otherwise produce very similar seeds
                hash ^= hash >> 15;
                hash *= 0x2c1b3c6d;
                hash ^= hash >> 12;
                return hash;
            }
        }

        public float GetPlayerDistanceFromCenter()
        {
            if (player == null) return 0f;

            return new Vector3(player.position.x, 0f, player.position.z).magnitude;
        }
    }

    [System.Serializable]
    public class WeightedChunkPrefab
    {
        public GameObject prefab;
        public float weight = 1f;
    }

    public class ChunkPrefabTag : MonoBehaviour
    {
        public int prefabIndex;
    }
}

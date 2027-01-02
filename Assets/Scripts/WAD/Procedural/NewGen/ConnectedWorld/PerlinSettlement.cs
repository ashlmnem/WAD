using System.Collections;
using Unity.Collections;
using Unity.Jobs;
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

[DefaultExecutionOrder(-500)]
[RequireComponent(typeof(NavMeshSurface), typeof(RoadMeshGenerator))]
[DisallowMultipleComponent]
public sealed class PerlinSettlement : MonoBehaviour
{
    [Header("Terrain")]
    public int seed = 12345;
    [Min(16)] public float size = 96;
    [Range(16, 512)] public int cells = 96;
    [Min(1)] public float noiseScale = 85;
    [Min(0)] public float relief = 14;
    public Material groundMaterial;
    [Min(0.1f)] public float textureMeters = 5;

    [Header("Buildings")]
    public GameObject[] houses = new GameObject[0];
    [Range(0, 500)] public int count = 4;
    [Min(0)] public float clearance = 2;
    [Min(0.1f)] public float blend = 4;
    [Min(0)] public float maxHeightDifference = 3;
    [Min(0)] public float centerRadius = 3;

    public bool Ready { get; private set; }
    public int Placed { get; private set; }
    public Vector3 Center { get; private set; }


    NavMeshData baked;
    NavMeshSurface surface;
    float step, half;
    Vector2 offset;
    readonly List<Rect> reserved = new();

    RoadMeshGenerator roads;
    int halfWidth;
    float datum;
    public Vector3 ChunkCenter(Vector2Int key) => chunks[key].root.position + Vector3.up * chunks[key].height;

    void Awake()
    {
        if (transform.rotation != Quaternion.identity ||
            transform.lossyScale != Vector3.one || cells < 1 || size <= 0 ||
            noiseScale <= 0 || textureMeters <= 0 || blend <= 0)
        {
            Debug.LogError("Use unit world scale, zero rotation and positive terrain settings.", this);
            return;
        }

        surface = GetComponent<NavMeshSurface>();
        surface.collectObjects = CollectObjects.Children;
        surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        var rng = new System.Random(seed);
        offset = new Vector2(rng.Next(100, 8000), rng.Next(100, 8000));
        roads = GetComponent<RoadMeshGenerator>();
        if (!roads) roads = gameObject.AddComponent<RoadMeshGenerator>();
        if (!roads.roadMaterial) Debug.LogWarning("Assign Road Material on RoadMeshGenerator.", this);
        cells += cells % 2;
        var origin = new TerrainJob { offset = offset, noiseScale = noiseScale, relief = relief };
        datum = origin.Noise(0, 0);
        step = size / cells;
        halfWidth = Mathf.Max(1, Mathf.RoundToInt(centerRadius / step));
        centerRadius = halfWidth * step;
        half = size * 0.5f;
        if (centerRadius + 2 * step + blend >= half)
        {
            Debug.LogError("Increase Size or reduce Center Radius / Blend.", this);
            return;
        }
        surface.overrideTileSize = true;
        surface.tileSize = 128;
        var initial = Refresh(PlayerChunk(), true);
        while (initial.MoveNext()) { }
    }

    public Transform player;
    [Range(1, 4)] public int radius = 1;
    public Vector2Int Current { get; private set; }
    public int Loaded => chunks.Count;
    public bool Updating => operation != null || work != null;
    AsyncOperation operation;

    sealed class Chunk
    {
        public Transform root;
        public Mesh mesh, road;
        public float height;
        public readonly List<GameObject> buildings = new();
        public int placed => buildings.Count;
    }

    readonly Dictionary<Vector2Int, Chunk> chunks = new();
    readonly List<Vector2Int> retired = new();

    Vector2Int PlayerChunk()
    {
        Vector3 p = player ? player.position - transform.position : Vector3.zero;
        return new Vector2Int(Mathf.FloorToInt((p.x + half) / size),
                              Mathf.FloorToInt((p.z + half) / size));
    }

    [Header("Streaming")]
    [Min(0.1f)] public float frameBudgetMs = 1.5f;
    IEnumerator work;
    Chunk pending;
    Vector2Int target;
    bool dirty;
    JobHandle job;
    // Only one chunk is assembled at a time. Mesh setters copy these buffers.
    NativeArray<Vector3> samples;
    Vector3[] vertices;
    Vector2[] uv;
    int[] triangles;
    readonly List<Vector3> normals = new();

    struct TerrainJob : IJobParallelFor
    {
        public int cells, ox, oz;
        public float step, half, size, centerRadius, blend, noiseScale, relief, datum;
        public Vector2 offset;
        [WriteOnly] public NativeArray<Vector3> output;

        public void Execute(int i)
        {
            int x = i % (cells + 1), z = i / (cells + 1);
            output[i] = new Vector3(x * step - half,
                Sample((x+ox)*step-half, (z+oz)*step-half), z * step - half);
        }

        public float Noise(float x, float z)
        {
            float u = offset.x + x / noiseScale, v = offset.y + z / noiseScale;
            return relief * (0.75f * Mathf.PerlinNoise(u, v)
                       + 0.25f * Mathf.PerlinNoise(2 * u, 2 * v) - 0.5f) - datum;
        }

        public float Sample(float x, float z)
        {
            float cx = Mathf.Round(x / size) * size, cz = Mathf.Round(z / size) * size;
            float dx = Mathf.Abs(x-cx), dz = Mathf.Abs(z-cz);
            float shoulder = (Mathf.Min(dx,dz) - centerRadius - step) / blend;
            if (shoulder >= 1) return Noise(x,z);
            float center = Noise(cx,cz);
            float along = Mathf.Max(dx,dz);
            if (along <= centerRadius) return center;
            // Each boundary anchor belongs to both neighbours. Zero slope at both ends.
            float edge = dx > dz ? Noise(cx + Mathf.Sign(x-cx)*half, cz)
                                 : Noise(cx, cz + Mathf.Sign(z-cz)*half);
            float t = Mathf.Clamp01((along-centerRadius)/(half-centerRadius));
            float road = Mathf.Lerp(center, edge, t*t*(3-2*t));
            return shoulder <= 0 ? road : Mathf.SmoothStep(road, Noise(x,z), shoulder);
        }
    }

    struct CookJob : IJob
    {
        public int id;
        public void Execute() => Physics.BakeMesh(id, false);
    }

    void Update()
    {
        if (!baked) return;
        if (operation != null)
        {
            if (!operation.isDone) return;
            operation = null;
            if (Current == PlayerChunk()) Publish();
            else dirty = true;
        }

        if (!job.IsCompleted) return;
        var next = PlayerChunk();
        if (work != null && target != next)
        {
            // Never release buffers or mesh assets while workers are using them.
            CleanupPending();
            work = null;
        }
        if (work == null)
        {
            if (!dirty && Current == next) return;
            target = next;
            work = Refresh(next, false);
        }
        double deadline = Time.realtimeSinceStartupAsDouble + frameBudgetMs * .001;
        do
        {
            bool more;
            UnityEngine.Profiling.Profiler.BeginSample("PerlinSettlement.StreamStep");
            try { more = work.MoveNext(); }
            finally { UnityEngine.Profiling.Profiler.EndSample(); }
            if (!more)
            {
                work = null;
                return;
            }
            if (!job.IsCompleted) return;
        } while (Time.realtimeSinceStartupAsDouble < deadline);
    }

    void CleanupPending()
    {
        job.Complete();
        job = default;
        if (samples.IsCreated) samples.Dispose();
        if (pending == null) return;
        if (pending.root)
        {
            pending.root.gameObject.SetActive(false);
            Destroy(pending.root.gameObject);
        }
        if (pending.road) Destroy(pending.road);
        if (pending.mesh) Destroy(pending.mesh);
        pending = null;
    }

    IEnumerator Refresh(Vector2Int next, bool first)
    {
        Ready = false;
        dirty = true;
        retired.Clear();
        foreach (var key in chunks.Keys)
            if (Mathf.Abs(key.x - next.x) > radius || Mathf.Abs(key.y - next.y) > radius)
                retired.Add(key);
        foreach (var key in retired)
        {
            var old = chunks[key];
            old.root.gameObject.SetActive(false);
            Destroy(old.root.gameObject);
            if (old.road) Destroy(old.road);
            Destroy(old.mesh);
            Placed -= old.placed;
            chunks.Remove(key);
            yield return null;
        }

        var queue = new List<Vector2Int>();
        for (int z = -radius; z <= radius; z++)
        for (int x = -radius; x <= radius; x++)
        {
            var key = next + new Vector2Int(x, z);
            if (!chunks.ContainsKey(key)) queue.Add(key);
        }
        Vector3 p = player ? player.position - transform.position : Vector3.zero;
        float Distance(Vector2Int c) => (new Vector3(c.x * size, 0, c.y * size) - p).sqrMagnitude;
        queue.Sort((a,b) => Distance(a).CompareTo(Distance(b)));
        foreach (var key in queue)
        {
            var build = Generate(key, first);
            while (build.MoveNext()) yield return null;
            chunks.Add(key, pending);
            Placed += pending.placed;
            pending = null;
            yield return null;
        }

        Current = next;
        dirty = false;
        Physics.SyncTransforms();
        if (first)
        {
            surface.BuildNavMesh();
            baked = surface.navMeshData;
            Publish();
        }
        else operation = surface.UpdateNavMesh(baked);
    }

    void Publish()
    {
        var filter = new NavMeshQueryFilter
        {
            agentTypeID = surface.agentTypeID,
            areaMask = NavMesh.AllAreas
        };
        Vector3 start = ChunkCenter(Current);
        if (!baked || !NavMesh.SamplePosition(start, out var hit, 1f, filter))
        {
            Debug.LogError("No navigation at chunk center. Check agent settings and layers.", this);
            return;
        }
        Center = hit.position;
        Ready = true;
    }

    // Global lattice coordinates make both copies of a border vertex identical.
    float Axis(int i) => i * step - half;

    IEnumerator Generate(Vector2Int key, bool first)
    {
        var chunk = pending = new Chunk { root = new GameObject($"Chunk {key.x}, {key.y}").transform };
        chunk.root.SetParent(transform, false);
        chunk.root.localPosition = new Vector3(key.x * size, 0, key.y * size);
        var rng = new System.Random(unchecked(seed ^ key.x * 73856093 ^ key.y * 19349663));
        int ox = key.x * cells, oz = key.y * cells;
        if (!samples.IsCreated)
        {
            samples = new NativeArray<Vector3>((cells+1)*(cells+1), Allocator.Persistent,
                NativeArrayOptions.UninitializedMemory);
            vertices = new Vector3[samples.Length];
            uv = new Vector2[samples.Length];
        }
        var terrain = new TerrainJob {
            cells = cells, ox = ox, oz = oz, step = step, half = half, size = size,
            centerRadius = centerRadius, blend = blend, noiseScale = noiseScale,
            relief = relief, datum = datum, offset = offset, output = samples
        };
        job = terrain.Schedule(samples.Length, 256);
        JobHandle.ScheduleBatchedJobs();
        if (!first) yield return null;
        job.Complete();
        job = default;
        samples.CopyTo(vertices);
        chunk.height = vertices[vertices.Length / 2].y;
        terrain.output = default;
        yield return null;
        reserved.Clear();
        float lane = centerRadius + step;
        reserved.Add(Box(0, 0, lane, half));
        reserved.Add(Box(0, 0, half, lane));
        var placement = PlaceHouses(vertices, rng, chunk);
        while (placement.MoveNext()) yield return null;
        var ground = CreateGround(vertices, chunk, ox, oz, terrain, first);
        while (ground.MoveNext()) yield return null;
    }

    static Rect Box(float x, float z, float rx, float rz) =>
        new Rect(x - rx, z - rz, rx * 2, rz * 2);

    IEnumerator PlaceHouses(Vector3[] vertices, System.Random rng, Chunk chunk)
    {
        var valid = new List<GameObject>();
        foreach (var prefab in houses)
            if (prefab && prefab.activeSelf) valid.Add(prefab);
        if (valid.Count == 0 && count > 0)
        {
            Debug.LogWarning("Assign active house prefabs to Houses.", this);
            yield break;
        }

        var plans = new List<(GameObject prefab, Quaternion rotation)>();
        for (int i = 0; i < count; i++)
        {
            var prefab = valid[rng.Next(valid.Count)];
            plans.Add((prefab, Quaternion.Euler(0, rng.Next(4) * 90, 0) * prefab.transform.localRotation));
        }
        foreach (var plan in plans)
        {
            yield return null;
            var obj = Instantiate(plan.prefab, chunk.root.position, plan.rotation, chunk.root);
            Bounds bounds = default;
            bool found = false;
            foreach (var col in obj.GetComponentsInChildren<Collider>())
            {
                if (!col.enabled || col.isTrigger) continue;
                if (!found) bounds = col.bounds;
                else bounds.Encapsulate(col.bounds);
                found = true;
            }
            if (found && TryPlace(obj.transform, bounds, vertices, rng))
            {
                obj.SetActive(false);
                chunk.buildings.Add(obj);
                continue;
            }
            obj.SetActive(false);
            Destroy(obj);
        }
        if (chunk.placed < count)
            Debug.LogWarning($"Placed {chunk.placed}/{count} houses. Check solid colliders, available space and slope limits.", this);
    }

    bool TryPlace(Transform house, Bounds bounds, Vector3[] vertices, System.Random rng)
    {
        float rx = bounds.extents.x + clearance + step;
        float rz = bounds.extents.z + clearance + step;
        float limitX = half - rx - blend - step, limitZ = half - rz - blend - step;
        if (limitX <= 0 || limitZ <= 0) return false;

        for (int attempt = 0; attempt < 80; attempt++)
        {
            float x = (float)(rng.NextDouble() * 2 - 1) * limitX;
            float z = (float)(rng.NextDouble() * 2 - 1) * limitZ;
            Rect area = Box(x, z, rx + blend, rz + blend);
            bool busy = false;
            foreach (var other in reserved)
                if (area.Overlaps(other)) { busy = true; break; }
            if (busy) continue;

            Rect pad = Box(x, z, rx, rz);
            float low = float.PositiveInfinity, high = float.NegativeInfinity;
            for (int j = Grid(pad.yMin); j <= Grid(pad.yMax); j++)
            for (int k = Grid(pad.xMin); k <= Grid(pad.xMax); k++)
            {
                float y = vertices[j * (cells + 1) + k].y;
                low = Mathf.Min(low, y);
                high = Mathf.Max(high, y);
            }
            if (high - low > maxHeightDifference) continue;
            float level = (low + high) * 0.5f;
            Flatten(vertices, pad, level);
            Vector3 bottom = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            house.position += house.parent.position + new Vector3(x, level, z) - bottom;
            return true;
        }
        return false;
    }

    int Grid(float p) => Mathf.Clamp(Mathf.FloorToInt((p + half) / step), 0, cells);

    void Flatten(Vector3[] vertices, Rect pad, float level)
    {
        Rect area = Box(pad.center.x, pad.center.y, pad.width / 2 + blend, pad.height / 2 + blend);
        reserved.Add(area);
        for (int z = Grid(area.yMin); z <= Grid(area.yMax); z++)
        for (int x = Grid(area.xMin); x <= Grid(area.xMax); x++)
        {
            int index = z * (cells + 1) + x;
            Vector3 p = vertices[index];
            float dx = p.x - Mathf.Clamp(p.x, pad.xMin, pad.xMax);
            float dz = p.z - Mathf.Clamp(p.z, pad.yMin, pad.yMax);
            float t = Mathf.Sqrt(dx * dx + dz * dz) / blend;
            vertices[index].y = Mathf.SmoothStep(level, p.y, t);
        }
    }

    IEnumerator CreateGround(Vector3[] vertices, Chunk chunk, int ox, int oz, TerrainJob terrain, bool first)
    {
        float TerrainHeight(int u, int v) => terrain.Sample(Axis(u), Axis(v));

        for (int i = 0; i < vertices.Length; i++)
            uv[i] = new Vector2(Axis(ox + i % (cells + 1)), Axis(oz + i / (cells + 1))) / textureMeters;
        if (triangles == null)
        {
            triangles = new int[cells * cells * 6];
            int n = 0;
            for (int z = 0; z < cells; z++)
            for (int x = 0; x < cells; x++)
            {
                int a = z * (cells + 1) + x, b = a + cells + 1;
                triangles[n++] = a;
                triangles[n++] = b;
                triangles[n++] = a + 1;
                triangles[n++] = a + 1;
                triangles[n++] = b;
                triangles[n++] = b + 1;
            }
        }
        yield return null;
        var mesh = chunk.mesh = new Mesh { name = "Perlin ground", indexFormat = vertices.Length > 65535
            ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        mesh.vertices = vertices;
        mesh.uv = uv;
        mesh.triangles = triangles;
        yield return null;
        mesh.RecalculateNormals();
        mesh.GetNormals(normals);
        for (int z = 0; z <= cells; z++)
        for (int x = 0; x <= cells; x++)
        {
            if (x != 0 && z != 0 && x != cells && z != cells) continue;
            int u = ox + x, v = oz + z;
            normals[z * (cells + 1) + x] = new Vector3(
                TerrainHeight(u-1,v) - TerrainHeight(u+1,v), 2 * step,
                TerrainHeight(u,v-1) - TerrainHeight(u,v+1)).normalized;
        }
        mesh.SetNormals(normals);
        yield return null;
        mesh.RecalculateTangents();
        job = new CookJob { id = mesh.GetInstanceID() }.Schedule();
        JobHandle.ScheduleBatchedJobs();
        if (!first) yield return null;
        job.Complete();
        job = default;

        var ground = new GameObject("Ground") { layer = gameObject.layer };
        ground.transform.SetParent(chunk.root, false);
        ground.AddComponent<MeshFilter>().sharedMesh = mesh;
        ground.AddComponent<MeshRenderer>().sharedMaterial = groundMaterial;
        ground.AddComponent<MeshCollider>().sharedMesh = mesh;
        yield return null;
        chunk.road = roads.Build(chunk.root, vertices, normals, cells, halfWidth, step);
        for (int i = 0; i < chunk.placed; i++)
        {
            yield return null;
            chunk.buildings[i].SetActive(true);
        }
        if (!groundMaterial) Debug.LogWarning("Assign Ground Material for visible terrain.", this);
    }

    void OnDestroy()
    {
        CleanupPending();
        if (baked && operation != null) UnityEngine.AI.NavMeshBuilder.Cancel(baked);
        if (surface && baked && surface.navMeshData == baked)
        {
            surface.RemoveData();
            surface.navMeshData = null;
        }
        if (baked) Destroy(baked);
        foreach (var chunk in chunks.Values)
        {
            if (chunk.road) Destroy(chunk.road);
            Destroy(chunk.mesh);
        }
    }
}
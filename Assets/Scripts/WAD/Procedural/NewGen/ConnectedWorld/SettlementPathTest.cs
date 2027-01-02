using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;

[RequireComponent(typeof(PerlinSettlement))]
public sealed class SettlementPathTest : MonoBehaviour
{
    [ContextMenu("Test chunk connections")]
    public void TestPaths()
    {
        var world = GetComponent<PerlinSettlement>();
        if (!Application.isPlaying || !world.Ready)
        {
            Debug.LogWarning("Wait for navigation in Play Mode.", this);
            return;
        }
        var filter = new NavMeshQueryFilter {
            agentTypeID = GetComponent<NavMeshSurface>().agentTypeID,
            areaMask = NavMesh.AllAreas
        };
        var path = new NavMeshPath();
        int complete = 0, total = 0, detours = 0;
        int r = world.radius;
        for (int z = -r; z <= r; z++)
        for (int x = -r; x <= r; x++)
        {
            var key = world.Current + new Vector2Int(x,z);
            var a = world.ChunkCenter(key);
            if (x < r) Check(a, world.ChunkCenter(key + Vector2Int.right));
            if (z < r) Check(a, world.ChunkCenter(key + Vector2Int.up));
        }
        Debug.Log($"Connected pairs: {complete}/{total}. Detours over 10%: {detours}.", this);

        void Check(Vector3 a, Vector3 b)
        {
            total++;
            if (!NavMesh.SamplePosition(a, out var from, 1, filter) ||
                !NavMesh.SamplePosition(b, out var to, 1, filter) ||
                !NavMesh.CalculatePath(from.position, to.position, filter, path) ||
                path.status != NavMeshPathStatus.PathComplete)
            {
                Debug.DrawLine(a + Vector3.up, b + Vector3.up, Color.red, 15);
                Debug.LogWarning($"Missing route {a} to {b}", this);
                return;
            }
            complete++;
            var points = path.corners;
            float length = 0;
            for (int i = 1; i < points.Length; i++)
                length += Vector3.Distance(points[i-1], points[i]);
            bool detour = length > world.size * 1.1f;
            if (detour) detours++;
            for (int i = 1; i < points.Length; i++)
                Debug.DrawLine(points[i-1]+Vector3.up, points[i]+Vector3.up,
                    detour ? Color.yellow : Color.green, 15);
        }
    }
}
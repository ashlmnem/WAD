using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
public sealed class RoadMeshGenerator : MonoBehaviour
{
    public Material roadMaterial;
    [Min(0.001f)] public float lift = 0.025f;
    [Min(0)] public float repeatMeters = 6;
    [Range(0, 0.05f)] public float uvInset = 0.002f;

    readonly List<Vector3> positions = new();
    readonly List<Vector3> normals = new();
    readonly List<Vector2> uv = new();
    readonly List<int> indices = new();

    // Each patch has separate UVs but copies the exact terrain vertices and diagonals.
    public Mesh Build(Transform parent, Vector3[] ground, List<Vector3> groundNormals,
                      int cells, int halfWidth, float step)
    {
        if (!roadMaterial) return null;
        positions.Clear();
        normals.Clear();
        uv.Clear();
        indices.Clear();
        int lo = cells / 2 - halfWidth, hi = cells - lo;
        int repeats = repeatMeters <= 0 ? 1 :
            Mathf.Clamp(Mathf.RoundToInt(lo * step / repeatMeters), 1, lo);

        Patch(lo, lo, hi, hi, 0);
        for (int i = 0; i < repeats; i++)
        {
            int a = Mathf.RoundToInt((float)i * lo / repeats);
            int b = Mathf.RoundToInt((float)(i+1) * lo / repeats);
            Patch(lo, a, hi, b, 1);
            Patch(lo, hi+a, hi, hi+b, 1);
            Patch(a, lo, b, hi, 2);
            Patch(hi+a, lo, hi+b, hi, 2);
        }

        var mesh = new Mesh { name = "Road atlas", indexFormat = positions.Count > 65535
            ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        mesh.SetVertices(positions);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(indices, 0);
        mesh.RecalculateTangents();
        var go = new GameObject("Road") { layer = gameObject.layer };
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = roadMaterial;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        return mesh;

        void Patch(int x0, int z0, int x1, int z1, int kind)
        {
            int stride = x1 - x0 + 1;
            float span = 0.5f - 2 * uvInset;
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                int source = z * (cells + 1) + x;
                int v = positions.Count;
                positions.Add(ground[source] + Vector3.up * lift);
                normals.Add(groundNormals[source]);
                float s = (float)(x-x0)/(x1-x0), t = (float)(z-z0)/(z1-z0);
                // Straight texture runs vertically. Rotate for east/west, without mirroring.
                if (kind == 2) (s, t) = (1-t, s);
                uv.Add(new Vector2((kind == 0 ? 0.5f : 0) + uvInset + span*s,
                                   0.5f + uvInset + span*t));
                if (x == x1 || z == z1) continue;
                indices.Add(v); indices.Add(v+stride); indices.Add(v+1);
                indices.Add(v+1); indices.Add(v+stride); indices.Add(v+stride+1);
            }
        }
    }
}
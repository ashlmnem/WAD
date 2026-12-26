using UnityEngine;
using Unity.AI.Navigation;

namespace WAD.Procedural
{
    /// <summary>
    /// Legacy placeholder. This script used to bake the chunk's NavMesh every time
    /// it was activated, in addition to the ProceduralGridGenerator,
    /// so every chunk was baked twice (and again whenever it was recycled).
    ///
    /// Baking is now handled exclusively by the ProceduralGridGenerator
    /// (once per chunk instance). The component remains only so existing
    /// chunk prefabs do not get "Missing Script" entries.
    /// It can be safely removed from prefabs; afterward, this file can also
    /// be deleted.
    /// </summary>
    [RequireComponent(typeof(NavMeshSurface))]
    [AddComponentMenu("")] // No longer offer this in the Add Component menu
    public class ChunkNavMeshBaker : MonoBehaviour
    {
    }
}

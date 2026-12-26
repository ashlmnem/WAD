using UnityEngine;

namespace WAD.Procedural
{
    /// <summary>
    /// Legacy placeholder. It never baked (no script called Bake()) and only
    /// added a NavMeshSurface in Awake, which the ProceduralGridGenerator
    /// already creates and configures itself.
    /// It remains only so chunk prefabs do not get "Missing Script"
    /// entries—it can be removed there and then deleted.
    /// </summary>
    [AddComponentMenu("")]
    public class ProceduralChunkNavMesh : MonoBehaviour
    {
    }
}

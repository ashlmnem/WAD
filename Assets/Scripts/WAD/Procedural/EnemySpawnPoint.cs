using UnityEngine;

namespace WAD.Enemies
{
    /// <summary>
    /// Place this script on empty child objects in chunk prefabs to mark
    /// possible enemy spawn positions. Analogous to LootSpawnPoint.
    /// </summary>
    public class EnemySpawnPoint : MonoBehaviour
    {
        private void OnDrawGizmos()
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, 0.5f);
        }
    }
}

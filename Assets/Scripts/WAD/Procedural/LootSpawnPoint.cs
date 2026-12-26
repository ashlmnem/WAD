using UnityEngine;

namespace WAD.Procedural
{
    /// <summary>
    /// Place this script on empty child objects in your chunk prefabs
    /// to mark possible loot spawn positions. LootSpawner searches for these.
    /// </summary>
    public class LootSpawnPoint : MonoBehaviour
    {
        [Range(0f, 1f)]
        [Tooltip("Chance that anything spawns at this point (not every point always has loot)")]
        public float spawnChance = 0.4f;

        private void OnDrawGizmos()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, 0.3f);
        }
    }
}

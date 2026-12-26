using UnityEngine;

namespace WAD.Enemies
{
    /// <summary>
    /// Place in the world (or in chunk prefabs) at locations that genuinely
    /// provide cover from open terrain (behind ruins, walls, and so on).
    /// EnemyCombatAI selects free CoverPoints for cover movement.
    /// </summary>
    public class CoverPoint : MonoBehaviour
    {
        [HideInInspector] public EnemyController occupiedBy;
        public bool IsOccupied => occupiedBy != null;

        private void OnDrawGizmos()
        {
            Gizmos.color = IsOccupied ? Color.red : Color.green;
            Gizmos.DrawWireCube(transform.position, Vector3.one * 0.6f);
        }
    }
}

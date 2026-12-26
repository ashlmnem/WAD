using System.Collections.Generic;
using UnityEngine;

namespace WAD.Core
{
    /// <summary>
    /// Data object for a level. Create in the Editor via:
    /// Assets > Create > WAD > Level
    /// </summary>
    [CreateAssetMenu(fileName = "Level_", menuName = "WAD/Level")]
    public class LevelSO : ScriptableObject
    {
        [Header("Identification")]
        public int levelIndex;
        public string levelName;          // e.g. "The Storm"
        public string subtitle;           // e.g. "Straight into the storm, brothers"
        [TextArea(3, 6)]
        public string flavorText;

        [Header("Scene")]
        public string sceneName;          // Unity scene name to load

        [Header("Environment")]
        public bool proceduralGeneration = true;
        public GameObject[] roomPrefabs;  // Building blocks for procedural generation

        [Header("Exits")]
        public List<ExitCondition> exits = new List<ExitCondition>();

        [Header("Loot Pool")]
        public EntitySO[] possibleEntities;
    }
}

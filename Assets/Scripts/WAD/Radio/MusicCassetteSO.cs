using UnityEngine;
using WAD.Inventory;

namespace WAD.Radio
{
    [CreateAssetMenu(fileName = "Cassette_", menuName = "WAD/Radio/Music Cassette")]
    public class MusicCassetteSO : ScriptableObject, IInventoryItem
    {
        public string itemId;
        public string displayName;
        [TextArea(2, 4)] public string description;
        public AudioClip song;
        [Range(0f, 1f)] public float volume = 0.8f;
        public float weightKg = 0.08f;
        public Sprite icon;
        [Header("Held Slot")]
        [Tooltip("Optional 3D cassette model shown in slot 3 while held.")]
        public GameObject heldPrefab;

        public string ItemId => itemId;
        public string DisplayName => string.IsNullOrEmpty(displayName) ? name : displayName;
        public float WeightKgPerUnit => weightKg;
        public bool Stackable => false;
        public int MaxStackSize => 1;
        public Sprite Icon => icon;
    }
}

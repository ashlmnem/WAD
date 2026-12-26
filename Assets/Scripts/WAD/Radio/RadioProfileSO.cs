using UnityEngine;

namespace WAD.Radio
{
    [CreateAssetMenu(fileName = "RadioProfile_", menuName = "WAD/Radio/Profile")]
    public class RadioProfileSO : ScriptableObject
    {
        [Header("Static Noise")]
        public AudioClip staticLoop;
        [Range(0f, 1f)] public float staticVolume = 0.35f;
        [Min(0.01f)] public float staticBasePitch = 1f;

        [Header("Random Broadcasts")]
        public AudioClip[] recordings;
        [Min(0.5f)] public Vector2 recordingDelayRange = new Vector2(8f, 35f);
        [Range(0f, 1f)] public float recordingVolume = 0.75f;

        [Header("Cassette")]
        [Range(0f, 1f)] public float cassetteVolume = 0.8f;

        [Header("Distance")]
        [Min(1f)] public float minFullVolumeDistance = 4f;
        [Min(2f)] public float maxAudibleDistance = 35f;
        [Range(0.5f, 1f)] public float farPitch = 0.82f;
        [Range(1f, 1.5f)] public float nearPitch = 1f;
    }
}

using UnityEngine;
using WAD.Audio;

namespace WAD.Levels
{
    /// <summary>
    /// Place in every level scene. Automatically starts the level track through
    /// the persistent MusicManager when loaded; the crossfade automatically
    /// fades out the previous music (for example, the main-menu track).
    /// </summary>
    public class LevelMusicStarter : MonoBehaviour
    {
        public AudioClip levelTrack;
        public bool loop = true;

        private void Start()
        {
            if (MusicManager.Instance != null)
            {
                MusicManager.Instance.PlayTrack(levelTrack, loop);
            }
            else
            {
                Debug.LogWarning("[LevelMusicStarter] Kein MusicManager gefunden - lief die Main-Menu-Szene vorher nicht?");
            }
        }
    }
}

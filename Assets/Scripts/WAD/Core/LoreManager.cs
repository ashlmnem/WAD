using System;
using System.Collections.Generic;
using UnityEngine;

namespace WAD.Core
{
    /// <summary>
    /// Manages all lore entries collected during the current run (item 8).
    /// Provides a collection and UI/event channel so a HUD or journal display
    /// can show collection progress and play the entry's audio.
    ///
    /// The entry audio is played through a dedicated AudioSource - without
    /// exchanging with a global AudioManager - if the entry's audio is marked
    /// unskippable (LoreEntrySO.audioUnskippable). If no explicit LoreDisplay
    /// is registered, the audio is played directly through a temporary AudioSource clip.
    /// </summary>
    public class LoreManager : MonoBehaviour
    {
        [Tooltip("Optional AudioSource for perceived audio. Empty = a temporary source is created on this transform.")]
        public AudioSource audioSource;

        private static LoreManager _instance;
        public static LoreManager Instance => _instance;

        private readonly HashSet<string> collected = new HashSet<string>();
        private readonly List<LoreEntrySO> collectedEntries = new List<LoreEntrySO>();

        public static event Action<string> OnLoreCollected;      // loreTitle
        public static event Action<string> OnLoreAudioPlayed;    // loreTitle

        public bool IsCollected(string loreId) => string.IsNullOrEmpty(loreId) || collected.Contains(loreId);

        public IReadOnlyList<LoreEntrySO> CollectedEntries => collectedEntries;

        /// <summary> Permanently prevent the same entry from taking effect twice. </summary>
        public bool RegisterCollection(LoreEntrySO entry)
        {
            if (entry == null) return false;
            if (!collected.Add(entry.loreId)) return false; // already present

            collectedEntries.Add(entry);
            OnLoreCollected?.Invoke(entry.title);
            PlayEntryAudio(entry);
            return true;
        }

        private void PlayEntryAudio(LoreEntrySO entry)
        {
            if (entry == null || entry.narratorClip == null) return;

            EnsureSource();
            audioSource.clip = entry.narratorClip;
            audioSource.Play();
            OnLoreAudioPlayed?.Invoke(entry.title);
        }

        private void EnsureSource()
        {
            if (audioSource != null) return;

            AudioSource src = GetComponent<AudioSource>();
            if (src == null) src = gameObject.AddComponent<AudioSource>();
            src.spatialBlend = 0f; // 2D audio; spatial position is irrelevant
            src.playOnAwake = false;
            audioSource = src;
        }

        private void OnEnable() { _instance = this; }
        private void OnDisable() { if (_instance == this) _instance = null; }
    }
}
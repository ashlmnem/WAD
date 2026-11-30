using System;
using System.Collections.Generic;
using UnityEngine;

namespace WAD.Core
{
    /// <summary>
    /// Verwaltet alle im aktuellen Run eingesammelten Lore-Eintraege (punkt 8).
    /// Bietet einen Auflistungs- und UI/Event-Kanal, damit ein HUD oder eine
    /// Journal-Anzeige das Sammeln anzeigen und das Audio des Entry abspielen kann.
    ///
    /// Das Audio des Eintrags wird - falls das Eintrag-Audio als unskippable
    /// markiert ist (LoreEntrySO.audioUnskippable) - ueber den Umweg eines
    /// eigenen AudioSource abgespielt, exchange mit einem globalen AudioManager.
    /// Falls kein expliziter LoreDisplay registriert ist, wird das Audio direkt
    /// ueber einen temporaeren AudioSource-Clip abgespielt.
    /// </summary>
    public class LoreManager : MonoBehaviour
    {
        [Tooltip("Optionaler AudioSource fuer wahrgenommenes Audio. Leer = temporaere Quelle an diesem Transform.")]
        public AudioSource audioSource;

        private static LoreManager _instance;
        public static LoreManager Instance => _instance;

        private readonly HashSet<string> collected = new HashSet<string>();
        private readonly List<LoreEntrySO> collectedEntries = new List<LoreEntrySO>();

        public static event Action<string> OnLoreCollected;      // loreTitle
        public static event Action<string> OnLoreAudioPlayed;    // loreTitle

        public bool IsCollected(string loreId) => string.IsNullOrEmpty(loreId) || collected.Contains(loreId);

        public IReadOnlyList<LoreEntrySO> CollectedEntries => collectedEntries;

        /// <summary> Dauerhaft verhindern, dass derselbe Eintrag doppelt wirkt. </summary>
        public bool RegisterCollection(LoreEntrySO entry)
        {
            if (entry == null) return false;
            if (!collected.Add(entry.loreId)) return false; // schon vorhanden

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
            src.spatialBlend = 0f; // 2D-Audio, Raumposition egal
            src.playOnAwake = false;
            audioSource = src;
        }

        private void OnEnable() { _instance = this; }
        private void OnDisable() { if (_instance == this) _instance = null; }
    }
}
using System;
using UnityEngine;

namespace WAD.Feedback
{
    /// <summary>
    /// All actions that can have a sound, animation, or effect assigned.
    /// This list provides the shared language for players,
    /// weapons, and enemies.
    /// </summary>
    public enum ActionId
    {
        // --- Weapons ---
        WeaponDraw,
        WeaponHolster,
        WeaponSwitch,
        FireHip,
        FireADS,
        FireSuppressed,
        DryFire,
        ReloadStartEmpty,
        ReloadStartPartial,
        MagazineOut,
        MagazineIn,
        ReloadEnd,
        BoltCycle,
        InspectStart,
        InspectEnd,
        ChargeHandle,

        // --- Player Movement ---
        FootstepWalk,
        FootstepSprint,
        FootstepCrouch,
        Jump,
        Land,
        LandHard,
        CrouchDown,
        CrouchUp,
        LeanStart,
        LeanEnd,
        SprintStart,
        SprintEnd,
        StaminaExhausted,

        // --- Player State ---
        PlayerHurtLight,
        PlayerHurtHeavy,
        PlayerDeath,
        HealStart,
        HealEnd,

        // --- Interaction ---
        PickupItem,
        PickupWeapon,
        PickupMagazine,
        InteractStart,
        InteractEnd,
        DoorOpen,
        LootOpen,
        LootClose,

        // --- Enemies ---
        EnemyIdle,
        EnemySpottedPlayer,
        EnemyAlerted,
        EnemyHurt,
        EnemyDeath,
        EnemyAttackMelee,
        EnemyAttackRanged,
        EnemyReload,
        EnemySuppressed,
        EnemyCoverEnter,
        EnemyCoverExit,
        EnemyFootstep,

        // --- Jet / Vehicle ---
        /// <summary>Engines start (startup sequence).</summary>
        JetEngineStart,
        /// <summary>Engines shut down (exiting).</summary>
        JetEngineShutdown,
        /// <summary>Continuous engine loop (played by a looping AudioSource).</summary>
        JetEngineLoop,
        /// <summary>Ignite afterburner.</summary>
        JetAfterburner,
        /// <summary>Take off.</summary>
        JetTakeoff,
        /// <summary>Touch down / land.</summary>
        JetLanding,
        /// <summary>Fire rocket.</summary>
        JetRocketFire,
        /// <summary>Impact / collision with the airframe.</summary>
        JetCrash,
        /// <summary>Deploy landing gear.</summary>
        JetGearDeploy,
        /// <summary>Retract landing gear.</summary>
        JetGearRetract,
        /// <summary>Repair fully completed.</summary>
        JetRepairComplete,
        /// <summary>A replacement part was delivered.</summary>
        JetRepairProgress,
        /// <summary>Repair denied (parts missing).</summary>
        JetRepairDenied
    }

    /// <summary>
    /// A single feedback entry: which action, sound, animation,
    /// and effect. Everything is optional; empty fields are ignored.
    /// </summary>
    [Serializable]
    public class ActionFeedback
    {
        public ActionId action;

        [Header("Audio")]
        [Tooltip("Zufaelliger Clip aus dieser Liste wird abgespielt")]
        public AudioClip[] sounds;

        [Range(0f, 1f)] public float volume = 1f;
        [Tooltip("Minimale/maximale Pitch-Variation, damit sich Wiederholungen natuerlicher anhoeren")]
        public Vector2 pitchRange = new Vector2(0.97f, 1.03f);

        [Header("Animation")]
        [Tooltip("Animator-Trigger, der ausgeloest wird (muss im Animator Controller existieren)")]
        public string animatorTrigger;
        [Tooltip("Animator-Bool, der gesetzt wird")]
        public string animatorBool;
        public bool animatorBoolValue = true;

        [Header("VFX")]
        [Tooltip("Prefab, das an 'effectSpawnPoint' erzeugt und nach 'effectLifetime' zerstoert wird")]
        public GameObject effectPrefab;
        public float effectLifetime = 2f;

        [Header("Timing")]
        [Tooltip("Verzoegerung in Sekunden, bevor Sound/Animation ausgeloest werden")]
        public float delay;
    }

    /// <summary>
    /// Central, data-driven feedback station. Attach it to every object that
    /// performs actions (players, weapons, enemies). Configure sounds,
    /// Animator triggers, and effects per action in the Inspector; no code is needed.
    ///
    /// Call from other scripts: feedback.Play(ActionId.ReloadStartEmpty);
    /// </summary>
    public class ActionFeedbackPlayer : MonoBehaviour
    {
        [Header("Eintraege")]
        [Tooltip("Pro Aktion ein Eintrag. Mehrere Eintraege mit derselben Aktion sind erlaubt - alle werden abgespielt.")]
        public ActionFeedback[] feedbacks = Array.Empty<ActionFeedback>();

        [Header("Referenzen")]
        [Tooltip("Leer = AudioSource auf diesem Objekt, wird sonst automatisch ergaenzt")]
        public AudioSource audioSource;
        [Tooltip("Leer = Animator auf diesem Objekt oder in den Kindern")]
        public Animator animator;
        [Tooltip("Punkt, an dem VFX erzeugt werden. Leer = dieses Transform.")]
        public Transform effectSpawnPoint;

        [Header("Verhalten")]
        [Tooltip("Sounds ueber 3D-Raum hoeren (Gegner). Aus = 2D (eigene Waffe).")]
        public bool spatialSounds = false;
        [Tooltip("Fehlende Eintraege im Konsolenlog melden (beim Einrichten hilfreich).")]
        public bool logMissingActions = false;

        [Header("Dauerschleife (z.B. Triebwerk)")]
        [Tooltip("Eigene AudioSource fuer Schleifen-Sounds. Leer = wird automatisch ergaenzt.")]
        public AudioSource loopSource;
        [Tooltip("Lautstaerke der Schleife")]
        [Range(0f, 1f)] public float loopVolume = 1f;
        [Tooltip("Wie schnell die Schleife ein-/ausgeblendet wird (Sekunden)")]
        public float loopFadeSeconds = 1.5f;

        private Coroutine loopRoutine;
        private float loopTargetVolume;

        private void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (effectSpawnPoint == null) effectSpawnPoint = transform;

            if (audioSource == null) audioSource = GetComponent<AudioSource>();
            if (audioSource == null && HasAnySound())
            {
                audioSource = gameObject.AddComponent<AudioSource>();
                audioSource.playOnAwake = false;
            }

            if (audioSource != null) audioSource.spatialBlend = spatialSounds ? 1f : 0f;
        }

        private bool HasAnySound()
        {
            foreach (var f in feedbacks)
            {
                if (f != null && f.sounds != null && f.sounds.Length > 0) return true;
            }
            return false;
        }

        /// <summary> Plays every entry for this action. </summary>
        public void Play(ActionId action)
        {
            bool found = false;

            foreach (var entry in feedbacks)
            {
                if (entry == null || entry.action != action) continue;
                found = true;
                Trigger(entry);
            }

            if (!found && logMissingActions)
            {
                Debug.Log($"[ActionFeedback:{name}] Keine Zuordnung fuer '{action}' - im Inspector ergaenzen.");
            }
        }

        /// <summary>
        /// True when at least one sound is configured for this action.
        /// Allows legacy systems to fall back to their own clips
        /// while no entries have been configured here.
        /// </summary>
        public bool HasSounds(ActionId action)
        {
            foreach (var entry in feedbacks)
            {
                if (entry != null && entry.action == action && entry.sounds != null && entry.sounds.Length > 0)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Play the action when it is configured here; otherwise, use
        /// the supplied fallback clips. This keeps legacy
        /// Inspector connections working while the new system takes precedence.
        /// </summary>
        public void PlayOrFallback(ActionId action, AudioClip[] fallbackClips, float fallbackVolume = 1f)
        {
            if (HasSounds(action))
            {
                Play(action);
                return;
            }

            PlayRandomFrom(fallbackClips, fallbackVolume);
        }

        /// <summary> Plays a random clip with pitch variation. </summary>
        public void PlayRandomFrom(AudioClip[] clips, float volume = 1f)
        {
            if (audioSource == null || clips == null || clips.Length == 0) return;

            AudioClip clip = clips[UnityEngine.Random.Range(0, clips.Length)];
            if (clip == null) return;

            audioSource.pitch = UnityEngine.Random.Range(0.95f, 1.05f);
            audioSource.PlayOneShot(clip, volume);
        }

        /// <summary> Animator trigger without audio (for animation slots). </summary>
        public void TriggerAnimation(ActionId action)
        {
            foreach (var entry in feedbacks)
            {
                if (entry == null || entry.action != action) continue;
                if (animator == null) continue;

                if (!string.IsNullOrEmpty(entry.animatorTrigger)) animator.SetTrigger(entry.animatorTrigger);
                if (!string.IsNullOrEmpty(entry.animatorBool)) animator.SetBool(entry.animatorBool, entry.animatorBoolValue);
            }
        }

        // ------------------------------------------------------------------
        //  Continuous Loop (engine, generators, ...)
        // ------------------------------------------------------------------

        /// <summary>
        /// Starts a loop for this action (for example, engine rumble).
        /// The first configured clip is played as a loop; volume
        /// fades in smoothly.
        /// </summary>
        public void StartLoop(ActionId action)
        {
            AudioClip clip = FindFirstClip(action);
            if (clip == null) return;

            EnsureLoopSource();

            if (loopSource == null) return;

            loopSource.clip = clip;
            loopSource.loop = true;
            loopSource.pitch = 1f;
            loopSource.Play();

            FadeLoopTo(loopVolume);
        }

        /// <summary> Stops the loop smoothly. </summary>
        public void StopLoop()
        {
            if (loopSource == null) return;
            FadeLoopTo(0f, stopAfterFade: true);
        }

        /// <summary> Adjusts loop volume (for example, for RPM or throttle). </summary>
        public void SetLoopIntensity(float t01)
        {
            if (loopSource == null || !loopSource.isPlaying) return;

            float target = Mathf.Clamp01(t01) * loopVolume;
            loopTargetVolume = target;

            // Make RPM audible through pitch as well.
            loopSource.pitch = Mathf.Lerp(0.85f, 1.25f, Mathf.Clamp01(t01));
        }

        private AudioClip FindFirstClip(ActionId action)
        {
            foreach (var entry in feedbacks)
            {
                if (entry == null || entry.action != action) continue;
                if (entry.sounds == null) continue;

                foreach (var clip in entry.sounds)
                {
                    if (clip != null) return clip;
                }
            }
            return null;
        }

        private void EnsureLoopSource()
        {
            if (loopSource != null) return;

            loopSource = gameObject.AddComponent<AudioSource>();
            loopSource.playOnAwake = false;
            loopSource.loop = true;
            loopSource.volume = 0f;
            loopSource.spatialBlend = spatialSounds ? 1f : 0f;
        }

        private void FadeLoopTo(float target, bool stopAfterFade = false)
        {
            if (loopSource == null) return;

            loopTargetVolume = target;

            if (loopRoutine != null) StopCoroutine(loopRoutine);
            loopRoutine = StartCoroutine(FadeLoopRoutine(target, stopAfterFade));
        }

        private System.Collections.IEnumerator FadeLoopRoutine(float target, bool stopAfterFade)
        {
            float start = loopSource.volume;
            float duration = Mathf.Max(0.01f, loopFadeSeconds);
            float t = 0f;

            while (t < duration)
            {
                t += Time.unscaledDeltaTime;
                loopSource.volume = Mathf.Lerp(start, target, t / duration);
                yield return null;
            }

            loopSource.volume = target;

            if (stopAfterFade && target <= 0.001f)
            {
                loopSource.Stop();
                loopSource.clip = null;
            }

            loopRoutine = null;
        }

        private void Trigger(ActionFeedback entry)
        {
            if (entry.delay > 0f)
            {
                StartCoroutine(TriggerDelayed(entry, entry.delay));
                return;
            }
            TriggerNow(entry);
        }

        private System.Collections.IEnumerator TriggerDelayed(ActionFeedback entry, float delay)
        {
            yield return new WaitForSeconds(delay);
            TriggerNow(entry);
        }

        private void TriggerNow(ActionFeedback entry)
        {
            // --- Audio ---
            if (audioSource != null && entry.sounds != null && entry.sounds.Length > 0)
            {
                AudioClip clip = entry.sounds[UnityEngine.Random.Range(0, entry.sounds.Length)];
                if (clip != null)
                {
                    audioSource.pitch = UnityEngine.Random.Range(entry.pitchRange.x, entry.pitchRange.y);
                    audioSource.PlayOneShot(clip, entry.volume);
                }
            }

            // --- Animation ---
            if (animator != null)
            {
                if (!string.IsNullOrEmpty(entry.animatorTrigger)) animator.SetTrigger(entry.animatorTrigger);
                if (!string.IsNullOrEmpty(entry.animatorBool)) animator.SetBool(entry.animatorBool, entry.animatorBoolValue);
            }

            // --- VFX ---
            if (entry.effectPrefab != null)
            {
                GameObject fx = Instantiate(entry.effectPrefab, effectSpawnPoint.position, effectSpawnPoint.rotation);
                if (entry.effectLifetime > 0f) Destroy(fx, entry.effectLifetime);
            }
        }

#if UNITY_EDITOR
        /// <summary>
        /// Inspector menu: fills the list with one empty entry per
        /// ActionId, allowing sounds to be assigned directly.
        /// </summary>
        [ContextMenu("Alle Aktionen als Eintraege anlegen")]
        private void PopulateAllActions()
        {
            var existing = new System.Collections.Generic.List<ActionFeedback>(feedbacks);
            foreach (ActionId id in Enum.GetValues(typeof(ActionId)))
            {
                if (existing.Exists(f => f != null && f.action == id)) continue;
                existing.Add(new ActionFeedback { action = id });
            }
            feedbacks = existing.ToArray();
        }
#endif
    }
}

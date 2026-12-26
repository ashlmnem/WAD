using UnityEngine;
using WAD.Feedback;

namespace WAD.Enemies
{
    /// <summary>
    /// Attached to the same object as EnemyController. Plays appropriate sounds
    /// for idle (random and periodic), player contact, damage, and death.
    ///
    /// Sounds are preferably routed through ActionFeedbackPlayer (configurable
    /// per action in the Inspector). While no entries exist there, the clip lists
    /// on this component remain in use.
    /// </summary>
    [RequireComponent(typeof(EnemyController))]
    [RequireComponent(typeof(AudioSource))]
    public class EnemyAudio : MonoBehaviour
    {
        [Header("Sounds (legacy - overridden by the feedback system once configured there)")]
        public AudioClip[] idleSounds;
        public AudioClip[] spottedPlayerSounds; // for example, a "telepathic scream" per design
        public AudioClip[] damagedSounds;
        public AudioClip[] deathSounds;

        [Header("Extended Actions")]
        public AudioClip[] attackSounds;
        public AudioClip[] suppressedSounds;
        public AudioClip[] alertedSounds;
        public AudioClip[] reloadSounds;

        [Header("Idle Timing")]
        public float minIdleInterval = 6f;
        public float maxIdleInterval = 14f;

        [Header("Feedback")]
        [Tooltip("Central feedback station. Empty = searched for automatically.")]
        public ActionFeedbackPlayer feedback;
        [Tooltip("Combat component (combat state). Empty = searched for automatically.")]
        public EnemyCombatAI combatAI;

        private EnemyController enemy;
        private AudioSource audioSource;
        private float idleTimer;
        private float nextIdleDelay;

        private void Awake()
        {
            enemy = GetComponent<EnemyController>();
            audioSource = GetComponent<AudioSource>();
            if (feedback == null) feedback = GetComponent<ActionFeedbackPlayer>();
            if (combatAI == null) combatAI = GetComponent<EnemyCombatAI>();
            SetNextIdleDelay();
        }

        private void OnEnable()
        {
            enemy.OnSpottedPlayer += HandleSpottedPlayer;
            enemy.OnDamaged += HandleDamaged;
            enemy.OnDeath += HandleDeath;

            // Suppression (Near-Miss) -> dedicated sound slot
            var suppression = GetComponent<EnemySuppressionController>();
            if (suppression != null) suppression.OnSuppressed += HandleSuppressed;
        }

        private void OnDisable()
        {
            enemy.OnSpottedPlayer -= HandleSpottedPlayer;
            enemy.OnDamaged -= HandleDamaged;
            enemy.OnDeath -= HandleDeath;

            var suppression = GetComponent<EnemySuppressionController>();
            if (suppression != null) suppression.OnSuppressed -= HandleSuppressed;
        }

        private void Update()
        {
            if (enemy.CurrentState != EnemyState.Patrol) return; // random sounds only during idle/patrol

            idleTimer += Time.deltaTime;
            if (idleTimer >= nextIdleDelay)
            {
                idleTimer = 0f;
                SetNextIdleDelay();
                PlayOrFallback(ActionId.EnemyIdle, idleSounds);
            }
        }

        private void SetNextIdleDelay()
        {
            // Random.Range fails if min > max (swapped in the Inspector), so ensure:
            float lo = Mathf.Min(minIdleInterval, maxIdleInterval);
            float hi = Mathf.Max(minIdleInterval, maxIdleInterval);
            if (hi <= lo) hi = lo + 1f;
            nextIdleDelay = Random.Range(lo, hi);
        }

        private void HandleSpottedPlayer(EnemyController e) => PlayOrFallback(ActionId.EnemySpottedPlayer, spottedPlayerSounds);
        private void HandleDamaged(EnemyController e, float amount) => PlayOrFallback(ActionId.EnemyHurt, damagedSounds);
        private void HandleDeath(EnemyController e) => PlayOrFallback(ActionId.EnemyDeath, deathSounds);
        private void HandleSuppressed() => PlayOrFallback(ActionId.EnemySuppressed, suppressedSounds);

        /// <summary>Called by the combat system when the enemy fires.</summary>
        public void NotifyAttack()
        {
            PlayOrFallback(ActionId.EnemyAttackRanged, attackSounds);
        }

        /// <summary>Called by the combat system when the enemy becomes alerted.</summary>
        public void NotifyAlerted()
        {
            PlayOrFallback(ActionId.EnemyAlerted, alertedSounds);
        }

        /// <summary>Called by the weapon system when the enemy reloads (audible
        /// directional warning sound). </summary>
        public void NotifyReload()
        {
            PlayOrFallback(ActionId.EnemyReload, reloadSounds);
        }

        private void PlayOrFallback(ActionId action, AudioClip[] clips)
        {
            if (feedback != null)
            {
                feedback.PlayOrFallback(action, clips);
                return;
            }

            PlayRandom(clips);
        }

        private void PlayRandom(AudioClip[] clips)
        {
            if (clips == null || clips.Length == 0 || audioSource == null) return;
            audioSource.PlayOneShot(clips[Random.Range(0, clips.Length)]);
        }
    }
}

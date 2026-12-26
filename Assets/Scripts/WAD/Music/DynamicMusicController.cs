using UnityEngine;
using WAD.Audio;
using WAD.Enemies;
using WAD.Player;

namespace WAD.Levels
{
    public enum MusicState { Idle, Combat, LowHealth }

    /// <summary>
    /// Monitors the game state and changes music through the persistent
    /// MusicManager accordingly. Priority: LowHealth > Combat > Idle.
    ///
    /// Combat is detected by periodically querying every EnemyController in the
    /// scene for IsEngagingPlayer (no performance issue with the usual number
    /// of enemies per level).
    /// </summary>
    public class DynamicMusicController : MonoBehaviour
    {
        [Header("Referenzen")]
        public PlayerHealth playerHealth;

        [Header("Tracks")]
        public AudioClip idleTrack;
        public AudioClip combatTrack;
        public AudioClip lowHealthTrack;

        [Header("Einstellungen")]
        [Range(0f, 1f)] public float lowHealthThreshold = 0.25f;
        [Tooltip("Wie lange NACH dem letzten Kampfkontakt noch Combat-Musik weiterlaeuft, bevor zurueck zu Idle gewechselt wird")]
        public float combatCooldownSeconds = 6f;
        public float checkInterval = 0.5f;

        private MusicState currentMusicState = MusicState.Idle;
        private float timeSinceLastCombat = 999f;
        private float checkTimer;
        private bool hasAppliedInitialState;

        private void Update()
        {
            checkTimer += Time.deltaTime;
            if (checkTimer < checkInterval) return;
            checkTimer = 0f;

            EvaluateState();
        }

        private void EvaluateState()
        {
            // The player is created at runtime and therefore cannot be assigned
            // in the Inspector; without this fallback, playerHealth remained null
            // and the LowHealth track was never reachable.
            if (playerHealth == null) playerHealth = FindFirstObjectByType<PlayerHealth>();

            bool isLowHealth = playerHealth != null && playerHealth.HealthPercent01 <= lowHealthThreshold && !playerHealth.IsDead;
            bool isInCombatNow = IsAnyEnemyEngaging();

            if (isInCombatNow) timeSinceLastCombat = 0f;
            else timeSinceLastCombat += checkInterval;

            bool isInCombat = timeSinceLastCombat < combatCooldownSeconds;

            MusicState targetState;
            if (isLowHealth) targetState = MusicState.LowHealth;
            else if (isInCombat) targetState = MusicState.Combat;
            else targetState = MusicState.Idle;

            if (!hasAppliedInitialState || targetState != currentMusicState)
            {
                currentMusicState = targetState;
                if (MusicManager.Instance != null)
                {
                    ApplyMusicState(targetState);
                    hasAppliedInitialState = true;
                }
            }
        }

        private bool IsAnyEnemyEngaging()
        {
            // FindObjectsOfType is not an issue with the usual number of enemies per
            // level; with very many enemies later, consider switching to a central
            // "active enemies" registry approach such as one in EnemySpawner.
            var enemies = FindObjectsByType<EnemyController>(FindObjectsSortMode.None);
            foreach (var enemy in enemies)
            {
                if (enemy.IsEngagingPlayer) return true;
            }
            return false;
        }

        private void ApplyMusicState(MusicState newState)
        {
            if (MusicManager.Instance == null) return;

            AudioClip clip = newState switch
            {
                MusicState.Combat => combatTrack,
                MusicState.LowHealth => lowHealthTrack,
                _ => idleTrack
            };

            MusicManager.Instance.PlayTrack(clip, loop: true);
        }
    }
}

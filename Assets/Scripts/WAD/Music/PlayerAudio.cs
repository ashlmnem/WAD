using UnityEngine;
using WAD.Player;
using WAD.Feedback;
using WAD.Enemies;

namespace WAD.Player
{
[RequireComponent(typeof(AudioSource))]
    /// <summary>
    /// Attached to the player object. Plays footstep sounds based on movement
    /// (Tarkov-style: volume differs between walking, sprinting, and crouching,
    /// also relevant later for enemy hearing) and pain/death sounds through
    /// PlayerHealth events.
    ///
    /// Sounds preferably use ActionFeedbackPlayer (where clips can be assigned
    /// per action in the Inspector). Until entries are assigned there, the
    /// clip lists on this component remain in effect.
    /// </summary>
    [RequireComponent(typeof(ActionFeedbackPlayer))]
    public class PlayerAudio : MonoBehaviour
    {
        [Header("References")]
        public TarkovMovementController movementController;
        public PlayerHealth playerHealth;
        public CharacterController characterController;
        [Tooltip("Central feedback controller. Empty = searched for automatically on this object.")]
        public ActionFeedbackPlayer feedback;

        [Header("Steps")]
        public AudioClip[] footstepSoundsWalk;
        public AudioClip[] footstepSoundsSprint;
        public float walkStepInterval = 0.5f;
        public float sprintStepInterval = 0.32f;
        [Header("AI Audibility")]
        [Min(0f)] public float walkNoiseRadius = 22f;
        [Min(0f)] public float sprintNoiseRadius = 60f;
        [Min(0f)] public float crouchNoiseRadius = 10f;

        [Header("Schmerz/Tod")]
        public AudioClip[] hurtSounds;
        public AudioClip deathSound;

        private AudioSource audioSource;
        private float stepTimer;

        private void Awake()
        {
            audioSource = GetComponent<AudioSource>();
            if (feedback == null) feedback = GetComponent<ActionFeedbackPlayer>();
        }

        private void OnEnable()
        {
            if (playerHealth != null)
            {
                playerHealth.OnDamaged += HandleDamaged;
                playerHealth.OnDied += HandleDied;
            }
        }

        private void OnDisable()
        {
            if (playerHealth != null)
            {
                playerHealth.OnDamaged -= HandleDamaged;
                playerHealth.OnDied -= HandleDied;
            }
        }

        private void Update()
        {
            HandleFootsteps();
        }

        private void HandleFootsteps()
        {
            if (characterController == null || !characterController.isGrounded) return;

            Vector3 horizontalVelocity = new(characterController.velocity.x, 0f, characterController.velocity.z);
            if (horizontalVelocity.magnitude < 0.5f) return; // standing still

            bool sprinting = movementController != null && movementController.IsSprinting;
            bool crouching = movementController != null && movementController.IsCrouching;
            float interval = sprinting ? sprintStepInterval : walkStepInterval;

            stepTimer += Time.deltaTime;
            if (stepTimer >= interval)
            {
                stepTimer = 0f;

                if (sprinting)
                {
                    PlayOrFallback(ActionId.FootstepSprint, footstepSoundsSprint);
                    EnemyNoiseStimulus.Emit(transform.position, sprintNoiseRadius, transform);
                }
                else if (crouching)
                {
                    // Quieter step when crouching - dedicated slot, falls back to walking
                    if (feedback != null && feedback.HasSounds(ActionId.FootstepCrouch))
                    {
                        feedback.Play(ActionId.FootstepCrouch);
                    }
                    else
                    {
                        PlayOrFallback(ActionId.FootstepWalk, footstepSoundsWalk, 0.5f);
                    }
                    EnemyNoiseStimulus.Emit(transform.position, crouchNoiseRadius, transform);
                }
                else
                {
                    PlayOrFallback(ActionId.FootstepWalk, footstepSoundsWalk);
                    EnemyNoiseStimulus.Emit(transform.position, walkNoiseRadius, transform);
                }
            }
        }

        private void HandleDamaged(float amount)
        {
            // A heavy hit at 25 damage or more gets a dedicated slot
            var action = amount >= 25f ? ActionId.PlayerHurtHeavy : ActionId.PlayerHurtLight;

            if (feedback != null && feedback.HasSounds(action))
            {
                feedback.Play(action);
                return;
            }

            PlayRandom(hurtSounds);
        }

        private void HandleDied()
        {
            if (feedback != null && feedback.HasSounds(ActionId.PlayerDeath))
            {
                feedback.Play(ActionId.PlayerDeath);
                return;
            }

            if (deathSound != null && audioSource != null) audioSource.PlayOneShot(deathSound);
        }

        private void PlayOrFallback(ActionId action, AudioClip[] clips, float volume = 1f)
        {
            if (feedback != null)
            {
                feedback.PlayOrFallback(action, clips, volume);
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

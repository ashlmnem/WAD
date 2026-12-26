using UnityEngine;
using WAD.Weapons;
using WAD.Core;
using WAD.Combat;
using WAD.Inventory;

namespace WAD.Player
{
    /// <summary>
    /// Makes the player a valid IDamageable target and is the ONLY component
    /// that triggers the player's death.
    ///
    /// IMPORTANT: The actual hit logic runs through LimbHealthSystem
    /// (BodyPartHitbox colliders). EnemyController calls
    /// LimbHealthSystem.ApplyDamageToLimb(...) - NOT PlayerHealth.
    /// Previously, the two systems were completely disconnected: the player could
    /// be declared dead (LimbHealthSystem.IsDead) without anything happening, and
    /// PlayerHealth.Die() was never reached. This class takes the lead:
    /// LimbHealthSystem is the source of truth for HP, and PlayerHealth mirrors
    /// it and triggers the death sequence.
    /// </summary>
    [RequireComponent(typeof(PlayerDeathSequence))]
    public class PlayerHealth : MonoBehaviour, IDamageable
    {
        [Header("References")]
        public InventoryManager inventory;
        public TarkovMovementController movementController;
        public PlayerDeathSequence deathSequence;
        [Tooltip("Found automatically if empty. This is the source of truth for HP.")]
        public LimbHealthSystem limbHealthSystem;

        [Header("Fallback (nur ohne LimbHealthSystem)")]
        public float maxHealth = 100f;
        private float currentHealth;

        public float CurrentHealth => currentHealth;
        public float MaxHealth => maxHealth;
        public float HealthPercent01 => Mathf.Clamp01(currentHealth / maxHealth);
        public bool IsDead { get; private set; }

        public event System.Action<float> OnDamaged;   // Schadensbetrag
        public event System.Action<float> OnHealed;    // Heilbetrag
        public event System.Action OnDied;

        private void Awake()
        {
            if (limbHealthSystem == null) limbHealthSystem = GetComponent<LimbHealthSystem>();
            if (deathSequence == null) deathSequence = GetComponent<PlayerDeathSequence>();
            currentHealth = maxHealth;
        }

        private void OnEnable()
        {
            if (limbHealthSystem == null) return;

            limbHealthSystem.OnLimbDamaged += HandleLimbDamaged;
            limbHealthSystem.OnHealed += HandleLimbHealed;
            limbHealthSystem.OnDied += Die;
        }

        private void Start() => SyncFromLimbs();

        private void OnDisable()
        {
            if (limbHealthSystem == null) return;

            limbHealthSystem.OnLimbDamaged -= HandleLimbDamaged;
            limbHealthSystem.OnHealed -= HandleLimbHealed;
            limbHealthSystem.OnDied -= Die;
        }

        /// <summary>
        /// Mirrors overall body-part state onto the flat HP value.
        /// This keeps HUD/UI and low-health music working even though
        /// hits are received by the limb system.
        /// </summary>
        private void SyncFromLimbs()
        {
            if (limbHealthSystem == null) return;
            currentHealth = limbHealthSystem.OverallHealthPercent01 * maxHealth;
        }

        private void HandleLimbDamaged(LimbType limb, float amount)
        {
            SyncFromLimbs();
            OnDamaged?.Invoke(amount);
        }

        private void HandleLimbHealed(float amount)
        {
            SyncFromLimbs();
            OnHealed?.Invoke(amount);
        }

        /// <summary>
        /// Direct damage. Currently called only by weapon raycasts against targets
        /// that implement IDamageable. When LimbHealthSystem exists,
        /// damage is routed to the thorax so there remains EXACTLY ONE HP path;
        /// without the limb system, the flat fallback is used.
        /// </summary>
        public void ApplyDamage(float amount, Vector3 hitPoint, Vector3 hitDirection)
        {
            if (IsDead) return;

            if (limbHealthSystem != null)
            {
                limbHealthSystem.ApplyDamageToLimb(LimbType.Thorax, amount);
                return;
            }

            currentHealth = Mathf.Max(0f, currentHealth - amount);
            OnDamaged?.Invoke(amount);

            if (currentHealth <= 0f) Die();
        }

        public void Heal(float amount)
        {
            if (IsDead) return;

            if (limbHealthSystem != null)
            {
                limbHealthSystem.HealAll(amount);
                return;
            }

            currentHealth = Mathf.Min(maxHealth, currentHealth + amount);
            OnHealed?.Invoke(amount);
        }

        private void Die()
        {
            if (IsDead) return; // Both LimbHealthSystem and ApplyDamage can trigger this
            IsDead = true;

            Debug.Log("[PlayerHealth] Player died.");
            OnDied?.Invoke();

            if (movementController != null) movementController.enabled = false;
            if (inventory != null) inventory.ClearOnDeath();

            RunStateManager.Instance?.OnDeath();
            deathSequence?.Play();
        }

        /// <summary> Reset HP for respawn/new run. </summary>
        public void ResetHealth()
        {
            if (limbHealthSystem != null) limbHealthSystem.ResetAll();

            currentHealth = maxHealth;
            IsDead = false;
            if (movementController != null) movementController.enabled = true;
        }
    }
}

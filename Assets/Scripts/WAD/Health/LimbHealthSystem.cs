using System.Collections.Generic;
using UnityEngine;

namespace WAD.Combat
{
    public enum LimbType { Head, Thorax, LeftArm, RightArm, LeftLeg, RightLeg }

    [System.Serializable]
    public class LimbConfig
    {
        public LimbType type;
        public float maxHealth = 50f;
    }

    /// <summary>
    /// Tarkov-/Ready-or-Not-style body-part hit system: each limb has
    /// separate HP. A head or thorax value of 0 causes instant death. Destroying
    /// arms or legs triggers effects (movement/accuracy penalties), but does not
    /// kill directly; EnemyController/PlayerHealth handle that through events.
    ///
    /// Shared by both players AND enemies so the same system applies
    /// to both. Actual hits come from BodyPartHitbox colliders.
    /// </summary>
    public class LimbHealthSystem : MonoBehaviour
    {
        [Header("Limb-Konfiguration")]
        public List<LimbConfig> limbConfigs = new List<LimbConfig>
        {
            new LimbConfig { type = LimbType.Head, maxHealth = 35f },
            new LimbConfig { type = LimbType.Thorax, maxHealth = 85f },
            new LimbConfig { type = LimbType.LeftArm, maxHealth = 60f },
            new LimbConfig { type = LimbType.RightArm, maxHealth = 60f },
            new LimbConfig { type = LimbType.LeftLeg, maxHealth = 65f },
            new LimbConfig { type = LimbType.RightLeg, maxHealth = 65f },
        };

        private readonly Dictionary<LimbType, float> currentHealth = new Dictionary<LimbType, float>();
        private readonly Dictionary<LimbType, float> maxHealth = new Dictionary<LimbType, float>();
        private readonly HashSet<LimbType> destroyedLimbs = new HashSet<LimbType>();

        public bool IsDead { get; private set; }

        public event System.Action<LimbType, float> OnLimbDamaged; // (limb, amount)
        public event System.Action<LimbType> OnLimbDestroyed;
        public event System.Action OnDied;
        public event System.Action<float> OnHealed;
        public event System.Action OnReset;

        private void Awake()
        {
            foreach (var config in limbConfigs)
            {
                maxHealth[config.type] = config.maxHealth;
                currentHealth[config.type] = config.maxHealth;
            }
        }

        public void ApplyDamageToLimb(LimbType limb, float amount)
        {
            if (IsDead) return;
            if (!currentHealth.ContainsKey(limb)) return;

            currentHealth[limb] = Mathf.Max(0f, currentHealth[limb] - amount);
            // No log per hit: under sustained fire this would flood the console and create GC pressure.
            OnLimbDamaged?.Invoke(limb, amount);

            if (currentHealth[limb] <= 0f && !destroyedLimbs.Contains(limb))
            {
                destroyedLimbs.Add(limb);
                OnLimbDestroyed?.Invoke(limb);
            }

            if ((limb == LimbType.Head || limb == LimbType.Thorax) && currentHealth[limb] <= 0f)
            {
                Die();
            }
        }

        private void Die()
        {
            IsDead = true;
            Debug.Log($"[LimbHealthSystem:{gameObject.name}] Death triggered.");
            OnDied?.Invoke();
        }

        public float GetLimbHealthPercent(LimbType limb)
        {
            if (!maxHealth.TryGetValue(limb, out float max) || max <= 0f) return 0f;
            return currentHealth[limb] / max;
        }

        public bool IsLimbDestroyed(LimbType limb) => destroyedLimbs.Contains(limb);

        public float GetLimbMaxHealth(LimbType limb) => maxHealth.TryGetValue(limb, out float max) ? max : 0f;

        /// <summary> Average overall state across all limbs (0-1), e.g. for dynamic music/HUD. </summary>
        public float OverallHealthPercent01
        {
            get
            {
                float totalCurrent = 0f, totalMax = 0f;
                foreach (var kvp in currentHealth)
                {
                    totalCurrent += kvp.Value;
                    totalMax += maxHealth[kvp.Key];
                }
                return totalMax > 0f ? totalCurrent / totalMax : 0f;
            }
        }

        /// <summary> Heals all limbs evenly (e.g. medkit) - may restore destroyed limbs. </summary>
        public void HealAll(float amount)
        {
            if (IsDead) return;

            var keys = new List<LimbType>(currentHealth.Keys);
            foreach (var limb in keys)
            {
                currentHealth[limb] = Mathf.Min(maxHealth[limb], currentHealth[limb] + amount);
                if (currentHealth[limb] > 0f) destroyedLimbs.Remove(limb);
            }
            OnHealed?.Invoke(amount);
        }

        /// <summary> For respawn/new run. </summary>
        public void ResetAll()
        {
            IsDead = false;
            destroyedLimbs.Clear();
            foreach (var config in limbConfigs)
            {
                // Refill BOTH dictionaries from the configs; previously, maxHealth
                // remained at its Awake value and was stale if limbConfigs
                // was changed later in the Inspector.
                maxHealth[config.type] = config.maxHealth;
                currentHealth[config.type] = config.maxHealth;
            }
            OnReset?.Invoke();
        }
    }
}
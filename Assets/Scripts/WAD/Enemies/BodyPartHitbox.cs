using UnityEngine;
using WAD.Weapons;

namespace WAD.Combat
{
    /// <summary>
    /// Placed on EVERY individual body-part collider (child object of a player
    /// or enemy). It replaces the previous direct IDamageable implementation
    /// on EnemyController/PlayerHealth; now every hit must strike a
    /// specific hitbox for damage to apply (real hit system).
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class BodyPartHitbox : MonoBehaviour, IDamageable
    {
        public LimbType limbType;
        [Tooltip("Head 3x, torso 1x, arms/legs 0.7x, for example - configures the headshot bonus and related modifiers")]
        public float damageMultiplier = 1f;

        [Tooltip("If empty, it is searched for automatically in the parent")]
        public LimbHealthSystem limbHealthSystem;

        private void Awake()
        {
            if (limbHealthSystem == null)
            {
                limbHealthSystem = GetComponentInParent<LimbHealthSystem>();
            }
        }

        public void ApplyDamage(float amount, Vector3 hitPoint, Vector3 hitDirection)
        {
            limbHealthSystem?.ApplyDamageToLimb(limbType, amount * damageMultiplier);
        }
    }
}

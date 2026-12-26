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
        [Tooltip("Kopf z.B. 3x, Torso 1x, Arme/Beine 0.7x - stellt Headshot-Bonus etc. ein")]
        public float damageMultiplier = 1f;

        [Tooltip("Falls leer, wird automatisch im Parent gesucht")]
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

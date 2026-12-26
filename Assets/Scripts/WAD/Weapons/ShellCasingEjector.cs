using UnityEngine;

namespace WAD.Weapons.Casings
{
    /// <summary>
    /// Attached to the same object as WeaponController. Ejects a physically
    /// simulated shell casing through the ejection port with every shot.
    /// The model comes from AmmoTypeSO.casingPrefab and automatically matches
    /// the loaded caliber (a 9mm casing looks different from .308, etc.).
    /// </summary>
    public class ShellCasingEjector : MonoBehaviour
    {
        [Header("Reference")]
        [Tooltip("Empty point at the weapon ejection port - 'right' points toward the ejection side, 'forward' toward the front")]
        public Transform ejectionPort;

        [Header("Physics")]
        public float ejectForceMin = 1.3f;
        public float ejectForceMax = 2.2f;
        [Tooltip("How strongly the casing is additionally thrown upward")]
        public float upwardForceMultiplier = 1f;
        [Tooltip("How strongly the casing is additionally thrown slightly backward (realistic for most weapons)")]
        public float backwardForceMultiplier = 0.3f;
        public float torqueStrength = 6f;

        [Header("Cleanup")]
        public float destroyAfterSeconds = 10f;

        // All player colliders (CharacterController, hitboxes, etc.): flying casings ignore them
        private Collider[] playerColliders;

        private Collider[] GetPlayerColliders()
        {
            if (playerColliders != null && playerColliders.Length > 0 && playerColliders[0] != null) return playerColliders;

            // The weapon hangs below the player: the CharacterController marks the player root
            var controller = GetComponentInParent<CharacterController>();
            if (controller == null) controller = FindFirstObjectByType<CharacterController>();

            playerColliders = controller != null
                ? controller.GetComponentsInChildren<Collider>(true)
                : System.Array.Empty<Collider>();

            return playerColliders;
        }

        /// <summary> Called by WeaponController after every shot. </summary>
        public void EjectCasing(GameObject casingPrefab)
        {
            if (casingPrefab == null || ejectionPort == null) return;

            GameObject casing = Instantiate(casingPrefab, ejectionPort.position, ejectionPort.rotation);

            var rb = casing.GetComponent<Rigidbody>();
            if (rb == null) rb = casing.AddComponent<Rigidbody>();

            // Configure player collision (flying casings must neither act as platforms nor push the player)
            var behaviour = casing.GetComponent<ShellCasingBehaviour>();
            if (behaviour == null) behaviour = casing.AddComponent<ShellCasingBehaviour>();
            behaviour.BeginFlight(GetPlayerColliders());

            Vector3 ejectDirection = ejectionPort.right
                + Vector3.up * upwardForceMultiplier
                + (-ejectionPort.forward) * backwardForceMultiplier;

            float force = Random.Range(ejectForceMin, ejectForceMax);
            rb.AddForce(ejectDirection.normalized * force, ForceMode.Impulse);

            Vector3 randomTorque = new Vector3(
                Random.Range(-1f, 1f),
                Random.Range(-1f, 1f),
                Random.Range(-1f, 1f)
            ) * torqueStrength;
            rb.AddTorque(randomTorque, ForceMode.Impulse);

            Destroy(casing, destroyAfterSeconds);
        }
    }
}
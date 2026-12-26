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
        [Header("Referenz")]
        [Tooltip("Leerer Punkt am Auswurfschacht der Waffe - 'right' zeigt zur Auswurfseite, 'forward' nach vorn")]
        public Transform ejectionPort;

        [Header("Physik")]
        public float ejectForceMin = 1.3f;
        public float ejectForceMax = 2.2f;
        [Tooltip("Wie stark die Huelse zusaetzlich nach oben geworfen wird")]
        public float upwardForceMultiplier = 1f;
        [Tooltip("Wie stark die Huelse zusaetzlich leicht nach hinten geworfen wird (realistisch bei den meisten Waffen)")]
        public float backwardForceMultiplier = 0.3f;
        public float torqueStrength = 6f;

        [Header("Aufraeumen")]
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
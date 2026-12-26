using UnityEngine;

namespace WAD.Weapons.Casings
{
    /// <summary>
    /// Attached directly to the shell-casing prefab (AmmoTypeSO.casingPrefab).
    ///
    /// - Plays a metallic "click" sound at the first ground contact.
    /// - Player collision: A casing collides normally with the world (ground, walls, other casings),
    ///   but NOT with the player while it is in the air or still rolling. Previously, players could step on
    ///   flying casings (the CharacterController would be pushed upward/blocked), and a 5-10 cm,
    ///   1 kg collider could even shove the player at the ejection port.
    ///   Once it comes to rest, it receives a tiny additional collider ("PlayerContact"), making it
    ///   only a very small object for the player while the large collider ignores the player permanently.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class ShellCasingBehaviour : MonoBehaviour
    {
        [Header("Sound")]
        public AudioClip[] landSounds;
        [Range(0f, 1f)] public float landVolume = 0.5f;
        [Tooltip("Mindest-Aufprallgeschwindigkeit, damit ueberhaupt ein Sound abgespielt wird (verhindert Sound bei sanftem Absetzen)")]
        public float minImpactVelocity = 0.5f;

        [Header("Interaktion mit dem Spieler")]
        [Tooltip("Radius (in Metern, Weltgroesse) des winzigen Kolliders, mit dem eine zur Ruhe gekommene Huelse den Spieler beruehrt")]
        public float playerContactRadius = 0.006f;
        [Tooltip("Unterhalb dieser Geschwindigkeit (m/s) gilt die Huelse nach einem Bodenkontakt als 'zur Ruhe gekommen'")]
        public float settleSpeed = 0.35f;
        [Tooltip("So lange (Sekunden) muss sie langsam sein, bevor der Spieler-Kontakt aktiviert wird")]
        public float settleTime = 0.2f;
        [Tooltip("Spaetestens nach dieser Zeit (Sekunden) wird der Spieler-Kontakt aktiviert, falls die Huelse nie richtig zur Ruhe kommt")]
        public float maxFlightTime = 3f;

        private bool hasPlayedLandSound;
        private bool hasTouchedSurface;
        private bool inFlight;
        private float flightStartTime;
        private float slowTime;
        private AudioSource audioSource;
        private Rigidbody body;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();

            audioSource = GetComponent<AudioSource>();
            if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 1f; // 3D sound
        }

        /// <summary>
        /// Called by the ejector immediately after instantiation: the casing ignores all
        /// supplied player colliders (this must happen BEFORE the first physics step because
        /// it is spawned at the ejection port inside the player).
        /// </summary>
        public void BeginFlight(Collider[] playerColliders)
        {
            var own = GetComponentsInChildren<Collider>();

            if (playerColliders != null)
            {
                foreach (var mine in own)
                {
                    if (mine == null) continue;

                    foreach (var theirs in playerColliders)
                    {
                        if (theirs != null) Physics.IgnoreCollision(mine, theirs, true);
                    }
                }
            }

            inFlight = true;
            flightStartTime = Time.time;
            slowTime = 0f;
        }

        private void FixedUpdate()
        {
            if (!inFlight) return;

            bool slowEnough = hasTouchedSurface && body.linearVelocity.magnitude < settleSpeed;
            slowTime = slowEnough ? slowTime + Time.fixedDeltaTime : 0f;

            if (slowTime >= settleTime || Time.time - flightStartTime >= maxFlightTime)
            {
                EnablePlayerContact();
            }
        }

        private void EnablePlayerContact()
        {
            inFlight = false;

            // Small additional collider on the same Rigidbody. It is NOT excluded from player colliders,
            // while the large main collider remains excluded permanently, making the casing tiny for the player.
            var contact = new GameObject("PlayerContact");
            contact.transform.SetParent(transform, false);

            var sphere = contact.AddComponent<SphereCollider>();

            Vector3 scale = transform.lossyScale;
            float maxScale = Mathf.Max(0.0001f, Mathf.Max(scale.x, Mathf.Max(scale.y, scale.z)));
            sphere.radius = playerContactRadius / maxScale;
        }

        private void OnCollisionEnter(Collision collision)
        {
            hasTouchedSurface = true;

            if (hasPlayedLandSound) return;
            if (collision.relativeVelocity.magnitude < minImpactVelocity) return;

            hasPlayedLandSound = true;

            if (landSounds != null && landSounds.Length > 0)
            {
                audioSource.PlayOneShot(landSounds[Random.Range(0, landSounds.Length)], landVolume);
            }
        }
    }
}

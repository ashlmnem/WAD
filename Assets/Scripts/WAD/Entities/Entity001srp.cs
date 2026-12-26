using UnityEngine;
using WAD.Core;
using WAD.Weapons;
using WAD.Player;

namespace WAD.Entities
{
    /// <summary>
    /// Entity-001srp: the first shot fires a flare
    /// (calls the helicopter -> Exit 1 on Level 1), after which the
    /// weapon transforms: 75% M27 pistol, 25% "Staccato-9".
    ///
    /// IMPORTANT: weaponHolder/cameraLook are NOT assigned manually in the prefab
    /// (cross-prefab references to scene objects are not allowed in Unity).
    /// PlayerWeaponHolder.PickUpWeapon() assigns them through AutoWireReferences()
    /// as soon as the weapon is actually equipped.
    /// </summary>
    [RequireComponent(typeof(WeaponController))]
    public class Entity001srp : MonoBehaviour
    {
        [Header("Daten")]
        public EntitySO entityData;
        public EntityUseExit linkedExit;

        [Header("Transformation")]
        [Range(0f, 1f)] public float chanceForM27 = 0.75f;
        public GameObject m27Prefab;
        public GameObject staccato9Prefab;

        [Header("Helikopter")]
        public GameObject helicopterPrefab;
        [Tooltip("Optional. Falls leer: Helikopter erscheint automatisch suedlich ueber dem Spieler.")]
        public Transform helicopterSpawnPoint;
        public float fallbackSpawnHeightAboveGround = 40f;
        [Tooltip("Abstand (Richtung Sueden/+Z), in dem der Heli als Fallback-Spawn erscheint.")]
        public float fallbackSpawnDistance = 90f;
        [Tooltip("Optional: Referenz auf den Nord-Exit-Punkt (Szenen-Marker). Leer = der Heli fliegt eine vorgegebene Spanne nach 'Norden' (im Heli-Controller einstellbar).")]
        public Transform northExitPoint;

        [Header("Death-Insurgency-Gruppe (Szenen-Gate)")]
        [Tooltip("Prefab eines Death-Insurgency-Gegners, der nach dem Raketen-Schuss ~200m entfernt spawnt und den Spieler angreift. Leer = keine Gruppe (Heli landet sofort).")]
        public GameObject insurgentPrefab;
        [Tooltip("Wie viele Insurgenten in der angreifenden Gruppe spawnen.")]
        public int insurgentCount = 6;
        [Tooltip("Abstand vom Spieler, in dem die Insurgenten-Gruppe erscheint.")]
        public float insurgentSpawnDistance = 200f;
        [Tooltip("Verzoegerung nach dem Raketen-Schuss, bis die Insurgenten (und damit der Kampf) erscheinen.")]
        public float insurgentSpawnDelay = 3f;
        [Tooltip("Kleine zufaellige Streuung um den Spawn-Punkt je Gegner.")]
        public float insurgentSpawnSpread = 6f;

        // Assigned automatically by PlayerWeaponHolder.PickUpWeapon(); do not populate these in the Inspector.
        private PlayerWeaponHolder weaponHolder;
        private FirstPersonCameraLook cameraLook;

        private bool hasFiredFlare = false;
        private WeaponController weaponController;

        private void Awake()
        {
            weaponController = GetComponent<WeaponController>();
        }

        private void OnEnable()
        {
            if (weaponController == null) weaponController = GetComponent<WeaponController>();

            // Without this check, OnEnable throws a NullReferenceException when
            // the component is activated without a WeaponController, and the
            // weapon remains permanently disconnected from OnFire.
            if (weaponController == null)
            {
                Debug.LogWarning($"[Entity001srp:{gameObject.name}] Kein WeaponController auf demselben Objekt - Entity-Logik ist deaktiviert.");
                return;
            }

            weaponController.OnFired -= OnFire; // gegen Doppel-Abos bei mehrfachem Enable
            weaponController.OnFired += OnFire;
        }

        private void OnDisable()
        {
            if (weaponController != null) weaponController.OnFired -= OnFire;
        }

        /// <summary>Called by PlayerWeaponHolder while unequipping; see the class comment.</summary>
        public void AutoWireReferences(PlayerWeaponHolder holder)
        {
            weaponHolder = holder;
            cameraLook = holder != null ? holder.cameraLook : null;
        }

        private void OnFire()
        {
            if (hasFiredFlare) return;

            hasFiredFlare = true;
            FireFlareAndSummonHelicopter();
            TransformIntoRandomWeapon();
        }

        private void FireFlareAndSummonHelicopter()
        {
            if (helicopterPrefab != null)
            {
                Vector3 spawnPos = helicopterSpawnPoint != null
                    ? helicopterSpawnPoint.position
                    : GetFallbackSpawnPosition();

                GameObject heli = null;
                try
                {
                    heli = Instantiate(helicopterPrefab, spawnPos, Quaternion.identity);
                }
                catch (System.Exception ex)
                {
                    // Defensive fallback (rare): an exception from Instantiate must not
                    // silently abort the flare sequence (otherwise the helicopter would land
                    // immediately and the enemy group would never spawn). Report the cause
                    // and continue wiring the controller.
                    Debug.LogError($"[Entity001srp:{gameObject.name}] Instantiate(Heli) fehlgeschlagen: {ex}");
                }
                if (heli == null)
                {
                    Debug.LogWarning($"[Entity001srp:{gameObject.name}] Kein Heli instanziiert - Sequenz abgebrochen.");
                    return;
                }

                // Descent -> boarding -> flight to the northern exit: ensure the controller
                // exists and wire the exit condition. The exit is marked only when the
                // destination is reached, not immediately.
                var extraction = heli.GetComponentInChildren<HelicopterExtractionController>();
                if (extraction == null) extraction = heli.AddComponent<HelicopterExtractionController>();
                if (extraction != null)
                {
                    extraction.exitCondition = linkedExit;
                    if (northExitPoint != null) extraction.northExitPoint = northExitPoint;
                }

                // Ensure fire support is present (it can run in parallel with descent).
                var fireSupport = heli.GetComponentInChildren<HelicopterFireSupport>();
                if (fireSupport == null) fireSupport = heli.AddComponent<HelicopterFireSupport>();

                Vector3 playerPos = GetPlayerPosition();
                Transform playerTrans = weaponHolder != null ? weaponHolder.transform : null;

                // Spawn the attacking Death Insurgency group after a short delay;
                // the helicopter may land only after the group is defeated. The spawn
                // coroutine runs on the helicopter (not on this flare gun), because this
                // object is destroyed immediately afterward by TransformIntoRandomWeapon.
                // A coroutine on the destroyed object would stop instantly, preventing
                // the group from ever appearing.
                if (insurgentCount > 0 && insurgentPrefab != null)
                {
                    // Lock the gate immediately (prevent ground landing) before the
                    // helicopter reaches its landing check.
                    if (extraction != null)
                    {
                        extraction.landingGateEnabled = true;
                        extraction.StartInsurgentGroupSpawn(insurgentPrefab, insurgentCount,
                            playerPos, playerTrans, insurgentSpawnDistance, insurgentSpawnSpread,
                            insurgentSpawnDelay, fireSupport);
                    }
                }
            }
            else
            {
                Debug.LogWarning($"[Entity001srp:{gameObject.name}] 'Helicopter Prefab' ist nicht zugewiesen.");
            }

            // IMPORTANT: MarkUsed() is no longer called here. The flight controller
            // calls it once the helicopter reaches the northern exit.
        }

        /// <summary>Without a manually assigned spawn point, the helicopter appears far to
        /// the SOUTH (player plus southSpawnOffset). The insurgent group attacks the
        /// player there, and the helicopter approaches from that direction.</summary>
        private Vector3 GetFallbackSpawnPosition()
        {
            Vector3 basePos = GetPlayerPosition();
            // 'South' follows the scene convention: the helicopter approaches from +Z (Heli-Controller).
            // The helicopter appears high above the ground (fallbackSpawnHeightAboveGround).
            return basePos + Vector3.up * fallbackSpawnHeightAboveGround + Vector3.forward * fallbackSpawnDistance;
        }

        private Vector3 GetPlayerPosition()
        {
            return weaponHolder != null ? weaponHolder.transform.position : transform.position;
        }

        /// <summary>
        /// Spawns the Death Insurgency group approximately insurgentSpawnDistance from the player,
        /// forces it to attack, and registers it with the helicopter controller
        /// as the landing gate and with fire support as the target override.
        /// </summary>
        private void TransformIntoRandomWeapon()
        {
            bool becomesM27 = Random.value < chanceForM27;
            GameObject resultPrefab = becomesM27 ? m27Prefab : staccato9Prefab;

            if (resultPrefab == null)
            {
                Debug.LogWarning($"[Entity001srp:{gameObject.name}] Result-Prefab ({(becomesM27 ? "M27 Prefab" : "Staccato9 Prefab")}) ist nicht zugewiesen - Waffe bleibt unveraendert.");
                return;
            }

            if (weaponHolder == null)
            {
                Debug.LogWarning($"[Entity001srp:{gameObject.name}] Keine Waffe ausgeruestet - AutoWireReferences() wurde nicht aufgerufen? Wurde die Waffe wirklich ueber PickUpWeapon() ausgeruestet?");
                return;
            }

            GameObject instance = Instantiate(resultPrefab);
            var newController = instance.GetComponent<WeaponController>();

            if (newController == null)
            {
                // If no replacement exists, the flare gun must NOT be destroyed,
                // otherwise the player is left without a weapon.
                Debug.LogError($"[Entity001srp:{gameObject.name}] Result-Prefab hat keinen WeaponController - Transformation abgebrochen.");
                Destroy(instance);
                return;
            }

            // First remove the old weapon from the slots (otherwise the slot would
            // retain a destroyed object and permanently occupy a position), then
            // equip the new weapon and destroy the old object.
            weaponHolder.RemoveWeapon(GetComponent<WeaponController>());
            weaponHolder.PickUpWeapon(newController);

            Destroy(gameObject);
        }
    }
}
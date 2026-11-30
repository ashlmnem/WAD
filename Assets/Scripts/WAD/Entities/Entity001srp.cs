using UnityEngine;
using WAD.Core;
using WAD.Weapons;
using WAD.Player;

namespace WAD.Entities
{
    /// <summary>
    /// Entity-001srp: Beim ersten Schuss wird eine Leuchtrakete verschossen
    /// (ruft Helikopter -> Exit 1 auf Level 1), danach verwandelt sich die
    /// Waffe selbst: 75% M27-Pistole, 25% "Staccato-9".
    ///
    /// WICHTIG: weaponHolder/cameraLook werden NICHT im Prefab manuell
    /// zugewiesen (geht nicht - Cross-Prefab-Referenz auf Szenen-Objekte ist
    /// in Unity nicht erlaubt), sondern automatisch von
    /// PlayerWeaponHolder.PickUpWeapon() ueber AutoWireReferences() gesetzt,
    /// sobald die Waffe tatsaechlich ausgeruestet wird.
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

        // Werden automatisch von PlayerWeaponHolder.PickUpWeapon() gesetzt - NICHT im Inspector befuellen.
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

            // Ohne diese Pruefung wirft OnEnable eine NullReferenceException, wenn
            // die Komponente ohne WeaponController aktiviert wird; danach bliebe die
            // Waffe zudem dauerhaft von OnFire abgekoppelt.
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

        /// <summary> Von PlayerWeaponHolder beim Ausruesten aufgerufen - siehe Klassenkommentar. </summary>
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
                    // Abrueckender (aber selten): Ein Ctor-Fehler beim Instantiate darf die
                    // Flare-Sequenz nicht lautlos killen (sonst landete der Heli sofort und
                    // die Gegnergruppe spawnete nie). Fehlermeldung mit Wurzelursache zeigen
                    // und trotzdem weiter versuchen, den Controller zu verdrahten.
                    Debug.LogError($"[Entity001srp:{gameObject.name}] Instantiate(Heli) fehlgeschlagen: {ex}");
                }
                if (heli == null)
                {
                    Debug.LogWarning($"[Entity001srp:{gameObject.name}] Kein Heli instanziiert - Sequenz abgebrochen.");
                    return;
                }

                // Abstieg -> Einsteigen -> Flug zum Nord-Exit: Controller sicherstellen
                // und mit der Exit-Bedingung verdrahten. Der Exit wird erst beim
                // Ankommen am Ziel markiert (nicht sofort).
                var extraction = heli.GetComponentInChildren<HelicopterExtractionController>();
                if (extraction == null) extraction = heli.AddComponent<HelicopterExtractionController>();
                if (extraction != null)
                {
                    extraction.exitCondition = linkedExit;
                    if (northExitPoint != null) extraction.northExitPoint = northExitPoint;
                }

                // Feuerunterstuetzung sicherstellen (parallel zum Abstieg moeglich).
                var fireSupport = heli.GetComponentInChildren<HelicopterFireSupport>();
                if (fireSupport == null) fireSupport = heli.AddComponent<HelicopterFireSupport>();

                Vector3 playerPos = GetPlayerPosition();
                Transform playerTrans = weaponHolder != null ? weaponHolder.transform : null;

                // Angreifende Death-Insurgency-Gruppe nach kurzer Verzoegerung spawnen;
                // der Heli darf erst landen, wenn diese Gruppe besiegt ist. Die Spawn-
                // Koroutine laeuft auf dem Heli (nicht auf dieser Flare-Gun), weil dieses
                // Objekt direkt danach zerstoert wird (TransformIntoRandomWeapon) und eine
                // Koroutine auf einem zerstoerten Objekt sofort stirbt - deshalb wuerde die
                // Gruppe sonst nie erscheinen.
                if (insurgentCount > 0 && insurgentPrefab != null)
                {
                    // Gate sofort sperren (Bodenlandung verhindern), bevor der Heli
                    // die Landepruefung erreichen kann; besiegt nach Spawn-Zyklus.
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

            // WICHTIG: MarkUsed() wird NICHT mehr hier gerufen - der Heli ruft es
            // vom Flug-Controller aus, sobald er am Nord-Exit angekommen ist.
        }

        /// <summary> Ohne manuell gesetzten Spawn-Punkt: Helikopter erscheint weit im
        /// SUEDEN (Spieler + southSpawnOffset) - der Spieler wird dort von der
        /// Insurgentengruppe angegriffen und der Heli fliegt aus dieser Richtung an. </summary>
        private Vector3 GetFallbackSpawnPosition()
        {
            Vector3 basePos = GetPlayerPosition();
            // 'Sueden' gem. Szenen-Konvention fliegt der Heli aus +Z (Heli-Controller).
            // Der Heli erscheint tief ueber dem Boden (fallbackSpawnHeightAboveGround).
            return basePos + Vector3.up * fallbackSpawnHeightAboveGround + Vector3.forward * fallbackSpawnDistance;
        }

        private Vector3 GetPlayerPosition()
        {
            return weaponHolder != null ? weaponHolder.transform.position : transform.position;
        }

        /// <summary>
        /// Spawnt die Death-Insurgency-Gruppe ~insurgentSpawnDistance vom Spieler,
        /// zwingt sie zum Angriff und registriert sie im Heli-Controller als
        /// Lande-Gate sowie in der Feuerunterstuetzung als Zielvorgabe.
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
                // Ohne Ersatz darf die Flare-Gun NICHT zerstoert werden - sonst
                // bleibt der Spieler ohne Waffe zurueck.
                Debug.LogError($"[Entity001srp:{gameObject.name}] Result-Prefab hat keinen WeaponController - Transformation abgebrochen.");
                Destroy(instance);
                return;
            }

            // Erst die alte Waffe aus den Slots nehmen (sonst zeigt der Slot auf
            // ein zerstoertes Objekt und belegt dauerhaft einen Platz), dann die
            // neue aufnehmen, dann das alte Objekt zerstoeren.
            weaponHolder.RemoveWeapon(GetComponent<WeaponController>());
            weaponHolder.PickUpWeapon(newController);

            Destroy(gameObject);
        }
    }
}
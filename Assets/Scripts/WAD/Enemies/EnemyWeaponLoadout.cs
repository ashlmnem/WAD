using System.Collections.Generic;
using UnityEngine;
using WAD.Weapons;
using WAD.Weapons.Attachments;

namespace WAD.Enemies
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(EnemyController))]
    public class EnemyWeaponLoadout : MonoBehaviour
    {
        [Header("Weapon Pool")]
        public WeaponSO[] weaponOptions;
        public Transform weaponMount;
        public Vector3 weaponLocalPosition = new Vector3(0.25f, 0.45f, 0.05f);
        public Vector3 weaponLocalEulerAngles = new Vector3(-90f, 180f, 0f);
        [Tooltip("Weapon model axis that points along the barrel. The current weapon meshes use local +Y.")]
        public Vector3 weaponForwardAxis = Vector3.up;

        [Header("Random Attachments")]
        public AttachmentSO[] attachmentOptions;
        [Min(0)] public int minAttachments = 1;
        [Min(0)] public int maxAttachments = 2;

        [Header("AI Accuracy")]
        [Tooltip("Basis-Streu-Multiplikator (niedriger = genauer).")]
        [Min(0f)] public float spreadMultiplier = 1f;
        [Tooltip("Effektive Streuung in Grad auf einen Treffer. Klein = sehr gezielter Treffer.")]
        [Min(0.01f)] public float hitSpreadDegrees = 0.6f;
        [Tooltip("Streuung in Grad bei einem Fehlschuss (ungenaues Feuer). Liegt ueber der Treffer-Streuung.")]
        [Min(0.01f)] public float missSpreadDegrees = 4f;
        [Tooltip("Trefferwahrscheinlichkeit je Schuss im Kernbereich (0..1). Nach oben gedeckelt, damit der Kampf gewinnbar bleibt.")]
        [Range(0f, 1f)] public float baseHitChance = 0.55f;
        [Tooltip("Entfernung (m), ab der die Trefferwahrscheinlichkeit abfaellt.")]
        public float effectiveRange = 80f;
        [Tooltip("Wie schnell die Trefferwahrscheinlichkeit jenseits der Reichweite abfällt (0..1 je 10 m).")]
        [Range(0f, 1f)] public float hitChanceFalloff = 0.04f;
        [Tooltip("Lange Reichweite (m), aus der ein bewaffneter Gegner noch schiesst. 0 = nutzt die Skill-Reichweite des Gegners.")]
        public float longRangeDistance = 0f;

        [Header("Feuerdisziplin")]
        [Tooltip("Reaktionsverzoegerung nach dem ersten Sichtkontakt (min/max Sekunden).")]
        public Vector2 reactionDelaySeconds = new Vector2(0.35f, 0.8f);
        [Tooltip("Dauer eines kontrollierten Feuerstosses (min/max Sekunden).")]
        public Vector2 burstDurationSeconds = new Vector2(0.3f, 0.55f);
        [Tooltip("Pause zwischen Feuerstoessen (min/max Sekunden).")]
        public Vector2 burstPauseSeconds = new Vector2(0.7f, 1.3f);

        private WeaponController weapon;
        private EnemyController enemy;
        private float fireReadyTime;
        private float nextBurstTime;
        private float burstEndTime;

        public bool HasWeapon => weapon != null && weapon.weaponData != null;
        public WeaponSO SelectedWeapon => weapon != null ? weapon.weaponData : null;
        public WeaponController EquippedWeapon => weapon;

        private struct AttachmentChoice
        {
            public string railId;
            public AttachmentSO attachment;
        }

        private void Awake()
        {
            enemy = GetComponent<EnemyController>();
            EquipRandomWeapon();
        }

        private void OnEnable()
        {
            if (enemy == null) enemy = GetComponent<EnemyController>();
            if (enemy != null) enemy.OnSpottedPlayer += HandleSpottedPlayer;
        }

        private void OnDisable()
        {
            if (enemy != null) enemy.OnSpottedPlayer -= HandleSpottedPlayer;
        }

        private void HandleSpottedPlayer(EnemyController spottedEnemy)
        {
            float minimum = Mathf.Max(0f, Mathf.Min(reactionDelaySeconds.x, reactionDelaySeconds.y));
            float maximum = Mathf.Max(minimum, Mathf.Max(reactionDelaySeconds.x, reactionDelaySeconds.y));
            fireReadyTime = Time.time + Random.Range(minimum, maximum);
        }

        private void LateUpdate()
        {
            if (HasWeapon && enemy != null && enemy.IsEngagingPlayer && enemy.PlayerTransform != null)
            {
                AimAt(enemy.GetPlayerAimPoint());
            }
        }

        public bool FireAt(Vector3 targetPoint, float additionalSpreadMultiplier = 1f)
        {
            if (!HasWeapon) return false;
            if (Time.time < fireReadyTime || Time.time < nextBurstTime) return false;

            if (Time.time >= burstEndTime)
            {
                float minBurst = Mathf.Max(0.1f, Mathf.Min(burstDurationSeconds.x, burstDurationSeconds.y));
                float maxBurst = Mathf.Max(minBurst, Mathf.Max(burstDurationSeconds.x, burstDurationSeconds.y));
                float minPause = Mathf.Max(0f, Mathf.Min(burstPauseSeconds.x, burstPauseSeconds.y));
                float maxPause = Mathf.Max(minPause, Mathf.Max(burstPauseSeconds.x, burstPauseSeconds.y));
                burstEndTime = Time.time + Random.Range(minBurst, maxBurst);
                nextBurstTime = burstEndTime + Random.Range(minPause, maxPause);
            }

            // Aim assist: target the chest aim point plus lead for a moving
            // target (so hits at longer distances are realistic).
            Vector3 aimPoint = PredictAimPoint(targetPoint);

            AimAt(aimPoint);

            if (weapon.loadedMagazine == null || weapon.loadedMagazine.IsEmpty)
            {
                // Report the reload sound; 3D audio reveals the direction
                // from which the enemy is reloading (a useful warning before another volley).
                var audio = GetComponent<EnemyAudio>();
                if (audio != null) audio.NotifyReload();
                weapon.TryReload();
                return false;
            }

            // Hit/miss roll: chance-based ballistics. If the hit chance is in the
            // core range, fire with small spread (aimed); otherwise use larger,
            // inaccurate spread. This keeps the enemy accurate at distance while
            // remaining beatable (hit chance is capped).
            float distance = Vector3.Distance(weapon.muzzlePoint != null ? weapon.muzzlePoint.position : transform.position, aimPoint);
            float hitChance = ComputeHitChance(distance);

            // On a miss, miss by roughly the target diameter:
            // spread (in DEGREES, passed directly) scales with distance,
            // so a "miss" genuinely goes wide instead of landing within the target.
            bool scored = Random.value <= hitChance;
            float desiredDegrees = scored ? hitSpreadDegrees
                : ComputeMissSpreadDegrees(distance) * Mathf.Max(0.5f, additionalSpreadMultiplier * 0.5f + 0.5f);

            bool fired = weapon.TryFireAt(aimPoint, 1f, desiredDegrees);
            if (fired)
            {
                // Play the shot sound; the 3D AudioSource conveys the direction
                // from which the enemy fires.
                var audio = GetComponent<EnemyAudio>();
                if (audio != null) audio.NotifyAttack();
            }
            return fired;
        }

        /// <summary>Miss spread in degrees so the shot passes beside the target:
        /// approximately target width (~0.8 m) over distance converted to an angle.</summary>
        private float ComputeMissSpreadDegrees(float distance)
        {
            float targetHalfWidth = 0.4f; // ~80 cm Zielbreite (Brustkorb)
            float radians = Mathf.Atan2(targetHalfWidth, Mathf.Max(1f, distance));
            float deg = radians * Mathf.Rad2Deg;

            // Minimum spread so misses at close range visibly go beside the target
            // so it is clearly visible, but never enough for all shots to be random.
            float spread = Mathf.Max(missSpreadDegrees, deg * 1.5f);
            // Cap: never exceed ~10 degrees, otherwise long-range shots look absurd.
            return Mathf.Clamp(spread * Mathf.Max(0.5f, spreadMultiplier), missSpreadDegrees, 10f);
        }

        /// <summary>Predicts the movement of a moving target (lead).</summary>
        /// Uses a basic rule with muzzle velocity so the shot leads a distant
        /// target instead of constantly trailing behind it.</summary>
        private Vector3 PredictAimPoint(Vector3 targetPoint)
        {
            Vector3 targetVelocity = enemy != null ? enemy.EstimatedPlayerVelocity : Vector3.zero;
            if (targetVelocity.sqrMagnitude < 0.01f) return targetPoint;

            Vector3 muzzlePos = weapon.muzzlePoint != null ? weapon.muzzlePoint.position : weapon.transform.position;
            Vector3 toTarget = targetPoint - muzzlePos;
            float distance = toTarget.magnitude;

            // Quick rule: lead only when the distance is large
            // and the target is moving noticeably (~25 m or more makes it worthwhile).
            if (distance < 25f) return targetPoint;

            float bulletSpeed = weapon.loadedMagazine != null && weapon.loadedMagazine.ammoType != null
                ? weapon.loadedMagazine.ammoType.muzzleVelocity
                : 400f;
            if (bulletSpeed < 1f) bulletSpeed = 400f;

            float flightTime = distance / bulletSpeed;
            Vector3 predicted = targetPoint + targetVelocity * flightTime;

            // Avoid excessive leading: apply full lead only to the effective range,
            // then halve it beyond that so long-range shots do not become erratic.
            if (distance > effectiveRange) predicted = Vector3.Lerp(targetPoint, predicted, 0.5f);
            return predicted;
        }

        /// <summary>Hit probability for a single shot at the given
        /// distance. Capped at baseHitChance and decreases linearly beyond the
        /// effective range, keeping long-range combat beatable.</summary>
        private float ComputeHitChance(float distance)
        {
            float chance = baseHitChance;
            if (distance > effectiveRange && hitChanceFalloff > 0f)
            {
                float over = (distance - effectiveRange) / 10f; // je 10 m
                chance -= over * hitChanceFalloff;
            }
            return Mathf.Clamp01(chance); // 0..1, nie unbesiegbar
        }

        private void AimAt(Vector3 targetPoint)
        {
            if (weaponForwardAxis.sqrMagnitude < 0.0001f) return;

            Transform muzzle = weapon.muzzlePoint;
            Vector3 origin = muzzle != null ? muzzle.position : weapon.transform.position;
            Vector3 direction = targetPoint - origin;
            if (direction.sqrMagnitude < 0.0001f) return;

            Vector3 barrelDirection = weapon.transform.TransformDirection(weaponForwardAxis.normalized);
            Quaternion correction = Quaternion.FromToRotation(barrelDirection, direction.normalized);
            weapon.transform.rotation = correction * weapon.transform.rotation;
        }

        private void EquipRandomWeapon()
        {
            WeaponSO selected = SelectRandomWeapon();
            if (selected == null)
            {
                Debug.LogWarning($"[EnemyWeaponLoadout:{name}] No valid weapon with a world prefab and WeaponController is configured.", this);
                return;
            }

            Transform mount = weaponMount != null ? weaponMount : transform;
            GameObject weaponObject = Instantiate(selected.worldModelPrefab, mount, false);
            weaponObject.name = $"{selected.displayName} (Enemy)";
            weaponObject.transform.localPosition = weaponLocalPosition;
            weaponObject.transform.localRotation = Quaternion.Euler(weaponLocalEulerAngles);

            weapon = weaponObject.GetComponentInChildren<WeaponController>(true);
            if (weapon == null)
            {
                Destroy(weaponObject);
                Debug.LogWarning($"[EnemyWeaponLoadout:{name}] Weapon prefab '{selected.worldModelPrefab.name}' has no WeaponController.", this);
                return;
            }

            weapon.weaponData = selected;
            weapon.SetEquipped(false);
            weapon.SetAttachmentManager(weapon.GetComponent<WeaponAttachmentManager>());
            weapon.casingEjector = null;
            EnsureAmmunition(selected);
            DisableHeldWeaponPhysics(weaponObject);

            var magazineCheat = weaponObject.GetComponentInChildren<MagazinesCreator>(true);
            if (magazineCheat != null) magazineCheat.enabled = false;

            ApplyRandomAttachments();
        }

        private WeaponSO SelectRandomWeapon()
        {
            if (weaponOptions == null) return null;

            WeaponSO selected = null;
            int validCount = 0;

            foreach (WeaponSO option in weaponOptions)
            {
                if (option == null || option.worldModelPrefab == null ||
                    option.worldModelPrefab.GetComponentInChildren<WeaponController>(true) == null)
                {
                    continue;
                }

                validCount++;
                if (Random.Range(0, validCount) == 0) selected = option;
            }

            return selected;
        }

        private void EnsureAmmunition(WeaponSO weaponData)
        {
            MagazineTypeSO defaultMagazine = weaponData.DefaultMagazineType;
            if (weapon.loadedMagazine == null || weapon.loadedMagazine.magazineType == null ||
                weapon.loadedMagazine.ammoType == null)
            {
                weapon.loadedMagazine = defaultMagazine != null ? new Magazine(defaultMagazine) : null;
            }

            if (weapon.reserveMagazines == null) weapon.reserveMagazines = new List<Magazine>();
            weapon.reserveMagazines.RemoveAll(magazine => magazine == null);

            bool hasReserve = false;
            foreach (Magazine magazine in weapon.reserveMagazines)
            {
                if (magazine != null && !magazine.IsEmpty && weaponData.AcceptsMagazine(magazine.magazineType))
                {
                    hasReserve = true;
                    break;
                }
            }

            if (!hasReserve && defaultMagazine != null)
            {
                weapon.reserveMagazines.Add(new Magazine(defaultMagazine));
            }
        }

        private void ApplyRandomAttachments()
        {
            WeaponAttachmentManager manager = weapon.GetComponent<WeaponAttachmentManager>();
            if (manager == null || manager.railMounts == null || attachmentOptions == null) return;

            var choices = new List<AttachmentChoice>(manager.railMounts.Count);
            foreach (RailMount rail in manager.railMounts)
            {
                if (rail == null || string.IsNullOrEmpty(rail.railId)) continue;

                AttachmentSO attachment = SelectRandomAttachment(rail);
                if (attachment == null) continue;

                choices.Add(new AttachmentChoice { railId = rail.railId, attachment = attachment });
            }

            int minimum = Mathf.Clamp(minAttachments, 0, choices.Count);
            int maximum = Mathf.Clamp(maxAttachments, minimum, choices.Count);
            int count = Random.Range(minimum, maximum + 1);

            for (int i = 0; i < count; i++)
            {
                int selectedIndex = Random.Range(i, choices.Count);
                (choices[i], choices[selectedIndex]) = (choices[selectedIndex], choices[i]);

                AttachmentChoice choice = choices[i];
                manager.EquipAttachment(choice.railId, choice.attachment);
            }
        }

        private AttachmentSO SelectRandomAttachment(RailMount rail)
        {
            AttachmentSO selected = null;
            int compatibleCount = 0;

            foreach (AttachmentSO option in attachmentOptions)
            {
                if (option == null || option.visualPrefab == null || !rail.Accepts(option.category) ||
                    !option.IsCompatibleWith(weapon.weaponData))
                {
                    continue;
                }

                compatibleCount++;
                if (Random.Range(0, compatibleCount) == 0) selected = option;
            }

            return selected;
        }

        private static void DisableHeldWeaponPhysics(GameObject weaponObject)
        {
            foreach (Collider collider in weaponObject.GetComponentsInChildren<Collider>(true))
            {
                collider.enabled = false;
            }

            foreach (Rigidbody body in weaponObject.GetComponentsInChildren<Rigidbody>(true))
            {
                body.isKinematic = true;
                body.useGravity = false;
                body.detectCollisions = false;
            }
        }
    }
}
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations.Rigging;
using WAD.Weapons;

namespace WAD.Player
{
    /// <summary>
    /// Haelt das Waffenmodell in erster Person und blendet Arme/Haende ein.
    ///
    /// WICHTIG - zwei Wege, Haende ins Spiel zu bringen:
    ///
    ///  A) HAENDE AM WAFFENMODELL (einfachster Weg, empfohlen)
    ///     Die Arme/Haende werden als Kinder des Waffen-Prefabs modelliert und
    ///     ueber die Griff-Slots unten feinjustiert. Da sie am Waffen-Root
    ///     haengen, bewegen sie sich automatisch mit ADS, Nachladen und Recoil
    ///     mit - genau wie in den meisten Shootern.
    ///
    ///  B) SEPARATE ARM-PREFABS
    ///     'armsPrefab' zuweisen. Das Prefab wird unter 'armsParent' erzeugt und
    ///     ueber die gleichen Griff-Slots an die Waffe geheftet.
    ///
    /// Alle Werte (Positionen, Winkel, Wippen, Schwanken) sind im Inspector
    /// einstellbar - kein Code noetig.
    /// </summary>
    public class FirstPersonArmsRig : MonoBehaviour
    {
        [Header("Quellen")]
        [Tooltip("Waffenhalter, dessen aktive Waffe gehalten wird. Leer = automatisch gesucht.")]
        public PlayerWeaponHolder weaponHolder;
        [Tooltip("Optionales separates Arm-Prefab (Weg B). Leer = Arme sind Teil des Waffenmodells.")]
        public GameObject armsPrefab;
        [Tooltip("Erzeugt einen einfachen, austauschbaren Blockout, bis ein echtes Arm-Prefab zugewiesen wird.")]
        public bool createPlaceholderWhenNoPrefab = true;
        [Tooltip("Elternobjekt fuer das Arm-Prefab. Leer = dieses Transform.")]
        public Transform armsParent;

        [Header("Arm-Blockout")]
        public Vector3 rightForearmPosition = new Vector3(1.35f, -3.2f, -0.15f);
        public Vector3 rightForearmScale = new Vector3(0.55f, 3.4f, 0.55f);
        public Vector3 rightHandPosition = new Vector3(1.35f, -0.25f, 0.2f);
        public Vector3 leftForearmPosition = new Vector3(-1.35f, 1.1f, -0.15f);
        public Vector3 leftForearmScale = new Vector3(0.55f, 3.1f, 0.55f);
        public Vector3 leftHandPosition = new Vector3(-1.35f, 2.5f, 0.2f);
        public Color sleeveColor = new Color(0.23f, 0.26f, 0.19f, 1f);
        public Color gloveColor = new Color(0.18f, 0.17f, 0.13f, 1f);

        [Header("Referenzen (bei Weg A im Waffen-Prefab zuweisen)")]
        [Tooltip("Transform im Waffen-Prefab, an dem die rechte Hand sitzt")]
        public Transform rightHandSlot;
        [Tooltip("Transform im Waffen-Prefab, an dem die linke Hand sitzt")]
        public Transform leftHandSlot;

        [Header("Arm-Punkte an der Waffe")]
        public string rightArmPointName = "ArmPoint_Right";
        public string leftArmPointName = "ArmPoint_Left";
        public string rightArmBoneName = "R_armModel";
        public string leftArmBoneName = "L_armModel";

        [Header("Prozedurales Hand-IK")]
        public bool useProceduralHandIK = true;
        [Range(0f, 1f)] public float holdingIKWeight = 1f;
        [Range(0f, 1f)] public float manualAnimationIKWeight = 0f;
        [Min(0.1f)] public float ikBlendSpeed = 14f;
        public string rightArmRootName = "R_armModel";
        public string rightArmMidName = "";
        public string leftArmRootName = "L_armModel";
        public string leftArmMidName = "";

        [Header("Prozedurales Greifen")]
        public bool curlFingersOnWeaponContact = true;
        public Transform[] fingerBones = System.Array.Empty<Transform>();
        [Min(0f)] public float fingerProbeDistance = 0.025f;
        [Min(0.001f)] public float fingerContactDistance = 0.035f;
        [Min(0f)] public float fingerCurlDegrees = 55f;
        public Vector3 fingerCurlAxis = Vector3.right;

        [Header("Griff-Feinjustierung (Weg B)")]
        public Vector3 rightHandLocalPosition = Vector3.zero;
        public Vector3 rightHandLocalEuler = Vector3.zero;
        public Vector3 leftHandLocalPosition = Vector3.zero;
        public Vector3 leftHandLocalEuler = Vector3.zero;

        [Header("Wippen (Gehen)")]
        [Tooltip("Waffen-Wippen beim Gehen - Amplitude in Metern")]
        public Vector3 walkBobPosition = new Vector3(0.012f, 0.018f, 0f);
        [Tooltip("Frequenz des Wippens pro Achse")]
        public Vector3 walkBobFrequency = new Vector3(0.9f, 1.8f, 0f);
        [Tooltip("Zusaetzliches Kippen beim Gehen in Grad")]
        public Vector3 walkBobRotation = new Vector3(0.6f, 0.8f, 1.2f);
        [Tooltip("Wipp-Geschwindigkeit, ab der die volle Amplitude erreicht ist (m/s)")]
        public float speedForFullBob = 4.5f;

        [Header("Schwanken (Mausbewegung)")]
        [Tooltip("Wie stark die Waffe der Mausdrehung nachlaeuft")]
        public float swayAmount = 0.02f;
        public float swayRotationAmount = 2.5f;
        [Tooltip("Wie schnell das Schwanken zurueckfedert")]
        public float swayRecovery = 6f;
        [Tooltip("Maximaler Schwank-Weg in Metern")]
        public float swayMaxDistance = 0.05f;

        [Header("Idle-Atmung")]
        public Vector3 idleBreathPosition = new Vector3(0.002f, 0.003f, 0f);
        public float idleBreathSpeed = 0.6f;

        [Header("Sprint")]
        [Tooltip("Waffe beim Sprinten absenken/kippen")]
        public Vector3 sprintPosition = new Vector3(0.02f, -0.05f, -0.03f);
        public Vector3 sprintEuler = new Vector3(-12f, 18f, 8f);
        public float sprintTransitionSpeed = 6f;

        [Header("Zielen (ADS)")]
        [Tooltip("Beim Zielen werden Wippen/Schwanken beruhigt")]
        [Range(0f, 1f)] public float adsDampening = 0.7f;

        [Header("Verhalten")]
        [Tooltip("Waffe waehrend des Nachladens absenken")]
        public bool lowerWhileReloading = false;
        public Vector3 reloadPosition = new Vector3(0f, -0.06f, -0.02f);
        public Vector3 reloadEuler = new Vector3(-10f, 0f, 0f);

        private FirstPersonCameraLook cameraLook;
        private TarkovMovementController movement;
        private WeaponController activeWeapon;
        private GameObject armsInstance;
        private Transform armsRoot;
        private Transform rightArmBone;
        private Transform leftArmBone;
        private Transform rightArmPoint;
        private Transform leftArmPoint;
        private Vector3 rightArmPointBasePosition;
        private Vector3 leftArmPointBasePosition;
        private Quaternion rightArmPointBaseRotation;
        private Quaternion leftArmPointBaseRotation;

        // --- Punkt 1: pro-Bone Hand-Pose (je Waffe + je Anbauteil) ---
        private WeaponHandPose activeHandPose;
        private readonly Dictionary<string, Transform> poseBoneCache = new Dictionary<string, Transform>();
        private string lastPoseSignature = "";

        // Zur Laufzeit erzeugte ArmPoints (weil das Waffen-Prefab keinen passenden
        // Namenspunkt hat) - beim Waffenwechsel wieder entfernen, damit sich keine
        // leeren GameObjects ansammeln.
        private readonly List<GameObject> createdArmPoints = new List<GameObject>();

        private Vector2 swayOffset;
        private Vector3 currentSprintBlend;
        private Vector3 bobPhase;
        private float phase;
        private MaterialPropertyBlock placeholderProperties;
        [Header("Prozedurale Animation")]
        public WeaponAnimationProfile animationProfile;
        private Vector3 proceduralOffset;
        private RigBuilder rigBuilder;
        private Rig handRig;
        private Animator armsAnimator;
        private TwoBoneIKConstraint rightHandConstraint;
        private TwoBoneIKConstraint leftHandConstraint;
        private float currentHandIKWeight;
        private Renderer[] activeWeaponRenderers = System.Array.Empty<Renderer>();
        private Collider[] activeWeaponColliders = System.Array.Empty<Collider>();
        private readonly Dictionary<Transform, Quaternion> appliedFingerOffsets = new Dictionary<Transform, Quaternion>();
        private readonly List<AnimatorClipInfo> weaponClipBuffer = new List<AnimatorClipInfo>();

        private void Awake()
        {
            if (weaponHolder == null) weaponHolder = GetComponentInParent<PlayerWeaponHolder>();
            cameraLook = GetComponentInParent<FirstPersonCameraLook>();
            movement = GetComponentInParent<TarkovMovementController>();
            placeholderProperties = new MaterialPropertyBlock();
            if (armsParent == null) armsParent = transform;

            phase = Random.value * 100f;

            if (armsPrefab != null)
            {
                armsInstance = Instantiate(armsPrefab, armsParent);
                armsRoot = armsInstance.transform;
                rigBuilder = armsInstance.GetComponentInChildren<RigBuilder>(true);
                handRig = armsInstance.GetComponentInChildren<Rig>(true);
                armsAnimator = armsInstance.GetComponentInChildren<Animator>(true);
                CacheFingerBones();
                AttachArmsToWeapon();
            }
            else if (createPlaceholderWhenNoPrefab)
            {
                CreatePlaceholderArms();
            }
        }

        private void CreatePlaceholderArms()
        {
            armsInstance = new GameObject("ArmsPlaceholder");
            armsRoot = armsInstance.transform;
            armsRoot.SetParent(armsParent, false);

            CreatePlaceholderLimb("RightForearm", rightForearmPosition, rightForearmScale, sleeveColor);
            CreatePlaceholderLimb("RightHand", rightHandPosition, Vector3.one * 0.5f, gloveColor);
            CreatePlaceholderLimb("LeftForearm", leftForearmPosition, leftForearmScale, sleeveColor);
            CreatePlaceholderLimb("LeftHand", leftHandPosition, Vector3.one * 0.5f, gloveColor);
        }

        private void CreatePlaceholderLimb(string limbName, Vector3 localPosition, Vector3 localScale, Color color)
        {
            GameObject limb = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            limb.name = limbName;
            limb.layer = 2;
            limb.transform.SetParent(armsRoot, false);
            limb.transform.localPosition = localPosition;
            limb.transform.localScale = localScale;

            var collider = limb.GetComponent<Collider>();
            if (collider != null) collider.enabled = false;

            var renderer = limb.GetComponent<Renderer>();
            if (renderer == null) return;

            placeholderProperties.SetColor("_BaseColor", color);
            placeholderProperties.SetColor("_Color", color);
            renderer.SetPropertyBlock(placeholderProperties);
        }

        private void LateUpdate()
        {
            var weapon = weaponHolder != null ? weaponHolder.GetActiveWeapon() : null;

            if (weapon != activeWeapon)
            {
                RestoreFingerOffsets();
                activeWeapon = weapon;
                if (armsInstance != null) AttachArmsToWeapon();
                lastPoseSignature = ""; // Pose bei Waffenwechsel neu aufloesen
            }

            if (armsRoot == null && rightHandSlot == null && leftHandSlot == null &&
                rightArmPoint == null && leftArmPoint == null) return;

            // UI offen: Arme/Waffen-View einfrieren, damit nichts mehr wippt/schwankt.
            if (PlayerControlGate.IsBlocked)
            {
                if (swayOffset != Vector2.zero) swayOffset = Vector2.zero;
                return;
            }

            UpdateProceduralArms();
            UpdateSway();
            bool manualAnimation = IsManualWeaponAnimation();
            if (!manualAnimation) ComputeAndApplyHandPose();
            UpdatePose();
            UpdateHandIKAndFingerGrip(manualAnimation);
        }

        /// <summary>
        /// Punkt 1: pro-Bone-Hand-Pose je Waffe und je Anbauteil. Loest die aktive
        /// Pose auf (montiertes Anbauteil-Override gewinnt gegen die Waffen-Basis)
        /// und bleibt konsistent, solange sich die Signatur (Waffe/Pose) nicht aendert.
        /// </summary>
        private void ComputeAndApplyHandPose()
        {
            WeaponHandPose pose = ResolveActiveHandPose();
            if (pose == null) return;

            ApplyBonePose(pose.rightHandBones);
            ApplyBonePose(pose.leftHandBones);
        }

        private WeaponHandPose ResolveActiveHandPose()
        {
            WeaponHandPose overridePose = null;
            if (activeWeapon != null && activeWeapon.attachments != null)
            {
                overridePose = activeWeapon.attachments.GetHandPoseOverride();
            }

            WeaponHandPose basePose = activeWeapon != null && activeWeapon.weaponData != null
                ? activeWeapon.weaponData.weaponBasePose
                : null;

            // Signatur: welches Pose-Objekt ist aktiv?
            WeaponHandPose active = overridePose != null ? overridePose : basePose;
            string signature = active != null ? active.GetHashCode().ToString() : null;

            if (lastPoseSignature != signature)
            {
                lastPoseSignature = signature;
                poseBoneCache.Clear();
                activeHandPose = active;
            }

            return activeHandPose;
        }

        private void ApplyBonePose(System.Collections.Generic.List<WeaponHandPose.HandBonePose> boneList)
        {
            foreach (var bonePose in boneList)
            {
                if (bonePose == null) { continue; }

                // pro Bone-Eintrag (ein Eintrag = ein Target-Bone)
                if (string.IsNullOrEmpty(bonePose.boneName)) continue;

                Transform weaponRoot = activeWeapon != null && activeWeapon.modelRoot != null
                    ? activeWeapon.modelRoot
                    : activeWeapon != null ? activeWeapon.transform : null;

                Transform bone = ResolvePoseBone(weaponRoot, bonePose.boneName);
                if (bone == null) continue;

                bone.localPosition = bonePose.localPosition + bonePose.slotPositionOffset;
                bone.localRotation = Quaternion.Euler(bonePose.localEulerAngles) *
                                     Quaternion.Euler(bonePose.slotEulerOffset);
            }
        }

        private Transform ResolvePoseBone(Transform weaponRoot, string boneName)
        {
            if (weaponRoot == null || string.IsNullOrEmpty(boneName)) return null;
            if (poseBoneCache.TryGetValue(boneName, out Transform cached)) return cached;

            Transform found = FindDescendant(weaponRoot, boneName);
            poseBoneCache[boneName] = found;
            return found;
        }

        private void UpdateProceduralArms()
        {
            // Der prozedurale Waffen-Offset (Sway/Idle aus dem
            // WeaponAnimationProfile) wird von WeaponController bereits auf den
            // WAFFEN-ROOT gelegt (delta-komponiert, damit er nicht mit
            // Scripted-Clips kollidiert). Die Haende/Arme haengen als Kinder am
            // Waffen-Root und bewegen sich dadurch automatisch mit.
            // Eine zweite, unabhaengige Sway-Anwendung auf die Hand-Slots hier
            // wuerde denselben Offset DOPPELT aufschlagen (Waffe + Haende) und
            // Haende/Arme vom Lauf wegdriften lassen. Daher bleibt dieser
            // prozedurale Anteil hier auf 0 - die Hand-Korrekturen (bob,
            // breath, sprint, reload, sway aus den Inspector-Feldern unten)
            // werden weiterhin separat angewendet.
            proceduralOffset = Vector3.zero;
        }

        /// <summary> Heftet die separaten Arme an die aktuell gehaltene Waffe. </summary>
        private void AttachArmsToWeapon()
        {
            if (armsRoot == null || activeWeapon == null) return;

            // Zur Laufzeit erzeugte ArmPoints (vom vorherigen Waffenwechsel) entfernen,
            // bevor neue aufgelost werden - sonst sammeln sich leere GameObjects an.
            CleanupCreatedArmPoints();

            armsRoot.SetParent(activeWeapon.transform, worldPositionStays: false);
            armsRoot.localPosition = Vector3.zero;
            armsRoot.localRotation = Quaternion.identity;

            rightArmBone = FindDescendant(armsRoot, rightArmBoneName);
            leftArmBone = FindDescendant(armsRoot, leftArmBoneName);

            if (rightArmBone != null)
            {
                rightArmPoint = ResolveArmPoint(rightArmPointName, rightArmBone, rightHandLocalPosition, rightHandLocalEuler);
                rightArmPointBasePosition = rightArmPoint.localPosition;
                rightArmPointBaseRotation = rightArmPoint.localRotation;
            }

            if (leftArmBone != null)
            {
                leftArmPoint = ResolveArmPoint(leftArmPointName, leftArmBone, leftHandLocalPosition, leftHandLocalEuler);
                leftArmPointBasePosition = leftArmPoint.localPosition;
                leftArmPointBaseRotation = leftArmPoint.localRotation;
            }

            activeWeaponRenderers = activeWeapon.GetComponentsInChildren<Renderer>(true);
            activeWeaponColliders = activeWeapon.GetComponentsInChildren<Collider>(true);
            ConfigureHandConstraints();
        }

        private void ConfigureHandConstraints()
        {
            if (handRig == null || rigBuilder == null) return;

            TwoBoneIKConstraint[] constraints = armsRoot.GetComponentsInChildren<TwoBoneIKConstraint>(true);
            rightHandConstraint = FindConstraintForTip(constraints, rightArmBone);
            leftHandConstraint = FindConstraintForTip(constraints, leftArmBone);

            rightHandConstraint = BindHandConstraint(rightHandConstraint, rightArmBone, rightArmPoint,
                "RightHand_IK", rightArmRootName, rightArmMidName);
            leftHandConstraint = BindHandConstraint(leftHandConstraint, leftArmBone, leftArmPoint,
                "LeftHand_IK", leftArmRootName, leftArmMidName);

            if (rightHandConstraint != null || leftHandConstraint != null)
                rigBuilder.Build();
        }

        private static TwoBoneIKConstraint FindConstraintForTip(TwoBoneIKConstraint[] constraints, Transform tip)
        {
            if (tip == null) return null;
            foreach (TwoBoneIKConstraint constraint in constraints)
            {
                if (constraint != null && constraint.data.tip == tip) return constraint;
            }
            return null;
        }

        private TwoBoneIKConstraint BindHandConstraint(TwoBoneIKConstraint constraint, Transform tip,
            Transform target, string constraintName, string rootName, string midName)
        {
            if (tip == null || target == null) return constraint;

            if (constraint == null)
            {
                Transform mid = string.IsNullOrEmpty(midName) ? null : FindDescendant(armsRoot, midName);
                Transform root = string.IsNullOrEmpty(rootName) ? null : FindDescendant(armsRoot, rootName);
                if (mid == null) mid = tip.parent;
                if (root == null && mid != null) root = mid.parent;
                if (root == null || mid == null || !mid.IsChildOf(root) || !tip.IsChildOf(mid))
                {
                    Debug.LogWarning($"[FirstPersonArmsRig:{name}] Keine gueltige Zwei-Knochen-Kette fuer '{tip.name}' gefunden. Root/Mid-Namen im Inspector pruefen.", this);
                    return null;
                }

                GameObject constraintObject = new GameObject(constraintName);
                constraintObject.transform.SetParent(handRig.transform, false);
                constraint = constraintObject.AddComponent<TwoBoneIKConstraint>();
            }

            TwoBoneIKConstraintData data = constraint.data;
            data.root = data.root != null ? data.root : (string.IsNullOrEmpty(rootName) ? tip.parent?.parent : FindDescendant(armsRoot, rootName));
            data.mid = data.mid != null ? data.mid : (string.IsNullOrEmpty(midName) ? tip.parent : FindDescendant(armsRoot, midName));
            data.tip = tip;
            data.target = target;
            data.maintainTargetPositionOffset = false;
            data.maintainTargetRotationOffset = false;
            constraint.data = data;
            constraint.weight = useProceduralHandIK ? holdingIKWeight : 0f;
            return constraint;
        }

        private void CacheFingerBones()
        {
            if (fingerBones != null && fingerBones.Length > 0) return;

            var found = new List<Transform>();
            foreach (Transform child in armsRoot.GetComponentsInChildren<Transform>(true))
            {
                string boneName = child.name.ToLowerInvariant();
                if (boneName.Contains("finger") || boneName.Contains("thumb")) found.Add(child);
            }
            fingerBones = found.ToArray();
        }

        private void UpdateHandIKAndFingerGrip(bool manualAnimation)
        {
            float targetWeight = useProceduralHandIK
                ? (manualAnimation ? manualAnimationIKWeight : holdingIKWeight)
                : 0f;
            currentHandIKWeight = Mathf.MoveTowards(currentHandIKWeight, targetWeight,
                ikBlendSpeed * Time.deltaTime);

            if (rightHandConstraint != null) rightHandConstraint.weight = currentHandIKWeight;
            if (leftHandConstraint != null) leftHandConstraint.weight = currentHandIKWeight;

            RestoreFingerOffsets();
            if (!curlFingersOnWeaponContact || manualAnimation || activeWeapon == null || fingerBones == null)
                return;

            Vector3 curlAxis = fingerCurlAxis.sqrMagnitude > 0.001f ? fingerCurlAxis.normalized : Vector3.right;
            foreach (Transform finger in fingerBones)
            {
                if (finger == null) continue;
                float contact = GetWeaponContact(finger);
                if (contact <= 0f) continue;

                Quaternion offset = Quaternion.AngleAxis(fingerCurlDegrees * contact, curlAxis);
                finger.localRotation *= offset;
                appliedFingerOffsets[finger] = offset;
            }
        }

        private bool IsManualWeaponAnimation()
        {
            return HasManualHandClip(activeWeapon != null ? activeWeapon.animator : null) ||
                   HasManualHandClip(armsAnimator);
        }

        private bool HasManualHandClip(Animator animator)
        {
            if (animator == null || !animator.isActiveAndEnabled ||
                animator.runtimeAnimatorController == null) return false;

            for (int layer = 0; layer < animator.layerCount; layer++)
            {
                weaponClipBuffer.Clear();
                animator.GetCurrentAnimatorClipInfo(layer, weaponClipBuffer);
                if (ContainsManualHandClip(weaponClipBuffer)) return true;

                if (!animator.IsInTransition(layer)) continue;
                weaponClipBuffer.Clear();
                animator.GetNextAnimatorClipInfo(layer, weaponClipBuffer);
                if (ContainsManualHandClip(weaponClipBuffer)) return true;
            }

            return false;
        }

        private static bool ContainsManualHandClip(List<AnimatorClipInfo> clips)
        {
            foreach (AnimatorClipInfo clipInfo in clips)
            {
                string clipName = clipInfo.clip != null ? clipInfo.clip.name : string.Empty;
                if (clipName.IndexOf("reload", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    clipName.IndexOf("inspect", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    clipName.IndexOf("bolt", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    clipName.IndexOf("cycle", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }

            return false;
        }

        private float GetWeaponContact(Transform finger)
        {
            Vector3 probe = finger.position + finger.forward * fingerProbeDistance;
            float closestDistance = float.PositiveInfinity;

            foreach (Collider collider in activeWeaponColliders)
            {
                if (collider == null || !collider.enabled || collider.isTrigger) continue;
                Vector3 closest = collider.ClosestPoint(probe);
                closestDistance = Mathf.Min(closestDistance, Vector3.Distance(probe, closest));
            }

            if (float.IsPositiveInfinity(closestDistance))
            {
                bool foundBounds = false;
                Bounds weaponBounds = default;
                foreach (Renderer renderer in activeWeaponRenderers)
                {
                    if (renderer == null || !renderer.enabled) continue;
                    if (!foundBounds) { weaponBounds = renderer.bounds; foundBounds = true; }
                    else weaponBounds.Encapsulate(renderer.bounds);
                }
                if (!foundBounds) return 0f;
                closestDistance = Vector3.Distance(probe, weaponBounds.ClosestPoint(probe));
            }

            return 1f - Mathf.Clamp01(closestDistance / Mathf.Max(0.001f, fingerContactDistance));
        }

        private void RestoreFingerOffsets()
        {
            foreach (var applied in appliedFingerOffsets)
            {
                if (applied.Key != null) applied.Key.localRotation *= Quaternion.Inverse(applied.Value);
            }
            appliedFingerOffsets.Clear();
        }

        private Transform ResolveArmPoint(string pointName, Transform armBone, Vector3 fallbackPosition, Vector3 fallbackEuler)
        {
            Transform point = FindDescendant(activeWeapon.transform, pointName);
            if (point != null) return point;

            var pointObject = new GameObject(string.IsNullOrEmpty(pointName) ? "ArmPoint" : pointName);
            createdArmPoints.Add(pointObject);
            point = pointObject.transform;
            point.SetParent(activeWeapon.transform, false);
            point.position = armBone.position;
            point.rotation = armBone.rotation;
            point.localPosition = activeWeapon.transform.InverseTransformPoint(armBone.position);
            point.localRotation = Quaternion.Inverse(activeWeapon.transform.rotation) * armBone.rotation;

            return point;
        }

        private static Transform FindDescendant(Transform root, string targetName)
        {
            if (root == null || string.IsNullOrEmpty(targetName)) return null;
            if (root.name == targetName) return root;

            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDescendant(root.GetChild(i), targetName);
                if (found != null) return found;
            }

            return null;
        }

        private void OnDestroy()
        {
            CleanupCreatedArmPoints();
        }

        private void CleanupCreatedArmPoints()
        {
            for (int i = createdArmPoints.Count - 1; i >= 0; i--)
            {
                if (createdArmPoints[i] != null) Destroy(createdArmPoints[i]);
            }
            createdArmPoints.Clear();
        }

        private void UpdateSway()
        {
            float mouseX = Input.GetAxisRaw("Mouse X");
            float mouseY = Input.GetAxisRaw("Mouse Y");

            Vector2 target = new Vector2(-mouseX, -mouseY) * swayAmount * 0.1f;

            if (target.magnitude > swayMaxDistance) target = target.normalized * swayMaxDistance;

            swayOffset = Vector2.Lerp(swayOffset, target, Time.deltaTime * swayRecovery);
        }

        private void UpdatePose()
        {
            bool aiming = activeWeapon != null && activeWeapon.IsAiming;
            bool sprinting = movement != null && movement.IsSprinting;
            bool reloading = activeWeapon != null && activeWeapon.IsReloadingPublic;

            float damp = aiming ? (1f - adsDampening) : 1f;
            float speed = movement != null ? movement.CurrentSpeed : 0f;
            float speedFactor = Mathf.Clamp01(speed / Mathf.Max(0.01f, speedForFullBob));

            // --- Wippen ---
            Vector3 bob = Vector3.zero;
            Vector3 bobRot = Vector3.zero;

            if (speedFactor > 0.01f && !aiming)
            {
                float t = (Time.time + phase) * Mathf.PI * 2f;
                bob = new Vector3(
                    Mathf.Sin(t * walkBobFrequency.x) * walkBobPosition.x,
                    Mathf.Abs(Mathf.Sin(t * walkBobFrequency.y)) * walkBobPosition.y,
                    Mathf.Sin(t * walkBobFrequency.z) * walkBobPosition.z);

                bobRot = new Vector3(
                    Mathf.Sin(t * walkBobFrequency.x) * walkBobRotation.x,
                    Mathf.Sin(t * walkBobFrequency.y) * walkBobRotation.y,
                    Mathf.Sin(t * walkBobFrequency.x) * walkBobRotation.z);

                bob *= speedFactor;
                bobRot *= speedFactor;
            }

            // --- Idle-Atmung ---
            Vector3 breath = Vector3.zero;
            if (speedFactor < 0.05f)
            {
                float bt = (Time.time + phase) * idleBreathSpeed;
                breath = new Vector3(
                    Mathf.Sin(bt) * idleBreathPosition.x,
                    Mathf.Sin(bt * 1.3f) * idleBreathPosition.y,
                    Mathf.Sin(bt * 0.8f) * idleBreathPosition.z);
            }

            // --- Sprint-Absenkung ---
            Vector3 targetSprint = sprinting && !aiming ? Vector3.one : Vector3.zero;
            currentSprintBlend = Vector3.MoveTowards(currentSprintBlend, targetSprint, Time.deltaTime * sprintTransitionSpeed);

            Vector3 sprintPos = Vector3.Scale(sprintPosition, currentSprintBlend);
            Vector3 sprintRot = Vector3.Scale(sprintEuler, currentSprintBlend);

            // --- Nachladen ---
            Vector3 reloadPos = Vector3.zero;
            Vector3 reloadRot = Vector3.zero;
            if (lowerWhileReloading && reloading)
            {
                reloadPos = reloadPosition;
                reloadRot = reloadEuler;
            }

            // --- Schwanken ---
            Vector3 swayPos = new Vector3(swayOffset.x, swayOffset.y, 0f);
            Vector3 swayRot = new Vector3(-swayOffset.y * swayRotationAmount * 10f, swayOffset.x * swayRotationAmount * 10f, swayOffset.x * swayRotationAmount * 20f);

            // --- Zusammenrechnen ---
            Vector3 finalPos = (bob * damp) + breath + sprintPos + reloadPos + swayPos;
            Vector3 finalRot = (bobRot * damp) + sprintRot + reloadRot + swayRot;
            ApplyPose(finalPos, finalRot);
        }

        private void ApplyPose(Vector3 positionOffset, Vector3 rotationOffset)
        {
            Quaternion rot = Quaternion.Euler(rotationOffset);

            // Weg A: Slots im Waffen-Prefab werden relativ verschoben
            if (rightHandSlot != null)
            {
                rightHandSlot.localPosition = rightHandLocalPosition + positionOffset + proceduralOffset;
                rightHandSlot.localRotation = Quaternion.Euler(rightHandLocalEuler) * rot;
            }

            if (leftHandSlot != null)
            {
                leftHandSlot.localPosition = leftHandLocalPosition + positionOffset + proceduralOffset;
                leftHandSlot.localRotation = Quaternion.Euler(leftHandLocalEuler) * rot;
            }

            if (rightArmBone != null && rightArmPoint != null)
            {
                rightArmPoint.localPosition = rightArmPointBasePosition + positionOffset + proceduralOffset;
                rightArmPoint.localRotation = rightArmPointBaseRotation * rot;
            }

            if (leftArmBone != null && leftArmPoint != null)
            {
                leftArmPoint.localPosition = leftArmPointBasePosition + positionOffset + proceduralOffset;
                leftArmPoint.localRotation = leftArmPointBaseRotation * rot;
            }

            // Weg B: separates Arm-Prefab
            if (armsRoot != null && rightHandSlot == null && rightArmBone == null && leftArmBone == null)
            {
                armsRoot.localPosition = positionOffset + proceduralOffset;
                armsRoot.localRotation = rot;
            }
        }

        /// <summary> Blendet die Arme ein/aus (z.B. in Cutscenes oder im Jet). </summary>
        public void SetArmsVisible(bool visible)
        {
            if (armsInstance != null) armsInstance.SetActive(visible);
            if (rightHandSlot != null) rightHandSlot.gameObject.SetActive(visible);
            if (leftHandSlot != null) leftHandSlot.gameObject.SetActive(visible);
        }
    }
}

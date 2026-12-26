using UnityEngine;

namespace WAD.Cutscenes
{
    /// <summary>
    /// How the camera is controlled in a cutscene step.
    /// </summary>
    public enum CutsceneCameraMode
    {
        /// <summary>The current player camera remains stationary (subtitles/sound only).</summary>
        HoldPlayerView,
        /// <summary>The camera moves between two points (first-person view).</summary>
        DollyBetweenPoints,
        /// <summary>The camera stands at one point and pans from view A to view B.</summary>
        PanAtPoint,
        /// <summary>The camera follows an object in the scene (e.g. helicopter).</summary>
        FollowTarget
    }

    /// <summary>
    /// A single cutscene step. Everything is configurable in the Inspector.
    /// </summary>
    [System.Serializable]
    public class CutsceneStep
    {
        [Tooltip("For overview in the Inspector only")]
        public string label = "Step";

        [Header("Timing")]
        [Min(0.1f)] public float duration = 3f;
        [Tooltip("Crossfade from the previous step (seconds). 0 = hard cut.")]
        public float blendFromPrevious = 0f;
        [Tooltip("Precise cut - the step starts with a cut instead of a crossfade")]
        public bool hardCut = false;

        [Header("Camera")]
        public CutsceneCameraMode cameraMode = CutsceneCameraMode.HoldPlayerView;
        [Tooltip("Start point (empty = current camera transform)")]
        public Transform pointA;
        [Tooltip("End point (for Dolly) or view target (for Pan)")]
        public Transform pointB;
        [Tooltip("Target object for 'FollowTarget'")]
        public Transform followTarget;
        [Tooltip("Offset from the follow target")]
        public Vector3 followOffset = new Vector3(0f, 2f, -5f);
        [Tooltip("Additional view direction when no pointB is set")]
        public Vector3 lookDirection = Vector3.forward;
        [Tooltip("Field of view during this step (0 = unchanged)")]
        public float fieldOfView = 0f;
        [Tooltip("Handheld shake for this step (found-footage look)")]
        [Range(0f, 3f)] public float handheldShake = 0.4f;

        [Header("Subtitles")]
        [TextArea(2, 4)] public string subtitleText;
        [Tooltip("How long the subtitle remains visible (0 = full step duration)")]
        public float subtitleDuration = 0f;

        [Header("Audio")]
        public AudioClip sound;
        [Range(0f, 1f)] public float soundVolume = 1f;
        [Tooltip("Play sound in 3D at a position (empty = 2D)")]
        public Transform soundPosition;

        [Header("Time Controls")]
        [Tooltip("Game time for this step (slow-motion effect). 1 = normal")]
        [Range(0.05f, 3f)] public float timeScale = 1f;

        [Header("Appearance")]
        [Tooltip("Visual profile active during this step (empty = level default)")]
        public WAD.CameraFx.FoundFootageProfile footageOverride;

        [Header("Triggers")]
        [Tooltip("UnityEvent triggered at the end of this step")]
        public UnityEngine.Events.UnityEvent onStepEnd;
    }

    /// <summary>
    /// A complete cutscene: a sequence of steps in first-person perspective.
    /// Create in the Editor via: Assets > Create > WAD > Cutscene Sequence
    /// </summary>
    [CreateAssetMenu(fileName = "Cutscene_", menuName = "WAD/Cutscene Sequence")]
    public class CutsceneSequence : ScriptableObject
    {
        [Header("Identification")]
        public string cutsceneId;
        public string displayName;

        [Header("Background Appearance")]
        [Tooltip("Found-footage profile for this cutscene (empty = level default)")]
        public WAD.CameraFx.FoundFootageProfile footageProfile;

        [Header("Controls")]
        [Tooltip("Prevent player control during the cutscene")]
        public bool lockPlayerInput = true;
        [Tooltip("Hide the weapon during the cutscene")]
        public bool hideWeapon = true;
        [Tooltip("Make the mouse cursor visible")]
        public bool showCursor = false;
        [Tooltip("Allow the cutscene to be skipped by pressing a key")]
        public bool skippable = true;
        public KeyCode skipKey = KeyCode.Escape;

        [Header("Steps")]
        public CutsceneStep[] steps = System.Array.Empty<CutsceneStep>();

        [Header("After Completion")]
        [Tooltip("Automatically load a scene at the end (empty = none)")]
        public string loadSceneAfter = "";

        public float TotalDuration
        {
            get
            {
                float total = 0f;
                foreach (var s in steps) if (s != null) total += s.duration;
                return total;
            }
        }
    }
}

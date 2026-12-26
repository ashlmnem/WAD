using UnityEngine;

namespace WAD.CameraFx
{
    /// <summary>
    /// Visual settings for the "Found Footage" look. Create it in the Editor via:
    /// Assets > Create > WAD > Found Footage Profile
    ///
    /// The values are applied to a URP volume stack at runtime.
    /// Multiple profiles can be blended (for example, level base + cutscene).
    /// </summary>
    [CreateAssetMenu(fileName = "Footage_", menuName = "WAD/Found Footage Profile")]
    public class FoundFootageProfile : ScriptableObject
    {
        [Header("Film Grain")]
        [Tooltip("Grain strength (0 = off)")]
        [Range(0f, 1f)] public float grainIntensity = 0.45f;
        [Tooltip("Grain size / film ISO")]
        [Range(0.3f, 3f)] public float grainResponse = 1.2f;
        public bool grainEnabled = true;

        [Header("Vignette")]
        public bool vignetteEnabled = true;
        [Range(0f, 1f)] public float vignetteIntensity = 0.42f;
        [Range(0.01f, 1f)] public float vignetteSmoothness = 0.45f;
        public Color vignetteColor = Color.black;

        [Header("Color Adjustment")]
        public bool colorEnabled = true;
        public float postExposure;
        [Range(-100f, 100f)] public float contrast = 12f;
        [Range(-100f, 100f)] public float saturation = -22f;
        [Range(-180f, 180f)] public float hueShift = -6f;
        public Color colorFilter = new Color(1f, 0.96f, 0.88f);

        [Header("Camera Artifacts")]
        public bool chromaticAberrationEnabled = true;
        [Range(0f, 1f)] public float chromaticAberration = 0.12f;

        public bool lensDistortionEnabled = false;
        [Range(-1f, 1f)] public float lensIntensity = -0.08f;

        public bool bloomEnabled = true;
        [Range(0f, 3f)] public float bloomIntensity = 0.35f;
        public float bloomThreshold = 1.1f;

        [Header("Motion Blur")]
        public bool motionBlurEnabled = false;
        [Range(0f, 1f)] public float motionBlurIntensity = 0.35f;

        [Header("Camera Movement")]
        [Tooltip("Additional handheld shake forced by this profile (0 = off)")]
        [Range(0f, 3f)] public float handheldIntensity = 0f;
    }
}

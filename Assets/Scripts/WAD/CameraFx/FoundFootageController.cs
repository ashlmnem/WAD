using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

namespace WAD.CameraFx
{
    /// <summary>
    /// Applies a FoundFootageProfile to a URP volume stack and creates
    /// the "Found Footage" look (grain, vignette, color cast, artifacts).
    ///
    /// URP overrides are accessed through reflection so the script continues
    /// to compile after URP updates (the URP volume API has changed repeatedly).
    ///
    /// Usage: place this on a GameObject in the level and assign a profile.
    /// For cutscenes, switch with PlayProfile()/BlendBack().
    /// </summary>
    [RequireComponent(typeof(Volume))]
    public class FoundFootageController : MonoBehaviour
    {
        [Header("Profile")]
        [Tooltip("Default look for this level")]
        public FoundFootageProfile profile;

        [Header("Behavior")]
        [Tooltip("Apply automatically at startup")]
        public bool applyOnStart = true;
        [Tooltip("Remove overrides on destruction (for example, during a scene change)")]
        public bool cleanupOnDestroy = true;
        [Tooltip("Priority of the generated volume (higher = stronger than the level volume)")]
        public float volumePriority = 100f;

        [Header("Transitions")]
        [Tooltip("Duration for smoothly switching between profiles (seconds)")]
        public float blendDuration = 1.5f;

        private Volume volume;
        private FoundFootageProfile currentProfile;
        private FoundFootageProfile targetProfile;
        private float blendTimer;
        private bool blending;

        // All override components used by the controller (both created by it and already present in the volume profile)
        private readonly Dictionary<Type, VolumeComponent> createdOverrides = new Dictionary<Type, VolumeComponent>();

        // Only components that the controller itself added; these are the only ones removed on destruction
        private readonly HashSet<Type> ownedOverrideTypes = new HashSet<Type>();

        // Reflection caches
        private sealed class OverrideBinding
        {
            public Type Type;
            public string TypeName;
            public Dictionary<string, string> ParameterMap = new Dictionary<string, string>();
        }

        private static readonly List<OverrideBinding> Bindings = new List<OverrideBinding>();
        private static bool bindingsReady;

        private void Awake()
        {
            volume = GetComponent<Volume>();
            EnsureBindings();
        }

        private void Start()
        {
            if (applyOnStart) ApplyProfile(profile, instant: true);
        }

        private void OnDestroy()
        {
            if (!cleanupOnDestroy) return;

            foreach (var kvp in createdOverrides)
            {
                // Components already present in the level volume belong to the level and remain untouched
                if (kvp.Value != null && ownedOverrideTypes.Contains(kvp.Key)) Destroy(kvp.Value);
            }
            createdOverrides.Clear();
            ownedOverrideTypes.Clear();
        }

        private void Update()
        {
            if (!blending || targetProfile == null) return;

            blendTimer += Time.deltaTime;
            float t = blendDuration > 0f ? Mathf.Clamp01(blendTimer / blendDuration) : 1f;

            ApplyProfileBlended(currentProfile, targetProfile, t);

            if (t >= 1f)
            {
                blending = false;
                currentProfile = targetProfile;
            }
        }

        /// <summary> Instantly applies a profile. </summary>
        public void ApplyProfile(FoundFootageProfile newProfile, bool instant = false)
        {
            if (instant || blendDuration <= 0f)
            {
                currentProfile = newProfile;
                targetProfile = newProfile;
                blending = false;
                ApplyProfileBlended(newProfile, newProfile, 1f);
                return;
            }

            targetProfile = newProfile;
            blendTimer = 0f;
            blending = true;
        }

        /// <summary> Blends to a cutscene look and later back to the default. </summary>
        public void PlayProfile(FoundFootageProfile cutsceneProfile) => ApplyProfile(cutsceneProfile);
        public void BlendBack() => ApplyProfile(profile);

        // ------------------------------------------------------------------
        //  Apply
        // ------------------------------------------------------------------

        private void ApplyProfileBlended(FoundFootageProfile from, FoundFootageProfile to, float t)
        {
            if (to == null) return;

            ApplyGrain(from, to, t);
            ApplyVignette(from, to, t);
            ApplyColor(from, to, t);
            ApplyChromatic(from, to, t);
            ApplyLens(from, to, t);
            ApplyBloom(from, to, t);
            ApplyMotionBlur(from, to, t);
        }

        private void ApplyGrain(FoundFootageProfile from, FoundFootageProfile to, float t)
        {
            if (!to.grainEnabled)
            {
                Disable("FilmGrain");
                return;
            }

            var c = EnsureOverride("FilmGrain");
            if (c == null) return;

            SetParam(c, "intensity", Mathf.Lerp(Safe(from, f => f.grainIntensity, to.grainIntensity), to.grainIntensity, t));
            SetParam(c, "response", Mathf.Lerp(Safe(from, f => f.grainResponse, to.grainResponse), to.grainResponse, t));
            SetEnumParam(c, "type", "Custom");
        }

        private void ApplyVignette(FoundFootageProfile from, FoundFootageProfile to, float t)
        {
            if (!to.vignetteEnabled) { Disable("Vignette"); return; }

            var c = EnsureOverride("Vignette");
            if (c == null) return;

            SetParam(c, "intensity", Mathf.Lerp(Safe(from, f => f.vignetteIntensity, to.vignetteIntensity), to.vignetteIntensity, t));
            SetParam(c, "smoothness", Mathf.Lerp(Safe(from, f => f.vignetteSmoothness, to.vignetteSmoothness), to.vignetteSmoothness, t));
            SetColorParam(c, "color", to.vignetteColor);
        }

        private void ApplyColor(FoundFootageProfile from, FoundFootageProfile to, float t)
        {
            if (!to.colorEnabled) { Disable("ColorAdjustments"); return; }

            var c = EnsureOverride("ColorAdjustments");
            if (c == null) return;

            SetParam(c, "postExposure", Mathf.Lerp(Safe(from, f => f.postExposure, to.postExposure), to.postExposure, t));
            SetParam(c, "contrast", Mathf.Lerp(Safe(from, f => f.contrast, to.contrast), to.contrast, t));
            SetParam(c, "saturation", Mathf.Lerp(Safe(from, f => f.saturation, to.saturation), to.saturation, t));
            SetParam(c, "hueShift", Mathf.Lerp(Safe(from, f => f.hueShift, to.hueShift), to.hueShift, t));
            SetColorParam(c, "colorFilter", to.colorFilter);
        }

        private void ApplyChromatic(FoundFootageProfile from, FoundFootageProfile to, float t)
        {
            if (!to.chromaticAberrationEnabled) { Disable("ChromaticAberration"); return; }

            var c = EnsureOverride("ChromaticAberration");
            if (c == null) return;

            SetParam(c, "intensity", Mathf.Lerp(Safe(from, f => f.chromaticAberration, to.chromaticAberration), to.chromaticAberration, t));
        }

        private void ApplyLens(FoundFootageProfile from, FoundFootageProfile to, float t)
        {
            if (!to.lensDistortionEnabled) { Disable("LensDistortion"); return; }

            var c = EnsureOverride("LensDistortion");
            if (c == null) return;

            SetParam(c, "intensity", Mathf.Lerp(Safe(from, f => f.lensIntensity, to.lensIntensity), to.lensIntensity, t));
        }

        private void ApplyBloom(FoundFootageProfile from, FoundFootageProfile to, float t)
        {
            if (!to.bloomEnabled) { Disable("Bloom"); return; }

            var c = EnsureOverride("Bloom");
            if (c == null) return;

            SetParam(c, "intensity", Mathf.Lerp(Safe(from, f => f.bloomIntensity, to.bloomIntensity), to.bloomIntensity, t));
            SetParam(c, "threshold", Mathf.Lerp(Safe(from, f => f.bloomThreshold, to.bloomThreshold), to.bloomThreshold, t));
        }

        private void ApplyMotionBlur(FoundFootageProfile from, FoundFootageProfile to, float t)
        {
            if (!to.motionBlurEnabled) { Disable("MotionBlur"); return; }

            var c = EnsureOverride("MotionBlur");
            if (c == null) return;

            SetParam(c, "intensity", Mathf.Lerp(Safe(from, f => f.motionBlurIntensity, to.motionBlurIntensity), to.motionBlurIntensity, t));
        }

        private static float Safe(FoundFootageProfile p, Func<FoundFootageProfile, float> getter, float fallback)
        {
            if (p == null) return fallback;
            try { return getter(p); }
            catch { return fallback; }
        }

        // ------------------------------------------------------------------
        //  Volume override management (reflection-based)
        // ------------------------------------------------------------------

        private static void EnsureBindings()
        {
            if (bindingsReady) return;
            bindingsReady = true;

            // Known URP override type names and their property names
            AddBinding("FilmGrain", "intensity", "response", "type", "texture");
            AddBinding("Vignette", "color", "center", "intensity", "smoothness", "rounded");
            AddBinding("ColorAdjustments", "postExposure", "contrast", "colorFilter", "hueShift", "saturation");
            AddBinding("ChromaticAberration", "intensity");
            AddBinding("LensDistortion", "intensity", "xMultiplier", "yMultiplier", "center", "scale");
            AddBinding("Bloom", "threshold", "intensity", "scatter", "tint", "highQualityFiltering");
            AddBinding("MotionBlur", "intensity", "quality", "clamp");
        }

        private static void AddBinding(string typeName, params string[] parameters)
        {
            var binding = new OverrideBinding { TypeName = typeName };
            foreach (var p in parameters) binding.ParameterMap[p] = p;
            Bindings.Add(binding);
        }

        private static Type FindOverrideType(string shortName)
        {
            // For example, FilmGrain is located in UnityEngine.Rendering.Universal
            Type fallback = null;

            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    foreach (var t in asm.GetTypes())
                    {
                        if (t.Name != shortName || !typeof(VolumeComponent).IsAssignableFrom(t)) continue;

                        if (t.Namespace == "UnityEngine.Rendering.Universal") return t;
                        fallback ??= t;
                    }
                }
                catch { /* Skip assemblies whose types cannot be read */ }
            }
            return fallback;
        }

        private VolumeComponent EnsureOverride(string shortName)
        {
            foreach (var b in Bindings)
            {
                if (b.TypeName != shortName) continue;

                b.Type ??= FindOverrideType(shortName);
                if (b.Type == null) return null;

                if (createdOverrides.TryGetValue(b.Type, out var existing) && existing != null) return existing;

                // VolumeProfile.Add() throws an InvalidOperationException if the component is already in
                // the profile (for example, if the level volume already contains a vignette). Search first.
                if (!volume.profile.TryGet(b.Type, out VolumeComponent comp) || comp == null)
                {
                    comp = volume.profile.Add(b.Type, true);
                    if (comp == null) return null;

                    ownedOverrideTypes.Add(b.Type);
                }

                comp.active = true;
                createdOverrides[b.Type] = comp;
                return comp;
            }
            return null;
        }

        private void Disable(string shortName)
        {
            foreach (var b in Bindings)
            {
                if (b.TypeName != shortName) continue;
                b.Type ??= FindOverrideType(shortName);
                if (b.Type == null) continue;

                if (createdOverrides.TryGetValue(b.Type, out var comp) && comp != null)
                {
                    comp.active = false;
                }
                return;
            }
        }


        private static void ForceOverride(object param)
        {
            var prop = param.GetType().GetProperty("overrideState", BindingFlags.Public | BindingFlags.Instance);
            if (prop != null && prop.CanWrite) prop.SetValue(param, true);
        }

        private static void SetParam(VolumeComponent comp, string name, float value)
        {
            var field = comp.GetType().GetField(name, BindingFlags.Public | BindingFlags.Instance);
            if (field == null) return;

            object param = field.GetValue(comp);
            if (param == null) return;

            var valueField = param.GetType().GetField("m_Value", BindingFlags.NonPublic | BindingFlags.Instance)
                             ?? param.GetType().GetField("value", BindingFlags.Public | BindingFlags.Instance);
            if (valueField == null) return;

            valueField.SetValue(param, value);
            ForceOverride(param);
            field.SetValue(comp, param);
        }

        private static void SetColorParam(VolumeComponent comp, string name, Color value)
        {
            var field = comp.GetType().GetField(name, BindingFlags.Public | BindingFlags.Instance);
            if (field == null) return;

            object param = field.GetValue(comp);
            if (param == null) return;

            var valueField = param.GetType().GetField("m_Value", BindingFlags.NonPublic | BindingFlags.Instance)
                             ?? param.GetType().GetField("value", BindingFlags.Public | BindingFlags.Instance);
            if (valueField == null) return;

            valueField.SetValue(param, value);
            ForceOverride(param);
            field.SetValue(comp, param);
        }

        private static void SetBoolParam(VolumeComponent comp, string name, bool value)
        {
            var field = comp.GetType().GetField(name, BindingFlags.Public | BindingFlags.Instance);
            if (field == null) return;

            object param = field.GetValue(comp);
            if (param == null) return;

            // BoolParameter also uses m_Value
            var valueField = param.GetType().GetField("m_Value", BindingFlags.NonPublic | BindingFlags.Instance);
            if (valueField == null) return;

            if (valueField.FieldType == typeof(bool)) valueField.SetValue(param, value);
            ForceOverride(param);
        }

        private static void SetEnumParam(VolumeComponent comp, string name, string enumValueName)
        {
            var field = comp.GetType().GetField(name, BindingFlags.Public | BindingFlags.Instance);
            if (field == null) return;

            object param = field.GetValue(comp);
            if (param == null) return;

            var valueField = param.GetType().GetField("m_Value", BindingFlags.NonPublic | BindingFlags.Instance);
            if (valueField == null) return;

            ForceOverride(param);
            try { valueField.SetValue(param, Enum.Parse(valueField.FieldType, enumValueName, true)); }
            catch { /* Enum value does not exist in this URP version */ }
        }
    }
}

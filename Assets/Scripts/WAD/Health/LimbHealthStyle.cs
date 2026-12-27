using UnityEngine;

namespace WAD.Combat.UI
{
    /// <summary> Shared colors and thresholds for all limb health widgets. </summary>
    [CreateAssetMenu(fileName = "LimbHealthStyle", menuName = "WAD/UI/Limb Health Style")]
    public class LimbHealthStyle : ScriptableObject
    {
        public Color healthyColor = new Color(0.45f, 0.8f, 0.4f);
        public Color warnColor = new Color(1f, 0.8f, 0.2f);
        public Color lowColor = new Color(1f, 0.45f, 0.2f);
        public Color destroyedColor = new Color(0.9f, 0.2f, 0.15f);
        [Range(0f, 1f)] public float warnThreshold = 0.5f;
        [Range(0f, 1f)] public float lowThreshold = 0.25f;
        [Tooltip("Shown instead of the value format when a limb is destroyed.")]
        public string destroyedText = "DESTROYED";

        public Color Evaluate(float percent, bool destroyed)
        {
            if (destroyed) return destroyedColor;
            if (percent > warnThreshold) return healthyColor;
            return percent > lowThreshold ? warnColor : lowColor;
        }
    }
}

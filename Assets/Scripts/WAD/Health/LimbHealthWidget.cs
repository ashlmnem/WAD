using UnityEngine;
using UnityEngine.UI;
using WAD.Player;

namespace WAD.Combat.UI
{
    /// <summary>
    /// Displays the health of ONE player limb. Put it on any UI object, anywhere
    /// in a canvas, choose the limb and assign whichever elements you want.
    /// </summary>
    public class LimbHealthWidget : MonoBehaviour
    {
        public LimbType limb;
        public LimbHealthStyle style;

        [Header("Texts (all optional)")]
        public Text nameText;
        public string displayName = "Head";
        public Text valueText;
        [Tooltip("{name}, {percent}, {current} and {max} are replaced.")]
        public string valueFormat = "{percent}%";

        [Header("Bar and Tint (optional)")]
        [Tooltip("Stretched child of the bar background. Its right anchor follows the health.")]
        public RectTransform barFill;
        [Tooltip("Graphics that take the health color.")]
        public Graphic[] tintedGraphics = new Graphic[0];

        private LimbHealthSystem system;

        // Called by Unity when the component is added in the Editor.
        private void Reset()
        {
            valueText = GetComponent<Text>();
            valueFormat = "{name}: {percent}%";
        }

        private void OnEnable() => TryBind();

        private void Start() => Refresh();

        private void Update()
        {
            // The player may be spawned after the UI.
            if (system == null) TryBind();
        }

        private void OnDisable()
        {
            if (system == null) return;
            system.OnLimbDamaged -= HandleDamaged;
            system.OnLimbDestroyed -= HandleDestroyed;
            system.OnHealed -= HandleHealed;
            system.OnReset -= Refresh;
            system = null;
        }

        private void TryBind()
        {
            if (system != null) return;

            // Only the player's system: enemies use LimbHealthSystem too.
            var player = FindAnyObjectByType<PlayerHealth>();
            if (player == null || player.limbHealthSystem == null) return;

            system = player.limbHealthSystem;
            system.OnLimbDamaged += HandleDamaged;
            system.OnLimbDestroyed += HandleDestroyed;
            system.OnHealed += HandleHealed;
            system.OnReset += Refresh;
            Refresh();
        }

        private void HandleDamaged(LimbType _, float __) => Refresh();
        private void HandleDestroyed(LimbType _) => Refresh();
        private void HandleHealed(float _) => Refresh();

        public void Refresh()
        {
            if (system == null) return;

            float percent = system.GetLimbHealthPercent(limb);
            bool destroyed = system.IsLimbDestroyed(limb);
            float max = system.GetLimbMaxHealth(limb);

            if (nameText != null) nameText.text = displayName;

            if (valueText != null)
            {
                string format = destroyed && style != null ? style.destroyedText : valueFormat;
                valueText.text = format
                    .Replace("{name}", displayName)
                    .Replace("{percent}", Mathf.CeilToInt(percent * 100f).ToString())
                    .Replace("{current}", Mathf.CeilToInt(percent * max).ToString())
                    .Replace("{max}", Mathf.CeilToInt(max).ToString());
            }

            if (barFill != null) barFill.anchorMax = new Vector2(percent, barFill.anchorMax.y);

            if (style == null) return;
            Color color = style.Evaluate(percent, destroyed);
            foreach (var graphic in tintedGraphics)
            {
                if (graphic != null) graphic.color = color;
            }
        }
    }
}

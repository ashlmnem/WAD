using UnityEngine;

namespace WAD.UI
{
    /// <summary>
    /// Generic show/hide control for a panel. Attach it to any object
    /// (for example, the button itself or a menu root), assign "Target Panel",
    /// and call "TogglePanel()" through OnClick().
    /// </summary>
    public class PanelToggle : MonoBehaviour
    {
        public GameObject targetPanel;
        public bool startHidden = true;

        private void Start()
        {
            if (targetPanel != null && startHidden)
            {
                targetPanel.SetActive(false);
            }
        }

        public void TogglePanel()
        {
            if (targetPanel == null) return;
            targetPanel.SetActive(!targetPanel.activeSelf);
        }

        public void ShowPanel()
        {
            if (targetPanel != null) targetPanel.SetActive(true);
        }

        public void HidePanel()
        {
            if (targetPanel != null) targetPanel.SetActive(false);
        }
    }
}

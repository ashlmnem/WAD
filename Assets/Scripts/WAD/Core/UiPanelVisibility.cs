using UnityEngine;

namespace WAD.Core
{
    /// <summary>
    /// Shows/hides UI panels without disabling itself in the process.
    ///
    /// Previous problem: Several UI scripts lived on the exact panel they were showing/hiding
    /// (e.g. InventoryUIController on "InventoryPanel", WeaponInspectUI on "WeaponInspectUI").
    /// GameObject.SetActive(false) also disabled the script, so it could never re-enable its panel.
    /// Worse: WeaponInspectUI's automatic panel search climbed to the root and disabled the ENTIRE
    /// canvas (HUD, crosshair, magazine display, inventory).
    ///
    /// Rules:
    /// - A root canvas is never hidden.
    /// - If the owner is inside the panel, the panel stays active and is made
    ///   invisible through CanvasGroup (alpha 0, no raycasts).
    /// - Otherwise, SetActive is used normally.
    /// </summary>
    public static class UiPanelVisibility
    {
        public static bool IsRootCanvas(GameObject go)
        {
            if (go == null) return false;
            var canvas = go.GetComponent<Canvas>();
            return canvas != null && canvas.isRootCanvas;
        }

        public static void Set(GameObject panel, bool visible, Component owner)
        {
            if (panel == null) return;

            if (IsRootCanvas(panel))
            {
                Debug.LogWarning($"[UiPanelVisibility] '{panel.name}' ist ein Root-Canvas und wird nie aus-/eingeblendet " +
                                 "(sonst verschwindet das komplette HUD). Bitte ein eigenes Panel zuweisen.", owner);
                return;
            }

            bool hostsOwner = owner != null && owner.transform.IsChildOf(panel.transform);

            if (hostsOwner)
            {
                if (!panel.activeSelf) panel.SetActive(true);

                var group = panel.GetComponent<CanvasGroup>();
                if (group == null) group = panel.AddComponent<CanvasGroup>();

                float alpha = visible ? 1f : 0f;
                if (!Mathf.Approximately(group.alpha, alpha)) group.alpha = alpha;
                if (group.interactable != visible) group.interactable = visible;
                if (group.blocksRaycasts != visible) group.blocksRaycasts = visible;
                return;
            }

            if (panel.activeSelf != visible) panel.SetActive(visible);
        }
    }
}

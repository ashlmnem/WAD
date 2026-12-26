using UnityEngine;

namespace WAD.Player
{
    /// <summary>
    /// Central control gate: every UI that takes over player control (inventory,
    /// Taskmaster dialog, etc.) must register here. As soon as one such UI is open,
    /// ALL camera, lean, and weapon animations freeze so the camera cannot
    /// "float" or drift while the player reads the menu and the cursor is free.
    ///
    /// Previously, scripts were checked individually (inventory only, Taskmaster
    /// only, camera animation only), allowing components such as PlayerLean or
    /// weapon sway to continue while the camera drifted. Now every participating
    /// component checks the same static flag for a consistent stop across all UI.
    /// </summary>
    public static class PlayerControlGate
    {
        private static int uiOpenCounter;

        /// <summary> Increments the counter when a UI control lock opens. </summary>
        public static void Push()
        {
            uiOpenCounter = Mathf.Max(0, uiOpenCounter + 1);
        }

        /// <summary> Decrements the counter when a UI control lock closes. </summary>
        public static void Pop()
        {
            uiOpenCounter = Mathf.Max(0, uiOpenCounter - 1);
        }

        /// <summary> True while at least one UI blocks player control. </summary>
        public static bool IsBlocked => uiOpenCounter > 0 || WAD.Inventory.UI.InventoryUIController.IsOpen
                                                                 || WAD.Taskmaster.TaskmasterUI.AnyOpen;
    }
}
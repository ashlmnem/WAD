using UnityEngine;

namespace WAD.Player
{
    /// <summary>
    /// Zentraler Schalter: Jede UI, die die Spielkontrolle uebernimmt (Inventar,
    /// Taskmaster-Dialog, ...), muss sich hier eintragen. Sobald also irgendeine
    /// solche UI offen ist, erfrieren ALLE Kamera-/Lean-/Waffen-Animationen - die
    /// Kamera kann nicht mehr "schweben"/driften, waehrend der Spieler im Menue
    /// liest und der Cursor frei ist.
    ///
    /// Frueher wurden die skripte einzeln abgefragt (nur Inventar, nur
    /// Taskmaster, nur CameraAnimation...); dadurch liefen einzelne Komponenten
    /// (z.B. PlayerLean an der LeanPivot, oder der Waffen-Sway) unbehelligt
    /// weiter und die Kamera driftete. Jetzt pruefen alle Beteiligten DAS SELBE
    /// statische Flag - ein dichter, konsistenter Stopp in jeder UI.
    /// </summary>
    public static class PlayerControlGate
    {
        private static int uiOpenCounter;

        /// <summary> Erhoeht den Zaehler, wenn eine UI-Sperre oeffnet. </summary>
        public static void Push()
        {
            uiOpenCounter = Mathf.Max(0, uiOpenCounter + 1);
        }

        /// <summary> Verringert den Zaehler, wenn eine UI-Sperre schliesst. </summary>
        public static void Pop()
        {
            uiOpenCounter = Mathf.Max(0, uiOpenCounter - 1);
        }

        /// <summary> True, solange mindestens eine UI die Spielkontrolle sperrt. </summary>
        public static bool IsBlocked => uiOpenCounter > 0 || WAD.Inventory.UI.InventoryUIController.IsOpen
                                                                 || WAD.Taskmaster.TaskmasterUI.AnyOpen;
    }
}
using UnityEngine;

namespace Cheats
{
    public class CheatManager : MonoBehaviour
    {
        public bool are_cheats_enabled_by_default;
        public static bool cheats_enabled;

        void Awake()
        {
            // IMPORTANT: EnableCheats()/DisableCheats() must also exist in the player build.
            // They were previously entirely inside '#if UNITY_EDITOR', which prevented
            // this Awake method from compiling in a build (CS0103).
            if (are_cheats_enabled_by_default)
            {
                EnableCheats();
            }
            else
            {
                DisableCheats();
            }
        }

        public void EnableCheats()
        {
            cheats_enabled = true;
            PrintToLogs();
        }

        public void DisableCheats()
        {
            cheats_enabled = false;
            PrintToLogs();
        }

        public void PrintToLogs()
        {
            Debug.Log($"cheats are {(cheats_enabled ? "enabled" : "disabled")} now");
        }

#if UNITY_EDITOR
        // Inspector buttons (see ButtonEditor.cs) are available only in the Editor.
        [EditorButton("Enable")]
        private void EnableCheatsButton() => EnableCheats();

        [EditorButton("Disable")]
        private void DisableCheatsButton() => DisableCheats();
#endif
    }
}

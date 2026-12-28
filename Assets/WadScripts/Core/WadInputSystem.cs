using UnityEngine;
using UnityEngine.InputSystem;

namespace WAD.UI
{
    public class WadInputSystem : MonoBehaviour
    {
        #region Configurations
        public static WadInputSystem Instance { get; private set; }

        [Header("Required Actions")]
        public InputActionReference action_cheat_magazine_reference;
        public InputActionReference fire_btn_reference;
        public InputActionReference aim_btn_reference;
        public InputActionReference reload_btn_reference;
        public InputActionReference inspect_btn_reference;
        public InputActionReference jump_btn_reference;

        #endregion Configurations



        #region Initialization

        // TODO
        // private void Start()
        // {
            // TODO Load Input Binds
        // }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        #endregion Initialization



        #region Functions



        #endregion Functions
    }
}
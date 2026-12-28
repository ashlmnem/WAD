using UnityEngine;
using UnityEngine.Audio;

namespace WAD.UI
{
    public class WadSoundController : MonoBehaviour
    {
        #region Configurations
        public static WadSoundController Instance { get; private set; }

        [Header("Required Master Mixer")]
        public AudioMixer MasterMixer;

        #endregion Configurations



        #region Initialization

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
        
        private void Start()
        {
            LoadAndSetMasterVolume();
        }

        #endregion Initialization



        #region Functions

        public void LoadAndSetMasterVolume()
        {
            // load
            float log_value = WadSaveSystem.Instance.saveData.master_volume;
            
            // set to scene
            MasterMixer.SetFloat("masterVol", log_value);
        }

        public void SetMasterVolume(float lin_value)
        {
            // calc
            float log_value = Mathf.Log10(lin_value) * 20;

            // set to scene
            MasterMixer.SetFloat("masterVol", log_value);

            // set to save
            WadSaveSystem.Instance.saveData.master_volume = log_value;
        }

        #endregion Functions
    }
}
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
            float log_value = WadSaveSystem.Instance.saveData.master_volume;
            OnMasterVolumeSaveLoaded(log_value);
        }

        #endregion Initialization



        #region Functions

        public void OnMasterVolumeSliderValueChanged(float value)
        {
            float log_value = Mathf.Log10(value) * 20;
            MasterMixer.SetFloat("masterVol", log_value);
            WadSaveSystem.Instance.saveData.master_volume = log_value;
        }

        public void OnMasterVolumeSaveLoaded(float value)
        {
            float log_value = Mathf.Log10(value) * 20;
            MasterMixer.SetFloat("masterVol", log_value);
            WadSaveSystem.Instance.saveData.master_volume = log_value;
        }

        #endregion Functions
    }
}
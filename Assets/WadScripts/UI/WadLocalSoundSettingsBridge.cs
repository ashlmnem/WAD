using UnityEngine;
using UnityEngine.UI;

namespace WAD.UI
{
    public class WadLocalSoundSettingsBridge : MonoBehaviour
    {
        #region Configurations

        public Slider master_sound_slider;

        #endregion Configurations



        #region Initialization

        private void Start()
        {
            float log_value = WadSaveSystem.Instance.saveData.master_volume;
            OnMasterVolumeSaveLoaded(log_value);
        }

        #endregion Initialization




        #region Functions

        public void OnMasterVolumeSaveLoaded(float log_value)
        {
            float value = Mathf.Pow(10, log_value / 20);
            master_sound_slider.value = value;
        }

        #endregion Functions




        #region Button Functions

        public void OnMasterVolumeSliderValueChanged()
        {
            if (WadSoundController.Instance != null)
                WadSoundController.Instance.OnMasterVolumeSliderValueChanged(master_sound_slider.value);
        }

        #endregion Button Functions
    }
}
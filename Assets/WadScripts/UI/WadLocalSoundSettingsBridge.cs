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
            LoadAndSetMasterVolume();
        }

        #endregion Initialization



        #region Functions

        public void LoadAndSetMasterVolume()
        {
            float log_value = WadSaveSystem.Instance.saveData.master_volume;

            float value = Mathf.Pow(10, log_value / 20);
            master_sound_slider.SetValueWithoutNotify(value);
        }

        #endregion Functions



        #region Button Functions

        public void OnMasterVolumeSliderValueChanged()
        {
            WadSoundController.Instance.SetMasterVolume(master_sound_slider.value);
        }

        #endregion Button Functions
    }
}
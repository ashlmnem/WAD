using UnityEngine;
using UnityEngine.UI;

namespace WAD.UI
{
    public class WadLocalSoundSettingsBridge : MonoBehaviour
    {
        #region Configurations

        public Slider master_sound_slider;

        #endregion Configurations



        #region Button Functions

        public void OnMasterVolumeSliderValueChanged()
        {
            if (WadSoundController.Instance != null)
                WadSoundController.Instance.OnMasterVolumeSliderValueChanged(master_sound_slider.value);
        }

        #endregion Button Functions
    }
}
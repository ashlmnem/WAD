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



        #region initialization

        // TODO
        // private void Start()
        // {
            // TODO Load Sound Params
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

        #endregion initialization



        #region Functions

        public void OnMasterVolumeSliderValueChanged(float value)
        {
            MasterMixer.SetFloat("masterVol", Mathf.Log10(value) * 20);
        }

        #endregion Functions
    }
}
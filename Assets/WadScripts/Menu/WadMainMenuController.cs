using UnityEngine;
using UnityEngine.SceneManagement;

namespace WAD.UI
{
    public class WadMainMenuController : MonoBehaviour
    {
        #region Configurations

        [Header("Scene Names (exactly as in Build Settings)")]
        public string firstLevelSceneName = "SampleScene";
        public string shootingRangeSceneName = "ShootingRange";
        public AudioClip menuMusic;

        [Header("Loadout Menu Panel")]
        public GameObject loadoutMenuPanel;

        [Header("Continue Availability")]
        private const string SaveExistsKey = "WAD_SaveExists";

        #endregion Configurations



        #region initialization

        // Uses Cursor
        // Uses Audio.MusicManager -> PlayTrack
        private void Start()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (Audio.MusicManager.Instance != null)
            {
                Audio.MusicManager.Instance.PlayTrack(menuMusic, loop: true);
            }
        }

        #endregion initialization



        #region Functions

        // Uses PlayerPrefs -> GetInt
        public bool HasSaveGame => PlayerPrefs.GetInt(SaveExistsKey, 0) == 1;

        private void LoadFirstLevel()
        {
            TryLoadScene(firstLevelSceneName);
        }

        // Uses SceneManager -> LoadScene
        private bool TryLoadScene(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName))
            {
                Debug.LogError("[MainMenuController] No scene name configured.");
                return false;
            }

            if (!Application.CanStreamedLevelBeLoaded(sceneName))
            {
                Debug.LogError($"[MainMenuController] Scene '{sceneName}' cannot be loaded - " +
                               "add it in File > Build Settings and enter the exact name here.");
                return false;
            }

            SceneManager.LoadScene(sceneName);
            return true;
        }
        
        #endregion Functions



        #region Button Functions

        public void OnToggleLoadoutMenuClicked()
        {
            if (loadoutMenuPanel == null) return;
            loadoutMenuPanel.SetActive(!loadoutMenuPanel.activeSelf);
        }

        // Uses Core.RunStateManager -> BeginNewRun
        // Uses PlayerPrefs -> SetInt, Save
        public void OnNewGameClicked()
        {
            if (Core.RunStateManager.Instance != null)
                Core.RunStateManager.Instance.BeginNewRun();

            PlayerPrefs.SetInt(SaveExistsKey, 1);
            PlayerPrefs.Save();
            LoadFirstLevel();
        }

        public void OnContinueClicked()
        {
            if (!HasSaveGame) return;

            LoadFirstLevel();
        }

        public void OnShootingRangeClicked()
        {
            if (!TryLoadScene(shootingRangeSceneName)) return;
        }

        public void OnQuitClicked()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        #endregion Button Functions
    }
}
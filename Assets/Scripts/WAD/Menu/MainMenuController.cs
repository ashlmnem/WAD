using UnityEngine;
using UnityEngine.SceneManagement;

namespace WAD.UI
{
    /// <summary>
    /// Controls the main menu. Attach it to an empty GameObject in the
    /// main-menu scene and link buttons through OnClick() in the Inspector.
    /// </summary>
    public class MainMenuController : MonoBehaviour
    {
        [Header("Szenen-Namen (exakt wie in Build Settings)")]
        public string firstLevelSceneName = "SampleScene";
        public string shootingRangeSceneName = "ShootingRange";
        public AudioClip menuMusic;

        [Header("Loadout-Menue-Panel")]
        public GameObject loadoutMenuPanel;

        private void Start()
        {
            // Undo cursor locking from the level/shooting range (FirstPersonCameraLook);
            // otherwise, the lock state survives the scene change.
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (WAD.Audio.MusicManager.Instance != null)
            {
                WAD.Audio.MusicManager.Instance.PlayTrack(menuMusic, loop: true);
            }
        }

        [Header("Continue-Verfuegbarkeit")]
        private const string SaveExistsKey = "WAD_SaveExists";

        public bool HasSaveGame => PlayerPrefs.GetInt(SaveExistsKey, 0) == 1;

        public void OnNewGameClicked()
        {
            // New run: explicitly reset the persistent run state.
            // RunStateManager survives scene changes (DontDestroyOnLoad); otherwise,
            // a new run would inherit the previous run's flags, fuel, and kill counter.
            WAD.Core.RunStateManager.Instance?.BeginNewRun();

            PlayerPrefs.SetInt(SaveExistsKey, 1);
            PlayerPrefs.Save();
            LoadFirstLevel();
        }

        public void OnContinueClicked()
        {
            if (!HasSaveGame) return;

            // TODO: once a real save system exists (stash contents,
            // highest level index reached), load the saved state here
            // instead of always starting at level 1.
            LoadFirstLevel();
        }

        public void OnQuitClicked()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public void OnShootingRangeClicked()
        {
            if (!TryLoadScene(shootingRangeSceneName)) return;
        }

        /// <summary>
        /// Loads the first level scene. It previously used "Level1_TheStorm",
        /// but that scene does not exist in the project or Build Settings, causing
        /// "New Game" and "Continue" to throw exceptions. It now also checks whether
        /// the scene is actually loadable.
        /// </summary>
        private void LoadFirstLevel()
        {
            TryLoadScene(firstLevelSceneName);
        }

        private bool TryLoadScene(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName))
            {
                Debug.LogError("[MainMenuController] Kein Szenenname konfiguriert.");
                return false;
            }

            if (!Application.CanStreamedLevelBeLoaded(sceneName))
            {
                Debug.LogError($"[MainMenuController] Szene '{sceneName}' ist nicht ladbar - " +
                               "bitte in File > Build Settings aufnehmen und den Namen hier exakt eintragen.");
                return false;
            }

            SceneManager.LoadScene(sceneName);
            return true;
        }

        public void ToggleLoadoutMenu()
        {
            if (loadoutMenuPanel == null) return;
            loadoutMenuPanel.SetActive(!loadoutMenuPanel.activeSelf);
        }
    }
}
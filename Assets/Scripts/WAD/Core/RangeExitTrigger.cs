using UnityEngine;
using UnityEngine.SceneManagement;

namespace WAD.ShootingRange
{
    /// <summary>
    /// Trigger collider at the exit of the shooting range - returns to the main menu.
    /// Alternatively, link a simple UI button to
    /// SceneManager.LoadScene("MainMenu") instead.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class RangeExitTrigger : MonoBehaviour
    {
        public string mainMenuSceneName = "MainMenu";

        private void OnTriggerEnter(Collider other)
        {
            if (!other.CompareTag("Player")) return;
            SceneManager.LoadScene(mainMenuSceneName);
        }
    }
}

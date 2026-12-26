using UnityEngine;
using UnityEngine.Playables;

namespace WAD.Cutscenes
{
    /// <summary>
    /// Third outro trigger for Level 1. Called through Trigger()
    /// (for example, by a UnityEvent or another script).
    /// The file name and class name must match.
    /// </summary>
    public class FirstLevelThirdExitTrigger : MonoBehaviour
    {
        public PlayableDirector playable_director;

        private bool hasTriggered;

        public void Trigger()
        {
            if (hasTriggered) return;

            if (playable_director == null)
            {
                Debug.LogWarning($"[{nameof(FirstLevelThirdExitTrigger)}:{gameObject.name}] 'Playable Director' ist nicht zugewiesen.");
                return;
            }

            hasTriggered = true;
            playable_director.Play();
        }
    }
}

using UnityEngine;
using UnityEngine.Playables;
using WAD.Player;

namespace WAD.Cutscenes
{
    /// <summary>
    /// Attached to a trigger collider in the world. Starts a timeline cutscene
    /// (PlayableDirector) when the player enters and can optionally disable
    /// movement/camera controls while it plays.
    ///
    /// Setup: object with a Box Collider (IsTrigger = true) and this script;
    /// director = the PlayableDirector for your timeline.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class CutsceneTrigger : MonoBehaviour
    {
        [Header("Referenzen")]
        public PlayableDirector director;
        public TarkovMovementController movementController;
        public FirstPersonCameraLook cameraLook;

        [Header("Einstellungen")]
        public bool triggerOnlyOnce = true;
        public bool lockPlayerDuringCutscene = true;

        private bool hasTriggered;

        private void OnTriggerEnter(Collider other)
        {
            if (hasTriggered && triggerOnlyOnce) return;
            if (!other.CompareTag("Player")) return; // Player object needs the "Player" tag

            hasTriggered = true;
            PlayCutscene();
        }

        private void PlayCutscene()
        {
            if (director == null) return;

            if (lockPlayerDuringCutscene)
            {
                if (movementController != null) movementController.enabled = false;
                if (cameraLook != null) cameraLook.enabled = false;
            }

            director.stopped += OnCutsceneFinished;
            director.Play();
        }

        private void OnCutsceneFinished(PlayableDirector finishedDirector)
        {
            director.stopped -= OnCutsceneFinished;

            if (lockPlayerDuringCutscene)
            {
                if (movementController != null) movementController.enabled = true;
                if (cameraLook != null) cameraLook.enabled = true;
            }
        }
    }
}

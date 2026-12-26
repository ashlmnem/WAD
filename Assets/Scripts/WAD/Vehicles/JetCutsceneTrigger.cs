using UnityEngine;

namespace WAD.Vehicles
{
    /// <summary>
    /// Triggers the starting cutscene when the player boards a jet for the
    /// first time (the "first flight" moment).
    ///
    /// Attach this to the same object as JetController and assign a cutscene.
    /// No code changes are needed to replace the cutscene.
    /// </summary>
    public class JetCutsceneTrigger : MonoBehaviour
    {
        [Header("Cutscenes")]
        [Tooltip("Wird abgespielt, wenn dieser Jet das ERSTE Mal bestiegen wird")]
        public WAD.Cutscenes.CutsceneSequence firstBoardingCutscene;
        [Tooltip("Wird bei jedem weiteren Einsteigen abgespielt (kann leer bleiben)")]
        public WAD.Cutscenes.CutsceneSequence subsequentBoardingCutscene;
        [Tooltip("Wird abgespielt, sobald der Jet vollstaendig repariert ist")]
        public WAD.Cutscenes.CutsceneSequence repairedCutscene;

        [Header("Referenzen")]
        [Tooltip("Leer = automatisch in der Szene gesucht")]
        public WAD.Cutscenes.CutscenePlayer cutscenePlayer;
        public JetRepairSystem repairSystem;

        [Header("Verhalten")]
        [Tooltip("Nur einmal pro Spielsitzung abspielen")]
        public bool oncePerSession = true;
        [Tooltip("Erst nach der Cutscene das Steuer uebergeben (Spieler kann waehrend der Cutscene nicht fliegen)")]
        public bool delayControlUntilCutsceneDone = false;

        private static bool firstBoardingPlayedThisSession;
        private bool repairedCutscenePlayed;
        private JetController jetController;
        private WAD.Levels.BrokenJetRepair brokenJetRepair;
        private System.Action<WAD.Cutscenes.CutsceneSequence> cutsceneFinishedHandler;
        private bool controlHandlerSubscribed;

        private void Awake()
        {
            jetController = ResolveJetController();
            Transform repairScope = transform.parent != null ? transform.parent : transform;
            if (repairSystem == null) repairSystem = repairScope.GetComponentInChildren<JetRepairSystem>(true);

            brokenJetRepair = GetComponent<WAD.Levels.BrokenJetRepair>();
            if (brokenJetRepair == null && transform.parent != null)
                brokenJetRepair = transform.parent.GetComponentInParent<WAD.Levels.BrokenJetRepair>();
        }

        private void OnEnable()
        {
            if (jetController == null) jetController = ResolveJetController();
            if (jetController != null) jetController.OnPilotEntered += HandlePilotEntered;

            if (repairSystem != null) repairSystem.OnRepaired += HandleRepaired;
            if (brokenJetRepair != null) brokenJetRepair.OnRepaired += HandleRepaired;
        }

        private void OnDisable()
        {
            if (jetController != null) jetController.OnPilotEntered -= HandlePilotEntered;

            if (repairSystem != null) repairSystem.OnRepaired -= HandleRepaired;
            if (brokenJetRepair != null) brokenJetRepair.OnRepaired -= HandleRepaired;
        }

        private JetController ResolveJetController()
        {
            if (transform.parent != null)
            {
                JetController parentController = transform.parent.GetComponentInParent<JetController>();
                if (parentController != null) return parentController;
            }

            return GetComponent<JetController>();
        }

        private void HandlePilotEntered(JetController jet)
        {
            var sequence = ResolveBoardingSequence();
            if (sequence == null) return;

            Play(sequence, delayControl: delayControlUntilCutsceneDone);
            if (oncePerSession) firstBoardingPlayedThisSession = true;
        }

        private WAD.Cutscenes.CutsceneSequence ResolveBoardingSequence()
        {
            bool firstTime = !firstBoardingPlayedThisSession;

            if (firstTime && firstBoardingCutscene != null) return firstBoardingCutscene;
            if (!firstTime && subsequentBoardingCutscene != null) return subsequentBoardingCutscene;
            if (subsequentBoardingCutscene == null && firstTime) return null;

            return null;
        }

        private void HandleRepaired()
        {
            if (repairedCutscenePlayed || repairedCutscene == null) return;
            repairedCutscenePlayed = true;
            Play(repairedCutscene);
        }

        private void Play(WAD.Cutscenes.CutsceneSequence sequence, bool delayControl = false)
        {
            if (cutscenePlayer == null) cutscenePlayer = FindFirstObjectByType<WAD.Cutscenes.CutscenePlayer>();

            if (cutscenePlayer == null)
            {
                Debug.LogWarning($"[JetCutsceneTrigger:{name}] Cutscene '{sequence.displayName}' ist gesetzt, " +
                                 "aber es gibt keinen CutscenePlayer in der Szene.");
                return;
            }

            if (delayControl)
            {
                // The delayControlUntilCutsceneDone field promises that control
                // will only be restored AFTER the cutscene; that behavior was previously dead code.
                if (jetController != null) jetController.controlLocked = true;

                if (cutsceneFinishedHandler == null)
                {
                    cutsceneFinishedHandler = _ =>
                    {
                        if (jetController != null) jetController.controlLocked = false;
                    };
                }
                // Attach only once: the pilot can exit and board again, while
                // a second += would subscribe the same handler twice.
                if (!controlHandlerSubscribed)
                {
                    cutscenePlayer.OnCutsceneFinished += cutsceneFinishedHandler;
                    controlHandlerSubscribed = true;
                }
            }

            cutscenePlayer.Play(sequence);
        }

        private void OnDestroy()
        {
            if (cutsceneFinishedHandler != null && cutscenePlayer != null)
            {
                cutscenePlayer.OnCutsceneFinished -= cutsceneFinishedHandler;
                cutsceneFinishedHandler = null;
                controlHandlerSubscribed = false;
            }
        }
    }
}

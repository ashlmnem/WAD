using UnityEngine;

namespace WAD.Vehicles
{
    /// <summary>
    /// Loest die Startsequenz-Cutscene aus, wenn der Spieler einen Jet zum
    /// ersten Mal besteigt (der "erste Flug"-Moment).
    ///
    /// Auf dasselbe Objekt wie JetController legen und eine Cutscene zuweisen.
    /// Es sind keine Code-Aenderungen noetig, um die Cutscene zu ersetzen.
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
                // Das Feld 'delayControlUntilCutsceneDone' verspricht, dass das Steuer
                // erst NACH der Cutscene uebergeben wird - das war vorher tote Code.
                if (jetController != null) jetController.controlLocked = true;

                if (cutsceneFinishedHandler == null)
                {
                    cutsceneFinishedHandler = _ =>
                    {
                        if (jetController != null) jetController.controlLocked = false;
                    };
                }
                // Nur einmal anhaengen: Der Pilot kann aussteigen und neu einsteigen -
                // ein zweites += wuerde denselben Handler doppelt abonnieren.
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

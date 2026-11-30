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
    [RequireComponent(typeof(JetController))]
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
        private System.Action<WAD.Cutscenes.CutsceneSequence> cutsceneFinishedHandler;
        private bool controlHandlerSubscribed;

        private void Awake()
        {
            if (repairSystem == null) repairSystem = GetComponent<JetRepairSystem>();
        }

        private void OnEnable()
        {
            var controller = GetComponent<JetController>();
            if (controller != null) controller.OnPilotEntered += HandlePilotEntered;

            if (repairSystem != null) repairSystem.OnRepaired += HandleRepaired;
        }

        private void OnDisable()
        {
            var controller = GetComponent<JetController>();
            if (controller != null) controller.OnPilotEntered -= HandlePilotEntered;

            if (repairSystem != null) repairSystem.OnRepaired -= HandleRepaired;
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
                var jet = GetComponent<JetController>();
                if (jet != null) jet.controlLocked = true;

                if (cutsceneFinishedHandler == null)
                {
                    cutsceneFinishedHandler = _ =>
                    {
                        var j = GetComponent<JetController>();
                        if (j != null) j.controlLocked = false;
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

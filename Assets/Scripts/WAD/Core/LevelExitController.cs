using System.Collections.Generic;
using UnityEngine;

namespace WAD.Core
{
    /// <summary>
    /// One instance exists in each level scene. It knows all exit conditions
    /// for this level (from LevelSO) and checks them continuously. As soon as
    /// one is satisfied, it automatically triggers the level transition.
    ///
    /// Specifically for Level 1: 2 actively checked exits (distance, altitude)
    /// + 1 exit triggered by Entity-001srp (see EntityUseExit + Entity001srp.cs).
    /// </summary>
    public class LevelExitController : MonoBehaviour
    {
        [Header("Referenzen")]
        public LevelSO levelData;
        public Transform player;
        [Tooltip("Spielt die Outro-Cutscene eines Exits. Leer = automatisch gesucht.")]
        public WAD.Cutscenes.CutscenePlayer cutscenePlayer;

        [Header("Intro")]
        [Tooltip("Wird beim Levelstart abgespielt, bevor die Exits aktiv werden (kann leer bleiben)")]
        public WAD.Cutscenes.CutsceneSequence introCutscene;

        [Header("Szenenwechsel")]
        [Tooltip("Szene, die nach einem erfolgreichen Exit geladen wird. Leer = kein Wechsel (nur Run-State).")]
        public string nextSceneName = "";
        [Tooltip("Diese Szene laden, wenn der Exit 'returnsToHideout' ist. Leer = Hauptmenue.")]
        public string hideoutSceneName = "MainMenu";

        /// <summary>
        /// Tracks which exits have already fired in THIS level.
        /// Previously, this was a single global bool, so the first triggered exit
        /// permanently disabled all other exits in the level.
        /// </summary>
        private readonly HashSet<ExitCondition> firedExits = new HashSet<ExitCondition>();

        private bool introDone;
        private bool transitionRunning;

        private void Awake()
        {
            if (cutscenePlayer == null) cutscenePlayer = FindFirstObjectByType<WAD.Cutscenes.CutscenePlayer>();
        }

        private void Start()
        {
            ResetExitStates();
            StartCoroutine(PlayIntroThenArm());
        }

        /// <summary>
        /// Plays the intro cutscene and only then arms the exits; otherwise,
        /// an exit could fire during the cutscene.
        /// </summary>
        private System.Collections.IEnumerator PlayIntroThenArm()
        {
            if (introCutscene != null && cutscenePlayer != null)
            {
                cutscenePlayer.Play(introCutscene);

                // Wait until the cutscene finishes
                while (cutscenePlayer.IsPlaying) yield return null;
            }

            introDone = true;
        }

        /// <summary>
        /// Resets the runtime state of all exits. This is necessary because
        /// the conditions are ScriptableObjects and Unity persists their fields
        /// across Play sessions in the Editor.
        /// </summary>
        private void ResetExitStates()
        {
            firedExits.Clear();
            transitionRunning = false;
            introDone = introCutscene == null || cutscenePlayer == null;

            if (levelData == null) return;

            foreach (var exit in levelData.exits)
            {
                exit?.ResetState();
            }
        }

        private void Update()
        {
            if (levelData == null || player == null) return;
            if (!introDone || transitionRunning) return;

            foreach (var exit in levelData.exits)
            {
                if (exit == null) continue;
                if (exit.HasTriggered || firedExits.Contains(exit)) continue;
                CheckExit(exit);
            }
        }

        private void CheckExit(ExitCondition exit)
        {
            switch (exit)
            {
                case DistanceFromSpawnExit distanceExit:
                    if (distanceExit.CheckDistance(player.position))
                        TriggerExit(exit);
                    break;

                case AltitudeExit altitudeExit:
                    if (altitudeExit.CheckAltitude(player.position))
                        TriggerExit(exit);
                    break;

                case TimeBasedExit timeExit:
                    timeExit.Tick(Time.deltaTime);
                    if (timeExit.IsSatisfied(RunStateManager.Instance))
                        TriggerExit(exit);
                    break;

                case FlagCheckExit flagExit:
                    flagExit.Tick(Time.deltaTime);
                    if (flagExit.IsSatisfied(RunStateManager.Instance))
                        TriggerExit(exit);
                    break;

                case EntityUseExit entityExit:
                    if (entityExit.IsSatisfied(RunStateManager.Instance))
                        TriggerExit(exit);
                    break;

                case KillCountExit killExit:
                    if (killExit.IsSatisfied(RunStateManager.Instance))
                        TriggerExit(exit);
                    break;

                // ChanceBasedExit is NOT checked automatically here; it is
                // triggered manually by the interaction (e.g. "Russian Roulette" trigger script).
            }
        }

        private void TriggerExit(ExitCondition exit)
        {
            if (exit == null || firedExits.Contains(exit) || exit.HasTriggered) return;
            firedExits.Add(exit);

            Debug.Log($"[LevelExit] Exit ausgeloest: {exit.exitLabel}");
            StartCoroutine(RunExitSequence(exit));
        }

        /// <summary>
        /// Executes the exit: first the outro cutscene (if set), then
        /// the run state, and finally - if configured - the scene transition.
        /// Previously, the scene transition was only a TODO and nothing happened.
        /// </summary>
        private System.Collections.IEnumerator RunExitSequence(ExitCondition exit)
        {
            transitionRunning = true;

            if (exit.outroCutscene != null)
            {
                if (cutscenePlayer == null) cutscenePlayer = FindFirstObjectByType<WAD.Cutscenes.CutscenePlayer>();

                if (cutscenePlayer != null)
                {
                    cutscenePlayer.Play(exit.outroCutscene);
                    while (cutscenePlayer.IsPlaying) yield return null;
                }
                else
                {
                    Debug.LogWarning($"[LevelExit] Exit '{exit.exitLabel}' hat eine Outro-Cutscene, aber es gibt keinen CutscenePlayer in der Szene.");
                }
            }

            exit.OnTriggered(RunStateManager.Instance);

            // Change scenes only when explicitly configured
            string target = exit.returnsToHideout ? hideoutSceneName : nextSceneName;

            if (!string.IsNullOrEmpty(target))
            {
                if (Application.CanStreamedLevelBeLoaded(target))
                {
                    UnityEngine.SceneManagement.SceneManager.LoadScene(target);
                    yield break; // Scene change ends this coroutine
                }

                Debug.LogError($"[LevelExit] Szene '{target}' ist nicht ladbar - bitte in File > Build Settings aufnehmen. " +
                               $"Exit '{exit.exitLabel}' wirkt daher nur auf den Run-State.");
            }

            transitionRunning = false;
        }
    }
}
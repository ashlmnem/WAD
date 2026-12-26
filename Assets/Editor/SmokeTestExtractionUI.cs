using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEngine.UI;
using WAD.Core;

namespace WAD.EditorTools
{
    /// <summary>
    /// Runtime smoke test in play mode (batch mode): loads SampleScene, invokes
    /// extraction decisions, and checks panel construction, run pausing,
    /// "Explore further" and "Extract" paths (including scene changes,
    /// run-state reset, and cursor). Start with:
    ///   Unity.exe -quit -batchmode -nographics -projectPath . -executeMethod WAD.EditorTools.SmokeTestExtractionUI.Run
    /// </summary>
    public static class SmokeTestExtractionUI
    {
        static List<string> failures = new List<string>();
        static int frame;                 // independent frame counter (Time.frameCount freezes at timeScale 0)
        static int step;
        static int updatesInScene;
        static string pendingScene;
        static bool sceneLoadPending;
        static CursorLockMode cursorBeforePause;

        static void Fail(string message)
        {
            failures.Add(message);
            Debug.Log("[SMOKE-FAIL] " + message);
        }

        static void Pass(string message)
        {
            Debug.Log("[SMOKE-PASS] " + message);
        }

        [MenuItem("WAD/Smoke Test: Extraction Decision UI (Play Mode)")]
        public static void Run()
        {
            failures.Clear();
            frame = 0;
            step = 0;
            EditorApplication.update += Update;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            EditorApplication.isPlaying = true;
        }

        static void OnPlayModeStateChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.ExitingPlayMode) return;

            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.update -= Update;

            if (failures.Count == 0)
                Debug.Log("[SMOKE] RESULT: ALL PASSED");
            else
                Debug.Log($"[SMOKE] RESULT: {failures.Count} FAILURE(S)");

            EditorApplication.Exit(0); // outside play mode => actual exit
        }

        static void Update()
        {
            if (!EditorApplication.isPlaying) return;
            frame++;

            // Safety net against a hang (in batch mode, updates can run faster
            // than 60/s, hence the larger counter).
            if (frame > 3000)
            {
                Fail($"Smoke test timed out (Step {step})");
                EditorApplication.isPlaying = false;
                return;
            }

            if (sceneLoadPending)
            {
                if (SceneManager.GetActiveScene().name == pendingScene)
                {
                    sceneLoadPending = false;
                    updatesInScene = 0;
                    Pass($"Scene '{pendingScene}' loaded");
                }
                return;
            }

            if (SceneManager.GetActiveScene().name == "SampleScene")
                updatesInScene++;

            switch (step)
            {
                case 0:
                    SceneManager.LoadScene("SampleScene");
                    sceneLoadPending = true;
                    pendingScene = "SampleScene";
                    step = 1;
                    break;

                case 1:
                    if (updatesInScene > 8)
                    {
                        if (RunStateManager.Instance == null) Fail("RunStateManager.Instance is missing in SampleScene");
                        if (ExtractionDecisionUI.Instance == null)
                        {
                            Fail("ExtractionDecisionUI.Instance is missing in SampleScene");
                            EditorApplication.isPlaying = false;
                            return;
                        }

                        cursorBeforePause = Cursor.lockState;
                        ExtractionDecisionUI.Instance.PromptDecision();
                        Pass("PromptDecision() invoked");
                        step = 2;
                    }
                    break;

                case 2:
                    if (frame > 40)
                    {
                        CheckDecisionState(open: true);
                        step = 3;
                    }
                    break;

                case 3:
                    if (frame > 50)
                    {
                        ExtractionDecisionUI.Instance.OnContinueChosen();
                        Pass("OnContinueChosen() invoked");
                        step = 4;
                    }
                    break;

                case 4:
                    if (frame > 60)
                    {
                        CheckDecisionState(open: false);
                        ExtractionDecisionUI.Instance.OnExtractChosen();
                        Pass("OnExtractChosen() invoked");
                        step = 5;
                    }
                    break;

                case 5:
                    if (SceneManager.GetActiveScene().name == "MainMenu")
                    {
                        if (RunStateManager.Instance != null)
                        {
                            var rs = RunStateManager.Instance;
                            if (rs.currentLevelIndex != 1)
                                Fail($"After extraction, currentLevelIndex != 1 (is {rs.currentLevelIndex})");
                            else
                                Pass("Run state reset after extraction");
                        }
                        if (Cursor.lockState == CursorLockMode.Locked)
                            Fail("Cursor is still locked after the scene change");
                        else
                            Pass("Cursor unlocked after extraction");
                        EditorApplication.isPlaying = false;
                    }
                    else if (frame > 1500)
                    {
                        Fail("MainMenu did not load after extraction (scene missing from Build Settings?)");
                        EditorApplication.isPlaying = false;
                    }
                    break;
            }
        }

        static void CheckDecisionState(bool open)
        {
            var ui = ExtractionDecisionUI.Instance;
            if (ui == null)
            {
                Fail("ExtractionDecisionUI.Instance is null");
                return;
            }

            Canvas decisionCanvas = null;
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (c.gameObject.name == "ExtractionDecisionCanvas")
                    decisionCanvas = c;
            }

            if (open)
            {
                if (decisionCanvas == null || !decisionCanvas.gameObject.activeInHierarchy)
                    Fail("Extraction panel (Canvas) was not created");
                else
                    Pass("Extraction panel is visible");

                if (Time.timeScale > 0.01f)
                    Fail("Time.timeScale is not paused while the panel is open");
                else
                    Pass("Run paused (Time.timeScale = 0)");

                if (Cursor.lockState == CursorLockMode.Locked && cursorBeforePause == CursorLockMode.Locked)
                    Fail("Cursor is not unlocked while the panel is open");

                var buttons = decisionCanvas.GetComponentsInChildren<Button>(true);
                if (buttons.Length < 2)
                    Fail("Panel has fewer than 2 buttons");
                else
                {
                    bool hasText = true;
                    foreach (var b in buttons)
                    {
                        var t = b.GetComponentInChildren<Text>();
                        if (t == null || string.IsNullOrEmpty(t.text)) hasText = false;
                    }
                    if (hasText) Pass("Both buttons are present with text");
                    else Fail("Button text is missing");
                }
            }
            else
            {
                if (decisionCanvas != null && decisionCanvas.gameObject.activeInHierarchy)
                    Fail("Panel is still visible after 'Continue exploring'");
                else
                    Pass("Panel hidden after 'Continue exploring'");

                if (Time.timeScale <= 0.01f)
                    Fail("Time.timeScale is still paused after 'Continue exploring'");
                else
                    Pass("Time.timeScale restored");
            }
        }
    }
}

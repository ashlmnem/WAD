using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEngine.UI;
using WAD.Core;

namespace WAD.EditorTools
{
    /// <summary>
    /// Runtime-Smoke-Test im Playmode (batchmode): laedt SampleScene, ruft die
    /// Extraktions-Entscheidung auf und prueft Panel-Aufbau, Run-Pause,
    /// "Weiter erkunden"-Pfad und "Extrahieren"-Pfad (inkl. Szenenwechsel +
    /// Run-State-Reset + Cursor). Start mit:
    ///   Unity.exe -quit -batchmode -nographics -projectPath . -executeMethod WAD.EditorTools.SmokeTestExtractionUI.Run
    /// </summary>
    public static class SmokeTestExtractionUI
    {
        static List<string> failures = new List<string>();
        static int frame;                 // eigener Frame-Zaehler (Time.frameCount friert bei timeScale 0)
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

            EditorApplication.Exit(0); // ausserhalb des Playmodes => echtes Beenden
        }

        static void Update()
        {
            if (!EditorApplication.isPlaying) return;
            frame++;

            // Sicherheitsnetz gegen ein Aufhaengen (in Batchmode koennen Updates
            // schneller laufen als 60/s, dafuer ist der Zaehler groedimserdig.)
            if (frame > 3000)
            {
                Fail($"Smoke test hat sich aufgehangen (Step {step})");
                EditorApplication.isPlaying = false;
                return;
            }

            if (sceneLoadPending)
            {
                if (SceneManager.GetActiveScene().name == pendingScene)
                {
                    sceneLoadPending = false;
                    updatesInScene = 0;
                    Pass($"Szene '{pendingScene}' geladen");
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
                        if (RunStateManager.Instance == null) Fail("RunStateManager.Instance fehlt in SampleScene");
                        if (ExtractionDecisionUI.Instance == null)
                        {
                            Fail("ExtractionDecisionUI.Instance fehlt in SampleScene");
                            EditorApplication.isPlaying = false;
                            return;
                        }

                        cursorBeforePause = Cursor.lockState;
                        ExtractionDecisionUI.Instance.PromptDecision();
                        Pass("PromptDecision() aufgerufen");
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
                        Pass("OnContinueChosen() aufgerufen");
                        step = 4;
                    }
                    break;

                case 4:
                    if (frame > 60)
                    {
                        CheckDecisionState(open: false);
                        ExtractionDecisionUI.Instance.OnExtractChosen();
                        Pass("OnExtractChosen() aufgerufen");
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
                                Fail($"Nach Extraktion currentLevelIndex != 1 (ist {rs.currentLevelIndex})");
                            else
                                Pass("Run-State nach Extraktion zurueckgesetzt");
                        }
                        if (Cursor.lockState == CursorLockMode.Locked)
                            Fail("Cursor ist nach Szenenwechsel noch gesperrt");
                        else
                            Pass("Cursor nach Extraktion entsperrt");
                        EditorApplication.isPlaying = false;
                    }
                    else if (frame > 1500)
                    {
                        Fail("MainMenu wurde nach Extraktion nicht geladen (Szene fehlt in Build Settings?)");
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
                Fail("ExtractionDecisionUI.Instance ist null");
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
                    Fail("Extraktions-Panel (Canvas) wurde nicht gebaut");
                else
                    Pass("Extraktions-Panel sichtbar");

                if (Time.timeScale > 0.01f)
                    Fail("Time.timeScale ist nicht pausiert, waehrend das Panel offen ist");
                else
                    Pass("Run pausiert (Time.timeScale = 0)");

                if (Cursor.lockState == CursorLockMode.Locked && cursorBeforePause == CursorLockMode.Locked)
                    Fail("Cursor ist nicht freigegeben, waehrend das Panel offen ist");

                var buttons = decisionCanvas.GetComponentsInChildren<Button>(true);
                if (buttons.Length < 2)
                    Fail("Panel hat weniger als 2 Buttons");
                else
                {
                    bool hasText = true;
                    foreach (var b in buttons)
                    {
                        var t = b.GetComponentInChildren<Text>();
                        if (t == null || string.IsNullOrEmpty(t.text)) hasText = false;
                    }
                    if (hasText) Pass("Beide Buttons vorhanden mit Text");
                    else Fail("Button-Text fehlt");
                }
            }
            else
            {
                if (decisionCanvas != null && decisionCanvas.gameObject.activeInHierarchy)
                    Fail("Panel ist nach 'Weiter erkunden' immer noch sichtbar");
                else
                    Pass("Panel nach 'Weiter erkunden' wieder weg");

                if (Time.timeScale <= 0.01f)
                    Fail("Time.timeScale ist nach 'Weiter erkunden' noch pausiert");
                else
                    Pass("Time.timeScale wiederhergestellt");
            }
        }
    }
}

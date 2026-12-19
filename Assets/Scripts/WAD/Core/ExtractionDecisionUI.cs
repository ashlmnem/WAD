using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace WAD.Core
{
    /// <summary>
    /// Die "Weiter erkunden oder extrahieren?"-Entscheidung, die alle 5 Level
    /// angeboten wird (siehe RunStateManager.AdvanceToLevel).
    ///
    /// Das Panel wird zur Laufzeit in einen ScreenSpace-Overlay-Canvas gebaut
    /// (keine Scene-Kopplung noetig): Titel, zwei Buttons, Kurzanleitung.
    /// Waehrend des Panels ist der Run pausiert (Time.timeScale = 0) und die
    /// Maus ist freigegeben; nach der Entscheidung geht es normal weiter.
    ///
    /// Extrahieren sichert den Run-Loot via RunStateManager.OnExtraction() und
    /// laedt danach das Hauptmenue (oder die konfigurierte Hideout-Szene).
    ///
    /// Tastatur: E / Esc = Extrahieren, Enter / Leertaste = Weiter erkunden.
    /// </summary>
    public class ExtractionDecisionUI : MonoBehaviour
    {
        public static ExtractionDecisionUI Instance { get; private set; }

        [Header("Szenenwechsel nach Extraktion")]
        [Tooltip("Szene, die nach 'Extrahieren' geladen wird. Muss in den Build Settings sein. Leer = kein Wechsel (nur Run-State).")]
        public string hideoutSceneName = "MainMenu";
        [Tooltip("Pausen-Timescale waehrend des Panels (0 = hart gestoppt).")]
        [Range(0f, 1f)]
        public float pausedTimeScale = 0f;

        private float originalTimeScale = 1f;

        private Canvas canvas;
        private Button extractButton;
        private Button continueButton;
        private bool decisionOpen;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>
        /// Wird von RunStateManager.AdvanceToLevel aufgerufen: Run pausieren,
        /// Panel einblenden, auf die Entscheidung des Spielers warten.
        /// </summary>
        public void PromptDecision()
        {
            if (decisionOpen) return;
            decisionOpen = true;
            StartCoroutine(ShowDecisionRoutine());
        }

        private IEnumerator ShowDecisionRoutine()
        {
            // Ein Frame warten, damit die AdvanceToLevel-Aufrufe aus diesem
            // Frame (z.B. LevelExitController) abgeschlossen sind.
            yield return null;

            originalTimeScale = Time.timeScale;
            Time.timeScale = pausedTimeScale;

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            BuildUi();
            yield break;
        }

        private void OnDisable()
        {
            // Object wurde deaktiviert/zerstoert, waehrend das Panel offen war:
            // Zustand zuruecksetzen, sonst bleibt der Run pausiert.
            if (decisionOpen) CloseDecision(false);
        }

        private void Update()
        {
            if (!decisionOpen || canvas == null) return;

            if (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Escape))
            {
                OnExtractChosen();
            }
            else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space))
            {
                OnContinueChosen();
            }
        }

        // ---- Entscheidungen ----

        /// <summary>
        /// "Extrahieren": Run-Loot wird gesichert (Stash), Run-State wird
        /// zurueckgesetzt und die konfigurierte Hideout-Szene geladen.
        /// </summary>
        public void OnExtractChosen()
        {
            if (!decisionOpen) return;

            Debug.Log("[ExtractionUI] Spieler extrahiert - Loot wird gesichert.");
            RunStateManager.Instance?.OnExtraction();
            CloseDecision(true);

            if (string.IsNullOrEmpty(hideoutSceneName)) return;

            if (Application.CanStreamedLevelBeLoaded(hideoutSceneName))
            {
                // Cursor loslassen, bevor die Szene wechselt - ansonsten
                // erbt das Hauptmenue den gesperrten Cursor.
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                UnityEngine.SceneManagement.SceneManager.LoadScene(hideoutSceneName);
            }
            else
            {
                Debug.LogError($"[ExtractionUI] Szene '{hideoutSceneName}' ist nicht ladbar - bitte in File > Build Settings aufnehmen. " +
                               "Der Run ist extrahiert, aber es gab keinen Szenenwechsel.");
            }
        }

        /// <summary> "Weiter erkunden": Run laeuft normal weiter. </summary>
        public void OnContinueChosen()
        {
            if (!decisionOpen) return;
            Debug.Log("[ExtractionUI] Spieler erkundet weiter.");
            CloseDecision(false);
        }

        private void CloseDecision(bool extracted)
        {
            decisionOpen = false;
            Time.timeScale = originalTimeScale > 0f ? originalTimeScale : 1f;

            if (canvas != null)
            {
                Destroy(canvas.gameObject);
                canvas = null;
                extractButton = null;
                continueButton = null;
            }
        }

        // ---- UI-Aufbau (zur Laufzeit, kein Scene-Setup noetig) ----

        private void BuildUi()
        {
            // Hintergrund-Canvas
            var canvasObject = new GameObject("ExtractionDecisionCanvas", typeof(Canvas));
            canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue - 1; // ueber HUD, unter Death-Flash

            var scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            canvasObject.AddComponent<GraphicRaycaster>();

            // Dimming-Hintergrund
            var backdropObject = CreateImage(canvasObject.transform, "Backdrop");
            Stretch(backdropObject.GetComponent<RectTransform>());
            backdropObject.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.72f);
            backdropObject.GetComponent<Image>().raycastTarget = true;

            // Panel
            var panelObject = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            panelObject.transform.SetParent(canvasObject.transform, false);
            var panelRect = panelObject.GetComponent<RectTransform>();
            panelRect.sizeDelta = new Vector2(720f, 460f);
            panelRect.anchoredPosition = Vector2.zero;
            panelObject.GetComponent<Image>().color = new Color(0.10f, 0.11f, 0.12f, 0.97f);

            var panelOutline = panelObject.AddComponent<Outline>();
            panelOutline.effectColor = new Color(1f, 1f, 1f, 0.35f);
            panelOutline.effectDistance = new Vector2(2f, -2f);

            // Titel
            CreateLabel(panelObject.transform, "Title", "EXTRAKTION", 54f,
                new Color(0.92f, 0.85f, 0.60f), TextAnchor.MiddleCenter,
                new Vector2(0f, 130f), new Vector2(0f, 90f));

            // Untertitel
            CreateLabel(panelObject.transform, "Subtitle",
                "Der Chopper steht bereit. Mit dem Loot aus diesem Run extrahieren, oder weiter in der Zone erkunden?",
                24f, new Color(0.85f, 0.85f, 0.85f, 1f), TextAnchor.UpperCenter,
                new Vector2(0f, 30f), new Vector2(-70f, 120f));

            // Button: Extrahieren
            extractButton = CreateButton(panelObject.transform, "Btn_Extract",
                "EXTRAHIEREN  [E]", new Vector2(0f, -90f));
            extractButton.onClick.AddListener(OnExtractChosen);

            // Button: Weiter erkunden
            continueButton = CreateButton(panelObject.transform, "Btn_Continue",
                "WEITER ERKUNDEN  [ENTER]", new Vector2(0f, -190f));
            continueButton.onClick.AddListener(OnContinueChosen);

            // Fokus-Steal vermeiden, damit die Tastatur ueber Update greift
            if (UnityEngine.EventSystems.EventSystem.current != null)
                UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
        }

        private static GameObject CreateImage(Transform parent, string name)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            obj.transform.SetParent(parent, false);
            return obj;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static Text CreateLabel(Transform parent, string name, string content, float fontSize,
            Color color, TextAnchor alignment, Vector2 anchoredPosition, Vector2 sizeDelta)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            obj.transform.SetParent(parent, false);

            var rect = obj.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = sizeDelta;

            var text = obj.GetComponent<Text>();
            text.text = content;
            text.font = GetUiFont();
            text.fontSize = (int)fontSize;
            text.fontStyle = FontStyle.Bold;
            text.alignment = alignment;
            text.color = color;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.raycastTarget = false;
            return text;
        }

        private static Font uiFont;

        /// <summary>
        /// Dynamische OS-Schrift mit Fallbacks - funktioniert unabhaengig davon,
        /// welche Builtin-Fonts die jeweilige Unity-Version mitliefert.
        /// </summary>
        private static Font GetUiFont()
        {
            if (uiFont != null) return uiFont;

            foreach (var fontName in new[] { "Arial", "Segoe UI", "Tahoma", "Verdana", "Helvetica" })
            {
                uiFont = Font.CreateDynamicFontFromOSFont(fontName, 24);
                if (uiFont != null) break;
            }

            if (uiFont == null)
                Debug.LogWarning("[ExtractionUI] Keine OS-Font gefunden - Buttons sind unsichtbar.");

            return uiFont;
        }

        private static Button CreateButton(Transform parent, string name, string label, Vector2 anchoredPosition)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            obj.transform.SetParent(parent, false);

            var rect = obj.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = new Vector2(460f, 84f);

            obj.GetComponent<Image>().color = new Color(0.16f, 0.18f, 0.20f, 1f);

            var button = obj.GetComponent<Button>();
            var colors = button.colors;
            colors.normalColor = new Color(0.16f, 0.18f, 0.20f, 1f);
            colors.highlightedColor = new Color(0.28f, 0.32f, 0.36f, 1f);
            colors.pressedColor = new Color(0.09f, 0.10f, 0.11f, 1f);
            button.colors = colors;

            CreateLabel(obj.transform, "Label", label, 28f, new Color(0.95f, 0.95f, 0.95f, 1f),
                TextAnchor.MiddleCenter, Vector2.zero, new Vector2(440f, 70f));

            return button;
        }
    }
}

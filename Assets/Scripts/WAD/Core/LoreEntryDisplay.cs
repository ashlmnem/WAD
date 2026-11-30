using UnityEngine;
using UnityEngine.UI;

namespace WAD.Core
{
    /// <summary>
    /// Zeigt einen gesammelten Lore-Eintrag als lesbares Text-Fenster an (punkt 8).
    /// Wird als Singleton pilotiert: 'Show(LoreEntrySO)' oeffnet ein Panel mit Titel +
    /// scrollbarem Text im Haupt-Canvas. Waehrend der Eintrag als audioUnskippable
    /// markiert und sein Audio noch abspielt, kann das Fenster nicht geschlossen werden.
    ///
    /// Das Panel wird zur Laufzeit prozedural aufgebaut, damit es ohne manuelle
    /// Prefab-Verdrahtung sofort funktioniert. Eine statische Referenz (Instance)
    /// erlaubt es einem FE-agent (z.B. einem Welt-Pickup) das Panel direkt anzusprechen.
    /// </summary>
    public class LoreEntryDisplay : MonoBehaviour
    {
        public static LoreEntryDisplay Instance { get; private set; }

        [Tooltip("Haupt-Canvas, in das das Lore-Panel als Kind eingefuegt wird. Leer = Canvas im Editor finden.")]
        public Canvas targetCanvas;

        [Header("Farben")]
        public Color panelColor = new Color(0.05f, 0.05f, 0.06f, 0.94f);
        public Color titleColor = new Color(0.9f, 0.75f, 0.35f);
        public Color bodyColor = Color.white;

        [Tooltip("Textzusammenfassung am unteren Rand des Panels (Schliessen-Hinweis).")]
        public string closePrompt = "[Schliessen: E oder Klick]";

        [Header("Schrift")]
        public Font overrideFont;
        [Tooltip("Leer = Unity-Builtin-Sekundarschrift (LegacyRuntime).")]
        public int titleFontSize = 30;
        public int bodyFontSize = 20;
        public int closePromptFontSize = 16;

        [Header("Layout")]
        public float titleHeight = 70f;
        public float titleTopOffset = -14f;
        public Vector2 bodyAnchorMin = new Vector2(0.08f, 0.06f);
        public Vector2 bodyAnchorMax = new Vector2(0.92f, 0.78f);
        public Vector2 promptSize = new Vector2(500f, 30f);
        public Vector2 promptAnchorPos = new Vector2(0f, 12f);

        [Header("Eingaben")]
        [Tooltip("Taste zum Schliessen. Mausklick schliesst weiterhin auch.")]
        public KeyCode closeKey = KeyCode.E;

        private GameObject panelObject;
        private Text titleText;
        private Text bodyText;
        private Text closePromptText;
        private bool closeBlocked;
        private LoreEntrySO currentEntry;

        private void Awake() { Instance = this; }

        private void Start()
        {
            if (targetCanvas == null)
            {
                targetCanvas = FindAnyObjectByType<Canvas>();
                if (targetCanvas == null)
                {
                    Debug.LogWarning("[LoreEntryDisplay] Kein Canvas gefunden - Lore kann nicht angezeigt werden.");
                    return;
                }
            }
            BuildPanel();
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary> Oeffnet / aktualisiert das Anzeigefenster fuer den gegebenen Eintrag. </summary>
        public void Show(LoreEntrySO entry)
        {
            if (entry == null) return;
            currentEntry = entry;

            EnsureBuilt();

            if (titleText != null) titleText.text = entry.title;
            if (bodyText != null) bodyText.text = entry.body;
            if (closePromptText != null)
            {
                closePromptText.text = entry.audioUnskippable && IsAudioPlaying()
                    ? "[Audio wird abgespielt...]"
                    : closePrompt;
            }

            // Solange das Audio des Eintrags als unskippable gilt und abgespielt
            // wird, darf das Fenster nicht geschlossen werden.
            closeBlocked = entry.audioUnskippable && IsAudioPlaying();

            if (panelObject != null) panelObject.SetActive(true);
        }

        public void Hide()
        {
            if (panelObject != null) panelObject.SetActive(false);
        }

        private void EnsureBuilt()
        {
            if (panelObject == null && targetCanvas != null) BuildPanel();
        }

        private bool IsAudioPlaying()
        {
            var mgr = FindFirstObjectByType<LoreManager>();
            if (mgr == null) return false;
            return mgr.audioSource != null && mgr.audioSource.isPlaying;
        }

        private void Update()
        {
            if (panelObject == null || !panelObject.activeSelf) return;

            bool audioPlaying = currentEntry != null && currentEntry.audioUnskippable && IsAudioPlaying();

            if (closeBlocked && !audioPlaying)
            {
                closeBlocked = false;
                if (closePromptText != null) closePromptText.text = closePrompt;
            }

            if (closeBlocked) return;

            if (Input.GetKeyDown(closeKey) || Input.GetMouseButtonDown(0))
            {
                Hide();
            }
        }

        private void BuildPanel()
        {
            if (targetCanvas == null) return;

            // Root-Panel
            panelObject = new GameObject("LoreEntryPanel", typeof(RectTransform), typeof(Image),
                typeof(CanvasGroup));
            var panelRect = (RectTransform)panelObject.transform;
            panelObject.transform.SetParent(targetCanvas.transform, false);
            panelRect.anchorMin = Vector2.zero;
            panelRect.anchorMax = Vector2.one;
            panelRect.offsetMin = Vector2.zero;
            panelRect.offsetMax = Vector2.zero;
            // Klicken auf dem Hintergrund schliesst das Fenster (RaycastTarget).
            Font font = overrideFont != null ? overrideFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var bg = panelObject.GetComponent<Image>();
            bg.color = panelColor;
            bg.raycastTarget = true;

            // Titel
            var titleGo = new GameObject("LoreTitle", typeof(RectTransform), typeof(Text));
            var titleRect = (RectTransform)titleGo.transform;
            titleGo.transform.SetParent(panelRect, false);
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.pivot = new Vector2(0.5f, 1f);
            titleRect.sizeDelta = new Vector2(0f, titleHeight);
            titleRect.anchoredPosition = new Vector2(0f, titleTopOffset);
            titleText = titleGo.GetComponent<Text>();
            titleText.font = font;
            titleText.fontSize = titleFontSize;
            titleText.alignment = TextAnchor.MiddleCenter;
            titleText.color = titleColor;
            titleText.fontStyle = FontStyle.Bold;
            titleText.horizontalOverflow = HorizontalWrapMode.Overflow;

            // Body (allgemeiner Text oben in einem ScrollView-artigen Bereich)
            var bodyGo = new GameObject("LoreBody", typeof(RectTransform), typeof(Text),
                typeof(ContentSizeFitter));
            var bodyRect = (RectTransform)bodyGo.transform;
            bodyGo.transform.SetParent(panelRect, false);
            bodyRect.anchorMin = bodyAnchorMin;
            bodyRect.anchorMax = bodyAnchorMax;
            bodyRect.offsetMin = Vector2.zero;
            bodyRect.offsetMax = Vector2.zero;
            bodyText = bodyGo.GetComponent<Text>();
            bodyText.font = font;
            bodyText.fontSize = bodyFontSize;
            bodyText.alignment = TextAnchor.UpperLeft;
            bodyText.color = bodyColor;
            bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            bodyText.verticalOverflow = VerticalWrapMode.Overflow;

            var fitter = bodyGo.GetComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Schliessen-Hinweis
            var promptGo = new GameObject("LoreClosePrompt", typeof(RectTransform), typeof(Text));
            var promptRect = (RectTransform)promptGo.transform;
            promptGo.transform.SetParent(panelRect, false);
            promptRect.anchorMin = new Vector2(0.5f, 0f);
            promptRect.anchorMax = new Vector2(0.5f, 0f);
            promptRect.pivot = new Vector2(0.5f, 0f);
            promptRect.sizeDelta = promptSize;
            promptRect.anchoredPosition = promptAnchorPos;
            closePromptText = promptGo.GetComponent<Text>();
            closePromptText.font = font;
            closePromptText.fontSize = closePromptFontSize;
            closePromptText.alignment = TextAnchor.MiddleCenter;
            closePromptText.color = new Color(0.7f, 0.7f, 0.7f);
            closePromptText.text = closePrompt;

            Hide();
        }

#if UNITY_EDITOR
        [ContextMenu("UI neu aufbauen")]
        public void RebuildUI()
        {
            if (panelObject != null) DestroyImmediate(panelObject);
            panelObject = null;
            titleText = null; bodyText = null; closePromptText = null;
            BuildPanel();
        }
#endif
    }
}
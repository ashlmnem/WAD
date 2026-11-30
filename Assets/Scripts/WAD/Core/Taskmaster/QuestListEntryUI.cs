using UnityEngine;
using UnityEngine.UI;

namespace WAD.Taskmaster
{
    /// <summary>
    /// Ein Eintrag in der scrollbaren Aufgabenliste des Taskmaster-Dialogs.
    /// Wird zur Laufzeit aus dem 'questEntryPrefab' erzeugt.
    /// </summary>
    public class QuestListEntryUI : MonoBehaviour
    {
        [Header("Referenzen (im Prefab belegen)")]
        public Button button;
        public Text titleText;
        [Tooltip("Optionales TextMeshPro-Element statt 'titleText'")]
        public TMPro.TMP_Text titleTextTMP;
        [Tooltip("Optionales Statusfeld (z.B. 'verfuegbar', 'erledigt')")]
        public Text statusText;
        [Tooltip("Optionales Icon fuer den Status")]
        public Image statusIcon;

        [Header("Status-Farben")]
        public Color availableColor = Color.white;
        public Color activeColor = new Color(1f, 0.85f, 0.4f);
        public Color readyColor = new Color(0.5f, 1f, 0.5f);
        public Color completedColor = new Color(0.55f, 0.55f, 0.55f);
        public Color lockedColor = new Color(0.35f, 0.35f, 0.35f);

        private TaskmasterQuestSO quest;
        private System.Action<TaskmasterQuestSO> onClick;

        public TaskmasterQuestSO Quest => quest;

        private void Awake()
        {
            EnsureRowButton();
        }

        /// <summary>
        /// Stellt sicher, dass dieser Listen-Eintrag einen EIGENEN, klickbaren
        /// Button fuer die GESAMTE Zeile besitzt.
        ///
        /// Problem das das behoben wird: Im verdrahteten TaskmasterUI-Prefab zeigt
        /// der serialisierte 'button' eines jeden Eintrags auf die EINZIGE
        /// Button_Accept-Referenz des Dialogs (nicht auf die Zeile selbst). Dadurch
        /// war keine Zeile klickbar - eine Aufgabe konnte nie ausgewaehlt werden.
        /// Jeder Eintrag bekommt jetzt einen Button, der seine komplette Flaeche
        /// abdeckt, und verdrahtet dessen onClick mit HandleClick.
        /// </summary>
        private void EnsureRowButton()
        {
            // Nur aufnehmen, wenn der Button eine echte Unter-Baustein DIESER Zeile ist
            // (im eigenen Transform oder darunter). Eine Referenz, die woanders im
            // Dialog liegt (z.B. der gemeinsame Button_Accept), wird IGNORIERT.
            Button owned = null;
            if (button != null && (button.transform == transform || button.transform.IsChildOf(transform)))
            {
                owned = button;
            }

            if (owned == null) owned = GetComponentInChildren<Button>(true);
            if (owned != null && owned.transform != transform && !owned.transform.IsChildOf(transform))
            {
                owned = null;
            }

            if (owned == null)
            {
                var rt = GetComponent<RectTransform>();
                if (rt == null) rt = gameObject.AddComponent<RectTransform>();

                var img = gameObject.GetComponent<UnityEngine.UI.Image>();
                if (img == null)
                {
                    img = gameObject.AddComponent<UnityEngine.UI.Image>();
                    img.color = new Color(0.10f, 0.10f, 0.12f, 0.85f);
                }
                img.raycastTarget = true;

                owned = gameObject.GetComponent<Button>();
                if (owned == null) owned = gameObject.AddComponent<Button>();
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
                owned.targetGraphic = img;
            }

            button = owned;
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(HandleClick);
        }

        public void Setup(TaskmasterQuestSO questData, string statusLabel, Color statusColor,
                          bool interactable, System.Action<TaskmasterQuestSO> clickHandler)
        {
            quest = questData;
            onClick = clickHandler;

            string label = quest != null ? quest.ListLabel : "(leer)";

            if (titleText != null) titleText.text = label;
            if (titleTextTMP != null) titleTextTMP.text = label;
            if (statusText != null) statusText.text = statusLabel;

            if (titleText != null) titleText.color = statusColor;
            if (titleTextTMP != null) titleTextTMP.color = statusColor;
            if (statusIcon != null) statusIcon.color = statusColor;

            if (button != null) button.interactable = interactable;
        }

        private void HandleClick()
        {
            onClick?.Invoke(quest);
        }
    }
}

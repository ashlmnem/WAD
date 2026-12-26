using UnityEngine;
using UnityEngine.UI;

namespace WAD.Taskmaster
{
    /// <summary>
    /// One entry in the Taskmaster dialog's scrollable quest list.
    /// Created at runtime from 'questEntryPrefab'.
    /// </summary>
    public class QuestListEntryUI : MonoBehaviour
    {
        [Header("References (configure in prefab)")]
        public Button button;
        public Text titleText;
        [Tooltip("Optional TextMeshPro element instead of 'titleText'")]
        public TMPro.TMP_Text titleTextTMP;
        [Tooltip("Optional status field (for example, 'available' or 'completed')")]
        public Text statusText;
        [Tooltip("Optional icon for the status")]
        public Image statusIcon;

        [Header("Status Colors")]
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
        /// Ensures that this list entry has its OWN clickable button covering
        /// the ENTIRE row.
        ///
        /// This fixes the following problem: in the wired TaskmasterUI prefab,
        /// every entry's serialized 'button' points to the dialog's SINGLE
        /// Button_Accept reference (not to the row itself). As a result,
        /// no row was clickable and a quest could never be selected.
        /// Each entry now gets a button covering its full area and connects
        /// its onClick event to HandleClick.
        /// </summary>
        private void EnsureRowButton()
        {
            // Accept only if the button is a real child component of THIS row
            // (on the own transform or below it). A reference elsewhere in
            // the dialog (e.g. the shared Button_Accept) is IGNORED.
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

            string label = quest != null ? quest.ListLabel : "(empty)";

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

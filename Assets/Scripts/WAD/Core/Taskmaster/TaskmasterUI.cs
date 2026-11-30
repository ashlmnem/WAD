using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using WAD.Inventory;
using WAD.Player;
using WAD.Weapons;

namespace WAD.Taskmaster
{
    /// <summary>
    /// Dialogfenster des Taskmasters:
    ///  - scrollbare Liste ALLER aktuell angebotenen Aufgaben (links)
    ///  - Detailansicht der gewaehlten Aufgabe (rechts)
    ///  - "Abgeben"-Button (nur aktiv, wenn die Anforderungen erfuellt sind)
    ///  - "Schliessen"-Button, der das Fenster schliesst
    ///
    /// Alles im Inspector verdrahten - kein Code noetig. Die Liste wird
    /// automatisch aus den Quests des Taskmasters gefuellt.
    /// </summary>
    public class TaskmasterUI : MonoBehaviour
    {
        [Header("Fenster")]
        public GameObject panelRoot;
        [Tooltip("Button, der das Fenster schliesst")]
        public Button closeButton;
        [Tooltip("Alternativ/zusaetzlich: Taste zum Schliessen")]
        public KeyCode closeKey = KeyCode.Escape;

        [Header("Aufgabenliste (scrollbar)")]
        [Tooltip("Parent mit LayoutGroup/ContentSizeFitter INNERHALB der ScrollView")]
        public Transform questListContent;
        [Tooltip("Prefab mit QuestListEntryUI - wird pro Aufgabe erzeugt")]
        public GameObject questEntryPrefab;
        [Tooltip("Optionaler Text, wenn keine Aufgaben verfuegbar sind")]
        public GameObject emptyListLabel;

        [Header("Detailansicht")]
        public Text titleText;
        public Text descriptionText;
        public Text requirementsText;
        public Text rewardsText;
        [Tooltip("Zeile, in der der Taskmaster spricht")]
        public Text dialogueText;

        [Header("Buttons")]
        public Button turnInButton;
        public Button acceptButton;
        [Tooltip("Beschriftung des Abgeben-Buttons")]
        public Text turnInButtonLabel;

        [Header("Spieler-Referenzen")]
        public InventoryManager inventory;
        public PlayerWeaponHolder weaponHolder;

        [Header("Verhalten")]
        [Tooltip("Beim Oeffnen den ersten Eintrag automatisch auswaehlen")]
        public bool autoSelectFirst = true;
        [Tooltip("Mauszeiger beim Oeffnen freigeben")]
        public bool manageCursor = true;
        [Tooltip("Spieler-Eingaben waehrend des Dialogs blockieren (Waffe/Aiming)")]
        public bool blockPlayerInput = true;

        private TaskmasterController currentTaskmaster;
        private TaskmasterQuestSO currentQuest;
        private readonly List<GameObject> spawnedEntries = new List<GameObject>();
        private readonly List<TaskmasterQuestSO> displayedQuests = new List<TaskmasterQuestSO>();
        private TarkovMovementController playerMovement;
        private FirstPersonCameraLook playerLook;
        private PlayerInteraction playerInteraction;
        private PlayerWeaponHolder playerHolder;
        private WeaponController activeWeaponBeforeDialog;
        private bool movementWasEnabled;
        private bool lookWasEnabled;
        private bool interactionWasEnabled;
        private bool holderWasEnabled;
        private bool weaponWasEquipped;
        private CursorLockMode previousCursorLock;
        private bool previousCursorVisible;

        public bool IsOpen { get; private set; }

        /// <summary>
        /// True, solange mindestens ein Taskmaster-Dialog offen ist. Wird von
        /// Kamera-/Waffen-Animationen abgefragt, damit diese sich waehrend des
        /// Dialogs vollstaendig einfrieren - sonst "schwebt" die Kamera beim Lesen.
        /// </summary>
        public static bool AnyOpen { get; private set; }

        private void Start()
        {
            if (inventory == null) inventory = FindFirstObjectByType<InventoryManager>();
            if (weaponHolder == null) weaponHolder = FindFirstObjectByType<PlayerWeaponHolder>();

            if (closeButton != null)
            {
                closeButton.onClick.RemoveAllListeners();
                closeButton.onClick.AddListener(Close);
            }

            if (turnInButton != null)
            {
                turnInButton.onClick.RemoveAllListeners();
                turnInButton.onClick.AddListener(ReferenceEquals(turnInButton, acceptButton)
                    ? HandlePrimaryActionClicked
                    : HandleTurnInClicked);
            }

            if (acceptButton != null && !ReferenceEquals(acceptButton, turnInButton))
            {
                acceptButton.onClick.RemoveAllListeners();
                acceptButton.onClick.AddListener(HandleAcceptClicked);
            }

            SetOpen(false);
        }

        private void Update()
        {
            if (IsOpen && closeKey != KeyCode.None && Input.GetKeyDown(closeKey))
            {
                Close();
            }
        }

        // ------------------------------------------------------------------
        //  Oeffnen / Schliessen
        // ------------------------------------------------------------------

        /// <summary>
        /// Stellt sicher, dass die TaskmasterUI ein sichtbares Panel besitzt.
        /// Ist 'panelRoot' (oder wichtige Text-/Button-Referenzen) in der Szene
        /// nicht verdrahtet - das fuehrte zum "unsichtbaren Menue", das zwar
        /// "Oeffnet" aber nichts anzeigt - wird ein komplettes, funktionsfaehiges
        /// Panel prozedural im Canvas erzeugt und alle Referenzen gesetzt.
        /// Ein bereits sauber verdrahtetes Panel wird nicht angefasst.
        /// </summary>
        private void EnsurePanelBuilt()
        {
            if (panelRoot != null)
            {
                var existingRT = panelRoot.GetComponent<RectTransform>();
                if (existingRT != null) FillMissingTextUnderPanel(existingRT);
                return;
            }

            var canvas = FindAnyObjectByType<Canvas>();
            if (canvas == null)
            {
                Debug.LogWarning("[TaskmasterUI] Kein Canvas gefunden - Dialog kann nicht angezeigt werden.");
                return;
            }

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // ---- Root-Panel ----
            panelRoot = new GameObject("TaskmasterDialog_Panel", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            var panelRect = (RectTransform)panelRoot.transform;
            panelRoot.transform.SetParent(canvas.transform, false);
            panelRect.anchorMin = new Vector2(0.02f, 0.05f);
            panelRect.anchorMax = new Vector2(0.98f, 0.95f);
            panelRect.offsetMin = Vector2.zero;
            panelRect.offsetMax = Vector2.zero;
            panelRoot.GetComponent<Image>().color = new Color(0.07f, 0.07f, 0.08f, 0.97f);
            panelRoot.SetActive(false);

            // ---- Titel ----
            titleText = UiMakeText(panelRect, "Titel", font, 26, TextAnchor.UpperLeft,
                new Vector2(0.015f, 0.88f), new Vector2(0.98f, 0.995f));
            titleText.color = new Color(0.9f, 0.75f, 0.35f);

            // ---- Linke Spalte: Aufgabenliste ----
            RectTransform listArea = UiMakeRect(panelRect, "QuestList", new Vector2(0.015f, 0.10f), new Vector2(0.40f, 0.86f));
            RectTransform listContentRect = UiMakeRect(listArea, "Content", new Vector2(0f, 1f), new Vector2(1f, 1f));
            listContentRect.anchoredPosition = new Vector2(0f, 0f);
            listContentRect.sizeDelta = new Vector2(0f, 0f);
            questListContent = listContentRect;
            var layout = listContentRect.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 4f;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            layout.padding = new RectOffset(6, 6, 6, 6);
            var contentFitter = questListContent.gameObject.AddComponent<ContentSizeFitter>();
            contentFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Quest-Eintrag-Prefab (ein Button + Text) fuer RebuildQuestList
            var entryGo = new GameObject("QuestEntry", typeof(RectTransform), typeof(Image), typeof(Button));
            var entryRect = (RectTransform)entryGo.transform;
            questEntryPrefab = entryGo;
            entryGo.GetComponent<Image>().color = new Color(0.13f, 0.13f, 0.15f, 0.9f);

            var entryTitleText = UiMakeText(entryRect, "Text", font, 16, TextAnchor.MiddleLeft,
                new Vector2(0f, 0f), new Vector2(1f, 1f));
            entryRect.sizeDelta = new Vector2(0f, 34f);

            var entryUI = questEntryPrefab.AddComponent<QuestListEntryUI>();
            entryUI.button = entryGo.GetComponent<Button>();
            entryUI.titleText = entryTitleText;
            questEntryPrefab.SetActive(false); // wird pro Eintrag instanziiert/aktiviert

            // ---- Rechte Spalte: Detail ----
            descriptionText = UiMakeText(panelRect, "Beschreibung", font, 17, TextAnchor.UpperLeft,
                new Vector2(0.42f, 0.55f), new Vector2(0.98f, 0.86f));
            requirementsText = UiMakeText(panelRect, "Anforderungen", font, 15, TextAnchor.UpperLeft,
                new Vector2(0.42f, 0.30f), new Vector2(0.98f, 0.53f));
            rewardsText = UiMakeText(panelRect, "Belohnungen", font, 15, TextAnchor.UpperLeft,
                new Vector2(0.42f, 0.10f), new Vector2(0.98f, 0.28f));
            dialogueText = UiMakeText(panelRect, "Dialog", font, 15, TextAnchor.UpperLeft,
                new Vector2(0.42f, 0.94f), new Vector2(0.98f, 0.99f));
            dialogueText.color = new Color(0.8f, 0.8f, 0.9f);

            // ---- Buttons (unten links) ----
            acceptButton = UiMakeButton(panelRect, "Annehmen", font, new Vector2(0.015f, 0.005f), new Vector2(0.19f, 0.09f));
            turnInButton = UiMakeButton(panelRect, "Abgeben", font, new Vector2(0.21f, 0.005f), new Vector2(0.19f, 0.09f));
            closeButton = UiMakeButton(panelRect, "Schliessen (E)", font, new Vector2(0.40f, 0.005f), new Vector2(0.19f, 0.09f));

            // Buttons verdrahten (Start() lief evtl. vor dem Bauen).
            closeButton.onClick.RemoveAllListeners();
            closeButton.onClick.AddListener(Close);
            acceptButton.onClick.RemoveAllListeners();
            acceptButton.onClick.AddListener(HandleAcceptClicked);
            turnInButton.onClick.RemoveAllListeners();
            turnInButton.onClick.AddListener(HandleTurnInClicked);

            panelRoot.SetActive(false);
        }

        /// <summary> Fuegt fehlende Text-Referenzen in ein bereits verdrahtetes Panel ein. </summary>
        private void FillMissingTextUnderPanel(RectTransform root)
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (titleText == null)
                titleText = UiMakeText(root, "Titel_Fehlt", font, 24, TextAnchor.UpperLeft, new Vector2(0.02f, 0.9f), new Vector2(0.9f, 0.98f));
            if (descriptionText == null)
                descriptionText = UiMakeText(root, "Beschreibung_Fehlt", font, 16, TextAnchor.UpperLeft, new Vector2(0.02f, 0.6f), new Vector2(0.98f, 0.88f));
        }

        private RectTransform UiMakeRect(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return rt;
        }

        private static Text UiMakeText(RectTransform parent, string name, Font font, int size, TextAnchor align,
            Vector2 anchorMin, Vector2 anchorMax)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.sizeDelta = Vector2.zero;

            var text = go.GetComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.alignment = align;
            text.color = Color.white;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.supportRichText = true;
            return text;
        }

        private Button UiMakeButton(RectTransform parent, string label, Font font, Vector2 anchorMin, Vector2 anchorMax)
        {
            var go = new GameObject("Button_" + label, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var img = go.AddComponent<Image>();
            img.color = new Color(0.2f, 0.2f, 0.24f, 1f);
            var button = go.AddComponent<Button>();
            button.targetGraphic = img;

            var text = UiMakeText(rt, "Label", font, 16, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one);
            text.text = label;
            return button;
        }

        public void Open(TaskmasterController taskmaster)
        {
            currentTaskmaster = taskmaster;
            currentQuest = null;

            // Fallback: Falls die Szene keine verdrahtete TaskmasterUI hat (leerer
            // panelRoot/Text-Referenzen), wird ein selbstgebautes Panel erzeugt,
            // damit der Dialog IMMER sichtbar ist - kein ungeschriebener Code noetig.
            EnsurePanelBuilt();

            SetOpen(true);
            RebuildQuestList();

            if (autoSelectFirst && displayedQuests.Count > 0)
            {
                SelectQuest(displayedQuests[0]);
            }
            else
            {
                RefreshDetail();
            }
        }

        /// <summary> Schliesst das Dialogfenster. Am 'Schliessen'-Button verknuepft. </summary>
        public void Close()
        {
            if (currentQuest != null && currentTaskmaster != null)
            {
                // Fortschritt gilt als angesehen
            }

            currentTaskmaster?.NotifyDialogueClosed();

            SetOpen(false);
            currentTaskmaster = null;
            currentQuest = null;
            ClearQuestList();
        }

        private void SetOpen(bool open)
        {
            if (open == IsOpen)
            {
                if (panelRoot != null && panelRoot.activeSelf != open) panelRoot.SetActive(open);
                return;
            }

            if (open) BlockPlayerInput();
            else RestorePlayerInput();

            if (open) WAD.Player.PlayerControlGate.Push();
            else WAD.Player.PlayerControlGate.Pop();

            IsOpen = open;
            AnyOpen = open || AnyOtherOpen();

            if (panelRoot != null) panelRoot.SetActive(open);

            if (manageCursor)
            {
                if (open)
                {
                    previousCursorLock = Cursor.lockState;
                    previousCursorVisible = Cursor.visible;
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                else
                {
                    Cursor.lockState = previousCursorLock;
                    Cursor.visible = previousCursorVisible;
                }
            }
        }

        private void BlockPlayerInput()
        {
            if (!blockPlayerInput) return;

            playerMovement = FindFirstObjectByType<TarkovMovementController>();
            playerLook = FindFirstObjectByType<FirstPersonCameraLook>();
            playerInteraction = FindFirstObjectByType<PlayerInteraction>();
            playerHolder = weaponHolder != null ? weaponHolder : FindFirstObjectByType<PlayerWeaponHolder>();

            movementWasEnabled = playerMovement != null && playerMovement.enabled;
            lookWasEnabled = playerLook != null && playerLook.enabled;
            interactionWasEnabled = playerInteraction != null && playerInteraction.enabled;
            holderWasEnabled = playerHolder != null && playerHolder.enabled;
            activeWeaponBeforeDialog = playerHolder != null ? playerHolder.GetActiveWeapon() : null;
            weaponWasEquipped = activeWeaponBeforeDialog != null && activeWeaponBeforeDialog.isEquipped;

            if (playerMovement != null) playerMovement.enabled = false;
            if (playerLook != null) playerLook.enabled = false;
            if (playerInteraction != null) playerInteraction.enabled = false;
            if (playerHolder != null) playerHolder.enabled = false;
            if (activeWeaponBeforeDialog != null) activeWeaponBeforeDialog.SetEquipped(false);
        }

        private void RestorePlayerInput()
        {
            if (!blockPlayerInput) return;

            if (playerMovement != null) playerMovement.enabled = movementWasEnabled;
            if (playerLook != null) playerLook.enabled = lookWasEnabled;
            if (playerInteraction != null) playerInteraction.enabled = interactionWasEnabled;
            if (playerHolder != null) playerHolder.enabled = holderWasEnabled;
            if (activeWeaponBeforeDialog != null) activeWeaponBeforeDialog.SetEquipped(weaponWasEquipped);

            playerMovement = null;
            playerLook = null;
            playerInteraction = null;
            playerHolder = null;
            activeWeaponBeforeDialog = null;
        }

        // ------------------------------------------------------------------
        //  Aufgabenliste
        // ------------------------------------------------------------------

        public void RebuildQuestList()
        {
            ClearQuestList();

            if (currentTaskmaster == null || questListContent == null || questEntryPrefab == null)
            {
                if (emptyListLabel != null) emptyListLabel.SetActive(true);
                return;
            }

            var quests = currentTaskmaster.GetDisplayableQuests();
            displayedQuests.Clear();
            displayedQuests.AddRange(quests);

            if (emptyListLabel != null) emptyListLabel.SetActive(quests.Count == 0);

            foreach (var quest in quests)
            {
                if (quest == null) continue;

                GameObject entryObj = Instantiate(questEntryPrefab, questListContent);
                var entry = entryObj.GetComponent<QuestListEntryUI>();
                if (entry == null) entry = entryObj.AddComponent<QuestListEntryUI>();

                var status = currentTaskmaster.GetStatus(quest, inventory);
                bool unlocked = currentTaskmaster.IsUnlocked(quest);

                entry.Setup(
                    quest,
                    StatusLabel(status, unlocked),
                    StatusColor(entry, status, unlocked),
                    interactable: true, // auch gesperrte Aufgaben anklickbar, damit man sie lesen kann
                    clickHandler: SelectQuest);

                spawnedEntries.Add(entryObj);
            }
        }

        private void ClearQuestList()
        {
            foreach (var entry in spawnedEntries)
            {
                if (entry != null) Destroy(entry);
            }
            spawnedEntries.Clear();
            displayedQuests.Clear();
        }

        private static string StatusLabel(QuestStatus status, bool unlocked)
        {
            if (!unlocked) return "gesperrt";

            switch (status)
            {
                case QuestStatus.Completed: return "erledigt";
                case QuestStatus.ReadyToTurnIn: return "abgabebereit";
                case QuestStatus.Active: return "laeuft";
                default: return "verfuegbar";
            }
        }

        private static Color StatusColor(QuestListEntryUI entry, QuestStatus status, bool unlocked)
        {
            if (entry == null) return Color.white;
            if (!unlocked) return entry.lockedColor;

            switch (status)
            {
                case QuestStatus.Completed: return entry.completedColor;
                case QuestStatus.ReadyToTurnIn: return entry.readyColor;
                case QuestStatus.Active: return entry.activeColor;
                default: return entry.availableColor;
            }
        }

        // ------------------------------------------------------------------
        //  Detailansicht
        // ------------------------------------------------------------------

        /// <summary> Wird von einem Listen-Eintrag aufgerufen. </summary>
        public void SelectQuest(TaskmasterQuestSO quest)
        {
            currentQuest = quest;
            RefreshDetail();
        }

        public void NextQuest()
        {
            if (displayedQuests.Count == 0) return;

            int index = currentQuest != null ? displayedQuests.IndexOf(currentQuest) : -1;
            index = (index + 1) % displayedQuests.Count;
            SelectQuest(displayedQuests[index]);
        }

        public void PreviousQuest()
        {
            if (displayedQuests.Count == 0) return;

            int index = currentQuest != null ? displayedQuests.IndexOf(currentQuest) : 0;
            index = (index - 1 + displayedQuests.Count) % displayedQuests.Count;
            SelectQuest(displayedQuests[index]);
        }

        private void RefreshDetail()
        {
            if (currentTaskmaster == null || currentQuest == null)
            {
                if (titleText != null) titleText.text = "Keine Aufgabe ausgewaehlt";
                if (descriptionText != null) descriptionText.text = "";
                if (requirementsText != null) requirementsText.text = "";
                if (rewardsText != null) rewardsText.text = "";
                if (dialogueText != null) dialogueText.text = "";
                if (turnInButton != null) turnInButton.interactable = false;
                if (acceptButton != null) acceptButton.gameObject.SetActive(false);
                return;
            }

            bool unlocked = currentTaskmaster.IsUnlocked(currentQuest);
            var status = currentTaskmaster.GetStatus(currentQuest, inventory);
            bool completed = status == QuestStatus.Completed;
            bool canTurnIn = currentTaskmaster.CanTurnIn(currentQuest, inventory);

            if (titleText != null)
            {
                titleText.text = unlocked
                    ? currentQuest.title + (completed ? "  (erledigt)" : "")
                    : currentQuest.title + "  (gesperrt)";
            }

            if (descriptionText != null)
            {
                descriptionText.text = unlocked
                    ? currentQuest.description
                    : "Voraussetzungen nicht erfuellt.";
            }

            string dialogueLine;
            if (!unlocked) dialogueLine = "Dafuer bist du noch nicht bereit.";
            else if (completed) dialogueLine = currentQuest.completionLine;
            else if (canTurnIn) dialogueLine = string.IsNullOrEmpty(currentQuest.completionLine)
                ? "Gut gemacht. Gib es her."
                : currentQuest.completionLine;
            else if (status == QuestStatus.Active) dialogueLine = string.IsNullOrEmpty(currentQuest.inProgressLine)
                ? "Mach weiter."
                : currentQuest.inProgressLine;
            else dialogueLine = string.IsNullOrEmpty(currentQuest.offerLine)
                ? "Ich habe Arbeit fuer dich."
                : currentQuest.offerLine;

            if (dialogueText != null)
            {
                dialogueText.text = dialogueLine;
            }
            else if (descriptionText != null && !string.IsNullOrEmpty(dialogueLine))
            {
                string description = unlocked ? currentQuest.description : "Voraussetzungen nicht erfuellt.";
                descriptionText.text = $"{description}\n\n{dialogueLine}";
            }

            // Anforderungen
            if (requirementsText != null)
            {
                string reqs = "";
                PlayerWeaponHolder holder = weaponHolder != null
                    ? weaponHolder
                    : inventory != null && inventory.weaponHolder != null
                        ? inventory.weaponHolder
                        : FindFirstObjectByType<PlayerWeaponHolder>();

                if (currentQuest.requirements != null)
                {
                    foreach (var req in currentQuest.requirements)
                    {
                        if (req == null) continue;
                        if (req.Item != null)
                        {
                            int have = inventory != null ? inventory.GetQuantity(req.Item.ItemId) : 0;
                            reqs += $"{(have >= req.quantity ? "[x]" : "[ ]")} {req.Item.DisplayName}: {have}/{req.quantity}\n";
                        }
                        else if (req.MagazineType != null)
                        {
                            int have = holder != null ? holder.CountMagazines(req.MagazineType) : 0;
                            reqs += $"{(have >= req.quantity ? "[x]" : "[ ]")} {req.MagazineType.displayName}: {have}/{req.quantity}\n";
                        }
                    }
                }

                if (currentQuest.requiredKills > 0)
                {
                    int kills = WAD.Core.RunStateManager.Instance != null ? WAD.Core.RunStateManager.Instance.killsThisRun : 0;
                    reqs += $"{(kills >= currentQuest.requiredKills ? "[x]" : "[ ]")} Gegner getoetet: {kills}/{currentQuest.requiredKills}\n";
                }

                if (!string.IsNullOrEmpty(currentQuest.requiredFlag))
                {
                    bool hasFlag = WAD.Core.RunStateManager.Instance != null && WAD.Core.RunStateManager.Instance.HasFlag(currentQuest.requiredFlag);
                    reqs += $"{(hasFlag ? "[x]" : "[ ]")} Bedingung: {currentQuest.requiredFlag}\n";
                }

                if (string.IsNullOrEmpty(reqs)) reqs = "Keine Anforderungen.";
                requirementsText.text = reqs;
            }

            // Belohnungen
            if (rewardsText != null)
            {
                string rewards = "";
                if (currentQuest.itemRewards != null)
                {
                    foreach (var reward in currentQuest.itemRewards)
                    {
                        var item = reward != null ? reward.Item : null;
                        if (item != null)
                        {
                            rewards += $"{item.DisplayName} x{reward.quantity}\n";
                        }
                        else if (reward != null && reward.MagazineType != null)
                        {
                            rewards += $"{reward.MagazineType.displayName} x{reward.quantity}\n";
                        }
                    }
                }
                if (currentQuest.weaponReward != null) rewards += $"Waffe: {currentQuest.weaponReward.displayName}\n";
                if (currentQuest.attachmentReward != null) rewards += $"Attachment: {currentQuest.attachmentReward.displayName}\n";
                if (currentQuest.fuelReward > 0f) rewards += $"Treibstoff: +{currentQuest.fuelReward}\n";

                if (string.IsNullOrEmpty(rewards)) rewards = "Keine Belohnung.";
                rewardsText.text = rewards;
            }

            bool sharedActionButton = turnInButton != null && ReferenceEquals(turnInButton, acceptButton);
            if (sharedActionButton)
            {
                bool canAccept = unlocked && status == QuestStatus.Available;
                bool showAction = !completed && unlocked && (canTurnIn || canAccept);
                turnInButton.interactable = canTurnIn || canAccept;
                turnInButton.gameObject.SetActive(showAction);
                if (turnInButtonLabel != null)
                {
                    turnInButtonLabel.text = canTurnIn ? "Abgeben" : canAccept ? "Annehmen" : "";
                }
            }
            else if (turnInButton != null)
            {
                turnInButton.interactable = canTurnIn && !completed;
                turnInButton.gameObject.SetActive(!completed);
            }

            if (!sharedActionButton && turnInButtonLabel != null)
            {
                turnInButtonLabel.text = canTurnIn ? "Abgeben" : "Anforderungen fehlen";
            }

            if (acceptButton != null && !sharedActionButton)
            {
                // Der "Annehmen"-Button ist nur sinnvoll, wenn die Aufgabe noch nicht laeuft
                acceptButton.gameObject.SetActive(!completed && status == QuestStatus.Available && unlocked);
            }
        }

        // ------------------------------------------------------------------
        //  Buttons
        // ------------------------------------------------------------------

        private void HandleTurnInClicked()
        {
            if (currentTaskmaster == null || currentQuest == null) return;

            if (currentTaskmaster.TurnIn(currentQuest, inventory, weaponHolder))
            {
                RebuildQuestList();
                RefreshDetail();
            }
        }

        private void HandleAcceptClicked()
        {
            if (currentTaskmaster == null || currentQuest == null) return;

            if (!currentTaskmaster.AcceptQuest(currentQuest)) return;
            RebuildQuestList();
            RefreshDetail();
        }

        private void HandlePrimaryActionClicked()
        {
            if (currentTaskmaster == null || currentQuest == null) return;

            if (currentTaskmaster.CanTurnIn(currentQuest, inventory)) HandleTurnInClicked();
            else HandleAcceptClicked();
        }

        private static bool AnyOtherOpen()
        {
            foreach (var other in FindObjectsByType<TaskmasterUI>(FindObjectsSortMode.None))
            {
                if (other.IsOpen) return true;
            }
            return false;
        }

        private void OnDestroy()
        {
            // Statisches Flag sauber halten, falls dieses Panel im Scene-Wechsel zerstoert wird.
            TaskmasterUI.AnyOpen = AnyOtherOpen();
        }
    }
}

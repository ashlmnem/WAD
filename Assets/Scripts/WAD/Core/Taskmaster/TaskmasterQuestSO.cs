using System.Collections.Generic;
using UnityEngine;
using WAD.Core;
using WAD.Weapons;
using WAD.Weapons.Attachments;

namespace WAD.Taskmaster
{
    /// <summary>
    /// Status of a quest - managed at runtime by TaskmasterController.
    /// </summary>
    public enum QuestStatus
    {
        /// <summary>Not yet accepted.</summary>
        Available,
        /// <summary>Accepted, but requirements are not yet met.</summary>
        Active,
        /// <summary>All requirements met; ready to turn in.</summary>
        ReadyToTurnIn,
        /// <summary>Completed (no repetition).</summary>
        Completed
    }

    /// <summary>
    /// A Taskmaster quest. Create in the Editor via:
    /// Assets > Create > WAD > Taskmaster Quest
    /// </summary>
    [CreateAssetMenu(fileName = "Quest_", menuName = "WAD/Taskmaster Quest")]
    public class TaskmasterQuestSO : ScriptableObject
    {
        [Header("Identification")]
        [Tooltip("UNIQUE ID! Leaving this empty causes quests to overwrite each other.")]
        public string questId;
        public string title;
        [TextArea(2, 5)] public string description;

        [Header("Dialogue")]
        [TextArea(2, 5)]
        [Tooltip("What the Taskmaster says when offering this quest")]
        public string offerLine;
        [TextArea(2, 5)]
        [Tooltip("What the Taskmaster says when the player turns in the quest")]
        public string completionLine;
        [TextArea(2, 5)]
        [Tooltip("What the Taskmaster says while requirements are missing")]
        public string inProgressLine;

        [Header("Requirements (what the player must turn in)")]
        public List<ItemRequirement> requirements = new List<ItemRequirement>();

        [Header("Additional Requirements (optional)")]
        [Tooltip("How many enemies the player must kill for this quest (0 = no requirement)")]
        public int requiredKills = 0;
        [Tooltip("This RunState flag must be set (empty = no requirement)")]
        public string requiredFlag = "";

        [Header("Prerequisites")]
        [Tooltip("These quests must first be completed before this one appears")]
        public List<TaskmasterQuestSO> prerequisiteQuests = new List<TaskmasterQuestSO>();
        [Tooltip("Minimum level index in the run (0 = always available)")]
        public int requiredLevelIndex = 0;

        [Header("Reward: Items/Entities")]
        public List<ItemRequirement> itemRewards = new List<ItemRequirement>();

        [Header("Reward: Weapon/Attachment (optional)")]
        public WeaponSO weaponReward;
        public AttachmentSO attachmentReward;

        [Header("Reward: Combat Jet Fuel")]
        public float fuelReward = 0f;

        [Header("Miscellaneous")]
        [Tooltip("Can be turned in more than once")]
        public bool repeatable = false;
        [Tooltip("Short text for the quest list in the UI")]
        public string listSummary;

        public bool HasValidId => !string.IsNullOrEmpty(questId);

        /// <summary> Short line for the scrollable quest list. </summary>
        public string ListLabel => !string.IsNullOrEmpty(listSummary)
            ? listSummary
            : (string.IsNullOrEmpty(title) ? name : title);
    }
}

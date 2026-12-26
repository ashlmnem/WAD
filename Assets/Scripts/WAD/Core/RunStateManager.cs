using System.Collections.Generic;
using UnityEngine;

namespace WAD.Core
{
    /// <summary>
    /// Persistent state for a single run through WAD.
    /// Survives level changes (DontDestroyOnLoad) and is reset or committed
    /// on death or successful extraction.
    ///
    /// Design decision: Singleton instead of a ScriptableObject runtime set,
    /// because clear lifecycle events are needed here (run start/end).
    /// </summary>
    public class RunStateManager : MonoBehaviour
    {
        public static RunStateManager Instance { get; private set; }

        [Header("Run-Fortschritt")]
        public int currentLevelIndex = 1;
        public int levelsSurvivedThisRun = 0;
        [Tooltip("Wie viele Gegner der Spieler in diesem Run bereits getoetet hat (fuer Taskmaster-Aufgaben)")]
        public int killsThisRun = 0;

        /// <summary> Called when an enemy dies (see EnemyController). </summary>
        public void RegisterKill()
        {
            killsThisRun++;
        }

        [Header("Story-Flags (levelübergreifende Bedingungen)")]
        // Example: Level 2 -> affects Level 5 exits 3/4
        public HashSet<string> flags = new HashSet<string>();

        [Header("Inventar (nur das, was NACH Extraktion gesichert wird)")]
        public List<InventoryItem> carriedItems = new List<InventoryItem>();

        [Header("Gesichertes Inventar")]
        public List<InventoryItem> stashItems = new List<InventoryItem>();

        [Header("Kampfjet-Treibstoff (Punkt 2, ueber Taskmaster-Aufgaben verdient)")]
        public float jetFuel = 0f;

        public void AddFuel(float amount)
        {
            jetFuel += amount;
            Debug.Log($"[RunState] Treibstoff erhalten: +{amount} (gesamt: {jetFuel})");
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        // ---- Flags ----
        public void SetFlag(string flagId)
        {
            flags.Add(flagId);
            Debug.Log($"[RunState] Flag gesetzt: {flagId}");
        }

        public bool HasFlag(string flagId) => flags.Contains(flagId);

        // ---- Inventory ----
        public void AddItem(InventoryItem item)
        {
            carriedItems.Add(item);
        }

        public void RemoveItem(InventoryItem item)
        {
            carriedItems.Remove(item);
        }

        /// <summary>
        /// Called when the player dies: all loot from this run is lost.
        /// </summary>
        public void OnDeath()
        {
            Debug.Log("[RunState] Spieler gestorben - Run-Loot verloren.");
            carriedItems.Clear();
            flags.Clear();
            jetFuel = 0f;
            currentLevelIndex = 1;
            levelsSurvivedThisRun = 0;
            killsThisRun = 0;
            // The scene transition back to the main menu occurs through PlayerDeathSequence.Play().
        }

        /// <summary>
        /// Called when the player extracts successfully:
        /// loot is transferred to the persistent stash system (between runs).
        /// </summary>
        public void OnExtraction()
        {
            Debug.Log("[RunState] Extraktion erfolgreich - Loot gesichert.");
            foreach (var item in carriedItems)
            {
                if (item == null) continue;

                stashItems.Add(new InventoryItem
                {
                    itemId = item.itemId,
                    quantity = item.quantity
                });
            }

            carriedItems.Clear();
            flags.Clear();
            jetFuel = 0f;
            currentLevelIndex = 1;
            levelsSurvivedThisRun = 0;
            killsThisRun = 0;
        }

        /// <summary>
        /// Starts a fresh run from the main menu. IMPORTANT: Without this call,
        /// a new run carries over the previous run's state because this manager
        /// survives scene changes through DontDestroyOnLoad.
        /// </summary>
        public void BeginNewRun()
        {
            carriedItems.Clear();
            flags.Clear();
            jetFuel = 0f;
            currentLevelIndex = 1;
            levelsSurvivedThisRun = 0;
            killsThisRun = 0;
            Debug.Log("[RunState] Neuer Run gestartet.");
        }

        public void AdvanceToLevel(int levelIndex)
        {
            currentLevelIndex = levelIndex;
            levelsSurvivedThisRun++;

            // Every 5 levels: offer the extraction decision
            if (levelsSurvivedThisRun % 5 == 0)
            {
                ExtractionDecisionUI.Instance?.PromptDecision();
            }
        }
    }

    [System.Serializable]
    public class InventoryItem
    {
        public string itemId;
        public int quantity;
    }
}
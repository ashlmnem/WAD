using System.Collections.Generic;
using UnityEngine;
using WAD.Core;
using WAD.Inventory;
using WAD.Vehicles;

namespace WAD.Levels
{
    /// <summary>
    /// Reparaturadapter fuer den fliegbaren Jet. Teile werden ueber mehrere
    /// Interaktionen geliefert; nach der letzten Lieferung wird die echte
    /// JetController-Interaktion freigegeben statt den Spieler hochzuteleportieren.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class BrokenJetRepair : MonoBehaviour, IInteractable
    {
        [Header("Reparatur-Anforderungen")]
        public List<ItemRequirement> repairRequirements = new List<ItemRequirement>();

        [Header("Verknuepfter Exit (fuer die Ziel-Hoehe)")]
        [HideInInspector]
        public AltitudeExit altitudeExit;
        [HideInInspector]
        [Tooltip("Zusaetzlicher Sicherheitspuffer ueber der geforderten Mindesthoehe")]
        public float altitudeBuffer = 100f;
        [HideInInspector]
        public float climbDurationSeconds = 15f;

        private readonly Dictionary<string, int> delivered = new Dictionary<string, int>();
        private readonly Dictionary<string, int> requiredItems = new Dictionary<string, int>();
        private JetController jetController;

        public bool IsRepaired { get; private set; }
        public event System.Action OnRepaired;

        public string InteractionPrompt =>
            IsRepaired ? "F - Losfliegen" :
            $"F - Teile abgeben ({GetDeliveredCount()}/{GetTotalRequiredCount()})";

        private void Awake()
        {
            jetController = GetComponent<JetController>();
            if (jetController == null)
            {
                Debug.LogError($"[BrokenJetRepair:{name}] Kein JetController auf demselben Objekt.", this);
            }

            if (repairRequirements != null)
            {
                foreach (var requirement in repairRequirements)
                {
                    var item = requirement != null ? requirement.Item : null;
                    if (item == null || string.IsNullOrEmpty(item.ItemId) || requirement.quantity <= 0)
                    {
                        Debug.LogWarning($"[BrokenJetRepair:{name}] Ungueltige Reparaturanforderung wird ignoriert.", this);
                        continue;
                    }

                    requiredItems.TryGetValue(item.ItemId, out int current);
                    requiredItems[item.ItemId] = current + requirement.quantity;
                }
            }

            IsRepaired = requiredItems.Count == 0;
        }

        public void Interact(PlayerInteraction interactor)
        {
            if (interactor == null) return;

            if (!IsRepaired)
            {
                DeliverParts(interactor.inventory);
            }
            else
            {
                jetController?.Interact(interactor);
            }
        }

        private void DeliverParts(InventoryManager inventory)
        {
            if (inventory == null) return;
            bool deliveredAny = false;

            foreach (var requirement in requiredItems)
            {
                delivered.TryGetValue(requirement.Key, out int already);
                int stillNeeded = requirement.Value - already;
                if (stillNeeded <= 0) continue;

                int have = inventory.GetQuantity(requirement.Key);
                int toTake = Mathf.Min(have, stillNeeded);
                if (toTake <= 0) continue;

                if (inventory.RemoveItem(requirement.Key, toTake))
                {
                    delivered[requirement.Key] = already + toTake;
                    deliveredAny = true;
                }
            }

            if (deliveredAny)
            {
                Debug.Log($"[BrokenJetRepair] Teile abgeliefert ({GetDeliveredCount()}/{GetTotalRequiredCount()}).");
                CheckIfRepaired();
            }
            else
            {
                Debug.Log("[BrokenJetRepair] Keine passenden/noch benoetigten Teile im Inventar.");
            }
        }

        private void CheckIfRepaired()
        {
            foreach (var requirement in requiredItems)
            {
                delivered.TryGetValue(requirement.Key, out int got);
                if (got < requirement.Value) return;
            }

            IsRepaired = true;
            jetController?.repairSystem?.ForceRepaired();
            OnRepaired?.Invoke();
            Debug.Log("[BrokenJetRepair] Jet repariert - Einstieg und Flug freigegeben.");
        }

        private int GetDeliveredCount()
        {
            int total = 0;
            foreach (var kvp in delivered) total += kvp.Value;
            return total;
        }

        private int GetTotalRequiredCount()
        {
            int total = 0;
            foreach (var quantity in requiredItems.Values) total += quantity;
            return total;
        }
    }
}

using UnityEngine;
using WAD.Weapons;

namespace WAD.Inventory
{
    /// <summary>
    /// View-based interaction: raycast forward from the camera and use 'F' to trigger.
    /// Finds every IInteractable through a single lookup, so new station types
    /// (Taskmaster, weapon exchange, and others) do not need individual entries;
    /// they only need to implement IInteractable.
    /// </summary>
    public class PlayerInteraction : MonoBehaviour
    {
        [Header("Referenzen (von IInteractable-Implementierungen genutzt)")]
        public Camera playerCamera;
        public InventoryManager inventory;
        public PlayerWeaponHolder weaponHolder;

        [Header("Einstellungen")]
        public float interactionRange = 2.5f;
        public LayerMask interactableLayers = ~0;

        private IInteractable currentTarget;

        public event System.Action<string> OnLookAtInteractable;
        public event System.Action OnLookAwayFromInteractable;

        private void Update()
        {
            // No interaction while an inventory or menu window is open;
            // the raycast and 'F' action must not disturb the game in the background.
            if (WAD.Inventory.UI.InventoryUIController.IsOpen)
            {
                if (currentTarget != null)
                {
                    currentTarget = null;
                    OnLookAwayFromInteractable?.Invoke();
                }
                return;
            }

            UpdateLookTarget();

            if (Input.GetKeyDown(KeyCode.F) && currentTarget != null)
            {
                currentTarget.Interact(this);
            }

            if (Input.GetKeyDown(KeyCode.R) && currentTarget is WAD.Radio.RadioController radio)
            {
                radio.Toggle();
            }
        }

        private void UpdateLookTarget()
        {
            if (playerCamera == null) return;

            IInteractable hit = null;

            if (Physics.Raycast(playerCamera.transform.position, playerCamera.transform.forward,
                out RaycastHit rayHit, interactionRange, interactableLayers))
            {
                hit = rayHit.collider.GetComponentInParent<IInteractable>();

                // Loose WeaponController instances in the world must not be equippable
                // when they are the weapon currently held in hand.
                if (hit is WeaponController weaponHit && weaponHolder != null
                    && weaponHit.transform.parent == weaponHolder.weaponSocket)
                {
                    hit = null;
                }
            }

            if (hit != currentTarget)
            {
                currentTarget = hit;

                if (hit != null) OnLookAtInteractable?.Invoke(hit.InteractionPrompt);
                else OnLookAwayFromInteractable?.Invoke();
            }
        }
    }
}
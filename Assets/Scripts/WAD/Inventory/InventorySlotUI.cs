using UnityEngine;
using UnityEngine.UI;

namespace WAD.Inventory.UI
{
    /// <summary>
    /// Fills one inventory card. Every reference is optional, so parts of the
    /// prefab can be moved, restyled or deleted without touching code.
    /// </summary>
    [RequireComponent(typeof(Button))]
    public class InventorySlotUI : MonoBehaviour
    {
        [Header("References")]
        public Image iconImage;
        public Text nameText;
        public Text quantityText;
        [Tooltip("Background behind the quantity. Hidden together with the quantity.")]
        public GameObject quantityBadge;
        [Tooltip("Shown when the item has neither its own icon nor a fallback icon.")]
        public Text placeholderText;

        [Header("Appearance")]
        public Sprite fallbackIcon;
        [Tooltip("{quantity} is replaced.")]
        public string quantityFormat = "x{quantity}";
        [Tooltip("Show the badge for a stackable item even if there is only one.")]
        public bool showSingleQuantity = true;

        private string boundItemId;
        private System.Action<string> onClickCallback;

        private void Awake()
        {
            GetComponent<Button>().onClick.AddListener(HandleClick);
        }

        private void HandleClick()
        {
            onClickCallback?.Invoke(boundItemId);
        }

        public void Setup(IInventoryItem item, int quantity, System.Action<string> onClick)
        {
            boundItemId = item.ItemId;
            onClickCallback = onClick;

            Sprite sprite = item.Icon != null ? item.Icon : fallbackIcon;

            if (iconImage != null)
            {
                iconImage.sprite = sprite;
                iconImage.enabled = sprite != null;
            }

            if (placeholderText != null)
            {
                placeholderText.gameObject.SetActive(sprite == null);
                placeholderText.text = string.IsNullOrEmpty(item.DisplayName)
                    ? "?" : item.DisplayName.Substring(0, 1).ToUpperInvariant();
            }

            if (nameText != null) nameText.text = item.DisplayName;

            bool showQuantity = item.Stackable && (quantity > 1 || showSingleQuantity);

            if (quantityText != null)
            {
                quantityText.text = showQuantity
                    ? quantityFormat.Replace("{quantity}", quantity.ToString()) : "";
            }

            if (quantityBadge != null) quantityBadge.SetActive(showQuantity);
        }
    }
}

using UnityEngine;

namespace WAD.UI
{
    [System.Serializable]
    public class CompassMarker
    {
        public RectTransform rectTransform;
        [Tooltip("0=Norden, 90=Osten, 180=Sueden, 270=Westen")]
        public float degrees;
    }

    /// <summary>
    /// Sliding compass strip inspired by Arma/Tarkov: letters move horizontally
    /// based on the camera's viewing direction. Create the marker objects
    /// (Text "N", "E", "S", "W") in the canvas yourself; the script only positions them.
    /// </summary>
    public class CompassUI : MonoBehaviour
    {
        [Header("Referenzen")]
        public Transform playerCameraOrRoot; // Camera or Player root, depending on what determines the viewing direction

        [Header("Marker (N/E/S/W, ggf. auch NE/SE/SW/NW)")]
        public CompassMarker[] markers;

        [Header("Darstellung")]
        [Tooltip("Wie viele Grad Blickfeld ueber die volle Breite des Kompass-Containers abgebildet werden")]
        public float visibleDegreesRange = 180f;
        public float containerWidthPixels = 500f;

        private void Update()
        {
            if (playerCameraOrRoot == null || markers == null) return;

            float currentYaw = playerCameraOrRoot.eulerAngles.y;

            foreach (var marker in markers)
            {
                if (marker == null || marker.rectTransform == null) continue;

                float delta = Mathf.DeltaAngle(currentYaw, marker.degrees);
                float x = (delta / visibleDegreesRange) * containerWidthPixels;

                Vector2 pos = marker.rectTransform.anchoredPosition;
                pos.x = x;
                marker.rectTransform.anchoredPosition = pos;

                // Hide outside the visible area (if no mask object is used)
                bool visible = Mathf.Abs(delta) <= visibleDegreesRange * 0.55f;
                marker.rectTransform.gameObject.SetActive(visible);
            }
        }
    }
}

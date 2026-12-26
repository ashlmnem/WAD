using UnityEngine;

namespace WAD.Weapons
{
    /// <summary>
    /// Moves a visual projectile from the muzzle point to the impact point.
    /// Automatically creates a visible Unlit material if none is assigned,
    /// which is the most common cause of "invisible" tracers.
    /// </summary>
    public class Tracer : MonoBehaviour
    {
        public float speed = 300f;
        public LineRenderer lineRenderer;
        public Color tracerColor = new Color(1f, 0.75f, 0.2f); // warm yellow-orange
        [Tooltip("Mindestdauer in Sekunden, damit der Tracer auch bei sehr hoher Geschwindigkeit sichtbar bleibt")]
        public float minVisibleDuration = 0.05f;

        private Vector3 startPoint;
        private Vector3 targetPoint;
        private float travelDistance;
        private float traveled;
        private float effectiveSpeed;

        // Hard lifetime safeguard: if a tracer is created without valid Init()
        // or never completes (degenerate path), it destroys itself
        // instead of remaining permanently as an invisible object/LineRenderer (leak).
        private float lifeTimer;
        [Tooltip("Sicherheits-Lebensdauer in Sekunden; Tracer loest sich zuverlaessig auf, auch wenn der Flug nie abgeschlossen wird.")]
        public float maxLifetime = 4f;

        private static readonly System.Collections.Generic.Dictionary<Color, Material> fallbackMaterials =
            new System.Collections.Generic.Dictionary<Color, Material>();

        private static Material GetFallbackMaterial(Color color)
        {
            if (fallbackMaterials.TryGetValue(color, out Material cached) && cached != null) return cached;

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Sprites/Default");

            Material mat = new Material(shader) { name = "Tracer_Fallback (runtime)" };
            if (mat.HasProperty("_Color")) mat.color = color;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);

            fallbackMaterials[color] = mat;
            return mat;
        }

        // When domain reload is disabled (Enter Play Mode Options), static materials would otherwise survive play sessions.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => fallbackMaterials.Clear();

        private void Awake()
        {
            if (lineRenderer == null) lineRenderer = GetComponent<LineRenderer>();

            if (lineRenderer != null)
            {
                // If no material is assigned, use a shared visible fallback material.
                // Previously, every tracer (= every shot) created a NEW material
                // and never destroyed it, causing a continuous memory leak during automatic fire.
                if (lineRenderer.sharedMaterial == null)
                {
                    lineRenderer.sharedMaterial = GetFallbackMaterial(tracerColor);
                }

                if (lineRenderer.startWidth <= 0.001f) lineRenderer.startWidth = 0.03f;
                if (lineRenderer.endWidth <= 0.001f) lineRenderer.endWidth = 0.03f;

                lineRenderer.startColor = tracerColor;
                lineRenderer.endColor = tracerColor;
            }
        }

        public void Init(Vector3 start, Vector3 target, float travelSpeed)
        {
            startPoint = start;
            targetPoint = target;
            travelDistance = Vector3.Distance(start, target);
            traveled = 0f;
            lifeTimer = 0f;

            // Guarantees a minimum visibility duration, even at high muzzle velocity
            float minSpeed = travelDistance / minVisibleDuration;
            effectiveSpeed = Mathf.Min(travelSpeed, minSpeed);
            if (effectiveSpeed <= 0f) effectiveSpeed = 50f;

            // Degenerate path (start == target): never let it run at 0, or
            // t will never reach 1. Show it as a micro-flash and destroy it immediately.
            if (travelDistance <= 0.001f) travelDistance = 1f;

            transform.position = startPoint;
            if (target != start) transform.rotation = Quaternion.LookRotation((target - start).normalized);

            if (lineRenderer != null)
            {
                lineRenderer.positionCount = 2;
                lineRenderer.useWorldSpace = true;
                lineRenderer.SetPosition(0, startPoint);
                lineRenderer.SetPosition(1, startPoint);
            }
        }

        private void Update()
        {
            lifeTimer += Time.deltaTime;

            // Hard safeguard: whether or not the flight completes, the tracer
            // reliably destroys itself after maxLifetime.
            if (lifeTimer >= maxLifetime || travelDistance <= 0.001f)
            {
                Destroy(gameObject);
                return;
            }

            traveled += effectiveSpeed * Time.deltaTime;
            float t = Mathf.Clamp01(traveled / Mathf.Max(0.01f, travelDistance));

            transform.position = Vector3.Lerp(startPoint, targetPoint, t);

            if (lineRenderer != null)
            {
                Vector3 tailPoint = Vector3.Lerp(startPoint, targetPoint, Mathf.Max(0f, t - 0.08f));
                lineRenderer.SetPosition(0, tailPoint);
                lineRenderer.SetPosition(1, transform.position);
            }

            if (t >= 1f)
            {
                Destroy(gameObject);
            }
        }
    }
}
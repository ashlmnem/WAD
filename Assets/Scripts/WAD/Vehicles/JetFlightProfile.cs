using UnityEngine;

namespace WAD.Vehicles
{
    /// <summary>
    /// Jet flight behavior; all values are configurable in the Inspector.
    /// Create in the Editor via Assets > Create > WAD > Jet Flight Profile.
    /// </summary>
    [CreateAssetMenu(fileName = "JetFlight_", menuName = "WAD/Jet Flight Profile")]
    public class JetFlightProfile : ScriptableObject
    {
        [Header("Engine")]
        [Tooltip("Thrust at a standstill (m/s^2)")]
        public float baseThrust = 22f;
        [Tooltip("Maximum forward speed (m/s)")]
        public float maxForwardSpeed = 160f;
        [Tooltip("Reverse/braking acceleration")]
        public float brakeAcceleration = 40f;
        [Tooltip("Afterburner multiplier (Shift)")]
        public float afterburnerMultiplier = 1.8f;
        [Tooltip("How quickly thrust responds to changes (inertia)")]
        public float throttleResponse = 1.2f;

        [Header("Control - Yaw/Pitch/Roll")]
        [Tooltip("Yaw rate (degrees/s) at full rudder input")]
        public float yawRate = 45f;
        [Tooltip("Pitch rate (degrees/s) at full elevator input")]
        public float pitchRate = 60f;
        [Tooltip("Roll rate (degrees/s) at full aileron input")]
        public float rollRate = 120f;
        [Tooltip("How sluggish the control surfaces respond - higher is more direct")]
        public float controlResponse = 3.5f;
        [Tooltip("Automatic roll stabilization (0 = none, 1 = strong)")]
        [Range(0f, 1f)] public float rollAutoLevel = 0.35f;

        [Header("Lift & Hover")]
        [Tooltip("How strongly the jet descends without forward flight (0 = hovers, 1 = falls immediately)")]
        [Range(0f, 1f)] public float gravityInfluence = 0.25f;
        [Tooltip("Vertical thrust for vertical takeoff/landing (VTOL). 0 = off.")]
        public float verticalThrust = 14f;

        [Header("Ground & Collision")]
        [Tooltip("Height above ground at which landing gear contact applies")]
        public float groundProximity = 2.5f;
        [Tooltip("Radius for the aircraft collision check")]
        public float collisionRadius = 3f;
        [Tooltip("Impact speed at which the jet takes damage (m/s)")]
        public float crashSpeedThreshold = 45f;

        [Header("Start Sequence")]
        [Tooltip("Duration of engine startup before the player can control the jet")]
        public float engineStartupSeconds = 4f;
        [Tooltip("Duration of engine shutdown when exiting")]
        public float engineShutdownSeconds = 2f;
        [Tooltip("Can the jet take off vertically (VTOL)?")]
        public bool canVerticalTakeOff = true;
        [Tooltip("Minimum speed for a conventional takeoff (without VTOL)")]
        public float takeoffSpeed = 45f;

        [Header("Camera")]
        [Tooltip("Cockpit/chase camera position relative to the aircraft")]
        public Vector3 cameraLocalOffset = new Vector3(0f, 1.6f, 0.6f);
        [Tooltip("Field of view in the jet")]
        public float cameraFOV = 70f;

        [Header("Fuel")]
        [Tooltip("Consumption per second at full throttle. 0 = unlimited.")]
        public float fuelBurnPerSecond = 0.35f;
        [Tooltip("Afterburner consumes proportionally more")]
        public bool afterburnerBurnsExtra = true;
    }
}

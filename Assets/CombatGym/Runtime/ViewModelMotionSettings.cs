using UnityEngine;

namespace Jimmy.Combat
{
    // Tuning for the procedural viewmodel motion (ViewModelRig). Edit the asset during Play Mode to tune live.
    // Angles in degrees, offsets in metres (camera space: +X right, +Y up, +Z forward).
    [CreateAssetMenu(menuName = "Jimmy/Combat/Viewmodel Motion")]
    public sealed class ViewModelMotionSettings : ScriptableObject
    {
        [Tooltip("Master scale for every effect. 0 = static viewmodel (comfort).")]
        [Range(0, 2)] public float intensity = 1f;
        [Tooltip("Seconds. Low-pass on look rate and velocity before they drive the gun. Per-frame mouse deltas are noisy " +
                 "(and velocity only changes on physics steps), so without it the gun shivers. 0 = raw.")]
        [Range(0, 0.2f)] public float inputSmoothing = 0.05f;

        [Header("Look sway (the gun lags behind the view)")]
        [Tooltip("Degrees of lag per degree/second of look rate.")]
        [Min(0)] public float swayRotation = 0.02f;
        [Min(0)] public float swayRoll = 0.012f;
        [Tooltip("Metres of lag per degree/second of look rate.")]
        [Min(0)] public float swayPosition = 0.0004f;
        [Tooltip("Soft limits. At 0.6 m from the camera the screen is about 1.95 m wide (16:9), so 0.12 m is ~6% of it to each side.")]
        [Min(0)] public float maxSwayAngle = 8f;
        [Min(0)] public float maxSwayOffset = 0.12f;
        [Tooltip("Vertical sway relative to horizontal. The gun rests low, so full travel would push it off-screen when looking up.")]
        [Range(0, 1)] public float verticalSway = 0.5f;
        [Tooltip("Lower = the gun floats further behind and swings back later.")]
        [Min(0.1f)] public float swayFrequency = 6f;
        [Tooltip("Below 1 the gun swings slightly past its rest pose when the view stops.")]
        [Range(0.05f, 2f)] public float swayDamping = 0.7f;

        [Header("Movement")]
        [Tooltip("Metres of drift per m/s of velocity (the gun trails the body).")]
        [Min(0)] public float velocityLag = 0.0028f;
        [Min(0)] public float maxVelocityLag = 0.045f;
        [Tooltip("Roll per m/s of sideways velocity (lean into the strafe).")]
        [Min(0)] public float strafeRoll = 0.45f;
        [Min(0)] public float maxStrafeRoll = 6f;
        [Tooltip("Down-offset per m/s of vertical speed while airborne (rising lowers the gun).")]
        [Min(0)] public float airLift = 0.0025f;
        [Tooltip("Softness of every movement reaction (start, stop, strafe, jump, landing, slide). Lower = softer and slower.")]
        [Min(0.1f)] public float moveFrequency = 3f;
        [Tooltip("1 = settles without swinging back.")]
        [Range(0.05f, 2f)] public float moveDamping = 0.85f;

        [Header("Walk / run bob (grounded, not sliding)")]
        [Tooltip("Left-right swings per second when walking slowly / at full run (each swing = two steps).")]
        [Min(0)] public float walkCadence = 0.8f;
        [Min(0)] public float runCadence = 1.25f;
        [Tooltip("Metres at full run: sideways, vertical.")]
        public Vector2 bobAmplitude = new Vector2(0.02f, 0.009f);
        [Min(0)] public float bobYaw = 0.8f;
        [Min(0)] public float bobRoll = 1.6f;
        [Min(0)] public float bobPitch = 0.5f;
        [Tooltip("Radians the rotation trails the position.")]
        [Range(0, 1.5f)] public float bobFollow = 0.6f;
        [Tooltip("How quickly the bob fades in and out (per second).")]
        [Min(0.1f)] public float bobBlend = 5f;

        [Header("Landing")]
        [Tooltip("Peak downward kick (m) per m/s of landing speed.")]
        [Min(0)] public float landingDip = 0.004f;
        [Min(0)] public float landingPitch = 0.4f;
        [Min(0)] public float maxLandingSpeed = 25f;

        [Header("Movement states")]
        public Vector3 slideOffset = new Vector3(-0.04f, -0.035f, -0.02f);
        public float slideRoll = 14f;
        public Vector3 crouchOffset = new Vector3(0f, -0.015f, 0f);
        [Tooltip("Push away from the wall while wall-running.")]
        [Min(0)] public float wallRunOffset = 0.035f;
        public float wallRunRoll = 10f;
        [Tooltip("How far the gun turns towards the grapple anchor (0..1).")]
        [Range(0, 1)] public float grappleAim = 0.3f;
        [Min(0.1f)] public float grappleAimSpeed = 8f;

        [Header("Recoil (per unit of WeaponDefinition.viewKick)")]
        [Min(0)] public float recoilBack = 0.035f;
        [Min(0)] public float recoilPitch = 5f;
        [Min(0)] public float recoilYaw = 1.2f;
        [Min(0)] public float recoilRise = 0.006f;

        [Header("Springs (heavier weapons divide frequency by sqrt(viewModelWeight))")]
        [Min(0.1f)] public float positionFrequency = 9f;
        [Min(0.1f)] public float rotationFrequency = 11f;
        [Range(0.05f, 2f)] public float damping = 0.6f;
        [Tooltip("Safety clamp on the offset from movement, bob, landing and recoil (look sway has its own limits).")]
        [Min(0)] public float maxOffset = 0.12f;
    }
}

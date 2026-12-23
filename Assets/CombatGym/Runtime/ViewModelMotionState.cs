using UnityEngine;

namespace Jimmy.Combat
{
    public struct ViewModelInputs
    {
        public Vector2 lookDelta;        // degrees this frame: x = yaw change (+ right), y = pitch change (+ looking down)
        public Vector3 localVelocity;    // m/s in the yaw frame: x right, y up, z forward
        public bool grounded, sliding, crouching;
        public int wallSide;             // -1 wall on the left, +1 wall on the right, 0 none
        public bool grappling;
        public Vector3 grappleDirection; // towards the anchor, in camera space
        public float runSpeed;           // reference ground speed for full bob
        public float weight;             // WeaponDefinition.viewModelWeight
        public float kick;               // summed viewKick of the shots fired this frame
        public float lookDeltaTime;      // real (unscaled) frame time for the look rate; 0 = use dt
        public float aspect;             // screen width / height; widens horizontal sway on ultrawide. 0 = 16:9
    }

    public struct ViewModelPose
    {
        public Vector3 position;
        public Quaternion rotation;
    }

    // Pure, frame-rate independent viewmodel motion (no scene access; unit-tested).
    // Targets come from look rate, velocity and movement state; damped springs chase them; landing and recoil
    // are impulses on the springs; the walk bob is layered on top.
    public sealed class ViewModelMotionState
    {
        public Vector3 Position, PositionVelocity;   // spring state (m, m/s)
        public Vector3 Euler, EulerVelocity;         // spring state (deg, deg/s), camera-space x/y/z
        // Look sway has its own slower, wider springs so the gun glides across the screen while recoil stays snappy.
        public Vector3 SwayPosition, SwayPositionVelocity, SwayEuler, SwayEulerVelocity;
        // Body movement (start / stop, strafe, jump, landing, slide...) eases on its own soft springs, never on the recoil ones.
        public Vector3 MovePosition, MovePositionVelocity, MoveEuler, MoveEulerVelocity;
        public float BobPhase { get; private set; }
        private float bobWeight, grappleBlend;
        private bool wasGrounded = true;
        private float airVerticalSpeed;
        private int recoilSide = 1;
        private Vector2 smoothedRate;
        private Vector3 smoothedVelocity;
        private bool filterPrimed;
        private ViewModelPose lastPose = new ViewModelPose { rotation = Quaternion.identity };
        public ViewModelPose LastPose => lastPose;

        public const float MaxLookDeltaPerFrame = 45f;   // larger jumps are teleports / respawns, not look motion

        public void Reset()
        {
            Position = PositionVelocity = Euler = EulerVelocity = Vector3.zero;
            SwayPosition = SwayPositionVelocity = SwayEuler = SwayEulerVelocity = Vector3.zero;
            MovePosition = MovePositionVelocity = MoveEuler = MoveEulerVelocity = Vector3.zero;
            BobPhase = bobWeight = grappleBlend = 0f; wasGrounded = true; airVerticalSpeed = 0f;
            lastPose = new ViewModelPose { rotation = Quaternion.identity };
            smoothedRate = Vector2.zero; smoothedVelocity = Vector3.zero; filterPrimed = false;
        }

        public ViewModelPose Step(in ViewModelInputs input, ViewModelMotionSettings s, float dt)
        {
            dt = Mathf.Clamp(dt, 0f, 0.05f);
            if (s == null) return lastPose = new ViewModelPose { rotation = Quaternion.identity };
            if (dt <= 0f) return lastPose;   // paused: hold the pose
            float k = s.intensity;
            float weight = Mathf.Max(0.1f, input.weight <= 0f ? 1f : input.weight);
            float lightness = 1f / weight;

            // --- targets ---------------------------------------------------------------------------------------
            Vector2 look = input.lookDelta;
            if (Mathf.Abs(look.x) > MaxLookDeltaPerFrame || Mathf.Abs(look.y) > MaxLookDeltaPerFrame) look = Vector2.zero;
            float lookDt = input.lookDeltaTime > 0f ? Mathf.Clamp(input.lookDeltaTime, 0.001f, 0.05f) : dt;
            Vector2 rate = look / lookDt;
            Vector3 v = input.localVelocity;
            if (s.inputSmoothing > 0f)
            {
                if (!filterPrimed) { smoothedVelocity = v; filterPrimed = true; }
                smoothedRate = Vector2.Lerp(smoothedRate, rate, 1f - Mathf.Exp(-lookDt / s.inputSmoothing));
                smoothedVelocity = Vector3.Lerp(smoothedVelocity, v, 1f - Mathf.Exp(-dt / s.inputSmoothing));
                rate = smoothedRate; v = smoothedVelocity;
            }
            else { smoothedRate = rate; smoothedVelocity = v; filterPrimed = true; }
            // Soft limits: fast flicks keep travelling further instead of hitting a wall. The rig pivots on the camera,
            // so yaw / pitch also carry the gun across the screen.
            Vector2 swayRate = rate * lightness;
            float vertical = s.verticalSway;
            var swayEuler = new Vector3(
                SoftLimit(-swayRate.y * s.swayRotation, s.maxSwayAngle) * vertical,
                SoftLimit(-swayRate.x * s.swayRotation, s.maxSwayAngle),
                SoftLimit(-swayRate.x * s.swayRoll, s.maxSwayAngle));
            float wide = input.aspect > 0f ? Mathf.Clamp(input.aspect * 9f / 16f, 0.5f, 2f) : 1f;
            var swayPosition = new Vector3(
                SoftLimit(-swayRate.x * s.swayPosition, s.maxSwayOffset) * wide,
                SoftLimit(swayRate.y * s.swayPosition, s.maxSwayOffset) * vertical, 0f);

            var euler = Vector3.zero;
            var position = new Vector3(
                Mathf.Clamp(-v.x * s.velocityLag, -s.maxVelocityLag, s.maxVelocityLag), 0f,
                Mathf.Clamp(-v.z * s.velocityLag, -s.maxVelocityLag, s.maxVelocityLag));
            if (!input.grounded) position.y += Mathf.Clamp(-v.y * s.airLift, -s.maxVelocityLag, s.maxVelocityLag);
            euler.z += Mathf.Clamp(-v.x * s.strafeRoll, -s.maxStrafeRoll, s.maxStrafeRoll);

            if (input.sliding) { position += s.slideOffset; euler.z += s.slideRoll; }
            else if (input.crouching) position += s.crouchOffset;
            if (input.wallSide != 0)
            {
                position.x -= input.wallSide * s.wallRunOffset;
                euler.z += input.wallSide * s.wallRunRoll;
            }

            // --- impulses ------------------------------------------------------------------------------------
            // Expressed as the desired peak displacement; converted to the spring velocity kick that peaks there.
            float stiffness = 1f / Mathf.Sqrt(weight);
            float gain = ImpulseGain(s.damping);
            float wPos = Mathf.PI * 2f * s.positionFrequency * stiffness, wRot = Mathf.PI * 2f * s.rotationFrequency * stiffness;
            if (input.grounded && !wasGrounded)
            {
                float impact = Mathf.Clamp(-airVerticalSpeed, 0f, s.maxLandingSpeed);
                float soft = Mathf.PI * 2f * s.moveFrequency * stiffness * ImpulseGain(s.moveDamping);
                MovePositionVelocity.y -= impact * s.landingDip * k * soft;
                MoveEulerVelocity.x += impact * s.landingPitch * k * soft;
            }
            if (!input.grounded) airVerticalSpeed = input.localVelocity.y;   // raw: impact speed must not be filtered
            wasGrounded = input.grounded;

            if (input.kick > 0f)
            {
                float kick = input.kick * k;   // viewKick is already per weapon
                PositionVelocity += new Vector3(0f, s.recoilRise, -s.recoilBack) * (kick * wPos * gain);
                EulerVelocity += new Vector3(-s.recoilPitch, s.recoilYaw * recoilSide, 0f) * (kick * wRot * gain);
                recoilSide = -recoilSide;
            }

            // --- springs ------------------------------------------------------------------------------------
            Spring(ref Position, ref PositionVelocity, Vector3.zero, s.positionFrequency * stiffness, s.damping, dt);
            Spring(ref Euler, ref EulerVelocity, Vector3.zero, s.rotationFrequency * stiffness, s.damping, dt);
            Spring(ref MovePosition, ref MovePositionVelocity, position * k, s.moveFrequency * stiffness, s.moveDamping, dt);
            Spring(ref MoveEuler, ref MoveEulerVelocity, euler * k, s.moveFrequency * stiffness, s.moveDamping, dt);
            Spring(ref SwayPosition, ref SwayPositionVelocity, swayPosition * k, s.swayFrequency * stiffness, s.swayDamping, dt);
            Spring(ref SwayEuler, ref SwayEulerVelocity, swayEuler * k, s.swayFrequency * stiffness, s.swayDamping, dt);

            // --- bob ----------------------------------------------------------------------------------------
            float planar = new Vector2(v.x, v.z).magnitude;
            bool bobbing = input.grounded && !input.sliding;
            float targetBob = bobbing ? Mathf.Clamp01(planar / Mathf.Max(0.1f, input.runSpeed)) : 0f;
            // A big look sway takes over from the bob, so the two never fight each other.
            targetBob *= 1f - 0.6f * Mathf.Clamp01(swayPosition.magnitude / Mathf.Max(0.001f, s.maxSwayOffset));
            bobWeight = Mathf.Lerp(bobWeight, targetBob, 1f - Mathf.Exp(-s.bobBlend * dt));
            // Cadence, not distance: at 10 m/s a distance-based bob would shake several times a second.
            float cadence = Mathf.Lerp(s.walkCadence, s.runCadence, planar / Mathf.Max(0.1f, input.runSpeed)) * Mathf.Clamp01(planar / 1.5f);
            if (bobbing) BobPhase = Mathf.Repeat(BobPhase + cadence * Mathf.PI * 2f * dt, Mathf.PI * 2f);

            // --- grapple aim --------------------------------------------------------------------------------
            grappleBlend = Mathf.MoveTowards(grappleBlend, input.grappling ? 1f : 0f, s.grappleAimSpeed * dt);
            var aim = Quaternion.identity;
            if (grappleBlend > 0f && input.grappleDirection.sqrMagnitude > 1e-6f)
                aim = Quaternion.Slerp(Quaternion.identity,
                    Quaternion.FromToRotation(Vector3.forward, input.grappleDirection.normalized), s.grappleAim * grappleBlend * k);

            return lastPose = Pose(s, bobWeight * k, aim);
        }

        private ViewModelPose Pose(ViewModelMotionSettings s, float bob, Quaternion aim)
        {
            Vector3 position = Position + MovePosition, euler = Euler + MoveEuler;
            if (s != null && bob > 0f)
            {
                // Pendulum arc: lowest in the middle, highest at the sides. The rotation follows a little later than
                // the position (like the look sway), which is what makes the swing read as weight instead of shaking.
                float late = BobPhase - s.bobFollow;
                position += new Vector3(Mathf.Sin(BobPhase) * s.bobAmplitude.x, -Mathf.Cos(BobPhase * 2f) * s.bobAmplitude.y, 0f) * bob;
                euler += new Vector3(Mathf.Cos(late * 2f) * s.bobPitch, Mathf.Sin(late) * s.bobYaw, -Mathf.Sin(late) * s.bobRoll) * bob;
            }
            if (s != null) position = Vector3.ClampMagnitude(position, s.maxOffset);
            // Sway has its own limits (maxSwayOffset), so it is added after the safety clamp.
            return new ViewModelPose { position = position + SwayPosition, rotation = aim * Quaternion.Euler(euler + SwayEuler) };
        }

        // Linear for small values, eases towards +-limit for large ones.
        public static float SoftLimit(float value, float limit) =>
            limit <= 0f ? 0f : limit * (float)System.Math.Tanh(value / limit);

        // Velocity kick (in units of peak * w) that makes a spring at rest reach exactly `peak`.
        public static float ImpulseGain(float damping)
        {
            if (damping >= 1f) return 2.7182818f;                 // critical: peak = v0 / (w e)
            float d = Mathf.Sqrt(1f - damping * damping);
            return Mathf.Exp(damping / d * Mathf.Atan2(d, damping));
        }

        // Damped spring towards a constant target. Exact closed form when underdamped, so the motion is
        // identical at any frame rate; fine sub-steps otherwise.
        public static void Spring(ref Vector3 x, ref Vector3 velocity, Vector3 target, float frequency, float damping, float dt)
        {
            float w = Mathf.PI * 2f * frequency;
            if (damping < 1f)
            {
                float wd = w * Mathf.Sqrt(1f - damping * damping);
                float e = Mathf.Exp(-damping * w * dt), c = Mathf.Cos(wd * dt), sn = Mathf.Sin(wd * dt);
                Vector3 x0 = x - target, v0 = velocity;
                x = target + e * (x0 * c + (v0 + damping * w * x0) * (sn / wd));
                velocity = e * (v0 * c - (damping * w * v0 + w * w * x0) * (sn / wd));
                return;
            }
            int steps = Mathf.Max(1, Mathf.CeilToInt(dt / 0.002f));
            float h = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                velocity += (w * w * (target - x) - 2f * damping * w * velocity) * h;
                x += velocity * h;
            }
        }
    }
}

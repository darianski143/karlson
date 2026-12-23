using Jimmy.Movement;
using UnityEngine;

namespace Jimmy.Combat
{
    // Procedural viewmodel motion: an empty child of the player camera that held weapons are parented to.
    // Weapons keep animating their own local pose (flip reload, recovery); the rig only adds sway, bob, lean,
    // landing and recoil on top, so muzzle / hitscan logic stays camera-relative.
    [DisallowMultipleComponent]
    public sealed class ViewModelRig : MonoBehaviour
    {
        public const string RigName = "ViewModel Rig";
        [Tooltip("Optional override; otherwise PlayerCombat.tuning.viewModelMotion, then built-in defaults.")]
        public ViewModelMotionSettings settings;

        public ViewModelMotionState Motion { get; } = new ViewModelMotionState();
        public ViewModelMotionSettings ActiveSettings =>
            settings != null ? settings : combat != null && combat.tuning != null && combat.tuning.viewModelMotion != null
                ? combat.tuning.viewModelMotion : Defaults;

        private RigidbodyMotor motor;
        private FpsInputView view;
        private PlayerCombat combat;
        private float lastYaw, lastPitch;
        private int lastShots;
        private bool primed;

        private static ViewModelMotionSettings defaults;
        private static ViewModelMotionSettings Defaults
        {
            get
            {
                if (defaults == null)
                {
                    defaults = ScriptableObject.CreateInstance<ViewModelMotionSettings>();
                    defaults.name = "Viewmodel motion (defaults)";
                    defaults.hideFlags = HideFlags.HideAndDontSave;
                }
                return defaults;
            }
        }

        public static ViewModelRig Ensure(Transform camera, GameObject owner)
        {
            if (camera == null) return null;
            var existing = camera.Find(RigName);
            var rig = existing != null ? existing.GetComponent<ViewModelRig>() : null;
            if (rig == null)
            {
                var go = existing != null ? existing.gameObject : new GameObject(RigName);
                if (existing == null) go.transform.SetParent(camera, false);
                go.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                rig = go.AddComponent<ViewModelRig>();
            }
            rig.Bind(owner);
            return rig;
        }

        public void Bind(GameObject owner)
        {
            if (owner == null) return;
            motor = owner.GetComponent<RigidbodyMotor>();
            view = owner.GetComponent<FpsInputView>();
            combat = owner.GetComponent<PlayerCombat>();
        }

        public void ResetMotion()
        {
            Motion.Reset(); primed = false;
            transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        }

        private void OnDisable() => ResetMotion();

        private void LateUpdate()
        {
            if (view == null || motor == null) { Bind(transform.root.gameObject); if (view == null || motor == null) return; }
            float yaw = view.Yaw, pitch = view.Pitch;
            int shots = combat != null ? combat.ShotsFired : 0;
            if (!primed) { lastYaw = yaw; lastPitch = pitch; lastShots = shots; primed = true; }

            var weapon = combat != null ? combat.Equipped : null;
            var traversal = motor.Traversal;
            var input = new ViewModelInputs
            {
                lookDelta = new Vector2(Mathf.DeltaAngle(lastYaw, yaw), Mathf.DeltaAngle(lastPitch, pitch)),
                localVelocity = Quaternion.Inverse(Quaternion.Euler(0f, yaw, 0f)) * motor.Velocity,
                grounded = motor.IsGrounded,
                sliding = motor.State == MovementState.Sliding,
                crouching = motor.IsCrouching,
                wallSide = traversal != null && traversal.IsWallRunning ? traversal.WallSide : 0,
                grappling = traversal != null && traversal.IsGrappling,
                runSpeed = motor.settings != null ? motor.settings.groundSpeed : 10f,
                weight = weapon != null ? weapon.viewModelWeight : 1f,
                kick = weapon != null && shots > lastShots ? (shots - lastShots) * weapon.viewKick *
                    (weapon.fireAnimation != null ? weapon.fireAnimation.springRecoil : 1f) : 0f,
                lookDeltaTime = Time.unscaledDeltaTime,
                aspect = view.playerCamera != null ? view.playerCamera.aspect : 0f,
            };
            if (input.grappling && transform.parent != null)
                input.grappleDirection = transform.parent.InverseTransformDirection(traversal.AnchorPoint - transform.parent.position);
            lastYaw = yaw; lastPitch = pitch; lastShots = shots;

            var pose = Motion.Step(input, ActiveSettings, Time.deltaTime);
            // The weapon's own fire animation turns around its grip, underneath the sway / bob pose.
            var held = combat != null ? combat.EquippedInstance : null;
            if (held != null && held.FireAnimator != null && weapon.fireAnimation != null)
            {
                float k = ActiveSettings.intensity;
                var kick = Quaternion.Euler(held.FireAnimator.State.BodyEuler * k);
                Vector3 grip = held.HeldGripPoint;
                pose.position += pose.rotation * (grip - kick * grip + held.FireAnimator.State.BodyPosition * k);
                pose.rotation *= kick;
            }
            transform.SetLocalPositionAndRotation(pose.position, pose.rotation);
        }
    }
}

using UnityEngine;
using UnityEngine.InputSystem;

namespace Jimmy.Movement
{
    public sealed class MovementTelemetry : MonoBehaviour
    {
        public RigidbodyMotor motor;
        public bool visible = true;
        [Tooltip("Text refreshes per second. OnGUI runs several times a frame; rebuilding the string every call made ~5 KB of garbage per frame and periodic GC hitches.")]
        [Range(1, 60)] public float refreshRate = 10f;
        private string text = "";
        private float nextRefresh;
        private const string Help =
            "WASD / stick: move | mouse / stick: look | Space / A: jump\n" +
            "C / Ctrl / B: crouch + slide | RMB / LB: hold grapple\n" +
            "T: reset | F3: telemetry | Esc: release cursor | click: capture";

        private void Update()
        {
            if (Keyboard.current?.f3Key.wasPressedThisFrame == true) visible = !visible;
            if (!visible || motor == null || Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + 1f / refreshRate;
            var traversal = motor.Traversal;
            string extra = traversal == null ? "" :
                $"Wall side {traversal.WallSide}   Used walls {traversal.UsedWallCount}\n" +
                $"Rope {traversal.RopeDistance:F1}/{traversal.RopeLength:F1} m   Tangent {traversal.TangentialSpeed:F1} m/s\n";
            text = $"Horizontal {motor.PlanarSpeed:F2}   Vertical {motor.Velocity.y:F2}   Total {motor.Velocity.magnitude:F2} m/s\n" +
                   $"State {motor.State}   Ground {motor.IsGrounded}\n" + extra + Help;
        }

        private void OnGUI()
        {
            if (!visible || motor == null) return;
            GUI.Box(new Rect(16, 16, 500, 210), "JIMMY / MOVEMENT LAB 02");
            GUI.Label(new Rect(30, 44, 476, 178), text);
        }
    }
}

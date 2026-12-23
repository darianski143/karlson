using UnityEngine;

namespace Jimmy.Facility
{
    public static class FacilityGrid
    {
        public const float Fine = 2f;
        public const float Coarse = 4f;

        public static float Snap(float value, float step) =>
            step > 0f ? Mathf.Round(value / step) * step : value;

        // Snaps X/Z to the grid; Y is snapped only when heightStep > 0.
        public static Vector3 SnapPosition(Vector3 position, float step, float heightStep = 0f) =>
            new Vector3(Snap(position.x, step), Snap(position.y, heightStep), Snap(position.z, step));

        public static float SnapYaw(float yaw) => Mathf.Repeat(Mathf.Round(yaw / 90f) * 90f, 360f);

        // Modules only ever turn around Y in 90 degree steps.
        public static Quaternion SnapRotation(Quaternion rotation) =>
            Quaternion.Euler(0f, SnapYaw(rotation.eulerAngles.y), 0f);
    }
}

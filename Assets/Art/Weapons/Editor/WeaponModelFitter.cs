using System.Collections.Generic;
using UnityEngine;

namespace Jimmy.Weapons.Editor
{
    public struct WeaponFit
    {
        public Quaternion rotation;   // source -> weapon frame (+Z muzzle, +Y up)
        public float scale;           // uniform, so that the barrel axis measures the target length
        public Vector3 center;        // source-space bounds centre (moved to the origin)
        public Vector3 size;          // final size in the weapon frame: x = width, y = height, z = length
        public Vector3 frontCenter;   // centre of the muzzle-end slice on the front face, weapon frame (muzzle estimate)

        // Source point -> weapon frame.
        public Vector3 Apply(Vector3 p) => rotation * ((p - center) * scale);
        public Vector3 HalfExtents => size * 0.5f;
    }

    // Finds a weapon's frame from its vertices only, so it does not depend on Blender/FBX axis conventions:
    // longest extent = barrel, middle extent = up/down, smallest = width.
    // Muzzle end = the thinner end of the barrel axis (the grip/stock end is taller), unless a hint is given.
    // Up = the side the muzzle slice sits on (barrels ride above the grip).
    public static class WeaponModelFitter
    {
        public const float SliceFraction = 0.08f;

        public static WeaponFit Fit(IReadOnlyList<Vector3> points, float targetLength, Vector3? muzzleHint = null)
        {
            if (points == null || points.Count == 0) throw new System.ArgumentException("No vertices to fit.", nameof(points));
            var bounds = new Bounds(points[0], Vector3.zero);
            foreach (var p in points) bounds.Encapsulate(p);
            Vector3 c = bounds.center, e = bounds.size;

            int longAxis = 0, shortAxis = 0;
            for (int i = 1; i < 3; i++)
            {
                if (e[i] > e[longAxis]) longAxis = i;
                if (e[i] < e[shortAxis]) shortAxis = i;
            }
            if (longAxis == shortAxis) shortAxis = (longAxis + 1) % 3;
            int midAxis = 3 - longAxis - shortAxis;
            Vector3 along = Axis(longAxis), vertical = Axis(midAxis);
            float half = e[longAxis] * 0.5f, slice = e[longAxis] * SliceFraction;

            float sign;
            if (muzzleHint.HasValue) sign = Vector3.Dot(muzzleHint.Value - c, along) >= 0f ? 1f : -1f;
            else sign = SliceExtent(points, c, along, vertical, half, slice, 1f) <= SliceExtent(points, c, along, vertical, half, slice, -1f) ? 1f : -1f;
            Vector3 forward = along * sign;

            // Mean height of the muzzle slice relative to the centre decides which way is up.
            float sum = 0f; int count = 0;
            foreach (var p in points)
            {
                var d = p - c;
                if (Vector3.Dot(d, forward) >= half - slice) { sum += Vector3.Dot(d, vertical); count++; }
            }
            Vector3 up = vertical * (count == 0 || sum >= 0f ? 1f : -1f);

            float scale = targetLength / Mathf.Max(1e-6f, e[longAxis]);
            var fit = new WeaponFit
            {
                rotation = Quaternion.Inverse(Quaternion.LookRotation(forward, up)),
                scale = scale,
                center = c,
                size = new Vector3(e[shortAxis], e[midAxis], e[longAxis]) * scale,
            };
            // Muzzle estimate: middle of the front slice's extents, on the front face.
            Vector3 side = Axis(shortAxis);
            float vLo = float.PositiveInfinity, vHi = float.NegativeInfinity, sLo = float.PositiveInfinity, sHi = float.NegativeInfinity;
            foreach (var p in points)
            {
                var d = p - c;
                if (Vector3.Dot(d, forward) < half - slice) continue;
                float v = Vector3.Dot(d, vertical), s = Vector3.Dot(d, side);
                vLo = Mathf.Min(vLo, v); vHi = Mathf.Max(vHi, v); sLo = Mathf.Min(sLo, s); sHi = Mathf.Max(sHi, s);
            }
            if (vHi >= vLo)
                fit.frontCenter = fit.Apply(c + forward * half + vertical * ((vLo + vHi) * 0.5f) + side * ((sLo + sHi) * 0.5f));
            else fit.frontCenter = new Vector3(0f, 0f, fit.size.z * 0.5f);
            return fit;
        }

        private static Vector3 Axis(int i) => i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward;

        // Extent along `vertical` of the points within `slice` of one end of the barrel axis.
        private static float SliceExtent(IReadOnlyList<Vector3> points, Vector3 c, Vector3 along, Vector3 vertical,
            float half, float slice, float end)
        {
            float lo = float.PositiveInfinity, hi = float.NegativeInfinity;
            foreach (var p in points)
            {
                var d = p - c;
                if (Vector3.Dot(d, along) * end < half - slice) continue;
                float h = Vector3.Dot(d, vertical);
                lo = Mathf.Min(lo, h); hi = Mathf.Max(hi, h);
            }
            return hi >= lo ? hi - lo : 0f;
        }
    }
}

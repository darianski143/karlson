using UnityEngine;

namespace Jimmy.Combat
{
    // Pure playback of a WeaponFireAnimation (no scene access; unit-tested).
    // A shot that interrupts the previous animation keeps its current pose as a residual that fades out, so nothing snaps.
    public sealed class WeaponFireState
    {
        public const float ResidualFade = 30f, HoldRelease = 14f;
        public Vector3 BodyPosition { get; private set; }
        public Vector3 BodyEuler { get; private set; }
        public float Time { get; private set; } = float.PositiveInfinity;
        public float[] PartValues { get; private set; } = System.Array.Empty<float>();
        private Vector3 residualPosition, residualEuler;
        private float[] partResidual = System.Array.Empty<float>(), hold = System.Array.Empty<float>();
        private float side = 1f;

        public void Fire(WeaponFireAnimation animation)
        {
            Resize(animation);
            residualPosition = BodyPosition; residualEuler = BodyEuler;
            for (int i = 0; i < PartValues.Length; i++) partResidual[i] = hold[i] > 0f ? 0f : PartValues[i];
            side = -side; Time = 0f;
        }

        // Returns the previous time, so callers can fire events placed in (previous, Time].
        public float Step(WeaponFireAnimation animation, float dt, bool empty)
        {
            float previous = Time;
            if (animation == null || dt <= 0f) return previous;
            Resize(animation);
            Time += dt;
            float fade = Mathf.Exp(-ResidualFade * dt);
            residualPosition *= fade; residualEuler *= fade;
            Vector3 position = residualPosition, euler = residualEuler;
            foreach (var track in animation.body)
            {
                float value = Value(track.curve, Time) * animation.intensity;
                if (value == 0f) continue;
                Vector3 p = track.position, r = track.rotation;
                if (track.alternate) { p.x *= side; r.y *= side; r.z *= side; }
                position += p * value; euler += r * value;
            }
            BodyPosition = position; BodyEuler = euler;
            for (int i = 0; i < animation.parts.Length; i++)
            {
                var track = animation.parts[i];
                partResidual[i] *= fade;
                bool locked = track.holdWhenEmpty && empty && Time >= WeaponFireAnimation.PeakTime(track.curve) && !float.IsInfinity(Time);
                hold[i] = locked ? 1f : Mathf.MoveTowards(hold[i], 0f, HoldRelease * dt);
                PartValues[i] = Mathf.Max(Mathf.Min(1f, Value(track.curve, Time) + partResidual[i]), hold[i]);
            }
            return previous;
        }

        private static float Value(AnimationCurve curve, float time) =>
            curve == null || curve.length == 0 || time >= curve[curve.length - 1].time ? 0f : curve.Evaluate(time);

        private void Resize(WeaponFireAnimation animation)
        {
            int count = animation != null ? animation.parts.Length : 0;
            if (PartValues.Length == count) return;
            PartValues = new float[count]; partResidual = new float[count]; hold = new float[count];
        }
    }
}

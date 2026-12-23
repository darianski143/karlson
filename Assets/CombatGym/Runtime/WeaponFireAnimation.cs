using System;
using UnityEngine;

namespace Jimmy.Combat
{
    // Fire animation of one weapon. Every curve runs in SECONDS after the shot and is multiplied by the amounts next to it,
    // so timing (curve) and strength (vectors) can be tuned separately, live in Play Mode.
    // Weapon frame: +X right, +Y up, +Z muzzle. Negative X rotation = muzzle up.
    [CreateAssetMenu(menuName = "Jimmy/Combat/Weapon Fire Animation")]
    public sealed class WeaponFireAnimation : ScriptableObject
    {
        [Serializable]
        public sealed class BodyTrack
        {
            public string name = "Kick";
            public AnimationCurve curve = new AnimationCurve();
            [Tooltip("Metres at curve = 1.")] public Vector3 position;
            [Tooltip("Degrees at curve = 1, around the grip. Negative X = muzzle up.")] public Vector3 rotation;
            [Tooltip("Mirror sideways movement, yaw and roll on every other shot.")] public bool alternate;
        }

        [Serializable]
        public sealed class PartTrack
        {
            public string name = "Slide";
            [Tooltip("Moves every child of the weapon whose name starts with one of these.")] public string[] parts = Array.Empty<string>();
            public AnimationCurve curve = new AnimationCurve();
            [Tooltip("Metres at curve = 1. Negative Z = towards the shooter.")] public Vector3 travel;
            [Tooltip("Stay at full travel after the last round, until a round is loaded (pistol slide lock).")] public bool holdWhenEmpty;
        }

        [Tooltip("Scales the movement of the whole gun (not of its parts).")]
        [Range(0, 3)] public float intensity = 1f;
        [Tooltip("How much of the shared spring recoil (Viewmodel motion > Recoil) is added on top.")]
        [Range(0, 2)] public float springRecoil = 0.35f;
        public BodyTrack[] body = Array.Empty<BodyTrack>();
        public PartTrack[] parts = Array.Empty<PartTrack>();

        [Header("Mechanism clicks (seconds after the shot)")]
        public float[] clicks = Array.Empty<float>();

        [Header("Muzzle (1 = pistol)")]
        [Min(0)] public float flashSize = 1f;
        [Min(0)] public float smoke = 1f;

        [Header("Casing")]
        public bool ejectCasing;
        [Min(0)] public float ejectTime = 0.03f;
        [Tooltip("Metres: x = diameter, y = length.")] public Vector2 casingSize = new Vector2(0.012f, 0.024f);
        [Tooltip("m/s: right, up, forward.")] public Vector3 ejectVelocity = new Vector3(1.6f, 1.4f, -0.2f);
        public Material casingMaterial;

        public float Duration
        {
            get
            {
                float end = 0f;
                foreach (var track in body) end = Mathf.Max(end, End(track.curve));
                foreach (var track in parts) end = Mathf.Max(end, End(track.curve));
                return end;
            }
        }

        public static float End(AnimationCurve curve) => curve == null || curve.length == 0 ? 0f : curve[curve.length - 1].time;

        public static float PeakTime(AnimationCurve curve)
        {
            float best = float.NegativeInfinity, time = 0f;
            for (int i = 0; curve != null && i < curve.length; i++)
                if (curve[i].value > best) { best = curve[i].value; time = curve[i].time; }
            return time;
        }
    }
}

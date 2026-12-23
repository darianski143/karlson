using UnityEngine;
namespace Jimmy.Combat
{
    [CreateAssetMenu(menuName = "Jimmy/Combat/Loadout and Feedback")]
    public sealed class CombatTuning : ScriptableObject
    {
        public WeaponDefinition[] weapons;
        public bool unlockAll;
        [Tooltip("Procedural sway / bob / recoil of held weapons. Empty = built-in defaults.")]
        public ViewModelMotionSettings viewModelMotion;
        [Tooltip("Bullet streaks, muzzle flash, sparks, bullet holes. Empty = old line-and-sphere placeholder.")]
        public BulletEffectsSettings bulletEffects;
        [Header("Style score")]
        [Min(0)] public int baseKillPoints = 50, slideKillPoints = 100, airKillPoints = 75, wallrunKillPoints = 125, throwKillPoints = 150;
        [Min(0.01f)] public float comboWindow = 2.5f;
        [Min(0)] public float comboStep = 0.5f;
        [Min(1)] public float maximumCombo = 2;
        [Min(0.1f)] public float feedDuration = 2;
        [Min(1)] public int maximumFeedEntries = 4;
        [Min(0)] public float feedRiseSpeed = 8;
        [Header("Procedural shake")]
        [Min(0)] public float shotShake = 0.35f, throwShake = 0.8f, explosionShake = 1.6f;
        [Min(0)] public float shotShakeDuration = 0.09f, throwShakeDuration = 0.14f, explosionShakeDuration = 0.3f;
        [Min(0.01f)] public float explosionShakeRange = 25;
        [Min(0)] public float shakePosition = 0.025f;
        [Min(0)] public float maximumShake = 2;
        public AudioClip emptyClick;
        [Range(0, 1)] public float emptyClickVolume = 0.15f;
        [Min(0)] public float emptyFeedbackDuration = 0.4f;
        [Range(0, 1)] public float cameraIntensity = 0.5f;
        [Min(0)] public float cameraRecovery = 12;
        [Range(0, 10)] public float maximumViewKick = 4;
        [Range(0, 3)] public float shakeDegrees = 0.25f;
        [Min(0)] public float shakeFrequency = 24;
        [Min(0)] public float hitConfirmDuration = 0.18f;
        [Min(0)] public float muzzleDuration = 0.045f;
        [Min(0.01f)] public float tracerDuration = 0.09f;
        [Min(0.001f)] public float tracerWidth = 0.025f;
        [Min(0.01f)] public float impactDuration = 0.3f;
        [Min(0.01f)] public float impactSize = 0.12f;
        [Min(0.01f)] public float explosionFlashDuration = 0.12f;
        [Range(1, 256)] public int maximumEffects = 64;
        [Min(0)] public float spectacleSpeed = 14;
        public Material tracerMaterial, impactMaterial, explosionMaterial;
        public bool telemetry = true;
    }
}

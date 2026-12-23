using UnityEngine;

namespace Jimmy.Combat
{
    // Look of shots: bullet streak, muzzle flash, smoke, sparks, dust, bullet holes. Visual only; damage stays hitscan.
    [CreateAssetMenu(menuName = "Jimmy/Combat/Bullet Effects")]
    public sealed class BulletEffectsSettings : ScriptableObject
    {
        [Header("Bullet")]
        [Tooltip("Visible speed, m/s. Real bullets (400+) cross a room in one frame and cannot be seen.")]
        [Min(1)] public float bulletSpeed = 160f;
        [Tooltip("The bullet never takes longer than this to arrive (seconds), so far hits still feel instant.")]
        [Min(0.02f)] public float maxFlightTime = 0.18f;
        [Min(0.05f)] public float bulletLength = 1.6f;
        [Min(0.001f)] public float bulletWidth = 0.05f;
        [ColorUsage(true, true)] public Color bulletColor = new Color(6f, 2.6f, 0.6f, 1f);
        [ColorUsage(true, true)] public Color enemyBulletColor = new Color(4f, 0.6f, 0.4f, 1f);

        [Header("Muzzle")]
        [Tooltip("Metres; multiplied by the weapon's Flash Size.")]
        [Min(0)] public float flashSize = 0.3f;
        [Min(0.01f)] public float flashDuration = 0.05f;
        [ColorUsage(true, true)] public Color flashColor = new Color(5f, 2.6f, 0.8f, 1f);
        [Min(0)] public float flashLight = 4f;
        [Range(0, 20)] public int muzzleSmoke = 4;

        [Header("Impact")]
        [Range(0, 60)] public int sparks = 14;
        [Min(0)] public float sparkSpeed = 6f;
        [ColorUsage(true, true)] public Color sparkColor = new Color(5f, 2f, 0.4f, 1f);
        [Range(0, 20)] public int dust = 5;
        [Min(0)] public float dustSize = 0.22f;
        public Color dustColor = new Color(0.55f, 0.54f, 0.52f, 0.5f);
        [Min(0)] public float holeSize = 0.09f;
        [Min(0)] public float holeLifetime = 20f;
        [Range(0, 256)] public int maximumHoles = 64;

        [Header("Explosions (grenades, barrels, boss)")]
        [Tooltip("Visual size only; the damage radius is in the Explosion settings assets.")]
        [Range(0.2f, 3f)] public float explosionScale = 1f;
        [Range(0, 60)] public int fireballs = 20;
        [Range(0, 60)] public int explosionSmoke = 16;
        [Range(0, 200)] public int embers = 50;
        [Range(0, 60)] public int debrisCount = 14;
        [Min(0)] public float explosionLight = 30f;
        [Tooltip("Scorch mark diameter relative to the blast radius.")]
        [Range(0, 2)] public float scorchSize = 0.75f;
        [Min(0)] public float scorchLifetime = 45f;

        [Header("Materials (built by Jimmy > Combat > Build Bullet Effects)")]
        public Material streak;
        public Material glow, flash, smoke, hole, fire, ring, scorch, debris;
    }
}

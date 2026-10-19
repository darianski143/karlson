using UnityEngine;
namespace Jimmy.Combat
{
    // Tuning for WillyBossController. Times are game time (slow-motion and hit-stop apply).
    [CreateAssetMenu(menuName = "Jimmy/Combat/Boss")]
    public sealed class BossSettings : ScriptableObject
    {
        public string displayName = "WILLY";
        [Tooltip("The boss wakes when the player is this close with line of sight (if no EncounterDirector starts it).")]
        [Min(1)] public float aggroRange = 35;
        public LayerMask visibilityMask = ~0;

        [Header("Movement")]
        [Min(0)] public float moveSpeed = 4.5f;
        [Min(1)] public float turnSpeed = 140;
        [Tooltip("Advance stops this far from the player; inside it the boss holds ground and shoots.")]
        [Min(0)] public float preferredDistance = 12;

        [Header("Phase 1 — Ranged barrage")]
        [Min(1)] public float barrageRange = 40;
        [Min(0.05f)] public float barrageWindup = 0.9f;
        [Min(1)] public int barrageCount = 6;
        [Min(0.02f)] public float barrageInterval = 0.2f;
        [Tooltip("Alternating left/right offset per rocket, so a straight run is not enough; slide / wallrun across it.")]
        [Range(0, 20)] public float barrageSpreadDegrees = 5;
        [Min(1)] public float rocketSpeed = 14;
        [Min(0.05f)] public float rocketRadius = 0.35f;
        [Min(0.1f)] public float rocketLifetime = 5;
        [Min(0)] public float rocketDamage = 14;
        [Min(0)] public float rocketImpulse = 4;
        [Min(0)] public float barrageCooldown = 1.6f;

        [Header("Phase 1 — Ground stomp")]
        [Tooltip("Player closer than this triggers the stomp (has its own cooldown).")]
        [Min(0)] public float stompTriggerDistance = 7;
        [Min(0.05f)] public float stompWindup = 0.75f;
        [Min(1)] public float stompRadius = 11;
        [Tooltip("Shockwave ring expansion speed; the player is hit when the ring passes under them while grounded.")]
        [Min(1)] public float stompWaveSpeed = 24;
        [Tooltip("Higher than this above the boss's floor counts as airborne (jumped over the wave).")]
        [Min(0)] public float stompAirborneHeight = 0.6f;
        [Min(0)] public float stompDamage = 20;
        [Min(0)] public float stompKnockback = 12;
        [Min(0)] public float stompLift = 7;
        [Min(0)] public float stompShake = 1.4f;
        [Min(0)] public float stompCooldown = 2.5f;
        [Min(0)] public float recoverDuration = 1.1f;

        [Header("Phase 2 — Enrage")]
        [Range(0.05f, 0.95f)] public float enrageThreshold = 0.5f;
        [Tooltip("Movement and attack tempo multiplier in phase 2 (1.3 = 30% faster windups, cooldowns and movement).")]
        [Range(1, 2)] public float enrageMultiplier = 1.3f;
        [Min(0)] public float enrageDuration = 1.4f;
        [Min(0)] public int enrageExtraRockets = 3;
        public Color enrageColor = new Color(1, 0.06f, 0.02f, 1);

        [Header("Damage feel")]
        [Tooltip("Damage received in one frame (all shotgun pellets together) above this triggers a hit-stop.")]
        [Min(1)] public float heavyHitThreshold = 40;
        [Tooltip("Damage at which the hit-stop reaches its maximum duration.")]
        [Min(1)] public float heavyHitMaximumDamage = 120;
        [Min(0)] public float hitStopMinimum = 0.02f;
        [Min(0)] public float hitStopMaximum = 0.08f;
        [Range(0.001f, 1)] public float hitStopScale = 0.05f;
        [Min(0)] public float hitFlash = 0.07f;

        [Header("Death")]
        public ExplosionSettings deathExplosion;
        public ExplosionSettings finalExplosion;
        [Min(0)] public int deathExplosions = 5;
        [Min(0.1f)] public float deathSequenceDuration = 1.8f;
    }
}

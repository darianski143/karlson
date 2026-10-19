using UnityEngine;
namespace Jimmy.Combat
{
    public enum EnemyAttackKind { Hitscan, Projectile, Melee }

    // Defaults for fields added in 0.3 reproduce the 0.2 stationary sentry (360° sight, hitscan),
    // so existing "Enemy behaviour" / "Relay sentry" assets keep their behaviour without edits.
    [CreateAssetMenu(menuName = "Jimmy/Combat/Enemy")]
    public sealed class EnemySettings : ScriptableObject
    {
        [Header("Attack")]
        [Min(0.1f)] public float range = 22;
        [Tooltip("Total telegraph time: tracking, then the final aim lock window.")]
        [Min(0.05f)] public float windup = 0.75f;
        [Tooltip("Cooldown between the start of two attacks.")]
        [Min(0.05f)] public float recovery = 1.5f;
        [Min(0)] public float damage = 20;
        [Min(0)] public float impulse = 1;
        public Vector3 eyeOffset = new Vector3(0, 0.6f, 0);
        public LayerMask visibilityMask = ~0;
        public EnemyAttackKind attackKind = EnemyAttackKind.Hitscan;
        [Tooltip("Last part of the windup during which the aim is frozen on the last known player position (dodge window).")]
        [Min(0)] public float aimLockDuration = 0.25f;
        [Tooltip("Time spent in the Attack state after the shot/swing is released.")]
        [Min(0)] public float attackHold = 0.12f;
        [Tooltip("Mobile enemies only: pause after the attack before moving again (cooldown still uses 'recovery').")]
        [Min(0)] public float postAttackPause = 0.35f;
        [Min(1)] public float projectileSpeed = 26;
        [Min(0.01f)] public float projectileRadius = 0.15f;
        [Min(0.1f)] public float projectileLifetime = 3;
        [Min(0.1f)] public float meleeRange = 2.2f;
        [Min(0.05f)] public float meleeRadius = 0.5f;
        [Tooltip("Hitscan rays / projectiles per attack (shotgun volley). Damage and impulse are per pellet.")]
        [Range(1, 16)] public int pellets = 1;
        [Range(0, 30)] public float spreadDegrees;
        [Tooltip("Keep closing in while charging (melee rush). After the aim lock it commits to the locked point.")]
        public bool advanceDuringWindup;
        [Range(0, 1)] public float windupMoveScale = 0.6f;
        [Header("Melee feel (attackKind = Melee)")]
        [Tooltip("Forward velocity change on release: a short physical lunge (mobile enemies only).")]
        [Min(0)] public float meleeLungeSpeed = 6;
        [Min(0)] public float meleeLungeDuration = 0.18f;
        [Tooltip("Width of the swing in front of the enemy; also the floor arc of the telegraph.")]
        [Range(10, 180)] public float meleeArcDegrees = 100;
        [Min(0)] public float meleeHitStop = 0.06f;
        [Range(0.001f, 1)] public float meleeHitStopScale = 0.05f;
        [Tooltip("Camera shake sent to the victim's CombatFeedback (shot 0.35, gun throw 0.8, explosion 1.6).")]
        [Min(0)] public float meleeShake = 1;
        [Min(0)] public float meleeShakeDuration = 0.18f;

        [Header("Perception")]
        [Range(1, 360)] public float visionConeDegrees = 360;
        [Tooltip("Inside this radius the target is noticed regardless of the cone (still needs line of sight).")]
        [Min(0)] public float proximityRadius = 2.5f;
        [Tooltip("Seconds the enemy keeps chasing the last known position after losing sight.")]
        [Min(0)] public float memoryDuration = 3;
        [Min(0)] public float searchDuration = 2;

        [Header("Locomotion (requires EnemyLocomotion + NavMeshAgent)")]
        [Min(0)] public float patrolSpeed = 2.5f;
        [Min(0)] public float chaseSpeed = 5.5f;
        [Min(0)] public float repositionSpeed = 7.5f;
        [Min(1)] public float turnSpeed = 420;
        [Tooltip("Chase stops this far from a visible target.")]
        [Min(0)] public float preferredDistance = 9;
        [Tooltip("Closer than this, the enemy sidesteps/backs off instead of holding position.")]
        [Min(0)] public float tooCloseDistance = 4;
        [Min(0)] public float strafeDistance = 3.5f;
        [Min(0)] public float retreatDistance = 2;
        [Min(0)] public float repositionCooldown = 2.5f;
        [Min(0.1f)] public float repositionMaxTime = 1.2f;
        [Tooltip("Sidestep periodically (every repositionCooldown) while the target is visible and within preferred distance.")]
        public bool strafeWhileEngaged;
        [Min(0)] public float waypointPause = 1;
        [Tooltip("Idle look-around half angle; only used when the vision cone is narrower than 360°.")]
        [Min(0)] public float idleScanAngle = 60;
        [Min(0)] public float idleScanSpeed = 45;

        [Header("Stun / knockback")]
        [Tooltip("Bullet damage at or above this stuns. Gun throws and explosions always stun.")]
        [Min(0)] public float stunDamageThreshold = 30;
        [Min(0)] public float stunDuration = 0.8f;
        [Min(0)] public float throwStunDuration = 1.4f;
        [Tooltip("Minimum time the NavMeshAgent stays disabled after any physical impulse.")]
        [Min(0)] public float flinchDuration = 0.25f;
        [Tooltip("Multiplier on knockback received while alive (heavy enemies < 1).")]
        [Min(0)] public float knockbackScale = 1;
    }
}

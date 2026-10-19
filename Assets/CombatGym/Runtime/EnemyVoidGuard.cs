using UnityEngine;
namespace Jimmy.Combat
{
    // Global out-of-world rule for enemies. Added automatically to every CombatEnemy (CombatEnemy.Awake), so scenes
    // need no setup. The player is never affected: it keeps its own fall/kill handling (GameFlow, FpsInputView).
    //  - Alive and below voidKillY, or inside a kill volume -> CombatHealth.Kill(DamageCause.Void): the normal death
    //    path runs once (PhysicsDeath, FSM -> Dead, NavMeshAgent shut down, CombatHealth.Died -> EncounterDirector).
    //  - Dead in the void, or any corpse below voidKillY - despawnMargin -> destroyed after the death was processed.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CombatHealth))]
    public sealed class EnemyVoidGuard : MonoBehaviour
    {
        public static float DefaultKillY = -30f;

        public float voidKillY = -30f;
        [Tooltip("Corpses that keep falling this far below voidKillY are removed even if they died elsewhere.")]
        [Min(0)] public float despawnMargin = 10f;
        [Tooltip("Delay between a void death and despawn (the death event has already fired).")]
        [Min(0)] public float despawnDelay = 0.25f;

        public bool DiedInVoid { get; private set; }
        public bool DespawnScheduled => !float.IsNaN(despawnAt);
        private CombatHealth health;
        private PhysicsDeath death;
        private float despawnAt = float.NaN;
        private bool configured;

        // Called when the guard is added at runtime, so a scene-wide default can be applied.
        public void UseDefaults() { if (!configured) voidKillY = DefaultKillY; configured = true; }

        private CombatHealth Health => health != null ? health : (health = GetComponent<CombatHealth>());
        private float BodyY
        {
            get
            {
                if (death == null) TryGetComponent(out death);
                return death != null ? death.BodyPosition.y : transform.position.y; // ragdoll root stays behind; follow the bones
            }
        }

        private void Update() => Tick(Time.time);

        public void Tick(float now)
        {
            if (DespawnScheduled) { if (now >= despawnAt) Despawn(); return; }
            float y = BodyY;
            if (!Health.IsDead) { if (y < voidKillY) EnterVoid(now); return; }
            if (y < voidKillY - despawnMargin) ScheduleDespawn(now, 0);
        }

        // Kill volumes / scripts: the enemy left the playable world.
        public void EnterVoid(float now)
        {
            if (DespawnScheduled) return;
            if (!Health.IsDead)
            {
                DiedInVoid = true;
                if (!Health.Kill(DamageCause.Void) && !Health.IsDead)
                {
                    // Misconfigured health (no settings): still remove it; EncounterDirector prunes destroyed enemies.
                    Debug.LogWarning($"{name}: could not be killed by the void (CombatHealth has no settings); destroying it.", this);
                }
            }
            ScheduleDespawn(now, despawnDelay);
        }

        // Helper for trigger volumes in other assemblies (RunTrigger): kills the enemy owning this collider, if any.
        public static bool EnterVoid(Collider other)
        {
            if (other == null) return false;
            var guard = other.GetComponentInParent<EnemyVoidGuard>();
            if (guard == null)
            {
                var enemy = other.GetComponentInParent<CombatEnemy>();
                if (enemy == null) return false;
                guard = enemy.gameObject.AddComponent<EnemyVoidGuard>(); guard.UseDefaults();
            }
            guard.EnterVoid(Time.time);
            return true;
        }

        private void ScheduleDespawn(float now, float delay) { if (!DespawnScheduled) despawnAt = now + delay; }

        private void Despawn()
        {
            despawnAt = float.PositiveInfinity; // never twice
            if (Application.isPlaying) Destroy(gameObject); else DestroyImmediate(gameObject);
        }
    }
}

using System;
using UnityEngine;
namespace Jimmy.Combat
{
    public sealed class CombatHealth : MonoBehaviour, IDamageable
    {
        public HealthSettings settings;
        public float Health { get; private set; }
        public bool IsDead { get; private set; }
        public int AcceptedHits { get; private set; }
        // Raised after every accepted hit, lethal ones included (check IsDead). Enemy AI uses it for stun/alert.
        public event Action<DamageHit> Damaged;
        // Raised once per life, after PhysicsDeath and scoring have run.
        public event Action<DamageHit> Died;
        private bool initialized;
        private void Awake() => Initialize();
        public void Initialize()
        {
            if (initialized || settings == null) return;
            initialized = true; ResetHealth();
        }
        public void ResetHealth()
        {
            Health = settings.maximumHealth; IsDead = false; AcceptedHits = 0;
        }
        // Guaranteed lethal hit through the normal death path (PhysicsDeath, scoring, Died). False if already dead
        // or the health has no settings. Used by EnemyVoidGuard for void / kill-volume deaths.
        public bool Kill(DamageCause cause = DamageCause.Void, GameObject source = null)
        {
            Initialize();
            if (!initialized || IsDead) return false;
            return ReceiveDamage(new DamageHit(Health + 1, transform.position, Vector3.down, source, cause: cause));
        }

        public bool ReceiveDamage(DamageHit hit)
        {
            Initialize();
            if (!initialized || IsDead || hit.Amount <= 0) return false;
            AcceptedHits++;
            Health = settings.instantDeath ? 0 : Mathf.Max(0, Health - hit.Amount);
            if (Health <= 0)
            {
                IsDead = true;
                var death = GetComponent<PhysicsDeath>();
                if (death == null && GetComponent<CombatEnemy>() != null) death = gameObject.AddComponent<PhysicsDeath>();
                if (death != null) death.Activate(hit);
                CombatScoreDirector.EnemyKilled(this, hit);
                Died?.Invoke(hit);
            }
            Damaged?.Invoke(hit);
            return true;
        }
    }
}

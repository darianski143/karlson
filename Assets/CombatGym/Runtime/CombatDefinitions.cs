using UnityEngine;

namespace Jimmy.Combat
{
    public enum WeaponKind { Pistol, Shotgun, GrenadeLauncher }
    public enum DamageCause { Bullet, GunThrow, Explosion, Void } // Void: fell out of the world / kill volume (appended: keeps serialized values)
    public enum CombatMoment { Boost, TraversalHit, ChainExplosion }
    public readonly struct DamageHit
    {
        public readonly float Amount;
        public readonly Vector3 Point, Direction;
        public readonly GameObject Source;
        public readonly int ChainDepth;
        public readonly DamageCause Cause;
        public readonly Vector3 Impulse;
        public DamageHit WithImpulse(Vector3 impulse) => new DamageHit(Amount, Point, Direction, Source, ChainDepth, Cause, impulse);
        public DamageHit(float amount, Vector3 point, Vector3 direction, GameObject source = null, int chainDepth = 0, DamageCause cause = DamageCause.Bullet, Vector3 impulse = default)
        { Amount = amount; Point = point; Direction = direction; Source = source; ChainDepth = chainDepth; Cause = cause; Impulse = impulse; }
    }
    public interface IDamageable { bool ReceiveDamage(DamageHit hit); }
    public interface IImpulseReceiver { void ApplyImpulse(Vector3 deltaVelocity, Vector3 point); }
    public interface IDestructible { bool IsBroken { get; } void Break(DamageHit hit); }
}

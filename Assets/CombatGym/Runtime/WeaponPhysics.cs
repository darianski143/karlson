using System;
using UnityEngine;
namespace Jimmy.Combat
{
    public readonly struct ShotReport
    {
        public readonly int Rays, DamageHits;
        public ShotReport(int rays, int damageHits) { Rays = rays; DamageHits = damageHits; }
    }
    public static class WeaponPhysics
    {
        // Every drawn tracer segment (start = muzzle, end = hit point or max range); for tests and extra effects.
        public static event Action<Vector3, Vector3> TraceEmitted;
        public static float ImpactDamage(PhysicalWeaponSettings settings, Vector3 velocity)
        {
            float speed = velocity.magnitude;
            return speed < settings.minimumImpactSpeed ? 0 : Mathf.Clamp(speed * settings.damagePerSpeed, 0, settings.maximumImpactDamage);
        }
        public static bool ThrownImpact(PhysicalWeaponSettings settings, Collider collider, Vector3 point, Vector3 velocity, GameObject owner)
        {
            if (collider == null) return false;
            var health = collider.GetComponentInParent<CombatHealth>();
            var targetBody = collider.attachedRigidbody;
            float mass = health != null && health.settings != null ? health.settings.corpseMass : targetBody != null ? targetBody.mass : 1;
            var impulse = velocity.normalized * Mathf.Clamp(velocity.magnitude * settings.impulsePerSpeed, 0, settings.maximumImpactImpulse);
            if (health == null || !health.ReceiveDamage(new DamageHit(ImpactDamage(settings, velocity), point, velocity.normalized, owner,
                cause: DamageCause.GunThrow, impulse: impulse / Mathf.Max(0.1f, mass)))) return false;
            var body = collider.attachedRigidbody;
            var locomotion = collider.GetComponentInParent<EnemyLocomotion>();
            if (locomotion != null && !health.IsDead)
                locomotion.ApplyImpulse(impulse / Mathf.Max(0.1f, locomotion.Body.mass), point); // agent off, body dynamic, then push
            else if (body != null && !(health.IsDead && health.GetComponent<PhysicsDeath>() != null))
            {
                if (body.isKinematic && collider.GetComponentInParent<CombatEnemy>() != null)
                { body.isKinematic = false; body.useGravity = true; }
                if (!body.isKinematic) body.AddForceAtPosition(velocity.normalized *
                    Mathf.Clamp(velocity.magnitude * settings.impulsePerSpeed, 0, settings.maximumImpactImpulse), point, ForceMode.Impulse);
            }
            TimeDirector.Instance?.TriggerHitStop(settings.hitStopDuration, settings.hitStopScale);
            if (owner != null) owner.GetComponent<CombatFeedback>()?.Hit();
            return true;
        }
        public static Vector3 PelletDirection(Vector3 forward, int index, int count, float spreadDegrees)
        {
            if (count <= 1 || spreadDegrees <= 0) return forward.normalized;
            float radius = Mathf.Sqrt((index + 0.5f) / count) * Mathf.Tan(spreadDegrees * Mathf.Deg2Rad);
            // Golden-angle disk: deterministic, independent of global random state.
            float angle = index * 2.39996323f;
            return Quaternion.LookRotation(forward) *
                new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 1).normalized;
        }
        // The ray (damage, hit point) always starts at the camera/crosshair; only the visible tracer starts at
        // tracerOrigin (the weapon's MuzzlePoint) and runs to the crosshair hit point, or to aim range on a miss.
        public static ShotReport Hitscan(WeaponDefinition weapon, Ray aim, GameObject owner, Vector3? tracerOrigin = null)
        {
            Vector3 traceStart = tracerOrigin ?? aim.origin;
            int count = weapon.kind == WeaponKind.Shotgun ? Mathf.Max(1, weapon.pellets) : 1;
            int accepted = 0;
            for (int i = 0; i < count; i++)
            {
                Vector3 direction = PelletDirection(aim.direction, i, count, weapon.spreadDegrees);
                Vector3 end = aim.origin + direction * weapon.range;
                BulletImpact? impact = null;
                if (CombatQueries.Raycast(new Ray(aim.origin, direction), weapon.range, weapon.hitMask,
                    owner != null ? owner.transform : null, out var hit))
                {
                    end = hit.point;
                    if (CombatQueries.Deliver(hit.collider, new DamageHit(weapon.damage, hit.point, direction, owner),
                        direction * weapon.targetImpulse)) accepted++;
                    impact = new BulletImpact(hit.point, hit.normal, direction, hit.collider);
                }
                if (CombatEffects.Instance != null) CombatEffects.Instance.Shot(traceStart, end, impact, count > 1 ? 0.35f : 1f);
                TraceEmitted?.Invoke(traceStart, end);
            }
            return new ShotReport(count, accepted);
        }
    }
}

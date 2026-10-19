using UnityEngine;
namespace Jimmy.Combat
{
    // Slow, visible enemy shot: dodgeable by slide/wallrun after the aim lock. Swept sphere, no Rigidbody.
    public sealed class EnemyProjectile : MonoBehaviour
    {
        public GameObject Owner { get; private set; }
        public Vector3 Velocity { get; private set; }
        public bool Spent { get; private set; }
        private float damage, impulse, radius, expires;
        private LayerMask mask;

        public static EnemyProjectile Launch(Vector3 origin, Vector3 direction, EnemySettings settings, GameObject owner, Material material, float now) =>
            Launch(origin, direction, settings.projectileSpeed, settings.projectileRadius, settings.projectileLifetime,
                settings.damage, settings.impulse, settings.visibilityMask, owner, material, now);

        // Settings-free variant (boss rockets and other scripted shooters).
        public static EnemyProjectile Launch(Vector3 origin, Vector3 direction, float speed, float radius, float lifetime,
            float damage, float impulse, LayerMask mask, GameObject owner, Material material, float now)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Sphere); obj.name = "Enemy projectile";
            var collider = obj.GetComponent<Collider>(); collider.enabled = false;
            if (Application.isPlaying) Destroy(collider); else DestroyImmediate(collider);
            obj.transform.position = origin; obj.transform.localScale = Vector3.one * radius * 2;
            var renderer = obj.GetComponent<Renderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (material != null) renderer.sharedMaterial = material;
            var projectile = obj.AddComponent<EnemyProjectile>();
            projectile.Owner = owner; projectile.Velocity = direction.normalized * speed;
            projectile.damage = damage; projectile.impulse = impulse; projectile.radius = radius;
            projectile.mask = mask; projectile.expires = now + lifetime;
            return projectile;
        }

        public bool Step(float deltaTime, float now)
        {
            if (Spent) return true;
            Vector3 start = transform.position, delta = Velocity * deltaTime;
            float distance = delta.magnitude;
            if (distance > 0 && SweepClosest(start, delta / distance, distance, out var hit))
            {
                Spent = true;
                Vector3 direction = Velocity.normalized;
                CombatQueries.Deliver(hit.collider, new DamageHit(damage, hit.point, direction, Owner), direction * impulse);
                CombatEffects.Instance?.Impact(hit.point);
                Despawn(); return true;
            }
            transform.position = start + delta;
            if (now >= expires) { Spent = true; Despawn(); return true; }
            return false;
        }

        private bool SweepClosest(Vector3 origin, Vector3 direction, float distance, out RaycastHit closest)
        {
            closest = default; float best = float.PositiveInfinity;
            Transform ignored = Owner != null ? Owner.transform : null;
            foreach (var hit in Physics.SphereCastAll(origin, radius, direction, distance, mask, QueryTriggerInteraction.Ignore))
            {
                if (ignored != null && hit.collider.transform.IsChildOf(ignored)) continue;
                if (hit.distance >= best) continue;
                best = hit.distance; closest = hit;
                if (closest.point == Vector3.zero && hit.distance == 0) closest.point = origin; // overlapping at start
            }
            return best < float.PositiveInfinity;
        }

        private void Despawn() { if (Application.isPlaying) Destroy(gameObject); else DestroyImmediate(gameObject); }
        private void Update() => Step(Time.deltaTime, Time.time);
    }
}

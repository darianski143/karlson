using UnityEngine;
using UnityEngine.AI;
namespace Jimmy.Combat
{
    // Takes full ownership of the body on death: AI, NavMeshAgent and Animator off, then either
    //  - articulated ragdoll (child bone Rigidbodies/Joints present): root frozen, bones dynamic, impulse at the hit bone, or
    //  - greybox fallback: the root becomes one stable dynamic capsule (0.2 behaviour).
    // The lethal impulse is applied exactly once, here (CombatQueries/WeaponPhysics skip it after a kill).
    [RequireComponent(typeof(Rigidbody), typeof(CombatHealth))]
    public sealed class PhysicsDeath : MonoBehaviour
    {
        [Tooltip("Ragdoll bone bodies. Leave empty with autoCollectRagdoll to use every child Rigidbody.")]
        public Rigidbody[] ragdollBodies;
        public bool autoCollectRagdoll = true;
        [Tooltip("Share of the death impulse given only to the bone closest to the hit; the rest moves the whole body.")]
        [Range(0, 1)] public float hitBoneShare = 0.6f;

        public bool Activated { get; private set; }
        public bool IsRagdoll => Bones.Length > 0;
        // Where the body actually is: after a ragdoll death the root is frozen and the bones fall.
        public Vector3 BodyPosition
        {
            get
            {
                if (Activated && IsRagdoll)
                    foreach (var bone in Bones) if (bone != null) return bone.worldCenterOfMass;
                return transform.position;
            }
        }
        private Rigidbody[] bones;
        private Rigidbody[] Bones => bones ??= CollectBones();

        private Rigidbody[] CollectBones()
        {
            if (ragdollBodies != null && ragdollBodies.Length > 0) return ragdollBodies;
            if (!autoCollectRagdoll) return new Rigidbody[0];
            var root = GetComponent<Rigidbody>();
            var found = new System.Collections.Generic.List<Rigidbody>();
            foreach (var body in GetComponentsInChildren<Rigidbody>(true))
                if (body != root && body.GetComponentInParent<PhysicalWeapon>() == null) found.Add(body);
            return found.ToArray();
        }

        private void Awake() { if (IsRagdoll) SetBonesSimulated(false); }

        public void SetBonesSimulated(bool simulated)
        {
            foreach (var bone in Bones)
            {
                if (bone == null) continue;
                if (!simulated && !bone.isKinematic) { bone.linearVelocity = Vector3.zero; bone.angularVelocity = Vector3.zero; }
                bone.isKinematic = !simulated; bone.useGravity = true;
                bone.interpolation = simulated ? RigidbodyInterpolation.Interpolate : RigidbodyInterpolation.None;
            }
        }

        public void Activate() => Activate(default);
        public void Activate(DamageHit hit)
        {
            if (Activated) return;
            Activated = true;
            // 1. Brain and navigation off before any body becomes dynamic.
            if (TryGetComponent<CombatEnemy>(out var enemy)) enemy.NotifyDeath();
            if (TryGetComponent<EnemyLocomotion>(out var locomotion)) locomotion.Shutdown();
            else if (TryGetComponent<NavMeshAgent>(out var agent)) agent.enabled = false;
            foreach (var animator in GetComponentsInChildren<Animator>()) animator.enabled = false;

            var settings = GetComponent<CombatHealth>().settings;
            Vector3 direction = hit.Direction.sqrMagnitude > 0.0001f ? hit.Direction.normalized : Vector3.up;
            Vector3 velocity = hit.Impulse;
            if (velocity.magnitude < settings.minimumDeathVelocity) velocity = direction * settings.minimumDeathVelocity;
            velocity += Vector3.up * settings.deathLift;

            if (IsRagdoll) ActivateRagdoll(hit, velocity, settings);
            else ActivateBody(hit, velocity, settings);
        }

        private void ActivateBody(DamageHit hit, Vector3 velocity, HealthSettings settings)
        {
            var body = GetComponent<Rigidbody>();
            body.mass = settings.corpseMass;
            body.isKinematic = false;
            body.useGravity = true;
            body.constraints = RigidbodyConstraints.None;
            body.angularDamping = settings.corpseAngularDamping;
            body.maxAngularVelocity = settings.corpseMaximumAngularSpeed;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.AddForceAtPosition(velocity, hit.Point, ForceMode.VelocityChange);
            body.WakeUp();
        }

        private void ActivateRagdoll(DamageHit hit, Vector3 velocity, HealthSettings settings)
        {
            var root = GetComponent<Rigidbody>();
            if (!root.isKinematic) { root.linearVelocity = Vector3.zero; root.angularVelocity = Vector3.zero; }
            root.isKinematic = true; root.detectCollisions = false;
            foreach (var collider in GetComponents<Collider>()) collider.enabled = false; // root capsule only; bone colliders stay
            SetBonesSimulated(true);
            var hitBone = Nearest(hit.Point);
            foreach (var bone in Bones)
            {
                if (bone == null) continue;
                bone.angularDamping = settings.corpseAngularDamping;
                bone.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                bone.AddForce(velocity * (1 - hitBoneShare), ForceMode.VelocityChange);
                bone.WakeUp();
            }
            if (hitBone != null) hitBone.AddForceAtPosition(velocity * hitBoneShare, hit.Point, ForceMode.VelocityChange);
        }

        // Later hits on a corpse (bullets, throws, explosions).
        public void ApplyCorpseImpulse(Vector3 deltaVelocity, Vector3 point)
        {
            if (IsRagdoll) { var bone = Nearest(point); if (bone != null && !bone.isKinematic) bone.AddForceAtPosition(deltaVelocity, point, ForceMode.VelocityChange); return; }
            var body = GetComponent<Rigidbody>();
            if (!body.isKinematic) body.AddForceAtPosition(deltaVelocity, point, ForceMode.VelocityChange);
        }

        private Rigidbody Nearest(Vector3 point)
        {
            Rigidbody best = null; float distance = float.PositiveInfinity;
            foreach (var bone in Bones)
            {
                if (bone == null) continue;
                float d = (bone.worldCenterOfMass - point).sqrMagnitude;
                if (d < distance) { distance = d; best = bone; }
            }
            return best;
        }
    }
}

using UnityEngine;
namespace Jimmy.Combat
{
    // Stable greybox ragdoll substitute: one dynamic capsule, no unstable joints.
    [RequireComponent(typeof(Rigidbody), typeof(CombatHealth))]
    public sealed class PhysicsDeath : MonoBehaviour
    {
        public bool Activated { get; private set; }
        public void Activate() => Activate(default);
        public void Activate(DamageHit hit)
        {
            if (Activated) return;
            Activated = true;
            var settings = GetComponent<CombatHealth>().settings;
            var body = GetComponent<Rigidbody>();
            body.mass = settings.corpseMass;
            body.isKinematic = false;
            body.useGravity = true;
            body.constraints = RigidbodyConstraints.None;
            body.angularDamping = settings.corpseAngularDamping;
            body.maxAngularVelocity = settings.corpseMaximumAngularSpeed;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Vector3 direction = hit.Direction.sqrMagnitude > 0.0001f ? hit.Direction.normalized : Vector3.up;
            Vector3 velocity = hit.Impulse;
            if (velocity.magnitude < settings.minimumDeathVelocity) velocity = direction * settings.minimumDeathVelocity;
            body.AddForceAtPosition(velocity + Vector3.up * settings.deathLift, hit.Point, ForceMode.VelocityChange);
            body.WakeUp();
        }
    }
}

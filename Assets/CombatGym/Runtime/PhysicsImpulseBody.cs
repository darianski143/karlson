using Jimmy.Movement;
using UnityEngine;
namespace Jimmy.Combat
{
    public sealed class PhysicsImpulseBody : MonoBehaviour, IImpulseReceiver
    {
        public void ApplyImpulse(Vector3 deltaVelocity, Vector3 point)
        {
            // Mobile enemies: EnemyLocomotion hands the body from the NavMeshAgent to physics first.
            if (TryGetComponent<EnemyLocomotion>(out var locomotion) && locomotion.isActiveAndEnabled)
            { locomotion.ApplyImpulse(deltaVelocity, point); return; }
            if (TryGetComponent<PhysicsDeath>(out var death) && death.Activated) { death.ApplyCorpseImpulse(deltaVelocity, point); return; }
            var motor = GetComponent<RigidbodyMotor>();
            if (motor != null) { motor.AddVelocityChange(deltaVelocity); return; }
            var body = GetComponent<Rigidbody>();
            if (body != null && !body.isKinematic)
                body.AddForceAtPosition(deltaVelocity, point, ForceMode.VelocityChange);
        }
    }
}

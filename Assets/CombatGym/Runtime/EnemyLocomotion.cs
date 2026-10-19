using UnityEngine;
using UnityEngine.AI;
namespace Jimmy.Combat
{
    // Single authority for who moves the enemy root: the NavMeshAgent (kinematic body) or physics (dynamic body).
    // The agent is disabled — not merely stopped — while physics owns the body, so knockback meets no artificial resistance.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NavMeshAgent), typeof(Rigidbody))]
    public sealed class EnemyLocomotion : MonoBehaviour, IImpulseReceiver
    {
        [Tooltip("Body speed below which navigation may resume after knockback.")]
        [Min(0.01f)] public float resumeSpeed = 0.75f;
        [Tooltip("How far (beyond the agent base offset) the body may be from the NavMesh to snap back onto it.")]
        [Min(0.05f)] public float navMeshSnapDistance = 1;
        [Tooltip("Used when no CombatEnemy settings provide a flinch duration.")]
        [Min(0)] public float defaultFlinch = 0.25f;

        public bool UnderPhysics { get; private set; }
        public bool IsShutdown { get; private set; }
        public NavMeshAgent Agent => agent != null ? agent : (agent = GetComponent<NavMeshAgent>());
        public Rigidbody Body => body != null ? body : (body = GetComponent<Rigidbody>());
        public bool CanNavigate => !IsShutdown && !UnderPhysics && Agent.enabled && Agent.isOnNavMesh;
        public Vector3 DesiredVelocity => CanNavigate ? Agent.desiredVelocity : Vector3.zero;

        private NavMeshAgent agent;
        private Rigidbody body;
        private RigidbodyConstraints navigationConstraints;
        private bool captured;
        private float physicsUntil;
        private Vector3 destination;
        private bool hasDestination;

        private void Awake() => Capture();
        private void Capture()
        {
            if (captured) return;
            captured = true;
            Agent.updateRotation = false; // CombatEnemy owns facing (it must face the target while strafing).
            navigationConstraints = Body.constraints;
            if (!UnderPhysics) Body.isKinematic = true;
        }

        public bool MoveTo(Vector3 point, float speed, float stoppingDistance = 0.3f)
        {
            if (!CanNavigate) return false;
            Agent.speed = speed; Agent.stoppingDistance = stoppingDistance; Agent.isStopped = false;
            // Avoid re-pathing every frame for a target that barely moved.
            if (hasDestination && (destination - point).sqrMagnitude < 0.25f && Agent.hasPath) return true;
            destination = point; hasDestination = Agent.SetDestination(point);
            return hasDestination;
        }
        public void Stop()
        {
            hasDestination = false;
            if (!CanNavigate) return;
            Agent.isStopped = true; Agent.ResetPath(); Agent.velocity = Vector3.zero;
        }
        public bool Arrived(float tolerance = 0.2f) =>
            CanNavigate && !Agent.pathPending && Agent.remainingDistance <= Mathf.Max(tolerance, Agent.stoppingDistance);

        // Hands the body to physics for at least minimumDuration seconds of game time.
        public void BeginPhysicsControl(float minimumDuration)
        {
            if (IsShutdown) return;
            Capture();
            if (!UnderPhysics)
            {
                Vector3 carried = Agent.enabled && Agent.isOnNavMesh ? Agent.velocity : Vector3.zero;
                hasDestination = false;
                Agent.enabled = false;
                Body.isKinematic = false; Body.useGravity = true;
                Body.constraints = RigidbodyConstraints.FreezeRotation; // stay upright while alive
                Body.linearVelocity = carried;
                UnderPhysics = true;
            }
            physicsUntil = Mathf.Max(physicsUntil, Time.time + minimumDuration);
            Body.WakeUp();
        }

        public void ApplyImpulse(Vector3 deltaVelocity, Vector3 point)
        {
            var death = GetComponent<PhysicsDeath>();
            if (death != null && death.Activated) { death.ApplyCorpseImpulse(deltaVelocity, point); return; }
            if (IsShutdown) return;
            bool tuned = TryGetComponent<CombatEnemy>(out var enemy) && enemy.settings != null;
            BeginPhysicsControl(tuned ? enemy.settings.flinchDuration : defaultFlinch);
            Body.AddForce(deltaVelocity * (tuned ? enemy.settings.knockbackScale : 1), ForceMode.VelocityChange);
        }

        // Self-propelled burst (melee lunge): physics owns the body for the duration, no knockback scaling.
        public void Dash(Vector3 velocityChange, float duration)
        {
            if (IsShutdown) return;
            BeginPhysicsControl(duration);
            Body.AddForce(velocityChange, ForceMode.VelocityChange);
        }

        // Returns true once the agent owns the body again.
        public bool TryResume()
        {
            if (IsShutdown) return false;
            if (!UnderPhysics) return true;
            if (Time.time < physicsUntil || Body.linearVelocity.sqrMagnitude > resumeSpeed * resumeSpeed) return false;
            float offset = Agent.baseOffset;
            if (!NavMesh.SamplePosition(transform.position - Vector3.up * offset, out var hit, navMeshSnapDistance + offset, Agent.areaMask))
                return false; // knocked off the mesh: stay physical until it lands somewhere walkable
            Body.linearVelocity = Vector3.zero; Body.angularVelocity = Vector3.zero;
            Body.isKinematic = true; Body.constraints = navigationConstraints;
            transform.position = hit.position + Vector3.up * offset;
            Agent.enabled = true; Agent.Warp(hit.position);
            UnderPhysics = false;
            return true;
        }

        // Permanent: called by PhysicsDeath. After this only physics moves the body.
        public void Shutdown()
        {
            if (IsShutdown) return;
            IsShutdown = true; UnderPhysics = false; hasDestination = false;
            if (Agent.enabled && Agent.isOnNavMesh) { Agent.isStopped = true; Agent.ResetPath(); }
            Agent.enabled = false;
        }

        private void FixedUpdate() { if (UnderPhysics) TryResume(); }
    }
}

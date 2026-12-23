using Jimmy.Combat;
using Jimmy.Movement;
using UnityEngine;

namespace Jimmy.Facility
{
    // Lives on the window's trigger sensor ("Shatter Sensor", Ignore Raycast layer, ~0.9 m deep on each side).
    // Bullets and explosions already break the pane through the existing Breakable (IDamageable).
    // This adds body impacts the combat code does not route to Breakable: the player smashing through at speed,
    // thrown weapons and flung bodies. The pane breaks *before* contact, so the impactor keeps its momentum.
    [DisallowMultipleComponent]
    public sealed class FacilityGlassImpact : MonoBehaviour
    {
        public Breakable breakable;
        public Collider sensor;
        [Tooltip("Pane size in metres, centred on this transform (local X/Y).")]
        public Vector2 paneSize = new Vector2(2.4f, 1.6f);
        [Tooltip("The impactor's centre of mass must be within the pane rectangle grown by this margin.")]
        [Min(0)] public float paneMargin = 0.25f;
        [Tooltip("Player speed towards the pane (m/s) that smashes through: sprint-jump, slide-jump, launch.")]
        [Min(0)] public float playerBreakSpeed = 6.5f;
        [Tooltip("Any other dynamic rigidbody (thrown weapon, corpse, barrel).")]
        [Min(0)] public float bodyBreakSpeed = 5f;
        [Tooltip("Fraction of the impactor velocity handed to the shards.")]
        [Range(0, 1)] public float shardCarry = 0.35f;

        public bool IsBroken => breakable == null || breakable.IsBroken;

        private void OnTriggerEnter(Collider other) => Consider(other);
        private void OnTriggerStay(Collider other) => Consider(other);

        private void Consider(Collider other)
        {
            if (IsBroken) { DisableSensor(); return; }
            var body = other.attachedRigidbody;
            if (body == null || body.isKinematic || body.transform.IsChildOf(breakable.transform)) return;
            bool isPlayer = body.GetComponent<RigidbodyMotor>() != null;
            if (ShouldShatter(body.linearVelocity, body.worldCenterOfMass, isPlayer))
                Smash(body.linearVelocity, body.worldCenterOfMass, body.gameObject);
        }

        // Pure test of one impactor: inside the pane rectangle and moving towards the pane fast enough.
        public bool ShouldShatter(Vector3 velocity, Vector3 worldPoint, bool isPlayer)
        {
            Vector3 local = transform.InverseTransformPoint(worldPoint);
            if (Mathf.Abs(local.x) > paneSize.x * 0.5f + paneMargin || Mathf.Abs(local.y) > paneSize.y * 0.5f + paneMargin)
                return false;
            float side = local.z >= 0f ? 1f : -1f;
            float approach = -Vector3.Dot(velocity, transform.forward) * side;
            return approach >= (isPlayer ? playerBreakSpeed : bodyBreakSpeed);
        }

        public bool Smash(Vector3 velocity, Vector3 point, GameObject source)
        {
            if (IsBroken) return false;
            float damage = breakable.settings != null ? breakable.settings.health : 1f;
            Vector3 direction = velocity.sqrMagnitude > 1e-6f ? velocity.normalized : transform.forward;
            breakable.Break(new DamageHit(damage, point, direction, source));
            if (!breakable.IsBroken) return false;
            foreach (var fragment in breakable.fragments)
                if (fragment != null && !fragment.isKinematic)
                    fragment.AddForce(velocity * shardCarry, ForceMode.VelocityChange);
            if (CombatEffects.Instance != null) CombatEffects.Instance.Impact(point);
            DisableSensor();
            return true;
        }

        private void DisableSensor()
        {
            if (sensor != null && sensor.enabled) sensor.enabled = false;
        }
    }
}

using System;
using UnityEngine;
namespace Jimmy.Combat
{
    // Implemented by the visual prefab (Jimmy.Weapons.WeaponSockets) so combat code can find the barrel exit.
    public interface IWeaponMuzzle { Transform Muzzle { get; } }

    [DefaultExecutionOrder(200)]
    [RequireComponent(typeof(Rigidbody), typeof(BoxCollider))]
    public sealed class PhysicalWeapon : MonoBehaviour
    {
        public WeaponRuntimeState Runtime { get; private set; }
        public PhysicalWeaponSettings Settings { get; private set; }
        public Rigidbody Body { get; private set; }
        public Collider Solid { get; private set; }
        public event Action<WeaponActionEvent> ActionCommitted;
        public bool IsReady => Runtime != null && Settings != null && Body != null && Solid != null;
        public bool IsOwned => Runtime != null && Runtime.OwnerId != Guid.Empty;
        public float PickupBlockedUntil { get; private set; }
        private Renderer[] visuals;
        private Collider[] ignoredOwner;
        private float ignoreUntil;
        private bool dispatching;
        public bool IsDangerous { get; private set; }
        private Vector3 prePhysicsVelocity;
        private GameObject thrower;
        private Quaternion idleLocalRotation;
        private Vector3 idleLocalPosition;
        public string LastThrowFailure { get; private set; }
        public bool IsReloading => Runtime != null && Runtime.IsReloading;
        public event Action<PhysicalWeapon> RoundChambered;
        public bool BeginReload() => IsReady && !dispatching && Runtime.BeginReload();
        public void CancelReload() { Runtime?.CancelReload(); }
        public void TickReload(float deltaTime)
        {
            if (!IsReady || Runtime.State != PhysicalWeaponState.HeldActive) return;
            int loaded = Runtime.AdvanceReload(deltaTime);
            // One mechanism click per completed flip, one event per chambered round.
            if (loaded > 0) GetComponentInParent<CombatFeedback>()?.Chambered(Runtime.Definition);
            for (int i = 0; i < loaded; i++) RoundChambered?.Invoke(this);
            if (Runtime.State != PhysicalWeaponState.HeldActive) return;
            var offset = Runtime.IsReloading ? Quaternion.AngleAxis(Runtime.ReloadDegrees, Vector3.right) : Quaternion.identity;
            var desiredRotation = idleLocalRotation * offset;
            var pivot = Runtime.Definition.triggerGuardPivot;
            var desiredPosition = idleLocalPosition + idleLocalRotation * (pivot - offset * pivot);
            if (Runtime.IsReloading)
                transform.SetLocalPositionAndRotation(desiredPosition, desiredRotation);
            else
            {
                float blend = 1 - Mathf.Exp(-Runtime.Definition.flipReturnSpeed * deltaTime);
                transform.localRotation = Quaternion.Slerp(transform.localRotation, idleLocalRotation, blend);
                transform.localPosition = Vector3.Lerp(transform.localPosition, idleLocalPosition, blend);
            }
        }
        private void LateUpdate() => TickReload(Time.deltaTime);
        private void OnDisable() => CancelReload();
        internal bool IsDispatching => dispatching;
        public WeaponFireAnimator FireAnimator { get; private set; }
        // Hand position at rest, in the space of the held weapon's parent: pivot of the fire animation.
        public Vector3 HeldGripPoint => idleLocalPosition + idleLocalRotation * (Runtime != null ? Runtime.Definition.triggerGuardPivot : Vector3.zero);
        private IWeaponMuzzle muzzleSocket;
        private bool muzzleSearched;
        // Barrel exit in this weapon's local space: the model's MuzzlePoint, else the front face of the physical box.
        public Vector3 MuzzleLocalPoint
        {
            get
            {
                if (!muzzleSearched) { muzzleSocket = GetComponentInChildren<IWeaponMuzzle>(true); muzzleSearched = true; }
                var muzzle = muzzleSocket as UnityEngine.Object != null ? muzzleSocket.Muzzle : null;
                if (muzzle != null) return transform.InverseTransformPoint(muzzle.position);
                return new Vector3(0f, 0f, Runtime != null ? Runtime.Definition.bodySize.z * 0.5f : 0.3f);
            }
        }

        // World muzzle position. While held it uses the rest pose, so a shot that interrupts the flip reload
        // (or the return blend after it) still draws its tracer from where the barrel settles, not mid-spin.
        public Vector3 MuzzlePosition
        {
            get
            {
                var local = MuzzleLocalPoint;
                if (Runtime != null && Runtime.State == PhysicalWeaponState.HeldActive && transform.parent != null)
                    return transform.parent.TransformPoint(idleLocalPosition + idleLocalRotation * Vector3.Scale(local, transform.localScale));
                return transform.TransformPoint(local);
            }
        }
        public void Initialize(PhysicalWeaponSettings settings, WeaponDefinition definition = null)
        {
            if (Runtime != null) throw new InvalidOperationException("Physical weapon already initialized.");
            Settings = settings; Runtime = new WeaponRuntimeState(definition != null ? definition : settings.pistol);
            Body = GetComponent<Rigidbody>(); Solid = GetComponent<BoxCollider>();
            ((BoxCollider)Solid).size = Runtime.Definition.bodySize;
            Body.mass = settings.mass; Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            visuals = GetComponentsInChildren<Renderer>(true);
            Body.position = settings.homePosition;
            var pickup = GetComponent<WeaponPickup>() ?? gameObject.AddComponent<WeaponPickup>();
            pickup.weapon = Runtime.Definition; pickup.physicalWeapon = this;
            FireAnimator = GetComponent<WeaponFireAnimator>();
            if (FireAnimator == null) FireAnimator = gameObject.AddComponent<WeaponFireAnimator>();
            FireAnimator.Bind(this);
        }
        public bool IsHeldBy(PhysicalPistolPilot owner) => IsReady && owner != null &&
            Runtime.OwnerId == owner.OwnerId;
        public bool CanRecover(float now) => IsReady && !IsOwned && now >= PickupBlockedUntil && !dispatching;
        public bool TryPickup(PhysicalPistolPilot owner, float now)
        {
            if (owner == null || !owner.Accepts(this) || !CanRecover(now) || owner.Combat == null ||
                owner.View == null || owner.View.playerCamera == null || owner.Combat.PhysicalPilot != owner) return false;
            // Validate the recipient before taking the weapon out of world physics.
            owner.Combat.Initialize();
            if (owner.Combat.tuning == null || owner.Combat.tuning.weapons == null ||
                Array.IndexOf(owner.Combat.tuning.weapons, Runtime.Definition) < 0) return false;
            var action = Runtime.WasHeld ? WeaponActionKind.Recover : WeaponActionKind.Pickup;
            if (!Runtime.TryTransition(action, owner.OwnerId, now, out var change)) return false;
            owner.Adopt(this); Hold(owner, true); owner.Combat.RefreshWeaponModels();
            Emit(change); return true;
        }
        public bool SetActiveHeld(PhysicalPistolPilot owner, bool active, float now)
        {
            if (dispatching || !IsHeldBy(owner) || owner.View == null || owner.View.playerCamera == null) return false;
            if (Runtime.State == (active ? PhysicalWeaponState.HeldActive : PhysicalWeaponState.HeldStowed)) return true;
            if (!Runtime.TryTransition(active ? WeaponActionKind.Equip : WeaponActionKind.Stow,
                owner.OwnerId, now, out var change)) return false;
            Hold(owner, active); Emit(change); return true;
        }
        private void Hold(PhysicalPistolPilot owner, bool visible)
        {
            IsDangerous = false; thrower = null;
            if (!Body.isKinematic) { Body.linearVelocity = Vector3.zero; Body.angularVelocity = Vector3.zero; }
            Solid.enabled = false; RestoreOwnerCollision();
            Body.interpolation = RigidbodyInterpolation.None;
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            Body.isKinematic = true; Body.useGravity = false;
            var camera = owner.View.playerCamera.transform;
            var rig = ViewModelRig.Ensure(camera, owner.gameObject);
            transform.SetParent(rig != null ? rig.transform : camera, false);
            transform.localPosition = Settings.heldPosition + Runtime.Definition.viewModelOffset;
            transform.localRotation = Quaternion.Euler(Settings.heldEuler);
            idleLocalRotation = transform.localRotation; idleLocalPosition = transform.localPosition;
            foreach (var mesh in visuals) if (mesh != null) mesh.enabled = visible;
        }
        public bool TryThrow(PhysicalPistolPilot owner, float now)
        {
            LastThrowFailure = null;
            if (dispatching || !IsHeldBy(owner) || Runtime.State != PhysicalWeaponState.HeldActive ||
                owner.View == null || owner.View.playerCamera == null || owner.Combat == null ||
                !owner.TryGetComponent<Rigidbody>(out var playerBody)) return false;
            // Snapshot every launch dependency before detaching or changing ownership.
            var camera = owner.View.playerCamera.transform;
            Vector3 direction = camera.forward, spinAxis = camera.right;
            // Queries and interpolated transforms must all use the same launch snapshot.
            Vector3 cameraPosition = camera.position + playerBody.position - owner.transform.position;
            Quaternion rotation = camera.rotation;
            Vector3 velocity = playerBody.linearVelocity + direction * Settings.throwSpeed;
            float radius = Runtime.Definition.bodySize.magnitude * 0.5f;
            foreach (var hit in Physics.OverlapSphere(cameraPosition, radius, ~0, QueryTriggerInteraction.Ignore))
                if (hit != Solid && !hit.transform.IsChildOf(owner.transform)) return false;
            float clearance = radius + Settings.collisionSkin;
            if (owner.TryGetComponent<CapsuleCollider>(out var capsule))
                clearance += capsule.radius * Mathf.Max(owner.transform.lossyScale.x, owner.transform.lossyScale.z);
            Vector3 launch = cameraPosition + direction * Mathf.Max(Settings.throwSpawnDistance, clearance);
            Vector3 horizontal = Vector3.ProjectOnPlane(launch - playerBody.position, Vector3.up);
            if (horizontal.magnitude < clearance)
                launch += owner.transform.forward * (clearance - horizontal.magnitude);
            Vector3 sweep = launch - cameraPosition;
            float distance = sweep.magnitude;
            foreach (var hit in Physics.SphereCastAll(cameraPosition, radius, sweep.normalized, distance, ~0, QueryTriggerInteraction.Ignore))
                if (hit.collider != Solid && !hit.collider.transform.IsChildOf(owner.transform))
                    distance = Mathf.Min(distance, Mathf.Max(0, hit.distance - Settings.collisionSkin));
            launch = cameraPosition + sweep.normalized * distance;
            // A cramped launch is rejected while still held, rather than clipping through a wall/player.
            foreach (var hit in Physics.OverlapBox(launch, Runtime.Definition.bodySize * 0.5f, rotation, ~0, QueryTriggerInteraction.Ignore))
                if (hit != Solid) { LastThrowFailure = "Blocked launch: " + hit.name + " at " + launch; return false; }
            var ownerColliders = owner.GetComponentsInChildren<Collider>();
            if (!Runtime.TryTransition(WeaponActionKind.Throw, owner.OwnerId, now, out var change)) return false;
            transform.SetParent(null, true);
            Body.interpolation = RigidbodyInterpolation.None;
            transform.SetPositionAndRotation(launch, rotation);
            Body.position = launch; Body.rotation = rotation;
            Solid.enabled = true;
            ignoredOwner = ownerColliders;
            foreach (var collider in ignoredOwner)
                if (collider != null && collider != Solid) Physics.IgnoreCollision(Solid, collider, true);
            PickupBlockedUntil = now + Settings.pickupLockSeconds;
            ignoreUntil = now + Settings.ownerCollisionGrace;
            Body.isKinematic = false;
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Body.useGravity = true;
            Body.linearVelocity = velocity;
            prePhysicsVelocity = velocity; thrower = owner.gameObject; IsDangerous = true;
            Body.angularVelocity = Vector3.zero;
            Body.maxAngularVelocity = Mathf.Max(Body.maxAngularVelocity, Settings.throwSpin);
            Body.AddTorque(spinAxis * Settings.throwSpin, ForceMode.VelocityChange);
            Body.WakeUp();
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            owner.Combat.RefreshWeaponModels();
            Emit(change); return true;
        }
        private void OnCollisionEnter(Collision collision)
        {
            if (!IsReady || dispatching || !IsDangerous) return;
            IsDangerous = false;
            if (!Runtime.TryTransition(WeaponActionKind.Land, Guid.Empty, Time.time, out var change)) return;
            var point = collision.contactCount > 0 ? collision.GetContact(0).point : Body.position;
            if (thrower != null)
            {
                var feedback = thrower.GetComponent<CombatFeedback>();
                if (feedback != null && feedback.settings != null)
                    feedback.TriggerShake(feedback.settings.throwShake, feedback.settings.throwShakeDuration);
            }
            WeaponPhysics.ThrownImpact(Settings, collision.collider, point, prePhysicsVelocity, thrower);
            Emit(change);
        }
        private void FixedUpdate()
        {
            if (!IsReady) { RestoreOwnerCollision(); return; }
            if (IsDangerous) prePhysicsVelocity = Body.linearVelocity;
            if (ignoredOwner != null && Time.time >= ignoreUntil)
            {
                bool overlaps = false;
                foreach (var other in ignoredOwner)
                    if (other != null && other != Solid && other.enabled && Physics.ComputePenetration(Solid, transform.position, transform.rotation,
                        other, other.transform.position, other.transform.rotation, out _, out _)) overlaps = true;
                // Never re-enable owner collision while still intersecting the capsule.
                if (!overlaps) RestoreOwnerCollision();
            }
            if (!IsOwned && (Body.position.y < Settings.rescueBelowY ||
                new Vector2(Body.position.x, Body.position.z).magnitude > Settings.rescueHorizontalRange))
                ReturnHome(Time.time);
        }
        public bool ReturnHome(float now)
        {
            if (!IsReady || dispatching || IsOwned || now < PickupBlockedUntil ||
                !Runtime.TryTransition(WeaponActionKind.ReturnHome, Guid.Empty, now, out var change)) return false;
            IsDangerous = false; thrower = null;
            RestoreOwnerCollision(); transform.SetParent(null, true);
            Body.position = Settings.homePosition; Body.rotation = Quaternion.identity;
            Body.linearVelocity = Body.angularVelocity = Vector3.zero;
            Emit(change); return true;
        }
        private void RestoreOwnerCollision()
        {
            if (ignoredOwner == null || Solid == null) return;
            foreach (var other in ignoredOwner) if (other != null && other != Solid) Physics.IgnoreCollision(Solid, other, false);
            ignoredOwner = null;
        }
        private void Emit(WeaponActionEvent change)
        {
            // Publish only after ownership and physics agree. Observers cannot re-enter transitions.
            dispatching = true;
            try
            {
                if (ActionCommitted == null) return;
                foreach (Action<WeaponActionEvent> observer in ActionCommitted.GetInvocationList())
                    try { observer(change); } catch (Exception error) { Debug.LogException(error); }
            }
            finally { dispatching = false; }
        }
        private void OnDestroy() { RestoreOwnerCollision(); ActionCommitted = null; }
    }
}

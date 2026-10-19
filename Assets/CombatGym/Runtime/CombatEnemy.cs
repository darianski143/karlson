using System;
using Jimmy.Movement;
using UnityEngine;
using UnityEngine.AI;
namespace Jimmy.Combat
{
    // Values 0-3 keep their 0.2 meaning (Telegraph == windup); 0.3 states are appended.
    public enum EnemyState { Idle, Telegraph, Recovering, Dead, Patrol, Chase, Reposition, Attack, Stunned }

    // Enemy brain (FSM). Without EnemyLocomotion it is the 0.2 stationary sentry; with EnemyLocomotion + NavMeshAgent
    // it patrols, chases and repositions. Movement authority lives in EnemyLocomotion, visuals in EnemyTelegraph.
    [RequireComponent(typeof(CombatHealth), typeof(PhysicsDeath))]
    public sealed class CombatEnemy : MonoBehaviour
    {
        public EnemySettings settings;
        public Transform target;
        public LineRenderer warningBeam;
        [Tooltip("Optional patrol route, visited in order and looped. Keep waypoints outside the enemy hierarchy.")]
        public Transform[] waypoints;
        [Tooltip("Projectile attack material; falls back to the warning beam material.")]
        public Material projectileMaterial;

        public EnemyState State { get; private set; }
        public float StateSince { get; private set; }
        public bool IsAware { get; private set; }
        public bool AimLocked { get; private set; }
        public Vector3 LockedAim => lockedAim;
        public Vector3 LastKnownTargetPosition => lastKnown;
        public int AttacksReleased { get; private set; }
        public bool IsMobile => Locomotion != null && Locomotion.isActiveAndEnabled && !Locomotion.IsShutdown;
        public event Action<EnemyState, EnemyState> StateChanged;

        private CombatHealth health;
        private EnemyLocomotion locomotion;
        private EnemyTelegraph telegraph;
        private bool bound, locomotionLooked;
        private Vector3 lockedAim, lastKnown;
        private bool hasLastKnown;
        private float windupStarted, nextAttack, stateUntil, stunUntil, lastSeen = float.NegativeInfinity;
        private float nextReposition, lastTick = float.NaN, searchUntil = float.NaN, homeYaw, waypointWaitUntil = float.NaN;
        private int waypointIndex, repositionSide = 1;
        private Vector3? pendingThreat; // light hit: dodge once navigation is back (the flinch disables the agent first)

        private Vector3 Eye => transform.position + settings.eyeOffset;
        private float Now => Application.isPlaying || float.IsNaN(lastTick) ? Time.time : lastTick;
        private EnemyLocomotion Locomotion
        {
            get { if (!locomotionLooked) { locomotionLooked = true; TryGetComponent(out locomotion); } return locomotion; }
        }
        private EnemyTelegraph Telegraph
        {
            get
            {
                if (telegraph != null) return telegraph;
                if (!TryGetComponent(out telegraph)) telegraph = gameObject.AddComponent<EnemyTelegraph>();
                if (telegraph.beam == null) telegraph.beam = warningBeam;
                return telegraph;
            }
        }

        // ---------- Perception ----------
        private Vector3 TargetAim()
        {
            var motor = target.GetComponent<RigidbodyMotor>();
            return target.position + (motor != null ? Vector3.up * motor.Height * 0.5f : Vector3.zero);
        }
        public bool HasLineOfSight()
        {
            if (settings == null || target == null) return false;
            Vector3 delta = TargetAim() - Eye;
            return delta.magnitude <= settings.range &&
                CombatQueries.Raycast(new Ray(Eye, delta.normalized), delta.magnitude + 0.01f, settings.visibilityMask, transform, out var hit) &&
                hit.collider.transform.IsChildOf(target);
        }
        public bool InVisionCone()
        {
            if (settings == null || target == null) return false;
            if (settings.visionConeDegrees >= 360) return true;
            Vector3 delta = TargetAim() - Eye;
            if (delta.magnitude <= settings.proximityRadius) return true;
            Vector3 flat = Vector3.ProjectOnPlane(delta, Vector3.up), forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            return flat.sqrMagnitude < 0.0001f || Vector3.Angle(forward, flat) <= settings.visionConeDegrees * 0.5f;
        }
        public bool CanSeeTarget() => InVisionCone() && HasLineOfSight();

        // ---------- Main loop ----------
        private void Update() => Tick(Time.time);
        public void Tick(float now)
        {
            if (settings == null) return;
            float deltaTime = float.IsNaN(lastTick) ? 0 : Mathf.Clamp(now - lastTick, 0, 0.1f);
            lastTick = now;
            Bind();
            if (health.IsDead) { EnterDead(now); return; }
            bool targetValid = target != null && !(target.TryGetComponent<CombatHealth>(out var targetHealth) && targetHealth.IsDead);
            if (!targetValid)
            {
                IsAware = false; hasLastKnown = false;
                if (State != EnemyState.Stunned) { CancelWindup(); TickPassive(now, deltaTime); }
                else TickStunned(now);
                return;
            }

            bool sees = CanSeeTarget();
            if (sees) { lastKnown = TargetAim(); hasLastKnown = true; lastSeen = now; IsAware = true; }
            else if (IsAware && now - lastSeen > settings.memoryDuration) IsAware = false;

            switch (State)
            {
                case EnemyState.Stunned: TickStunned(now); break;
                case EnemyState.Telegraph: TickWindup(now, sees, deltaTime); break;
                case EnemyState.Attack:
                    if (now >= stateUntil) { SetState(EnemyState.Recovering, now); stateUntil = IsMobile ? now + settings.postAttackPause : nextAttack; }
                    break;
                case EnemyState.Recovering:
                    if (sees) Face(lastKnown, deltaTime);
                    if (now >= stateUntil) SetState(IsAware && IsMobile ? EnemyState.Chase : PassiveState, now);
                    break;
                case EnemyState.Reposition:
                    if (sees) Face(lastKnown, deltaTime); else FaceMovement(deltaTime);
                    if (now >= stateUntil || Locomotion == null || Locomotion.Arrived(0.4f) || !Locomotion.CanNavigate)
                        SetState(EnemyState.Chase, now);
                    break;
                case EnemyState.Chase: TickChase(now, sees, deltaTime); break;
                default: // Idle / Patrol
                    if (sees && TryBeginWindup(now)) break;
                    if ((IsAware || hasLastKnown) && IsMobile) { SetState(EnemyState.Chase, now); break; }
                    TickPassive(now, deltaTime);
                    break;
            }
        }

        private EnemyState PassiveState => IsMobile && waypoints != null && waypoints.Length > 0 ? EnemyState.Patrol : EnemyState.Idle;

        private void TickPassive(float now, float deltaTime)
        {
            var passive = PassiveState;
            if (State != passive) { SetState(passive, now); homeYaw = transform.eulerAngles.y; }
            if (passive == EnemyState.Patrol)
            {
                var point = waypoints[waypointIndex % waypoints.Length];
                if (point == null) { waypointIndex++; return; }
                if (float.IsNaN(waypointWaitUntil))
                {
                    Locomotion.MoveTo(point.position, settings.patrolSpeed);
                    FaceMovement(deltaTime);
                    if (Locomotion.Arrived(0.4f)) waypointWaitUntil = now + settings.waypointPause;
                }
                else if (now >= waypointWaitUntil) { waypointWaitUntil = float.NaN; waypointIndex = (waypointIndex + 1) % waypoints.Length; }
                return;
            }
            if (IsMobile && hasLastKnown == false) Locomotion.Stop();
            // Inspect: sweep the head/body around the home heading. Only meaningful with a limited cone.
            if (settings.visionConeDegrees < 360 && settings.idleScanSpeed > 0 && settings.idleScanAngle > 0 && Application.isPlaying)
            {
                float yaw = homeYaw + Mathf.PingPong((now - StateSince) * settings.idleScanSpeed, 2 * settings.idleScanAngle) - settings.idleScanAngle;
                FaceYaw(yaw, deltaTime);
            }
        }

        private void TickChase(float now, bool sees, float deltaTime)
        {
            if (!IsMobile) { SetState(PassiveState, now); return; }
            if (sees && TryBeginWindup(now)) return;
            Vector3 targetPosition = target.position;
            float distance = Vector3.Distance(transform.position, targetPosition);
            if (pendingThreat.HasValue && Locomotion.CanNavigate)
            {
                var threat = pendingThreat.Value; pendingThreat = null;
                if (now >= nextReposition && BeginReposition(now, threat)) return;
            }
            if (sees && settings.attackKind != EnemyAttackKind.Melee && now >= nextReposition &&
                (distance < settings.tooCloseDistance || settings.strafeWhileEngaged && distance <= settings.preferredDistance + 2) &&
                BeginReposition(now, targetPosition)) return;
            if (sees)
            {
                searchUntil = float.NaN;
                Locomotion.MoveTo(targetPosition, settings.chaseSpeed, Mathf.Min(settings.preferredDistance, AttackReach * 0.9f));
                Face(lastKnown, deltaTime);
                return;
            }
            if (!hasLastKnown) { SetState(PassiveState, now); return; }
            // Lost sight: go to the last known position, then look around before giving up.
            Locomotion.MoveTo(lastKnown, settings.chaseSpeed, 0.5f);
            FaceMovement(deltaTime);
            if (Locomotion.Arrived(0.6f) || !IsAware)
            {
                if (float.IsNaN(searchUntil)) { searchUntil = now + settings.searchDuration; homeYaw = transform.eulerAngles.y; }
                FaceYaw(homeYaw + Mathf.Sin((now - (searchUntil - settings.searchDuration)) * 2.5f) * 70, deltaTime);
                if (now >= searchUntil) { searchUntil = float.NaN; hasLastKnown = false; IsAware = false; SetState(PassiveState, now); }
            }
        }

        // ---------- Windup / telegraph ----------
        private float AttackReach => settings.attackKind == EnemyAttackKind.Melee ? settings.meleeRange : settings.range;
        private float AimLock => Mathf.Clamp(settings.aimLockDuration, 0, settings.windup * 0.9f);
        private bool Advances => settings.advanceDuringWindup && IsMobile;
        // A rusher may start its windup a little outside reach: it keeps closing in while charging.
        private float WindupStartReach => AttackReach + (Advances ? settings.chaseSpeed * settings.windupMoveScale * settings.windup : 0);

        private bool TryBeginWindup(float now)
        {
            if (now < nextAttack || Vector3.Distance(Eye, lastKnown) > WindupStartReach) return false;
            if (Locomotion != null && !Advances) Locomotion.Stop();
            windupStarted = now; AimLocked = false; lockedAim = lastKnown;
            SetState(EnemyState.Telegraph, now);
            ShowTelegraph(lockedAim, 0, false, now);
            return true;
        }

        private void TickWindup(float now, bool sees, float deltaTime)
        {
            float trackingEnd = windupStarted + settings.windup - AimLock;
            if (!AimLocked)
            {
                if (sees) lockedAim = lastKnown;      // track while charging
                if (now >= trackingEnd) AimLocked = true; // freeze on last known position: dodge window
                Face(lockedAim, deltaTime);
            }
            // Rush: chase the live target while tracking, then commit to the locked point.
            if (Advances) Locomotion.MoveTo(AimLocked ? lockedAim : target.position, settings.chaseSpeed * settings.windupMoveScale, 0.3f);
            float charge = (now - windupStarted) / Mathf.Max(0.0001f, trackingEnd - windupStarted);
            Vector3 direction = (lockedAim - Eye).normalized;
            Vector3 beamEnd = AimLocked ? Eye + direction * Mathf.Min(AttackReach, Vector3.Distance(Eye, lockedAim) + 2) : lockedAim;
            if (IsMelee) ShowTelegraph(lockedAim, charge, AimLocked, now);
            else Telegraph.Show(Eye, beamEnd, charge, AimLocked, now);
            if (now >= windupStarted + settings.windup) Release(now);
        }

        private void Release(float now)
        {
            Telegraph.Hide();
            Vector3 direction = (lockedAim - Eye).normalized;
            if (direction.sqrMagnitude < 0.0001f) direction = transform.forward;
            switch (settings.attackKind)
            {
                case EnemyAttackKind.Projectile:
                    var material = projectileMaterial != null ? projectileMaterial : warningBeam != null ? warningBeam.sharedMaterial : null;
                    for (int i = 0; i < Pellets; i++)
                        EnemyProjectile.Launch(Eye, PelletDirection(direction, i), settings, gameObject, material, now);
                    break;
                case EnemyAttackKind.Melee:
                    MeleeStrike(direction, now); // no raycast tracer, no projectile
                    break;
                default:
                    for (int i = 0; i < Pellets; i++)
                    {
                        Vector3 pellet = PelletDirection(direction, i);
                        Vector3 end = Eye + pellet * settings.range;
                        if (CombatQueries.Raycast(new Ray(Eye, pellet), settings.range, settings.visibilityMask, transform, out var hit))
                        {
                            end = hit.point;
                            CombatQueries.Deliver(hit.collider, new DamageHit(settings.damage, hit.point, pellet, gameObject), pellet * settings.impulse);
                        }
                        CombatEffects.Instance?.Trace(Eye, end);
                    }
                    break;
            }
            AttacksReleased++; AimLocked = false;
            nextAttack = now + settings.recovery;
            SetState(EnemyState.Attack, now); stateUntil = now + settings.attackHold;
        }

        // ---------- Melee ----------
        private bool IsMelee => settings.attackKind == EnemyAttackKind.Melee;
        private Vector3 SwingForward(Vector3 aim)
        {
            Vector3 flat = Vector3.ProjectOnPlane(aim - transform.position, Vector3.up);
            return flat.sqrMagnitude > 0.0001f ? flat.normalized : Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        }
        private void ShowTelegraph(Vector3 aim, float charge, bool locked, float now)
        {
            if (IsMelee) Telegraph.ShowMelee(transform.position, SwingForward(aim), settings.meleeRange, settings.meleeArcDegrees, charge, locked, now);
            else Telegraph.Show(Eye, aim, charge, locked, now);
        }

        // Overlap in front of the enemy: everything damageable inside reach and the swing arc is hit once,
        // with knockback away from the enemy; a short physical lunge sells the swing.
        private readonly System.Collections.Generic.HashSet<Transform> meleeVictims = new System.Collections.Generic.HashSet<Transform>();
        public int LastMeleeHits { get; private set; }
        private void MeleeStrike(Vector3 aimDirection, float now)
        {
            Vector3 forward = SwingForward(lockedAim);
            float reach = settings.meleeRange, radius = settings.meleeRadius;
            Vector3 center = Eye + forward * (reach * 0.5f);
            Vector3 push = (forward + Vector3.up * 0.25f).normalized * settings.impulse;
            float halfArc = settings.meleeArcDegrees * 0.5f;
            meleeVictims.Clear(); LastMeleeHits = 0;
            foreach (var collider in Physics.OverlapSphere(center, reach * 0.5f + radius, settings.visibilityMask, QueryTriggerInteraction.Ignore))
            {
                if (collider.transform.IsChildOf(transform)) continue;
                var identity = CombatQueries.Identity(collider);
                if (identity == null || meleeVictims.Contains(identity)) continue;
                if (identity.GetComponentInParent<CombatEnemy>() != null) continue; // no friendly fire between enemies
                if (CombatQueries.Find<IDamageable>(collider) == null) continue;
                Vector3 point = collider.ClosestPoint(Eye);
                Vector3 offset = Vector3.ProjectOnPlane(point - Eye, Vector3.up);
                if (offset.magnitude > reach + radius) continue;
                if (offset.sqrMagnitude > 0.0001f && Vector3.Angle(forward, offset) > halfArc) continue;
                // Walls between the enemy and the victim block the swing.
                if (CombatQueries.Raycast(new Ray(Eye, (point - Eye).normalized), Vector3.Distance(Eye, point) + 0.01f, settings.visibilityMask, transform, out var block) &&
                    CombatQueries.Identity(block.collider) != identity) continue;
                meleeVictims.Add(identity);
                if (!CombatQueries.Deliver(collider, new DamageHit(settings.damage, point, forward, gameObject), push)) continue;
                LastMeleeHits++;
                CombatEffects.Instance?.Impact(point);
                var feedback = identity.GetComponentInParent<CombatFeedback>();
                if (feedback != null) feedback.TriggerShake(settings.meleeShake, settings.meleeShakeDuration);
            }
            if (LastMeleeHits > 0 && settings.meleeHitStop > 0) TimeDirector.Instance?.TriggerHitStop(settings.meleeHitStop, settings.meleeHitStopScale);
            if (IsMobile && settings.meleeLungeSpeed > 0) Locomotion.Dash(forward * settings.meleeLungeSpeed, settings.meleeLungeDuration);
            Telegraph.MeleeStrike(transform.position, forward, reach, settings.meleeArcDegrees, now);
        }

        private int Pellets => Mathf.Max(1, settings.pellets);
        // Same deterministic golden-angle disk as the player shotgun, centred on the locked aim.
        private Vector3 PelletDirection(Vector3 direction, int index) =>
            Pellets <= 1 ? direction : WeaponPhysics.PelletDirection(direction, index, Pellets, settings.spreadDegrees);

        private void CancelWindup()
        {
            AimLocked = false;
            if (telegraph != null || warningBeam != null) Telegraph.Hide();
        }

        // ---------- Reposition ----------
        private bool BeginReposition(float now, Vector3 threat)
        {
            if (!IsMobile || !Locomotion.CanNavigate) return false;
            Vector3 away = Vector3.ProjectOnPlane(transform.position - threat, Vector3.up);
            away = away.sqrMagnitude > 0.0001f ? away.normalized : -transform.forward;
            Vector3 lateral = Vector3.Cross(Vector3.up, away);
            for (int attempt = 0; attempt < 2; attempt++, repositionSide = -repositionSide)
            {
                Vector3 candidate = transform.position + lateral * (settings.strafeDistance * repositionSide) + away * settings.retreatDistance;
                if (!NavMesh.SamplePosition(candidate, out var hit, 2, Locomotion.Agent.areaMask)) continue;
                if (!Locomotion.MoveTo(hit.position, settings.repositionSpeed, 0.2f)) continue;
                repositionSide = -repositionSide; // alternate sides next time: readable, not random
                nextReposition = now + settings.repositionCooldown;
                SetState(EnemyState.Reposition, now); stateUntil = now + settings.repositionMaxTime;
                return true;
            }
            nextReposition = now + settings.repositionCooldown * 0.5f;
            return false;
        }

        // ---------- Damage / stun / death ----------
        private void Bind()
        {
            if (bound) return;
            bound = true;
            health = GetComponent<CombatHealth>(); health.Initialize();
            health.Damaged += OnDamaged;
            homeYaw = transform.eulerAngles.y;
        }
        private void Awake()
        {
            if (settings != null) Bind();
            // Global out-of-world rule: every enemy gets a void guard, including ones already placed in scenes.
            if (!TryGetComponent<EnemyVoidGuard>(out _)) gameObject.AddComponent<EnemyVoidGuard>().UseDefaults();
        }
        private void OnDestroy() { if (health != null) health.Damaged -= OnDamaged; }

        private void OnDamaged(DamageHit hit)
        {
            if (settings == null || health == null || health.IsDead || State == EnemyState.Dead) return;
            float now = Now;
            if (hit.Source != null && target != null && hit.Source.transform.IsChildOf(target))
            { IsAware = true; lastKnown = TargetAim(); hasLastKnown = true; lastSeen = now; }
            bool heavy = hit.Cause != DamageCause.Bullet || hit.Amount >= settings.stunDamageThreshold;
            if (heavy) Stun(now, hit.Cause == DamageCause.GunThrow ? settings.throwStunDuration : settings.stunDuration);
            else if (IsMobile && hit.Source != null && now >= nextReposition && settings.attackKind != EnemyAttackKind.Melee &&
                (State == EnemyState.Chase || State == EnemyState.Idle || State == EnemyState.Patrol))
                pendingThreat = hit.Source.transform.position;
        }

        // External alert (encounter spawn, noise): remember where the target was, as if it had just been seen.
        public void Alert(Vector3 position)
        {
            if (settings == null || State == EnemyState.Dead) return;
            Bind();
            IsAware = true; hasLastKnown = true; lastSeen = Now;
            lastKnown = target != null ? TargetAim() : position;
        }

        public void Stun(float now, float duration)
        {
            if (State == EnemyState.Dead || settings == null) return;
            CancelWindup();
            stunUntil = Mathf.Max(State == EnemyState.Stunned ? stunUntil : now, now + duration);
            SetState(EnemyState.Stunned, now);
            if (Locomotion != null) Locomotion.BeginPhysicsControl(duration);
        }

        private void TickStunned(float now)
        {
            if (now < stunUntil) return;
            // Still airborne / off the mesh. The grace period stops a missing NavMesh from freezing the brain forever.
            if (IsMobile && !Locomotion.TryResume() && now < stunUntil + 2) return;
            SetState(IsAware && IsMobile ? EnemyState.Chase : PassiveState, now);
        }

        // Called by PhysicsDeath before the body becomes a corpse.
        public void NotifyDeath() => EnterDead(Now);
        private void EnterDead(float now)
        {
            if (State == EnemyState.Dead) return;
            CancelWindup();
            if (Locomotion != null) Locomotion.Shutdown();
            SetState(EnemyState.Dead, now);
            if (Application.isPlaying) enabled = false;
        }

        private void SetState(EnemyState next, float now)
        {
            if (State == next) return;
            var previous = State; State = next; StateSince = now;
            if (next != EnemyState.Patrol) waypointWaitUntil = float.NaN;
            StateChanged?.Invoke(previous, next);
        }

        // ---------- Facing ----------
        private bool CanTurn => !(Locomotion != null && Locomotion.UnderPhysics);
        private void Face(Vector3 point, float deltaTime)
        {
            Vector3 flat = Vector3.ProjectOnPlane(point - transform.position, Vector3.up);
            if (flat.sqrMagnitude > 0.0001f) FaceYaw(Quaternion.LookRotation(flat).eulerAngles.y, deltaTime);
        }
        private void FaceMovement(float deltaTime)
        {
            Vector3 velocity = Locomotion != null ? Vector3.ProjectOnPlane(Locomotion.DesiredVelocity, Vector3.up) : Vector3.zero;
            if (velocity.sqrMagnitude > 0.01f) FaceYaw(Quaternion.LookRotation(velocity).eulerAngles.y, deltaTime);
        }
        private void FaceYaw(float yaw, float deltaTime)
        {
            if (!CanTurn || deltaTime <= 0 || !IsMobile && settings.visionConeDegrees >= 360) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.Euler(0, yaw, 0), settings.turnSpeed * deltaTime);
        }

        private void OnDisable() { if (telegraph != null) telegraph.Hide(); else if (warningBeam != null) warningBeam.enabled = false; }

#if UNITY_EDITOR
        // ---------- Scene View perception debug (editor only) ----------
        // Plain Gizmos lines only: no Handles, no early return, works in and out of Play Mode.
        private const float GizmoFallbackRange = 24f, GizmoFallbackCone = 110f;
        private const int GizmoArcSegments = 16;

        private void OnDrawGizmosSelected()
        {
            float range = settings != null ? settings.range : GizmoFallbackRange;
            float cone = Mathf.Clamp(settings != null ? settings.visionConeDegrees : GizmoFallbackCone, 1f, 360f);
            Vector3 origin = transform.position + Vector3.up * 0.2f; // just above the floor mesh

            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            forward.Normalize();
            Vector3 left = Quaternion.AngleAxis(-cone * 0.5f, Vector3.up) * forward;
            Vector3 right = Quaternion.AngleAxis(cone * 0.5f, Vector3.up) * forward;

            var previous = Gizmos.color;
            Gizmos.color = Color.yellow;

            // Cone limits (doubled with a small offset so they read as thick lines).
            if (cone < 360f)
            {
                GizmoThickLine(origin, origin + left * range);
                GizmoThickLine(origin, origin + right * range);
            }

            // Arc at maximum range, from the left limit to the right limit.
            Vector3 point = origin + left * range;
            for (int i = 1; i <= GizmoArcSegments; i++)
            {
                float angle = -cone * 0.5f + cone * i / GizmoArcSegments;
                Vector3 next = origin + Quaternion.AngleAxis(angle, Vector3.up) * forward * range;
                Gizmos.DrawLine(point, next);
                point = next;
            }

            // Line to the player: green with line of sight, red when blocked.
            if (target != null)
            {
                bool clear = GizmoLineOfSight(out Vector3 eye, out Vector3 aim);
                Gizmos.color = clear ? Color.green : Color.red;
                Gizmos.DrawLine(eye, aim);
            }
            Gizmos.color = previous;
        }

        private static void GizmoThickLine(Vector3 from, Vector3 to)
        {
            Vector3 side = Vector3.Cross(Vector3.up, to - from).normalized * 0.03f;
            Gizmos.DrawLine(from, to);
            Gizmos.DrawLine(from + side, to + side);
            Gizmos.DrawLine(from - side, to - side);
        }

        private bool GizmoLineOfSight(out Vector3 eye, out Vector3 aim)
        {
            aim = TargetAim();
            if (settings != null) { eye = Eye; return HasLineOfSight(); }
            eye = transform.position + new Vector3(0, 0.6f, 0); // EnemySettings.eyeOffset default
            Vector3 delta = aim - eye;
            return CombatQueries.Raycast(new Ray(eye, delta.normalized), delta.magnitude + 0.01f, ~0, transform, out var hit) &&
                hit.collider.transform.IsChildOf(target);
        }
#endif
    }
}

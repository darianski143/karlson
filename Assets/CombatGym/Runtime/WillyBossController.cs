using System;
using System.Collections.Generic;
using Jimmy.Movement;
using UnityEngine;
using UnityEngine.AI;
namespace Jimmy.Combat
{
    public enum WillyState { Dormant, Advance, BarrageWindup, Barrage, StompWindup, Stomp, Recover, Enrage, Dying, Dead }

    // Boss FSM for "Willy", a heavy mech.
    //  Phase 1: slow rocket barrages at range, ground stomp shockwave when the player is close (jump over it).
    //  Phase 2 (<= enrageThreshold HP): tempo x enrageMultiplier, bigger volleys, red pulsing body, reinforcements.
    // Damage goes through CombatHealth like every other target (bullets, gun throws, barrels). The body is a kinematic
    // NavMeshAgent mech that is not pushed around while alive; PhysicsDeath turns it into a heavy physical corpse.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CombatHealth), typeof(PhysicsDeath))]
    public sealed class WillyBossController : MonoBehaviour
    {
        public BossSettings settings;
        public Transform target;
        [Tooltip("Arena that wakes the boss, keeps the exit locked until the death sequence ends and spawns reinforcements.")]
        public EncounterDirector encounter;
        [Tooltip("Spawned through the encounter when phase 2 starts.")]
        public List<EncounterSpawn> reinforcements = new List<EncounterSpawn>();
        [Tooltip("Head / eye: the telegraph glows here.")]
        public Renderer eye;
        [Tooltip("Rocket origins (shoulder pods). Alternated per rocket.")]
        public Transform[] launchers;
        [Tooltip("Visual parts root, squashed during the stomp windup.")]
        public Transform visualRoot;
        public Material fxMaterial;
        public Material rocketMaterial;
        public bool showHud = true;

        public WillyState State { get; private set; }
        public bool Enraged { get; private set; }
        public int Phase => Enraged ? 2 : 1;
        public float HealthFraction => health != null && health.settings != null ? health.Health / health.settings.maximumHealth : 1;
        public int RocketsFired { get; private set; }
        public int StompsReleased { get; private set; }
        public bool StompHitTarget { get; private set; }
        public int DeathExplosionsFired { get; private set; }
        public float LastHitStop { get; private set; }
        public event Action<int> PhaseChanged;
        public event Action Defeated;

        private CombatHealth health;
        private NavMeshAgent agent;
        private bool bound;
        private float lastTick = float.NaN, stateUntil, nextBarrage, nextStomp, nextRocketAt, waveStart, waveRadius, deathStart;
        private float flashUntil = float.NegativeInfinity, frameDamage, defeatedAt = float.NegativeInfinity, hudFlashUntil;
        private int volleyFired;
        private Renderer[] bodyRenderers; private Color[] bodyColors; private MaterialPropertyBlock block;
        private LineRenderer previewRing, waveRing;
        private Vector3 visualScale = Vector3.one;
        private static Material fallbackMaterial;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int Emission = Shader.PropertyToID("_EmissionColor");

        private float Tempo => Enraged ? settings.enrageMultiplier : 1;
        private float Floor => transform.position.y; // pivot at the feet
        private float Now => Application.isPlaying || float.IsNaN(lastTick) ? Time.time : lastTick;
        private int VolleySize => settings.barrageCount + (Enraged ? settings.enrageExtraRockets : 0);

        // ---------- Setup ----------
        public void Initialize()
        {
            if (bound) return;
            bound = true;
            health = GetComponent<CombatHealth>(); health.Initialize();
            health.Damaged += OnDamaged; health.Died += OnDied;
            if (TryGetComponent(out agent)) agent.updateRotation = false;
            if (TryGetComponent<Rigidbody>(out var body) && !health.IsDead) body.isKinematic = true;
            if (encounter != null) encounter.EncounterStarted += OnEncounterStarted;
            if (visualRoot != null) visualScale = visualRoot.localScale;
        }
        private void Awake() => Initialize();
        private void OnDestroy()
        {
            if (health != null) { health.Damaged -= OnDamaged; health.Died -= OnDied; }
            if (encounter != null) { encounter.EncounterStarted -= OnEncounterStarted; encounter.ReleaseClearHold(this); }
        }
        private void OnEncounterStarted() => Wake();

        public void Wake()
        {
            Initialize();
            if (State != WillyState.Dormant || health.IsDead) return;
            if (target == null) { var player = FindAnyObjectByType<PlayerCombat>(); if (player != null) target = player.transform; }
            if (encounter != null) encounter.AddClearHold(this); // exit stays locked through the death sequence
            float now = Now;
            nextBarrage = now + 0.6f; nextStomp = now;
            State = WillyState.Advance;
        }

        // ---------- Main loop ----------
        private void Update() => Tick(Time.time);
        private void LateUpdate() => FlushHitFeedback();

        public void Tick(float now)
        {
            if (settings == null) return;
            float deltaTime = float.IsNaN(lastTick) ? 0 : Mathf.Clamp(now - lastTick, 0, 0.1f);
            lastTick = now;
            Initialize();
            if (State == WillyState.Dead) return;
            if (State == WillyState.Dying) { TickDeath(now); return; }
            if (health.IsDead) { BeginDeath(now); return; }
            UpdateBodyTint(now);
            if (State == WillyState.Dormant)
            {
                if (encounter == null && target != null && Vector3.Distance(Eye, TargetAim()) <= settings.aggroRange && HasLineOfSight()) Wake();
                return;
            }
            if (target == null || (target.TryGetComponent<CombatHealth>(out var targetHealth) && targetHealth.IsDead)) { StopAgent(); return; }
            if (!Enraged && HealthFraction <= settings.enrageThreshold && (State == WillyState.Advance || State == WillyState.Recover))
            { BeginEnrage(now); return; }

            switch (State)
            {
                case WillyState.Advance: TickAdvance(now, deltaTime); break;
                case WillyState.BarrageWindup:
                    Face(target.position, deltaTime);
                    ShowEye(Mathf.Clamp01(1 - (stateUntil - now) / (settings.barrageWindup / Tempo)));
                    if (now >= stateUntil) { State = WillyState.Barrage; volleyFired = 0; nextRocketAt = now; }
                    break;
                case WillyState.Barrage:
                    Face(target.position, deltaTime);
                    while (volleyFired < VolleySize && now >= nextRocketAt) { FireRocket(now); nextRocketAt += settings.barrageInterval / Tempo; }
                    if (volleyFired >= VolleySize) { nextBarrage = now + settings.barrageCooldown / Tempo; BeginRecover(now); }
                    break;
                case WillyState.StompWindup:
                    float charge = Mathf.Clamp01(1 - (stateUntil - now) / (settings.stompWindup / Tempo));
                    ShowEye(charge);
                    if (visualRoot != null) visualRoot.localScale = Vector3.Scale(visualScale, new Vector3(1 + 0.08f * charge, 1 - 0.15f * charge, 1 + 0.08f * charge));
                    DrawRing(ref previewRing, "Stomp preview", settings.stompRadius, Color.Lerp(new Color(1, 0.8f, 0.1f, 0.6f), settings.enrageColor, charge), 0.05f + 0.1f * charge);
                    if (now >= stateUntil) ReleaseStomp(now);
                    break;
                case WillyState.Stomp: TickStomp(now); break;
                case WillyState.Recover: if (now >= stateUntil) State = WillyState.Advance; break;
                case WillyState.Enrage: if (now >= stateUntil) { State = WillyState.Advance; nextStomp = Mathf.Min(nextStomp, now); } break;
            }
        }

        private void TickAdvance(float now, float deltaTime)
        {
            Face(target.position, deltaTime);
            MoveAgent(target.position, settings.moveSpeed * Tempo, settings.preferredDistance);
            float distance = Vector3.ProjectOnPlane(target.position - transform.position, Vector3.up).magnitude;
            if (distance < settings.stompTriggerDistance && now >= nextStomp) BeginStomp(now);
            else if (now >= nextBarrage && distance <= settings.barrageRange && HasLineOfSight()) BeginBarrage(now);
        }

        // ---------- Barrage ----------
        private void BeginBarrage(float now)
        {
            StopAgent(); State = WillyState.BarrageWindup; stateUntil = now + settings.barrageWindup / Tempo;
        }

        private void FireRocket(float now)
        {
            Transform from = launchers != null && launchers.Length > 0 ? launchers[volleyFired % launchers.Length] : null;
            Vector3 origin = from != null ? from.position : Eye;
            Vector3 direction = (TargetAim() - origin).normalized;
            // Alternating, widening offsets: one sidestep does not dodge the whole volley, a slide or wallrun does.
            float side = volleyFired % 2 == 0 ? -1 : 1;
            float angle = side * settings.barrageSpreadDegrees * (0.5f + (volleyFired / 2 % 3) * 0.5f);
            direction = Quaternion.AngleAxis(angle, Vector3.up) * direction;
            EnemyProjectile.Launch(origin + direction * 0.6f, direction, settings.rocketSpeed * Mathf.Lerp(1, Tempo, 0.5f), settings.rocketRadius,
                settings.rocketLifetime, settings.rocketDamage, settings.rocketImpulse, settings.visibilityMask, gameObject,
                rocketMaterial != null ? rocketMaterial : fxMaterial, now);
            volleyFired++; RocketsFired++;
        }

        // ---------- Stomp ----------
        private void BeginStomp(float now)
        {
            StopAgent(); State = WillyState.StompWindup; stateUntil = now + settings.stompWindup / Tempo;
        }

        private void ReleaseStomp(float now)
        {
            State = WillyState.Stomp; waveStart = now; waveRadius = 0; StompHitTarget = false; StompsReleased++;
            if (visualRoot != null) visualRoot.localScale = visualScale;
            HideRing(previewRing);
            CombatEffects.Instance?.Explosion(new Vector3(transform.position.x, Floor + 0.2f, transform.position.z), 2.5f);
            if (target != null)
            {
                var feedback = target.GetComponentInParent<CombatFeedback>();
                float distance = Vector3.Distance(target.position, transform.position);
                if (feedback != null) feedback.TriggerShake(settings.stompShake * Mathf.Clamp01(1 - distance / (settings.stompRadius * 2)), 0.3f);
            }
        }

        private void TickStomp(float now)
        {
            float previous = waveRadius;
            waveRadius = Mathf.Min(settings.stompRadius, (now - waveStart) * settings.stompWaveSpeed);
            DrawRing(ref waveRing, "Stomp shockwave", waveRadius, settings.enrageColor, 0.25f);
            if (!StompHitTarget && target != null)
            {
                Vector3 flat = Vector3.ProjectOnPlane(target.position - transform.position, Vector3.up);
                float distance = flat.magnitude;
                // Hit when the ring front passes under the target this tick, and only if it is on the floor.
                if (distance >= previous - 0.5f && distance <= waveRadius + 0.5f && TargetGrounded())
                {
                    StompHitTarget = true;
                    Vector3 outward = flat.sqrMagnitude > 0.0001f ? flat.normalized : transform.forward;
                    var collider = target.GetComponentInChildren<Collider>();
                    if (collider != null)
                        CombatQueries.Deliver(collider, new DamageHit(settings.stompDamage, target.position, outward, gameObject),
                            outward * settings.stompKnockback + Vector3.up * settings.stompLift);
                }
            }
            if (waveRadius >= settings.stompRadius)
            {
                HideRing(waveRing);
                nextStomp = now + settings.stompCooldown / Tempo;
                BeginRecover(now);
            }
        }

        private bool TargetGrounded()
        {
            bool grounded = !target.TryGetComponent<RigidbodyMotor>(out var motor) || motor.IsGrounded;
            return grounded && target.position.y - Floor <= settings.stompAirborneHeight;
        }

        private void BeginRecover(float now) { State = WillyState.Recover; stateUntil = now + settings.recoverDuration / Tempo; ShowEye(0); }

        // ---------- Phase 2 ----------
        private void BeginEnrage(float now)
        {
            Enraged = true; StopAgent();
            State = WillyState.Enrage; stateUntil = now + settings.enrageDuration;
            if (agent != null) agent.speed = settings.moveSpeed * Tempo;
            hudFlashUntil = Time.unscaledTime + 0.6f;
            if (encounter != null && reinforcements.Count > 0) encounter.SpawnReinforcements(reinforcements);
            if (target != null)
            {
                var feedback = target.GetComponentInParent<CombatFeedback>();
                if (feedback != null) feedback.TriggerShake(0.8f, 0.4f);
            }
            PhaseChanged?.Invoke(2);
        }

        // ---------- Damage feel ----------
        private void OnDamaged(DamageHit hit)
        {
            if (State == WillyState.Dormant && !health.IsDead) Wake();
            flashUntil = Now + settings.hitFlash;
            // Gun throws already hit-stop in WeaponPhysics; everything else is summed per frame (shotgun pellets).
            if (hit.Cause != DamageCause.GunThrow) frameDamage += hit.Amount;
        }

        public void FlushHitFeedback()
        {
            if (settings == null) { frameDamage = 0; return; }
            if (frameDamage >= settings.heavyHitThreshold)
            {
                float k = Mathf.InverseLerp(settings.heavyHitThreshold, settings.heavyHitMaximumDamage, frameDamage);
                LastHitStop = Mathf.Lerp(settings.hitStopMinimum, settings.hitStopMaximum, k);
                TimeDirector.Instance?.TriggerHitStop(LastHitStop, settings.hitStopScale);
            }
            frameDamage = 0;
        }

        // ---------- Death ----------
        private void OnDied(DamageHit hit) => BeginDeath(Now);

        private void BeginDeath(float now)
        {
            if (State == WillyState.Dying || State == WillyState.Dead) return;
            State = WillyState.Dying; deathStart = now; DeathExplosionsFired = 0;
            HideRing(previewRing); HideRing(waveRing); ShowEye(1);
            if (visualRoot != null) visualRoot.localScale = visualScale;
            TintBody(new Color(0.1f, 0.08f, 0.07f, 1), 0.6f); // charred
        }

        private void TickDeath(float now)
        {
            float interval = settings.deathSequenceDuration / (settings.deathExplosions + 1);
            while (DeathExplosionsFired < settings.deathExplosions && now >= deathStart + interval * (DeathExplosionsFired + 1))
            {
                Blast(DeathPoint(DeathExplosionsFired), settings.deathExplosion, 2);
                DeathExplosionsFired++;
            }
            if (now < deathStart + settings.deathSequenceDuration) return;
            Blast(BodyCenter, settings.finalExplosion != null ? settings.finalExplosion : settings.deathExplosion, 4);
            ShowEye(0); if (eye != null) eye.enabled = false; // the light goes out
            // Victory: remaining reinforcements die with the boss, then the arena may clear and unlock.
            if (encounter != null)
            {
                foreach (var add in new List<CombatEnemy>(encounter.Alive))
                    if (add != null && add.TryGetComponent<CombatHealth>(out var addHealth)) addHealth.Kill(DamageCause.Explosion, gameObject);
                encounter.ReleaseClearHold(this);
            }
            State = WillyState.Dead; defeatedAt = Time.unscaledTime;
            Defeated?.Invoke();
        }

        private void Blast(Vector3 point, ExplosionSettings explosion, float fallbackRadius)
        {
            if (explosion != null) ExplosionService.Detonate(point, explosion, gameObject);
            else CombatEffects.Instance?.Explosion(point, fallbackRadius);
        }

        private Vector3 BodyCenter => TryGetComponent<Collider>(out var collider) ? collider.bounds.center : transform.position + Vector3.up * 2.5f;
        private Vector3 DeathPoint(int index)
        {
            float angle = index * 2.39996f; // golden angle: spread over the body, deterministic
            return BodyCenter + new Vector3(Mathf.Cos(angle) * 1.2f, (index % 3 - 1) * 1.1f, Mathf.Sin(angle) * 1.2f);
        }

        // ---------- Perception / movement ----------
        private Vector3 Eye => eye != null ? eye.transform.position : transform.position + Vector3.up * 4;
        private Vector3 TargetAim()
        {
            var motor = target.GetComponent<RigidbodyMotor>();
            return target.position + (motor != null ? Vector3.up * motor.Height * 0.5f : Vector3.zero);
        }
        public bool HasLineOfSight()
        {
            if (target == null || settings == null) return false;
            Vector3 delta = TargetAim() - Eye;
            return CombatQueries.Raycast(new Ray(Eye, delta.normalized), delta.magnitude + 0.01f, settings.visibilityMask, transform, out var hit) &&
                hit.collider.transform.IsChildOf(target);
        }
        private bool AgentReady => agent != null && agent.enabled && agent.isOnNavMesh;
        private void MoveAgent(Vector3 point, float speed, float stopping)
        {
            if (!AgentReady) return;
            agent.speed = speed; agent.stoppingDistance = stopping; agent.isStopped = false; agent.SetDestination(point);
        }
        private void StopAgent() { if (AgentReady) { agent.isStopped = true; agent.ResetPath(); agent.velocity = Vector3.zero; } }
        private void Face(Vector3 point, float deltaTime)
        {
            Vector3 flat = Vector3.ProjectOnPlane(point - transform.position, Vector3.up);
            if (flat.sqrMagnitude < 0.0001f || deltaTime <= 0) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(flat), settings.turnSpeed * Tempo * deltaTime);
        }

        // ---------- Visuals ----------
        private void ShowEye(float charge)
        {
            if (eye == null) return;
            var color = Color.Lerp(new Color(1, 0.75f, 0.1f, 1), settings.enrageColor, charge);
            Tint(eye, color * (1 + charge * 2));
        }

        private void UpdateBodyTint(float now)
        {
            if (now < flashUntil) { TintBody(Color.white, 0.8f); return; }
            if (State == WillyState.Enrage) { TintBody(settings.enrageColor, 0.6f + 0.4f * Mathf.Sin(now * 30)); return; }
            if (Enraged) { TintBody(settings.enrageColor, 0.3f + 0.2f * Mathf.Sin(now * 8)); return; }
            TintBody(Color.white, 0);
        }

        private void TintBody(Color color, float amount)
        {
            if (bodyRenderers == null)
            {
                var list = new List<Renderer>();
                foreach (var renderer in GetComponentsInChildren<Renderer>(true))
                    if (!(renderer is LineRenderer) && renderer != eye && renderer.sharedMaterial != null) list.Add(renderer);
                bodyRenderers = list.ToArray(); bodyColors = new Color[bodyRenderers.Length];
                for (int i = 0; i < bodyRenderers.Length; i++)
                {
                    var material = bodyRenderers[i].sharedMaterial;
                    bodyColors[i] = material.HasProperty(BaseColor) ? material.GetColor(BaseColor) : material.HasProperty(ColorId) ? material.GetColor(ColorId) : Color.white;
                }
            }
            amount = Mathf.Clamp01(amount);
            for (int i = 0; i < bodyRenderers.Length; i++)
                if (bodyRenderers[i] != null) Tint(bodyRenderers[i], Color.Lerp(bodyColors[i], color, amount));
        }

        private void Tint(Renderer renderer, Color color)
        {
            block ??= new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            block.SetColor(BaseColor, color); block.SetColor(ColorId, color); block.SetColor(Emission, color);
            renderer.SetPropertyBlock(block);
        }

        private void DrawRing(ref LineRenderer ring, string name, float radius, Color color, float width)
        {
            if (!Application.isPlaying) return;
            if (ring == null)
            {
                ring = new GameObject(name).AddComponent<LineRenderer>();
                ring.transform.SetParent(transform, false);
                ring.useWorldSpace = true; ring.loop = true; ring.positionCount = 48;
                ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (fxMaterial == null && fallbackMaterial == null) { var shader = Shader.Find("Sprites/Default"); if (shader != null) fallbackMaterial = new Material(shader); }
                ring.sharedMaterial = fxMaterial != null ? fxMaterial : fallbackMaterial;
            }
            Vector3 center = new Vector3(transform.position.x, Floor + 0.08f, transform.position.z);
            for (int i = 0; i < ring.positionCount; i++)
            {
                float a = i * Mathf.PI * 2 / ring.positionCount;
                ring.SetPosition(i, center + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * Mathf.Max(0.05f, radius));
            }
            ring.startWidth = ring.endWidth = width; ring.startColor = ring.endColor = color;
            Tint(ring, color);
            ring.enabled = true;
        }
        private static void HideRing(LineRenderer ring) { if (ring != null) ring.enabled = false; }

        // ---------- Boss HUD ----------
        private void OnGUI()
        {
            if (!showHud || settings == null || health == null || State == WillyState.Dormant) return;
            bool defeated = State == WillyState.Dead || State == WillyState.Dying;
            if (State == WillyState.Dead && Time.unscaledTime - defeatedAt > 4) return;
            const int segments = 10; const float gap = 4, barHeight = 14, top = 146;
            float width = Mathf.Min(560, Screen.width - 40), x = (Screen.width - width) / 2;
            var original = GUI.color;
            GUI.color = new Color(0, 0, 0, 0.55f);
            GUI.DrawTexture(new Rect(x - 10, top - 8, width + 20, barHeight + 40), Texture2D.whiteTexture);
            GUI.color = Color.white;
            string title = defeated ? $"{settings.displayName} DEFEATED" : settings.displayName + (Enraged ? "   —   ENRAGED" : "");
            GUI.Label(new Rect(x, top - 4, width - 60, 22), title);
            GUI.Label(new Rect(x + width - 56, top - 4, 56, 22), $"{Mathf.CeilToInt(HealthFraction * 100)}%");
            float fraction = Mathf.Clamp01(HealthFraction), segmentWidth = (width - gap * (segments - 1)) / segments;
            bool flash = Time.unscaledTime < hudFlashUntil || (Application.isPlaying && Time.time < flashUntil);
            Color fill = flash ? Color.white : Enraged ? settings.enrageColor : new Color(1, 0.55f, 0.1f, 1);
            for (int i = 0; i < segments; i++)
            {
                var rect = new Rect(x + i * (segmentWidth + gap), top + 20, segmentWidth, barHeight);
                GUI.color = new Color(0.15f, 0.15f, 0.15f, 0.9f); GUI.DrawTexture(rect, Texture2D.whiteTexture);
                float part = Mathf.Clamp01(fraction * segments - i);
                if (part <= 0) continue;
                GUI.color = fill; GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width * part, rect.height), Texture2D.whiteTexture);
            }
            // Phase line at the enrage threshold.
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(x + width * settings.enrageThreshold - 1, top + 17, 2, barHeight + 6), Texture2D.whiteTexture);
            GUI.color = original;
        }
    }
}

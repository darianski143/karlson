using System;
using Jimmy.Combat;
using Jimmy.Movement;
using UnityEngine;
using UnityEngine.AI;

namespace Jimmy.Facility
{
    public enum FacilityDoorMode
    {
        Proximity = 0,   // opens while the player (optionally enemies) is near, closes behind them
        Lockdown = 1,    // locked (red) until unlocked by code or by its EncounterDirector
    }

    [Serializable]
    public struct FacilityIndicator
    {
        public Renderer renderer;
        public int materialIndex;
    }

    // Procedural shutter: N slats telescope upward into the header (SmoothStep easing).
    // Lives on the "Door" child of Doorframe_Modular; local space = module space.
    [DisallowMultipleComponent]
    public sealed class FacilityDoor : MonoBehaviour
    {
        public FacilityDoorMode mode = FacilityDoorMode.Proximity;

        [Header("Motion")]
        public Transform[] slats = new Transform[0];
        [Tooltip("Upward travel of each slat when fully open (m).")]
        public float[] slatTravel = new float[0];
        [Min(0.05f)] public float openDuration = 0.5f;
        [Tooltip("Proximity: seconds the door stays open after the last presence.")]
        [Min(0)] public float closeDelay = 0.75f;

        [Header("Sensing (local space)")]
        public Bounds zone = new Bounds(new Vector3(2f, 1.5f, 0f), new Vector3(3.2f, 3f, 6f));
        [Tooltip("The door never closes while a player or living enemy stands in this volume.")]
        public Bounds doorway = new Bounds(new Vector3(2f, 1.5f, 0f), new Vector3(2.4f, 3f, 0.8f));
        [Tooltip("Proximity also opens for living enemies; the NavMeshObstacle then only carves while locked.")]
        public bool openForEnemies;

        [Header("Lockdown")]
        [Tooltip("Optional. Without it the door uses lockedAtStart + Lock()/Unlock() (e.g. from a UnityEvent).")]
        public EncounterDirector encounter;
        public bool lockedAtStart = true;
        [Tooltip("Arena exit: locked until the encounter is Cleared.")]
        public bool lockUntilEncounterCleared = true;
        [Tooltip("Arena entry: locked while the encounter is Running.")]
        public bool lockWhileEncounterRuns = true;
        [Tooltip("After unlocking behave as a proximity door instead of staying open.")]
        public bool proximityWhenUnlocked;

        [Header("Feedback")]
        public NavMeshObstacle obstacle;
        public FacilityIndicator[] indicators = new FacilityIndicator[0];
        public Material lockedMaterial, closedMaterial, openMaterial;

        public float Openness { get; private set; }
        public bool IsLocked { get; private set; }
        public bool IsFullyOpen => Openness >= 1f;
        public bool IsFullyClosed => Openness <= 0f;
        public event Action Opened, Closed;

        private Vector3[] closedPositions;
        private readonly Collider[] overlap = new Collider[64];
        private bool initialized, manualLock, doorwayOccupied;
        private float presenceUntil = float.NegativeInfinity;
        private Material applied;

        private void Awake() => Initialize();

        public void Initialize()
        {
            if (initialized) return;
            initialized = true;
            closedPositions = new Vector3[slats.Length];
            for (int i = 0; i < slats.Length; i++)
                closedPositions[i] = slats[i] != null ? slats[i].localPosition : Vector3.zero;
            manualLock = mode == FacilityDoorMode.Lockdown && encounter == null && lockedAtStart;
            IsLocked = ComputeLocked();
            Apply();
        }

        public void Lock() { Initialize(); manualLock = true; }
        public void Unlock() { Initialize(); manualLock = false; }
        public void SetLocked(bool locked) { if (locked) Lock(); else Unlock(); }

        public static bool EncounterLocks(EncounterState state, bool untilCleared, bool whileRunning) =>
            (untilCleared && state != EncounterState.Cleared) || (whileRunning && state == EncounterState.Running);

        public static float Step(float openness, float target, float dt, float duration) =>
            Mathf.MoveTowards(openness, target, dt / Mathf.Max(0.05f, duration));

        public static float Ease(float openness) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(openness));

        private bool ComputeLocked() =>
            mode == FacilityDoorMode.Lockdown && (manualLock ||
            (encounter != null && EncounterLocks(encounter.State, lockUntilEncounterCleared, lockWhileEncounterRuns)));

        private void FixedUpdate()
        {
            if (Overlaps(zone, openForEnemies)) presenceUntil = Time.time + closeDelay;
            doorwayOccupied = Overlaps(doorway, true);
        }

        private void Update() => Tick(Time.deltaTime, Time.time < presenceUntil, doorwayOccupied);

        // presence: an allowed body is near (proximity); occupied: someone stands in the doorway.
        public void Tick(float dt, bool presence, bool occupied)
        {
            Initialize();
            IsLocked = ComputeLocked();
            bool open = !IsLocked && ((mode == FacilityDoorMode.Lockdown && !proximityWhenUnlocked) || presence);
            if (!open && occupied && Openness > 0f) open = true;   // never close on someone
            float before = Openness;
            Openness = Step(Openness, open ? 1f : 0f, dt, openDuration);
            Apply();
            if (before < 1f && Openness >= 1f) Opened?.Invoke();
            if (before > 0f && Openness <= 0f) Closed?.Invoke();
        }

        private void Apply()
        {
            float eased = Ease(Openness);
            for (int i = 0; i < slats.Length; i++)
            {
                if (slats[i] == null) continue;
                float travel = i < slatTravel.Length ? slatTravel[i] : 0f;
                slats[i].localPosition = closedPositions[i] + Vector3.up * (travel * eased);
            }
            if (obstacle != null) obstacle.enabled = !IsFullyOpen && (IsLocked || !openForEnemies);
            var material = IsLocked ? lockedMaterial : Openness > 0f ? openMaterial : closedMaterial;
            if (material == null || material == applied) return;
            applied = material;
            foreach (var indicator in indicators)
            {
                if (indicator.renderer == null) continue;
                var materials = indicator.renderer.sharedMaterials;
                if (indicator.materialIndex < 0 || indicator.materialIndex >= materials.Length) continue;
                materials[indicator.materialIndex] = material;
                indicator.renderer.sharedMaterials = materials;
            }
        }

        private bool Overlaps(Bounds local, bool includeEnemies)
        {
            Vector3 center = transform.TransformPoint(local.center);
            Vector3 half = Vector3.Scale(local.extents, transform.lossyScale);
            int count = Physics.OverlapBoxNonAlloc(center, half, overlap, transform.rotation, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (Qualifies(overlap[i], includeEnemies)) return true;
            return false;
        }

        private bool Qualifies(Collider collider, bool includeEnemies)
        {
            if (collider == null || collider.transform.IsChildOf(transform)) return false;
            var body = collider.attachedRigidbody;
            if (body != null && body.GetComponent<RigidbodyMotor>() != null) return true;
            if (!includeEnemies) return false;
            var enemy = collider.GetComponentInParent<CombatEnemy>();
            return enemy != null && enemy.isActiveAndEnabled;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(0.1f, 0.9f, 1f, 0.5f);
            Gizmos.DrawWireCube(zone.center, zone.size);
            Gizmos.color = new Color(1f, 0.45f, 0.05f, 0.7f);
            Gizmos.DrawWireCube(doorway.center, doorway.size);
        }
    }
}

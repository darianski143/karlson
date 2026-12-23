using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;
namespace Jimmy.Combat
{
    public enum EncounterState { Idle, Running, Cleared }

    [Serializable]
    public sealed class EncounterSpawn
    {
        public EnemyType type;
        [Tooltip("Optional: spawn this prefab instead of the roster entry for 'type'.")]
        public GameObject prefabOverride;
        public EncounterSpawnPoint point;
        [Tooltip("Seconds after the wave starts before this spawn's telegraph begins.")]
        [Min(0)] public float delay;
    }

    [Serializable]
    public sealed class EncounterWave
    {
        public string name = "Wave";
        public List<EncounterSpawn> spawns = new List<EncounterSpawn>();
        [Tooltip("The next wave starts once every spawn of this wave has appeared and at most this many enemies are still alive.")]
        [Min(0)] public int advanceWhenRemaining;
        [Tooltip("Pause before this wave starts (after the previous wave's advance condition is met).")]
        [Min(0)] public float delayBeforeWave = 0.75f;
    }

    // Reusable arena: player enters the trigger -> optional lockdown -> waves of telegraphed spawns ->
    // cleared when the last wave is spawned and every encounter enemy is dead -> lockdown released.
    // Scoring is untouched: kills are awarded by CombatScoreDirector through CombatHealth as for any CombatEnemy;
    // the director only listens to CombatHealth.Died to count enemies.
    [DisallowMultipleComponent]
    public sealed class EncounterDirector : MonoBehaviour
    {
        public EnemyRoster roster;
        public List<EncounterWave> waves = new List<EncounterWave>();
        [Tooltip("Start when a PlayerCombat enters any trigger collider on this GameObject.")]
        public bool startOnTrigger = true;
        [Tooltip("Activated when the encounter starts and deactivated when it is cleared (doors, barriers, NavMeshObstacles).")]
        public List<GameObject> lockdown = new List<GameObject>();
        [Min(0.05f)] public float spawnTelegraphDuration = 0.5f;
        [Tooltip("Spawned enemies know where the player is immediately (arena enemies do not patrol).")]
        public bool alertOnSpawn = true;
        public bool showHud = true;

        public UnityEvent onEncounterStarted = new UnityEvent();
        public UnityEvent<int> onWaveStarted = new UnityEvent<int>();
        public UnityEvent onEncounterCleared = new UnityEvent();
        public event Action EncounterStarted, EncounterCleared;
        public event Action<int> WaveStarted;
        public event Action<CombatEnemy> EnemySpawned;

        public EncounterState State { get; private set; }
        public int WaveIndex { get; private set; } = -1;
        public int AliveCount => alive.Count;
        public int PendingCount => pending.Count;
        public int SpawnedCount { get; private set; }
        public int KilledCount { get; private set; }
        public Transform Player { get; private set; }
        public IReadOnlyList<CombatEnemy> Alive => aliveEnemies;

        private sealed class Pending { public EncounterSpawn spawn; public float telegraphAt; public bool telegraphing; }
        private readonly List<Pending> pending = new List<Pending>();
        private readonly Dictionary<CombatHealth, Action<DamageHit>> alive = new Dictionary<CombatHealth, Action<DamageHit>>();
        private readonly List<CombatEnemy> aliveEnemies = new List<CombatEnemy>();
        private float nextWaveAt = float.NaN, clearedAt = float.NegativeInfinity, lastTick;
        private readonly HashSet<UnityEngine.Object> clearHolds = new HashSet<UnityEngine.Object>();

        // A boss (or any script) can keep the arena locked past the last kill, e.g. during a death sequence.
        public void AddClearHold(UnityEngine.Object key) { if (key != null) clearHolds.Add(key); }
        public void ReleaseClearHold(UnityEngine.Object key) { clearHolds.Remove(key); }
        public bool IsHeld { get { clearHolds.RemoveWhere(k => k == null); return clearHolds.Count > 0; } }

        // Extra telegraphed spawns inside the running encounter (boss reinforcements). They count towards clearing.
        public void SpawnReinforcements(IEnumerable<EncounterSpawn> spawns)
        {
            if (State != EncounterState.Running || spawns == null) return;
            float now = Now;
            foreach (var spawn in spawns) if (spawn != null) pending.Add(new Pending { spawn = spawn, telegraphAt = now + spawn.delay });
        }

        private void Awake() { SetLockdown(false); }

        private void OnTriggerEnter(Collider other)
        {
            if (!startOnTrigger || State != EncounterState.Idle) return;
            var player = other.GetComponentInParent<PlayerCombat>();
            if (player != null) Begin(player.transform);
        }

        public bool Begin(Transform player = null)
        {
            if (State != EncounterState.Idle) return false;
            if (player == null) { var found = FindAnyObjectByType<PlayerCombat>(); player = found != null ? found.transform : null; }
            Player = player;
            State = EncounterState.Running;
            SetLockdown(true);
            onEncounterStarted.Invoke(); EncounterStarted?.Invoke();
            // An empty encounter still runs one (empty) wave, so clear holds and reinforcements work; it clears on the next tick.
            if (waves.Count == 0) waves.Add(new EncounterWave { name = "Encounter" });
            StartWave(0, Now);
            return true;
        }

        private float Now => Application.isPlaying ? Time.time : lastTick;
        private void Update() => Tick(Time.time);

        public void Tick(float now)
        {
            lastTick = now;
            if (State != EncounterState.Running) return;
            PruneAlive();
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                var p = pending[i];
                if (now < p.telegraphAt) continue;
                if (!p.telegraphing)
                {
                    p.telegraphing = true;
                    if (p.spawn.point != null) p.spawn.point.BeginTelegraph(spawnTelegraphDuration);
                }
                if (now < p.telegraphAt + spawnTelegraphDuration) continue;
                pending.RemoveAt(i);
                Spawn(p.spawn);
            }
            var wave = waves[WaveIndex];
            if (pending.Count > 0) return;
            bool last = WaveIndex >= waves.Count - 1;
            if (last) { if (alive.Count == 0 && !IsHeld) Clear(); return; }
            if (alive.Count > wave.advanceWhenRemaining) return;
            if (float.IsNaN(nextWaveAt)) nextWaveAt = now + waves[WaveIndex + 1].delayBeforeWave;
            if (now >= nextWaveAt) StartWave(WaveIndex + 1, now);
        }

        private void StartWave(int index, float now)
        {
            WaveIndex = index; nextWaveAt = float.NaN;
            foreach (var spawn in waves[index].spawns)
                if (spawn != null) pending.Add(new Pending { spawn = spawn, telegraphAt = now + spawn.delay });
            onWaveStarted.Invoke(index); WaveStarted?.Invoke(index);
        }

        private void Spawn(EncounterSpawn spawn)
        {
            var prefab = spawn.prefabOverride != null ? spawn.prefabOverride : roster != null ? roster.Get(spawn.type) : null;
            if (spawn.point != null) spawn.point.Burst();
            if (prefab == null)
            {
                Debug.LogError($"{name}: no prefab for {spawn.type} (assign the EnemyRoster or a prefab override).", this);
                return;
            }
            Transform at = spawn.point != null ? spawn.point.transform : transform;
            Vector3 ground = at.position;
            if (NavMesh.SamplePosition(ground, out var hit, 2, NavMesh.AllAreas)) ground = hit.position;
            float lift = prefab.TryGetComponent<NavMeshAgent>(out var agent) ? agent.baseOffset : 0;
            Vector3 facing = Player != null ? Vector3.ProjectOnPlane(Player.position - ground, Vector3.up) : at.forward;
            var rotation = facing.sqrMagnitude > 0.001f ? Quaternion.LookRotation(facing) : at.rotation;
            var instance = Instantiate(prefab, ground + Vector3.up * lift, rotation);
            instance.name = $"{prefab.name} [{waves[WaveIndex].name}]";
            Register(instance);
        }

        // Also usable for enemies placed by hand that should count towards this encounter.
        public void Register(GameObject instance)
        {
            var health = instance.GetComponent<CombatHealth>();
            var enemy = instance.GetComponent<CombatEnemy>();
            SpawnedCount++;
            if (health == null) { Debug.LogWarning($"{instance.name} has no CombatHealth; it cannot be counted.", instance); return; }
            health.Initialize();
            if (enemy != null)
            {
                if (Player != null) enemy.target = Player;
                if (alertOnSpawn && Player != null) enemy.Alert(Player.position);
                aliveEnemies.Add(enemy);
                EnemySpawned?.Invoke(enemy);
            }
            if (health.IsDead || alive.ContainsKey(health)) return;
            Action<DamageHit> onDied = null;
            onDied = _ => OnEnemyDied(health);
            alive.Add(health, onDied);
            health.Died += onDied;
        }

        private void OnEnemyDied(CombatHealth health)
        {
            if (!alive.TryGetValue(health, out var handler)) return;
            health.Died -= handler; alive.Remove(health);
            aliveEnemies.RemoveAll(e => e == null || e.gameObject == health.gameObject);
            KilledCount++;
        }

        // Enemies destroyed without dying (kill volumes, scene clean-up) must not block the encounter.
        private void PruneAlive()
        {
            List<CombatHealth> gone = null;
            foreach (var pair in alive) if (pair.Key == null) (gone ??= new List<CombatHealth>()).Add(pair.Key);
            if (gone == null) return;
            foreach (var key in gone) alive.Remove(key);
            aliveEnemies.RemoveAll(e => e == null);
        }

        private void Clear()
        {
            State = EncounterState.Cleared; clearedAt = Time.unscaledTime;
            SetLockdown(false);
            onEncounterCleared.Invoke(); EncounterCleared?.Invoke();
        }

        // Back to Idle: removes encounter enemies and pending spawns (Gym reset / designer iteration).
        public void ResetEncounter()
        {
            foreach (var pair in alive)
            {
                if (pair.Key == null) continue;
                pair.Key.Died -= pair.Value;
                if (Application.isPlaying) Destroy(pair.Key.gameObject); else DestroyImmediate(pair.Key.gameObject);
            }
            alive.Clear(); aliveEnemies.Clear(); pending.Clear(); clearHolds.Clear();
            State = EncounterState.Idle; WaveIndex = -1; nextWaveAt = float.NaN; SpawnedCount = KilledCount = 0;
            SetLockdown(false);
        }

        private void SetLockdown(bool locked)
        {
            foreach (var obj in lockdown) if (obj != null) obj.SetActive(locked);
        }

        private void OnDestroy()
        {
            foreach (var pair in alive) if (pair.Key != null) pair.Key.Died -= pair.Value;
        }

        private string hudText;
        private int hudWave = -1, hudHostiles = -1, hudWaveCount = -1;
        private void OnGUI()
        {
            if (!showHud || State == EncounterState.Idle) return;
            string text;
            if (State == EncounterState.Running)
            {
                int hostiles = alive.Count + pending.Count;
                // Only rebuild the label when it changes (OnGUI runs several times per frame).
                if (hudText == null || hudWave != WaveIndex || hudHostiles != hostiles || hudWaveCount != waves.Count)
                {
                    hudWave = WaveIndex; hudHostiles = hostiles; hudWaveCount = waves.Count;
                    hudText = $"WAVE {WaveIndex + 1}/{waves.Count}   •   HOSTILES {hostiles}";
                }
                text = hudText;
            }
            else if (Time.unscaledTime - clearedAt < 2.5f) text = "ARENA CLEARED";
            else return;
            float width = 320, x = (Screen.width - width) / 2;
            GUI.Box(new Rect(x, 112, width, 26), text);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1, 0.4f, 0.1f, 0.8f);
            foreach (var wave in waves)
                if (wave != null)
                    foreach (var spawn in wave.spawns)
                        if (spawn != null && spawn.point != null) Gizmos.DrawLine(transform.position, spawn.point.transform.position);
            foreach (var obj in lockdown)
                if (obj != null && obj.TryGetComponent<Collider>(out var collider)) Gizmos.DrawWireCube(collider.bounds.center, collider.bounds.size);
        }
    }
}

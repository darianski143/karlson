using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Jimmy.Combat.Tests
{
    public sealed class EncounterTests
    {
        private readonly List<Object> assets = new List<Object>();
        [SetUp] public void Setup() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        [TearDown] public void Cleanup()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            foreach (var asset in assets) Object.DestroyImmediate(asset);
            assets.Clear();
        }

        // Scene object used as "prefab": Instantiate works the same in edit mode.
        private GameObject Template(string name)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Capsule); obj.name = name;
            obj.transform.position = new Vector3(0, -100, 0);
            var health = obj.AddComponent<CombatHealth>();
            health.settings = ScriptableObject.CreateInstance<HealthSettings>(); health.settings.maximumHealth = 10; assets.Add(health.settings);
            obj.AddComponent<CombatEnemy>(); // no settings: the brain stays inert, only lifecycle is under test
            return obj;
        }

        private EncounterDirector Director(out GameObject barrier, out EncounterSpawnPoint point, int advanceWhenRemaining = 0)
        {
            var roster = ScriptableObject.CreateInstance<EnemyRoster>(); assets.Add(roster);
            roster.melee = Template("Melee template"); roster.pistol = Template("Pistol template"); roster.shotgun = Template("Shotgun template");
            var obj = new GameObject("Encounter");
            var director = obj.AddComponent<EncounterDirector>();
            director.roster = roster; director.spawnTelegraphDuration = 0.5f; director.showHud = false;
            barrier = new GameObject("Barrier"); barrier.SetActive(false); director.lockdown.Add(barrier);
            point = new GameObject("Spawn").AddComponent<EncounterSpawnPoint>(); point.transform.position = new Vector3(3, 0, 0);
            var first = new EncounterWave { name = "W1", advanceWhenRemaining = advanceWhenRemaining, delayBeforeWave = 0 };
            first.spawns.Add(new EncounterSpawn { type = EnemyType.Pistol, point = point });
            first.spawns.Add(new EncounterSpawn { type = EnemyType.Melee, point = point, delay = 0.2f });
            var second = new EncounterWave { name = "W2", delayBeforeWave = 1 };
            second.spawns.Add(new EncounterSpawn { type = EnemyType.Shotgun, point = point });
            director.waves.Add(first); director.waves.Add(second);
            return director;
        }

        private static void KillAll(EncounterDirector director)
        {
            foreach (var enemy in new List<CombatEnemy>(director.Alive))
                enemy.GetComponent<CombatHealth>().ReceiveDamage(new DamageHit(1000, enemy.transform.position, Vector3.forward));
        }

        [Test] public void TwoWavesRunWithTelegraphLockdownAndEvents()
        {
            var director = Director(out var barrier, out var point);
            int started = 0, cleared = 0; var waves = new List<int>();
            director.onEncounterStarted.AddListener(() => started++);
            director.onEncounterCleared.AddListener(() => cleared++);
            director.WaveStarted += waves.Add;
            director.Tick(0);
            Assert.That(director.Begin(), Is.True); Assert.That(director.Begin(), Is.False, "starts once");
            Assert.That(barrier.activeSelf, Is.True); Assert.That(started, Is.EqualTo(1));

            director.Tick(0.1f);
            Assert.That(point.TelegraphCount, Is.EqualTo(1)); Assert.That(director.SpawnedCount, Is.EqualTo(0), "telegraph before the body exists");
            director.Tick(0.51f); Assert.That(director.SpawnedCount, Is.EqualTo(1));
            director.Tick(0.71f); Assert.That(director.SpawnedCount, Is.EqualTo(2)); Assert.That(director.AliveCount, Is.EqualTo(2));
            Assert.That(director.Alive[0].transform.position.y, Is.GreaterThan(-1), "spawned at the point, not at the template");

            KillAll(director); Assert.That(director.AliveCount, Is.EqualTo(0)); Assert.That(director.KilledCount, Is.EqualTo(2));
            director.Tick(1); Assert.That(director.WaveIndex, Is.EqualTo(0), "waits delayBeforeWave");
            director.Tick(2.01f); Assert.That(director.WaveIndex, Is.EqualTo(1));
            director.Tick(2.6f); Assert.That(director.AliveCount, Is.EqualTo(1));
            Assert.That(director.State, Is.EqualTo(EncounterState.Running));

            KillAll(director); director.Tick(2.7f);
            Assert.That(director.State, Is.EqualTo(EncounterState.Cleared)); Assert.That(cleared, Is.EqualTo(1));
            Assert.That(barrier.activeSelf, Is.False); Assert.That(waves, Is.EqualTo(new[] { 0, 1 }));
            director.Tick(5); Assert.That(cleared, Is.EqualTo(1), "cleared once");
        }

        [Test] public void NextWaveStartsBelowRemainingThreshold()
        {
            var director = Director(out _, out _, advanceWhenRemaining: 1);
            director.Tick(0); director.Begin();
            director.Tick(0.51f); director.Tick(0.71f);
            Assert.That(director.AliveCount, Is.EqualTo(2));
            director.Tick(3); Assert.That(director.WaveIndex, Is.EqualTo(0), "two alive > threshold");
            var first = director.Alive[0]; first.GetComponent<CombatHealth>().ReceiveDamage(new DamageHit(1000, Vector3.zero, Vector3.forward));
            director.Tick(3.1f); director.Tick(4.2f);
            Assert.That(director.WaveIndex, Is.EqualTo(1));
            director.Tick(4.8f); Assert.That(director.AliveCount, Is.EqualTo(2), "leftover + new wave");
            KillAll(director); director.Tick(5);
            Assert.That(director.State, Is.EqualTo(EncounterState.Cleared), "last wave clears only when everyone is dead");
        }

        [Test] public void DestroyedEnemyDoesNotBlockAndDeathCountsOnce()
        {
            var director = Director(out _, out _);
            director.waves.RemoveAt(1);
            director.Tick(0); director.Begin(); director.Tick(0.51f); director.Tick(0.71f);
            var a = director.Alive[0]; var b = director.Alive[1];
            var health = a.GetComponent<CombatHealth>();
            health.ReceiveDamage(new DamageHit(1000, Vector3.zero, Vector3.forward));
            health.ReceiveDamage(new DamageHit(1000, Vector3.zero, Vector3.forward));
            Assert.That(director.KilledCount, Is.EqualTo(1));
            Object.DestroyImmediate(b.gameObject);
            director.Tick(1);
            Assert.That(director.State, Is.EqualTo(EncounterState.Cleared));
        }
    }
}

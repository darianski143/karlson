using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Jimmy.Combat.Tests
{
    public sealed class EnemyVoidTests
    {
        private readonly List<Object> assets = new List<Object>();
        [SetUp] public void Setup() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        [TearDown] public void Cleanup()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            foreach (var asset in assets) Object.DestroyImmediate(asset);
            assets.Clear();
        }

        private CombatEnemy Enemy(Vector3 position, out CombatHealth health, out EnemyVoidGuard guard)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Capsule); obj.transform.position = position;
            health = obj.AddComponent<CombatHealth>();
            health.settings = ScriptableObject.CreateInstance<HealthSettings>(); health.settings.maximumHealth = 100; assets.Add(health.settings);
            health.Initialize();
            var enemy = obj.AddComponent<CombatEnemy>();
            enemy.settings = ScriptableObject.CreateInstance<EnemySettings>(); assets.Add(enemy.settings);
            guard = obj.AddComponent<EnemyVoidGuard>(); // added by CombatEnemy.Awake at runtime
            return enemy;
        }

        [Test] public void FallingBelowThresholdKillsOnceThenDespawns()
        {
            var enemy = Enemy(Vector3.zero, out var health, out var guard);
            int died = 0; DamageCause cause = DamageCause.Bullet;
            health.Died += hit => { died++; cause = hit.Cause; };
            guard.Tick(0); Assert.That(health.IsDead, Is.False);

            enemy.transform.position = new Vector3(0, guard.voidKillY - 1, 0);
            guard.Tick(1);
            Assert.That(health.IsDead, Is.True); Assert.That(died, Is.EqualTo(1)); Assert.That(cause, Is.EqualTo(DamageCause.Void));
            Assert.That(enemy.State, Is.EqualTo(EnemyState.Dead)); Assert.That(guard.DiedInVoid, Is.True);
            Assert.That(health.GetComponent<PhysicsDeath>().Activated, Is.True);

            guard.Tick(1.1f); Assert.That(guard != null, Is.True, "despawn waits for despawnDelay");
            Assert.That(died, Is.EqualTo(1));
            guard.Tick(1 + guard.despawnDelay + 0.01f);
            Assert.That(guard == null, Is.True, "destroyed after the death was processed");
            Assert.That(died, Is.EqualTo(1));
        }

        [Test] public void CorpseFallingFarBelowThresholdIsRemoved()
        {
            var enemy = Enemy(Vector3.zero, out var health, out var guard);
            health.ReceiveDamage(new DamageHit(1000, Vector3.zero, Vector3.forward));
            guard.Tick(0); Assert.That(guard != null, Is.True, "normal corpses stay");
            enemy.transform.position = new Vector3(0, guard.voidKillY - 1, 0);
            guard.Tick(1); Assert.That(guard.DespawnScheduled, Is.False, "inside the margin");
            enemy.transform.position = new Vector3(0, guard.voidKillY - guard.despawnMargin - 1, 0);
            guard.Tick(2); guard.Tick(2.01f);
            Assert.That(guard == null, Is.True);
        }

        [Test] public void KillVolumeKillsEnemyButIgnoresNonEnemies()
        {
            Enemy(Vector3.zero, out var health, out var guard);
            Assert.That(EnemyVoidGuard.EnterVoid(health.GetComponent<Collider>()), Is.True);
            Assert.That(health.IsDead, Is.True); Assert.That(guard.DespawnScheduled, Is.True);

            var player = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            var playerHealth = player.AddComponent<CombatHealth>();
            playerHealth.settings = ScriptableObject.CreateInstance<HealthSettings>(); assets.Add(playerHealth.settings); playerHealth.Initialize();
            Assert.That(EnemyVoidGuard.EnterVoid(player.GetComponent<Collider>()), Is.False);
            Assert.That(playerHealth.IsDead, Is.False, "player death stays with GameFlow / FpsInputView");
        }

        [Test] public void VoidDeathReleasesEncounter()
        {
            var director = new GameObject("Encounter").AddComponent<EncounterDirector>(); director.showHud = false;
            var wave = new EncounterWave { name = "W1" }; director.waves.Add(wave);
            var enemy = Enemy(Vector3.zero, out var health, out var guard);
            director.Tick(0); director.Begin();
            director.Register(enemy.gameObject);
            director.Tick(0.1f); Assert.That(director.State, Is.EqualTo(EncounterState.Running));
            enemy.transform.position = new Vector3(0, -100, 0);
            guard.Tick(1);
            Assert.That(director.AliveCount, Is.EqualTo(0)); Assert.That(director.KilledCount, Is.EqualTo(1));
            guard.Tick(2); // despawned
            director.Tick(2);
            Assert.That(director.State, Is.EqualTo(EncounterState.Cleared));
        }

        [Test] public void KillWithoutSettingsReturnsFalse()
        {
            var health = new GameObject("No settings").AddComponent<CombatHealth>();
            Assert.That(health.Kill(), Is.False); Assert.That(health.IsDead, Is.False);
        }
    }
}

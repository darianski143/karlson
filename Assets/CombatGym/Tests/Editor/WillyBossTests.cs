using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Jimmy.Combat.Tests
{
    public sealed class WillyBossTests
    {
        private readonly List<Object> assets = new List<Object>();
        private SimulationMode oldMode;
        [SetUp] public void Setup()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            oldMode = Physics.simulationMode; Physics.simulationMode = SimulationMode.Script;
        }
        [TearDown] public void Cleanup()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            foreach (var asset in assets) Object.DestroyImmediate(asset);
            assets.Clear(); Physics.simulationMode = oldMode;
        }
        private T Config<T>() where T : ScriptableObject { var asset = ScriptableObject.CreateInstance<T>(); assets.Add(asset); return asset; }

        private CombatHealth Target(Vector3 position)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Cube); obj.transform.position = position;
            var health = obj.AddComponent<CombatHealth>(); health.settings = Config<HealthSettings>(); health.Initialize();
            return health;
        }

        private WillyBossController Boss(CombatHealth target, out CombatHealth health)
        {
            var obj = new GameObject("Willy");
            var capsule = obj.AddComponent<CapsuleCollider>(); capsule.center = new Vector3(0, 2.5f, 0); capsule.height = 5; capsule.radius = 1.4f;
            health = obj.AddComponent<CombatHealth>(); health.settings = Config<HealthSettings>(); health.settings.maximumHealth = 600; health.Initialize();
            var boss = obj.AddComponent<WillyBossController>(); boss.settings = Config<BossSettings>();
            boss.target = target != null ? target.transform : null; boss.showHud = false;
            obj.GetComponent<Rigidbody>().isKinematic = true;
            Physics.SyncTransforms();
            return boss;
        }

        private GameObject AddTemplate()
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Capsule); obj.transform.position = new Vector3(50, 0, 50);
            var health = obj.AddComponent<CombatHealth>(); health.settings = Config<HealthSettings>(); health.settings.maximumHealth = 10;
            obj.AddComponent<CombatEnemy>();
            return obj;
        }

        [Test] public void EnragesBelowHalfAndCallsReinforcements()
        {
            var target = Target(new Vector3(0, 0.5f, 10));
            var boss = Boss(target, out var health);
            var director = new GameObject("Arena").AddComponent<EncounterDirector>(); director.showHud = false;
            director.waves.Add(new EncounterWave { name = "Boss" });
            boss.encounter = director;
            var template = AddTemplate();
            boss.reinforcements.Add(new EncounterSpawn { type = EnemyType.Melee, prefabOverride = template });
            boss.reinforcements.Add(new EncounterSpawn { type = EnemyType.Melee, prefabOverride = template, delay = 0.35f });
            int phase = 1; boss.PhaseChanged += p => phase = p;

            boss.Initialize(); director.Tick(0); director.Begin();
            Assert.That(boss.State, Is.EqualTo(WillyState.Advance), "the arena wakes the boss");
            director.Tick(0.1f); Assert.That(director.State, Is.EqualTo(EncounterState.Running), "boss holds the arena open");

            boss.Tick(0);
            health.ReceiveDamage(new DamageHit(310, Vector3.zero, Vector3.forward));
            boss.Tick(0.1f);
            Assert.That(boss.Enraged, Is.True); Assert.That(phase, Is.EqualTo(2)); Assert.That(boss.State, Is.EqualTo(WillyState.Enrage));
            Assert.That(director.PendingCount, Is.EqualTo(2), "two rushers telegraphed through the encounter");
        }

        [Test] public void BarrageFiresSlowRocketsAfterWindup()
        {
            var target = Target(new Vector3(0, 0.5f, 10));
            var boss = Boss(target, out _);
            boss.Tick(0); // dormant -> sees the player in aggro range -> wakes
            boss.Tick(0); boss.Tick(0.61f);
            Assert.That(boss.State, Is.EqualTo(WillyState.BarrageWindup)); Assert.That(boss.RocketsFired, Is.EqualTo(0), "telegraph first");
            boss.Tick(0.61f + boss.settings.barrageWindup + 0.01f);
            boss.Tick(4);
            Assert.That(boss.RocketsFired, Is.EqualTo(boss.settings.barrageCount));
            Assert.That(Object.FindObjectsByType<EnemyProjectile>(FindObjectsSortMode.None).Length, Is.EqualTo(boss.settings.barrageCount));
            Assert.That(boss.State, Is.EqualTo(WillyState.Recover));
        }

        [TestCase(0.5f, true), TestCase(3f, false)]
        public void StompShockwaveHitsOnlyGroundedTargets(float height, bool expectHit)
        {
            var target = Target(new Vector3(0, height, 5));
            var boss = Boss(target, out _);
            boss.Tick(0); Assert.That(boss.State, Is.EqualTo(WillyState.Advance), "woken by aggro range");
            boss.Tick(0);
            Assert.That(boss.State, Is.EqualTo(WillyState.StompWindup));
            boss.Tick(boss.settings.stompWindup + 0.01f); Assert.That(boss.State, Is.EqualTo(WillyState.Stomp));
            for (float t = 0.8f; t < 1.4f; t += 0.05f) boss.Tick(t);
            Assert.That(boss.StompHitTarget, Is.EqualTo(expectHit));
            Assert.That(target.Health, Is.EqualTo(expectHit ? 100 - boss.settings.stompDamage : 100).Within(0.001f));
            Assert.That(boss.State, Is.EqualTo(WillyState.Recover));
        }

        [Test] public void DeathSequenceHoldsArenaThenClearsAndKillsAdds()
        {
            var target = Target(new Vector3(0, 0.5f, 10));
            var boss = Boss(target, out var health);
            var director = new GameObject("Arena").AddComponent<EncounterDirector>(); director.showHud = false;
            director.waves.Add(new EncounterWave { name = "Boss" }); boss.encounter = director;
            bool defeated = false; boss.Defeated += () => defeated = true;
            boss.Initialize(); director.Tick(0); director.Begin();
            var add = Object.Instantiate(AddTemplate()); director.Register(add);

            boss.Tick(1);
            health.ReceiveDamage(new DamageHit(1000, Vector3.zero, Vector3.forward));
            Assert.That(boss.State, Is.EqualTo(WillyState.Dying)); Assert.That(health.GetComponent<PhysicsDeath>().Activated, Is.True);
            director.Tick(1.5f); Assert.That(director.State, Is.EqualTo(EncounterState.Running), "exit stays locked during explosions");

            boss.Tick(1 + boss.settings.deathSequenceDuration + 0.01f);
            Assert.That(boss.DeathExplosionsFired, Is.EqualTo(boss.settings.deathExplosions));
            Assert.That(boss.State, Is.EqualTo(WillyState.Dead)); Assert.That(defeated, Is.True);
            Assert.That(add.GetComponent<CombatHealth>().IsDead, Is.True, "reinforcements fall with the boss");
            director.Tick(3);
            Assert.That(director.State, Is.EqualTo(EncounterState.Cleared));
        }

        [Test] public void HitStopScalesWithDamagePerFrameAndSkipsGunThrows()
        {
            var boss = Boss(Target(new Vector3(0, 0.5f, 10)), out var health);
            boss.Wake();
            for (int i = 0; i < 8; i++) health.ReceiveDamage(new DamageHit(12, Vector3.zero, Vector3.forward)); // one shotgun blast
            boss.FlushHitFeedback();
            float expected = Mathf.Lerp(boss.settings.hitStopMinimum, boss.settings.hitStopMaximum,
                Mathf.InverseLerp(boss.settings.heavyHitThreshold, boss.settings.heavyHitMaximumDamage, 96));
            Assert.That(boss.LastHitStop, Is.EqualTo(expected).Within(0.0001f));

            var other = Boss(Target(new Vector3(5, 0.5f, 10)), out var otherHealth); other.Wake();
            otherHealth.ReceiveDamage(new DamageHit(100, Vector3.zero, Vector3.forward, cause: DamageCause.GunThrow));
            other.FlushHitFeedback();
            Assert.That(other.LastHitStop, Is.EqualTo(0), "WeaponPhysics already hit-stops gun throws");
        }
    }
}

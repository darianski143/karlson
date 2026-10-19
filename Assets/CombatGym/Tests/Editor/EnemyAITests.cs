using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Jimmy.Combat.Tests
{
    public sealed class EnemyAITests
    {
        private readonly List<ScriptableObject> assets = new List<ScriptableObject>();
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
        private T Config<T>() where T : ScriptableObject
        { var asset = ScriptableObject.CreateInstance<T>(); assets.Add(asset); return asset; }
        private CombatHealth Target(Vector3 position, float health = 100)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Cube); obj.transform.position = position;
            var target = obj.AddComponent<CombatHealth>(); target.settings = Config<HealthSettings>(); target.settings.maximumHealth = health;
            target.Initialize(); return target;
        }
        private CombatEnemy Enemy(CombatHealth target, out CombatHealth health)
        {
            health = Target(Vector3.zero);
            var enemy = health.gameObject.AddComponent<CombatEnemy>(); enemy.settings = Config<EnemySettings>();
            enemy.target = target != null ? target.transform : null;
            enemy.warningBeam = new GameObject("Beam").AddComponent<LineRenderer>(); enemy.warningBeam.transform.SetParent(enemy.transform);
            Physics.SyncTransforms();
            return enemy;
        }

        [Test] public void AimTracksDuringChargeThenLocksOnLastKnownPosition()
        {
            var target = Target(new Vector3(0, 0.6f, 10));
            var enemy = Enemy(target, out _);
            enemy.Tick(0); Assert.That(enemy.State, Is.EqualTo(EnemyState.Telegraph)); Assert.That(enemy.AimLocked, Is.False);
            target.transform.position = new Vector3(2, 0.6f, 10); Physics.SyncTransforms();
            enemy.Tick(0.2f);
            Assert.That(Vector3.Distance(enemy.LockedAim, target.transform.position), Is.LessThan(0.01f), "tracks while charging");
            float lockAt = enemy.settings.windup - enemy.settings.aimLockDuration;
            enemy.Tick(lockAt + 0.01f); Assert.That(enemy.AimLocked, Is.True);
            Vector3 locked = enemy.LockedAim;
            target.transform.position = new Vector3(-3, 0.6f, 10); Physics.SyncTransforms();
            enemy.Tick(lockAt + 0.1f);
            Assert.That(enemy.LockedAim, Is.EqualTo(locked), "aim frozen inside the dodge window");
            Assert.That(enemy.warningBeam.enabled, Is.True);
        }

        [Test] public void DodgingInsideLockWindowAvoidsTheShot()
        {
            var target = Target(new Vector3(0, 0.6f, 10));
            var enemy = Enemy(target, out _);
            Assert.That(enemy.settings.aimLockDuration, Is.InRange(0.2f, 0.3f));
            enemy.Tick(0); enemy.Tick(enemy.settings.windup - 0.01f);
            target.transform.position = new Vector3(4, 0.6f, 10); Physics.SyncTransforms();
            enemy.Tick(enemy.settings.windup + 0.01f);
            Assert.That(enemy.AttacksReleased, Is.EqualTo(1)); Assert.That(enemy.State, Is.EqualTo(EnemyState.Attack));
            Assert.That(target.Health, Is.EqualTo(100)); Assert.That(enemy.warningBeam.enabled, Is.False);
        }

        [Test] public void HeavyHitStunsCancelsTelegraphAndRecovers()
        {
            var target = Target(new Vector3(0, 0.6f, 10));
            var enemy = Enemy(target, out var health);
            enemy.Tick(0); Assert.That(enemy.State, Is.EqualTo(EnemyState.Telegraph));
            Assert.That(health.ReceiveDamage(new DamageHit(10, Vector3.zero, Vector3.forward, target.gameObject, cause: DamageCause.GunThrow)), Is.True);
            Assert.That(enemy.State, Is.EqualTo(EnemyState.Stunned)); Assert.That(enemy.warningBeam.enabled, Is.False);
            Assert.That(enemy.IsAware, Is.True);
            enemy.Tick(enemy.settings.windup + 0.01f);
            Assert.That(enemy.AttacksReleased, Is.EqualTo(0)); Assert.That(target.Health, Is.EqualTo(100));
            enemy.Tick(enemy.settings.throwStunDuration + 0.01f);
            Assert.That(enemy.State, Is.Not.EqualTo(EnemyState.Stunned));
        }

        [Test] public void LightBulletDoesNotStun()
        {
            var target = Target(new Vector3(0, 0.6f, 10));
            var enemy = Enemy(target, out var health);
            enemy.Tick(0);
            health.ReceiveDamage(new DamageHit(enemy.settings.stunDamageThreshold - 1, Vector3.zero, Vector3.forward));
            Assert.That(enemy.State, Is.EqualTo(EnemyState.Telegraph));
        }

        [Test] public void VisionConeIgnoresTargetBehind()
        {
            var target = Target(new Vector3(0, 0.6f, -10));
            var enemy = Enemy(target, out _); enemy.settings.visionConeDegrees = 100;
            Assert.That(enemy.HasLineOfSight(), Is.True); Assert.That(enemy.CanSeeTarget(), Is.False);
            enemy.Tick(0); Assert.That(enemy.State, Is.EqualTo(EnemyState.Idle));
            target.transform.position = new Vector3(0, 0.6f, 10); Physics.SyncTransforms();
            enemy.Tick(0.1f); Assert.That(enemy.State, Is.EqualTo(EnemyState.Telegraph));
        }

        [Test] public void HealthRaisesDiedOnceAndEnemyStopsActing()
        {
            var target = Target(new Vector3(0, 0.6f, 10));
            var enemy = Enemy(target, out var health);
            int died = 0; health.Died += _ => died++;
            enemy.Tick(0);
            health.ReceiveDamage(new DamageHit(1000, Vector3.zero, Vector3.forward));
            health.ReceiveDamage(new DamageHit(1000, Vector3.zero, Vector3.forward));
            Assert.That(died, Is.EqualTo(1)); Assert.That(enemy.State, Is.EqualTo(EnemyState.Dead));
            enemy.Tick(5); Assert.That(enemy.AttacksReleased, Is.EqualTo(0)); Assert.That(target.Health, Is.EqualTo(100));
        }

        [Test] public void ProjectileAttackIsDodgeableAndHitsWhenStill()
        {
            var target = Target(new Vector3(0, 0.6f, 10));
            var enemy = Enemy(target, out _); enemy.settings.attackKind = EnemyAttackKind.Projectile;
            enemy.Tick(0); enemy.Tick(enemy.settings.windup + 0.01f);
            var projectile = Object.FindAnyObjectByType<EnemyProjectile>();
            Assert.That(projectile, Is.Not.Null);
            for (int i = 0; i < 100 && !projectile.Spent; i++) projectile.Step(0.02f, 1 + i * 0.02f);
            Assert.That(target.Health, Is.LessThan(100));
        }

        [Test] public void ArticulatedRagdollTakesOverOnDeath()
        {
            var health = Target(Vector3.zero); health.settings.instantDeath = true;
            var root = health.gameObject.AddComponent<Rigidbody>(); root.isKinematic = true;
            var death = health.gameObject.AddComponent<PhysicsDeath>();
            var bone = GameObject.CreatePrimitive(PrimitiveType.Cube); bone.transform.SetParent(health.transform, false);
            bone.transform.localScale = Vector3.one * 0.3f;
            var boneBody = bone.AddComponent<Rigidbody>(); boneBody.isKinematic = true;
            health.gameObject.AddComponent<CombatEnemy>().settings = Config<EnemySettings>();
            Assert.That(death.IsRagdoll, Is.True);
            health.ReceiveDamage(new DamageHit(1, Vector3.zero, Vector3.forward, impulse: Vector3.forward * 8));
            Assert.That(death.Activated, Is.True);
            Assert.That(boneBody.isKinematic, Is.False); Assert.That(root.isKinematic, Is.True);
            Assert.That(health.GetComponent<BoxCollider>().enabled, Is.False);
            Physics.Simulate(0.02f);
            Assert.That(boneBody.linearVelocity.z, Is.GreaterThan(1));
        }

        [Test] public void ShotgunVolleyFiresEveryPelletFromTheLockedAim()
        {
            var target = Target(new Vector3(0, 0.6f, 6));
            var enemy = Enemy(target, out _); enemy.settings.pellets = 7; enemy.settings.spreadDegrees = 5; enemy.settings.damage = 5;
            enemy.Tick(0); enemy.Tick(enemy.settings.windup + 0.01f);
            Assert.That(enemy.AttacksReleased, Is.EqualTo(1));
            Assert.That(target.Health, Is.LessThan(100 - enemy.settings.damage), "more than one pellet connects at 6 m");
            Assert.That(target.AcceptedHits, Is.GreaterThan(1).And.LessThanOrEqualTo(7));
        }

        [Test] public void MeleeTelegraphsWithoutLaserAndHitsOnlyInFront()
        {
            var front = Target(new Vector3(0, 0.6f, 1.5f));
            var behind = Target(new Vector3(0, 0.6f, -1.5f));
            var enemy = Enemy(front, out _);
            enemy.settings.attackKind = EnemyAttackKind.Melee; enemy.settings.meleeRange = 2; enemy.settings.windup = 0.3f;
            enemy.settings.aimLockDuration = 0.12f; enemy.settings.meleeHitStop = 0;
            enemy.Tick(0); Assert.That(enemy.State, Is.EqualTo(EnemyState.Telegraph));
            Assert.That(enemy.warningBeam.enabled, Is.False, "no aiming laser for melee");
            enemy.Tick(0.2f); Assert.That(enemy.AimLocked, Is.True); Assert.That(enemy.warningBeam.enabled, Is.False);
            enemy.Tick(enemy.settings.windup + 0.01f);
            Assert.That(enemy.AttacksReleased, Is.EqualTo(1)); Assert.That(enemy.LastMeleeHits, Is.EqualTo(1));
            Assert.That(front.Health, Is.EqualTo(100 - enemy.settings.damage).Within(0.001f));
            Assert.That(behind.Health, Is.EqualTo(100));
            Assert.That(Object.FindAnyObjectByType<EnemyProjectile>(), Is.Null);
            Assert.That(enemy.warningBeam.enabled, Is.False);
        }

        [Test] public void MeleeWhiffsWhenTargetLeavesReachDuringLock()
        {
            var target = Target(new Vector3(0, 0.6f, 1.5f));
            var enemy = Enemy(target, out _);
            enemy.settings.attackKind = EnemyAttackKind.Melee; enemy.settings.meleeRange = 2; enemy.settings.windup = 0.3f;
            enemy.settings.aimLockDuration = 0.12f; enemy.settings.meleeHitStop = 0;
            enemy.Tick(0); enemy.Tick(0.2f);
            target.transform.position = new Vector3(0, 0.6f, 5); Physics.SyncTransforms(); // backed off / slid away
            enemy.Tick(enemy.settings.windup + 0.01f);
            Assert.That(enemy.LastMeleeHits, Is.EqualTo(0)); Assert.That(target.Health, Is.EqualTo(100));
        }

        [TestCase("Melee"), TestCase("Pistol"), TestCase("Shotgun")]
        public void ArchetypeAssetsLoadWithDesignedValues(string archetype)
        {
            var settings = AssetDatabase.LoadAssetAtPath<EnemySettings>($"Assets/CombatGym/Settings/EnemySettings_{archetype}.asset");
            var health = AssetDatabase.LoadAssetAtPath<HealthSettings>($"Assets/CombatGym/Settings/EnemyHealth_{archetype}.asset");
            Assert.That(settings, Is.Not.Null); Assert.That(health, Is.Not.Null);
            Assert.That(health.instantDeath, Is.False);
            Assert.That(settings.aimLockDuration, Is.LessThan(settings.windup));
            switch (archetype)
            {
                case "Melee":
                    Assert.That(health.maximumHealth, Is.EqualTo(50)); Assert.That(settings.attackKind, Is.EqualTo(EnemyAttackKind.Melee));
                    Assert.That(settings.chaseSpeed, Is.InRange(8f, 9f)); Assert.That(settings.windup, Is.EqualTo(0.3f).Within(0.001f));
                    Assert.That(settings.meleeRange, Is.EqualTo(2f).Within(0.001f)); Assert.That(settings.advanceDuringWindup, Is.True);
                    break;
                case "Pistol":
                    Assert.That(health.maximumHealth, Is.EqualTo(40)); Assert.That(settings.attackKind, Is.EqualTo(EnemyAttackKind.Hitscan));
                    Assert.That(settings.chaseSpeed, Is.EqualTo(5f).Within(0.001f)); Assert.That(settings.preferredDistance, Is.InRange(8f, 12f));
                    Assert.That(settings.windup, Is.EqualTo(0.6f).Within(0.001f)); Assert.That(settings.aimLockDuration, Is.EqualTo(0.25f).Within(0.001f));
                    Assert.That(settings.strafeWhileEngaged, Is.True);
                    break;
                default:
                    Assert.That(health.maximumHealth, Is.EqualTo(120)); Assert.That(settings.pellets, Is.GreaterThan(1));
                    Assert.That(settings.chaseSpeed, Is.EqualTo(3.5f).Within(0.001f)); Assert.That(settings.knockbackScale, Is.LessThan(1));
                    break;
            }
        }
    }
}

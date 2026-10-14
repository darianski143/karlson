using System;
using System.Collections;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
namespace Jimmy.Combat.Tests
{
    public sealed class ImpactAmmoTests
    {
        [UnityTearDown] public IEnumerator Cleanup()
        {
            if (TimeDirector.Instance != null) TimeDirector.Instance.Restore();
            if (Application.isPlaying) yield return new ExitPlayMode();
        }
        [Test] public void EmptyWeaponStaysEmptyAcrossEveryOwnershipTransition()
        {
            var definition = ScriptableObject.CreateInstance<WeaponDefinition>();
            var state = new WeaponRuntimeState(definition);
            var owner = Guid.NewGuid();
            state.TryTransition(WeaponActionKind.Pickup, owner, 0, out _);
            for (int i = 0; i < 6; i++) Assert.That(state.TryRecordShot(i), Is.True);
            Assert.That(state.TryRecordShot(7), Is.False);
            foreach (var action in new[] { WeaponActionKind.Stow, WeaponActionKind.Equip, WeaponActionKind.Throw,
                WeaponActionKind.Land, WeaponActionKind.ReturnHome, WeaponActionKind.Recover })
                Assert.That(state.TryTransition(action, action == WeaponActionKind.Land || action == WeaponActionKind.ReturnHome ? Guid.Empty : owner, 8, out _), Is.True);
            Assert.That(state.MagazineRounds, Is.Zero);
            Assert.That(state.TryRecordShot(9), Is.False);
            Assert.That(new WeaponRuntimeState(definition).MagazineRounds, Is.EqualTo(6));
            Object.DestroyImmediate(definition);
        }
        [Test] public void ImpactDamageUsesIncomingSpeedWithThresholdAndCap()
        {
            var settings = ScriptableObject.CreateInstance<PhysicalWeaponSettings>();
            Assert.That(WeaponPhysics.ImpactDamage(settings, Vector3.forward), Is.Zero);
            Assert.That(WeaponPhysics.ImpactDamage(settings, Vector3.forward * 18), Is.EqualTo(54));
            Assert.That(WeaponPhysics.ImpactDamage(settings, Vector3.forward * 100), Is.EqualTo(100));
            Object.DestroyImmediate(settings);
        }
        [UnityTest] public IEnumerator HitStopRestoresActiveSlowMotionAndDisableRestoresBaseline()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            yield return new EnterPlayMode();
            var director = new GameObject("Clock").AddComponent<TimeDirector>();
            director.settings = ScriptableObject.CreateInstance<TimeSettings>();
            director.settings.realDuration = 5;
            float step = Time.fixedDeltaTime;
            Assert.That(director.Request(CombatMoment.ChainExplosion, 0, Time.unscaledTime), Is.True);
            director.TriggerHitStop(0.04f);
            Assert.That(Time.timeScale, Is.EqualTo(0.05f).Within(0.001f));
            yield return new WaitForSecondsRealtime(0.12f);
            Assert.That(director.IsHitStopped, Is.False);
            Assert.That(Time.timeScale, Is.EqualTo(director.settings.slowScale));
            director.TriggerHitStop(1);
            director.enabled = false;
            Assert.That(Time.timeScale, Is.EqualTo(1));
            Assert.That(Time.fixedDeltaTime, Is.EqualTo(step));
        }
        [UnityTest] public IEnumerator SlowMotionCanExpireDuringOverlappingHitStops()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            yield return new EnterPlayMode();
            var director = new GameObject("Clock").AddComponent<TimeDirector>();
            director.settings = ScriptableObject.CreateInstance<TimeSettings>();
            director.settings.realDuration = 0.03f;
            director.Request(CombatMoment.ChainExplosion, 0, Time.unscaledTime);
            director.TriggerHitStop(0.08f);
            director.TriggerHitStop(0.14f, 0.1f);
            yield return new WaitForSecondsRealtime(0.06f);
            Assert.That(director.IsHitStopped, Is.True);
            Assert.That(Time.timeScale, Is.EqualTo(0.05f));
            yield return new WaitForSecondsRealtime(0.15f);
            Assert.That(director.IsHitStopped || director.IsSlowed, Is.False);
            Assert.That(Time.timeScale, Is.EqualTo(1));
        }
        [UnityTest] public IEnumerator PlayerConsumesSixShotsAndRecoveryDoesNotReload()
        {
            EditorSceneManager.OpenScene(PhysicalPistolPilot.GymScenePath);
            yield return new EnterPlayMode();
            yield return null;
            var pilot = Object.FindAnyObjectByType<PhysicalPistolPilot>();
            pilot.View.enabled = false;
            Assert.That(pilot.Running, Is.True);
            Assert.That(pilot.InventoryWeapon, Is.Not.Null);
            var aim = new Ray(new Vector3(100,100,100), Vector3.up);
            float now = Time.time;
            for (int i = 0; i < 6; i++) Assert.That(pilot.Combat.TryFire(aim, now + i), Is.True);
            Assert.That(pilot.Combat.TryFire(aim, now + 7), Is.False);
            Assert.That(pilot.Combat.ShotsFired, Is.EqualTo(6));
            Assert.That(pilot.Combat.DryFireCount, Is.EqualTo(1));
            pilot.Motor.Teleport(new Vector3(100,100,100));
            pilot.transform.position = pilot.Motor.GetComponent<Rigidbody>().position;
            Physics.SyncTransforms();
            Assert.That(pilot.TryThrow(now + 8), Is.True);
            Assert.That(pilot.Weapon.TryPickup(pilot, now + 9), Is.True);
            Assert.That(pilot.Combat.EquippedAmmo, Is.Zero);
            Assert.That(pilot.Combat.TryFire(aim, now + 10), Is.False);
            Assert.That(pilot.Weapon.GetComponent<WeaponPickup>(), Is.Not.Null);
        }
        [UnityTest] public IEnumerator FirstSolidImpactDamagesOnceAndAppliesPhysicalImpulse()
        {
            EditorSceneManager.OpenScene(PhysicalPistolPilot.GymScenePath);
            yield return new EnterPlayMode();
            yield return null;
            var pilot = Object.FindAnyObjectByType<PhysicalPistolPilot>();
            pilot.View.enabled = false;
            Assert.That(pilot.Running, Is.True);
            Assert.That(pilot.InventoryWeapon, Is.Not.Null);
            pilot.Motor.Teleport(new Vector3(100,100,90));
            pilot.transform.position = pilot.Motor.GetComponent<Rigidbody>().position;
            Physics.SyncTransforms();
            Assert.That(pilot.TryThrow(Time.time), Is.True);
            var weapon = pilot.Weapon;
            weapon.Body.useGravity = false;
            weapon.Body.position = new Vector3(100,100,100);
            weapon.Body.linearVelocity = Vector3.forward * 18;
            weapon.Body.angularVelocity = Vector3.zero;
            var target = new GameObject("Impact target");
            target.transform.position = new Vector3(100,100,103);
            var body = target.AddComponent<Rigidbody>(); body.useGravity = false; body.mass = 10;
            var child = new GameObject("Hit collider"); child.transform.SetParent(target.transform, false);
            child.AddComponent<BoxCollider>().size = new Vector3(4,4,0.5f);
            var health = target.AddComponent<CombatHealth>();
            health.settings = ScriptableObject.CreateInstance<HealthSettings>();
            health.settings.maximumHealth = 1000; health.Initialize();
            Physics.SyncTransforms();
            double deadline = Time.realtimeSinceStartupAsDouble + 3;
            while (weapon.IsDangerous && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            Assert.That(weapon.Runtime.State, Is.EqualTo(PhysicalWeaponState.World));
            Assert.That(weapon.IsDangerous, Is.False);
            Assert.That(health.AcceptedHits, Is.EqualTo(1));
            Assert.That(health.Health, Is.EqualTo(946).Within(1));
            yield return new WaitForSecondsRealtime(0.15f);
            Assert.That(body.linearVelocity.z, Is.GreaterThan(0.1f), $"velocity={body.linearVelocity}, mode={Physics.simulationMode}, kinematic={body.isKinematic}, time={Time.timeScale}");
            // A second contact from the same thrown instance must remain harmless.
            weapon.Body.position = body.position - Vector3.forward * 2;
            weapon.Body.linearVelocity = Vector3.forward * 18;
            yield return new WaitForSecondsRealtime(0.4f);
            Assert.That(health.AcceptedHits, Is.EqualTo(1));
            LogAssert.NoUnexpectedReceived();
        }
    }
}

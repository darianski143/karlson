using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
namespace Jimmy.Combat.Tests
{
    public sealed class PhysicalWeaponPlayModeTests
    {
        [UnityTearDown] public IEnumerator Cleanup()
        {
            TimeDirector.Instance?.Restore();
            if (Application.isPlaying) yield return new ExitPlayMode();
        }
        private static IEnumerator Advance(float seconds)
        {
            float until = Time.time + seconds;
            while (Time.time < until) yield return null;
        }
        private static PhysicalPistolPilot Ready()
        {
            var combat = Object.FindAnyObjectByType<PlayerCombat>(); combat.Initialize();
            var pilot = combat.PhysicalPilot;
            Assert.That(pilot, Is.Not.Null); Assert.That(pilot.Running, Is.True);
            pilot.View.enabled = false;
            if (combat.feedback != null) combat.feedback.enabled = false;
            TimeDirector.Instance?.Restore();
            if (TimeDirector.Instance != null) TimeDirector.Instance.enabled = false;
            pilot.Motor.Teleport(new Vector3(80,20,0));
            pilot.transform.position = pilot.GetComponent<Rigidbody>().position;
            Physics.SyncTransforms(); return pilot;
        }
        [UnityTest] public IEnumerator EveryWeaponUsesSamePhysicalFireFlipThrowAndRecoveryPipeline()
        {
            EditorSceneManager.OpenScene(PhysicalPistolPilot.GymScenePath);
            yield return new EnterPlayMode(); yield return null;
            var pilot = Ready(); var combat = pilot.Combat;
            float now = Time.time + 1;
            foreach (var definition in combat.tuning.weapons)
            {
                if (!combat.Pickup(definition))
                {
                    var pickup = Object.FindObjectsByType<WeaponPickup>(FindObjectsSortMode.None)
                        .First(p => p.weapon == definition && !p.Collected);
                    Assert.That(pickup.Collect(combat), Is.True);
                }
                var instance = combat.EquippedInstance;
                Assert.That(instance.GetComponent<WeaponPickup>(), Is.Not.Null);
                var id = instance.Runtime.InstanceId;
                Assert.That(combat.TryFire(new Ray(new Vector3(180,80,0),Vector3.up), now), Is.True);
                int rounds = instance.Runtime.MagazineRounds;
                Assert.That(combat.BeginReload(), Is.True);
                int events = 0; instance.RoundChambered += _ => events++;
                instance.TickReload(360f / definition.flipSpeed);
                Assert.That(instance.Runtime.MagazineRounds, Is.EqualTo(rounds + 1));
                Assert.That(events, Is.EqualTo(1));
                instance.Runtime.SetAmmoSnapshot(1,0);
                Assert.That(combat.BeginReload(), Is.True);
                instance.TickReload(0.1f);
                Physics.SyncTransforms();
                var body = pilot.GetComponent<Rigidbody>(); body.linearVelocity = new Vector3(4,2,8);
                var expected = body.linearVelocity + pilot.View.playerCamera.transform.forward * pilot.Settings.throwSpeed;
                Assert.That(combat.TryThrow(now), Is.True, $"failure={instance.LastThrowFailure}, weapon={definition.displayName}, camera={pilot.View.playerCamera.transform.position}, player={body.position}, overlaps={string.Join(",", Physics.OverlapSphere(pilot.View.playerCamera.transform.position, definition.bodySize.magnitude * 0.5f).Select(c => c.name))}");
                Assert.That(instance.IsReloading, Is.False);
                Assert.That(instance.Runtime.MagazineRounds, Is.EqualTo(1));
                Assert.That(Vector3.Distance(instance.Body.linearVelocity, expected), Is.LessThan(0.001f));
                yield return Advance(0.04f);
                Assert.That(instance.Body.angularVelocity.magnitude, Is.GreaterThan(0));
                Assert.That(combat.TryFire(new Ray(Vector3.zero,Vector3.up),now+1), Is.False);
                Assert.That(instance.GetComponent<WeaponPickup>().Collect(combat, now + 1), Is.True);
                Assert.That(instance.Runtime.InstanceId, Is.EqualTo(id));
                Assert.That(combat.EquippedAmmo, Is.EqualTo(1));
                now += 2;
            }
            Assert.That(combat.weaponModels.All(model => model == null || !model.activeSelf), Is.True);
            LogAssert.NoUnexpectedReceived();
        }
        [UnityTest] public IEnumerator FireInterruptsFlipImmediatelyAndPivotReturnsToIdle()
        {
            EditorSceneManager.OpenScene(PhysicalPistolPilot.GymScenePath);
            yield return new EnterPlayMode(); yield return null;
            var pilot = Ready(); var combat = pilot.Combat; var instance = combat.EquippedInstance;
            var idle = instance.transform.localRotation; var position = instance.transform.localPosition;
            var pivot = instance.Runtime.Definition.triggerGuardPivot;
            var fixedPivot = instance.transform.TransformPoint(pivot);
            instance.Runtime.SetAmmoSnapshot(1,0);
            Assert.That(combat.BeginReload(), Is.True);
            instance.TickReload(0.125f);
            Assert.That(Quaternion.Angle(idle, instance.transform.localRotation), Is.EqualTo(90).Within(0.01f));
            Assert.That(Vector3.Distance(fixedPivot, instance.transform.TransformPoint(pivot)), Is.LessThan(0.001f));
            Assert.That(combat.TryFire(new Ray(pilot.transform.position,Vector3.up),Time.time+1), Is.True);
            Assert.That(combat.IsReloading, Is.False); Assert.That(combat.EquippedAmmo, Is.Zero);
            instance.TickReload(0.3f);
            Assert.That(Quaternion.Angle(idle, instance.transform.localRotation), Is.LessThan(0.1f));
            Assert.That(Vector3.Distance(position, instance.transform.localPosition), Is.LessThan(0.001f));
            Assert.That(combat.BeginReload(), Is.True);
            Assert.That(combat.TryFire(new Ray(Vector3.zero,Vector3.up),Time.time+2), Is.False);
            Assert.That(combat.IsReloading, Is.True, "Empty click cannot cancel the first round loading.");
            instance.TickReload(0.5f);
            Assert.That(combat.EquippedAmmo, Is.EqualTo(1));
        }
        [UnityTest] public IEnumerator CrampedLaunchRejectsOwnershipChangeAndCancelsFlip()
        {
            EditorSceneManager.OpenScene(PhysicalPistolPilot.GymScenePath);
            yield return new EnterPlayMode(); yield return null;
            var pilot = Ready(); var instance = pilot.Weapon;
            instance.Runtime.SetAmmoSnapshot(1,0); instance.BeginReload();
            var camera = pilot.View.playerCamera.transform;
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = camera.position + camera.forward * 0.4f;
            wall.transform.localScale = new Vector3(3,3,0.15f); Physics.SyncTransforms();
            Assert.That(pilot.Combat.TryThrow(Time.time), Is.False);
            Assert.That(instance.IsReloading, Is.False);
            Assert.That(instance.IsHeldBy(pilot), Is.True);
            wall.SetActive(false); Physics.SyncTransforms();
            Assert.That(pilot.Combat.TryThrow(Time.time), Is.True);
            var capsule = pilot.GetComponent<CapsuleCollider>();
            Assert.That(Physics.GetIgnoreCollision(instance.Solid,capsule), Is.True);
            Assert.That(Physics.ComputePenetration(instance.Solid, instance.Body.position, instance.Body.rotation,
                capsule, capsule.transform.position, capsule.transform.rotation, out _,out _), Is.False);
            var launch = instance.Body.position;
            yield return Advance(0.12f);
            Assert.That(Vector3.Distance(launch, instance.Body.position), Is.GreaterThan(1));
            Object.Destroy(instance.gameObject); yield return null;
            Assert.That(pilot.Combat.Equip(0), Is.False);
            Assert.That(pilot.Combat.TryFire(new Ray(Vector3.zero,Vector3.up),Time.time+1), Is.False);
            LogAssert.NoUnexpectedReceived();
        }
        [UnityTest] public IEnumerator SwitchingCancelsReloadAndKeepsIndependentAmmo()
        {
            EditorSceneManager.OpenScene(PhysicalPistolPilot.GymScenePath);
            yield return new EnterPlayMode(); yield return null;
            var pilot = Ready(); var combat = pilot.Combat; var pistol = combat.EquippedInstance;
            pistol.Runtime.SetAmmoSnapshot(0,0);
            combat.BeginReload(); pistol.TickReload(0.6f);
            var pickup = Object.FindObjectsByType<WeaponPickup>(FindObjectsSortMode.None)
                .First(p => p.weapon.kind == WeaponKind.Shotgun && !p.Collected);
            Assert.That(pickup.Collect(combat), Is.True);
            Assert.That(pistol.IsReloading, Is.False);
            Assert.That(pistol.Runtime.State, Is.EqualTo(PhysicalWeaponState.HeldStowed));
            Assert.That(combat.EquippedInstance, Is.SameAs(pickup.physicalWeapon));
            Assert.That(combat.Equip(0), Is.True); Assert.That(combat.EquippedAmmo, Is.EqualTo(1));
            int ammo = combat.EquippedAmmo; combat.Initialize();
            Assert.That(combat.EquippedAmmo, Is.EqualTo(ammo));
            Assert.That(combat.PhysicalPilot.StartPilot(), Is.False);
        }
        [UnityTest] public IEnumerator ReloadKeyDoesNotResetPlayerPosition()
        {
            EditorSceneManager.OpenScene(PhysicalPistolPilot.GymScenePath);
            yield return new EnterPlayMode(); yield return null;
            var pilot = Ready(); pilot.View.enabled = true;
            if (pilot.Combat.feedback != null) pilot.Combat.feedback.enabled = true;
            typeof(Jimmy.Movement.FpsInputView).GetMethod("Capture", System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance).Invoke(pilot.View, new object[] { true });
            var oldEditorInput = UnityEngine.InputSystem.InputSystem.settings.editorInputBehaviorInPlayMode;
            UnityEngine.InputSystem.InputSystem.settings.editorInputBehaviorInPlayMode = UnityEngine.InputSystem.InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            var oldBackground = UnityEngine.InputSystem.InputSystem.settings.backgroundBehavior;
            UnityEngine.InputSystem.InputSystem.settings.backgroundBehavior = UnityEngine.InputSystem.InputSettings.BackgroundBehavior.IgnoreFocus;
            var keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
            UnityEngine.InputSystem.InputSystem.EnableDevice(keyboard);
            try
            {
                var combat = pilot.Combat; var instance = pilot.Weapon;
                int capacity = instance.Runtime.Definition.magazineCapacity;
                var idle = instance.transform.localRotation;
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState());
                yield return Advance(0.04f);
                var position = pilot.GetComponent<Rigidbody>().position;
                LogAssert.Expect(LogType.Log, "[PlayerCombat] Tasta R apasata. Ammo: " + capacity + "/" + capacity);
                LogAssert.Expect(LogType.Log, "[PlayerCombat] Incarcator plin.");
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,
                    new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.R));
                yield return Advance(0.08f);
                Assert.That(combat.IsReloading, Is.False);
                Assert.That(combat.EquippedAmmo, Is.EqualTo(capacity));
                Assert.That(Vector3.Distance(position,pilot.GetComponent<Rigidbody>().position), Is.LessThan(1f));
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState());
                yield return Advance(0.04f);
                Assert.That(combat.TryFire(new Ray(pilot.View.playerCamera.transform.position,Vector3.up),Time.time), Is.True);
                Assert.That(combat.EquippedAmmo, Is.EqualTo(capacity-1));
                LogAssert.Expect(LogType.Log, "[PlayerCombat] Tasta R apasata. Ammo: " + (capacity-1) + "/" + capacity);
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,
                    new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.R));
                yield return Advance(0.08f);
                Assert.That(combat.IsReloading, Is.True);
                Assert.That(Quaternion.Angle(idle,instance.transform.localRotation), Is.GreaterThan(5),
                    "Live view/camera feedback must not overwrite the weapon flip.");
                yield return Advance(0.75f);
                Assert.That(combat.EquippedAmmo, Is.EqualTo(capacity));
                Assert.That(combat.IsReloading, Is.False);
                Assert.That(Quaternion.Angle(idle,instance.transform.localRotation), Is.LessThan(1));
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                UnityEngine.InputSystem.InputSystem.RemoveDevice(keyboard);
                UnityEngine.InputSystem.InputSystem.settings.backgroundBehavior = oldBackground;
                UnityEngine.InputSystem.InputSystem.settings.editorInputBehaviorInPlayMode = oldEditorInput;
            }
        }

        [UnityTest] public IEnumerator PhysicalPickupHonorsRangeCoverAndAtomicOwnershipEvents()
        {
            EditorSceneManager.OpenScene(PhysicalPistolPilot.GymScenePath);
            yield return new EnterPlayMode(); yield return null;
            var pilot = Ready(); var instance = pilot.Weapon; var camera = pilot.View.playerCamera.transform;
            Assert.That(pilot.TryThrow(Time.time), Is.True);
            instance.Body.interpolation = RigidbodyInterpolation.None; instance.Body.useGravity = false;
            instance.Body.linearVelocity = Vector3.zero;
            instance.transform.position = camera.position + camera.forward * 5; instance.Body.position = instance.transform.position;
            Physics.SyncTransforms();
            Assert.That(pilot.TryPickup(Time.time+1), Is.False);
            instance.transform.position = camera.position + camera.forward * 2; instance.Body.position = instance.transform.position;
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = camera.position + camera.forward;
            wall.transform.localScale = new Vector3(3,3,0.1f); Physics.SyncTransforms();
            Assert.That(pilot.TryPickup(Time.time+1), Is.False);
            wall.SetActive(false); Physics.SyncTransforms();
            bool observed = false;
            instance.ActionCommitted += action =>
            {
                if (action.Kind != WeaponActionKind.Recover) return;
                observed = true;
                Assert.That(pilot.TryThrow(Time.time+2), Is.False);
                Assert.That(pilot.Combat.Equip(1), Is.False);
            };
            Assert.That(pilot.TryPickup(Time.time+1), Is.True);
            Assert.That(observed, Is.True); Assert.That(instance.IsHeldBy(pilot), Is.True);
            LogAssert.NoUnexpectedReceived();
        }
        [UnityTest] public IEnumerator LandingRecallAndSceneReloadKeepOwnershipConsistent()
        {
            EditorSceneManager.OpenScene(PhysicalPistolPilot.GymScenePath);
            yield return new EnterPlayMode(); yield return null;
            var pilot = Ready(); var instance = pilot.Weapon; var id = instance.Runtime.InstanceId;
            Assert.That(pilot.TryThrow(Time.time), Is.True);
            instance.Body.interpolation = RigidbodyInterpolation.None;
            instance.transform.position = new Vector3(-6,1,-6); instance.Body.position = instance.transform.position;
            instance.Body.linearVelocity = Vector3.down * 3; Physics.SyncTransforms();
            yield return Advance(0.7f);
            Assert.That(instance.Runtime.State, Is.EqualTo(PhysicalWeaponState.World), $"position={instance.Body.position}, velocity={instance.Body.linearVelocity}, gravity={instance.Body.useGravity}, solid={instance.Solid.enabled}/{instance.Solid.isTrigger}, mode={Physics.simulationMode}");
            Assert.That(instance.IsDangerous, Is.False);
            Assert.That(instance.ReturnHome(Time.time), Is.True);
            Assert.That(instance.Runtime.InstanceId, Is.EqualTo(id));
            yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(PhysicalPistolPilot.GymScenePath);
            yield return null;
            var fresh = Object.FindAnyObjectByType<PlayerCombat>(); fresh.Initialize();
            Assert.That(instance == null, Is.True);
            Assert.That(fresh.EquippedInstance, Is.Not.Null);
            Assert.That(fresh.EquippedInstance.Runtime.InstanceId, Is.Not.EqualTo(id));
            Assert.That(fresh.IsReloading, Is.False);
            LogAssert.NoUnexpectedReceived();
        }
    }
}

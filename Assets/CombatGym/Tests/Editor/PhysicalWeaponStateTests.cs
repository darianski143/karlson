using System;
using NUnit.Framework;
using UnityEngine;
namespace Jimmy.Combat.Tests
{
    public sealed class PhysicalWeaponStateTests
    {
        private WeaponDefinition definition;
        private WeaponRuntimeState state;
        [SetUp] public void Setup()
        {
            definition = ScriptableObject.CreateInstance<WeaponDefinition>();
            state = new WeaponRuntimeState(definition);
        }
        [TearDown] public void Cleanup() => UnityEngine.Object.DestroyImmediate(definition);
        private static Guid Owner(int value) => value == 0 ? Guid.Empty : new Guid(value,0,0,new byte[8]);
        private WeaponActionEvent Apply(WeaponActionKind action, int owner = 12, double time = 1)
        {
            Assert.That(state.TryTransition(action, Owner(owner), time, out var result), Is.True);
            return result;
        }
        [Test] public void InstancesKeepIndependentAmmoAndCooldownWithoutChangingDefinition()
        {
            string before = JsonUtility.ToJson(definition);
            var other = new WeaponRuntimeState(definition);
            Assert.That(state.InstanceId, Is.Not.EqualTo(other.InstanceId));
            Assert.That(state.SetAmmoSnapshot(7,24), Is.True);
            Assert.That(state.SetAmmoSnapshot(-1,20), Is.False);
            Assert.That(other.MagazineRounds, Is.EqualTo(definition.magazineCapacity)); Assert.That(state.MagazineRounds, Is.EqualTo(7));
            Assert.That(state.ReserveRounds, Is.EqualTo(24));
            Apply(WeaponActionKind.Pickup);
            Assert.That(state.TryRecordShot(1), Is.True);
            Assert.That(state.MagazineRounds, Is.EqualTo(6));
            Assert.That(state.UsesUnlimitedAmmo, Is.False);
            Assert.That(other.ShotsFired, Is.Zero); Assert.That(other.NextShotAt, Is.Zero);
            Assert.That(JsonUtility.ToJson(definition), Is.EqualTo(before));
        }
        [Test] public void FullCycleHasOneInstanceAndUniqueActionIds()
        {
            var pickup = Apply(WeaponActionKind.Pickup);
            Assert.That(pickup.From, Is.EqualTo(PhysicalWeaponState.World));
            Assert.That(state.OwnerId, Is.EqualTo(Owner(12)));
            var thrown = Apply(WeaponActionKind.Throw);
            Assert.That(state.OwnerId, Is.EqualTo(Guid.Empty)); Assert.That(state.LastOwnerId, Is.EqualTo(Owner(12)));
            var landed = Apply(WeaponActionKind.Land,0);
            Assert.That(state.State, Is.EqualTo(PhysicalWeaponState.World));
            var recovered = Apply(WeaponActionKind.Recover);
            Assert.That(state.State, Is.EqualTo(PhysicalWeaponState.HeldActive));
            Assert.That(new[] {pickup.ActionId,thrown.ActionId,landed.ActionId,recovered.ActionId}, Is.Unique);
            Assert.That(recovered.InstanceId, Is.EqualTo(pickup.InstanceId));
        }
        [Test] public void StowEquipAndOwnershipAreValidated()
        {
            Apply(WeaponActionKind.Pickup);
            Assert.That(state.TryTransition(WeaponActionKind.Throw,Owner(99),1,out _), Is.False);
            Apply(WeaponActionKind.Stow);
            Assert.That(state.OwnerId, Is.EqualTo(Owner(12)));
            Assert.That(state.CanFire(10), Is.False);
            Assert.That(state.TryTransition(WeaponActionKind.Throw,Owner(12),1,out _), Is.False);
            Assert.That(state.TryTransition(WeaponActionKind.Equip,Owner(99),1,out _), Is.False);
            Apply(WeaponActionKind.Equip);
            Assert.That(state.CanFire(10), Is.True);
        }
        [Test] public void ThrowRecoverAndHomeNeverResetFireCooldown()
        {
            Apply(WeaponActionKind.Pickup);
            Assert.That(state.TryRecordShot(10), Is.True);
            double deadline = state.NextShotAt;
            Apply(WeaponActionKind.Throw,12,10);
            Apply(WeaponActionKind.ReturnHome,0,10.1);
            Apply(WeaponActionKind.Recover,12,10.1);
            Assert.That(state.NextShotAt, Is.EqualTo(deadline));
            Assert.That(state.TryRecordShot(10.1), Is.False);
            Assert.That(state.TryRecordShot(deadline), Is.True);
        }
        [Test] public void RecoverWhileStillAirborneIsAllowedWithoutChangingIdentity()
        {
            Apply(WeaponActionKind.Pickup); Apply(WeaponActionKind.Throw);
            Apply(WeaponActionKind.Recover,77);
            Assert.That(state.OwnerId, Is.EqualTo(Owner(77)));
            Assert.That(state.State, Is.EqualTo(PhysicalWeaponState.HeldActive));
        }
        [TestCase(WeaponActionKind.Throw)]
        [TestCase(WeaponActionKind.Equip)]
        [TestCase(WeaponActionKind.Stow)]
        [TestCase(WeaponActionKind.Land)]
        [TestCase(WeaponActionKind.Recover)]
        public void WorldRejectsInvalidActionsWithoutProducingActionIds(WeaponActionKind action)
        {
            Assert.That(state.TryTransition(action,Owner(12),1,out var change), Is.False);
            Assert.That(change.ActionId, Is.EqualTo(Guid.Empty));
            Assert.That(state.State, Is.EqualTo(PhysicalWeaponState.World));
        }
        [Test] public void DuplicatePickupAndInvalidTimeCannotMutateState()
        {
            Assert.That(state.TryTransition(WeaponActionKind.Pickup,Owner(0),1,out _), Is.False);
            Assert.That(state.TryTransition(WeaponActionKind.Pickup,Owner(12),double.NaN,out _), Is.False);
            Apply(WeaponActionKind.Pickup);
            Assert.That(state.TryTransition(WeaponActionKind.Pickup,Owner(12),1,out _), Is.False);
            Assert.That(state.TryTransition(WeaponActionKind.ReturnHome,Owner(0),1,out _), Is.False);
            Assert.That(state.TryRecordShot(float.PositiveInfinity), Is.False);
            Assert.That(state.OwnerId, Is.EqualTo(Owner(12)));
        }
        [Test] public void InventorySupportsAllGameScenes()
        {
            Assert.That(PhysicalPistolPilot.SupportsScene(PhysicalPistolPilot.GymScenePath), Is.True);
            Assert.That(PhysicalPistolPilot.SupportsScene("Assets/VerticalSlice/Scenes/RelayBreach.unity"), Is.True);
            Assert.That(PhysicalPistolPilot.SupportsScene("Assets/Scenes/SampleScene.unity"), Is.True);
        }
    }
}

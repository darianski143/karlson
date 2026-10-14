using System;
using NUnit.Framework;
using UnityEngine;
namespace Jimmy.Combat.Tests
{
    public sealed class FlipReloadTests
    {
        private WeaponDefinition definition;
        private WeaponRuntimeState state;
        private Guid owner;
        [SetUp] public void Setup()
        {
            definition = ScriptableObject.CreateInstance<WeaponDefinition>();
            state = new WeaponRuntimeState(definition); owner = Guid.NewGuid();
            state.TryTransition(WeaponActionKind.Pickup, owner, 0, out _);
        }
        [TearDown] public void Cleanup() => UnityEngine.Object.DestroyImmediate(definition);
        [Test] public void OnlyCompleteTurnsLoadRoundsAndFullMagazineStops()
        {
            Assert.That(state.BeginReload(), Is.False);
            state.SetAmmoSnapshot(0,0); Assert.That(state.BeginReload(), Is.True);
            Assert.That(state.AdvanceReload(0.49f), Is.Zero); Assert.That(state.MagazineRounds, Is.Zero);
            Assert.That(state.AdvanceReload(0.02f), Is.EqualTo(1));
            Assert.That(state.AdvanceReload(10), Is.EqualTo(5));
            Assert.That(state.MagazineRounds, Is.EqualTo(6)); Assert.That(state.IsReloading, Is.False);
            Assert.That(definition.magazineCapacity, Is.EqualTo(6));
        }
        [Test] public void CancelDiscardsPartialTurnButPreservesChamberedRounds()
        {
            state.SetAmmoSnapshot(0,0); state.BeginReload(); state.AdvanceReload(0.75f);
            state.CancelReload(); Assert.That(state.MagazineRounds, Is.EqualTo(1));
            state.BeginReload(); Assert.That(state.AdvanceReload(0.25f), Is.Zero);
            Assert.That(state.TryRecordShot(1), Is.True); Assert.That(state.IsReloading, Is.False);
            Assert.That(state.MagazineRounds, Is.Zero);
        }
        [TestCase(WeaponActionKind.Throw)]
        [TestCase(WeaponActionKind.Stow)]
        public void LeavingActiveStateCancelsReloadWithoutLosingAmmo(WeaponActionKind action)
        {
            state.SetAmmoSnapshot(0,0); state.BeginReload(); state.AdvanceReload(1.2f);
            Assert.That(state.TryTransition(action,owner,2,out _), Is.True);
            Assert.That(state.IsReloading, Is.False); Assert.That(state.MagazineRounds, Is.EqualTo(2));
            Assert.That(state.AdvanceReload(5), Is.Zero); Assert.That(state.BeginReload(), Is.False);
        }
        [Test] public void InvalidOrPausedTimeCannotLoadRounds()
        {
            state.SetAmmoSnapshot(0,0); state.BeginReload();
            foreach (float dt in new[] { 0f,-1f,float.NaN,float.PositiveInfinity })
                Assert.That(state.AdvanceReload(dt), Is.Zero);
            Assert.That(state.MagazineRounds, Is.Zero);
        }
    }
}

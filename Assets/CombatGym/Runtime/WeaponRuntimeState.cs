using System;
using UnityEngine;
namespace Jimmy.Combat
{
    public enum PhysicalWeaponState { World, HeldActive, HeldStowed, Thrown }
    public enum WeaponActionKind { Pickup, Equip, Stow, Throw, Recover, Land, ReturnHome }

    public readonly struct WeaponActionEvent
    {
        public readonly Guid ActionId, InstanceId;
        public readonly WeaponActionKind Kind;
        public readonly PhysicalWeaponState From, To;
        public readonly Guid ActorId;
        public readonly double Time;
        public WeaponActionEvent(Guid instance, WeaponActionKind kind, PhysicalWeaponState from,
            PhysicalWeaponState to, Guid actor, double time)
        {
            ActionId = Guid.NewGuid(); InstanceId = instance; Kind = kind;
            From = from; To = to; ActorId = actor; Time = time;
        }
    }

    // One object per physical weapon. The definition is read-only shared tuning.
    public sealed class WeaponRuntimeState
    {
        public Guid InstanceId { get; } = Guid.NewGuid();
        public WeaponDefinition Definition { get; }
        public PhysicalWeaponState State { get; private set; } = PhysicalWeaponState.World;
        public Guid OwnerId { get; private set; }
        public Guid LastOwnerId { get; private set; }
        public bool WasHeld { get; private set; }
        public int MagazineRounds { get; private set; }
        public int ReserveRounds { get; private set; }
        public int ShotsFired { get; private set; }
        public double NextShotAt { get; private set; }
        public bool UsesUnlimitedAmmo => false;
        public bool IsReloading { get; private set; }
        public float ReloadDegrees { get; private set; }
        public bool BeginReload()
        {
            if (State != PhysicalWeaponState.HeldActive || IsReloading ||
                MagazineRounds >= Definition.magazineCapacity || Definition.flipSpeed <= 0) return false;
            ReloadDegrees = 0; IsReloading = true; return true;
        }
        public void CancelReload() { IsReloading = false; ReloadDegrees = 0; }
        public int AdvanceReload(float deltaTime)
        {
            if (!IsReloading || deltaTime <= 0 || float.IsNaN(deltaTime) || float.IsInfinity(deltaTime)) return 0;
            ReloadDegrees += Definition.flipSpeed * deltaTime;
            int loaded = 0, perFlip = Mathf.Max(1, Definition.roundsPerFlip);
            while (ReloadDegrees >= 360 && MagazineRounds < Definition.magazineCapacity)
            {
                ReloadDegrees -= 360;
                int added = Mathf.Min(perFlip, Definition.magazineCapacity - MagazineRounds);
                MagazineRounds += added; loaded += added;
            }
            if (MagazineRounds >= Definition.magazineCapacity) CancelReload();
            return loaded;
        }
        public WeaponRuntimeState(WeaponDefinition definition)
        {
            Definition = definition != null ? definition : throw new ArgumentNullException(nameof(definition));
            MagazineRounds = Mathf.Max(0, definition.magazineCapacity);
        }
        public bool SetAmmoSnapshot(int magazine, int reserve)
        {
            if (magazine < 0 || reserve < 0) return false;
            MagazineRounds = magazine; ReserveRounds = reserve; return true;
        }
        public bool CanFire(double now) => State == PhysicalWeaponState.HeldActive &&
            MagazineRounds > 0 && Finite(now) && now >= NextShotAt;
        public bool TryRecordShot(double now)
        {
            if (!CanFire(now)) return false;
            CancelReload();
            NextShotAt = now + Definition.shotInterval; ShotsFired++; MagazineRounds--; return true;
        }
        public bool TryTransition(WeaponActionKind action, Guid actor, double now, out WeaponActionEvent result)
        {
            result = default;
            if (!Finite(now)) return false;
            var next = State;
            switch (action)
            {
                case WeaponActionKind.Pickup:
                case WeaponActionKind.Recover:
                    if (actor == Guid.Empty || (State != PhysicalWeaponState.World && State != PhysicalWeaponState.Thrown) ||
                        (action == WeaponActionKind.Pickup && (WasHeld || State != PhysicalWeaponState.World)) ||
                        (action == WeaponActionKind.Recover && !WasHeld)) return false;
                    next = PhysicalWeaponState.HeldActive; break;
                case WeaponActionKind.Equip:
                    if (actor != OwnerId || actor == Guid.Empty || State != PhysicalWeaponState.HeldStowed) return false;
                    next = PhysicalWeaponState.HeldActive; break;
                case WeaponActionKind.Stow:
                    if (actor != OwnerId || actor == Guid.Empty || State != PhysicalWeaponState.HeldActive) return false;
                    next = PhysicalWeaponState.HeldStowed; break;
                case WeaponActionKind.Throw:
                    if (actor != OwnerId || actor == Guid.Empty || State != PhysicalWeaponState.HeldActive) return false;
                    next = PhysicalWeaponState.Thrown; break;
                case WeaponActionKind.Land:
                    if (actor != Guid.Empty || State != PhysicalWeaponState.Thrown) return false;
                    next = PhysicalWeaponState.World; break;
                case WeaponActionKind.ReturnHome:
                    if (actor != Guid.Empty || (State != PhysicalWeaponState.Thrown && State != PhysicalWeaponState.World)) return false;
                    next = PhysicalWeaponState.World; break;
                default: return false;
            }
            result = new WeaponActionEvent(InstanceId, action, State, next, actor, now);
            State = next;
            if (next != PhysicalWeaponState.HeldActive) CancelReload();
            if (next == PhysicalWeaponState.HeldActive || next == PhysicalWeaponState.HeldStowed)
            {
                OwnerId = LastOwnerId = actor; WasHeld = true;
            }
            else OwnerId = Guid.Empty;
            return true;
        }
        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0;
    }
}

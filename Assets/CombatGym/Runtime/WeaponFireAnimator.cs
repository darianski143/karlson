using System.Collections.Generic;
using UnityEngine;

namespace Jimmy.Combat
{
    // Optional ejection port of the visual prefab (implemented by Jimmy.Weapons.WeaponSockets).
    public interface IWeaponEjector { Transform Ejector { get; } }

    // Lives on each PhysicalWeapon: moves its slide / pump / barrel, ejects casings and plays mechanism clicks.
    // The movement of the whole gun is only computed here; ViewModelRig applies it, so reload and muzzle logic are untouched.
    [DefaultExecutionOrder(-10)]   // before ViewModelRig
    [DisallowMultipleComponent]
    public sealed class WeaponFireAnimator : MonoBehaviour
    {
        public WeaponFireState State { get; } = new WeaponFireState();
        public WeaponFireAnimation Animation => weapon != null && weapon.Runtime != null ? weapon.Runtime.Definition.fireAnimation : null;

        private struct Part { public Transform transform; public Vector3 rest; public int track; public Matrix4x4 toParent; }
        private readonly List<Part> parts = new List<Part>();
        private WeaponFireAnimation bound;
        private PhysicalWeapon weapon;
        private Transform ejector, owner;
        private CombatFeedback feedback;
        private Vector3 ownerVelocity;

        public void Bind(PhysicalWeapon target) => weapon = target;

        public void Fire(GameObject shooter, CombatFeedback sounds, Vector3 shooterVelocity)
        {
            var animation = Animation;
            if (animation == null) return;
            owner = shooter != null ? shooter.transform : null; feedback = sounds; ownerVelocity = shooterVelocity;
            State.Fire(animation);
        }

        private void LateUpdate()
        {
            var animation = Animation;
            if (animation == null) return;
            if (bound != animation) BindParts(animation);
            float previous = State.Step(animation, UnityEngine.Time.deltaTime, weapon.Runtime.MagazineRounds <= 0);
            float now = State.Time;
            foreach (var part in parts)
                if (part.transform != null)
                    part.transform.localPosition = part.rest +
                        part.toParent.MultiplyVector(animation.parts[part.track].travel * State.PartValues[part.track]);
            if (float.IsInfinity(now) || !weapon.IsOwned) return;
            if (feedback != null)
                foreach (float click in animation.clicks)
                    if (Crossed(click, previous, now)) feedback.Chambered(weapon.Runtime.Definition);
            if (animation.ejectCasing && ejector != null && Crossed(animation.ejectTime, previous, now)) WeaponCasings.Eject(animation, ejector, transform, owner, ownerVelocity);
        }

        private static bool Crossed(float at, float previous, float now) => now >= at && (previous < at || (at <= 0f && previous <= 0f));

        private void BindParts(WeaponFireAnimation animation)
        {
            foreach (var part in parts) if (part.transform != null) part.transform.localPosition = part.rest;
            parts.Clear(); bound = animation;
            var socket = GetComponentInChildren<IWeaponEjector>(true);
            ejector = socket != null ? socket.Ejector : null;
            foreach (var child in GetComponentsInChildren<Transform>(true))
            {
                if (child == transform) continue;
                int track = TrackFor(animation, child.name);
                if (track < 0) continue;
                parts.Add(new Part
                {
                    transform = child, rest = child.localPosition, track = track,
                    // Weapon metres -> this part's parent space (imported models are rotated and scaled).
                    toParent = child.parent.worldToLocalMatrix * transform.localToWorldMatrix,
                });
            }
        }

        public static int TrackFor(WeaponFireAnimation animation, string name)
        {
            for (int i = 0; i < animation.parts.Length; i++)
                foreach (var prefix in animation.parts[i].parts)
                    if (!string.IsNullOrEmpty(prefix) && name.StartsWith(prefix, System.StringComparison.Ordinal)) return i;
            return -1;
        }
    }
}

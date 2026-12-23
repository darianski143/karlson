using Jimmy.Combat;
using UnityEngine;

namespace Jimmy.Weapons
{
    // Root of a Weapon_* prefab. Frame: +Z = muzzle direction, +Y = up, origin = centre of the physical box
    // (PhysicalWeapon's BoxCollider is centred on the origin with size WeaponDefinition.bodySize).
    // GripPoint is the hand / trigger-guard point: its local position is WeaponDefinition.triggerGuardPivot,
    // the pivot of the Gun Flip Reload rotation around local X.
    [DisallowMultipleComponent]
    public sealed class WeaponSockets : MonoBehaviour, IWeaponMuzzle, IWeaponEjector
    {
        public Transform muzzle;
        public Transform eject;
        public Transform grip;
        [Tooltip("While this weapon is the visible held weapon, CombatFeedback's muzzle flash is moved to the muzzle.")]
        public bool driveMuzzleFlash = true;
        [Tooltip("Asset the prefab was generated from (model path or 'procedural'); used by the builder to detect a new model.")]
        public string sourceModel;

        Transform IWeaponMuzzle.Muzzle => muzzle;
        Transform IWeaponEjector.Ejector => eject;

        private Renderer[] renderers;
        private CombatFeedback feedback;
        private bool searched;

        public Vector3 MuzzlePosition => muzzle != null ? muzzle.position : transform.position;
        public Vector3 MuzzleForward => muzzle != null ? muzzle.forward : transform.forward;

        // Visible + parented under a player = the active held weapon (stowed weapons have their renderers disabled).
        public bool IsHeldAndVisible
        {
            get
            {
                if (renderers == null) renderers = GetComponentsInChildren<Renderer>(true);
                if (!searched) { feedback = GetComponentInParent<CombatFeedback>(); searched = true; }
                if (feedback == null) return false;
                foreach (var r in renderers) if (r != null && r.enabled) return true;
                return false;
            }
        }

        private void OnTransformParentChanged() => searched = false;   // picked up, thrown, re-parented

        private void LateUpdate()
        {
            if (!driveMuzzleFlash || muzzle == null || !IsHeldAndVisible || feedback.muzzleFlash == null) return;
            feedback.muzzleFlash.transform.SetPositionAndRotation(muzzle.position, muzzle.rotation);
        }

        private void OnDrawGizmosSelected()
        {
            Draw(muzzle, new Color(1f, 0.3f, 0.1f), 0.015f, true);
            Draw(eject, new Color(1f, 0.85f, 0.1f), 0.012f, false);
            Draw(grip, new Color(0.1f, 0.9f, 1f), 0.015f, false);
        }

        private static void Draw(Transform t, Color color, float radius, bool ray)
        {
            if (t == null) return;
            Gizmos.color = color;
            Gizmos.DrawWireSphere(t.position, radius);
            if (ray) Gizmos.DrawRay(t.position, t.forward * 0.15f);
        }
    }
}

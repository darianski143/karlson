using UnityEngine;
namespace Jimmy.Combat
{
    [RequireComponent(typeof(Collider))]
    public sealed class WeaponPickup : MonoBehaviour
    {
        public WeaponDefinition weapon;
        public PhysicalWeapon physicalWeapon;
        public bool Collected => physicalWeapon != null && physicalWeapon.IsOwned;
        private void Start() => EnsurePhysical();
        public PhysicalWeapon EnsurePhysical()
        {
            if (physicalWeapon != null) return physicalWeapon;
            if (weapon == null) return null;
            var settings = Resources.Load<PhysicalWeaponSettings>("PhysicalPistolPilot");
            if (settings == null) return null;
            var position = transform.position; var rotation = transform.rotation;
            physicalWeapon = GetComponent<PhysicalWeapon>() ?? gameObject.AddComponent<PhysicalWeapon>();
            physicalWeapon.Initialize(settings, weapon);
            physicalWeapon.Body.position = position; physicalWeapon.Body.rotation = rotation;
            // Old scene markers used trigger colliders; the physical instance uses a solid box.
            foreach (var collider in GetComponents<Collider>())
                if (collider != physicalWeapon.Solid) collider.enabled = false;
            physicalWeapon.Solid.isTrigger = false;
            return physicalWeapon;
        }
        public bool Collect(PlayerCombat player) => Collect(player, Time.time);
        public bool Collect(PlayerCombat player, float now)
        {
            if (player == null || Collected) return false;
            player.Initialize();
            var instance = EnsurePhysical();
            return instance != null && player.PhysicalPilot != null && instance.TryPickup(player.PhysicalPilot, now);
        }
    }
}

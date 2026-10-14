using UnityEngine;
using UnityEngine.InputSystem;
namespace Jimmy.Combat
{
    [CreateAssetMenu(menuName = "Jimmy/Combat/Physical Pistol Pilot")]
    public sealed class PhysicalWeaponSettings : ScriptableObject
    {
        public WeaponDefinition pistol;
        public Material material;
        [Min(0)] public float minimumImpactSpeed = 3;
        [Min(0)] public float damagePerSpeed = 3;
        [Min(0)] public float maximumImpactDamage = 100;
        [Min(0)] public float impulsePerSpeed = 0.4f;
        [Min(0)] public float maximumImpactImpulse = 12;
        [Min(0)] public float hitStopDuration = 0.04f;
        [Range(0.001f, 1)] public float hitStopScale = 0.05f;
        public Vector3 homePosition = new Vector3(-8, 0.6f, -6);
        public Vector3 colliderSize = new Vector3(0.22f, 0.45f, 0.6f);
        public Vector3 heldPosition = new Vector3(0.3f, -0.25f, 0.6f);
        public Vector3 heldEuler = Vector3.zero;
        [Min(0.1f)] public float mass = 1;
        [Min(0.1f)] public float pickupRange = 3;
        [Min(0)] public float throwSpeed = 18;
        [Min(0)] public float throwSpin = 6;
        [Min(0)] public float throwSpawnDistance = 0.8f;
        [Min(0.01f)] public float collisionSkin = 0.02f;
        [Min(0)] public float pickupLockSeconds = 0.4f;
        [Min(0)] public float ownerCollisionGrace = 0.3f;
        public float rescueBelowY = -10;
        [Min(1)] public float rescueHorizontalRange = 250;
        public Key pilotOrRecallKey = Key.F4;
        public Key pickupKey = Key.E;
        public Key throwKey = Key.G;
        public Key stowKey = Key.H;
    }
}

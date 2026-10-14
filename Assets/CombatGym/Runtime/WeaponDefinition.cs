using UnityEngine;
namespace Jimmy.Combat
{
    [CreateAssetMenu(menuName = "Jimmy/Combat/Weapon")]
    public sealed class WeaponDefinition : ScriptableObject
    {
        [Min(0)] public int magazineCapacity = 6;
        [Header("Physical model and flip reload")]
        public GameObject viewModelPrefab;
        public Vector3 bodySize = new Vector3(0.22f, 0.45f, 0.6f);
        public Vector3 triggerGuardPivot = new Vector3(0, -0.1f, -0.1f);
        [Min(1)] public float flipSpeed = 720f;
        [Min(1)] public float flipReturnSpeed = 24f;
        public AudioClip chamberClip;
        [Range(0, 1)] public float chamberVolume = 0.2f;
        public WeaponKind kind;
        public string displayName = "Pistol";
        [Min(0)] public float damage = 40;
        [Min(0.01f)] public float shotInterval = 0.3f;
        [Min(0.1f)] public float range = 100;
        [Range(1, 32)] public int pellets = 1;
        [Range(0, 30)] public float spreadDegrees;
        [Min(0)] public float targetImpulse = 3;
        [Min(0)] public float playerRecoil = 0.25f;
        [Min(0)] public float viewKick = 0.8f;
        [Header("Grenade")]
        [Min(0.1f)] public float projectileSpeed = 20;
        [Min(0)] public float inheritVelocity = 0.6f;
        [Min(0)] public float projectileGravity = 20;
        [Min(0.01f)] public float projectileRadius = 0.15f;
        [Min(0.01f)] public float spawnDistance = 0.6f;
        [Min(0.01f)] public float fuse = 1.3f;
        [Min(0)] public float armingDelay = 0.08f;
        public bool explodeOnImpact;
        public ExplosionSettings explosion;
        public Material projectileMaterial;
        public LayerMask hitMask = ~0;
    }
}

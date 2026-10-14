using System;
using System.Collections.Generic;
using System.Linq;
using Jimmy.Movement;
using UnityEngine;
namespace Jimmy.Combat
{
    // Retained component name for serialized compatibility; now manages every physical weapon.
    public sealed class PhysicalPistolPilot : MonoBehaviour
    {
        public Guid OwnerId { get; } = Guid.NewGuid();
        public const string GymScenePath = "Assets/MovementGym/Scenes/MovementGym.unity";
        public PhysicalWeaponSettings Settings { get; private set; }
        public PhysicalWeapon Weapon { get; private set; }
        public PhysicalWeapon InventoryWeapon => Weapon != null && Weapon.IsHeldBy(this) ? Weapon : null;
        public PlayerCombat Combat { get; private set; }
        public RigidbodyMotor Motor { get; private set; }
        public FpsInputView View { get; private set; }
        public bool Running => initialized;
        public string LastAction { get; private set; } = "World";
        private readonly List<PhysicalWeapon> weapons = new List<PhysicalWeapon>();
        private bool initialized, initializing;
        public static bool SupportsScene(string path) => !string.IsNullOrEmpty(path);
        private bool EnsureReferences()
        {
            Combat = GetComponent<PlayerCombat>(); Motor = GetComponent<RigidbodyMotor>(); View = GetComponent<FpsInputView>();
            if (Settings == null) Settings = Resources.Load<PhysicalWeaponSettings>("PhysicalPistolPilot");
            return Combat != null && Motor != null && View != null && View.playerCamera != null && Settings != null;
        }
        public bool StartPilot(PhysicalWeaponSettings configuration = null)
        {
            if (configuration != null && !initialized) Settings = configuration;
            return InitializeLoadout();
        }
        public bool InitializeLoadout()
        {
            if (initialized || initializing || !EnsureReferences() || Combat.tuning == null ||
                Combat.tuning.weapons == null || Combat.tuning.weapons.Length == 0) return false;
            initializing = true;
            Combat.BindPhysicalPilot(this);
            initialized = true;
            for (int i = 0; i < Combat.tuning.weapons.Length; i++)
                if ((i == 0 || Combat.tuning.unlockAll) && Combat.tuning.weapons[i] != null)
                {
                    var instance = Create(Combat.tuning.weapons[i], i);
                    instance.TryPickup(this, Time.time);
                }
            Equip(Combat.tuning.weapons[0], Time.time);
            initializing = false;
            return true;
        }
        private PhysicalWeapon Create(WeaponDefinition definition, int slot)
        {
            var obj = new GameObject("Physical " + definition.displayName);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(obj, gameObject.scene);
            obj.AddComponent<Rigidbody>(); obj.AddComponent<BoxCollider>();
            GameObject template = definition.viewModelPrefab;
            if (template == null && Combat.weaponModels != null && slot >= 0 && slot < Combat.weaponModels.Length)
                template = Combat.weaponModels[slot];
            GameObject visual;
            if (template != null) visual = Instantiate(template, obj.transform, false);
            else
            {
                visual = GameObject.CreatePrimitive(PrimitiveType.Cube); visual.transform.SetParent(obj.transform, false);
                visual.transform.localScale = definition.bodySize;
                visual.GetComponent<Renderer>().sharedMaterial = Settings.material;
            }
            visual.transform.localPosition = Vector3.zero; visual.transform.localRotation = Quaternion.identity;
            foreach (var collider in visual.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            visual.SetActive(true);
            var instance = obj.AddComponent<PhysicalWeapon>(); instance.Initialize(Settings, definition);
            return instance;
        }
        internal bool Accepts(PhysicalWeapon instance) => EnsureReferences() && instance != null &&
            Combat.tuning != null && Combat.tuning.weapons != null && Combat.tuning.weapons.Contains(instance.Runtime.Definition) &&
            !weapons.Any(w => w != null && w.IsDispatching);
        internal void Adopt(PhysicalWeapon instance)
        {
            if (InventoryWeapon != null && Weapon != instance) Weapon.SetActiveHeld(this, false, Time.time);
            if (!weapons.Contains(instance)) { weapons.Add(instance); instance.ActionCommitted += OnAction; }
            Weapon = instance;
        }
        private void OnAction(WeaponActionEvent action) => LastAction = action.Kind.ToString();
        public bool Equip(WeaponDefinition definition, float now)
        {
            if (weapons.Any(w => w != null && w.IsDispatching)) return false;
            var candidate = weapons.LastOrDefault(w => w != null && w.IsHeldBy(this) && w.Runtime.Definition == definition);
            if (candidate == null) return false;
            Adopt(candidate); return candidate.SetActiveHeld(this, true, now);
        }
        // Compatibility API: callers may only select an existing owned instance.
        public bool CanEquip(WeaponDefinition definition) => weapons.Any(w => w != null && w.IsHeldBy(this) && w.Runtime.Definition == definition) &&
            !weapons.Any(w => w != null && w.IsDispatching);
        public void Equipped(WeaponDefinition definition) => Equip(definition, Time.time);
        public bool CanFire(WeaponDefinition definition, float now) => InventoryWeapon != null &&
            !Weapon.IsDispatching && Weapon.Runtime.Definition == definition && Weapon.Runtime.CanFire(now);
        public void RecordShot(WeaponDefinition definition, float now)
        { if (CanFire(definition, now)) Weapon.Runtime.TryRecordShot(now); }
        public bool TryPickup(float now)
        {
            if (!EnsureReferences()) return false;
            var origin = View.playerCamera.transform.position;
            foreach (var pickup in UnityEngine.Object.FindObjectsByType<WeaponPickup>(FindObjectsSortMode.None)
                .OrderBy(p => (p.transform.position - origin).sqrMagnitude))
            {
                var instance = pickup.EnsurePhysical();
                if (instance == null || !instance.CanRecover(now)) continue;
                var delta = instance.Body.position - origin;
                if (delta.magnitude > Settings.pickupRange) continue;
                if (CombatQueries.Raycast(new Ray(origin, delta.normalized), delta.magnitude + Settings.collisionSkin,
                    ~0, transform, out var hit) && hit.collider != instance.Solid) continue;
                if (pickup.Collect(Combat, now)) return true;
            }
            return false;
        }
        public bool TryThrow(float now)
        {
            if (InventoryWeapon == null) return false;
            Weapon.CancelReload(); return Weapon.TryThrow(this, now);
        }
        public bool ToggleStow(float now) => InventoryWeapon != null &&
            Weapon.SetActiveHeld(this, Weapon.Runtime.State == PhysicalWeaponState.HeldStowed, now);
        private void OnDestroy()
        {
            foreach (var instance in weapons)
                if (instance != null)
                {
                    instance.ActionCommitted -= OnAction;
                    if (instance.IsHeldBy(this))
                    {
                        if (Application.isPlaying) Destroy(instance.gameObject);
                        else DestroyImmediate(instance.gameObject);
                    }
                }
        }
    }
}

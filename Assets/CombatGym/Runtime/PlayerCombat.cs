using System;
using Jimmy.Movement;
using UnityEngine;
using UnityEngine.InputSystem;
namespace Jimmy.Combat
{
    [DefaultExecutionOrder(20)]
    [RequireComponent(typeof(RigidbodyMotor), typeof(FpsInputView))]
    public sealed class PlayerCombat : MonoBehaviour
    {
        public CombatTuning tuning;
        // Existing serialized models are templates only; never equipped independently.
        public GameObject[] weaponModels;
        public CombatFeedback feedback;
        public PhysicalPistolPilot PhysicalPilot { get; private set; }
        public PhysicalWeapon EquippedInstance => PhysicalPilot != null ? PhysicalPilot.InventoryWeapon : null;
        public WeaponDefinition Equipped => EquippedInstance != null ? EquippedInstance.Runtime.Definition : null;
        public int EquippedAmmo => EquippedInstance != null ? EquippedInstance.Runtime.MagazineRounds : 0;
        public bool IsReloading => EquippedInstance != null && EquippedInstance.IsReloading;
        public int ShotsFired { get; private set; }
        public int LastPelletHits { get; private set; }
        public int DryFireCount { get; private set; }
        private float nextShotAt;
        private FpsInputView view;
        private RigidbodyMotor motor;
        private InputAction attack, next, previous;
        internal void BindPhysicalPilot(PhysicalPistolPilot pilot) { PhysicalPilot = pilot; RefreshWeaponModels(); }
        private void Awake() => Initialize();
        private void Start() => Initialize();
        private void OnEnable() => Initialize();
        public void Initialize()
        {
            if (motor == null) motor = GetComponent<RigidbodyMotor>();
            if (view == null) view = GetComponent<FpsInputView>();
            if (view != null && view.ActiveActions != null)
            {
                attack = view.ActiveActions.FindAction("Player/Attack");
                next = view.ActiveActions.FindAction("Player/Next");
                previous = view.ActiveActions.FindAction("Player/Previous");
            }
            if (tuning == null || tuning.weapons == null || tuning.weapons.Length == 0) return;
            if (PhysicalPilot == null) PhysicalPilot = GetComponent<PhysicalPistolPilot>() ?? gameObject.AddComponent<PhysicalPistolPilot>();
            PhysicalPilot.InitializeLoadout();
            var score = GetComponent<CombatScoreDirector>() ?? gameObject.AddComponent<CombatScoreDirector>();
            score.settings = tuning;
            RefreshWeaponModels();
        }
        internal void RefreshWeaponModels()
        {
            if (weaponModels == null) return;
            foreach (var model in weaponModels) if (model != null && model.activeSelf) model.SetActive(false);
        }
        public bool Equip(int slot)
        {
            Initialize();
            return tuning != null && tuning.weapons != null && slot >= 0 && slot < tuning.weapons.Length &&
                PhysicalPilot != null && PhysicalPilot.Equip(tuning.weapons[slot], Time.time);
        }
        public bool Pickup(WeaponDefinition definition)
        {
            Initialize();
            return definition != null && PhysicalPilot != null && PhysicalPilot.Equip(definition, Time.time);
        }
        private void Cycle(int direction)
        {
            int index = Array.IndexOf(tuning.weapons, Equipped);
            for (int offset = 1; offset <= tuning.weapons.Length; offset++)
                if (Equip((index + direction * offset + tuning.weapons.Length * 2) % tuning.weapons.Length)) return;
        }
        public bool BeginReload()
        {
            Initialize();
            if (TryGetComponent<CombatHealth>(out var health) && health.IsDead) return false;
            return EquippedInstance != null && EquippedInstance.BeginReload();
        }
        public bool TryThrow(float now)
        {
            Initialize();
            if (TryGetComponent<CombatHealth>(out var health) && health.IsDead) return false;
            return PhysicalPilot != null && PhysicalPilot.TryThrow(now);
        }
        private void Update()
        {
            Initialize();
            var keys = Keyboard.current;
            bool reloadPressed = keys != null && keys.rKey.wasPressedThisFrame;
            if (reloadPressed)
                Debug.Log("[PlayerCombat] Tasta R apasata. Ammo: " + EquippedAmmo + "/" + (Equipped != null ? Equipped.magazineCapacity : 0), this);
            if (view == null || view.playerCamera == null || !view.InputCaptured || !view.enabled)
            {
                if (reloadPressed) Debug.Log("[PlayerCombat] Reload ignorat: controlul FPS nu este activ/capturat.", this);
                return;
            }
            if (TryGetComponent<CombatHealth>(out var health) && health.IsDead)
            { EquippedInstance?.CancelReload(); return; }
            if (next?.WasPressedThisFrame() == true) Cycle(1);
            if (previous?.WasPressedThisFrame() == true) Cycle(-1);
            if (keys?.digit1Key.wasPressedThisFrame == true) Equip(0);
            if (keys?.digit2Key.wasPressedThisFrame == true) Equip(1);
            if (keys?.digit3Key.wasPressedThisFrame == true) Equip(2);
            if (keys?.digit4Key.wasPressedThisFrame == true) Equip(3);
            if (PhysicalPilot != null && PhysicalPilot.Settings != null)
            {
                if (keys?[PhysicalPilot.Settings.pickupKey].wasPressedThisFrame == true) PhysicalPilot.TryPickup(Time.time);
                if (keys?[PhysicalPilot.Settings.throwKey].wasPressedThisFrame == true) { TryThrow(Time.time); return; }
                if (keys?[PhysicalPilot.Settings.stowKey].wasPressedThisFrame == true) PhysicalPilot.ToggleStow(Time.time);
            }
            bool held = Equipped != null && Equipped.automatic && attack?.IsPressed() == true;
            if (attack?.WasPressedThisFrame() == true || held)
                TryFire(new Ray(view.playerCamera.transform.position, view.playerCamera.transform.forward), Time.time);
            else if (reloadPressed)
            {
                if (Equipped != null && EquippedAmmo >= Equipped.magazineCapacity)
                    Debug.Log("[PlayerCombat] Incarcator plin.", this);
                else if (!BeginReload())
                    Debug.Log("[PlayerCombat] Reload indisponibil: arma lipseste, este ascunsa sau reincarca deja.", this);
            }
        }
        public bool TryFire(Ray aim, float now)
        {
            Initialize();
            var instance = EquippedInstance;
            if (instance == null || instance.IsDispatching || instance.Runtime.State != PhysicalWeaponState.HeldActive ||
                motor == null || float.IsNaN(now) || float.IsInfinity(now) ||
                (TryGetComponent<CombatHealth>(out var health) && health.IsDead)) return false;
            if (EquippedAmmo > 0) instance.CancelReload();
            if (now < nextShotAt) return false;
            var weapon = instance.Runtime.Definition;
            if (EquippedAmmo <= 0)
            {
                nextShotAt = now + weapon.shotInterval;
                DryFireCount++; feedback?.Empty(); return false;
            }
            if (!instance.Runtime.TryRecordShot(now)) return false;
            nextShotAt = now + weapon.shotInterval; ShotsFired++;
            if (weapon.kind == WeaponKind.GrenadeLauncher)
            {
                GrenadeProjectile.Spawn(weapon, aim, gameObject, motor.Velocity);
                LastPelletHits = 0;
            }
            else
            {
                var report = WeaponPhysics.Hitscan(weapon, aim, gameObject, instance.MuzzlePosition);
                LastPelletHits = report.DamageHits;
                if (report.DamageHits > 0) ConfirmHit();
            }
            motor.AddVelocityChange(-aim.direction.normalized * weapon.playerRecoil);
            feedback?.Fired(weapon.viewKick);
            var bullets = CombatEffects.Instance != null ? CombatEffects.Instance.Bullets : null;
            if (bullets != null)
                bullets.Muzzle(instance, weapon.fireAnimation != null ? weapon.fireAnimation.flashSize : 1f,
                    weapon.fireAnimation != null ? weapon.fireAnimation.smoke : 1f);
            if (instance.FireAnimator != null) instance.FireAnimator.Fire(gameObject, feedback, motor.Velocity);
            if (weapon.kind == WeaponKind.Shotgun && -aim.direction.y * weapon.playerRecoil > 0)
                TimeDirector.Moment(CombatMoment.Boost, motor.Velocity.magnitude + weapon.playerRecoil);
            return true;
        }
        private void OnDisable() => EquippedInstance?.CancelReload();
        public void ConfirmHit()
        {
            feedback?.Hit();
            if (motor == null) motor = GetComponent<RigidbodyMotor>();
            if (motor != null && tuning != null && motor.Velocity.magnitude >= tuning.spectacleSpeed)
                TimeDirector.Moment(CombatMoment.TraversalHit, motor.Velocity.magnitude);
        }
    }
}

# Physical weapons and Gun Flip Reload — 2026-10-14

All player weapons now use the same PhysicalWeapon / WeaponPickup / WeaponPhysics pipeline in every scene containing PlayerCombat. PhysicalPistolPilot retains its class name for compatibility but is now the inventory manager, with no F4 activation. Existing serialized weaponModels are visual templates only and are disabled. Existing world WeaponPickup markers become dynamic physical instances automatically; they are collected with E instead of trigger overlap.

The starting loadout follows CombatTuning: first weapon, plus other weapons if unlockAll. Selecting a slot only equips an owned physical instance; it never creates a replacement for a thrown/lost gun. Picking up another weapon stows the current instance. Ammo belongs to each instance and survives every ownership transition.

Controls:
- LMB / existing Attack action: fire.
- R: start continuous flip reload until full.
- G: throw; E: collect/recover; H: stow/equip; 1/2/3 or Next/Previous: owned weapons.
- T: reset in Movement Gym or restart in Relay. Gamepad Start still restarts. R was previously bound to reset/restart and is now reserved for reload.

WeaponDefinition tuning:
- magazineCapacity, default 6.
- flipSpeed, default 720 degrees per game-time second.
- flipReturnSpeed, default 24: exponential return to neutral after finishing/cancellation.
- triggerGuardPivot: local pivot used to rotate the whole held model around the trigger guard.
- chamberClip / chamberVolume: per-round sound, with generated mechanism click if no clip is assigned.
- viewModelPrefab and bodySize: optional model template and physical box dimensions.

WeaponRuntimeState records reload angle and ammo. Every complete 360 degrees adds exactly one round and emits PhysicalWeapon.RoundChambered. Fractional turns never award ammo; cancellation discards their progress. Large frame steps account for multiple completed turns and clamp at capacity. Time.deltaTime keeps the animation consistent with slow-motion and pauses.

Fire with ammo cancels reload immediately and attempts the shot under the existing cooldown; visual pose returns rapidly with Slerp/Lerp. Empty fire leaves reload running. Throw cancels reload even if launch clearance rejects the throw, preserving chambered rounds. Stow, death/component disable, and loss of held state cancel reload. First-solid-impact damage, knockback, hit-stop, launch clearance, owner collision grace and inherited player velocity remain active for every weapon type.

Validation: Unity headless EditMode suite includes tests that enter PlayMode for real physics/input. Reports are copied to the main project's Logs directory. localhost:8080/logs currently returns {} because the user bridge only implements /hierarchy; use the Unity log for compile diagnostics.

Manual playtest: check each weapon silhouette/pivot, speed of the flip, chamber volume and rapid fire/throw interruptions; recover a partly loaded thrown gun and confirm retained ammo. Check E pickups and T restart in both Movement Gym and Relay Breach. The placeholder greybox models may need per-weapon triggerGuardPivot/viewModelPrefab art tuning.

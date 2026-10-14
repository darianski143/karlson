# Physical Impact, Hit-Stop & Ammo Loop — 2026-10-14

Changes are applied directly in D:/Work/Jimmy_Unity/JIMMY. Existing launch clearance, owner collision grace, inherited player velocity and spin are preserved.

## Physical impact
PhysicalWeapon records Rigidbody velocity in FixedUpdate, before the physics solver changes it. The initial launch velocity is also recorded. The first solid contact changes Thrown to World and clears IsDangerous before damage/events; subsequent bounces cannot damage again. Pickup and recall also clear it.
WeaponPhysics resolves CombatHealth through parent objects (including CombatEnemy's required health), computes speed-based damage, and applies ForceMode.Impulse at the struck collider's contact point using its attached Rigidbody. Enemy kinematic bodies become dynamic for knockback. Successful damage triggers hit confirmation and hit-stop.
The same object has a WeaponPickup component and remains recoverable through E; no replacement weapon or ammo reset is created. Physical pickups do not auto-collect on overlap.

PhysicalWeaponSettings exposes minimumImpactSpeed (3), damagePerSpeed (3), maximumImpactDamage (100), impulsePerSpeed (0.4), maximumImpactImpulse (12), hitStopDuration (0.04 realtime seconds), hitStopScale (0.05). Duration 0 disables impact freeze. Impulse is momentum, so heavier targets move less.

## Clock and ammunition
TimeDirector.TriggerHitStop uses WaitForSecondsRealtime. Overlapping requests extend the deadline and keep the stronger freeze. Slow-motion retains its own realtime deadline, including if it expires during hit-stop. Disable/destroy/Restore restores the captured timeScale and fixedDeltaTime.
WeaponDefinition.magazineCapacity defaults to 6. Physical weapon ammo belongs to WeaponRuntimeState, decreases once per accepted shot, and survives stow/equip/throw/landing/recovery/recall. No reload action or ammo refill is introduced.
PlayerCombat also applies finite per-definition ammo to the existing nonphysical loadout. Switching or collecting an already-owned definition does not refill it. This shared behavior also applies to CombatGym/Relay; their scenes/assets are unchanged.
Empty shots produce no projectile, recoil or shot increment. CombatFeedback shows an empty hint and plays a short procedural click, or CombatTuning.emptyClick if assigned. Volume and visual duration are configurable; volume 0 mutes it. HUD shows remaining ammo.

## Verification and manual playtest
Headless Unity tests run in the synchronized validation checkout because the main editor remains open. Results are copied to the main project's Logs directory.
The requested localhost:8080/logs endpoint returns {}: the user's existing bridge implements /hierarchy only. It is not proof of a clean console. Compiler verification uses Unity headless logs and the main Logs/Editor.log instead.

Manual checks in Movement Gym: F4 activates the pilot; E picks up; shoot 6 times and verify the seventh clicks; G throws the empty weapon; E recovers it still empty. Throw into an enemy at different movement speeds; assess damage, knockback, 40ms impact feel and spin. Bounce off a wall before hitting an enemy: no damage after that first contact. Verify readability/audio volume and overlap with contextual slow-motion. Tune ScriptableObjects for desired feel.

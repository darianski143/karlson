# 0.2 increment — physical pistol pilot

Based on alpha 0.1 commit `42f2f55`. Main project: `D:/Work/Jimmy_Unity/JIMMY`. This increment is deliberately limited to a pistol pilot in Movement Gym. No scene or prefab must be resaved to enable it. No commit is made.

## Architecture

- `WeaponDefinition` remains shared, unchanged tuning.
- `WeaponRuntimeState` is a separate object for each weapon: GUID identity, owner/last owner GUIDs, explicit World/HeldActive/HeldStowed/Thrown state, ammo snapshot, shot count and next allowed shot time. Ammo snapshot edits do not change the ScriptableObject. Training fire remains unlimited; no ammo consumption or reload system is introduced.
- Validated actions are Pickup, Equip, Stow, Throw, Recover, Land and ReturnHome. Every successful transition produces a unique action ID with instance ID, actor, old/new state and simulation timestamp. Invalid transitions produce no ID. These IDs are local runtime identities, not persistent save or networking IDs.
- `PhysicalWeapon` projects that state onto one Rigidbody/collider and one visual. Held states disable world collision and make the body kinematic; stowed also hides the model. Throw clears ownership and enables world physics; recovery reuses the same body and identity.
- `ActionCommitted` is an event on that weapon instance, published after ownership/presentation/physics changes are complete. It has no static gameplay event bus. Reentrant state-changing requests through gameplay APIs are rejected while observers execute. Scene destruction removes the weapon and its listeners.
- `PhysicalPistolPilot` installs only for the exact Movement Gym path via Unity's scene lifecycle callbacks. The callback registration is idempotent and holds no player, weapon or event history. Relay Breach gets no pilot component. F4 explicitly starts the pilot; alpha behavior remains until activation.
- `PlayerCombat` retains its existing public APIs. Its optional pilot binding gates pistol equip/fire, stows the physical pistol when another weapon is selected, and suppresses the original pistol model. Both the existing player cooldown and the weapon-instance cooldown survive equip/throw/recovery. Existing non-pilot behavior remains unchanged.

The same weapon reference may be tracked while it is in the world, but `InventoryWeapon` returns it only while its runtime owner is this carrier. Tracking is not inventory ownership. Repeated F4 activation never spawns a second pistol.

## Safety and tuning

`Assets/CombatGym/Resources/PhysicalPistolPilot.asset` holds pickup radius, throw speed/spin/spawn distance, mass, collider dimensions, held pose, pickup lock, owner-collision grace, rescue bounds, home point and keys. It references the existing pistol definition and steel material.

Throw inherits the full current player velocity and does not write or clear player motion. Its spawn sweep checks nearby world geometry. For 0.4 seconds after throwing, recovery is blocked; there is no automatic pickup. Owner collisions are ignored for at least 0.3 seconds and remain ignored while the two bodies overlap, then are restored. World collision remains enabled.

A pistol below the rescue height or outside the configured horizontal extent returns to its home point. F4 also recalls an unowned pistol to that point after the pickup guard expires, covering inaccessible ledges or geometry traps. Recall preserves the original instance, ammo snapshot and cooldown; it does not equip or duplicate it. A held/stowed pistol cannot be recalled.

R retains Movement Gym's existing player-position reset; it does not mint another pistol or clear its cooldown. Use F4 if the dropped pistol is elsewhere. Exiting/re-entering Play or reloading the entire scene creates a fresh pilot session and identity.

## Manual playtest (5–10 minutes)

1. Open `Assets/MovementGym/Scenes/MovementGym.unity`, press Play, click to capture the cursor. Before F4, check that the alpha pistol still fires and movement works.
2. Press **F4**. The original held pistol disappears and one physical pistol appears slightly right and ahead of spawn, at **(-8, 0.6, -6)**. Step closer and press **E** (within 3 m with clear line of sight). Confirm HeldActive and one visible pistol.
3. Fire with **LMB**. Tap **H** to stow: pistol disappears and cannot fire or throw. H or **1** equips it again. Fire rapidly around these switches; there should be no extra shot from a cooldown reset.
4. Run/jump forward and press **G**. The pistol should inherit forward momentum while the player's trajectory continues. Confirm Thrown, then World after impact. E immediately after throwing must not recover it. Walk close and press E after the brief guard; confirm the same pistol returns.
5. Repeat near a wall, looking down, while crouched and during a slide. Check for clipping, owner collision kicks and a pistol simultaneously held and lying on the floor. Try E with a wall between player and pistol: it must fail.
6. Throw away from the deck and wait for rescue, or press F4 after the short guard to return it to the home point. Recover it there. Repeat F4: there must still be only one physical pistol.
7. Carry it to the combat area, collect/equip a shotgun, then press **1**. The pistol should be stowed while the shotgun is selected and return when selected again. No physical shotgun/grenade behavior is added.
8. Press R once with the pistol held and once with it thrown. Then exit and re-enter Play: alpha behavior should return until F4, with no leftover world pistol. Open Relay Breach and check that no physical-pilot HUD or weapon appears.

During testing watch Console for errors and report: awkward pickup radius, wall-contact behavior, readability of the prototype pistol, and whether the throw feels consistent at the target framerate. Automated physics tests do not establish that these interactions feel good.

## Scope limits

No scoring, combo system, thrown-weapon damage, enemy weapon ownership, ammo/reload enforcement, final animation, audio or polish. The pistol is a simple runtime greybox. New pilot controls are keyboard-only and configurable; the original controller firing/equip bindings remain. F4 recall is a testing/recovery aid, not a finalized game mechanic.

## Exact authored file list

Existing file modified:
- `Assets/CombatGym/Runtime/PlayerCombat.cs`

New sources (each with a corresponding `.meta`):
- `Assets/CombatGym/Runtime/WeaponRuntimeState.cs`
- `Assets/CombatGym/Runtime/PhysicalWeaponSettings.cs`
- `Assets/CombatGym/Runtime/PhysicalWeapon.cs`
- `Assets/CombatGym/Runtime/PhysicalPistolPilot.cs`
- `Assets/CombatGym/Editor/PhysicalPistolPilotBuilder.cs`
- `Assets/CombatGym/Tests/Editor/PhysicalWeaponStateTests.cs`
- `Assets/CombatGym/Tests/Editor/PhysicalWeaponPlayModeTests.cs`

New configuration/documentation:
- `Assets/CombatGym/Resources.meta`
- `Assets/CombatGym/Resources/PhysicalPistolPilot.asset`
- `Assets/CombatGym/Resources/PhysicalPistolPilot.asset.meta`
- `Docs/PhysicalPistolPilot.md`

Pre-existing local changes in URP.png, VerticalTraversal.md, ProjectSettings.asset and QualitySettings.asset are outside this increment and must remain untouched/uncommitted.

## Verified results — 2026-09-11

Unity 6000.6.0f1 headless compilation and settings generation exited 0. The complete Jimmy.* suite passed 82/82 tests: 66 existing regression tests plus 12 new unit cases and four new Play Mode scenarios. The full run ended at 2026-09-11 18:29:55Z. Logs/v02-tests.xml, Logs/v02-tests.log and Logs/v02-import.log are copied to the main D: project.

The validation copy was used to avoid interfering with the main editor. Every CombatGym file on D: matched the validated copy by SHA-256. All 60 protected baseline hashes remained unchanged, including the full VerticalSlice folder, MovementGym scene, GymPlayer prefab, Build Settings and pre-existing local changes. No commit or staging was performed. HEAD remains 42f2f55. Only PlayerCombat.cs was modified among existing source files; the authored delivery contains 19 files including new metadata, profile and documentation, listed above. No graphical manual playtest was performed.

## Throw/lifecycle correction — 2026-10-14

Reviewed the supplied 2026-10-14 14-40-55.mp4 and the main Unity Logs/Editor.log. The recorded stack traces identify PlayerCombat.Update reading an unbound view and PlayerCombat.Pickup indexing an empty restored inventory. Initialize previously treated any non-null inventory as complete initialization, skipping dependency binding and array sizing. A regression against the old code reproduced both IndexOutOfRangeException and the repeated NullReferenceException. Initialization now repairs references and inventory independently, preserving valid unlocks and the existing fire cooldown; pickup validates the recipient before changing physical ownership.

Throw now snapshots camera and player Rigidbody before detach, places the weapon clear of the capsule (including downward aim), checks the launch path/volume against world geometry and rejects a cramped throw while keeping ownership. Collision immunity is installed before making the body dynamic. Launch velocity is the player's linear velocity plus camera forward times throwSpeed (now 18 m/s in the pilot profile); spin uses torque with ForceMode.VelocityChange. Held interpolation is cleared before placement, and dynamic interpolation resumes after launch. Owner collision is restored after the grace period once separated, explicitly excluding the weapon's own collider from overlap checks. Missing runtime references safely stop weapon updates/actions rather than throwing repeatedly.

Full Jimmy.* suite: 85/85 passed, Unity 6000.6.0f1, exit 0. Three added Play Mode regressions cover restored empty inventory/lost caches with cooldown retention; live-view throw displacement, inherited velocity, spin and destroyed-weapon safety; and rejection of blocked launch without losing ownership. Reports: Logs/throw-before.xml, Logs/throw-fix-tests.xml and Logs/throw-fix-tests.log. All source/profile changes are saved in the main D: project and hash-verified against the validation copy. Scenes, prefabs, Relay Breach and unrelated local modifications were preserved. No commit.

For the manual recheck, stop the current Play session, allow compilation to finish, clear the old Console entries and start Play again. F4 activates the pilot; E picks up, G throws, H stows/equips. Test stationary and moving throws, downward aim and walls. A launch with no safe space remains held. Automated tests verify motion and lifecycle; final input feel still needs this manual playtest.

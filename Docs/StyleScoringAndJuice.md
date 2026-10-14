# Milestone 0.2 — Style Scoring and final game feel

Implemented directly in D:/Work/Jimmy_Unity/JIMMY. Existing physical throw, flip reload, hit-stop and movement behavior remain covered by the regression suite.

## Scoring
PlayerCombat initializes a per-player CombatScoreDirector using CombatTuning. CombatHealth awards only on the transition to dead, for CombatEnemy victims with a PlayerCombat source. Props, player deaths and unattributed/environmental kills do not score. DamageHit carries the source and cause through bullets, physical weapon impacts and explosions; barrel chains preserve the initiating player.

One style is selected at death, using the player's current movement state. Priority is Gun Throw > Wallrun > Slide > Air > Base. These are alternatives, not additive bonuses:
- Base: 50
- Slide: 100
- Air (including airborne grapple): 75
- Wallrun, either side: 125
- Gun throw: 150

Consecutive kills less than 2.5 real-time seconds apart multiply the style award by x1, x1.5, then x2 (capped). At exactly 2.5 seconds or more, the next award resets to x1. Displayed points include the multiplier. Scene restart creates a fresh score; ResetScore also clears total, streak and feed.

RunHud subscribes to Scored for the bonus pulse and draws the floating/fading feed and total. CombatScoreDirector supplies the same HUD in Movement Gym when no RunHud claims it. Feed duration, rise speed, capacity, points, combo window/step/cap are editable in CombatTuning.

## Camera shake
CombatFeedback.TriggerShake(intensity,duration) adds a bounded procedural rotation and position offset. Each frame removes the previous offset before the movement view updates the camera; disable removes it immediately. It never writes yaw/pitch in FpsInputView.
- Fired(): small shake.
- First solid thrown-weapon contact, including walls: medium shake for the thrower.
- Explosion: stronger shake for nearby player feedback components, attenuated by distance.
CombatTuning exposes each intensity/duration, explosionShakeRange, maximumShake, shakePosition, shakeDegrees/frequency and cameraIntensity. cameraIntensity=0 disables camera effects. Existing view kick and flip reload remain independent.

## Physical death
CombatEnemy requires PhysicsDeath, which ensures a Rigidbody. Lethal damage makes the body dynamic, enables gravity, clears constraints, and applies incoming velocity-change impulse at the hit point with configurable minimumDeathVelocity and deathLift in HealthSettings. Existing corpse mass, damping and angular limits still apply. Lethal delivery skips the ordinary second knockback to avoid doubling the impulse. Nonlethal knockback and pushing an already dead body still work.
The mannequin uses the existing single rigidbody/capsule greybox ragdoll substitute, not a new skeletal joint rig.

## Validation
107/107 Unity headless tests pass, including tests that enter PlayMode for actual physics, camera feedback and input. Reports: Logs/style-tests.xml and Logs/style-tests.log. The validated source files are synchronized from the main D: project.
The requested GET http://localhost:8080/logs returns {}; the existing bridge only implements /hierarchy. This response is not treated as proof of zero errors; compiler/test log checks are used.

Manual playtest before committing: judge popup legibility, combo pacing, relative shake strengths and corpse flight for bullets, thrown guns and nearby/chain explosions in Movement Gym and Relay Breach. Tune ScriptableObjects for desired feel. Existing unrelated working-tree edits are preserved; no Git commit is created by this task.

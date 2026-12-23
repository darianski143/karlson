# Weapon Visuals — Milestone 0.4

> **Actualizare 25 oct 2026 (după playtest):**
> 1. Trasorul pleacă acum din `MuzzlePoint` spre punctul lovit de raza din cameră (crosshair), sau spre `range` la ratare.
> 2. Rifle-ul se reîncarcă printr-un singur flip greu de 0.75 s care umple magazia (`roundsPerFlip`).
> 3. Builder-ul folosește `shotgun.blend` / `shotgun.fbx` când apare în `Assets/Art/Models/Weapons/`. Până atunci rămâne placeholder-ul procedural.

Prefab-uri vizuale pentru Pistol, Rifle (AK) și Shotgun, legate de sistemul existent de arme fizice: aruncare (G), pickup (E), Gun Flip Reload (R) și viewmodel. **Necompilat și netestat** la momentul scrierii: codul a fost scris fără editorul Unity.

## Fișiere

```
Assets/Art/Models/Weapons/        pistol.blend, arma_stilizata.blend   (modelele tale, Blender 5.0.2)
Assets/Art/Weapons/
  Runtime/  WeaponVisuals.Runtime  (Jimmy.Weapons): WeaponSockets
  Editor/   WeaponVisuals.Editor   (Jimmy.Weapons.Editor): builder, fitter, mesh builder, ShotgunDesign, specs
  Tests/Editor/ WeaponVisuals.Tests (18 cazuri EditMode)
  Meshes/   SM_Weapon_Shotgun.asset            ← generat
Assets/Art/Prefabs/Weapons/       Weapon_Pistol / Weapon_Rifle / Weapon_Shotgun.prefab   ← generate
Assets/CombatGym/Settings/Rifle.asset          ← generat (WeaponDefinition nouă)
```

Modificări minime în CombatGym (compatibile cu asset-urile existente, valorile implicite păstrează comportamentul vechi):
- `WeaponDefinition.viewModelOffset` (implicit 0): se adună la `PhysicalWeaponSettings.heldPosition` doar pentru arma respectivă (`PhysicalWeapon.Hold`).
- `WeaponDefinition.automatic` (implicit false): cu Attack ținut apăsat, trage la fiecare `shotInterval` (rifle).
- `PlayerCombat`: tasta **4** selectează slotul 4 (rifle).
- `WeaponDefinition.roundsPerFlip` (implicit 1): câte cartușe adaugă fiecare rotație completă de 360°.
- `IWeaponMuzzle` (în `PhysicalWeapon.cs`), implementată de `WeaponSockets`, plus `PhysicalWeapon.MuzzlePosition` / `MuzzleLocalPoint`.
- `WeaponPhysics.Hitscan(..., tracerOrigin)` și evenimentul static `WeaponPhysics.TraceEmitted(start, end)`.

## Trasor și țintire

- **Raza de damage** pleacă în continuare din centrul camerei, pe direcția crosshair-ului (`PlayerCombat.TryFire`). Hit point-ul, damage-ul și impulsul nu depind de model.
- **Trasorul vizibil** (`CombatEffects.Trace`):
  - pornește din `PhysicalWeapon.MuzzlePosition`, adică `MuzzlePoint` de pe arma echipată, cu fallback la fața din față a cutiei fizice;
  - se termină la `hit.point` al razei din cameră, sau la `camera.position + camera.forward × range` dacă nu lovește nimic;
  - la shotgun, fiecare alică are trasorul ei, toate din muzzle.
- **În timpul flip-ului:** `MuzzlePosition` folosește poza de repaus a armei în mână. Un foc care întrerupe reload-ul desenează trasorul de unde se așază țeava, nu din poziția rotită.
- **Orientarea modelelor:** fiecare prefab are țeava pe +Z, iar `MuzzlePoint.forward` = +Z. Direcția trasorului vine oricum din cameră, deci rotațiile locale ale modelelor importate nu o pot strica. Testul `GeneratedPrefabKeepsTheBarrelOnPlusZ` verifică pe prefab-urile reale că mesh-ul se termină la fața din față a cutiei și că muzzle-ul e acolo.
- **Valori măsurate pe prefab-urile generate:** muzzle pistol (0, 0.070, 0.170), shotgun (0, 0.073, 0.414). Rifle fitted: 0.065 × 0.321 × 0.92 m, identic cu analiza `.blend`.

## Flip reload

- Fiecare 360° completat adaugă `min(roundsPerFlip, locuri libere)` cartușe. O rotație parțială nu adaugă nimic, ca înainte.
- Sunetul de mecanism se aude o dată per flip. `RoundChambered` se emite în continuare per cartuș.
- **Rifle:** `flipSpeed` 480°/s și `roundsPerFlip` 20, adică o singură rotire completă în **0.75 s** care umple magazia, oricât de goală ar fi. E mai lentă vizual decât pistolul (720°/s).
- **Pistol și shotgun:** neschimbate (`roundsPerFlip` = 1, 720°/s).

## Ierarhia unui prefab

```
Weapon_X        WeaponSockets + BoxCollider (center 0, size = bodySize)
  Model         mesh-ul (importat și orientat, sau procedural)
  MuzzlePoint   la gura țevii, +Z spre înainte
  EjectPoint    fanta de ejecție, pe partea dreaptă (+X), forward = +X
  GripPoint     mâna / trigger guard = WeaponDefinition.triggerGuardPivot (pivotul flip-ului pe axa X)
```

Convenția cadrului: +Z = direcția de tragere, +Y = sus, iar originea e centrul cutiei fizice. Asta e exact ce așteaptă `PhysicalWeapon`: colliderul e centrat pe origine, iar flip reload-ul rotește în jurul `triggerGuardPivot` pe X local.

Prefab-ul **nu** are Rigidbody și nici WeaponPickup:
- Folosit ca `viewModelPrefab`, e instanțiat de `PhysicalPistolPilot.Create` ca vizual sub obiectul fizic, iar colliderul lui e dezactivat automat.
- Ca pickup în lume, i se adaugă `WeaponPickup`. La Start, `WeaponPickup.EnsurePhysical` adaugă `PhysicalWeapon` și Rigidbody, iar BoxCollider-ul primește dimensiunea `bodySize`.

`WeaponSockets` mută muzzle flash-ul existent (`CombatFeedback.muzzleFlash`) la `MuzzlePoint` cât timp arma e cea vizibilă în mână. Hitscan-ul rămâne din cameră, ca înainte. Proiectilele de grenadă nu au fost atinse.

## Pistol și Rifle din `.blend`

Am analizat geometria direct din fișiere (parser propriu pentru formatul Blender 5 / zstd):

| | pistol.blend | arma_stilizata.blend |
| --- | --- | --- |
| Conținut | 1 mesh „Pistol”, 3373 vertecși | 62 mesh-uri, 120 curbe de contur (edging), 1 cameră de prezentare |
| Gabarit Blender | 5.28 × 3.39 × 0.82, țeava pe −X, mânerul jos la +X | 12.21 × 4.24 × 0.82, `Muzzle cap` la −X, patul la +X |
| Materiale | `.001` negru, `.002` gri 0.08, `.003` cyan emisiv | Ceramic white, Electric blue, Graphite, Outline |
| Lungime în joc | 0.34 m → 0.053 × 0.219 × 0.34 | 0.92 m → 0.062 × 0.320 × 0.92 |

- **Orientare automată** (`WeaponModelFitter`):
  - axa cea mai lungă = țeava, axa mijlocie = sus/jos, cea mai scurtă = lățimea;
  - capătul țevii e capătul mai subțire (mânerul sau patul e mai înalt), iar pentru rifle e confirmat de piesa `Muzzle cap`;
  - sus = partea pe care stă țeava.
  - Nu depinde de convenția de axe Blender → FBX: am verificat pe geometria reală, cu trei mapări de axe diferite.
- **Socket-uri:** măsurate pe geometrie și stocate normalizat la gabarit în `WeaponVisualSpecs`. Pistol: gura țevii la 64% din înălțime, mânerul / trigger guard-ul ușor sub centru și spre spate. Rifle: `Muzzle cap`, partea de sus-față a `Pistol grip`, fanta pe `Main receiver`.
  - Dacă adaugi în Blender empty-uri numite `MuzzlePoint` / `EjectPoint` / `GripPoint`, ele au prioritate.
- **Materiale Facility:**
  - pistol: negru și gri → `Mat_Facility_AccentDark`, cyan → `Mat_Emissive_Cyan`. Modelul nu are suprafețe albe, deci nu folosește `Mat_Facility_WallWhite`;
  - rifle: Ceramic white → WallWhite, Electric blue → Emissive_Cyan, Graphite și Outline → AccentDark;
  - materialele necunoscute se clasifică după culoare.
- **Import:** builder-ul setează pe importer `importCameras` / `importLights` = false, `isReadable` = true (pentru măsurare) și `addCollider` = false. Modelul e despachetat (unpacked) în prefab. După o modificare în Blender, rulează *Rebuild*.
- **Atenție:** Unity importă `.blend` doar dacă **Blender e instalat** pe calculator, pentru că îl convertește în fundal în FBX. Dacă importul eșuează, builder-ul afișează eroarea și caută automat `pistol.fbx` / `arma_stilizata.fbx` în același folder. Shotgun-ul se construiește oricum.

## Shotgun: model sau placeholder procedural

- **Model:** builder-ul caută, în ordine, `shotgun.blend`, `shotgun.fbx`, `Shotgun.blend`, `Shotgun.fbx` în `Assets/Art/Models/Weapons/`.
  - Când un fișier e prezent, *Build Weapon Visuals (missing)* detectează schimbarea sursei (`WeaponSockets.sourceModel`) și regenerează `Weapon_Shotgun.prefab` din model. GUID-ul se păstrează, deci `Shotgun.asset` și pickup-urile din scene rămân legate.
  - Același pipeline ca la Pistol / AK: orientare automată, 0.82 m lungime, materiale Facility, aceeași ierarhie și aceleași socket-uri.
- **Socket-uri pentru modelul tău:** cel mai precis e să pui în Blender empty-uri numite exact `MuzzlePoint` (la gura țevii), `EjectPoint` și `GripPoint` (mâna / trigger guard). Ele au prioritate.
  - Fără empty-uri: muzzle-ul se pune la centrul feței din față a modelului, iar eject și grip după proporțiile schiței (grip (0, 0.095, −0.547), eject (1, 0.67, −0.287), normalizat la gabarit).
- **Materiale:** se recunosc după culoare (alb → WallWhite, albastru/cyan sau emisiv → Emissive_Cyan, închis → AccentDark), sau după nume, dacă adaugi intrări în `WeaponVisualSpecs.Shotgun.materials`.
- Dacă importul eșuează, builder-ul revine la placeholder-ul procedural, cu un warning.

### Placeholder procedural (`ShotgunDesign`)

Profilul e trasat după imaginea de referință (coordonatele în pixeli sunt păstrate în cod pentru comparație 1:1). Fiecare piesă e un contur 2D extrudat pe lățime, low-poly, cu shading plat (`WeaponMeshBuilder`, ear clipping). Piesele:
- corp și bloc de gură negre;
- heat shield alb cu 4 fante cyan;
- pompă albă sub țeavă, tub de magazie negru;
- receiver alb cu 3 tăieturi diagonale închise;
- inserție laterală cyan, cercul cyan cu inel închis, fereastră neagră sus, cătare superioară;
- trăgaci alb, mâner negru curbat.

Dimensiuni: lungime 0.82 m, lățime maximă 0.064 m. Pompa e mai lată decât țeava, inserțiile ies cu 1 mm.

## Definiții de arme

| | Pistol (existent) | Shotgun (existent) | Rifle (nou) |
| --- | --- | --- | --- |
| viewModelPrefab | Weapon_Pistol | Weapon_Shotgun | Weapon_Rifle |
| bodySize | din model | din mesh | din model |
| triggerGuardPivot | GripPoint | GripPoint | GripPoint |
| viewModelOffset | (0, 0.02, −0.04) | (0.01, −0.02, 0.08) | (0.01, −0.03, 0.12) |
| Gameplay | neschimbat | neschimbat | automat, 22 dmg, 0.11 s, 20 cartușe, un singur flip de 0.75 s (480°/s, roundsPerFlip 20), spread 0.8° |

- Rifle e adăugat automat în toate `CombatTuning` care conțin pistolul (Default combat, Relay combat), pe slotul 4. Altfel pickup-ul ar fi respins, pentru că `TryPickup` cere arma în tuning. `unlockAll` rămâne neschimbat: rifle-ul se obține prin pickup.
- Builder-ul nu înlocuiește un `viewModelPrefab` setat manual pe altceva.
- **Clearance la aruncare:** sfera de verificare are raza = `bodySize.magnitude / 2`. La rifle (0.92 m) e 0.48 m, deci aruncarea lipit de perete e respinsă mai des decât la pistol.

## Meniu `Jimmy > Weapons`

| Comandă | Efect |
| --- | --- |
| Build Weapon Visuals (missing) | creează prefab-urile lipsă, `Rifle.asset`, leagă definițiile, adaugă rifle-ul în loadout |
| Rebuild Weapon Visuals (overwrite) | regenerează prefab-urile (GUID-urile se păstrează) |
| Add Weapon Pickups At Scene Pivot | 3 pickup-uri (pistol, rifle, shotgun) la 1 m deasupra pivotului din Scene view |
| Replace Scene Weapon Pickups With Models | înlocuiește pickup-urile greybox din scena deschisă cu prefab-uri model (Undo, apoi salvează scena) |

## Teste

`WeaponCombatTests` (9 cazuri):
- trasorul din muzzle până la hit-ul din cameră, cu ratare la range;
- toate alicele din muzzle;
- flip-ul greu (20 de cartușe într-o rotire, 0.75 s) și flip-ul clasic;
- `MuzzlePosition` cu și fără socket;
- verificarea prefab-urilor generate: țeava pe +Z și mesh-ul aliniat la cutie.

`WeaponVisualsTests`, 9 teste EditMode pure (inclusiv estimarea muzzle-ului din geometrie):
- triangularea pe conture convexe și concave;
- normalele pe exterior și dimensiunile extrudării;
- layout-ul shotgun-ului față de referință;
- fitter-ul pe 4 orientări de import;
- prioritatea hint-ului de muzzle.

Triangularea și fitter-ul au fost verificate separat în Python pe geometria reală. Testele existente din CombatGym trebuie rulate din nou din cauza celor 3 modificări mici.

## De verificat în playtest

- silueta și poziția fiecărei arme în mână (`viewModelOffset`);
- flip reload-ul în jurul `GripPoint`, mai ales rifle-ul de 0.92 m;
- muzzle flash-ul la gura țevii;
- aruncarea (G) și recuperarea (E) cu ammo păstrat;
- spargerea geamurilor cu rifle-ul aruncat;
- focul automat;
- fundul texturii albe a Facility pe UV-urile rifle-ului (rosturi subtile posibile, deoarece `Mat_Facility_WallWhite` are textură de panouri).

### Wide look sway (Dec 2026)

- Look sway runs on its own slower springs (`swayFrequency`, `swayDamping`), separate from recoil / landing.
- `swayPosition` sets how quickly the gun moves off its rest pose, `maxSwayOffset` how far it can go (soft limit; its own cap, not `maxOffset`).
- Defaults (`maxSwayOffset` 0.12) move the gun about 10% of a 16:9 screen to each side in a 400 deg/s turn. Horizontal travel scales with the camera aspect.
- `verticalSway` (0.5) keeps the gun visible when looking up fast.

## Fire animations (one per weapon)

Each `WeaponDefinition.fireAnimation` points at a `WeaponFireAnimation` asset in `Assets/CombatGym/Settings/`
(`Pistol fire`, `Rifle fire`, `Shotgun fire`, `Grenade launcher fire`). Edit them in Play Mode for live tuning.

| Weapon | Body | Moving parts | Casing |
|---|---|---|---|
| Pistol | sharp muzzle flip | slide cycles, locks back on the last round until one is loaded | brass |
| Rifle | short push + alternating shudder | barrel, bolt, magazine rattle, trigger | brass |
| Shotgun | heavy blast, then tilts to rack | pump, with two mechanism clicks | red shell, ejected on the rack |
| Grenade launcher | slow heave with overshoot | none (box placeholder) | none |

- `body` tracks: curve (seconds after the shot) x `position` (m) and `rotation` (deg around the grip, negative X = muzzle up).
- `parts` tracks: children whose name starts with one of `parts` move by curve x `travel` in the weapon frame. `holdWhenEmpty` = slide lock.
- `intensity` scales the body, `springRecoil` mixes in the shared recoil of `Viewmodel motion`. Keep `Duration` under `shotInterval`.
- Runtime: `WeaponFireState` (pure playback, blends when interrupted), `WeaponFireAnimator` (on each `PhysicalWeapon`: parts, casing, clicks),
  `ViewModelRig` (applies the body motion around the grip), `WeaponCasings` (24 pooled casings without colliders).
- `WeaponActionParts` separates the pistol's `Slide` and the shotgun's `Pump` inside the existing prefabs (Build Weapon Visuals).
  A future `shotgun.blend` should have the pump as its own object named `Pump`.
- `Jimmy > Weapons > Reset Fire Animations To Presets` restores the defaults (overwrites tuning).

### Smooth movement

- Movement reactions (start, stop, strafe, jump, landing, slide, wall-run) run on soft springs (`moveFrequency`, `moveDamping`), separate from recoil.
- The bob follows a cadence instead of travelled distance (was 4.2 swings/s at 10 m/s, now 1.25). Rotation trails position by `bobFollow`.
- The bob fades by up to 60% while a big look sway is active.

## Bullet effects

`Assets/CombatGym/Settings/Bullet effects.asset` (linked by `CombatTuning.bulletEffects`) controls the look of every shot. Damage stays instant hitscan.

- Bullet: a glowing streak flies from the muzzle to the hit point (`bulletSpeed`, never longer than `maxFlightTime`); the impact plays on arrival. Enemy bullets are red.
- Muzzle: particle flash, short point light and smoke. Per weapon: `flashSize` and `smoke` in its fire animation asset.
- Impact: sparks, dust and a bullet hole. Holes follow doors, disappear with broken glass, and are skipped on enemies and loose props.
- Runtime: `BulletEffects` (one shared set of particle systems, pooled bullets and holes), created by `CombatEffects.Bullets`.
- `Jimmy > Combat > Build Bullet Effects` creates missing materials / links. Without the asset the old line-and-sphere placeholder is used.
- Explosions (`ExplosionEffects`, same settings asset): flash, fireball, smoke, embers, debris, shock ring, scorch mark and light, scaled by the blast radius and `explosionScale`.
- Test area: FacilityShowcase > `Explosion Test` (`Jimmy > Environment > Add Explosion Test To Showcase`).

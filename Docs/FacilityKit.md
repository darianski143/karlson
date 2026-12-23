# Facility Kit — Milestone 0.4, sprint vizual 1

Kit modular sci-fi / facility, cu geamuri spargibile și uși animate, pe un grid de 4 m (cu snap fin de 2 m). Geometria e procedurală, generată din cod, iar materialele sunt URP/Lit. Builder-ele **creează doar ce lipsește**. Rebuild-ul suprascrie asset-urile, dar păstrează GUID-urile.

## Structură

```
Assets/Art/Facility/
  Runtime/   FacilityKit.Runtime   (Jimmy.Facility): FacilityModule, FacilityGrid, FacilityDoor, FacilityGlassImpact
             (FacilityDoorway: shim depreciat, păstrat doar ca să nu apară script lipsă)
  Editor/    FacilityKit.Editor    (Jimmy.Facility.Editor): spec-uri, mesh builder, paletă, prefab-uri, layout, fereastră
  Tests/Editor/ FacilityKit.Tests  (Jimmy.Facility.Tests): teste EditMode (geometrie, layout, snap, ușă, geam)
  Materials/ Textures/ Meshes/ Prefabs/Environment/ Scenes/ Settings/   ← generate la primul build
```

Assembly-uri: Runtime referă CombatGym.Runtime (`Breakable`, `EncounterDirector`, `CombatEnemy`) și MovementGym.Runtime (`RigidbodyMotor`). Editor referă în plus Unity.AI.Navigation (`NavMeshModifier`), Unity.InputSystem și URP Core/Universal Runtime (Volume, Bloom). Niciun assembly existent nu depinde de kit, iar codul existent de combat și mișcare nu a fost modificat.

## Paletă (URP/Lit)

| Material | Rol | Valori |
| --- | --- | --- |
| `Mat_Facility_WallWhite` | panouri de perete | alb, textură subtilă cu panouri de 2 m, Smoothness 0.65 |
| `Mat_Facility_FloorGrid` | podele, punți de platformă | gri deschis, rost puternic la 2 m și slab la 1 m, Smoothness 0.45 |
| `Mat_Facility_AccentDark` | plinte, cadre, coloane | antracit 0.11/0.12/0.14, Metallic 0.35, Smoothness 0.4 |
| `Mat_Emissive_Cyan` | benzi luminoase, marcaj wall-run | emisie (0.1, 0.85, 1) × 4 |
| `Mat_Emissive_Orange` | safety: uși, platforme, coloane | emisie (1, 0.42, 0.05) × 4 |
| `Mat_Facility_Glass` | geam și cioburi | transparent, alpha 0.2, fără umbre |
| `Mat_Emissive_Red` / `Mat_Emissive_Green` | stare ușă: zăvorâtă / deschisă | emisie × 4 (portocaliu = închisă, nezăvorâtă) |

UV-urile sunt proiectate box în spațiul modulului (1 UV = 4 m), deci texturile continuă peste rosturi. Emisia are nevoie de **Bloom** pe cameră ca să arate neon. Scena showcase include un Volume cu Bloom, ACES și Vignette.

## Piese (`Prefabs/Environment/`)

| Prefab | Gabarit | Pivot |
| --- | --- | --- |
| `Wall_4x4` | 4 × 4 × 0.3 m | colț jos-stânga, pe axa peretelui (z centrat) |
| `Wall_4x4_Window` (v1) | idem; gol 2.4 × 1.6 m la 1.2 m | idem; copil `Glass` (pivot în centrul geamului), spargibil |
| `Floor_4x4` | 4 × 0.2 × 4 m | colțul suprafeței superioare (top la y = 0) |
| `Platform_4x4` | 4 × 0.5 × 4 m, bordură portocalie | idem |
| `Corner_Column_4m` | 0.6 × 4 × 0.6 m | centrat pe punctul de grid |
| `Doorframe_Modular` (v1) | 4 × 4 m; gol 2.4 × 3 m | colț jos-stânga; copil `Door` (`FacilityDoor`, oblon animat) |
| `Wallrun_Panel_Long` | 8 × 4 × 0.3 m (2 celule) | colț jos-stânga; tag `WallRun` |

- **Colliderele = învelișul modulului.** Fețele sunt plate, iar ornamentele stau în interior, așa că nimic nu agață capsula. Doar benzile emisive ies în afară, cu ≤ 1 cm.
- **Wall-run.** `VerticalTraversal` detectează orice collider aproape vertical (`wallMask` = Everything; proiectul nu are layere custom), deci nu am creat un layer nou. Panoul de 8 m are **un singur BoxCollider**: o identitate de perete și niciun rost. Marcajul vizual e o bandă închisă la culoare cu linie cyan și gradații la 1 m. Tag-ul `WallRun` e adăugat automat în TagManager. Este doar informativ, codul nu îl citește.
- **Identitate pe latură.** Builder-ul pune `WallSurface` pe fiecare grup `Walls/<Latură>`, ca wall-run-ul să continue peste rosturile dintre module și regula „o dată pe airtime” să se aplice întregii laturi. Pe laturile de wall-run nu se pun coloane intermediare.
- Toate prefab-urile sunt static (batching, GI, occlusion, reflection probe) și au UV2 generat pentru lightmapping. Excepție: copiii mobili (`Door` cu lamele, cioburile, senzorul) nu sunt static.

## Geamuri spargibile (`Wall_4x4_Window` v1)

```
Glass            MeshRenderer + BoxCollider + Breakable (DS_FacilityGlass: health 1)
  Shard 0..11    grilă 4×3, Rigidbody kinematic, inactive (cioburi pre-fracturate)
  Shatter Sensor BoxCollider trigger 2.4 × 1.6 × 1.8 m, layer Ignore Raycast, FacilityGlassImpact
```

- **Glonț, alică, explozie, melee inamic:** trec prin logica existentă. `CombatQueries.Deliver` găsește `Breakable` (`IDamageable`), care dezactivează rendererul și colliderul și eliberează cioburile. Impulsul glonțului împinge cioburile.
- **Corpuri:** jucătorul, armele aruncate, cadavrele și butoaiele trec prin `FacilityGlassImpact`, pentru că `WeaponPhysics.ThrownImpact` lovește doar `CombatHealth` și nu ar sparge un `Breakable`. Senzorul (trigger, ±0.9 m) sparge geamul **înainte de contact**, așa că jucătorul sau arma își păstrează viteza.
  - Condiții: centrul de masă e în dreptunghiul geamului (+0.25 m) și viteza spre geam e ≥ **6.5 m/s pentru jucător** (sprint-jump, slide-jump, lansare) sau ≥ **5 m/s pentru alte corpuri**. Mersul spre geam, wall-run-ul de-a lungul lui și un corp sub pervaz nu sparg geamul.
  - Cioburile primesc 35% din viteza impactorului. `CombatEffects.Impact` afișează flash-ul.
- Toate query-urile fizice din proiect folosesc `QueryTriggerInteraction.Ignore`, iar senzorul e și pe Ignore Raycast. Nu blochează gloanțe, LOS, wall-run, grapple sau ground check.
- Cioburile dispar după 6 s (`fragmentLifetime`). Un restart în Relay reîncarcă scena. Reset-ul din Gym (T) nu reface geamurile, la fel ca la `Breakable`-urile existente.

## Uși animate (`Doorframe_Modular` v1)

```
Door             FacilityDoor + NavMeshObstacle (carving) + NavMeshModifier (ignoreFromBuild)
  Slat 0..2      lamele de 1 m, Rigidbody kinematic, adâncimi imbricate
  Status Light   bandă emisivă deasupra ușii
```

- **Animație:** cele 3 lamele urcă telescopic în header-ul peretelui (3 m / 2 m / 1 m), cu `Mathf.SmoothStep`, în `openDuration` = 0.5 s. Header-ul are doar 1 m, de aceea un singur panou nu ar fi încăput fără să iasă deasupra peretelui. Proiectul nu are DOTween. Animația folosește game time, deci slow-motion-ul încetinește și ușile.
- **Proximity** (implicit): se deschide cât timp jucătorul e în zona de 3.2 × 3 × 6 m și se închide după `closeDelay` = 0.75 s. Detecția e prin `OverlapBox` în FixedUpdate, deci nu depinde de trigger-e sau de corpuri adormite. Cu `openForEnemies` se deschide și pentru inamici vii.
- **Lockdown:** zăvorâtă (roșu) până la deblocare:
  - fără `encounter`: `lockedAtStart`, plus `Lock()` / `Unlock()` (se pot lega și la `onEncounterCleared` din Inspector);
  - cu `encounter`: `lockUntilEncounterCleared` (ieșire din arenă) și/sau `lockWhileEncounterRuns` (intrare). Starea se citește din `EncounterDirector.State` la fiecare frame, deci și `ResetEncounter()` e respectat. Codul `EncounterDirector` nu a fost modificat;
  - după deblocare rămâne deschisă sau, cu `proximityWhenUnlocked`, devine ușă de proximitate.
- **Siguranță:** ușa nu se închide cât timp jucătorul sau un inamic viu stă în prag (2.4 × 3 × 0.8 m).
- **NavMesh:** ușa e exclusă din bake, deci NavMesh-ul trece prin prag. `NavMeshObstacle` decupează doar cât ușa nu e complet deschisă. Cu `openForEnemies`, decupează numai cât e zăvorâtă, ca agenții să poată ajunge la ușă.
- **Culori:** roșu = zăvorâtă, portocaliu = închisă, verde = se deschide / deschisă. Se schimbă pe dunga lamelelor și pe Status Light, prin `sharedMaterials`, fără instanțe noi de material.
- **Legare la arenă:** selectează `EncounterDirector` împreună cu ușile sau camerele, apoi folosește **Jimmy > Environment > Link Selected Doors To Encounter** (ieșire) sau butoanele *Link as exit / entry / Proximity* din fereastra Facility Kit Builder.

## Versiuni de prefab

`FacilityModule.kitVersion` pornește de la 0. *Build Facility Kit (missing assets)* regenerează doar prefab-urile cu versiune mai mică decât spec-ul (acum `Wall_4x4_Window` și `Doorframe_Modular`, v1) și loghează upgrade-ul. Celelalte asset-uri rămân neatinse. GUID-urile se păstrează, deci instanțele din scene se actualizează singure. Override-urile făcute pe vechiul copil `Lockdown Door` se pierd. Mesh-ul `SM_Doorframe_Modular_LockdownDoor` rămâne orfan și poate fi șters.

## Meniu `Jimmy > Environment`

| Comandă | Efect |
| --- | --- |
| Build Facility Kit (missing assets) | creează paleta, texturile, mesh-urile și prefab-urile lipsă |
| Rebuild Facility Kit (overwrite) | rescrie tot din cod (cere confirmare; GUID-urile se păstrează) |
| Create Test Facility Room 16x16m | cameră 4×4 celule, centrată pe pivotul Scene view, y = 0 |
| Create Test Corridor 4x16m | coridor wall-run (panouri pe ambele laturi) cu ușă la capăt |
| Facility Kit Builder... | fereastră: grid 2/4 m, auto-snap, plasare piese, cameră/coridor parametrizate |
| Open Facility Showcase Scene | creează sau deschide `Scenes/FacilityShowcase.unity` |
| Snap Selection to 2m / 4m Grid, Rotate Selection 90 deg | utilitare de grid, cu Undo |
| Link Selected Doors To Encounter / Set Selected Doors To Proximity | configurează ușile selectate |

Camera de test: podea pe 16 celule; sud: o ușă; nord: 2 ferestre; vest: 2 × `Wallrun_Panel_Long`; est: o ușă; două platforme în trepte (1 m și 2 m); 4 point lights; plafonul e opțional.

Showcase: camera la origine, coridorul wall-run legat de ușa de est (x = 16, z = 4..8), un line-up cu toate piesele etichetate, la sud, și un Player (`GymPlayer.prefab`) la (6, 0.15, −5), cu post-processing activat. Scena nu e adăugată în Build Settings.

## Verificare

- `FacilityKitTests` (18, geometrie și layout) și `FacilityInteractiveTests` (8: animația ușii, proximity, lockdown manual, flux `EncounterDirector` Idle → Running → Cleared, regulile de spargere, `Smash`, damage prin `Breakable`). Testele nu creează asset-uri pe disc. Rulare: Test Runner > EditMode, sau suita obișnuită `-testFilter 'Jimmy.*'`.
- Codul a fost scris fără acces la editor. **Necompilat și netestat** la momentul scrierii. Primul pas e compilarea în Unity și rularea testelor.
- Sprintul de interactivitate (geamuri + uși) a fost scris tot fără editor: **necompilat și netestat** la momentul scrierii.
- Rămâne de făcut un playtest vizual și de mișcare: wall-run pe panoul lung și peste rosturi; ușile (deschidere la apropiere, închidere în urmă, lockdown cu arena); spargerea geamului la sprint-jump, la armă aruncată și la glonț; pragurile de 6.5 / 5 m/s; bloom-ul în Relay/MovementGym (acolo camerele pot avea post-processing oprit).

# JIMMY — context pentru continuarea proiectului

Actualizat: 19 octombrie 2026. Acest document poate fi dat unui chat nou ca punct de pornire. Rezumă fișierele, codul și istoricul Git disponibile local; nu reconstruiește conversații anterioare care nu sunt disponibile.

## Rezumat rapid

JIMMY este un prototip FPS de acțiune și parkour, construit în Unity, cu mișcare bazată pe fizică, wall-run, wall-jump, grapple, arme fizice aruncabile, flip reload, explozii și punctaj pentru eliminări stilizate. Există un spațiu de antrenament și un nivel jucabil, Relay Breach. Starea documentată curentă este milestone 0.2. Implementarea este în mare parte greybox: geometrie simplă, feedback procedural și inamici de antrenament. Codul și asseturile sunt originale; documentația precizează că nu sunt folosite cod sau asseturi KARLSON.

Locație: `D:/Work/Jimmy_Unity/JIMMY`. Unity: **6000.6.0f1**. Branch la inspecție: `main`. HEAD: `40fd80b` — `feat(combat): complete milestone 0.2`. Working tree era curat înainte de crearea acestui document.

## Mediu și scene

- URP `17.6.0`, Input System `1.20.0`, Test Framework `1.8.0`, AI Navigation `2.0.14`, din `Packages/manifest.json`. Prezența unui pachet nu dovedește că există gameplay bazat pe el.
- `Assets/MovementGym/Scenes/MovementGym.unity`: testarea mișcării, traversalului și combatului. Zona Combat Gym continuă spre est, după traseele verticale.
- `Assets/VerticalSlice/Scenes/RelayBreach.unity`: nivelul integrat cu obiectiv, cronometru, restart complet și record local.
- `Assets/Scenes/SampleScene.unity`: scena template; este încă prima în Build Settings. MovementGym și RelayBreach sunt și ele activate. Pentru un build care pornește în Relay, trebuie aleasă explicit scena de intrare.
- `Cinematic/scene_inspection.json` există ca inspecție separată de geometrie; nu este dovadă că un pipeline cinematic sau art final este integrat în joc.

## Comenzi actuale

| Acțiune | Comandă |
| --- | --- |
| Mișcare / privire | WASD / mouse; left stick / right stick |
| Jump / wall-jump | Space / gamepad A |
| Crouch / slide | C sau Ctrl / gamepad B; slide la viteză suficientă |
| Grapple | Ține RMB / LB, spre un anchor valid |
| Fire | LMB / gamepad X, prin Attack |
| Arme deținute | 1 / 2 / 3 sau Next/Previous, D-pad |
| Flip reload | R |
| Aruncă arma | G |
| Ridică / recuperează arma | E |
| Stow / equip | H |
| Reset în Gym / restart în Relay | T; gamepad Start pentru Relay |
| Eliberează cursorul | Escape; click pentru recapturare |
| Telemetrie movement | F3, unde este activată |

Armele fizice sunt active prin PlayerCombat, inclusiv în Relay. **Nu necesită F4 pentru activare.** Câmpuri și nume istorice de pilot/F4 mai există pentru compatibilitate; nu trebuie interpretate ca fluxul actual de utilizare. Pickups fizice se colectează cu E, nu prin simpla suprapunere. Noile comenzi de inventar/reload sunt în principal pentru tastatură; nu presupune paritate completă cu gamepad.

## Arhitectură

### Movement — `Assets/MovementGym`

Namespace principal: `Jimmy.Movement`; runtime/editor/tests au assembly-uri separate.

- `RigidbodyMotor`: autoritatea pentru viteza locomotorie, capsulă, grounded state, accelerare, frânare, jump buffering, coyote time, crouch și slide. Input din Update este consumat în FixedUpdate. Pentru impulsuri externe se folosește `AddVelocityChange`, nu un al doilea controller care suprascrie viteza.
- `FpsInputView`: copie privată a action assetului, yaw/pitch, cursor și înălțimea camerei. `externalRespawnControl` permite nivelului Relay să controleze restartul. `requireNeutralOnEnable` împiedică butoanele ținute să declanșeze acțiuni la începutul unei noi încercări.
- `VerticalTraversal`: wall-run pe ambele părți, wall-jump cu păstrarea momentului și grapple cu rope constraint. Impulsurile externe sunt aplicate după controlul pe perete, iar constrângerea corzii la final.
- `WallSurface`: grupează segmentele care trebuie considerate același perete. Refolosirea pereților se reabilitează la contact real cu solul sau respawn.
- `GrappleAnchor`: opt-in explicit; ancore statice. Coarda păstrează lungimea de la atașare, este unilaterală, nu înfășoară geometria și nu are reel-in. Release păstrează impulsul tangent.
- `JumpPad`: launch pe axa padului, cu păstrarea vitezei perpendiculare.

Tuning: `Assets/MovementGym/Settings/DefaultMovement.asset`, `DefaultTraversal.asset`, `DefaultJumpPad.asset`; input: `MovementControls.inputactions`. Valorile istorice de pornire pentru movement: run 10 m/s, ground acceleration 65, air acceleration 18, gravity locală 25, jump height 1.6 m, buffer 140 ms, coyote 120 ms. Pentru valorile efective verifică asseturile. Nu există auto step-climb.

### Combat — `Assets/CombatGym`

Namespace principal: `Jimmy.Combat`.

- `PlayerCombat`: orchestrarea armelor, input/fire, cooldown și integrarea inventarului fizic. Inițializarea repară separat referințele pierdute și inventarul restaurat gol, păstrând cooldownul și deținerile valide.
- `WeaponDefinition`: configurație comună, inclusiv damage, cadence, spread/recoil, magazine, flip și model. Starea unei arme nu se scrie în definiția partajată.
- `WeaponRuntimeState`: identitate per instanță, owner/last owner, World/HeldActive/HeldStowed/Thrown, ammo, cooldown, shot count și progres reload. Tranzițiile valide produc evenimente de acțiune; identitățile sunt locale runtime, nu save/network IDs.
- `PhysicalPistolPilot`: nume păstrat pentru compatibilitate; acum manager pentru toate armele fizice. Loadoutul urmează CombatTuning. Schimbarea slotului selectează o instanță deținută, fără să genereze înlocuitori pentru arme aruncate.
- `PhysicalWeapon`, `WeaponPickup`, `WeaponPhysics`: același obiect fizic trece prin held/stowed/throw/world/recovery. Ammo și identitatea se păstrează. Launch verifică spațiul liber, moștenește viteza jucătorului, adaugă viteză înainte și spin. Throw blocat păstrează ownershipul. Coliziunile cu ownerul au grace period și sunt restabilite după separare.
- Primul contact solid consumă starea periculoasă a armei aruncate, înainte de damage/events. Bounce-urile ulterioare nu produc din nou damage. Damage și impulsul depind de viteza pre-impact, cu limite configurabile. Un impact valid poate produce hit-stop.
- Ammo este finită per instanță, implicit 6. R pornește flip continuu: fiecare rotație completă de 360° adaugă un cartuș, până la capacitate. Fracțiunile nu acordă ammo. Fire cu muniție, throw, stow și disable/death anulează reloadul. Fire gol nu îl întrerupe. Progresul folosește game time și respectă slow-motion.
- `CombatHealth`, `CombatQueries` și contractele `IDamageable`, `IImpulseReceiver`, `IDestructible` separă damage, ținte și impulsuri. Hitscan exclude shooterul; shotgun folosește distribuție deterministă.
- `ExplosionService`: falloff, cover snapshot înaintea distrugerii, deduplicare compound targets, self-damage separat de boost. `ExplosiveBarrel` are reacții întârziate și adâncime limitată.
- `Breakable`: fragmente predefinite, activate fizic la distrugere. `CombatEnemy`: inamic staționar cu LOS, telegraph și foc după windup. `PhysicsDeath`: corp dinamic simplu, fără ragdoll scheletic articulat; evită dublarea impulsului letal.
- `TimeDirector`: proprietarul central al slow-motion/hit-stop. Folosește deadline-uri realtime, restaurează timeScale/fixedDeltaTime la încheiere și disable/destroy. Cooldownurile și proiectilele folosesc game time.
- `CombatFeedback`/`CombatEffects`: view kick, shake, hit confirmation, flashes/tracers și click procedural. Efectele sunt limitate ca număr/durată; nu există un pipeline final de VFX/audio/pooling.

Tuning: `Assets/CombatGym/Settings/` și `Assets/CombatGym/Resources/PhysicalPistolPilot.asset`. Setările de shake/scoring sunt în CombatTuning; flip/magazine/pivot/model sunt în WeaponDefinition; impact/throw/pickup/hit-stop în PhysicalWeaponSettings. Verifică asseturile, nu doar valorile implicite C#.

### Style scoring — milestone 0.2

`CombatScoreDirector` acordă puncte numai pentru eliminarea unui CombatEnemy atribuită unui PlayerCombat. DamageCause păstrează cauza și sursa inclusiv în explozii și barrel chains. Props și eliminările neatribuite nu punctează.

O singură categorie, aleasă la moarte: **GunThrow > Wallrun > Slide > Air > Base**. Punctaje implicite: 150 / 125 / 100 / 75 / 50. Combo pentru eliminări la mai puțin de 2.5 secunde realtime: x1, x1.5, x2 maxim; la exact 2.5 secunde se resetează. HUD afișează total și feed cu fade/rise; RunHud preia desenarea în Relay. Restartul resetează scorul. Shake diferențiat pentru foc, primul impact al armei și explozii; cameraIntensity=0 dezactivează efectele de cameră combat.

### Relay Breach — `Assets/VerticalSlice`

Namespace principal: `Jimmy.Run`.

- Obiectiv: colectează relay core, apoi intră în extraction. Există traseu sigur, traseu de traversal și traseu cu boosturi. Toate converg către core și extracție.
- 30–90 secunde pentru prima reușită este o țintă de design, nu o măsurătoare de playtest.
- `RunSession`: model de stare Ready → Running → Dead/Finished, cu Restarting. Evenimentele terminale duplicate sunt respinse.
- `GameFlow`: moarte, bounds/kill volumes, înghețarea jucătorului și reload complet asincron. Restartul resetează input, traversal, clock și întregul world state.
- Timer: `Time.realtimeSinceStartupAsDouble`; slow-motion nu îmbunătățește timpul. Pierderea focusului continuă să conteze.
- `LocalBestTimes`: PlayerPrefs, cheie implicită `jimmy.relay-breach.v1.best`; păstrează doar îmbunătățiri pozitive finite. Versiunea cheii trebuie schimbată când nivelul se schimbă incompatibil cu recordurile.
- `RunHud`, `RunTrigger`, `LevelRoute`, `RunSettings`: HUD, core/extraction/kill triggers, date de traseu și configurare.
- Profile: `Assets/VerticalSlice/Settings/Relay run.asset`, `Relay combat.asset`, `Relay sentry.asset`.

## Istoric verificabil

| Commit | Livrare |
| --- | --- |
| `16ff01e` | Movement Gym foundation |
| `4cbb125` | Vertical traversal |
| `708cab8` | Combat physics |
| `42f2f55` | Relay Breach vertical slice |
| `40fd80b` | Milestone 0.2: arme fizice, impact/ammo, flip reload, scoring și feedback |

Documentele de milestone păstrează afirmații istorice precum „uncommitted”, „HEAD remains 42f2f55”, „unlimited ammunition”, „no scoring”, F4 activation și R reset. Acestea nu descriu starea curentă. Pentru comportamentul actual, pornește de aici, apoi verifică implementarea și asseturile; `GunFlipReload.md` și `StyleScoringAndJuice.md` descriu etapele recente.

## Validare și limite

Rapoarte locale existente, inspectate la crearea contextului:

| Raport din Logs | Passed / total |
| --- | --- |
| m2-tests.xml | 30 / 30 |
| m3-tests.xml | 53 / 53 |
| m4-tests.xml | 66 / 66 |
| v02-tests.xml | 82 / 82 |
| throw-fix-tests.xml | 85 / 85 |
| impact-verified-tests.xml | 91 / 91 |
| gun-flip-tests.xml | 96 / 96 |
| reload-input-tests.xml | 96 / 96 |
| style-tests.xml | **107 / 107**, zero failed |

Ultimul raport este din **14 octombrie 2026**. Nu s-au rulat teste noi pentru acest document. Rapoartele istorice nu garantează starea unei sesiuni Unity active sau a unor modificări viitoare.

Testele sunt în `Assets/{MovementGym,CombatGym,VerticalSlice}/Tests/Editor`; unele teste intră efectiv în Play Mode. Pentru suita completă, documentația folosește Unity batchmode, `-runTests -testPlatform EditMode -testFilter 'Jimmy.*'`, cu testResults/logFile. **Nu adăuga -quit comenzii de teste.** Dacă editorul principal este deschis, practica anterioară este o copie de validare sincronizată, pentru a evita lockul proiectului. Nu presupune că acea copie mai există sau că este actualizată.

`Assets/Editor/McpBridgeServer.cs` ascultă pe localhost:8080 și implementează doar `/hierarchy`, cu numele obiectelor root din scena activă. Alte rute, inclusiv `/logs`, returnează `{}`; aceasta nu demonstrează absența erorilor. Verifică logurile Unity și rapoartele de compilare/testare.

Rămâne necesar playtestul vizual: feel movement/boost/swing, toate traseele Relay, throw lângă pereți și în jos, recuperarea armei cu ammo păstrată, întreruperea reloadului, HUD/combo, confort shake/slow-motion, corpuri/fracturi și performanță. Nu există dovadă în materialele inspectate că acest playtest complet a fost încheiat.

Limite curente: greybox, modele/poziții/pivoți de armă de finisat, audio/animare nefinale, inamici fără navigație mobilă, fără multiplayer, fără level editor și fără ragdoll articulat. Nu este stabilit aici un milestone următor aprobat.

## Reguli practice pentru continuare

1. Verifică statusul Git și eventualele instrucțiuni AGENTS.md înainte de editare; păstrează modificările utilizatorului.
2. Nu regenera scene/prefaburi ca rutină. Builder-ele păstrează conținutul existent și nu sunt un reset tool.
3. Păstrează o singură autoritate pentru movement și pentru clock. Nu reseta ammo/cooldown la equip sau recovery și nu crea arme înlocuitoare la schimbarea slotului.
4. Păstrează compatibilitatea referințelor serializate și a fișierelor .meta; numele PhysicalPistolPilot are încă acest rol.
5. Rulează verificări potrivite modificării și distinge între teste automate, compilare și evaluare manuală.
6. Meniuri disponibile: Jimmy > Movement Gym > Create Missing Gym / Add Vertical Traversal / Add Combat Gym / Create Physical Pistol Pilot Settings; Jimmy > Vertical Slice > Create Relay Breach.
7. Citește documentația detaliată din Docs când lucrezi la un subsistem și actualizează acest context după schimbări majore. Nu trata recomandările de playtest ca muncă deja realizată.

## Prompt scurt pentru un chat nou

> Lucrăm la JIMMY în D:/Work/Jimmy_Unity/JIMMY, Unity 6000.6.0f1. Citește Docs/PROJECT_CONTEXT.md și verifică starea Git înainte de modificări. Starea de referință este milestone 0.2, commit 40fd80b: movement/traversal, combat fizic pentru toate armele, ammo per instanță, flip reload, style scoring și Relay Breach. Comenzi actuale: R reload, T reset/restart, E pickup, G throw, H stow; fără activare F4. Ultima suită salvată: 107/107 la 14 octombrie 2026; playtestul vizual complet rămâne neconfirmat. Continuă pe baza cerinței mele următoare și păstrează schimbările locale existente.

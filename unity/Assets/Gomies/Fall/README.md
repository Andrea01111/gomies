# Module Fall — phase de chute

Port de `prototype/js/tube.js`, `fall.js` et de la partie chute de `ai.js` (v0.4).
asmdef `Gomies.Fall` (références : `Gomies.Core`, `Gomies.Core.Data`, `Gomies.Rendering`). Aucune référence vers Character ni Arena.

| Fichier | Rôle |
|---|---|
| `Runtime/FallConfig.cs` | Réglages (= `CFG.tube`, `CFG.fall`, `CFG.landing`, `CFG.ai`). Asset optionnel `Resources/FallConfig`. |
| `Runtime/Tube/FallTube.cs` | Verre, plateau de départ + trappe iris, récif seedé (corail mural, bras rotatif, corail-cerveau, corail-table), portes, bulles. |
| `Runtime/Tube/CoralFactory.cs`, `ProcMesh.cs` | Géométries procédurales ; corail procédural si `coral1..4` manquent dans la `ModelLibrary`. |
| `Runtime/Driver/FallDriver.cs` | Un par camp : plateau → saut → chute → atterrissage, dégâts, murs, anti-coincement, chute PILE, fusion en vol, marqueur. |
| `Runtime/Driver/FallAiPilot.cs` | IA de chute (passages, bras, cerveaux, visée pile avec anticipation). |
| `Runtime/FallPhase.cs` | Orchestration : `Begin(seed)` (compte à rebours, Gomies sur le plateau), `Go()`, `End()`, événement `Event`. |
| `Runtime/FallFx.cs` | Éclaboussures de gelée, anneaux dorés, traînée turbo/plongeon. |
| `Runtime/Sandbox/*` | Bac à sable + remplaçants (moteur capsule, vue capsule, arène plate, clavier) pour tester la chute seule. |
| `Resources/FallShaders/*` | `Gomies/TubeGlass`, `Gomies/FallGlow`, `Gomies/FallBubble` (dans Resources : inclus au build). |

## Contrats

- `Core/Runtime/FallContracts.cs` (ce thread) : `IFallMotor` + `IFallMotorFactory` (implémentés par **Character**), `IArenaLanding` (implémenté par **Arena** ; `LandDrop` reprend le `Rigidbody` et la vue).
- `Core/Runtime/GomieContracts.cs` et `GrabContracts.cs` (thread personnage) : `IGomieView`, `IFallInput`, `IGomieViewFactory`, `IGrabService`.
- Le sol de l'arène doit être sur `Layers.ArenaFloor` : un contact = atterrissage.
- Émis : `GameEvents.RaiseGomieLanded`, `RaiseCameraShake`. La caméra lit `FallDriver.CameraMode` (Deck puis Fall) et `Heading`.

Si un service manque dans `Services` et que `FallPhase.useFallbacks` est coché, les remplaçants du bac à sable prennent le relais (sauf Attraper, simplement désactivé).

## Valider dans l'éditeur

1. **Tests** : Window > General > Test Runner > EditMode > `Gomies.Fall.Tests.EditMode` > Run All.
   Attendu : 3 tests verts (RNG identique au prototype, emplacements du plateau, récif seedé déterministe avec colliders dans le verre).
2. **Bac à sable** : nouvelle scène vide, objet vide + composant `FallSandbox`, Play.
   - Plan large sur le plateau rayé rose/crème, 2 Gomies (anneau cyan devant, rose en face) qui trépignent, compte à rebours 3 s.
   - Au GO, les 6 pétales dorés s'escamotent, chaque Gomie saute vers son côté de l'ouverture et tombe dans le tube.
   - Dans le tube : eau qui fonce avec la profondeur, graduations, bulles qui montent ; rangées de corail avec deux portes menthe ; bras rotatifs ; cerveaux turquoise qui renvoient fort ; tables menthe où le Gomie se pose, marche seul et saute au bord.
   - Clavier : ←/→ cap, ↑ avancer, Espace saut, Maj plongeon, E attraper, R rejouer avec un autre seed.
   - Un choc de corail fait culbuter et baisse les PV (HUD), jamais d'élimination.
   - Sortie du tube : un anneau cyan au sol montre l'impact prévu ; il devient **doré** au-dessus d'un de tes Gomies. Atterrir dessus : « Hit » et palier +1 dans le HUD.
   - Chute sans aucun choc : « parfait », un jumeau apparaît à côté.
   - Les deux Gomies qui se percutent en vol (après 1 s de chute) fusionnent.
   - 8 lâchers par camp, puis état `Exhausted`.
3. **Dans `Main.unity`** (Character et Arena fusionnés) : sous l'ancre `[Fall]`, ajouter `FallPhase` (+ `FallFx`), décocher `useFallbacks`, appeler `Begin(seed)` puis `Go()` depuis le flux de match.

## Différences assumées avec le prototype

- Monde aux mêmes coordonnées que Three.js (même seed = même récif) : vu d'Unity la scène est en miroir, sans effet sur le jeu.
- Rebond des coraux-cerveaux appliqué à la main (restitution 1,25 > 1, impossible avec un `PhysicsMaterial`).
- Les GLB de corail sont retournés si l'import glTF a inversé l'axe X (les branches doivent pointer vers le centre du tube).

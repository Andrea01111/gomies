# Module Character (`Gomies.Character`)

Le Gomie lui-même : corps physique, moteur, commandes 1 doigt, vue GLB animée, prise ✊.
Portage fidèle de `prototype/js/` : `phys.js` (gomieBody), `fall.js` (preStep, _standUp, _flip, jump, dive, _updateWalk),
`controls.js`, `gomie.js` (squash, wobble, anim procédurale, visage), `grab.js`. Réglages : `GomieTuning` (= CFG.fall,
CFG.controls, CFG.grab, MAT.gomie, ressort SQ), valeurs du prototype par défaut.

## Ce que le module fournit

| Type | Rôle | Contrat (Gomies.Core) |
|---|---|---|
| `GomieCharacter` | Rigidbody + moteur : `SetSteer`, `StandUp(cap)`, `Flip`, `Jump`, `Dive`, `SetPlatform` (marche auto + saut au bord), événement `Hit(collider, impact, normale)` | `IFallMotor`, via `IFallMotorFactory` |
| `GomieBodyFactory` | 2 sphères (±0,3 r, rayon 0,7 r), matériau gelée (fr 0,08, rebond 0,42, moyenne), détection continue | — |
| `GomieMotor` | la physique en fonctions pures (testées) | — |
| `FallGestures` / `PlayerFallInput` | tap = saut, double tap = plongeon, slide ↔ = cap, slide ↕ = caméra, doigt maintenu = avance ; souris = un doigt ; clavier ←/→ ↑/↓ Espace Maj E | `IFallInput`, `ICameraTarget` |
| `GomieView` | Root → Spin (rotation physique) → Lean → Squash × Tiers.R → gomie.glb + accessoire de palier ; anneau de camp, anneau PV, bulle de bouclier | `IGomieView`, via `IGomieViewFactory` |
| `GrabSystem` | Attraper / lâcher / se débattre, 5 s max, IA | `IGrabService` |
| `CharacterSandbox` | bac à sable de validation manuelle | — |

Les services sont enregistrés automatiquement (`CharacterServices`, `BeforeSceneLoad`) :
`Services.Get<IGomieViewFactory>()`, `Services.Get<IFallMotorFactory>()`, `Services.Get<IGrabService>()`.

## Conventions

- **Cap** (comme `ICameraTarget` et `main.js`) : radians, 0 = Gomie face à −Z, caméra derrière en +Z.
  En Unity (repère main gauche), **glisser vers la droite fait croître le cap**. Direction avant : `GomieMotor.Forward(cap)`.
- **Pitch** : sens du prototype (doigt vers le bas = positif, bras caméra abaissé), borné à ±0,45 rad.
- Les seuils des gestes sont en « dp » : px écran × 160 / `Screen.dpi` (`ControlsTuning.referenceDpi`).
- Modèle : face = +Z local. L'animation est calculée dans le repère glTF puis convertie comme glTFast
  (x → −x, quaternion (x, −y, −z, w)) : voir `GltfSpace`.
- Le collider ne se déforme jamais : squash/wobble sont visuels (wobble envoyé au shader via `GomieSkin.SetWobble`).

## Brancher dans la chute (module Fall)

```csharp
var motor = Services.Get<IFallMotorFactory>().Create(owner, pos, Tiers.Get(0).HitRadius, 4f, tuning.fall.angularDamping);
var view  = Services.Get<IGomieViewFactory>().Create(owner, 0, -1);
motor.Hit += OnCollide;                       // dégâts, plateformes (SetPlatform), atterrissage : côté Fall
Services.Get<IGrabService>().Bind(owner, motor, view);
// FixedUpdate : motor.SetSteer(new Vector3(input.Steer.x, 0, input.Steer.y), dt); motor.StandUp(input.Heading, dt);
// Update      : view.Root.position = body.position ; view.Tick(dt, state)
```

## Validation manuelle (éditeur)

1. **Test Runner > EditMode** : `Gomies.Character.Tests.EditMode` (38 tests : gestes, moteur, ressorts, repère glTF, pose, prise).
   Ces tests ont aussi été exécutés hors éditeur pendant le portage (logique pure), tous verts.
2. **Test Runner > PlayMode** : `Gomies.Character.Tests.PlayMode` (PhysX réel : plafond de chute, redressement + cap,
   saut/plongeon, normale et impact d'un contact, vue de secours, services). Jamais exécutés : à lancer à la première ouverture.
3. **Bac à sable** : nouvelle scène, un GameObject avec `CharacterSandbox` (assigner `library` = le ModelLibrary créé par
   Gomies > Setup pour voir le vrai modèle, sinon capsule), Play. À vérifier :
   - le Gomie tombe **debout** ; il ne tourne sur lui-même qu'en heurtant une boule rouge, puis se redresse et reprend son cap ;
   - slide ↔ (ou ←/→) : il pivote, la caméra le suit **derrière** ; slide ↕ : seule la caméra s'incline ;
   - doigt maintenu (ou ↑) : il avance devant lui ; tap/Espace : saut ; double tap/Maj : plongeon (bras collés, corps penché) ;
   - sur une plateforme verte : il marche seul et saute tout seul au bord ;
   - le Gomie rose passe près de toi : bouton E = Attraper (bras tendus, il te suit), E à nouveau = lâcher ; s'il t'attrape, E = se débattre ;
   - en l'air : bras écartés, bouche qui s'ouvre avec la vitesse ; au sol : gros squash puis respiration ; R = relancer.
4. Comparer avec le prototype (`prototype/`, `python3 -m http.server 8123`) : même sensation de chute, de virage et de rebond.

Points sensibles : noms des nœuds après import glTFast (`ArmL`, `ArmR`, `FootL`, `FootR`, `EyeL`, `EyeR`, `GlintL`, `GlintR`,
`PupilL`, `PupilR`, `MouthIn`) ; sens des bras si glTFast change sa conversion d'axes (inverser `GltfSpace.ToUnity`).

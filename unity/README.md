# Gomies — projet Unity

Portage du prototype Three.js (`prototype/`) vers Unity, mobile d'abord.
Le prototype reste la référence de gameplay tant que le portage n'est pas terminé.

- **Unity 6.7 LTS** (`6000.7.x`), **URP 17.x**, portrait 9:16, Android + iOS.
- Packages : URP, glTFast (import des `.glb`), Input System, Test Framework (voir `Packages/manifest.json`).
  URP est un paquet « cœur » : Unity aligne sa version sur l'éditeur à l'ouverture.

## Premier lancement (éditeur)

1. Unity Hub > Add > choisir le dossier `unity/`. Ouvrir avec Unity 6.7 LTS (si Hub propose une autre 6.x, accepter : les paquets se mettent à jour).
2. Attendre l'import (glTFast importe les `.glb` de `Assets/Gomies/Art/Models`).
3. Menu **Gomies > Setup > Tout configurer**. Le menu :
   - crée l'asset URP mobile (`Assets/Gomies/Settings/`) et l'assigne (Graphics + Quality) ;
   - écrit les couches physiques (voir « Couches »), la gravité `-30`, le pas fixe `1/120` ;
   - règle le Player (portrait, nom, identifiant `com.gomies.game`, IL2CPP, ARM64) ;
   - crée `GameConfig`, `ModelLibrary` et la scène `Assets/Gomies/Scenes/Main.unity`, et l'ajoute aux Build Settings.
4. Ouvrir `Main.unity`, Play. Voir « Valider le socle » plus bas.

Chaque étape existe aussi seule dans le menu **Gomies > Setup** (relançable sans risque).

## Arborescence et modules

Une **asmdef par module**, pas d'asmdef racine. Chaque module vit dans `Assets/Gomies/<Module>/`
(`Runtime/`, `Tests/EditMode/`, `Tests/PlayMode/`) avec le namespace `Gomies.<Module>`.

| Dossier | asmdef | Rôle | Propriétaire |
|---|---|---|---|
| `Core/Data` | `Gomies.Core.Data` (C# pur, `noEngineReferences`) | `Owner`, `Tiers`, `MatchResult` | socle |
| `Core/Runtime` | `Gomies.Core` | `GameEvents`, contrats (`IArenaSim`, `ICameraTarget`, `ISpellLevels`), `Services`, `Layers`, `ShaderIds`, `Palette`, `GameConfig`, `GameBootstrap` | socle |
| `Meta/Runtime` | `Gomies.Meta` | profil joueur, cartes, coffres, boutique, ligues (portage de `prototype/js/meta`) | socle |
| `Rendering/Runtime` + `Rendering/Shaders` | `Gomies.Rendering` | `CameraRig`, `GomieMaterials`, `ModelLibrary`, `SkyGradient`, shaders | socle |
| `Editor` | `Gomies.Editor` | menu Gomies > Setup | socle |
| `Character` | `Gomies.Character` | Gomie (corps, moteur, gestes, vue, Attraper) | thread personnage |
| `Fall` | `Gomies.Fall` | tube, obstacles, plateau de départ, chute | thread chute |
| `Arena` (+ `Arena/Core` C# pur) | `Gomies.Arena`, `Gomies.Arena.Core` | cuvette, fusions, IA, pression | thread arène |
| `Art/Models` | — | `.glb` du prototype, décodés (le prototype les stocke en base64) | socle |

Règle de dépendance : `Core.Data` ← `Core` ← (`Meta`, `Rendering`) ← (`Character`, `Fall`, `Arena`).
Les modules de gameplay ne se référencent pas entre eux : ils passent par les contrats de `Gomies.Core`
et par `Services` / `GameEvents`.

## Interfaces communes (`Gomies.Core`)

### Données (C# pur)
- `Owner { You, Ai }` + `OwnerUtil.Opponent()`, `.Key()` (`"you"`/`"ai"`).
- `Tiers.All[i]` : `Name`, `R` (échelle visuelle), `HitRadius` (= `R * 0.42`), `Hp`, `Attack?` (`Damage`, `Cooldown`, `Range`), `Points`.
  `Tiers.DropTier = 0`, `Tiers.FinalTier = 6` (GOMYSSAH), `Tiers.Accessory[i]` (nom du GLB d'accessoire).
- `MatchResult { win, reason, scoreYou, scoreAi, stats }` : envoyé à la méta en fin de partie.

### Événements (`GameEvents`)
Abonnement dans `OnEnable`, désabonnement dans `OnDisable`. Tous en `(Owner, int tier, Vector3 pos)` sauf indiqué.

| Événement | Émis par | Écouté par |
|---|---|---|
| `GomieLanded` | Fall | HUD, audio, stats |
| `GomieSpawned` | Arena | HUD |
| `GomieMerged` (nouveau palier) | Arena | HUD, score, caméra, méta (stats) |
| `GomieDied` | Arena | HUD, stats |
| `ScoreAdded (owner, pts, pos)` | Arena / match | HUD |
| `PhaseChanged (MatchPhase)` | flux de match | caméra, HUD, modules |
| `MatchEnded (MatchResult)` | flux de match | Meta (`MetaStore.ReportMatch`) |
| `CameraShake (float)` | tous | `CameraRig` |

### Contrats
- `IArenaSim` (implémenté par Arena, enregistré via `Services.Register<IArenaSim>(this)`) :
  `Spawn(owner, tier, pos, popVy)`, `LandDrop(owner, tier, pos, vel) → bool fusion`, `CountByTier(owner)`, `BestTier(owner)`, `Radius`.
- `ICameraTarget` (implémenté par le pilote du Gomie du joueur) : `Position`, `Heading` (rad), `Pitch` (rad), `Mode` (`Deck`/`Fall`/`Arena`).
  Brancher avec `CameraRig.Instance.SetTarget(target)` ; `null` = plan arène.
- `ISpellLevels` (implémenté par Meta, `Services.Get<ISpellLevels>()`) : `SpellMultiplier(owner, cardId)` = `1 + 0,06 × (niveau − 1)`.
  Pour l'IA, le niveau vient de la ligue du joueur (`League.aiLevel`).
- `Services` : registre `Register/Get/TryGet/Unregister`, vidé à chaque Play.

### Couches physiques (`Layers`)
`6 Gomie`, `7 ArenaFloor`, `8 Tube`, `9 Obstacle`, `10 Platform`, `11 Trigger`. Utiliser les constantes, jamais de chaînes.

### Shaders (`ShaderIds`)
| Shader | Usage | Propriétés |
|---|---|---|
| `Gomies/Jelly` | corps des Gomies : toon 3 bandes, rim gummy, paillettes, wobble des sommets, passe d'outline couleur du camp | `_BaseColor`, `_OwnerColor`, `_OutlineWidth`, `_Wobble`, `_Seed`, `_Sparkle`, `_Flash` |
| `Gomies/Toon` | décor, membres, accessoires | `_BaseColor`, `_Flash` |
| `Gomies/Glow` | halos, projectiles, anneaux (unlit additif) | `_BaseColor`, `_Intensity` |

Valeurs par instance via `MaterialPropertyBlock` (`GomieMaterials.SetWobble`, `SetOwner`, `SetFlash`).
Le temps de l'animation vient de `_Time` (Unity) ; `_Seed` désynchronise les Gomies.

### Paramètres globaux
`GameBootstrap` (premier objet de `Main.unity`) applique `GameConfig` : gravité `-30`, pas fixe `1/120`,
`maximumDeltaTime 0.05`, 60 FPS, brouillard. `GameBootstrap.Config` donne la config aux modules.
Les réglages propres à un module restent dans son ScriptableObject (`GomieTuning`, etc.).

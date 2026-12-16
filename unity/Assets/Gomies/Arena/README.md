# Module Arena — arène v0.4 et fusions

Portage de `prototype/js/arenaSim.js`, `pressure.js` et de la partie arène de `ai.js`.
Règles validées (mélange **A + D + C**, voir la mémoire projet `arena.md`) :

- **A · cuvette partagée** : les deux camps se mélangent, seules les fusions entre Gomies du même camp comptent.
- **D · cible mobile** : la cuvette tourne comme un manège (le sens s'inverse toutes les 24 s). Une chute **pile** sur un de ses Gomies le fait monter d'un palier (`Landing.AnyTier = true` : n'importe quel palier ; `false` : jumeau seulement). À côté : rien, plus une petite flaque qui englue tes propres Gomies.
- **C · pression Tetris** : chaque chute pile envoie un parasite à l'adversaire, une série de 2 envoie une gelée, une fusion qui crée un Gomax ou plus envoie un parasite. Au-delà de 4 parasites, le bruit devient de la gelée.
- **Fusions Suika** : deux Gomies identiques du même camp → palier suivant (swipe du joueur ; filet de sécurité : une paire collée 8 s fusionne seule). Couleur bonbon conservée, fusions bonus (bouclier, dégâts, énergie) dès le palier 2.
- **Victoire** : le premier GOMYSSAH.

## Structure

| Dossier | asmdef | Contenu |
|---|---|---|
| `Core/` | `Gomies.Arena.Core` (C# pur, `noEngineReferences`) | `ArenaRules` (cœur), `ArenaPressure`, `ArenaAi`, `ArenaConfig` (valeurs du prototype), contrats `IGomieHandle` / `IGomieSpawner` / `ArenaFeedback` |
| `Runtime/` | `Gomies.Arena` | `ArenaSimBehaviour` (composant de scène), `ArenaGomie` (Rigidbody ↔ cœur), `ArenaGomieView` (vrai modèle GLB ou pilule), `ArenaBowl` (cuvette 3D + collider `ArenaFloor`), `ArenaFx`, `ArenaInput` (glisser-fusionner), `ArenaDropProbe` + `ArenaDebugHarness` (banc d'essai), `ArenaIntegration` (`IArenaLanding`, adaptateur de la vue Character) |
| `Editor/` | `Gomies.Arena.Editor` | menu **Gomies > Arène** |
| `Tests/EditMode/` | `Gomies.Arena.Tests.EditMode` | 27 tests des règles |

Le cœur ne connaît ni `Rigidbody` ni `Transform` : il travaille dans le repère local de l'arène et parle aux Gomies via `IGomieHandle`. Toute la logique est donc testable sans éditeur.

## Branchements

- **Fall** : `Services.Get<IArenaLanding>()` (`Core/Runtime/FallContracts.cs`). `LandDrop` reprend le `Rigidbody` et la vue, `TargetAt` / `FeedTargets` pour le marqueur doré et l'IA, `Spawn` / `SpawnTwin`. Le sol est sur la couche `ArenaFloor`.
- **Character** : si une `IGomieViewFactory` est enregistrée, l'arène l'utilise pour chaque nouveau Gomie (adaptateur `CharacterViewVisual`). Sinon `ArenaGomieView` prend le modèle `gomie` de la `ModelLibrary` (GomieSkin + accessoire du palier), et à défaut une pilule procédurale.
- **Flux de match** : `ArenaSimBehaviour.Victory`, `Landed`, `BonusGained`, `EnergyGained`, `NoiseReceived`, `FxPlayed` (pour le son) ; `CastSpell` pour les sorts de l'IA (l'énergie reste côté match). `GameEvents` : `GomieSpawned`, `GomieMerged`, `GomieDied`, `ScoreAdded`, `CameraShake`.
- **Réglages** : **Gomies > Arène > Créer la config**, puis glisser l'asset dans `ArenaSimBehaviour`. Sans asset, valeurs du prototype.

## Validation manuelle (éditeur)

Les sessions cloud n'ouvrent pas l'éditeur : le cœur est compilé et testé hors Unity (27/27), la couche Unity a été vérifiée seulement à la compilation contre une API Unity simulée. À faire une fois dans Unity 6.7 :

1. Ouvrir `unity/`, laisser compiler. **Console sans erreur** (sinon me renvoyer la première).
2. **Gomies > Setup > Tout configurer** (si pas déjà fait), puis **Gomies > Arène > Banc d'essai** et **Play**.
3. **Tests** : Window > General > Test Runner > EditMode > `Gomies.Arena.Tests.EditMode` > Run All → 27 verts.
4. **Scénario auto** : bouton « A · Scénario auto » (ou touche A) → la console doit finir par `[ArenaAuto] 9/9 OK`.
5. Vérifs à l'œil :
   - la cuvette est un bol (fond plat en damier, pente bleue, rebord rose), le liseré doré tourne et les Gomies posés tournent avec lui, puis changent de sens vers 24 s ;
   - « 1 · Chute pile » : le P'tit Gom tombe sur ton plus gros Gomie, gerbe dorée, il monte d'un palier, un parasite gris apparaît chez l'IA ;
   - « 2 · Chute ratée » : une flaque verte apparaît, tes Gomies dedans ralentissent ;
   - glisser un de tes Gomies (doigt / souris) et le **relâcher sur son jumeau** → fusion avec aspiration et giclée ;
   - « 4 · Tour IA » à côté de ton Gomie (palier 2+) : les tours se tirent dessus, barre de vie, élimination ;
   - aucun Gomie ne sort de la cuvette, même après « W · Onde ».
6. Dans `Main.unity` : **Gomies > Arène > Installer dans la scène** pose l'arène sur l'ancre `[Arena]` (ajuster sa position au décor).

## Écarts connus avec le prototype

- Les barrières rebondissent mathématiquement (comme le prototype) : elles n'ont pas de collider.
- Les sons ne sont pas joués ici : écouter `FxPlayed`.
- L'IA d'arène rapproche ses paires et les laisse fusionner par le filet de sécurité (8 s), comme le prototype.

## Mode réseau (duel en ligne)

`Runtime/ArenaNet.cs` fait d'`ArenaSimBehaviour` un `INetArena` (contrat dans `Core/Data/NetArenaContracts.cs`), piloté par le module `Online` :
- **hôte** (siège A) : simulation normale ; les gestes de l'invité arrivent par `ApplyRemoteLanding` / `ApplyRemoteMerge` / `ApplyRemoteDrag`
  (camp `Ai`, positions ramenées dans la cuvette) et l'état part 10 fois par seconde via `Capture` ;
- **invité** (siège B) : réplique (`Replica`), pas de physique ; corps cinématiques interpolés depuis `ApplySnapshot`, ses atterrissages
  et glisser sont envoyés à l'hôte (`LocalLanding`, `LocalDrag`) au lieu d'être simulés. `ArenaRules` suit un glisser par camp.

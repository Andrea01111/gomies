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
   - crée `GameConfig`, `ModelLibrary` (liste des `.glb`), le ciel, le post-process (ACES + exposition 1.22 comme le prototype, léger bloom)
     et les scènes `Main.unity` (vide, points d'ancrage `[Fall]`, `[Arena]`, `[UI]`) et `Showcase.unity` (vitrine de validation), ajoutées aux Build Settings.
4. Ouvrir `Showcase.unity`, Play. Voir « Valider le socle » plus bas.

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
| `Spells` (+ `Spells/Core` C# pur, `Spells/Integration`) | `Gomies.Spells`, `Gomies.Spells.Core`, `Gomies.Spells.Integration` | sorts en partie : cartes de la collection, énergie, effets (voir `Spells/README.md`) | thread sorts |
| `Feedback` (+ `Feedback/Data` C# pur) | `Gomies.Feedback`, `Gomies.Feedback.Data` | audio (sons, musique, vent) et effets visuels (particules, pulse post-process) | thread audio/FX |
| `Match` (+ `Match/Core` C# pur) | `Gomies.Match`, `Gomies.Match.Core` | IA (niveaux de difficulté), modes (classé, duel IA, entraînement), matchmaking, boucle menu → fin, HUD — voir `Match/README.md` | thread IA et modes |
| `UI` | `Gomies.UI` (+ `Gomies.UI.Editor`) | interface hors partie : accueil, collection, coffres, boutique, quêtes, profil, ligues, réglages, fin de partie | thread interface |
| `Options/Data` | `Gomies.Options.Data` (C# pur) | traductions (`Loc`, tables par clé, langues, formats), réglages (`PlayerOptions`, `OptionsRules`) | thread traductions |
| `Options/Runtime` | `Gomies.Options` | `OptionsStore` : réglages de l'appareil (PlayerPrefs), langue de l'appareil, tables chargées depuis `Resources/GomiesLang` | thread traductions |
| `Clips` (+ `Clips/Core` C# pur) | `Gomies.Clips`, `Gomies.Clips.Core` (+ `Gomies.Clips.Editor`) | clips verticaux des meilleurs moments : capture, montage, MP4 / GIF, partage natif (plugins Android / iOS) | thread clips |
| `Referral` (+ `Referral/Core` C# pur) | `Gomies.Referral`, `Gomies.Referral.Core` (+ `Gomies.Referral.Editor`) | parrainage : codes, backend simulé / serveur, liens d'invitation (règles dans `Meta/Data/Referrals.cs`) | thread clips |
| `Online` (+ `Online/Core`, `Online/Server` C# pur) | `Gomies.Online`, `Gomies.Online.Core`, `Gomies.Online.Server` (+ `Gomies.Online.Editor`) | comptes (invité, Apple/Google), profil côté serveur, duel en ligne (matchmaking, relais, synchro, arbitre anti-triche), mode simulé sans serveur — voir `Online/README.md` et `server/README.md` | thread duel en ligne |
| `Performance` (+ `Performance/Core` C# pur) | `Gomies.Performance`, `Gomies.Performance.Core` (+ `Gomies.Performance.Editor`) | qualité adaptative mobile : palier de l'appareil (Low / Medium / High), réglages URP à l'exécution, résolution dynamique, budgets et mesures, caméra au repos derrière les menus — voir `Assets/Gomies/Performance/README.md` | thread performance |
| `Art/Models` | — | `.glb` du prototype, décodés (le prototype les stocke en base64) | socle |

Règle de dépendance : `Core.Data` ← `Core` ← (`Meta`, `Rendering`) ← (`Character`, `Fall`, `Arena`, `Spells`, `Feedback`, `Match`, `UI`).
Le flux de match pilote les modules via `IMatchParticipant` et s'expose via `IMatchContext` (`Core/Runtime/MatchContracts.cs`).
Les modules de gameplay ne se référencent pas entre eux : ils passent par les contrats de `Gomies.Core`
et par `Services` / `GameEvents`. Seule exception : `Gomies.Spells.Integration`, la colle qui branche les sorts sur Fall et Arena.
`Gomies.Options.Data` (C# pur, ne dépend que de `Core.Data`) peut être référencé par n'importe quel module qui affiche du texte (comme `Core.Data`).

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

`GameFeedback` (`Core/Runtime/FeedbackEvents.cs`) porte les retours « fins » qui ne sont pas des faits de partie :
`Impact(force, pos)` (boing), `Splat(force, pos, couleur)`, `ProjectileFired/Hit`, `SpellCast`, `Countdown(3,2,1,0)`, `Ui(UiSound)`, `Wind(0..1)`.
Les modules de gameplay les émettent sans dépendre de l'audio.

### Contrats
- `IArenaSim` (implémenté par Arena, enregistré via `Services.Register<IArenaSim>(this)`) :
  `Spawn(owner, tier, pos, popVy)`, `LandDrop(owner, tier, pos, vel) → bool fusion`, `CountByTier(owner)`, `BestTier(owner)`, `Radius`.
- `ICameraTarget` (implémenté par le pilote du Gomie du joueur) : `Position`, `Heading` (rad), `Pitch` (rad), `Mode` (`Deck`/`Fall`/`Arena`).
  Brancher avec `CameraRig.Instance.SetTarget(target)` ; `null` = plan arène.
- `ISpellLevels` (implémenté par Meta, `Services.Get<ISpellLevels>()`) : `SpellMultiplier(owner, cardId)` = `1 + 0,06 × (niveau − 1)`.
  Pour l'IA, le niveau vient de la ligue du joueur (`League.aiLevel`).
- `ISpellCaster` (implémenté par Spells, `Services.Get<ISpellCaster>()`) : énergie, `CanCast`/`TryCast(owner, slot)`, `Power` (niveau figé), événement `SpellCast`.
- `Services` : registre `Register/Get/TryGet/Unregister`, vidé à chaque Play.

- `IMatchLauncher` (implémenté par le futur flux de match, `Services.Register<IMatchLauncher>(this)`) : `StartMatch()`, `QuitToMenu()`.
  L'interface l'appelle depuis COMBAT, REJOUER et MENU. Fin de partie attendue : `GameEvents.RaiseMatchEnded(result)` puis `RaisePhaseChanged(MatchPhase.End)`.

- `IPerformanceInfo` (implémenté par `Gomies.Performance`, `Core/Data/PerformanceContracts.cs`) : palier (`QualityTier`), FPS visé,
  part des particules, économie de batterie, événement `LowMemory`. Les modules lisent la façade `Perf` (`Core/Runtime/Perf.cs`) :
  `Perf.Count(n)` pour les particules, `Perf.FrameRate(fallback)` (déjà utilisé par `GameBootstrap`).

- `IPlayerOptions` (implémenté par `Gomies.Options`, `Core/Runtime/OptionsContracts.cs`) : langue, taille du texte, mode daltonien,
  animations / secousses réduites, vibrations. Les modules lisent `Accessibility` (valeurs par défaut sans Options) :
  `Accessibility.ShakeScale` (déjà appliqué par `CameraRig.AddShake`), `Accessibility.ReduceMotion`, `Accessibility.Haptic()`,
  `Palette.You` / `Palette.Ai` (suivent le mode daltonien, `OwnerColors` dans `Core.Data`).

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

## Méta-progression (`Gomies.Meta.Data` + `Gomies.Meta`)

Portage 1:1 de `prototype/js/meta` (modèle Clash Royale choisi par Andrea : niveaux de cartes = bonus en partie, IA calée sur la ligue).

- `Meta/Data` (C# pur, réutilisable par un futur serveur) : `Catalog` (cartes, ligues, coffres, skins, boutique fictive),
  `PlayerProfile` (sérialisable `JsonUtility`), `Rules` (fonctions pures `(profil, entrée, now, rng) → RuleResult`, ne modifient jamais le profil reçu).
- `Meta/Runtime` : `MetaStore` (façade), `IProfileAdapter` → `LocalProfileAdapter` (JSON dans `persistentDataPath`, profil illisible mis de côté),
  `OnlineProfileAdapter` (le serveur fait foi : actions envoyées au serveur qui exécute les mêmes `Rules`, cache pour le hors-ligne,
  import unique du profil invité). `MetaStore` choisit l'adaptateur à l'`Init` selon les services du module `Online`, et recharge au changement de compte.

```csharp
await MetaStore.Instance.Init();                       // charge ou crée le profil, branche ISpellLevels + MatchEnded
MetaStore.Instance.Changed += RefreshUi;
var res = await MetaStore.Instance.Act(MetaActions.UpgradeCard, new ActionArgs { cardId = "shield" });
if (!res.Ok) Toast(res.error);
float k = Services.Get<ISpellLevels>().SpellMultiplier(Owner.You, "shield"); // en partie
GameEvents.RaiseMatchEnded(result);                    // fin de partie → récompenses (MetaStore.MatchReported)
```
Actions : `reportMatch`, `startUnlock`, `openChest`, `claimFree`, `upgradeCard`, `buySkin`, `equipSkin`, `buyDaily`, `buyOffer`, `rename`, `claimQuest`.

**Quêtes du jour** (`Meta/Data/Quests.cs`) : 3 objectifs tirés par jour UTC (`profile.quests`), avancés par `ActionTable` après une action réussie
(fin de partie : duels, victoires, fusions, chutes parfaites, éliminations, palier Gomax ; amélioration ; coffres ouverts),
réclamés avec `claimQuest` (or, gemmes, XP) ; +10 gemmes quand les 3 sont réclamées. Ajouté sans changer de schéma (champ absent = tiré au chargement).
Minuteurs de coffres accélérés (`Catalog.DemoTimeScale` = 1 h → 1 min). Boutique fictive, aucun paiement.

## Rendu (`Gomies.Rendering`)

- `ModelLibrary.Active.Get("gomie", parent)` : clone d'un `.glb`, matériaux remplacés selon le contrat de noms (`GomieMaterials.Convert`).
- `new GomieSkin(model, candy, owner)` : corps Jelly + membres teintés ; `SetWobble`, `SetCandy`, `SetOwner`, `SetFlash`, `SetOutlineWidth`.
- `GomieMaterials.Toon(color)`, `.Unlit(color)`, `.Glow(color, intensity)`, `.JellyShared` : matériaux partagés par couleur.
- `CameraRig` (sur la Main Camera) : portage de `_updateCamera` (plateau, chute → visée, arène fixe), secousse amortie.
  Les réglages caméra sont dans `GameConfig` (section « Caméra »).
- `SocleShowcase` : vitrine de validation uniquement (pas du gameplay).

## Valider le socle dans l'éditeur

Les sessions cloud n'ont pas d'éditeur Unity : rien n'a été compilé ni rendu. À vérifier à la première ouverture :

1. **Console sans erreur** après import (C# et shaders). En cas d'erreur de shader URP, noter la version d'URP affichée par le Package Manager.
2. **Gomies > Setup > Tout configurer** : la console affiche « ModelLibrary : 27 modèles » et aucune erreur « GLB non importés ».
3. **Showcase.unity > Play** :
   - 7 Gomies alignés du P'tit Gom au GOMYSSAH (taille croissante, accessoires antenne → auréole), gelée colorée avec reflet et paillettes,
     outline cyan (toi) / rose (IA) alternée, anneau lumineux au sol ;
   - décor (tour, podium, coraux, cristal…) en toon 3 bandes, ombres douces, ciel en dégradé ;
   - Espace / clic / tap : les Gomies tremblent (wobble) et la caméra secoue ; C (ou 2e doigt) : bascule plan arène / caméra de chute qui tourne.
4. **Window > General > Test Runner > EditMode > Run All** : `Gomies.Meta.Tests` (règles, coffres, boutique, sauvegarde) au vert.
5. Build Android de test (facultatif) : File > Build Profiles > Android, scène `Main` en premier.

Points sensibles, si quelque chose ne va pas : nom des nœuds glTF après import (le contrat attend `Body`, `EyeL`, `ArmLMesh`…),
réglages URP écrits par nom de champ sérialisé (un avertissement « Réglage absent » indique un champ renommé, à régler à la main).

## Fichiers `.meta`

Sans éditeur, lancer `python3 unity/tools/gen_meta.py` après avoir ajouté des fichiers : il crée les `.meta` manquants
(dossiers, `.cs`, `.asmdef`, `.shader`, `.hlsl`) avec des GUID déterministes (dérivés du chemin), donc identiques d'une session à l'autre.
Les `.meta` des `.glb` sont créés par l'éditeur à l'import : les committer à la première ouverture.

## Phase de chute (module `Fall`)

Détails et validation manuelle : [`Assets/Gomies/Fall/README.md`](Assets/Gomies/Fall/README.md).
Contrats de la chute dans `Core/Runtime/FallContracts.cs` : `IFallMotor` / `IFallMotorFactory` (Character),
`IArenaLanding` (Arena, avec reprise du `Rigidbody` et de la vue à l'atterrissage).

## Personnage (`Gomies.Character`)

Détails, conventions et validation : [`Assets/Gomies/Character/README.md`](Assets/Gomies/Character/README.md).
Contrats ajoutés dans `Gomies.Core` (partagés par Character, Fall et Arena) :
- `GomieContracts.cs` : `IGomieView`, `GomieAnimState` / `GomieAnimMode`, `IFallInput`, `IGomieViewFactory`.
- `FallContracts.cs` (propriétaire : thread chute) : `IFallMotor`, `IFallMotorFactory`, `FallPlatform`, `IArenaLanding`.
- `GrabContracts.cs` : `IGrabService` (bouton ✊), `GrabStatus`, `GrabEnd`.

Implémentations enregistrées au lancement : `Services.Get<IGomieViewFactory>()` (vue GLB), `Services.Get<IFallMotorFactory>()`
(`GomieCharacter`), `Services.Get<IGrabService>()` (`GrabSystem`). Entrée joueur : `PlayerFallInput` (`IFallInput` + `ICameraTarget`).
Cap : 0 = face à −Z, glisser à droite = cap croissant.

## Audio et effets visuels (`Gomies.Feedback`)

Tout est **généré au lancement** : aucun fichier audio ni texture à licencier. L'objet persistant `[Feedback]`
(AudioManager + FxManager) est créé automatiquement, rien à poser dans les scènes. Réglages : `Feedback/Resources/GomiesFeedback.asset`.

- **Sons** : portage 1:1 du `Sfx` WebAudio du prototype (`boing`, `plip` par palier, `splat`, `pew`, `ding`, `tick`, `go`, `win`, `lose`, `spell`, vent)
  + nouveaux : jackpot du GOMYSSAH, 6 sons d'interface. Synthé C# pur (`Feedback/Data/Synth.cs`) rendu sur un thread de fond (~0,5 s au total).
- **Musique** : deux boucles de 8 mesures générées (`MusicComposer`) : menu (92 BPM, cloches) et partie (124 BPM, batterie + mélodie), fondu de 1,2 s.
- **Remplacer par de vrais fichiers** (libres de droits) : dans `GomiesFeedback.asset`, « Remplacements » (son + palier) ou `menuMusic` / `matchMusic`.
- **Réglages joueur** : `Services.Get<IFeedbackSettings>()` → `Muted`, `MusicVolume`, `SfxVolume`, `ShakeScale` (0 = secousses coupées), sauvés dans PlayerPrefs.
- **Effets** (ParticleSystem configurés par code, un draw call par effet) : gouttes de gelée facettées (shader `Gomies/Goo`, toon + reflet),
  étincelles additives, anneaux au sol, confettis de victoire. Mêmes paramètres que les `fx.goo.burst` du prototype.
- **Post-process** : vignette légère ajoutée au profil de base (Setup) ; « pulse » sur fusions ≥ palier 3 et victoire
  (bloom, saturation, exposition, aberration discrète) via un Volume runtime. Tout reste dans la passe uber d'URP (mobile).
- **Secousse caméra** (`CameraRig`) : même amplitude et amortissement que le prototype, bruit de Perlin + léger roulis.

| Événement | Son | Effet |
|---|---|---|
| `GomieLanded` | splat + boing | gouttes bonbon + camp, anneau |
| `GomieMerged` | plip du palier (+ jackpot au GOMYSSAH) | 2 jets de gouttes, étincelles, anneau, pulse ≥ palier 3 |
| `GomieDied` | splat fort | gros jet de gouttes |
| `ScoreAdded` (toi) | ding | — |
| `PhaseChanged` | Home → musique menu, Deck → musique partie, End → silence | nettoyage au début de partie |
| `MatchEnded` | win / lose | confettis + pulse si victoire |

### Valider l'audio et les effets dans l'éditeur

1. Relancer **Gomies > Setup > Tout configurer** (ajoute la vignette au profil post-process).
2. Ouvrir `Showcase.unity`, Play. Console : « Audio prêt (… ms) », aucune erreur de shader `Gomies/Goo`.
3. Touches de test (Showcase uniquement, éditeur ou build de dev) : **1–7** fusion du palier 0 à 6 (au 7 : jackpot, confettis, pulse),
   **L** atterrissage, **K** mort, **P** tir + impact, **B** rebond, **G** sort, **T** compte à rebours, **W / X** victoire / défaite,
   **U** sons d'interface un par un, **M** musique menu → partie → aucune, **V** (maintenir) vent. Mobile : tap à 3 doigts = fusion.
4. Vérifier : gouttes facettées qui rebondissent au sol, étincelles dorées, anneau au sol, secousse sans saccade, son panoramique gauche/droite.
5. Test Runner > EditMode : `Gomies.Feedback.Tests` (synthé : bornes, déterminisme, boucles sans couture) au vert.

Extraits à écouter sans Unity : `audio/` dans les fichiers du projet (planche de sons, deux musiques en double boucle).

## Interface (`Gomies.UI`)

UI Toolkit construit **entièrement en C#** (pas d'UXML/USS) : `MetaUI` (sur `[UI]` de `Main.unity`, avec `UIDocument`) monte la barre du haut,
5 onglets (Boutique, Collection, Combat, Quêtes, Profil), les pages (chemin des ligues), les fenêtres (coffres, cartes, confirmations, niveau, ligue)
et l'écran de fin. Portrait 1080 × 1920, mise à l'échelle par la largeur, zone sûre (encoche) appliquée.

- Données : uniquement `MetaStore` (`Act`, `Changed`, `MatchReported`). Aucune règle dans l'UI.
- Icônes vectorielles dessinées au `Painter2D` (`Kit/Icon.cs`) : pas d'emoji ni de texture, nettes à toute taille. Police **Lilita One** (OFL, `UI/Art/Fonts`).
- Aperçu 3D (`GomiePreview`) : le Gomie équipé (couleur + accessoire) sur un socle, rendu dans une RenderTexture à fond transparent
  (scène placée à Y = 3000, caméra active seulement quand un écran l'affiche). Toucher = saut + tremblement.
- Partie : COMBAT / REJOUER / MENU → `IMatchLauncher`. Sans flux de match enregistré, un **duel de démonstration** propose « Victoire » / « Défaite »
  et émet un `MatchResult` simulé : toute la boucle (trophées, or, XP, coffre, quêtes, écran de fin) est testable dès maintenant.
- Pendant la partie (`PhaseChanged` Deck/Fall/Arena) l'interface se cache ; l'écran de fin s'ouvre sur `MetaStore.MatchReported`.

### Raccord avec le module Match

`Gomies.UI` ne référence pas `Gomies.Match` : COMBAT / REJOUER / MENU passent par `IMatchLauncher` (`Match/Runtime/MatchLauncher.cs`),
et `MetaUI` s'enregistre comme `IMenuHost` : l'accueil et l'écran de fin sont ceux de l'interface méta, la recherche d'adversaire,
le HUD et la pause restent ceux de `MatchUi`. Sous COMBAT, les boutons DUEL IA (difficulté) et ENTRAÎNEMENT (adversaire, durée, pression)
ouvrent `DuelPopup` / `TrainingPopup` (`UI/Runtime/Screens/ModePopups.cs`) puis appellent `IMatchLauncher.StartDuel` / `StartTraining`.
L'entraînement ne fait progresser ni récompenses ni quêtes.

### Valider l'interface dans l'éditeur

1. **Gomies > Setup > Tout configurer + interface** (ou, si le socle est déjà configuré, **7. Interface (UI Toolkit)**) :
   crée `UI/Settings/GomiesPanelSettings.asset` + thème, ajoute `UIDocument` + `MetaUI` (police assignée) sur `[UI]` de `Main.unity`.
   À relancer si l'étape 6 recrée `Main.unity`.
2. Game view en **1080 × 1920** (ou un téléphone du Device Simulator), ouvrir `Main.unity`, **Play** :
   - Accueil : bannière de ligue (Prairie Bonbon, 0 / 200), Gomie turquoise en 3D sur son socle (toucher = saut), bouton COMBAT, coffre gratuit, coffre en bois à « Déverrouiller ».
   - Coffre gratuit → ouverture animée (le coffre tremble, tap = récompense suivante, récapitulatif).
   - Coffre en bois → fenêtre : Déverrouiller (30 s en démo) ou ouvrir tout de suite en gemmes ; compte à rebours puis « OUVRIR ».
   - COMBAT → duel de démonstration → Victoire : écran de fin (stats, +30 trophées, or, XP, coffre d'argent), barre d'XP animée.
   - Collection : 4 cartes (flèche verte si améliorable), fiche de carte (effet actuel › suivant, Améliorer) ; apparences (Équiper / acheter) → l'aperçu 3D change.
   - Boutique : offre gratuite du jour, cartes, coffres, or, gemmes fictives, apparences. Quêtes : progression après quelques duels, Récupérer, bonus.
   - Profil : renommer (crayon), stats, derniers duels, Chemin des ligues, Réinitialiser.
3. Console sans erreur. Si l'aperçu 3D apparaît sur fond noir : vérifier que la caméra `PreviewCamera` a bien HDR désactivé
   (le fond doit rester transparent) ; s'il est vide : `ModelLibrary` non actif (étape 5 du Setup).
4. Test Runner > EditMode : `Gomies.Meta.Tests` (dont `QuestsTests`) au vert.

## Traductions et réglages (`Gomies.Options`)

Français = langue de base (toutes les clés), anglais et espagnol complets. Les textes vivent dans
`Assets/Gomies/Options/Resources/GomiesLang/<code>.txt`, une entrée `clé = valeur` par ligne :

```
home.fight = COMBAT
profile.sub = Niveau {0} · {1}          # {0}, {1}… = paramètres (entiers formatés selon la langue)
card.missing.one = Il te manque {0} carte : ouvre des coffres !
card.missing.other = Il te manque {0} cartes : ouvre des coffres !
```

```csharp
using Gomies.Options;
Loc.T("home.fight");                       // texte de la langue courante, sinon français, sinon la clé (visible = clé manquante)
Loc.T("profile.sub", p.level, leagueName); // paramètres
Loc.P("card.missing", n);                  // pluriel (.one / .other ; en français 0 et 1 sont au singulier)
Loc.Num(12345); Loc.Duration(ms); Loc.Ago(at, now); Loc.Pct(6); Loc.Dec(3.5, 1); // « 12 345 », « 2 h 05 »… selon la langue
Loc.Error(res.error);                      // erreurs des règles (en français dans Meta.Data) → clé err.<slug>
```

- **Langue de l'appareil** : par défaut « Automatique » (`Application.systemLanguage`, puis la culture) ; langue non disponible → anglais.
  Le joueur choisit dans **Profil › Langue** (raccourci) ou **Profil › Réglages**. Choix et réglages : PlayerPrefs `gomies.options.v1` (par appareil).
- **Catalogue de la méta** : `Meta.Data` garde ses noms français ; l'interface les traduit par identifiant
  (`card.<id>.name|desc|stat`, `league.<id>`, `chest.<id>`, `skin.<id>`, `quest.<id>`, `rarity.<r>`, `tier.<i>`, `price.<offre>`) via `UI/Runtime/Kit/Names.cs`.
- **Ajouter une langue** : copier `fr.txt` en `<code>.txt` et traduire ; ajouter une ligne dans `Options/Data/Languages.cs`
  (nom affiché, règle de pluriel, séparateurs, noms reconnus pour l'appareil) ; `python3 unity/tools/gen_meta.py`. Les tests signalent
  toute clé manquante, en trop ou dont les paramètres `{n}` diffèrent du français.
- **Ajouter un texte** : la clé dans les 3 fichiers (les tests échouent sinon), puis `Loc.T("ma.cle")` dans le code.
  Changer un nom dans `Catalog.cs` demande de changer aussi `fr.txt` (test `BaseTableMatchesCatalogFrench`).

**Accessibilité** (Profil › Réglages) :

| Réglage | Effet |
|---|---|
| Taille du texte (petit 0,9 / normal / grand 1,15 / très grand 1,3) | `UiTheme.TextScale`, appliqué à chaque `Ui.Text` ; l'interface se reconstruit |
| Mode daltonien (protanopie, deutéranopie, tritanopie) | couleurs des camps : bleu / orange (rouge-vert) ou turquoise / rouge (bleu-jaune) ; testé par simulation (Machado 2009) : écart ΔE toi/IA ≈ 125 au lieu de ≈ 28 |
| Réduire les animations | `Tween` : plus de rebond, glissement, tremblement ni pulsation ; aperçu 3D sans saut ni pirouette |
| Réduire les secousses | `CameraRig.AddShake` × 0,2 |
| Vibrations | `Accessibility.Haptic()` (Android / iOS) : coffres, niveau, ligue, fin de partie, amélioration, quête ; désactivable |

Les modules de gameplay (chute, arène, Match, Feedback) appellent `Accessibility.Haptic()` sur leurs moments forts
et testent `Accessibility.ReduceMotion` pour leurs effets d'écran. Leurs textes (HUD de #13, etc.) passent à `Loc.T` au merge.

### Valider dans l'éditeur

1. Test Runner > EditMode : `Gomies.Options.Tests` (tables complètes, pluriels, formats, langue de l'appareil, réglages, daltonisme) au vert.
2. Play sur `Main.unity` : Profil › Langue › English / Español : toute l'interface change (onglets, coffres, boutique, quêtes, fin de partie).
   « Automatique » affiche la langue détectée. Relancer : le choix est conservé.
3. Profil › Réglages : Taille du texte « Très grand » (textes plus gros partout, retour à la ligne correct) ; Mode daltonien (pastilles Toi / IA
   et anneau de l'aperçu 3D changent) ; Réduire les animations (changement d'onglet sans glissement, coffres sans tremblement).

## Clips de partage et parrainage (`Gomies.Clips`, `Gomies.Referral`)

Contrats dans `Core/Data/ShareContracts.cs` (C# pur, pour que les cœurs purs les implémentent) :
`IClipRecorder` (enregistré par Clips), `IClipCapture` (source d'images), `IShareSheet` (feuille de partage système),
`IReferralService` (enregistré par Referral). L'UI et le match n'utilisent que ces contrats via `Services`.

- **Clips** : l'objet `GomiesClips` se crée tout seul. `PhaseChanged(Deck)` lance la capture de l'écran final (jeu + HUD),
  recadrée au centre en **9:16** (288x512, 15 i/s), stockée en index 8 bits (palette fixe, mémoire plafonnée à 48 Mo : 12 s de tampon + les moments forts).
  Moments forts notés seuls : fusions du joueur (score croissant avec le palier, GOMYSSAH en tête), éliminations, remontada
  (`ScoreAdded`), chute parfaite (`FallMatchParticipant`), victoire / défaite. Les moments rapprochés forment un combo.
  Le montage garde les meilleurs plans (15 s max, ordre chronologique) + bandeau du moment, filigrane, carte de fin avec le code de parrainage.
  Export : MP4 H.264 (Android MediaCodec, iOS AVAssetWriter, éditeur Windows/macOS MediaEncoder) sinon GIF (C# pur, partout).
  Partage : Android `Intent.createChooser` + `GomiesClipProvider` (ajouté au manifeste au build), iOS `UIActivityViewController`,
  ordinateur : texte copié + dossier du clip ouvert. Réglages facultatifs : `Resources/GomiesClips.asset` (Create > Gomies > Clips).
- **Parrainage** : code de 8 symboles par compte (`ABCD-EFGH`, sans 0/O/1/I, clé de contrôle). Le filleul le saisit dans les 7 jours :
  30 gemmes, 200 or et un coffre d'argent. Le parrain gagne 20 gemmes + 100 or par ami arrivé au niveau 3 (20 amis max) et des coffres
  à 1 / 3 / 5 / 10 amis (argent, or, magique, magique + 100 gemmes). Actions méta `redeemReferral`, `claimReferral`, `referralQualified`.
  Backend simulé par défaut (persisté dans PlayerPrefs, joueurs de démo **GXKT-WQRJ** et **RCZS-ADT3**) ;
  `Resources/GomiesReferral.asset` avec une URL bascule sur `RemoteReferralBackend` (contrat HTTP dans `ReferralRuntime.cs`).
  Liens `https://gomies.app/i/<CODE>` (domaine provisoire) : le code est pré-rempli via `Application.deepLinkActivated`.

### Valider dans l'éditeur

1. **Gomies > Clips > Clip de test (capture simulée)** : la console donne un MP4 (Windows/macOS) et un GIF verticaux ; le dossier s'ouvre.
   Vérifier : bonbons qui rebondissent, filigrane GOMIES, bandeau « Fusion en Goméga ! », carte de fin dorée.
2. Play sur `Main.unity`, jouer une partie : à l'écran de fin, **PARTAGER LE CLIP** → bouton « MONTAGE xx % » puis dossier ouvert
   et texte copié. Si l'image est à l'envers : `GomiesClips.asset` > Flip = Always (ou Never).
3. Profil > **Parrainage** : saisir `GXKT-WQRJ` → toast de bienvenue. **Gomies > Parrainage > Simuler un ami confirmé** puis rouvrir :
   « Réclamer (2) » → gemmes + coffre d'argent.
4. Test Runner > EditMode : `Gomies.Clips.Tests`, `Gomies.Referral.Tests`, `Gomies.Meta.Tests` au vert.

À faire sur appareil (non vérifiable sans éditeur) : MP4 natif et feuille de partage sur un Android et un iPhone réels ;
intent-filter Android et domaines associés iOS pour ouvrir les liens d'invitation dans le jeu ; vrai domaine des liens.

## Partie complète (intégration des modules)

Modules reliés seulement par `Gomies.Core` : la chute et l'arène s'inscrivent comme `IMatchParticipant` (adaptateurs ajoutés tout seuls),
`SpellBridge` donne l'énergie aux IA de chute et d'arène, l'interface méta lance les parties via `IMatchLauncher`.
Retours « fins » émis par le gameplay : chute → `Impact` (rebonds, chocs) et `Wind` (vitesse de chute du joueur) ;
arène → `ProjectileFired/Hit`, `Impact` (murs, barrières, chute sur un adverse), `Splat` (flaques, parasites) ; sorts → `SpellCast` ; match → `Countdown` ; interface → `Ui`.

### Valider dans l'éditeur

1. **Gomies > Setup > Tout configurer + interface**, puis ouvrir `Main.unity` et **Gomies > Match > Installer la partie complète**. Enregistrer la scène.
2. Play : accueil de l'interface méta → COMBAT → écran de recherche (MatchUi) → « 3, 2, 1, GO » → plateau, chute, arène pour de vrai (plus de partie simulée).
3. Pendant la chute : son de vent qui monte avec la vitesse, « boing » sur les coraux ; l'IA met son bouclier seulement si elle a l'énergie (jauge rose qui baisse).
4. Dans l'arène : tirs (pew), impacts, flaques ; sorts Aimant/Onde de l'IA payés en énergie.
5. Fin : écran de fin de l'interface méta (trophées, coffre, quêtes) ; REJOUER relance une recherche, MENU revient à l'accueil.
6. Pause (II) → ABANDONNER : défaite en classé, écran de fin, puis retour au menu.
7. Test Runner > EditMode : tous les assemblies `*.Tests*` au vert.

## Duel en ligne et comptes (`Gomies.Online`)

Détails : `Assets/Gomies/Online/README.md` (client, modes, validation) et `server/README.md` à la racine du dépôt (architecture serveur, contrat REST, anti-triche).
Résumé : **Gomies > En ligne > Mode simulé**, puis Play sur `Main.unity` : compte invité créé, profil tenu par un serveur en mémoire,
COMBAT trouve un rival simulé, duel synchronisé, verdict de l'arbitre puis récompenses décidées par le serveur.

## Tests et CI (`unity/tools/ci`, `.github/workflows/ci.yml`)

Sans éditeur, en local comme sur GitHub Actions (seul prérequis : .NET 8 et Python 3) :

| Commande | Ce qu'elle vérifie |
|---|---|
| `python3 unity/tools/ci/ci.py tests` | exécute les tests EditMode : un projet NUnit par asmdef de test (même découpage qu'Unity), sources par chemin. Les asmdef C# pur sont compilés tels quels ; les fichiers moteur nécessaires (listés dans `SHIM_FILES` de `ci.py`) sont compilés contre `tools/ci/UnityShim` (Vector3, Quaternion, Mathf, JsonUtility via System.Text.Json, PlayerPrefs en mémoire). `--suite Gomies.Meta.Tests` pour une seule suite. |
| `python3 unity/tools/ci/ci.py compile` | compile **chaque** asmdef (runtime, éditeur, tests) contre les DLL de référence Unity (NuGet `UnityEngine.Modules` 2021.3 + `UnityEditor.dll` de `Unity3D.SDK`) et `tools/ci/UnityStubs` (Input System, uGUI, URP, Painter2D, Test Framework). Les renommages Unity 6 (`linearVelocity`, `PhysicsMaterial`...) sont ramenés à l'ancien nom sur une copie. Les erreurs pointent vers le vrai fichier. |
| `server/smoke.sh` | build du serveur, lancement, `/health`, compte invité, `/me`, refus sans jeton. |

Couverture hors éditeur : 12 suites sur 13 (305 tests), dont `Gomies.Online.Tests.EditMode` (codec `StjCodec` hors Unity, `JsonUtilityCodec` sous Unity).
Restent **Unity seulement** : `Gomies.Character.Tests.PlayMode` (PhysX) et `FallTests.cs` (FallTube : GameObject et colliders réels).
Nouveaux : `Gomies.Core.Tests` (paliers, camps, modes, profils d'IA, couleurs daltoniennes) et `Fall/Tests/EditMode/FallLogicTests.cs` (RNG seedé, maths, plateau).

**Ajouter un test** : rien à déclarer s'il ne touche que du C# pur. S'il a besoin d'un fichier moteur, l'ajouter à `SHIM_FILES` (et au shim
l'API manquante) ; s'il a besoin d'une scène ou de la physique, le mettre en PlayMode ou dans `UNITY_ONLY` / `SHIM_SKIP_FILES`.
Nouvelle API Unity/paquet utilisée par le code : si `compile` échoue en CI seulement, compléter le stub dans `tools/ci/UnityStubs`.

**Job GameCI** (`Tests Unity`, EditMode + PlayMode dans Unity 6000.7, image `unityci/editor:ubuntu-6000.7.0f1-base-4`) : ignoré tant
qu'aucune licence n'est configurée. Pour l'activer (Settings > Secrets and variables > Actions) :
- licence Personal : `UNITY_LICENSE` (contenu du fichier `.ulf`, voir game-ci.github.io/docs/github/activation), `UNITY_EMAIL`, `UNITY_PASSWORD` ;
- licence Pro : `UNITY_SERIAL`, `UNITY_EMAIL`, `UNITY_PASSWORD`.

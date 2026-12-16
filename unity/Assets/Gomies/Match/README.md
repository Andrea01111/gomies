# Module Match — IA, modes de jeu et boucle de partie

Portage de l'automate de `prototype/js/main.js` (MENU → COUNTDOWN → PLAYING → ENDING → END) et de la difficulté de `prototype/js/ai.js`,
avec trois modes de jeu et un matchmaking local qui prépare le duel en ligne.

## Modes

| Mode | Adversaire | Récompenses (`Rules.ApplyMatch`) |
|---|---|---|
| **Combat classé** | trouvé par le matchmaking (bot local, plus tard un joueur) : force calée sur les trophées, sorts au niveau de la **ligue du joueur** (choix d'Andrea) | règles du prototype : trophées ±, coffre, or, XP, record |
| **Duel contre l'IA** | difficulté au choix (Facile, Normal, Difficile, Expert), sorts au niveau moyen des cartes du joueur −1 / 0 / +1 / +2 | amical : ni trophées ni coffre, or et XP ÷ 2, stats et records comptés (on capitalise quand même) |
| **Entraînement** | Mannequin (ne joue pas) ou n'importe quel niveau, durée illimitée ou 3 min, pression on/off | rien n'est enregistré |

Abandonner une partie classée = défaite. Quitter un duel ou un entraînement ne compte pas.

## Niveaux de l'IA (`Core/Data/AiProfile.cs`)

`AiProfile` réunit tous les réglages de l'IA : chute (`reaction`, `mistake`, `drift`, `skill`, `landSkill`, `landError`),
arène (`dragEvery`, `pullAccel`, `spellEvery`), plateau (`jumpDelay`) et `active` (mannequin).
**Normal = exactement `CFG.ai` du prototype.** `AiProfiles.AtRating(0..1)` interpole Facile → Expert pour le classé.

Équilibrage vérifié par un duel simulé sans physique (`HeadlessDuel`) : Expert bat Facile, chaque niveau bat le précédent, miroir ≈ 50 %.
Réglage de déc. 2026 (400 parties par paire) : un joueur de niveau Normal gagne 85 % contre Facile, 49 % contre Normal,
30 % contre Difficile et 11 % contre Expert (avant : 18 % et 4 %, marche trop haute) ; Facile joue plus vite (parties moins longues).
`jumpDelay` est appliqué en vrai par la chute : l'IA attend ce délai sur le plateau au GO et à chaque relance (`FallDriver.JumpDelay`).

## Matchmaking

`IMatchmaker.FindMatch(MatchRequest) → MatchTicket` (graine commune, adversaire, force, niveau des sorts).
- `LocalMatchmaker` : appariement **déterministe** (même requête = même adversaire), attente simulée 1,6 à 4,2 s, adversaire à ±40 trophées,
  nom de bonbon (« Praline Turbo »…), aide après 3 défaites d'affilée (adversaire un peu plus faible, comme Clash Royale).
- `OnlineMatchmaker` (`Core/`) : duel en ligne via `IOnlineDuelService` (module `Online`). `MatchDirector` le choisit tout seul
  quand le service est enregistré (mode simulé ou serveur, voir `Online/README.md`), sinon `LocalMatchmaker`.
  Le ticket porte `online` + `seat` : en duel en ligne l'IA d'arène est coupée (camp `Ai` = l'adversaire réel) et,
  côté invité (siège B), `MatchFlow` suit la décision de l'hôte (`IMatchContext.Conclude`) et attend le GO commun (`SyncStart`).

## Structure

| Dossier | asmdef | Contenu |
|---|---|---|
| `Core/` | `Gomies.Match.Core` (C# pur) | `MatchFlow` (automate, chrono, prolongation, énergie de secours, stats, `MatchResult`), `MatchConfig`, `MatchSetups` (setup par mode), `Matchmaking`, `OnlineMatchmaker`, `HeadlessDuel`, `MatchRng` |
| `Runtime/` | `Gomies.Match` | `MatchDirector` (boucle, `IMatchContext`, méta), `MatchUi` (accueil, recherche, HUD, pause, fin), `UiKit`, `SimulatedMatchParticipant` |
| `Editor/` | `Gomies.Match.Editor` | menu **Gomies > Match** |
| `Tests/EditMode/` | `Gomies.Match.Tests.EditMode` | 29 tests (flux, IA, matchmaking, setups) |

Ajouts au socle : `Core/Data/AiProfile.cs`, `Core/Data/MatchSetup.cs` (`GameMode`, `MatchSetup`, `OpponentInfo`, `MatchStat`),
`Core/Data/MatchPhase.cs` (déplacé de `GameEvents.cs`, même namespace), `Core/Runtime/MatchContracts.cs` (`IMatchParticipant`, `MatchParticipants`, `IMatchContext`),
`MatchResult.mode / difficulty / opponent / duration`, copies à l'identique de `Core/Runtime/SpellContracts.cs` (#11) et `FeedbackEvents.cs` (#12 : compte à rebours et sons d'interface émis ici), `Rules.ApplyMatch` par mode (+ 4 tests dans `Meta/Tests`), `MetaStore.SpellMultiplier` lit `aiSpellLevel` de la partie.

## Modules branchés (intégration staging)

Le directeur pilote tout `IMatchParticipant` inscrit ; sans participant, `SimulatedMatchParticipant` joue la partie (banc d'essai).
Adaptateurs ajoutés tout seuls par leur module (Awake), inertes sans `MatchDirector` :

- `Fall/Runtime/FallMatchParticipant.cs` (à côté de `FallPhase`) : copie de `FallConfig` par partie (profil IA de la chute, `fallsPerPlayer`, 0 = illimité),
  mannequin = l'adversaire ne saute pas (`FallPhase.AiActive`), `Begin(seed)` au plateau, `Go()` au GO, chutes PILE → `MatchStat.Perfect`, plus de lâchers → `NotifyDropsExhausted`.
- `Arena/Runtime/ArenaMatchParticipant.cs` (à côté de `ArenaSimBehaviour`) : cuvette vidée, profil de l'IA d'arène (`DragEvery`, `PullAccel`, `SpellEvery`, mannequin = IA coupée),
  pression coupée si `MatchSetup.pressure = false`, arène en pause jusqu'au GO.
- `Match/Runtime/MatchLauncher.cs` : `IMatchLauncher` pour l'interface méta (`Gomies.UI`). COMBAT = classé, REJOUER = même mode, MENU = retour (abandon = défaite en classé).
  Quand l'interface méta est là (`IMenuHost` dans `Services`), `MatchUi` n'affiche plus son accueil ni sa fin : il garde la recherche d'adversaire, le HUD et la pause.
  Une recherche annulée émet `PhaseChanged(Home)` pour que le menu réapparaisse.

Menu **Gomies > Match > Installer la partie complète** : `[Fall]` (FallPhase + FallFx), `[Arena]` (arène + entrée), `[UI]` (directeur + MatchUi), `[Spells]` (SpellSystem + boutons provisoires).

Sorts et énergie : c'est le module Spells (#11, `ISpellCaster`) qui les possède ; il démarre sur `PhaseChanged` (Deck) que ce flux émet. L'énergie de `MatchFlow` ne sert qu'au banc d'essai, le HUD lit `ISpellCaster` dès qu'il est là.
Victoire, score et lâchers passent déjà par `GameEvents` (`GomieMerged` au palier final = GOMYSSAH, `ScoreAdded`, `GomieLanded`) : rien d'autre à brancher.

## Valider dans l'éditeur

Hors éditeur (cloud) : le cœur C# pur et les tests ont été compilés et exécutés avec .NET 8 + NUnit (33/33, dont 4 tests de règles méta),
la couche Unity (directeur, interface, menu) compilée contre les DLL `UnityEngine.Modules` + des signatures uGUI / Input System / UnityEditor.
Rien n'a été affiché ni joué. À faire une fois dans Unity 6.7 :

1. **Console sans erreur** après import.
2. **Test Runner > EditMode** : `Gomies.Match.Tests.EditMode` (29) et `Gomies.Meta.Tests` au vert.
3. **Gomies > Match > Banc d'essai**, puis **Play** :
   - accueil : titre GOMIES, carte profil (nom, niveau, ligue colorée, trophées, or, gemmes), boutons Combat classé / Duel / Entraînement ;
   - **Combat classé** : écran de recherche (compteur de secondes, Annuler fonctionne), puis « ADVERSAIRE TROUVÉ ! » avec sa carte, puis « 3, 2, 1, GO ! » ;
   - HUD : scores cyan/rose qui montent, chrono 3:00 qui descend (rouge sous 10 s), étiquette PLATEAU → CHUTE → ARÈNE, jauges d'énergie (les boutons de sorts arriveront avec les contrôles du joueur) ;
   - pause (II) : le jeu se fige ; « ABANDONNER (DÉFAITE) » en classé ramène au menu et retire des trophées ;
   - fin : ralenti, VICTOIRE/DÉFAITE, stats, récompenses (trophées, or, XP, coffre…) ; REJOUER relance une recherche, MENU revient à l'accueil avec le profil à jour ;
   - **Duel** Facile puis Expert : l'adversaire « IA · Expert » marque nettement plus vite ; fin sans trophées ni coffre ;
   - **Entraînement** Mannequin, durée illimitée : chrono « ∞ », l'adversaire reste à 0, fin = « aucune récompense ».
4. Dans `Main.unity` : **Gomies > Match > Installer dans la scène** (sur l'ancre `[UI]`).

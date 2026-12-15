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

Équilibrage vérifié par un duel simulé sans physique (`HeadlessDuel`, 40 parties par paire) :
Expert bat Facile 40/40, chaque niveau bat le précédent (Normal–Facile 36/40, Difficile–Normal 33/40, Expert–Difficile 34/40), miroir ≈ 50 % (97/200).

## Matchmaking

`IMatchmaker.FindMatch(MatchRequest) → MatchTicket` (graine commune, adversaire, force, niveau des sorts).
- `LocalMatchmaker` : appariement **déterministe** (même requête = même adversaire), attente simulée 1,6 à 4,2 s, adversaire à ±40 trophées,
  nom de bonbon (« Praline Turbo »…), aide après 3 défaites d'affilée (adversaire un peu plus faible, comme Clash Royale).
- `RemoteMatchmaker` : squelette HTTP du duel en ligne (`POST /matchmaking/queue`, `GET /matchmaking/tickets/{id}`, annulation `DELETE`).
  Le brancher : `MatchDirector.Instance.Matchmaker = new RemoteMatchmaker(url, token);`. Rien d'autre ne change.

## Structure

| Dossier | asmdef | Contenu |
|---|---|---|
| `Core/` | `Gomies.Match.Core` (C# pur) | `MatchFlow` (automate, chrono, prolongation, énergie de secours, stats, `MatchResult`), `MatchConfig`, `MatchSetups` (setup par mode), `Matchmaking`, `HeadlessDuel`, `MatchRng` |
| `Runtime/` | `Gomies.Match` | `MatchDirector` (boucle, `IMatchContext`, méta), `MatchUi` (accueil, recherche, HUD, pause, fin), `UiKit`, `SimulatedMatchParticipant`, `RemoteMatchmaker` |
| `Editor/` | `Gomies.Match.Editor` | menu **Gomies > Match** |
| `Tests/EditMode/` | `Gomies.Match.Tests.EditMode` | 29 tests (flux, IA, matchmaking, setups) |

Ajouts au socle : `Core/Data/AiProfile.cs`, `Core/Data/MatchSetup.cs` (`GameMode`, `MatchSetup`, `OpponentInfo`, `MatchStat`),
`Core/Data/MatchPhase.cs` (déplacé de `GameEvents.cs`, même namespace), `Core/Runtime/MatchContracts.cs` (`IMatchParticipant`, `MatchParticipants`, `IMatchContext`),
`MatchResult.mode / difficulty / opponent / duration`, copies à l'identique de `Core/Runtime/SpellContracts.cs` (#11) et `FeedbackEvents.cs` (#12 : compte à rebours et sons d'interface émis ici), `Rules.ApplyMatch` par mode (+ 4 tests dans `Meta/Tests`), `MetaStore.SpellMultiplier` lit `aiSpellLevel` de la partie.

## Brancher un module (après merge de #8 chute et #10 arène)

Le directeur ne référence aucun module : chacun ajoute un petit participant. Tant qu'aucun n'est dans la scène,
`SimulatedMatchParticipant` joue la partie (banc d'essai). Adaptateurs prévus, à ajouter dans leurs modules :

```csharp
// Fall/Runtime/FallMatchParticipant.cs (sur le même objet que FallPhase)
public sealed class FallMatchParticipant : MonoBehaviour, IMatchParticipant
{
    FallPhase _fall;
    void Awake() { _fall = GetComponent<FallPhase>(); _fall.Event += OnFall; }
    void OnEnable() => MatchParticipants.Register(this);
    void OnDisable() => MatchParticipants.Unregister(this);
    public void MatchSetup(MatchSetup s)
    {
        var ai = FallConfig.Active.ai;                       // profil de l'adversaire
        ai.reaction = s.ai.reaction; ai.mistake = s.ai.mistake; ai.drift = s.ai.drift;
        ai.skill = s.ai.skill; ai.landSkill = s.ai.landSkill; ai.landError = new Vector2(s.ai.landErrorMin, s.ai.landErrorMax);
        _fall.Begin(s.seed);                                  // + s.fallsPerPlayer, s.ai.active (mannequin), s.ai.jumpDelay
    }
    public void MatchGo() => _fall.Go();
    public void MatchPause(bool p) { }                        // Time.timeScale = 0 suffit
    public void MatchStop() => _fall.End();
    void OnFall(FallEvent e)
    {
        if (!Services.TryGet<IMatchContext>(out var m)) return;
        if (e.Kind == FallEventKind.Landed && e.Perfect) m.RecordStat(e.Owner, MatchStat.Perfect);
        if (e.Kind == FallEventKind.Exhausted) m.NotifyDropsExhausted(e.Owner);
    }
}

// Arena/Runtime/ArenaMatchParticipant.cs (sur le même objet que ArenaSimBehaviour)
public void MatchSetup(MatchSetup s)
{
    _arena.ResetArena();
    var a = _arena.Config.Ai; a.DragEvery = s.ai.dragEvery; a.PullAccel = s.ai.pullAccel; a.SpellEvery = s.ai.spellEvery;
    _arena.Paused = true;                                    // l'arène attend le GO ; s.pressure → désactiver l'envoi de bruit
}
public void MatchGo() => _arena.Paused = false;
public void MatchStop() => _arena.Paused = true;
```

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

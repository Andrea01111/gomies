# Sorts et cartes en partie (`Gomies.Spells`)

Les cartes de la collection (méta) deviennent des sorts jouables en partie. Modèle Clash Royale choisi par Andrea :
le **niveau de chaque carte** renforce son sort (+6 %/niveau, plafonné au niveau 10 = ×1,54), l'IA joue au niveau de la ligue.
La main est figée au début du match.

| Dossier | asmdef | Rôle |
|---|---|---|
| `Core` | `Gomies.Spells.Core` (C# pur) | `SpellBook` (données de jeu des cartes), `SpellBalance` (énergie), `SpellParams` (valeurs au niveau), `SpellLoadout` (main), `EnergyMeter`, `SpellCaster` (règles), `SpellEffects` (registre d'effets) |
| `Runtime` | `Gomies.Spells` | `SpellSystem` (MonoBehaviour, `ISpellCaster` dans `Services`), `SpellDebugHud` (HUD de validation IMGUI) |
| `Integration` | `Gomies.Spells.Integration` | `SpellBridge` : branche les effets sur `Gomies.Fall` et `Gomies.Arena`, l'énergie et l'IA d'arène |
| `Editor` | `Gomies.Spells.Editor` | menu **Gomies > Sorts > Ajouter le système de sorts à la scène** |
| `Tests/EditMode` | `Gomies.Spells.Tests.EditMode` | 25 tests (données, équilibrage, niveaux, énergie, lancement) |

`Integration` est la seule « colle » autorisée à voir deux modules de gameplay : Fall et Arena ne se référencent toujours pas.
**Il faut que les PR chute (#8) et arène (#10) soient mergées** avant celle-ci, sinon cet assembly ne compile pas.

## Sorts (équilibrage de base)

| Carte | Zone | Coût | Recharge | Valeurs niv. 1 (prototype) | Renforcé par le niveau |
|---|---|---|---|---|---|
| 🛡️ Bouclier | chute | 30 | 1 s | 3,5 s | durée |
| ⚡ Turbo | chute | 25 | 1 s | 3,0 s | durée |
| 🧲 Aimant | arène | 35 | 1,5 s | 3,0 s | durée |
| 💥 Onde | arène | 45 | 4 s | 12 dégâts, poussée 22, rayon 8,5 | dégâts + poussée |

Énergie (prototype `CFG.energy`) : 0–100, départ 50, +3,6/s (+6/s si l'adversaire a un meilleur palier),
+12 par fusion, +10 par chute parfaite, bonus/pads de l'arène selon `ArenaConfig`.
Le prototype faisait payer 35 pour tout. Ici les coûts suivent l'impact, pour une moyenne de 33,75 qui garde le même tempo.
Les deux sorts de chute sont lançables dès le départ, et la recharge de 4 s de l'Onde empêche d'en enchaîner deux à jauge pleine.
L'énergie n'est dépensée que si le sort a vraiment agi (`CastOutcome`).

Tous les réglages sont dans `SpellBook.cs` (sorts) et sur le composant `SpellSystem` (énergie).
Ajouter une carte revient à ajouter une entrée dans `Catalog.Cards` et une dans `SpellBook.All`, puis brancher son effet avec `SpellEffects.Register` dans `SpellBridge`.

## Utilisation

```csharp
var spells = Services.Get<ISpellCaster>();          // contrat Core (HUD, IA d'autres modules)
if (spells.CanCast(Owner.You, slot)) spells.TryCast(Owner.You, slot);
float fill = spells.Energy(Owner.You) / spells.MaxEnergy;
spells.SpellCast += (owner, slot, cardId) => Announce(cardId);
```
`SpellSystem` démarre sur `GameEvents.PhaseChanged(Deck)` et s'arrête sur `End`/`Home` ; `BeginMatch()`/`EndMatch()` existent pour un flux de match manuel.

## Valider dans l'éditeur

Aucune session cloud n'a d'éditeur. Le cœur a été compilé et testé hors éditeur (25/25), et le pont compilé contre le vrai code de #8 et #10.
1. Ouvrir la scène de la chute ou de l'arène (bac à sable des PR #8/#10), puis **Gomies > Sorts > Ajouter le système de sorts à la scène**.
2. Play, puis bouton « Démarrer une partie (sorts) » si aucun flux de match n'envoie `PhaseChanged(Deck)`.
3. Touches **1-4** ou boutons : Bouclier/Turbo pendant la chute, Aimant/Onde avec des Gomies dans l'arène. La jauge baisse du coût, le bouton se grise pendant la recharge, et la ligne du haut affiche les valeurs effectives (par ex. `x1.12 (durée 3.92…)` pour une carte niveau 3).
4. **Test Runner > EditMode** : `Gomies.Spells.Tests.EditMode` au vert.

## Limites connues

- L'IA de chute passe par l'énergie et sa main : `FallPhase.CastSpell` est branché par `SpellBridge` (comme `ArenaSimBehaviour.CastSpell`).
  Sans système de sorts dans la scène (bac à sable de la chute), elle lance encore ses sorts directement.
- Chaque sort lancé émet `GameFeedback.RaiseSpellCast` (son + effet du module Feedback).
- Le HUD définitif n'est pas encore fait (`SpellDebugHud` sert à la validation).

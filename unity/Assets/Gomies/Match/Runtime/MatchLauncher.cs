// ============================================================
// GOMIES — Pont entre l'interface méta (Gomies.UI) et le directeur de
// match, via le contrat Core IMatchLauncher : COMBAT lance un classé,
// REJOUER (écran de fin) relance le même mode, MENU revient à l'accueil
// (abandon = défaite en classé). Enregistré par MatchDirector.
// ============================================================
using Gomies.Core;

namespace Gomies.Match
{
    public sealed class MatchLauncher : IMatchLauncher
    {
        readonly MatchDirector _d;

        public MatchLauncher(MatchDirector director) { _d = director; }

        public void StartMatch()
        {
            if (_d.Flow.State == FlowState.Ended) _d.Rematch();
            else _d.PlayRanked();
        }

        public void QuitToMenu() => _d.QuitToMenu();

        public bool Busy => _d.Searching || _d.Flow.Running;
    }
}

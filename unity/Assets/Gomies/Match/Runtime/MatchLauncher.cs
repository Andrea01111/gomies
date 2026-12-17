// ============================================================
// GOMIES — Pont entre l'interface méta (Gomies.UI) et le directeur de
// match, via le contrat Core IMatchLauncher : COMBAT lance un classé,
// DUEL IA et ENTRAÎNEMENT les modes amicaux (fenêtres de l'accueil),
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

        public void StartDuel(AiDifficulty difficulty)
        {
            if (Busy) return;
            _d.PlayDuel(difficulty);
        }

        public void StartTraining(AiDifficulty opponent, float duration, bool pressure)
        {
            if (Busy) return;
            _d.PlayTraining(new TrainingOptions { difficulty = opponent, duration = duration, pressure = pressure });
        }

        public void QuitToMenu() => _d.QuitToMenu();

        public bool Busy => _d.Searching || _d.Flow.Running;
    }
}

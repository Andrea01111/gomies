namespace Gomies.Core
{
    /// <summary>
    /// Lancement / abandon d'une partie, implémenté par le flux de match
    /// (Services.Register&lt;IMatchLauncher&gt;(this)). L'interface (module UI) l'appelle
    /// depuis le bouton COMBAT, REJOUER et MENU, sans référencer les modules de gameplay.
    /// Fin de partie : le flux émet GameEvents.RaiseMatchEnded(result) puis
    /// RaisePhaseChanged(MatchPhase.End) ; l'UI affiche l'écran de fin après MetaStore.MatchReported.
    /// </summary>
    public interface IMatchLauncher
    {
        /// <summary>Démarre un duel (plateau de départ → chute → arène).</summary>
        void StartMatch();

        /// <summary>Retour au menu (depuis la pause ou l'écran de fin) : PhaseChanged(Home).</summary>
        void QuitToMenu();
    }
}

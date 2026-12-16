namespace Gomies.Core
{
    /// <summary>
    /// Lancement / abandon d'une partie, implémenté par le flux de match
    /// (Services.Register&lt;IMatchLauncher&gt;(this)). L'interface (module UI) l'appelle
    /// depuis COMBAT, DUEL IA, ENTRAÎNEMENT, REJOUER et MENU, sans référencer les modules de gameplay.
    /// Fin de partie : le flux émet GameEvents.RaiseMatchEnded(result) puis
    /// RaisePhaseChanged(MatchPhase.End) ; l'UI affiche l'écran de fin après MetaStore.MatchReported.
    /// </summary>
    public interface IMatchLauncher
    {
        /// <summary>Démarre un duel (plateau de départ → chute → arène).</summary>
        void StartMatch();

        /// <summary>Duel amical contre l'IA (ni trophées ni coffre, demi-récompenses).</summary>
        void StartDuel(AiDifficulty difficulty);

        /// <summary>
        /// Entraînement : rien n'est enregistré. opponent = Mannequin pour une cible immobile ;
        /// duration en secondes (0 = sans limite) ; pressure = parasites et flaques envoyés.
        /// </summary>
        void StartTraining(AiDifficulty opponent, float duration, bool pressure);

        /// <summary>Retour au menu (depuis la pause ou l'écran de fin) : PhaseChanged(Home).</summary>
        void QuitToMenu();

        /// <summary>Recherche d'adversaire ou partie en cours (l'interface méta se cache).</summary>
        bool Busy { get; }
    }

    /// <summary>
    /// Enregistré par l'interface méta (module UI, Services.Register&lt;IMenuHost&gt;(this)) :
    /// elle affiche l'accueil et l'écran de fin. Le module Match n'affiche alors que
    /// la recherche d'adversaire, le HUD et la pause (sans elle : banc d'essai complet).
    /// </summary>
    public interface IMenuHost
    {
        /// <summary>true quand un écran de l'interface méta est affiché (hors partie).</summary>
        bool Visible { get; }
    }
}

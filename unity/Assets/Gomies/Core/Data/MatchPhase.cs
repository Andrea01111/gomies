// Phases d'une partie, vues par tous les modules (GameEvents.PhaseChanged, IMatchContext.Phase).
// C# pur (Core.Data) pour que le flux de match soit testable hors Unity.
namespace Gomies.Core
{
    /// <summary>Phases d'une partie (state de main.js).</summary>
    public enum MatchPhase
    {
        Home,      // écran d'accueil / méta
        Deck,      // plateau de départ au-dessus du tube
        Fall,      // chute dans le tube
        Arena,     // tous les Gomies du joueur sont dans l'arène
        End,       // écran de fin
    }
}

// ============================================================
// GOMIES — Contrats du flux de match (module Match).
// Le directeur de match (Gomies.Match.MatchDirector) ne connaît ni la
// chute ni l'arène : il pilote tout ce qui s'inscrit comme
// IMatchParticipant, et s'expose aux modules via IMatchContext
// (Services). Chaque module branche un petit adaptateur (voir
// unity/Assets/Gomies/Match/README.md, « Brancher un module »).
// ============================================================
using System.Collections.Generic;

namespace Gomies.Core
{
    /// <summary>
    /// Un module qui prend part à la partie (chute, arène, personnage, audio…).
    /// Appels dans l'ordre : MatchSetup (plateau, compte à rebours) → MatchGo (GO !)
    /// → [MatchPause] → MatchStop (fin ou abandon). MatchSetup peut être rappelé (revanche).
    /// </summary>
    public interface IMatchParticipant
    {
        /// <summary>Remise à zéro + mise en place (FallPhase.Begin(seed), ArenaSimBehaviour.ResetArena…).</summary>
        void MatchSetup(MatchSetup setup);
        /// <summary>Fin du compte à rebours : ouverture de la trappe, premiers lâchers.</summary>
        void MatchGo();
        void MatchPause(bool paused);
        /// <summary>Fin de partie ou retour au menu : arrêter les entrées, l'IA, les lâchers.</summary>
        void MatchStop();
    }

    /// <summary>Registre des participants (plusieurs par partie, contrairement à Services).</summary>
    public static class MatchParticipants
    {
        static readonly List<IMatchParticipant> List = new List<IMatchParticipant>();

        public static IReadOnlyList<IMatchParticipant> All => List;

        /// <summary>À appeler dans OnEnable.</summary>
        public static void Register(IMatchParticipant p)
        {
            if (p != null && !List.Contains(p)) List.Add(p);
        }

        /// <summary>À appeler dans OnDisable.</summary>
        public static void Unregister(IMatchParticipant p) => List.Remove(p);

        public static void Clear() => List.Clear();
    }

    /// <summary>Statistiques que seuls les modules savent compter (les fusions, lâchers et paliers sont déduits de GameEvents).</summary>
    public enum MatchStat
    {
        Perfect,   // chute PILE (stats.perfects)
        Kill,      // Gomie adverse éliminé (stats.kills)
        Damage,    // dégâts infligés (stats.dmg)
        Pad,       // zone bonus prise (stats.pads)
        Bonus,     // fusion bonus (stats.bonus)
    }

    /// <summary>
    /// La partie en cours, vue des modules : Services.Get&lt;IMatchContext&gt;().
    /// Énergie des sorts, réglages de l'IA, statistiques. Absent hors partie (bancs d'essai).
    /// </summary>
    public interface IMatchContext
    {
        MatchSetup Setup { get; }
        MatchPhase Phase { get; }
        bool Running { get; }
        bool Paused { get; }
        /// <summary>Temps restant (s) ; infini si la partie n'est pas chronométrée.</summary>
        float TimeLeft { get; }
        bool Overtime { get; }
        int Score(Owner owner);

        float Energy(Owner owner);
        /// <summary>Dépense l'énergie si possible (sorts). false = pas assez.</summary>
        bool TrySpendEnergy(Owner owner, float cost);
        /// <summary>Énergie gagnée en jeu (fusion bonus, pad : ArenaSimBehaviour.EnergyGained).</summary>
        void AddEnergy(Owner owner, float amount);

        void RecordStat(Owner owner, MatchStat stat, float amount = 1f);
        /// <summary>La chute signale qu'un camp a épuisé ses lâchers (passe la partie en phase Arène quand les deux ont fini).</summary>
        void NotifyDropsExhausted(Owner owner);
    }
}

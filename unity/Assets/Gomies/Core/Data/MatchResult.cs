// Résultat d'une partie, envoyé à la méta-progression (Rules.ApplyMatch).
// Même forme que `result` dans prototype/js/meta/rules.js applyMatch.
namespace Gomies.Core
{
    [System.Serializable]
    public sealed class MatchStats
    {
        public int fusions;
        public int perfects;
        public int kills;
        public float dmg;
        /// <summary>Meilleur palier atteint (-1 = aucun).</summary>
        public int best = -1;
        public int pads;
        public int bonus;
        public int drops;
    }

    [System.Serializable]
    public sealed class MatchResult
    {
        public bool win;
        /// <summary>"GOMYSSAH", "SCORE" (temps écoulé), "OT" (prolongation), "forfeit".</summary>
        public string reason;
        public int scoreYou;
        public int scoreAi;
        public MatchStats stats = new MatchStats();
        /// <summary>GameMode.Key() : "ranked" (défaut, comme le prototype), "duel", "training".</summary>
        public string mode = "ranked";
        /// <summary>AiDifficulty de l'adversaire (affichage, historique).</summary>
        public int difficulty = (int)AiDifficulty.Normal;
        public string opponent = "IA";
        /// <summary>Durée réelle de la partie (s).</summary>
        public float duration;
        /// <summary>Identifiant de partie (ticket). Le serveur ne compte une partie classée que s'il l'a émise.</summary>
        public string matchId = "";
        /// <summary>Duel en ligne : le serveur remplace ce résultat par le verdict de son arbitre.</summary>
        public bool online;
    }
}

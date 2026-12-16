// ============================================================
// GOMIES — Paramètres d'une partie, partagés par tous les modules.
// Construits par le module Match (MatchSetups) puis diffusés via
// IMatchParticipant.MatchSetup / IMatchContext.Setup. C# pur et
// sérialisable : le futur serveur de duel en ligne enverra la même forme.
// ============================================================
using System;

namespace Gomies.Core
{
    public enum GameMode : byte
    {
        /// <summary>Classé : matchmaking (simulé en local), trophées, coffre, récompenses pleines.</summary>
        Ranked = 0,
        /// <summary>Duel amical contre l'IA, difficulté au choix : pas de trophées ni de coffre, demi-récompenses.</summary>
        Duel = 1,
        /// <summary>Entraînement : réglages libres, aucune récompense, rien n'est enregistré.</summary>
        Training = 2,
    }

    public static class GameModeUtil
    {
        /// <summary>Clé texte stable ("ranked"/"duel"/"training"), écrite dans MatchResult.mode.</summary>
        public static string Key(this GameMode m) => m == GameMode.Duel ? "duel" : m == GameMode.Training ? "training" : "ranked";

        public static GameMode Parse(string key) =>
            key == "duel" ? GameMode.Duel : key == "training" ? GameMode.Training : GameMode.Ranked;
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

    /// <summary>Adversaire affiché (bot du matchmaking local, ou vrai joueur plus tard).</summary>
    [Serializable]
    public sealed class OpponentInfo
    {
        public string id = "ai";
        public string name = "IA";
        public int trophies;
        public string leagueId = "prairie";
        public int level = 1;
        public string skinId = "";
        /// <summary>true tant que l'adversaire est piloté par l'IA (toujours vrai hors ligne).</summary>
        public bool isBot = true;
    }

    [Serializable]
    public sealed class MatchSetup
    {
        public GameMode mode = GameMode.Ranked;
        /// <summary>Identifiant de partie (ticket de matchmaking).</summary>
        public string matchId = "";
        /// <summary>Graine commune (tube, récif) : en ligne, les deux joueurs reçoivent la même.</summary>
        public uint seed = 1;
        /// <summary>Durée en secondes ; 0 = illimitée (entraînement).</summary>
        public float duration = 180f;
        /// <summary>Lâchers max par joueur (CFG.match.fallsPerPlayer).</summary>
        public int fallsPerPlayer = 8;
        /// <summary>Pression Tetris (parasites, gelée) active.</summary>
        public bool pressure = true;
        public OpponentInfo opponent = new OpponentInfo();
        public AiProfile ai = AiProfiles.For(AiDifficulty.Normal);
        /// <summary>Niveau des sorts de l'IA (bonus +6 %/niveau, comme les cartes du joueur).</summary>
        public int aiSpellLevel = 1;
        /// <summary>Duel en ligne contre un vrai joueur (module Online) : l'IA adverse est coupée.</summary>
        public bool online;
        /// <summary>En ligne : siège local (A = hôte qui simule l'arène, B = invité qui affiche une réplique).</summary>
        public DuelSeat seat = DuelSeat.A;

        public bool Ranked => mode == GameMode.Ranked;
        public bool Timed => duration > 0f;
    }
}

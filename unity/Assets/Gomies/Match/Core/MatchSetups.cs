// ============================================================
// GOMIES — Construction des MatchSetup par mode de jeu, à partir du
// profil du joueur (méta-progression). Fonctions pures.
//  · Classé : ticket de matchmaking → IA à la force de l'adversaire,
//    sorts IA au niveau de la ligue du joueur (choix d'Andrea).
//  · Duel IA : difficulté choisie, sorts IA calés sur les cartes du joueur.
//  · Entraînement : difficulté libre (dont Mannequin), durée, pression.
// ============================================================
using System;
using Gomies.Core;
using Gomies.Meta;

namespace Gomies.Match
{
    [Serializable]
    public sealed class TrainingOptions
    {
        public AiDifficulty difficulty = AiDifficulty.Mannequin;
        /// <summary>0 = sans limite de temps.</summary>
        public float duration;
        public bool pressure = true;
        /// <summary>Lâchers par joueur ; 0 = illimités.</summary>
        public int fallsPerPlayer;
    }

    public static class MatchSetups
    {
        public const int MaxSpellLevel = 10;

        /// <summary>Décalage du niveau des sorts IA en duel selon la difficulté.</summary>
        public static int SpellOffset(AiDifficulty d) =>
            d == AiDifficulty.Facile ? -1 : d == AiDifficulty.Difficile ? 1 : d == AiDifficulty.Expert ? 2 : 0;

        public static string DifficultyName(AiDifficulty d)
        {
            switch (d)
            {
                case AiDifficulty.Mannequin: return "Mannequin";
                case AiDifficulty.Facile: return "Facile";
                case AiDifficulty.Difficile: return "Difficile";
                case AiDifficulty.Expert: return "Expert";
                default: return "Normal";
            }
        }

        public static float AvgCardLevel(PlayerProfile p)
        {
            if (p == null || p.cards == null || p.cards.Count == 0) return 1f;
            float sum = 0f;
            foreach (var c in p.cards) sum += c.level;
            return sum / p.cards.Count;
        }

        /// <summary>Défaites consécutives en tête de l'historique (le plus récent d'abord).</summary>
        public static int LossStreak(PlayerProfile p)
        {
            if (p?.history == null) return 0;
            int n = 0;
            foreach (var h in p.history) { if (h.win) break; n++; }
            return n;
        }

        public static MatchRequest RequestFor(PlayerProfile p, uint seed) => new MatchRequest
        {
            playerId = p?.id ?? "local",
            playerName = string.IsNullOrEmpty(p?.name) ? "Toi" : p.name,
            trophies = p?.trophies ?? 0,
            level = p?.level ?? 1,
            avgCardLevel = AvgCardLevel(p),
            lossStreak = LossStreak(p),
            seed = seed,
        };

        static MatchSetup Base(GameMode mode, MatchConfig cfg, uint seed) => new MatchSetup
        {
            mode = mode,
            seed = seed,
            matchId = mode.Key() + "-" + seed.ToString("x8"),
            duration = cfg.duration,
            fallsPerPlayer = cfg.fallsPerPlayer,
            pressure = true,
        };

        /// <summary>Partie classée à partir d'un ticket (local ou serveur).</summary>
        public static MatchSetup Ranked(MatchTicket t, MatchConfig cfg)
        {
            var s = Base(GameMode.Ranked, cfg, t.seed);
            s.matchId = t.matchId;
            s.opponent = t.opponent;
            s.ai = AiProfiles.AtRating(t.rating);
            s.aiSpellLevel = Clamp(t.aiSpellLevel, 1, MaxSpellLevel);
            if (t.duration > 0f) s.duration = t.duration;
            if (t.fallsPerPlayer > 0) s.fallsPerPlayer = t.fallsPerPlayer;
            if (t.online)
            {
                // vrai joueur en face : l'IA ne pilote pas son camp (c'est le réseau qui le fait)
                s.online = true;
                s.seat = t.seat;
                s.ai = AiProfiles.For(AiDifficulty.Mannequin);
                s.ai.difficulty = AiDifficulty.Normal;
            }
            return s;
        }

        public static MatchSetup Duel(PlayerProfile p, AiDifficulty d, MatchConfig cfg, uint seed)
        {
            if (d == AiDifficulty.Mannequin) d = AiDifficulty.Facile; // le mannequin est réservé à l'entraînement
            var s = Base(GameMode.Duel, cfg, seed);
            s.ai = AiProfiles.For(d);
            s.aiSpellLevel = Clamp((int)Math.Round(AvgCardLevel(p)) + SpellOffset(d), 1, MaxSpellLevel);
            s.opponent = new OpponentInfo { id = "ai", name = "IA · " + DifficultyName(d), trophies = p?.trophies ?? 0,
                leagueId = Rules.LeagueFor(p?.trophies ?? 0).Id, level = p?.level ?? 1, isBot = true };
            return s;
        }

        public static MatchSetup Training(PlayerProfile p, TrainingOptions o, MatchConfig cfg, uint seed)
        {
            o = o ?? new TrainingOptions();
            var s = Base(GameMode.Training, cfg, seed);
            s.duration = Math.Max(0f, o.duration);
            s.fallsPerPlayer = Math.Max(0, o.fallsPerPlayer);
            s.pressure = o.pressure;
            s.ai = AiProfiles.For(o.difficulty);
            s.aiSpellLevel = Clamp((int)Math.Round(AvgCardLevel(p)), 1, MaxSpellLevel);
            s.opponent = new OpponentInfo { id = "dummy", name = o.difficulty == AiDifficulty.Mannequin ? "Mannequin" : "Sparring · " + DifficultyName(o.difficulty),
                isBot = true };
            return s;
        }

        static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;
    }
}

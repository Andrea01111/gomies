// ============================================================
// GOMIES — Matchmaking. Hors ligne, LocalMatchmaker « trouve » un
// adversaire fictif (bot) calé sur les trophées du joueur, avec une
// attente simulée. La forme (MatchRequest → MatchTicket) est celle du
// service en ligne : OnlineMatchmaker remplit le même ticket depuis le
// serveur (IOnlineDuelService), avec isBot = false contre un humain.
// ============================================================
using System;
using System.Threading;
using System.Threading.Tasks;
using Gomies.Core;
using Gomies.Meta;

namespace Gomies.Match
{
    [Serializable]
    public sealed class MatchRequest
    {
        public string playerId = "local";
        public string playerName = "Toi";
        public int trophies;
        public int level = 1;
        /// <summary>Niveau moyen des cartes de sorts (équilibrage).</summary>
        public float avgCardLevel = 1f;
        /// <summary>Défaites consécutives récentes (aide au matchmaking, façon Clash Royale).</summary>
        public int lossStreak;
        public string region = "local";
        /// <summary>Graine de la recherche (horloge, compteur…) : même graine = même adversaire.</summary>
        public uint seed = 1;
    }

    [Serializable]
    public sealed class MatchTicket
    {
        public string matchId = "";
        /// <summary>Graine commune de la partie (tube, récif).</summary>
        public uint seed = 1;
        public string region = "local";
        public OpponentInfo opponent = new OpponentInfo();
        /// <summary>Force de l'adversaire 0..1 (AiProfiles.AtRating).</summary>
        public float rating;
        /// <summary>Niveau des sorts de l'adversaire (= ligue du joueur pour un bot).</summary>
        public int aiSpellLevel = 1;
        /// <summary>Durée de recherche à afficher (s).</summary>
        public float searchSeconds = 2f;
        /// <summary>Duel en ligne contre un vrai joueur (OnlineMatchmaker) : IA coupée, synchro par le module Online.</summary>
        public bool online;
        /// <summary>En ligne : siège local (A = hôte).</summary>
        public DuelSeat seat = DuelSeat.A;
        /// <summary>Durée et lâchers imposés par le serveur (0 = valeurs de MatchConfig).</summary>
        public float duration;
        public int fallsPerPlayer;
    }

    public interface IMatchmaker
    {
        /// <summary>Cherche un adversaire. Annulable (bouton « Annuler » de l'écran de recherche).</summary>
        Task<MatchTicket> FindMatch(MatchRequest request, CancellationToken ct);
    }

    /// <summary>Appariement local déterministe (fonction pure) + attente simulée.</summary>
    public sealed class LocalMatchmaker : IMatchmaker
    {
        /// <summary>Échelle de l'attente (0 en test).</summary>
        public float WaitScale = 1f;
        /// <summary>Attente réelle ; Task.Delay par défaut (le runtime peut la remplacer).</summary>
        public Func<float, CancellationToken, Task> Wait = (s, ct) => Task.Delay(TimeSpan.FromSeconds(s), ct);

        public async Task<MatchTicket> FindMatch(MatchRequest request, CancellationToken ct)
        {
            var t = Pair(request);
            float wait = t.searchSeconds * WaitScale;
            if (wait > 0f) await Wait(wait, ct);
            ct.ThrowIfCancellationRequested();
            return t;
        }

        // Force de base par ligue (prairie → olympe), puis progression dans la ligue.
        static readonly float[] LeagueRating = { 0.05f, 0.3f, 0.5f, 0.7f, 0.88f };
        const float InLeagueSpan = 0.14f;
        const float Jitter = 0.05f;
        /// <summary>Aide après 3 défaites d'affilée : adversaire un peu plus faible.</summary>
        public const int AidStreak = 3;
        public const float AidRating = 0.12f;
        public const int TrophySpread = 40;

        static readonly string[] Prefix = { "Gélatine", "Bonbon", "Guimauve", "Réglisse", "Caramel", "Praline", "Berlingot", "Nougat", "Sucette", "Chamallow" };
        static readonly string[] Suffix = { "Rebondissant", "Furtif", "Glouton", "Pétillant", "Royal", "Sauvage", "Moelleux", "Turbo", "Cosmique", "Têtu" };
        static readonly string[] BotSkins = { "c-bleu", "c-rose", "c-jaune", "c-violet", "c-turquoise", "c-orange" };

        public static int LeagueIndex(int trophies)
        {
            var l = Rules.LeagueFor(trophies);
            return Math.Max(0, Array.FindIndex(Catalog.Leagues, x => x.Id == l.Id));
        }

        /// <summary>Force 0..1 attendue pour ces trophées (sans aléa).</summary>
        public static float RatingFor(int trophies, int lossStreak = 0)
        {
            int i = LeagueIndex(trophies);
            var L = Catalog.Leagues;
            float progress = 0f;
            if (i + 1 < L.Length) progress = (trophies - L[i].Min) / (float)Math.Max(1, L[i + 1].Min - L[i].Min);
            else progress = Math.Min(1f, (trophies - L[i].Min) / 1000f);
            float r = LeagueRating[Math.Min(i, LeagueRating.Length - 1)] + InLeagueSpan * Clamp01(progress);
            if (lossStreak >= AidStreak) r -= AidRating;
            return Clamp01(r);
        }

        /// <summary>Appariement pur : même requête = même ticket.</summary>
        public static MatchTicket Pair(MatchRequest req)
        {
            var rng = new MatchRng(req.seed ^ 0xA511E9B3u);
            int oppTrophies = Math.Max(0, req.trophies + rng.Range(-TrophySpread, TrophySpread + 1));
            var oppLeague = Rules.LeagueFor(oppTrophies);
            float rating = Clamp01(RatingFor(req.trophies, req.lossStreak) + rng.Range(-Jitter, Jitter));
            var playerLeague = Rules.LeagueFor(req.trophies);
            uint seed = rng.NextUInt();
            return new MatchTicket
            {
                matchId = "local-" + seed.ToString("x8"),
                seed = seed,
                region = req.region,
                rating = rating,
                // choix d'Andrea : l'IA est calée sur la ligue du joueur
                aiSpellLevel = playerLeague.AiLevel,
                searchSeconds = rng.Range(1.6f, 4.2f),
                opponent = new OpponentInfo
                {
                    id = "bot-" + (seed & 0xFFFF).ToString("x4"),
                    name = rng.Pick(Prefix) + " " + rng.Pick(Suffix),
                    trophies = oppTrophies,
                    leagueId = oppLeague.Id,
                    level = Math.Max(1, req.level + rng.Range(-1, 2)),
                    skinId = rng.Pick(BotSkins),
                    isBot = true,
                },
            };
        }

        static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }
}

// ============================================================
// GOMIES — Matchmaking du classé quand un compte en ligne est branché
// (remplace RemoteMatchmaker) : passe par le contrat Core
// IOnlineDuelService (module Online : serveur réel ou simulé), puis
// traduit le ticket du serveur en MatchTicket. Contre un humain :
// online = true (IA coupée, synchro réseau). Si le serveur complète
// avec un bot : partie locale contre l'IA, mais ticket émis par le
// serveur, donc résultat arbitré par lui (anti-triche).
// ============================================================
using System.Threading;
using System.Threading.Tasks;
using Gomies.Core;

namespace Gomies.Match
{
    public sealed class OnlineMatchmaker : IMatchmaker
    {
        readonly IOnlineDuelService _service;

        public OnlineMatchmaker(IOnlineDuelService service) { _service = service; }

        public async Task<MatchTicket> FindMatch(MatchRequest request, CancellationToken ct)
        {
            var t = await _service.FindDuel(new DuelRequest
            {
                playerName = request.playerName,
                trophies = request.trophies,   // indicatif : le serveur lit ses propres trophées
                level = request.level,
                avgCardLevel = request.avgCardLevel,
                region = request.region,
            }, ct);
            return ToMatchTicket(t);
        }

        public static MatchTicket ToMatchTicket(DuelTicket t) => new MatchTicket
        {
            matchId = t.matchId,
            seed = t.seed,
            opponent = t.opponent ?? new OpponentInfo(),
            rating = t.botRating,
            aiSpellLevel = t.aiSpellLevel,
            searchSeconds = t.searchSeconds,
            online = !t.VsBot,
            seat = t.seat,
            duration = t.duration,
            fallsPerPlayer = t.fallsPerPlayer,
        };
    }
}

// ============================================================
// GOMIES — File d'attente du classé en ligne. Appariement par trophées
// avec une fenêtre qui s'élargit avec l'attente (±60, puis +30/s), puis
// complément par un bot après DuelRequest.botAfter secondes (le bot est
// celui de LocalMatchmaker : même nom, même force calée sur les
// trophées, sorts au niveau de la ligue du joueur, choix d'Andrea).
// ============================================================
using System;
using System.Collections.Generic;
using Gomies.Core;
using Gomies.Match;
using Gomies.Meta;

namespace Gomies.Online.Server
{
    public enum TicketStatus { Searching, Matched, Cancelled, Expired }

    public sealed class QueueTicket
    {
        public string id;
        public string accountId;
        public DuelRequest request;
        public long since;
        public TicketStatus status;
        public DuelTicket result;
    }

    public sealed class ServerMatchmaking
    {
        public int BaseWindow = 60;
        public float WidenPerSecond = 30f;
        public float MinBotAfter = 5f, MaxBotAfter = 60f;
        /// <summary>Un ticket non relevé est oublié après ce délai (ms).</summary>
        public long TicketTtlMs = 120_000;

        readonly IClock _clock;
        readonly Dictionary<string, QueueTicket> _tickets = new Dictionary<string, QueueTicket>();
        readonly List<QueueTicket> _queue = new List<QueueTicket>();
        readonly object _lock = new object();
        readonly Random _rng = new Random();

        /// <summary>Deux joueurs trouvés : le serveur crée la salle et remplit les deux tickets.</summary>
        public Func<QueueTicket, QueueTicket, (DuelTicket a, DuelTicket b)> PairFound;
        /// <summary>Personne en vue : partie contre un bot (ticket émis par le serveur, rapport arbitré seul).</summary>
        public Func<QueueTicket, DuelTicket> BotFill;

        public ServerMatchmaking(IClock clock) { _clock = clock; }

        public QueueTicket Enqueue(string accountId, DuelRequest req)
        {
            lock (_lock)
            {
                // un seul ticket actif par compte
                foreach (var q in _queue) if (q.accountId == accountId) { q.status = TicketStatus.Cancelled; }
                _queue.RemoveAll(q => q.accountId == accountId);
                var t = new QueueTicket
                {
                    id = "tkt_" + ServerAccounts.RandomToken(9), accountId = accountId, request = req ?? new DuelRequest(),
                    since = _clock.NowMs, status = TicketStatus.Searching,
                };
                t.request.botAfter = Math.Max(MinBotAfter, Math.Min(MaxBotAfter, t.request.botAfter));
                _tickets[t.id] = t;
                _queue.Add(t);
                return t;
            }
        }

        public QueueTicket Get(string ticketId, string accountId)
        {
            lock (_lock) return ticketId != null && _tickets.TryGetValue(ticketId, out var t) && t.accountId == accountId ? t : null;
        }

        public bool Cancel(string ticketId, string accountId)
        {
            lock (_lock)
            {
                var t = Get(ticketId, accountId);
                if (t == null || t.status != TicketStatus.Searching) return false;
                t.status = TicketStatus.Cancelled;
                _queue.Remove(t);
                return true;
            }
        }

        public int Window(QueueTicket t, long now) => BaseWindow + (int)(WidenPerSecond * (now - t.since) / 1000f);

        public void Tick()
        {
            long now = _clock.NowMs;
            lock (_lock)
            {
                _queue.Sort((x, y) => x.since.CompareTo(y.since));
                for (int i = 0; i < _queue.Count; i++)
                {
                    var a = _queue[i];
                    if (a.status != TicketStatus.Searching) continue;
                    QueueTicket best = null;
                    int bestGap = int.MaxValue;
                    for (int j = i + 1; j < _queue.Count; j++)
                    {
                        var b = _queue[j];
                        if (b.status != TicketStatus.Searching || b.accountId == a.accountId) continue;
                        int gap = Math.Abs(a.request.trophies - b.request.trophies);
                        if (gap <= Math.Min(Window(a, now), Window(b, now)) && gap < bestGap) { best = b; bestGap = gap; }
                    }
                    if (best != null && PairFound != null)
                    {
                        var (ta, tb) = PairFound(a, best);
                        Matched(a, ta, now);
                        Matched(best, tb, now);
                    }
                    else if (now - a.since >= a.request.botAfter * 1000f && BotFill != null)
                    {
                        Matched(a, BotFill(a), now);
                    }
                }
                _queue.RemoveAll(q => q.status != TicketStatus.Searching);
                // ménage des tickets terminés non relevés
                var old = new List<string>();
                foreach (var kv in _tickets) if (kv.Value.status != TicketStatus.Searching && now - kv.Value.since > TicketTtlMs) old.Add(kv.Key);
                foreach (var k in old) _tickets.Remove(k);
            }
        }

        static void Matched(QueueTicket t, DuelTicket d, long now)
        {
            t.status = TicketStatus.Matched;
            d.searchSeconds = (now - t.since) / 1000f;
            t.result = d;
        }

        public uint NewSeed()
        {
            lock (_lock) return (uint)_rng.Next(1, int.MaxValue);
        }

        /// <summary>Bot du matchmaking local, calé sur les trophées du joueur.</summary>
        public static DuelTicket BotTicket(string matchId, DuelRequest req, uint seed, MatchSetup defaults)
        {
            var pair = LocalMatchmaker.Pair(new MatchRequest
            {
                playerName = req.playerName, trophies = req.trophies, level = req.level, avgCardLevel = req.avgCardLevel, seed = seed,
            });
            return new DuelTicket
            {
                matchId = matchId, seed = pair.seed, seat = DuelSeat.A, opponent = pair.opponent,
                duration = defaults.duration, fallsPerPlayer = defaults.fallsPerPlayer,
                botRating = pair.rating, aiSpellLevel = pair.aiSpellLevel,
            };
        }

        /// <summary>Carte de l'adversaire humain vue par l'autre joueur.</summary>
        public static OpponentInfo Card(AccountRecord acc, DuelRequest req, PlayerProfile p) => new OpponentInfo
        {
            id = acc?.id ?? "",
            name = !string.IsNullOrEmpty(p?.name) ? p.name : string.IsNullOrEmpty(req.playerName) ? "Joueur" : req.playerName,
            trophies = p?.trophies ?? req.trophies,
            leagueId = Rules.LeagueFor(p?.trophies ?? req.trophies).Id,
            level = p?.level ?? req.level,
            skinId = p?.skins?.color ?? req.skinId ?? "",
            isBot = false,
        };
    }
}

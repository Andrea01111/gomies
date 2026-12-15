// ============================================================
// GOMIES — Relais des salles de duel (serveur). Chaque salle a deux
// sièges ; un jeton signé (HMAC) par siège. Le relais :
//  · fait passer les paquets entre les deux joueurs (et rien d'autre :
//    l'invité ne peut parler qu'à l'hôte, avec ses seuls paquets) ;
//  · donne l'heure (Ping/Pong) et fixe le GO commun quand les deux sont prêts ;
//  · garde le siège d'un joueur déconnecté pendant GraceMs ; au-delà, abandon ;
//  · OBSERVE les événements de l'hôte et les atterrissages de l'invité
//    pour l'arbitre : c'est ce journal-là qui fait foi, pas les rapports.
// Indépendant du transport (IRelayEndpoint) : LoopbackNetwork en test,
// WebSocket ASP.NET dans server/.
// ============================================================
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using Gomies.Core;

namespace Gomies.Online.Server
{
    public sealed class DuelRoom
    {
        public string matchId;
        public MatchSetup setup;
        public readonly string[] accounts = new string[2];
        public readonly OpponentInfo[] cards = new OpponentInfo[2];
        public readonly IPeerLink[] peers = new IPeerLink[2];
        public readonly bool[] ready = new bool[2];
        public readonly long[] lostAt = { -1, -1 };
        public readonly DuelReport[] reports = new DuelReport[2];
        public readonly DuelLog log = new DuelLog();
        public int guestLandings;
        public long createdAt, startAt = -1, endAt = -1;
        public DuelSeat? forfeit;
        public DuelVerdict verdict;
        public DuelStats stats;
        public bool hostEnded;

        public bool Started => startAt >= 0;
        public bool Closed => verdict != null;
        /// <summary>Temps de partie (s) à une heure serveur donnée.</summary>
        public float MatchTime(long now) => startAt < 0 ? 0f : (now - startAt) / 1000f;
    }

    public sealed class DuelRelay : IRelayEndpoint
    {
        /// <summary>Délai de reconnexion avant abandon (ms).</summary>
        public long GraceMs = 15_000;
        /// <summary>Le second joueur doit arriver dans ce délai, sinon partie annulée (ms).</summary>
        public long JoinTimeoutMs = 30_000;
        /// <summary>Délai entre « tous prêts » et le GO commun (ms) : compte à rebours de 3 s + marge de latence.</summary>
        public long StartDelayMs = 4000;
        /// <summary>Rapports attendus au plus ce délai après la fin (ms).</summary>
        public long ReportTimeoutMs = 10_000;
        /// <summary>Paquets max par seconde et par joueur (au-delà : ignorés).</summary>
        public int MaxPacketsPerSecond = 120;

        readonly IClock _clock;
        readonly byte[] _secret;
        readonly Dictionary<string, DuelRoom> _rooms = new Dictionary<string, DuelRoom>();
        readonly Dictionary<IPeerLink, (DuelRoom room, int seat)> _bySeat = new Dictionary<IPeerLink, (DuelRoom, int)>();
        readonly Dictionary<IPeerLink, (long second, int count)> _rate = new Dictionary<IPeerLink, (long, int)>();
        readonly object _lock = new object();

        /// <summary>Verdict prononcé (le serveur met les profils à jour).</summary>
        public event Action<DuelRoom> Judged;

        public DuelRelay(IClock clock, byte[] secret)
        {
            _clock = clock;
            _secret = secret ?? throw new ArgumentNullException(nameof(secret));
        }

        public DuelRoom Open(string matchId, MatchSetup setup, string accountA, string accountB, OpponentInfo cardA, OpponentInfo cardB)
        {
            var r = new DuelRoom { matchId = matchId, setup = setup, createdAt = _clock.NowMs };
            r.accounts[0] = accountA; r.accounts[1] = accountB;
            r.cards[0] = cardA; r.cards[1] = cardB;
            lock (_lock) _rooms[matchId] = r;
            return r;
        }

        public DuelRoom Room(string matchId)
        {
            lock (_lock) return matchId != null && _rooms.TryGetValue(matchId, out var r) ? r : null;
        }

        /// <summary>Jeton du siège : HMAC(secret, matchId|siège|compte).</summary>
        public string SeatToken(string matchId, DuelSeat seat, string account)
        {
            using var h = new HMACSHA256(_secret);
            var mac = h.ComputeHash(Encoding.UTF8.GetBytes(matchId + "|" + (int)seat + "|" + account));
            return (int)seat + "." + Convert.ToBase64String(mac).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        // ============================================================
        public void OnConnected(IPeerLink peer) { }

        public void OnDisconnected(IPeerLink peer, string reason)
        {
            lock (_lock)
            {
                _rate.Remove(peer);
                if (!_bySeat.TryGetValue(peer, out var s)) return;
                _bySeat.Remove(peer);
                var r = s.room;
                if (r.peers[s.seat] != peer) return; // déjà remplacé par une reconnexion
                r.peers[s.seat] = null;
                if (r.Closed) return;
                r.lostAt[s.seat] = _clock.NowMs;
                SendTo(r, 1 - s.seat, new DuelPacket { kind = PacketKind.Peer, flag = false });
            }
        }

        public void OnReceived(IPeerLink peer, byte[] data)
        {
            DuelPacket p;
            try { p = PacketCodec.Decode(data); }
            catch (FormatException) { peer.Close("paquet invalide"); return; }
            lock (_lock)
            {
                if (!Allow(peer)) return;
                if (!_bySeat.TryGetValue(peer, out var s))
                {
                    if (p.kind == PacketKind.Hello) Join(peer, p);
                    else peer.Close("présentation attendue");
                    return;
                }
                Route(s.room, s.seat, peer, p);
            }
        }

        bool Allow(IPeerLink peer)
        {
            long sec = _clock.NowMs / 1000;
            _rate.TryGetValue(peer, out var r);
            if (r.second != sec) r = (sec, 0);
            r.count++;
            _rate[peer] = r;
            return r.count <= MaxPacketsPerSecond;
        }

        void Join(IPeerLink peer, DuelPacket hello)
        {
            var r = Room(hello.matchId);
            if (r == null || r.Closed) { Refuse(peer, "Partie introuvable ou terminée"); return; }
            int seat = hello.token.StartsWith("1.", StringComparison.Ordinal) ? 1 : 0;
            if (!FixedEquals(hello.token, SeatToken(r.matchId, (DuelSeat)seat, r.accounts[seat]))) { Refuse(peer, "Jeton de salle invalide"); return; }
            var old = r.peers[seat];
            if (old != null && old != peer) { _bySeat.Remove(old); old.Close("connexion remplacée"); }
            r.peers[seat] = peer;
            r.lostAt[seat] = -1;
            _bySeat[peer] = (r, seat);
            bool other = r.peers[1 - seat] != null;
            Send(peer, new DuelPacket { kind = PacketKind.Welcome, seat = (DuelSeat)seat, flag = other, serverTime = _clock.NowMs });
            SendTo(r, 1 - seat, new DuelPacket { kind = PacketKind.Peer, flag = true });
            if (r.Started) Send(peer, new DuelPacket { kind = PacketKind.Start, serverTime = r.startAt });
        }

        void Refuse(IPeerLink peer, string why)
        {
            Send(peer, DuelPacket.Fail(why));
            peer.Close(why);
        }

        void Route(DuelRoom r, int seat, IPeerLink peer, DuelPacket p)
        {
            long now = _clock.NowMs;
            bool host = seat == 0;
            switch (p.kind)
            {
                case PacketKind.Ping:
                    Send(peer, new DuelPacket { kind = PacketKind.Pong, clientTime = p.clientTime, serverTime = now });
                    return;
                case PacketKind.Ready:
                    r.ready[seat] = true;
                    if (!r.Started && r.ready[0] && r.ready[1])
                    {
                        r.startAt = now + StartDelayMs;
                        Broadcast(r, new DuelPacket { kind = PacketKind.Start, serverTime = r.startAt });
                    }
                    return;
                case PacketKind.Bye:
                    return;
                case PacketKind.Forfeit:
                    if (r.Closed || r.forfeit.HasValue) return;
                    r.forfeit = (DuelSeat)seat;
                    SendTo(r, 1 - seat, DuelPacket.ForfeitNow());
                    if (r.endAt < 0) r.endAt = now;
                    return;
                case PacketKind.Report:
                    if (p.report == null) return;
                    p.report.seat = (DuelSeat)seat;  // on ne croit pas le siège annoncé
                    r.reports[seat] = p.report;
                    if (r.endAt < 0) r.endAt = now;
                    TryJudge(r, now, false);
                    return;
            }
            if (r.Closed) return;
            // paquets de jeu : chacun n'envoie que ce que son rôle autorise
            switch (p.kind)
            {
                case PacketKind.Ghost:
                    break;
                case PacketKind.Land when !host:
                    if (p.landing.kind == NetLandingKind.Drop) r.guestLandings++;
                    break;
                case PacketKind.Merge when !host:
                case PacketKind.Drag when !host:
                case PacketKind.Cast when !host:
                    break;
                case PacketKind.Snapshot when host:
                    break;
                case PacketKind.Event when host:
                    var e = p.ev;
                    e.t = Math.Min(e.t, r.MatchTime(now) + 2f); // l'hôte ne peut pas dater dans le futur
                    p.ev = e;
                    r.log.Add(e);
                    break;
                case PacketKind.End when host:
                    r.hostEnded = true;
                    if (r.endAt < 0) r.endAt = now;
                    break;
                default:
                    return; // refusé silencieusement
            }
            SendTo(r, 1 - seat, p);
        }

        // ============================================================
        /// <summary>Délais : abandon après la période de grâce, annulation si personne, arbitrage sans rapport.</summary>
        public void Tick()
        {
            long now = _clock.NowMs;
            lock (_lock)
            {
                var done = new List<string>();
                foreach (var r in _rooms.Values)
                {
                    if (r.Closed)
                    {
                        if (now - r.endAt > 60_000) done.Add(r.matchId);
                        continue;
                    }
                    // personne n'est venu
                    if (!r.Started && now - r.createdAt > JoinTimeoutMs && (r.peers[0] == null || r.peers[1] == null) && r.lostAt[0] < 0 && r.lostAt[1] < 0)
                    {
                        if (r.peers[0] == null && r.peers[1] == null) Close(r, VerdictStatus.Void, DuelSeat.A, "aucun joueur");
                        else r.forfeit = r.peers[0] == null ? DuelSeat.A : DuelSeat.B;
                    }
                    for (int s = 0; s < 2; s++)
                        if (r.lostAt[s] >= 0 && now - r.lostAt[s] > GraceMs && !r.forfeit.HasValue && r.endAt < 0)
                        {
                            r.forfeit = (DuelSeat)s;
                            r.endAt = now;
                        }
                    // partie trop longue (hôte muet) : on tranche
                    float maxLen = (r.setup.duration > 0 ? r.setup.duration : 3600f) + 120f;
                    if (r.Started && r.MatchTime(now) > maxLen && r.endAt < 0) r.endAt = now;
                    if (r.forfeit.HasValue && r.endAt < 0) r.endAt = now;
                    if (!r.Closed) TryJudge(r, now, r.forfeit.HasValue || (r.endAt >= 0 && now - r.endAt > ReportTimeoutMs));
                }
                foreach (var id in done) _rooms.Remove(id);
            }
        }

        void TryJudge(DuelRoom r, long now, bool force)
        {
            if (r.Closed) return;
            bool all = r.reports[0] != null && r.reports[1] != null;
            if (!all && !force) return;
            var lim = RefereeLimits.For(r.setup);
            r.verdict = DuelReferee.JudgeOnline(r.matchId, r.log.Events, r.guestLandings, r.reports[0], r.reports[1], r.forfeit, lim, out var st);
            r.stats = st;
            if (r.endAt < 0) r.endAt = now;
            Broadcast(r, new DuelPacket { kind = PacketKind.Verdict, verdict = r.verdict });
            Judged?.Invoke(r);
        }

        void Close(DuelRoom r, VerdictStatus status, DuelSeat winner, string note)
        {
            r.verdict = new DuelVerdict { matchId = r.matchId, status = status, winner = winner, note = note, reason = MatchReasonsWire.Forfeit };
            r.stats = new DuelStats();
            r.endAt = _clock.NowMs;
            Broadcast(r, new DuelPacket { kind = PacketKind.Verdict, verdict = r.verdict });
            Judged?.Invoke(r);
        }

        void Broadcast(DuelRoom r, DuelPacket p)
        {
            var bytes = PacketCodec.Encode(p);
            for (int s = 0; s < 2; s++) r.peers[s]?.Send(bytes);
        }

        void SendTo(DuelRoom r, int seat, DuelPacket p) => r.peers[seat]?.Send(PacketCodec.Encode(p));
        static void Send(IPeerLink peer, DuelPacket p) => peer.Send(PacketCodec.Encode(p));

        static bool FixedEquals(string a, string b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int d = 0;
            for (int i = 0; i < a.Length; i++) d |= a[i] ^ b[i];
            return d == 0;
        }
    }
}

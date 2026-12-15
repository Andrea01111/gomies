// ============================================================
// GOMIES — Mode simulé : tout le jeu en ligne SANS serveur. Le vrai
// GameServer tourne en mémoire, le relais passe par LoopbackNetwork
// (latence réglable), et un rival sans tête (SimulatedRival) entre en
// file avec toi pour jouer l'invité d'un duel : il lâche des Gomies,
// fusionne ses paires, envoie son fantôme et son rapport. Les services
// exposés sont les mêmes contrats Core que la version serveur.
// Activé par OnlineConfig.mode = Simulated (menu Gomies > En ligne).
// ============================================================
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Gomies.Core;
using Gomies.Meta;
using Gomies.Online.Server;

namespace Gomies.Online.Simulation
{
    public sealed class SimulatedOnline
    {
        public readonly GameServer Server;
        public readonly LoopbackNetwork Network;
        public readonly IClock Clock;
        public readonly IJsonCodec Json;
        public readonly AccountClient Accounts;
        public readonly SimProfileBackend Profiles;
        public readonly OnlineDuelClient Duels;
        public SimulatedRival Rival { get; private set; }
        /// <summary>Un rival entre en file avec le joueur (sinon : bot du serveur après l'attente).</summary>
        public bool RivalEnabled = true;

        public SimulatedOnline(IJsonCodec json, IClock clock = null, ISessionStore sessions = null, string deviceId = "sim-device",
            int latencyMs = 50, int jitterMs = 15, Func<float, CancellationToken, Task> wait = null)
        {
            Json = json;
            Clock = clock ?? SystemClock.Instance;
            var opts = new GameServerOptions { ReportWaitMs = 4000, FriendlyCooldownMs = 0 };
            Server = new GameServer(opts, Clock);
            opts.FirstIsHost = (a, b) => Rival == null || a != Rival.AccountId;
            Network = new LoopbackNetwork(Clock) { Server = Server.Relay, LatencyMs = latencyMs, JitterMs = jitterMs };
            var auth = new SimAuthApi(Server);
            Accounts = new AccountClient(auth, sessions ?? new MemorySessionStore(), json, Clock, deviceId);
            Profiles = new SimProfileBackend(Server, Accounts, json);
            var api = new SimDuelApi(Server, Accounts, this);
            Duels = new OnlineDuelClient(api, () => Network.CreateClient(), Clock, wait);
        }

        /// <summary>À chaque image : réseau, serveur, rival.</summary>
        public void Tick()
        {
            Network.Pump();
            Server.Tick();
            Rival?.Tick();
            Network.Pump();
        }

        internal void OnPlayerQueued()
        {
            if (!RivalEnabled) return;
            if (Rival == null || Rival.Done) Rival = new SimulatedRival(this, "sim-rival-" + Clock.NowMs);
            Rival.Queue();
        }
    }

    // ---------------------------------------------------------------- comptes

    public sealed class SimAuthApi : IAuthApi
    {
        readonly GameServer _s;
        public SimAuthApi(GameServer s) { _s = s; }
        public Task<AuthReply> Guest(string deviceId, CancellationToken ct) => Task.FromResult(_s.Accounts.Guest(deviceId));
        public Task<AuthReply> SignIn(string p, string c, CancellationToken ct) => Task.FromResult(_s.Accounts.SignIn(p, c));
        public Task<AuthReply> Link(string t, string p, string c, CancellationToken ct) => Task.FromResult(_s.Accounts.Link(t, p, c));
        public Task<AuthReply> Refresh(string r, CancellationToken ct) => Task.FromResult(_s.Accounts.Refresh(r));
    }

    // ---------------------------------------------------------------- profil

    public sealed class SimProfileBackend : IProfileBackend
    {
        readonly GameServer _s;
        readonly AccountClient _acc;
        readonly IJsonCodec _json;
        /// <summary>Simule une coupure réseau (tests du cache hors ligne).</summary>
        public bool Offline;

        public SimProfileBackend(GameServer s, AccountClient acc, IJsonCodec json) { _s = s; _acc = acc; _json = json; }

        async Task<string> Account(CancellationToken ct)
        {
            var token = await _acc.Token(ct);
            return _s.Accounts.Authenticate(token);
        }

        public async Task<BackendReply> Fetch(CancellationToken ct = default)
        {
            if (Offline) return BackendReply.Fail("Hors ligne");
            var id = await Account(ct);
            if (id == null) return BackendReply.Fail("Session expirée", 401, false);
            return BackendReply.Of(_json.ToJson(_s.GetProfile(id)));
        }

        public async Task<BackendReply> Run(string action, string argsJson, CancellationToken ct = default)
        {
            if (Offline) return BackendReply.Fail("Hors ligne");
            var id = await Account(ct);
            if (id == null) return BackendReply.Fail("Session expirée", 401, false);
            var args = string.IsNullOrEmpty(argsJson) ? new ActionArgs() : _json.FromJson<ActionArgs>(argsJson);
            return BackendReply.Of(_json.ToJson(await _s.Run(id, action, args)));
        }

        public async Task<BackendReply> Import(string profileJson, CancellationToken ct = default)
        {
            if (Offline) return BackendReply.Fail("Hors ligne");
            var id = await Account(ct);
            if (id == null) return BackendReply.Fail("Session expirée", 401, false);
            return BackendReply.Of(_json.ToJson(_s.Import(id, _json.FromJson<PlayerProfile>(profileJson))));
        }
    }

    // ---------------------------------------------------------------- duel

    sealed class SimDuelApi : IDuelApi
    {
        readonly GameServer _s;
        readonly AccountClient _acc;
        readonly SimulatedOnline _sim;

        public SimDuelApi(GameServer s, AccountClient acc, SimulatedOnline sim) { _s = s; _acc = acc; _sim = sim; }

        async Task<string> Account() => _s.Accounts.Authenticate(await _acc.Token());

        public async Task<QueueReply> Queue(DuelRequest request, CancellationToken ct)
        {
            var id = await Account();
            if (id == null) return new QueueReply { error = "Connecte-toi pour jouer en ligne" };
            var t = _s.Queue(id, request);
            _sim.OnPlayerQueued();
            return new QueueReply { ticketId = t.id };
        }

        public async Task<PollReply> Poll(string ticketId, CancellationToken ct)
        {
            var id = await Account();
            _sim.Tick();
            return SimPolling.Reply(_s.Matchmaking.Get(ticketId, id));
        }

        public async Task Cancel(string ticketId)
        {
            var id = await Account();
            _s.Matchmaking.Cancel(ticketId, id);
        }

        public async Task<DuelVerdict> SubmitSolo(DuelReport report, CancellationToken ct)
        {
            var id = await Account();
            return _s.SubmitSolo(id, report);
        }
    }

    static class SimPolling
    {
        public static PollReply Reply(QueueTicket t)
        {
            if (t == null) return new PollReply { status = "expired" };
            switch (t.status)
            {
                case TicketStatus.Matched: return new PollReply { status = "matched", ticket = t.result };
                case TicketStatus.Cancelled: return new PollReply { status = "cancelled" };
                case TicketStatus.Expired: return new PollReply { status = "expired" };
                default: return new PollReply { status = "searching" };
            }
        }
    }

    // ---------------------------------------------------------------- rival sans tête

    /// <summary>
    /// Adversaire simulé (invité) : rejoint la salle, lâche ses Gomies à intervalle régulier
    /// (comme une chute réussie), fusionne ses paires vues dans les instantanés, envoie son fantôme,
    /// puis son rapport. Assez pour tester tout le duel en ligne seul dans l'éditeur.
    /// </summary>
    public sealed class SimulatedRival
    {
        readonly SimulatedOnline _sim;
        readonly Random _rng;
        readonly string _device;
        readonly List<NetGomie> _last = new List<NetGomie>();
        string _account, _ticketId;
        DuelSession _session;
        DuelLog _seen = new DuelLog();
        long _nextLand, _nextMerge, _nextGhost;
        int _landed;

        /// <summary>Secondes entre deux lâchers (une chute dure ~4 s dans le prototype).</summary>
        public float LandEvery = 4.5f;
        public float MergeEvery = 1.5f;
        public string AccountId => _account;
        public bool Done { get; private set; }
        public DuelSession Session => _session;
        public DuelVerdict Verdict => _session?.Verdict;

        public SimulatedRival(SimulatedOnline sim, string device, int seed = 7)
        {
            _sim = sim;
            _device = device;
            _rng = new Random(seed);
            var r = sim.Server.Accounts.Guest(device);
            _account = r.session.accountId;
            sim.Server.Run(_account, MetaActions.Rename, new ActionArgs { name = "Rival simulé" }).Wait();
        }

        public void Queue()
        {
            if (_ticketId != null) return;
            _ticketId = _sim.Server.Queue(_account, new DuelRequest { playerName = "Rival simulé", botAfter = 60f }).id;
        }

        public void Tick()
        {
            if (Done) return;
            long now = _sim.Clock.NowMs;
            if (_session == null)
            {
                if (_ticketId == null) return;
                var t = _sim.Server.Matchmaking.Get(_ticketId, _account);
                if (t == null || t.status == TicketStatus.Cancelled || t.status == TicketStatus.Expired) { Done = true; return; }
                if (t.status != TicketStatus.Matched) return;
                if (t.result.VsBot) { Done = true; return; }
                _session = new DuelSession(_sim.Network.CreateClient(), _sim.Clock, t.result);
                _session.Packet += OnPacket;
                _session.Started += at => { _nextLand = at + 3000; _nextMerge = at + 5000; };
                _ = Join();
                return;
            }
            _session.Tick();
            if (_session.State == DuelLinkState.Closed) { Done = true; return; }
            if (_session.StartAtLocal < 0 || now < _session.StartAtLocal || _session.Verdict != null) return;
            float t0 = (now - _session.StartAtLocal) / 1000f;

            if (now >= _nextGhost)
            {
                _nextGhost = now + DuelPeer.GhostEveryMs;
                float a = t0 * 0.8f;
                _session.Send(DuelPacket.GhostOf(new V3((float)Math.Cos(a) * 2f, 30f - (t0 % 4f) * 7f, (float)Math.Sin(a) * 2f), a, MatchPhase.Fall));
            }
            if (now >= _nextLand && _landed < Math.Max(1, _session.Ticket.fallsPerPlayer))
            {
                _nextLand = now + (long)(LandEvery * 1000f * (0.8 + 0.4 * _rng.NextDouble()));
                _landed++;
                double ang = _rng.NextDouble() * Math.PI * 2;
                float rad = (float)(1.5 + _rng.NextDouble() * 3.0);
                // repère de l'hôte : l'invité arrive côté +z (repère local tourné de 180°)
                _session.Send(DuelPacket.Land(new NetLanding
                {
                    kind = NetLandingKind.Drop, owner = (Owner)(byte)DuelSeat.B, tier = Tiers.DropTier,
                    x = (float)Math.Cos(ang) * rad, y = 3f, z = (float)Math.Sin(ang) * rad + 2f,
                    vy = -6f, hitId = -1, candy = -1,
                }));
            }
            if (now >= _nextMerge)
            {
                _nextMerge = now + (long)(MergeEvery * 1000f);
                TryMerge();
            }
        }

        async Task Join()
        {
            try
            {
                await _session.Connect(CancellationToken.None);
                _session.Ready();
            }
            catch (Exception) { Done = true; }
        }

        void TryMerge()
        {
            for (int i = 0; i < _last.Count; i++)
            {
                var a = _last[i];
                if ((DuelSeat)(byte)a.owner != DuelSeat.B || (a.flags & (NetGomieFlags.Parasite | NetGomieFlags.Jelly)) != 0) continue;
                for (int j = i + 1; j < _last.Count; j++)
                {
                    var b = _last[j];
                    if ((DuelSeat)(byte)b.owner != DuelSeat.B || b.tier != a.tier || (b.flags & (NetGomieFlags.Parasite | NetGomieFlags.Jelly)) != 0) continue;
                    _session.Send(DuelPacket.MergeReq(a.id, b.id));
                    return;
                }
            }
        }

        void OnPacket(DuelPacket p)
        {
            switch (p.kind)
            {
                case PacketKind.Snapshot:
                    _last.Clear();
                    _last.AddRange(p.gomies);
                    break;
                case PacketKind.Event:
                    _seen.Add(p.ev);
                    break;
                case PacketKind.End:
                case PacketKind.Forfeit:
                {
                    var won = p.kind == PacketKind.Forfeit ? DuelSeat.B : p.seat;
                    var rep = new DuelReport
                    {
                        matchId = _session.Ticket.matchId, seat = DuelSeat.B, winner = won, reason = p.text ?? "",
                        scoreA = p.scoreA, scoreB = p.scoreB, eventCount = _seen.Count, eventsHash = _seen.Hash(),
                    };
                    _session.Send(DuelPacket.ReportOf(rep));
                    break;
                }
            }
        }
    }
}

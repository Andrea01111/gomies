using System.Collections.Generic;
using System.Threading;
using Gomies.Core;
using Gomies.Match;
using Gomies.Meta;
using Gomies.Online.Server;
using Gomies.Online.Simulation;
using NUnit.Framework;

namespace Gomies.Online.Tests
{
    /// <summary>Duel complet sans serveur ni Unity : deux clients, le relais et l'arbitre en mémoire, réseau à 40 ± 10 ms.</summary>
    public class DuelEndToEndTests
    {
        ManualClock _clock;
        GameServer _server;
        LoopbackNetwork _net;

        sealed class Player
        {
            public string account;
            public AccountClient auth;
            public DuelTicket ticket;
            public DuelSession session;
            public DuelPeer peer;
            public FakeArena arena;
            public FakeGame game;
            public LoopbackTransport transport;
            public readonly int[] score = new int[2];
            public bool IsHost => ticket.seat == DuelSeat.A;
        }

        Player _a, _b; // _a = hôte, _b = invité

        [SetUp]
        public void SetUp()
        {
            _clock = new ManualClock(1_765_000_000_000L);
            _server = new GameServer(new GameServerOptions { ReportWaitMs = 0, FriendlyCooldownMs = 0, FirstIsHost = (x, y) => true }, _clock);
            _net = new LoopbackNetwork(_clock) { Server = _server.Relay, LatencyMs = 40, JitterMs = 10 };
            var p1 = NewPlayer("phone-1");
            var p2 = NewPlayer("phone-2");
            var q1 = _server.Queue(p1.account, new DuelRequest());
            var q2 = _server.Queue(p2.account, new DuelRequest());
            _server.Tick();
            Assert.AreEqual(TicketStatus.Matched, q1.status);
            p1.ticket = q1.result; p2.ticket = q2.result;
            _a = p1.IsHost ? p1 : p2;
            _b = p1.IsHost ? p2 : p1;
            foreach (var p in new[] { _a, _b })
            {
                p.transport = _net.CreateClient();
                p.session = new DuelSession(p.transport, _clock, p.ticket);
                p.arena = new FakeArena();
                p.game = new FakeGame();
                p.peer = new DuelPeer(p.session, p.arena, p.game, _clock);
                var me = p;
                me.peer.MatchTime = () => me.session.StartAtLocal < 0 ? 0f : (_clock.NowMs - me.session.StartAtLocal) / 1000f;
                me.arena.Emit = (k, o, t, v) =>
                {
                    if (k == DuelEventKind.Score) me.score[(int)o] += v;
                    me.peer.OnLocalEvent(k, o, t, v, new V3(1, 0, 2));
                };
            }
        }

        Player NewPlayer(string device)
        {
            var auth = new AccountClient(new SimAuthApi(_server), new MemorySessionStore(), TestJson.Codec, _clock, device);
            var r = auth.EnsureSignedIn().Result;
            Assert.IsTrue(r.Ok, r.error);
            return new Player { account = r.session.accountId, auth = auth };
        }

        void Tick()
        {
            _net.Pump();
            _server.Tick();
            foreach (var p in new[] { _a, _b })
            {
                p.session.Tick();
                p.peer.Tick();
            }
        }

        void ConnectAndStart()
        {
            var ca = _a.session.Connect(CancellationToken.None);
            var cb = _b.session.Connect(CancellationToken.None);
            Pump.Until(ca, _clock, Tick);
            Pump.Until(cb, _clock, Tick);
            _a.session.Ready();
            _b.session.Ready();
            Pump.While(() => _a.session.StartAtLocal < 0 || _b.session.StartAtLocal < 0, _clock, Tick);
            Assert.AreEqual(_a.session.StartAtLocal, _b.session.StartAtLocal, 60, "GO commun (à la latence près)");
            Pump.While(() => _clock.NowMs < _a.session.StartAtLocal, _clock, Tick);
        }

        [Test]
        public void FullDuel_GuestGesturesReachHost_EventsReplayed_VerdictConfirmed_ProfilesUpdated()
        {
            Assert.IsTrue(_b.arena.Replica, "l'invité affiche une réplique");
            Assert.IsFalse(_a.arena.Replica);
            ConnectAndStart();
            Assert.AreEqual(DuelLinkState.Live, _a.session.State);

            for (int i = 0; i < 8; i++)
            {
                _a.arena.Land(Owner.You, 1, 1);
                if (i < 4) _b.arena.RaiseLocalLanding(new NetLanding { kind = NetLandingKind.Drop, owner = Owner.You, x = 2, y = 3, z = 1, hitId = -1, candy = -1 });
                _a.peer.OnLocalGhost(new V3(0, 30, 0), 0f, MatchPhase.Fall);
                _b.peer.OnLocalGhost(new V3(0, 28, 0), 1f, MatchPhase.Fall);
                Pump.Run(_clock, Tick, 2000);
            }
            _b.peer.OnLocalCast(2);
            Pump.Run(_clock, Tick, 500);

            // gestes de l'invité joués chez l'hôte, sur son camp Ai, repère tourné de 180°
            Assert.AreEqual(4, _a.arena.RemoteLandings.Count);
            Assert.AreEqual(Owner.Ai, _a.arena.RemoteLandings[0].owner);
            Assert.AreEqual(-2f, _a.arena.RemoteLandings[0].x);
            Assert.AreEqual(new List<int> { 2 }, _a.game.Casts);
            // l'invité voit l'arène de l'hôte et rejoue ses événements (camps inversés)
            Assert.Greater(_b.arena.Snapshots, 50);
            Assert.AreEqual(_a.arena.Gomies.Count, _b.arena.LastSnapshot.Count);
            Assert.AreEqual(_a.score[(int)Owner.You], _b.game.Score(Owner.Ai), "score de l'hôte = score adverse chez l'invité");
            Assert.AreEqual(_a.score[(int)Owner.Ai], _b.game.Score(Owner.You));
            Assert.Greater(_a.game.Ghosts, 0);
            Assert.Greater(_b.game.Ghosts, 0);
            Assert.Less(_a.session.Clock.SmoothedRtt, 200f);

            // l'hôte décide (temps écoulé), l'invité suit
            int sa = _a.score[(int)Owner.You], sb = _a.score[(int)Owner.Ai];
            Assert.Greater(sa, sb);
            _a.peer.OnLocalDecided(Owner.You, "SCORE", sa, sb);
            Pump.Run(_clock, Tick, 300);
            Assert.AreEqual(Owner.Ai, _b.game.Winner, "l'invité perd : l'hôte a gagné");

            var ra = _a.session.Report(_a.peer.BuildReport(new MatchResult { win = true, reason = "SCORE", scoreYou = sa, scoreAi = sb }), 5000, CancellationToken.None);
            var rb = _b.session.Report(_b.peer.BuildReport(new MatchResult { win = false, reason = "SCORE", scoreYou = sb, scoreAi = sa }), 5000, CancellationToken.None);
            var va = Pump.Until(ra, _clock, Tick);
            var vb = Pump.Until(rb, _clock, Tick);
            Assert.AreEqual(VerdictStatus.Confirmed, va.status, va.note);
            Assert.AreEqual(DuelSeat.A, va.winner);
            Assert.AreEqual(sa, va.scoreA);
            Assert.AreEqual(va.winner, vb.winner);
            Assert.IsTrue(string.IsNullOrEmpty(va.note), "aucun désaccord : " + va.note);

            // les deux profils passent par le serveur (OnlineProfileAdapter, comme MetaStore en jeu)
            var adA = Adapter(_a);
            var adB = Adapter(_b);
            // résultat appliqué par le serveur dès le verdict : le perdant ne peut pas l'esquiver en ne rapportant pas
            Assert.AreEqual(Catalog.TrophiesWin, adA.Load().Result.trophies);
            Assert.AreEqual(1, adB.Load().Result.stats.played);
            var claimA = new MatchResult { win = false, mode = "ranked", matchId = _a.ticket.matchId, online = true }; // mensonge : ignoré
            var resA = adA.Run(MetaActions.ReportMatch, new ActionArgs { result = claimA }).Result;
            var resB = adB.Run(MetaActions.ReportMatch, new ActionArgs { result = new MatchResult { win = true, mode = "ranked", matchId = _b.ticket.matchId, online = true } }).Result;
            Assert.IsTrue(resA.Ok, resA.error);
            Assert.AreEqual(Catalog.TrophiesWin, resA.rewards.trophies);
            Assert.AreEqual(Catalog.TrophiesWin, adA.Profile.trophies);
            Assert.IsTrue(resB.Ok, resB.error);
            Assert.IsFalse(resB.rewards.trophies > 0, "le perdant ne gagne pas de trophées");
            Assert.AreEqual(1, adB.Profile.stats.played);
        }

        OnlineProfileAdapter Adapter(Player p) =>
            new OnlineProfileAdapter(new SimProfileBackend(_server, p.auth, TestJson.Codec), p.auth, TestJson.Codec, new MemoryProfileStorage(), null, () => _clock.NowMs)
            { RetryDelay = _ => System.Threading.Tasks.Task.CompletedTask };

        [Test]
        public void GuestDrop_ReconnectsWithinGrace_ThenAbsenceBecomesForfeit()
        {
            ConnectAndStart();
            var states = new List<DuelLinkState>();
            _b.session.StateChanged += states.Add;
            _net.Drop(_b.transport);
            Pump.Run(_clock, Tick, 200);
            Assert.Contains(DuelLinkState.Reconnecting, states);
            Pump.While(() => _b.session.State != DuelLinkState.Live, _clock, Tick, 5000);
            Assert.IsNull(_a.game.Winner, "reconnecté à temps : la partie continue");
            _b.arena.RaiseLocalLanding(new NetLanding { kind = NetLandingKind.Drop, owner = Owner.You, hitId = -1 });
            Pump.Run(_clock, Tick, 300);
            Assert.AreEqual(1, _a.arena.RemoteLandings.Count, "les gestes repassent après la reconnexion");

            // cette fois l'invité disparaît pour de bon
            _b.session.Dispose();
            Pump.Run(_clock, Tick, (int)_server.Relay.GraceMs + 1500);
            Assert.AreEqual(Owner.You, _a.game.Winner, "victoire par abandon de l'absent");
            Assert.IsNotNull(_a.session.Verdict);
            Assert.AreEqual(VerdictStatus.Forfeit, _a.session.Verdict.status);
        }

        [Test]
        public void Forfeit_FromGuest_EndsMatchForHost()
        {
            ConnectAndStart();
            _b.peer.OnLocalDecided(Owner.Ai, MatchReasonsWire.Forfeit, 0, 0); // l'invité abandonne
            Pump.Run(_clock, Tick, 500);
            Assert.AreEqual(Owner.You, _a.game.Winner);
            var v = Pump.Until(_a.session.Report(_a.peer.BuildReport(new MatchResult { win = true, reason = "forfeit" }), 5000, CancellationToken.None), _clock, Tick);
            Assert.AreEqual(VerdictStatus.Forfeit, v.status);
            Assert.AreEqual(DuelSeat.A, v.winner);
        }

        [Test]
        public void CheatingHost_ForgedGomyssah_IsRejected_GuestWins()
        {
            ConnectAndStart();
            _a.peer.OnLocalEvent(DuelEventKind.Merged, Owner.You, Tiers.FinalTier, 0, new V3());
            _a.peer.OnLocalDecided(Owner.You, "GOMYSSAH", 22, 0);
            Pump.Run(_clock, Tick, 300);
            var va = Pump.Until(_a.session.Report(_a.peer.BuildReport(new MatchResult { win = true, reason = "GOMYSSAH", scoreYou = 22 }), 5000, CancellationToken.None), _clock, Tick);
            Assert.AreEqual(VerdictStatus.Rejected, va.status);
            Assert.AreEqual(DuelSeat.B, va.winner);
            Assert.AreEqual(1, _server.Accounts.Repository.Get(_a.account).flags, "tricheur signalé");
        }

        [Test]
        public void ForeignToken_IsRefused_ByRelay()
        {
            var t = _b.ticket;
            var forged = new DuelTicket { matchId = t.matchId, seat = DuelSeat.A, roomToken = "0.faux", relayUrl = "" };
            var intruder = new DuelSession(_net.CreateClient(), _clock, forged);
            var c = intruder.Connect(CancellationToken.None);
            Pump.While(() => !c.IsCompleted, _clock, () => { Tick(); intruder.Tick(); }, 2000);
            Assert.IsTrue(c.IsFaulted);
            Assert.AreEqual(DuelLinkState.Closed, intruder.State);
        }
    }

    /// <summary>Mode simulé du jeu : le joueur réel (hôte) contre le rival sans tête.</summary>
    public class SimulatedModeTests
    {
        [Test]
        public void PlayerFindsSimulatedRival_PlaysAndGetsVerdict()
        {
            var clock = new ManualClock(1_765_000_000_000L);
            SimulatedOnline sim = null;
            sim = new SimulatedOnline(TestJson.Codec, clock, new MemorySessionStore(), "me", 30, 5,
                (s, ct) => { clock.Advance((long)(s * 1000)); sim.Tick(); return System.Threading.Tasks.Task.CompletedTask; });
            Assert.IsTrue(sim.Accounts.EnsureSignedIn().Result.Ok);
            var ticket = sim.Duels.FindDuel(new DuelRequest(), CancellationToken.None).Result;
            Assert.IsFalse(ticket.VsBot);
            Assert.AreEqual(DuelSeat.A, ticket.seat, "en simulé, le joueur est l'hôte");
            Assert.AreEqual("Rival simulé", ticket.opponent.name);

            var session = sim.Duels.Open(ticket);
            var arena = new FakeArena();
            var game = new FakeGame();
            var peer = new DuelPeer(session, arena, game, clock);
            peer.MatchTime = () => session.StartAtLocal < 0 ? 0f : (clock.NowMs - session.StartAtLocal) / 1000f;
            int you = 0, rival = 0;
            arena.Emit = (k, o, t, v) => { if (k == DuelEventKind.Score) { if (o == Owner.You) you += v; else rival += v; } peer.OnLocalEvent(k, o, t, v, new V3()); };
            void Tick() { sim.Tick(); session.Tick(); peer.Tick(); }
            Pump.Until(session.Connect(CancellationToken.None), clock, Tick);
            session.Ready();
            Pump.While(() => session.StartAtLocal < 0 || clock.NowMs < session.StartAtLocal, clock, Tick);
            for (int i = 0; i < 8; i++) { arena.Land(Owner.You, 0, 0); Pump.Run(clock, Tick, 5000); }
            Assert.Greater(arena.RemoteLandings.Count, 4, "le rival lâche ses Gomies");
            Assert.IsTrue(arena.Gomies.Exists(g => g.owner == Owner.Ai), "ses Gomies sont dans l'arène de l'hôte");
            peer.OnLocalDecided(you >= rival ? Owner.You : Owner.Ai, "SCORE", you, rival);
            var v = Pump.Until(session.Report(peer.BuildReport(new MatchResult { win = you >= rival, reason = "SCORE", scoreYou = you, scoreAi = rival }), 5000, CancellationToken.None), clock, Tick);
            Assert.AreEqual(VerdictStatus.Confirmed, v.status, v.note);
            Assert.IsTrue(sim.Rival.Session.Verdict != null, "le rival a aussi son verdict");
        }

        [Test]
        public void OnlineProfile_ImportsGuestOnce_CachesForOffline()
        {
            var clock = new ManualClock(1_765_000_000_000L);
            var sim = new SimulatedOnline(TestJson.Codec, clock, new MemorySessionStore(), "me");
            var guestStore = new MemoryProfileStorage();
            var guest = Rules.NewProfile(clock.NowMs, new System.Random(3).NextDouble);
            guest.trophies = 240; guest.stats.played = 9; guest.name = "Invité";
            guestStore.Data = TestJson.Codec.ToJson(guest);
            var cache = new MemoryProfileStorage();
            var ad = new OnlineProfileAdapter(sim.Profiles, sim.Accounts, TestJson.Codec, cache, guestStore, () => clock.NowMs);
            var p = ad.Load().Result;
            Assert.IsTrue(ad.ImportedGuest);
            Assert.AreEqual(240, p.trophies);
            Assert.AreEqual("Invité", p.name);
            Assert.IsNull(guestStore.Data, "partie invitée reprise, plus proposée");
            Assert.IsNotNull(cache.Data);

            // coupure réseau : le profil reste affiché depuis le cache, les actions sont refusées
            sim.Profiles.Offline = true;
            var off = new OnlineProfileAdapter(sim.Profiles, sim.Accounts, TestJson.Codec, cache, null, () => clock.NowMs);
            Assert.AreEqual(240, off.Load().Result.trophies);
            Assert.IsTrue(off.Offline);
            Assert.IsFalse(off.Run(MetaActions.Rename, new ActionArgs { name = "x" }).Result.Ok);
            sim.Profiles.Offline = false;
            var back = off.Run(MetaActions.Rename, new ActionArgs { name = "Revenu" }).Result;
            Assert.IsTrue(back.Ok, back.error);
            Assert.IsFalse(off.Offline);
            Assert.AreEqual("Revenu", off.Profile.name);
        }
    }

    public class OnlineFlowTests
    {
        static MatchFlow Started(bool online, DuelSeat seat)
        {
            var f = new MatchFlow();
            f.Start(new MatchSetup { duration = 10f, online = online, seat = seat, matchId = "m" });
            return f;
        }

        [Test]
        public void OnlineCountdown_WaitsForCommonGo()
        {
            var f = Started(true, DuelSeat.A);
            var ticks = new List<int>();
            f.CountdownTick += ticks.Add;
            for (int i = 0; i < 100; i++) f.Tick(0.1f);
            Assert.AreEqual(FlowState.Countdown, f.State, "pas de GO sans l'heure du serveur");
            f.SyncStart(4.2f);
            for (int i = 0; i < 43; i++) f.Tick(0.1f);
            Assert.AreEqual(FlowState.Playing, f.State);
            Assert.AreEqual(new List<int> { 3, 2, 1 }, ticks, "on n'annonce pas « 5 »");
        }

        [Test]
        public void Guest_DoesNotDecideAlone_HostVerdictEndsIt()
        {
            var f = Started(true, DuelSeat.B);
            f.SyncStart(0f);
            f.Tick(0.01f);
            f.OnScore(Owner.You, 5);
            f.OnMerged(Owner.You, Tiers.FinalTier);
            for (int i = 0; i < 200; i++) f.Tick(0.1f);
            Assert.AreEqual(FlowState.Playing, f.State, "ni GOMYSSAH ni chrono ne terminent la partie chez l'invité");
            f.Conclude(Owner.Ai, "SCORE");
            Assert.AreEqual(FlowState.Ending, f.State);
            for (int i = 0; i < 100; i++) f.Tick(0.1f);
            Assert.IsFalse(f.Result.win);
            Assert.AreEqual("m", f.Result.matchId);
            Assert.IsTrue(f.Result.online);
        }

        [Test]
        public void Host_DecidesNormally()
        {
            var f = Started(true, DuelSeat.A);
            f.SyncStart(0f);
            f.Tick(0.01f);
            f.OnMerged(Owner.You, Tiers.FinalTier);
            Assert.AreEqual(FlowState.Ending, f.State);
            Assert.AreEqual(Owner.You, f.Winner);
        }
    }
}

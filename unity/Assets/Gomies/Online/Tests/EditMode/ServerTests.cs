using System.Threading;
using System.Threading.Tasks;
using Gomies.Core;
using Gomies.Match;
using Gomies.Meta;
using Gomies.Online.Server;
using Gomies.Online.Simulation;
using NUnit.Framework;

namespace Gomies.Online.Tests
{
    public class AccountTests
    {
        ManualClock _clock;
        GameServer _server;

        [SetUp]
        public void SetUp()
        {
            _clock = new ManualClock();
            _server = new GameServer(new GameServerOptions { ReportWaitMs = 0, FriendlyCooldownMs = 0 }, _clock);
        }

        [Test]
        public void Guest_SameDevice_SameAccount_TokensWork()
        {
            var a = _server.Accounts.Guest("device-1");
            var b = _server.Accounts.Guest("device-1");
            var c = _server.Accounts.Guest("device-2");
            Assert.IsTrue(a.Ok && b.Ok && c.Ok);
            Assert.AreEqual(a.session.accountId, b.session.accountId);
            Assert.AreNotEqual(a.session.accountId, c.session.accountId);
            Assert.IsTrue(a.session.IsGuest);
            Assert.AreEqual(a.session.accountId, _server.Accounts.Authenticate(a.session.token));
            Assert.IsNull(_server.Accounts.Authenticate("faux"));
            Assert.IsFalse(_server.Accounts.Guest("").Ok);
        }

        [Test]
        public void LinkProvider_RecoversProgressOnAnotherDevice()
        {
            var guest = _server.Accounts.Guest("old-phone").session;
            var linked = _server.Accounts.Link(guest.token, AuthProviders.Google, "sim:alice");
            Assert.IsTrue(linked.Ok, linked.error);
            Assert.IsFalse(linked.session.IsGuest);
            var other = _server.Accounts.SignIn(AuthProviders.Google, "sim:alice");
            Assert.AreEqual(guest.accountId, other.session.accountId, "nouveau téléphone, même compte");
            // déjà lié ailleurs : refusé
            var bob = _server.Accounts.Guest("bob-phone").session;
            Assert.IsFalse(_server.Accounts.Link(bob.token, AuthProviders.Google, "sim:alice").Ok);
            Assert.IsFalse(_server.Accounts.SignIn(AuthProviders.Google, "pas-un-jeton").Ok);
            Assert.IsFalse(_server.Accounts.SignIn("myspace", "sim:x").Ok);
        }

        [Test]
        public void AccessToken_Expires_RefreshRotates()
        {
            var s = _server.Accounts.Guest("d").session;
            _clock.Advance(_server.Accounts.AccessTtlMs + 1);
            Assert.IsNull(_server.Accounts.Authenticate(s.token), "jeton expiré");
            var r = _server.Accounts.Refresh(s.refreshToken);
            Assert.IsTrue(r.Ok);
            Assert.AreEqual(s.accountId, _server.Accounts.Authenticate(r.session.token));
            Assert.IsFalse(_server.Accounts.Refresh(s.refreshToken).Ok, "jeton de renouvellement à usage unique");
        }

        [Test]
        public void AccountClient_GuestOnFirstLaunch_RestoresSessionAfterwards()
        {
            var store = new MemorySessionStore();
            var sim = new SimulatedOnline(TestJson.Codec, _clock, store, "phone");
            var first = sim.Accounts.EnsureSignedIn().Result;
            Assert.IsTrue(first.Ok, first.error);
            Assert.IsNotNull(store.Data, "session enregistrée sur l'appareil");

            // relance du jeu : même stockage, nouvelle instance, pas de nouvelle connexion invité
            var again = new AccountClient(new CountingAuth(sim.Server), store, TestJson.Codec, _clock, "phone");
            var restored = again.EnsureSignedIn().Result;
            Assert.AreEqual(first.session.accountId, restored.session.accountId);
            _clock.Advance(2 * 3600 * 1000L);
            var token = again.Token().Result;
            Assert.IsNotNull(token);
            Assert.AreEqual(first.session.accountId, sim.Server.Accounts.Authenticate(token), "jeton renouvelé tout seul");
        }

        sealed class CountingAuth : IAuthApi
        {
            readonly GameServer _s;
            public CountingAuth(GameServer s) { _s = s; }
            public Task<AuthReply> Guest(string d, CancellationToken ct) { Assert.Fail("pas de nouvelle connexion invité attendue"); return null; }
            public Task<AuthReply> SignIn(string p, string c, CancellationToken ct) => Task.FromResult(_s.Accounts.SignIn(p, c));
            public Task<AuthReply> Link(string t, string p, string c, CancellationToken ct) => Task.FromResult(_s.Accounts.Link(t, p, c));
            public Task<AuthReply> Refresh(string r, CancellationToken ct) => Task.FromResult(_s.Accounts.Refresh(r));
        }
    }

    public class ServerProfileTests
    {
        ManualClock _clock;
        GameServer _server;
        string _acc;

        [SetUp]
        public void SetUp()
        {
            _clock = new ManualClock(1_765_000_000_000L);
            _server = new GameServer(new GameServerOptions { ReportWaitMs = 0, FriendlyCooldownMs = 20_000 }, _clock);
            _acc = _server.Accounts.Guest("d").session.accountId;
        }

        [Test]
        public void Actions_RunOnServer_ProfileIsServerTruth()
        {
            var p0 = _server.GetProfile(_acc);
            Assert.IsTrue(p0.fresh);
            Assert.AreEqual(_acc, p0.profile.id);
            var r = _server.Run(_acc, MetaActions.Rename, new ActionArgs { name = "Andréa" }).Result;
            Assert.IsTrue(r.Ok, r.error);
            Assert.AreEqual("Andréa", _server.GetProfile(_acc).profile.name);
            Assert.Greater(r.revision, p0.revision);
            var bad = _server.Run(_acc, "giveMeGems", new ActionArgs()).Result;
            Assert.IsFalse(bad.Ok);
        }

        [Test]
        public void RankedResult_WithoutServerTicket_IsRefused()
        {
            var fake = new MatchResult { win = true, mode = "ranked", matchId = "local-1234", scoreYou = 99 };
            var r = _server.Run(_acc, MetaActions.ReportMatch, new ActionArgs { result = fake }).Result;
            Assert.IsFalse(r.Ok);
            Assert.AreEqual(0, _server.GetProfile(_acc).profile.trophies);
        }

        [Test]
        public void BotMatch_TicketThenReplayedLog_GivesTrophiesOnce()
        {
            var q = _server.Queue(_acc, new DuelRequest { botAfter = 5f, trophies = 5000 });
            Assert.AreEqual(0, q.request.trophies, "les trophées viennent du profil serveur");
            _clock.Advance(6000);
            _server.Tick();
            var t = _server.Matchmaking.Get(q.id, _acc);
            Assert.AreEqual(TicketStatus.Matched, t.status);
            Assert.IsTrue(t.result.VsBot);

            // la partie se joue en local contre le bot ; le client envoie son journal
            var rep = new DuelReport { matchId = t.result.matchId, winner = DuelSeat.A, reason = "SCORE", duration = 180f };
            var arena = new FakeArena();
            arena.Emit = (k, o, tier, v) => rep.events.Add(new DuelEvent { t = 10f, kind = k, seat = (DuelSeat)(int)o, tier = (byte)tier, value = v });
            for (int i = 0; i < 4; i++) arena.Land(Owner.You, 0, 0);
            arena.Land(Owner.Ai, 0, 0);
            var st = new DuelStats(); DuelReferee.Replay(rep.events, RefereeLimits.For(new MatchSetup()), st);
            rep.scoreA = st.score[0]; rep.scoreB = st.score[1];
            // un journal de 180 s ne peut pas arriver avant 180 s de jeu
            _clock.Advance(181_000);
            var verdict = _server.SubmitSolo(_acc, rep);
            Assert.AreEqual(VerdictStatus.Confirmed, verdict.status, verdict.note);

            // le client annonce n'importe quoi : le serveur applique le verdict
            var claim = new MatchResult { win = false, mode = "ranked", matchId = t.result.matchId, scoreYou = 0, scoreAi = 999 };
            var r = _server.Run(_acc, MetaActions.ReportMatch, new ActionArgs { result = claim }).Result;
            Assert.IsTrue(r.Ok, r.error);
            Assert.IsTrue(r.hasRewards);
            Assert.AreEqual(Catalog.TrophiesWin, r.rewards.trophies);
            Assert.AreEqual(Catalog.TrophiesWin, _server.GetProfile(_acc).profile.trophies);
            var twice = _server.Run(_acc, MetaActions.ReportMatch, new ActionArgs { result = claim }).Result;
            Assert.AreEqual(Catalog.TrophiesWin, _server.GetProfile(_acc).profile.trophies, "une partie ne compte qu'une fois");
            Assert.AreEqual(r.revision, twice.revision);
        }

        [Test]
        public void BotMatch_ReportedBeforeVerdict_IsPending()
        {
            var q = _server.Queue(_acc, new DuelRequest { botAfter = 5f });
            _clock.Advance(6000); _server.Tick();
            var id = _server.Matchmaking.Get(q.id, _acc).result.matchId;
            var r = _server.Run(_acc, MetaActions.ReportMatch, new ActionArgs { result = new MatchResult { mode = "ranked", matchId = id, win = true } }).Result;
            Assert.IsTrue(r.pending);
            Assert.AreEqual(0, _server.GetProfile(_acc).profile.trophies);
        }

        [Test]
        public void FriendlyDuel_StatsClamped_AndRateLimited()
        {
            var r = _server.Run(_acc, MetaActions.ReportMatch, new ActionArgs
            {
                result = new MatchResult { win = true, mode = "duel", stats = new MatchStats { fusions = 5000, perfects = 900, drops = 900, best = 6 } },
            }).Result;
            Assert.IsTrue(r.Ok, r.error);
            Assert.AreEqual(0, r.rewards.trophies, "amical : pas de trophées");
            Assert.LessOrEqual(r.rewards.gold, 60, "or plafonné (stats bornées, demi-récompense)");
            var spam = _server.Run(_acc, MetaActions.ReportMatch, new ActionArgs { result = new MatchResult { win = true, mode = "duel" } }).Result;
            Assert.IsFalse(spam.Ok, "cadence limitée");
            _clock.Advance(21_000);
            Assert.IsTrue(_server.Run(_acc, MetaActions.ReportMatch, new ActionArgs { result = new MatchResult { win = true, mode = "duel" } }).Result.Ok);
        }

        [Test]
        public void Import_OnlyOnce_AndSanitized()
        {
            var local = Rules.NewProfile(_clock.NowMs, new System.Random(1).NextDouble);
            local.trophies = 99999; local.gold = 1_000_000; local.gems = 50_000; local.stats.played = 12;
            local.cards[0].level = 99;
            var r = _server.Import(_acc, local);
            Assert.IsTrue(r.Ok, r.error);
            Assert.AreEqual(ImportPolicy.MaxTrophies, r.profile.trophies);
            Assert.AreEqual(ImportPolicy.MaxGold, r.profile.gold);
            Assert.AreEqual(ImportPolicy.MaxGems, r.profile.gems);
            Assert.LessOrEqual(r.profile.cards[0].level, 10);
            Assert.AreEqual(_acc, r.profile.id);
            Assert.IsFalse(_server.GetProfile(_acc).fresh);
            Assert.IsFalse(_server.Import(_acc, local).Ok, "une seule reprise");
        }

        [Test]
        public void Matchmaking_PairsCloseTrophies_WidensWithTime()
        {
            var a = _server.Accounts.Guest("a").session.accountId;
            var b = _server.Accounts.Guest("b").session.accountId;
            _server.Import(a, WithTrophies(100));
            _server.Import(b, WithTrophies(400));
            var qa = _server.Queue(a, new DuelRequest { botAfter = 60f });
            var qb = _server.Queue(b, new DuelRequest { botAfter = 60f });
            _server.Tick();
            Assert.AreEqual(TicketStatus.Searching, qa.status, "300 trophées d'écart : trop loin au début");
            _clock.Advance(9000); // fenêtre 60 + 30/s × 9 = 330
            _server.Tick();
            Assert.AreEqual(TicketStatus.Matched, qa.status);
            Assert.AreEqual(TicketStatus.Matched, qb.status);
            Assert.AreEqual(qa.result.matchId, qb.result.matchId);
            Assert.AreEqual(qa.result.seed, qb.result.seed, "même graine = même tube");
            Assert.AreNotEqual(qa.result.seat, qb.result.seat);
            Assert.IsFalse(qa.result.VsBot);
            Assert.AreNotEqual(qa.result.roomToken, qb.result.roomToken);
            Assert.AreEqual(400, qa.result.opponent.trophies);
        }

        PlayerProfile WithTrophies(int t)
        {
            var p = Rules.NewProfile(_clock.NowMs, new System.Random(2).NextDouble);
            p.trophies = t; p.stats.played = 1;
            return p;
        }

        [Test]
        public void OnlineTicket_BecomesOnlineSetup_WithAiOff()
        {
            var t = new DuelTicket { matchId = "m_x", seed = 77, seat = DuelSeat.B, opponent = new OpponentInfo { name = "Bob", isBot = false }, duration = 120f, fallsPerPlayer = 6 };
            var setup = MatchSetups.Ranked(OnlineMatchmaker.ToMatchTicket(t), new MatchConfig());
            Assert.IsTrue(setup.online);
            Assert.AreEqual(DuelSeat.B, setup.seat);
            Assert.IsFalse(setup.ai.active, "l'IA ne joue pas le camp d'un humain");
            Assert.AreEqual(120f, setup.duration);
            Assert.AreEqual(6, setup.fallsPerPlayer);
            Assert.AreEqual("m_x", setup.matchId);

            var bot = MatchSetups.Ranked(OnlineMatchmaker.ToMatchTicket(new DuelTicket { matchId = "m_b", opponent = new OpponentInfo { isBot = true }, botRating = 0.9f }), new MatchConfig());
            Assert.IsFalse(bot.online);
            Assert.IsTrue(bot.ai.active);
        }
    }
}

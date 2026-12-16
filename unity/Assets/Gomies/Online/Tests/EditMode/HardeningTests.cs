// Durcissement du serveur : jetons, sessions, bannissement, parrainage,
// défaites qu'on ne peut plus esquiver, relais (présentation, inondation,
// reconnexion avec rattrapage, verdict après coup).
using System.Collections.Generic;
using Gomies.Core;
using Gomies.Meta;
using Gomies.Online.Server;
using NUnit.Framework;

namespace Gomies.Online.Tests
{
    public class SessionSecurityTests
    {
        ManualClock _clock;
        GameServer _server;
        ServerAccounts Acc => _server.Accounts;

        [SetUp]
        public void SetUp()
        {
            _clock = new ManualClock(1_765_000_000_000L);
            _server = new GameServer(new GameServerOptions { ReportWaitMs = 0, FriendlyCooldownMs = 0 }, _clock);
        }

        [Test]
        public void AccessToken_IsSigned_TamperingOrOtherServerFails()
        {
            var a = Acc.Guest("device-a").session;
            var b = Acc.Guest("device-b").session;
            Assert.AreEqual(a.accountId, Acc.Authenticate(a.token));
            // se faire passer pour b en changeant le compte dans le jeton
            Assert.IsNull(Acc.Authenticate(a.token.Replace(a.accountId, b.accountId)));
            // repousser l'expiration
            var parts = a.token.Split('.');
            parts[2] = (long.Parse(parts[2]) + 1_000_000).ToString();
            Assert.IsNull(Acc.Authenticate(string.Join(".", parts)));
            // jeton signé par un autre serveur (autre clé)
            var other = new GameServer(new GameServerOptions(), _clock);
            var foreign = other.Accounts.Guest("device-a").session;
            Assert.IsNull(Acc.Authenticate(foreign.token));
            Assert.IsNull(Acc.Authenticate(null));
            Assert.IsNull(Acc.Authenticate(new string('x', 5000)));
        }

        [Test]
        public void GuestDeviceId_IsNeverStoredInClear()
        {
            var s = Acc.Guest("my-secret-device-id").session;
            var rec = Acc.Repository.Get(s.accountId);
            Assert.IsFalse(rec.identities.Exists(i => i.Contains("my-secret-device-id")));
            Assert.AreEqual(s.accountId, Acc.Guest("my-secret-device-id").session.accountId, "toujours retrouvé par appareil");
            Assert.IsFalse(Acc.Guest("bad\u0000id").Ok, "caractères de contrôle refusés");
        }

        [Test]
        public void RefreshReuse_RevokesEverySession()
        {
            var s1 = Acc.Guest("phone").session;
            var s2 = Acc.Refresh(s1.refreshToken).session;
            Assert.IsNotNull(s2);
            Assert.AreEqual(s1.accountId, Acc.Authenticate(s2.token));
            // l'ancien jeton revient (volé) : refusé, et la session légitime saute aussi
            var stolen = Acc.Refresh(s1.refreshToken);
            Assert.IsFalse(stolen.Ok);
            Assert.IsNull(Acc.Authenticate(s2.token), "jetons d'accès révoqués");
            Assert.IsFalse(Acc.Refresh(s2.refreshToken).Ok, "jetons de renouvellement révoqués");
            Assert.IsTrue(Acc.Guest("phone").Ok, "le vrai joueur se reconnecte");
        }

        [Test]
        public void Logout_OneDevice_OrEverywhere()
        {
            var phone = Acc.SignIn(AuthProviders.Google, "sim:alice").session;
            var tablet = Acc.SignIn(AuthProviders.Google, "sim:alice").session;
            Assert.IsTrue(Acc.Logout(phone.refreshToken, false));
            Assert.IsFalse(Acc.Refresh(phone.refreshToken).Ok);
            Assert.IsTrue(Acc.Refresh(tablet.refreshToken).Ok, "l'autre appareil reste connecté");
            var again = Acc.SignIn(AuthProviders.Google, "sim:alice").session;
            Assert.IsTrue(Acc.Logout(again.refreshToken, true));
            Assert.IsNull(Acc.Authenticate(again.token));
            Assert.IsFalse(Acc.Logout("inconnu", false));
        }

        [Test]
        public void Ban_CutsSessionsAtOnce_AutoBanAfterFlags()
        {
            var s = Acc.Guest("cheater").session;
            Acc.Ban(s.accountId, true, "test");
            Assert.IsNull(Acc.Authenticate(s.token));
            Assert.IsFalse(Acc.Guest("cheater").Ok);
            Assert.IsFalse(Acc.Refresh(s.refreshToken).Ok);
            Acc.Ban(s.accountId, false);
            Assert.IsTrue(Acc.Guest("cheater").Ok);

            Acc.AutoBanFlags = 3;
            var t = Acc.Guest("flagged").session;
            Acc.Flag(t.accountId); Acc.Flag(t.accountId);
            Assert.IsNotNull(Acc.Authenticate(t.token));
            Acc.Flag(t.accountId);
            Assert.IsNull(Acc.Authenticate(t.token), "banni au 3e signalement");
        }

        [Test]
        public void Sessions_CappedPerAccount_AndExpiredOnesPurged()
        {
            var sessions = (MemorySessionRepository)Acc.Sessions;
            var first = Acc.Guest("loop").session;
            for (int i = 0; i < 30; i++) Acc.Guest("loop");
            Assert.LessOrEqual(Acc.Sessions.ForAccount(first.accountId).Count, Acc.MaxSessionsPerAccount);
            Assert.IsFalse(Acc.Refresh(first.refreshToken).Ok, "la plus ancienne est tombée");
            _clock.Advance(Acc.RefreshTtlMs + 1);
            Assert.Greater(Acc.Purge(), 0);
            Assert.AreEqual(0, sessions.Count);
        }
    }

    public class AntiCheatTests
    {
        ManualClock _clock;
        GameServer _server;
        string _acc;

        [SetUp]
        public void SetUp()
        {
            _clock = new ManualClock(1_765_000_000_000L);
            _server = new GameServer(new GameServerOptions { ReportWaitMs = 0, FriendlyCooldownMs = 0 }, _clock);
            _acc = _server.Accounts.Guest("player").session.accountId;
        }

        DuelTicket BotMatch()
        {
            var q = _server.Queue(_acc, new DuelRequest { botAfter = 5f });
            _clock.Advance(6000);
            _server.Tick();
            return _server.Matchmaking.Get(q.id, _acc).result;
        }

        [Test]
        public void BotMatch_NeverReported_CountsAsLoss()
        {
            var t = BotMatch();
            Assert.IsTrue(t.VsBot);
            _clock.Advance((long)(t.duration * 1000) + _server.Options.SoloReportGraceMs - 1000);
            _server.Tick();
            Assert.AreEqual(0, _server.GetProfile(_acc).profile.stats.played, "encore dans les temps");
            _clock.Advance(2000);
            _server.Tick();
            var p = _server.GetProfile(_acc).profile;
            Assert.AreEqual(1, p.stats.played, "défaite enregistrée sans rapport");
            Assert.AreEqual(0, p.stats.wins);
            // le rapport tardif relit le même résultat, sans rien recompter
            var late = _server.Run(_acc, MetaActions.ReportMatch, new ActionArgs { result = new MatchResult { mode = "ranked", matchId = t.matchId, win = true } }).Result;
            Assert.IsTrue(late.Ok, late.error);
            Assert.AreEqual(1, _server.GetProfile(_acc).profile.stats.played);
            Assert.IsNull(_server.SubmitSolo(_acc, new DuelReport { matchId = "autre" }));
        }

        [Test]
        public void BotMatch_ForfeitClaimingBotLeft_IsStillALoss()
        {
            var t = BotMatch();
            _clock.Advance(20_000);
            var v = _server.SubmitSolo(_acc, new DuelReport { matchId = t.matchId, winner = DuelSeat.A, reason = MatchReasonsWire.Forfeit, duration = 15f });
            Assert.AreEqual(VerdictStatus.Forfeit, v.status);
            Assert.AreEqual(DuelSeat.B, v.winner);
            Assert.AreEqual(0, _server.GetProfile(_acc).profile.stats.wins);
        }

        [Test]
        public void BotMatch_LogLongerThanRealTime_IsRejectedAndFlagged()
        {
            var t = BotMatch();
            var rep = new DuelReport { matchId = t.matchId, winner = DuelSeat.A, reason = "SCORE", duration = 170f };
            var arena = new FakeArena();
            arena.Emit = (k, o, tier, v) => rep.events.Add(new DuelEvent { t = 150f, kind = k, seat = (DuelSeat)(int)o, tier = (byte)tier, value = v });
            for (int i = 0; i < 4; i++) arena.Land(Owner.You, 0, 0);
            var st = new DuelStats(); DuelReferee.Replay(rep.events, RefereeLimits.For(new MatchSetup()), st);
            rep.scoreA = st.score[0]; rep.scoreB = st.score[1];
            _clock.Advance(20_000); // 20 s réelles pour 170 s de partie : accéléré
            var v = _server.SubmitSolo(_acc, rep);
            Assert.AreEqual(VerdictStatus.Rejected, v.status);
            Assert.AreEqual(1, _server.Accounts.Repository.Get(_acc).flags);
            Assert.AreEqual(0, _server.GetProfile(_acc).profile.stats.wins);
        }

        [Test]
        public void JudgedMatches_AreForgotten_ButStayIdempotent()
        {
            var t = BotMatch();
            _clock.Advance(20_000);
            _server.SubmitSolo(_acc, new DuelReport { matchId = t.matchId, reason = MatchReasonsWire.Forfeit, duration = 15f });
            Assert.AreEqual(1, _server.IssuedCount);
            _clock.Advance(_server.Options.MatchRetentionMs + 1);
            _server.Tick();
            Assert.AreEqual(0, _server.IssuedCount, "mémoire libérée");
            var again = _server.Run(_acc, MetaActions.ReportMatch, new ActionArgs { result = new MatchResult { mode = "ranked", matchId = t.matchId } }).Result;
            Assert.IsTrue(again.Ok, again.error);
            Assert.AreEqual(1, _server.GetProfile(_acc).profile.stats.played);
        }

        [Test]
        public void Referral_CodeMustExist_FriendsCountedByServer()
        {
            string parrain = _acc;
            _server.GetProfile(parrain);
            string code = Referrals.CodeFor(parrain);

            var fake = _server.Run(parrain, MetaActions.RedeemReferral, new ActionArgs { referralCode = code }).Result;
            Assert.IsFalse(fake.Ok, "son propre code");

            string filleul = _server.Accounts.Guest("friend").session.accountId;
            var bogus = _server.Run(filleul, MetaActions.RedeemReferral, new ActionArgs { referralCode = Referrals.CodeFor("acc_inexistant") }).Result;
            Assert.IsFalse(bogus.Ok, "code bien formé mais d'aucun compte");
            var ok = _server.Run(filleul, MetaActions.RedeemReferral, new ActionArgs { referralCode = Referrals.Display(code) }).Result;
            Assert.IsTrue(ok.Ok, ok.error);

            // le parrain prétend avoir 20 amis confirmés : le serveur en compte 0
            int gold = _server.GetProfile(parrain).profile.gold;
            var claim = _server.Run(parrain, MetaActions.ClaimReferral, new ActionArgs { referralConfirmed = 20 }).Result;
            Assert.IsFalse(claim.Ok);
            Assert.AreEqual(gold, _server.GetProfile(parrain).profile.gold);

            // le filleul ne peut pas se déclarer qualifié avant d'avoir le niveau sur le serveur
            Assert.IsFalse(_server.Run(filleul, MetaActions.ReferralQualified, new ActionArgs()).Result.Ok);
            var rec = _server.Options.Profiles.Get(filleul);
            rec.profile.level = Referrals.QualifyLevel;
            _server.Options.Profiles.Save(filleul, rec);
            Assert.IsTrue(_server.Run(filleul, MetaActions.ReferralQualified, new ActionArgs()).Result.Ok);

            var paid = _server.Run(parrain, MetaActions.ClaimReferral, new ActionArgs { referralConfirmed = 20 }).Result;
            Assert.IsTrue(paid.Ok, paid.error);
            Assert.AreEqual(1, _server.GetProfile(parrain).profile.referral.rewardedInvites, "un seul ami réel");
        }

        [Test]
        public void Actions_RejectAbsurdNames()
        {
            Assert.IsFalse(_server.Run(_acc, new string('x', 500), new ActionArgs()).Result.Ok);
            Assert.IsFalse(_server.Run(_acc, MetaActions.OpenChest, new ActionArgs { slot = 99999 }).Result.Ok);
            Assert.IsFalse(_server.Run(_acc, MetaActions.UpgradeCard, new ActionArgs { cardId = null }).Result.Ok);
        }
    }

    public class RelayHardeningTests
    {
        sealed class FakePeer : IPeerLink
        {
            public string Id { get; } = "p" + (++_n);
            static int _n;
            public readonly List<DuelPacket> Got = new List<DuelPacket>();
            public string Closed;
            public void Send(byte[] data) => Got.Add(PacketCodec.Decode(data));
            public void Close(string reason) { Closed ??= reason; }
            public bool Has(PacketKind k) => Got.Exists(p => p.kind == k);
        }

        ManualClock _clock;
        DuelRelay _relay;
        const string Match = "m_test";

        [SetUp]
        public void SetUp()
        {
            _clock = new ManualClock(1_000_000);
            _relay = new DuelRelay(_clock, new byte[32]);
            _relay.Open(Match, new MatchSetup { matchId = Match, duration = 180f, fallsPerPlayer = 8, online = true },
                "accA", "accB", new OpponentInfo(), new OpponentInfo());
        }

        FakePeer Join(DuelSeat seat)
        {
            var p = new FakePeer();
            _relay.OnConnected(p);
            Send(p, DuelPacket.Hello(Match, _relay.SeatToken(Match, seat, seat == DuelSeat.A ? "accA" : "accB")));
            return p;
        }

        void Send(FakePeer p, DuelPacket packet) => _relay.OnReceived(p, PacketCodec.Encode(packet));

        [Test]
        public void SilentConnection_IsClosedAfterHelloTimeout()
        {
            var mute = new FakePeer();
            _relay.OnConnected(mute);
            var host = Join(DuelSeat.A);
            _clock.Advance(_relay.HelloTimeoutMs + 1);
            _relay.Tick();
            Assert.IsNotNull(mute.Closed);
            Assert.IsNull(host.Closed, "un joueur présenté reste");
        }

        [Test]
        public void Flood_ClosesTheConnection()
        {
            var host = Join(DuelSeat.A);
            for (int i = 0; i < _relay.MaxPacketsPerSecond * _relay.FloodFactor + 5; i++) Send(host, DuelPacket.Ping(i));
            Assert.AreEqual("trop de paquets", host.Closed);
        }

        [Test]
        public void HostReconnects_GetsGuestGesturesSentMeanwhile_GuestGetsLastSnapshot()
        {
            var host = Join(DuelSeat.A);
            var guest = Join(DuelSeat.B);
            Send(host, DuelPacket.Ready()); Send(guest, DuelPacket.Ready());
            _clock.Advance(5000);
            Send(host, new DuelPacket { kind = PacketKind.Snapshot });

            _relay.OnDisconnected(host, "réseau");
            Send(guest, DuelPacket.Land(new NetLanding { kind = NetLandingKind.Drop, owner = Owner.Ai, x = 1f, hitId = -1 }));
            Send(guest, DuelPacket.CastReq(2));
            Send(guest, DuelPacket.GhostOf(new V3(0, 0, 0), 0f, MatchPhase.Fall)); // pas gardé
            var back = Join(DuelSeat.A);
            Assert.AreEqual(PacketKind.Welcome, back.Got[0].kind);
            Assert.IsTrue(back.Has(PacketKind.Start));
            Assert.IsTrue(back.Has(PacketKind.Land), "atterrissage rattrapé : l'hôte ne sera pas accusé de l'avoir ignoré");
            Assert.IsTrue(back.Has(PacketKind.Cast));
            Assert.IsFalse(back.Has(PacketKind.Ghost));

            _relay.OnDisconnected(guest, "réseau");
            var guestBack = Join(DuelSeat.B);
            Assert.IsTrue(guestBack.Has(PacketKind.Snapshot), "état de l'arène renvoyé au retour");
        }

        [Test]
        public void PlayerBackAfterTheEnd_ReceivesTheVerdict()
        {
            var host = Join(DuelSeat.A);
            var guest = Join(DuelSeat.B);
            Send(host, DuelPacket.Ready()); Send(guest, DuelPacket.Ready());
            _clock.Advance(5000);
            _relay.OnDisconnected(guest, "réseau");
            Send(host, DuelPacket.ForfeitNow());
            _relay.Tick();
            Assert.IsTrue(_relay.Room(Match).Closed);
            var late = Join(DuelSeat.B);
            Assert.IsTrue(late.Has(PacketKind.Verdict));
            Assert.IsNotNull(late.Closed);
            var forged = new FakePeer();
            _relay.OnConnected(forged);
            Send(forged, DuelPacket.Hello(Match, "1.faux"));
            Assert.IsFalse(forged.Has(PacketKind.Verdict));
        }

        [Test]
        public void FirstReportCounts_HelloWithoutTokenRefused()
        {
            var host = Join(DuelSeat.A);
            Send(host, DuelPacket.ReportOf(new DuelReport { matchId = Match, scoreA = 3 }));
            Send(host, DuelPacket.ReportOf(new DuelReport { matchId = Match, scoreA = 999 }));
            Assert.AreEqual(3, _relay.Room(Match).reports[0].scoreA);

            var anon = new FakePeer();
            _relay.OnConnected(anon);
            _relay.OnReceived(anon, PacketCodec.Encode(new DuelPacket { kind = PacketKind.Hello, matchId = Match, token = "" }));
            Assert.IsNotNull(anon.Closed);
        }
    }
}

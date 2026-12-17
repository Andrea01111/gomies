// Persistance SQLite : tout ce qui compte survit au redémarrage du serveur.
using System;
using System.IO;
using Gomies.Core;
using Gomies.Meta;
using Gomies.Online.Server;
using Gomies.ServerHost;
using NUnit.Framework;

namespace Gomies.Online.Tests
{
    public class SqliteStorageTests
    {
        string _path;
        readonly byte[] _secret = new byte[32];
        ManualClock _clock;

        [SetUp]
        public void SetUp()
        {
            _path = Path.Combine(Path.GetTempPath(), "gomies-test-" + Guid.NewGuid().ToString("N") + ".db");
            _clock = new ManualClock(1_765_000_000_000L);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var f in new[] { _path, _path + "-wal", _path + "-shm" }) if (File.Exists(f)) File.Delete(f);
        }

        GameServer Boot(SqliteStore store) => new GameServer(new GameServerOptions
        {
            Secret = _secret, ReportWaitMs = 0, FriendlyCooldownMs = 0,
            Accounts = store, Profiles = store, Sessions = store, Referrals = store,
        }, _clock);

        [Test]
        public void AccountsProfilesSessionsAndReferrals_SurviveRestart()
        {
            AccountSession s, friend;
            string code;
            using (var store = new SqliteStore(_path))
            {
                var g = Boot(store);
                s = g.Accounts.Guest("phone-1").session;
                Assert.IsTrue(g.Accounts.Link(s.token, AuthProviders.Google, "sim:alice").Ok);
                Assert.IsTrue(g.Run(s.accountId, MetaActions.Rename, new ActionArgs { name = "Andréa" }).Result.Ok);
                code = Referrals.CodeFor(s.accountId);
                friend = g.Accounts.Guest("phone-2").session;
                Assert.IsTrue(g.Run(friend.accountId, MetaActions.RedeemReferral, new ActionArgs { referralCode = code }).Result.Ok);
                var rec = store is IProfileRepository pr ? pr.Get(friend.accountId) : null;
                rec.profile.level = Referrals.QualifyLevel;
                ((IProfileRepository)store).Save(friend.accountId, rec);
                Assert.IsTrue(g.Run(friend.accountId, MetaActions.ReferralQualified, new ActionArgs()).Result.Ok);
            }

            using (var store = new SqliteStore(_path))
            {
                var g = Boot(store);
                Assert.AreEqual(s.accountId, g.Accounts.Authenticate(s.token), "jeton d'accès toujours valide");
                Assert.AreEqual("Andréa", g.GetProfile(s.accountId).profile.name);
                Assert.AreEqual(s.accountId, g.Accounts.SignIn(AuthProviders.Google, "sim:alice").session.accountId, "identité liée retrouvée");
                Assert.AreEqual(s.accountId, g.Accounts.Guest("phone-1").session.accountId);
                var r = g.Accounts.Refresh(s.refreshToken);
                Assert.IsTrue(r.Ok, r.error);
                Assert.IsTrue(g.Run(s.accountId, MetaActions.ClaimReferral, new ActionArgs()).Result.Ok, "ami confirmé retrouvé");
                Assert.AreEqual(1, g.GetProfile(s.accountId).profile.referral.rewardedInvites);
            }

            using (var store = new SqliteStore(_path))
            {
                var g = Boot(store);
                Assert.IsFalse(g.Accounts.Refresh(s.refreshToken).Ok, "rotation persistée : l'ancien jeton reste grillé");
                Assert.IsNull(g.Accounts.Authenticate(s.token), "rejeu détecté : tout est révoqué");
            }
        }

        [Test]
        public void SettledMatch_StaysIdempotentAfterRestart()
        {
            string acc, matchId;
            using (var store = new SqliteStore(_path))
            {
                var g = Boot(store);
                acc = g.Accounts.Guest("p").session.accountId;
                var q = g.Queue(acc, new DuelRequest { botAfter = 5f });
                _clock.Advance(6000); g.Tick();
                matchId = g.Matchmaking.Get(q.id, acc).result.matchId;
                _clock.Advance(20_000);
                g.SubmitSolo(acc, new DuelReport { matchId = matchId, reason = MatchReasonsWire.Forfeit, duration = 15f });
                Assert.AreEqual(1, g.GetProfile(acc).profile.stats.played);
            }
            using (var store = new SqliteStore(_path))
            {
                var g = Boot(store);
                var again = g.Run(acc, MetaActions.ReportMatch, new ActionArgs { result = new MatchResult { mode = "ranked", matchId = matchId } }).Result;
                Assert.IsTrue(again.Ok, again.error);
                Assert.AreEqual(1, g.GetProfile(acc).profile.stats.played, "pas compté deux fois");
            }
        }
    }
}

using System;
using System.Linq;
using System.Threading.Tasks;
using Gomies.Core;
using Gomies.Meta;
using NUnit.Framework;

namespace Gomies.Referral.Tests
{
    /// <summary>Profil en mémoire qui exécute les règles pures, comme MetaStore + LocalProfileAdapter.</summary>
    sealed class FakePort : IReferralProfilePort
    {
        readonly Func<long> _now;
        readonly Func<double> _rng;
        public PlayerProfile Profile { get; private set; }
        public event Action<PlayerProfile> Changed;

        public FakePort(PlayerProfile p, Func<long> now, Func<double> rng) { Profile = p; _now = now; _rng = rng; }

        Task<RuleResult> Apply(RuleResult r)
        {
            if (r.Ok) { Profile = r.profile; Changed?.Invoke(Profile); }
            return Task.FromResult(r);
        }

        public Task<RuleResult> Redeem(string code) => Apply(Referrals.Redeem(Profile, code, _now(), _rng));
        public Task<RuleResult> Claim(int confirmed) => Apply(Referrals.Claim(Profile, confirmed, _now(), _rng));
        public Task<RuleResult> MarkQualified() => Apply(Referrals.MarkQualified(Profile, _now()));

        /// <summary>Simule une montée de niveau (fin de partie).</summary>
        public void SetLevel(int level)
        {
            var p = Profile.Clone();
            p.level = level;
            Profile = p;
            Changed?.Invoke(Profile);
        }
    }

    public class ReferralServiceTests
    {
        const long T0 = 1_765_000_000_000L;
        long _now = T0;

        [SetUp] public void ResetClock() => _now = T0;

        static Func<double> Rng(uint seed)
        {
            uint s = seed;
            return () => { s = s * 1664525u + 1013904223u; return (s >> 8) / (double)(1 << 24); };
        }

        (ReferralService svc, FakePort port) Player(SimulatedReferralBackend backend, uint seed)
        {
            var port = new FakePort(Rules.NewProfile(T0, Rng(seed)), () => _now, Rng(seed + 100));
            return (new ReferralService(backend, port, () => _now), port);
        }

        static T Run<T>(Task<T> t) => t.GetAwaiter().GetResult();

        [Test]
        public void SnapshotShowsCodeLinkAndRedeemWindow()
        {
            var (svc, port) = Player(new SimulatedReferralBackend(), 1);
            var s = svc.Snapshot;
            Assert.AreEqual(Referrals.Display(Referrals.CodeFor(port.Profile.id)), s.myCode);
            Assert.AreEqual(ReferralService.DefaultLinkBase + Referrals.CodeFor(port.Profile.id), s.inviteLink);
            Assert.IsTrue(s.canRedeem);
            Assert.AreEqual(1, s.nextMilestone);
            StringAssert.Contains(s.myCode, svc.InviteText());
            StringAssert.Contains(s.inviteLink, svc.InviteText("clip"));
        }

        [Test]
        public void FullFlowFriendJoinsQualifiesAndSponsorClaims()
        {
            var backend = new SimulatedReferralBackend();
            var (parrain, pPort) = Player(backend, 1);
            var (filleul, fPort) = Player(backend, 2);
            Run(parrain.Refresh()); // le parrain publie son code

            int gemsBefore = fPort.Profile.gems;
            var r = Run(filleul.Redeem(parrain.Snapshot.myCode.ToLowerInvariant()));
            Assert.IsTrue(r.Ok, r.error);
            Assert.GreaterOrEqual(r.gems, Referrals.WelcomeGems, "gemmes de bienvenue comptées");
            Assert.GreaterOrEqual(fPort.Profile.gems - gemsBefore, Referrals.WelcomeGems);
            CollectionAssert.AreEqual(new[] { Referrals.WelcomeChest }, r.chests);
            Assert.AreEqual(parrain.Snapshot.myCode, filleul.Snapshot.referredBy);
            Assert.IsFalse(filleul.Snapshot.canRedeem);

            Run(parrain.Refresh());
            Assert.AreEqual(1, parrain.Snapshot.joined);
            Assert.AreEqual(0, parrain.Snapshot.confirmed);
            Assert.IsFalse(Run(parrain.Claim()).Ok, "ami pas encore confirmé");

            fPort.SetLevel(Referrals.QualifyLevel); // le filleul progresse : signalé tout seul
            Assert.IsTrue(fPort.Profile.referral.qualifiedReported);

            Run(parrain.Refresh());
            Assert.AreEqual(1, parrain.Snapshot.confirmed);
            Assert.AreEqual(2, parrain.Snapshot.claimable, "1 ami + 1 palier");
            int before = pPort.Profile.gems;
            var c = Run(parrain.Claim());
            Assert.IsTrue(c.Ok, c.error);
            CollectionAssert.AreEqual(new[] { "silver" }, c.chests);
            Assert.GreaterOrEqual(pPort.Profile.gems - before, Referrals.InviteGems);
            Assert.AreEqual(0, parrain.Snapshot.claimable);
            Assert.AreEqual(3, parrain.Snapshot.nextMilestone);
            Assert.IsFalse(Run(parrain.Claim()).Ok);
        }

        [Test]
        public void RedeemErrorsAreClear()
        {
            var backend = new SimulatedReferralBackend();
            var (svc, port) = Player(backend, 3);
            StringAssert.Contains("propre code", Run(svc.Redeem(svc.Snapshot.myCode)).error);
            StringAssert.Contains("n'existe pas", Run(svc.Redeem(Referrals.CodeFor("personne"))).error);
            StringAssert.Contains("caractères", Run(svc.Redeem("ABC")).error);
            backend.Offline = true;
            StringAssert.Contains("injoignable", Run(svc.Redeem(SimulatedReferralBackend.DemoCodes().First())).error);
            backend.Offline = false;
            Assert.IsTrue(Run(svc.Redeem(SimulatedReferralBackend.DemoCodes().First())).Ok, "code de démo accepté");
            StringAssert.Contains("déjà un parrain", Run(svc.Redeem(SimulatedReferralBackend.DemoCodes().Last())).error);
        }

        [Test]
        public void LateAccountsCannotRedeem()
        {
            var (svc, _) = Player(new SimulatedReferralBackend(), 4);
            _now = T0 + Referrals.RedeemWindowMs + 1;
            Assert.IsFalse(Run(svc.Redeem(SimulatedReferralBackend.DemoCodes().First())).Ok);
            Assert.IsFalse(svc.InviteText() == null);
        }

        [Test]
        public void InviteLinksArePrefilled()
        {
            string code = Referrals.CodeFor("ami");
            Assert.AreEqual(code, ReferralService.CodeFromLink("https://gomies.app/i/" + code));
            Assert.AreEqual(code, ReferralService.CodeFromLink("gomies://invite?code=" + Referrals.Display(code) + "&src=clip"));
            Assert.AreEqual("", ReferralService.CodeFromLink("https://gomies.app/i/PASUNCODE"));
            Assert.AreEqual("", ReferralService.CodeFromLink(null));

            var (svc, _) = Player(new SimulatedReferralBackend(), 5);
            svc.SetPendingFromLink("https://gomies.app/i/" + code);
            Assert.AreEqual(Referrals.Display(code), svc.Snapshot.pendingCode);
        }

        [Test]
        public void SimulatedBackendSurvivesSaveAndLoad()
        {
            string saved = null;
            var a = new SimulatedReferralBackend { Save = s => saved = s };
            Run(a.Register("p1", Referrals.CodeFor("p1"), "Zoé|Ä"));
            a.SimulateFriend(Referrals.CodeFor("p1"), true);
            a.SimulateFriend(Referrals.CodeFor("p1"), false);
            var b = new SimulatedReferralBackend(saved);
            var st = Run(b.Stats("p1"));
            Assert.AreEqual((2, 1), (st.joined, st.confirmed));
            Assert.AreEqual("Zoé|Ä", Run(b.Lookup(Referrals.CodeFor("p1"))).ownerName);
            Assert.IsFalse(Run(b.Register("p2", Referrals.CodeFor("p1"), "x")).Ok, "code déjà pris");
        }
    }
}

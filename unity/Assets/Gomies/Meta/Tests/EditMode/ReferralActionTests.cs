using System;
using NUnit.Framework;

namespace Gomies.Meta.Tests
{
    /// <summary>Les actions de parrainage passent par ActionTable comme les autres (adaptateur local et futur serveur).</summary>
    public class ReferralActionTests
    {
        const long T0 = 1_765_000_000_000L;

        static Func<double> Rng()
        {
            uint s = 5;
            return () => { s = s * 1664525u + 1013904223u; return (s >> 8) / (double)(1 << 24); };
        }

        [Test]
        public void RedeemClaimAndQualifyThroughActionTable()
        {
            var p = Rules.NewProfile(T0, Rng());
            string code = Referrals.CodeFor("un-parrain");
            var r = ActionTable.Execute(p, MetaActions.RedeemReferral, new ActionArgs { referralCode = code }, T0, Rng());
            Assert.IsTrue(r.Ok, r.error);
            Assert.AreEqual(code, r.profile.referral.referredBy);

            r.profile.level = Referrals.QualifyLevel;
            var q = ActionTable.Execute(r.profile, MetaActions.ReferralQualified, null, T0, Rng());
            Assert.IsTrue(q.profile.referral.qualifiedReported);

            var c = ActionTable.Execute(p, MetaActions.ClaimReferral, new ActionArgs { referralConfirmed = 3 }, T0, Rng());
            Assert.IsTrue(c.Ok, c.error);
            Assert.AreEqual(3, c.profile.referral.rewardedInvites);
        }

        [Test]
        public void ReferralStateSurvivesJson()
        {
            var p = Referrals.Redeem(Rules.NewProfile(T0, Rng()), Referrals.CodeFor("x"), T0, Rng()).profile;
            var back = Rules.Migrate(UnityEngine.JsonUtility.FromJson<PlayerProfile>(UnityEngine.JsonUtility.ToJson(p)));
            Assert.AreEqual(p.referral.referredBy, back.referral.referredBy);
        }
    }
}

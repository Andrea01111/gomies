using System;
using NUnit.Framework;

namespace Gomies.Meta.Tests
{
    public class ReferralTests
    {
        const long T0 = 1_765_000_000_000L;
        const long Day = 24L * 3600 * 1000;

        static Func<double> Rng(uint seed = 11)
        {
            uint s = seed;
            return () => { s = s * 1664525u + 1013904223u; return (s >> 8) / (double)(1 << 24); };
        }

        static PlayerProfile New(uint seed = 1) => Rules.NewProfile(T0, Rng(seed));

        [Test]
        public void CodesAreStableValidAndDistinct()
        {
            var a = New(1); var b = New(2);
            string ca = Referrals.CodeFor(a.id), cb = Referrals.CodeFor(b.id);
            Assert.AreEqual(ca, Referrals.CodeFor(a.id));
            Assert.AreNotEqual(ca, cb);
            Assert.AreEqual(Referrals.CodeLength, ca.Length);
            Assert.IsNull(Referrals.Validate(ca));
            Assert.IsNull(Referrals.Validate(" " + Referrals.Display(ca).ToLowerInvariant() + " "), "saisie tolérante (casse, tiret, espaces)");
            StringAssert.IsMatch("^[A-Z2-9]{4}-[A-Z2-9]{4}$", Referrals.Display(ca));
        }

        [Test]
        public void TyposAreCaughtByTheCheckCharacter()
        {
            string code = Referrals.CodeFor("player-42");
            int caught = 0, total = 0;
            for (int i = 0; i < code.Length; i++)
            foreach (char c in Referrals.Alphabet)
            {
                if (c == code[i]) continue;
                total++;
                var typo = code.Substring(0, i) + c + code.Substring(i + 1);
                if (Referrals.Validate(typo) != null) caught++;
            }
            Assert.Greater(caught / (double)total, 0.9, "au moins 90 % des fautes d'un caractère détectées");
            StringAssert.Contains("0", Referrals.Validate("ABCD0FGH"));
            Assert.IsNotNull(Referrals.Validate("ABC"));
        }

        [Test]
        public void RedeemGivesWelcomeGiftOnce()
        {
            var parrain = New(1); var filleul = New(2);
            string code = Referrals.Display(Referrals.CodeFor(parrain.id));
            var r = Referrals.Redeem(filleul, code, T0 + Day, Rng());
            Assert.IsTrue(r.Ok, r.error);
            Assert.AreEqual(Referrals.CodeFor(parrain.id), r.profile.referral.referredBy);
            Assert.GreaterOrEqual(r.profile.gems - filleul.gems, Referrals.WelcomeGems);
            Assert.GreaterOrEqual(r.profile.gold - filleul.gold, Referrals.WelcomeGold);
            Assert.Greater(r.loot.TotalCards, 0, "coffre d'argent ouvert");
            Assert.AreEqual("", filleul.referral.referredBy, "profil d'origine intact");

            var again = Referrals.Redeem(r.profile, code, T0 + Day, Rng());
            Assert.IsFalse(again.Ok);
        }

        [Test]
        public void RedeemRefusesOwnCodeAndLateAccounts()
        {
            var p = New(3);
            Assert.IsFalse(Referrals.Redeem(p, Referrals.CodeFor(p.id), T0, Rng()).Ok);
            var other = Referrals.CodeFor(New(4).id);
            Assert.IsFalse(Referrals.Redeem(p, other, T0 + 8 * Day, Rng()).Ok);
            Assert.IsTrue(Referrals.CanRedeem(p, T0 + 6 * Day));
            Assert.IsFalse(Referrals.CanRedeem(p, T0 + 8 * Day));
        }

        [Test]
        public void QualifyIsReportedOnceAtLevelThree()
        {
            var p = Referrals.Redeem(New(5), Referrals.CodeFor(New(6).id), T0, Rng()).profile;
            Assert.IsFalse(Referrals.NeedsQualifyReport(p));
            p.level = Referrals.QualifyLevel;
            Assert.IsTrue(Referrals.NeedsQualifyReport(p));
            var q = Referrals.MarkQualified(p, T0);
            Assert.IsTrue(q.Ok);
            Assert.IsFalse(Referrals.NeedsQualifyReport(q.profile));
            Assert.IsFalse(Referrals.MarkQualified(q.profile, T0).Ok);
        }

        [Test]
        public void ClaimPaysPerFriendAndMilestonesWithoutDoublePay()
        {
            var p = New(7);
            Assert.IsFalse(Referrals.Claim(p, 0, T0, Rng()).Ok);

            var r1 = Referrals.Claim(p, 1, T0, Rng());
            Assert.IsTrue(r1.Ok);
            Assert.AreEqual(1, r1.profile.referral.rewardedInvites);
            Assert.AreEqual(1, r1.profile.referral.milestonesClaimed);
            Assert.AreEqual("silver", r1.chest);
            Assert.GreaterOrEqual(r1.profile.gems - p.gems, Referrals.InviteGems);
            Assert.IsFalse(Referrals.Claim(r1.profile, 1, T0, Rng()).Ok, "rien de neuf");

            CollectionAssert.AreEqual(new[] { "gold", "magic" }, Referrals.ChestsFor(r1.profile, 5));
            var r5 = Referrals.Claim(r1.profile, 5, T0, Rng());
            Assert.AreEqual(5, r5.profile.referral.rewardedInvites);
            Assert.AreEqual(3, r5.profile.referral.milestonesClaimed);
            Assert.AreEqual(10, Referrals.NextMilestone(5));
            Assert.AreEqual(0, Referrals.NextMilestone(10));
        }

        [Test]
        public void RewardedFriendsAreCapped()
        {
            var r = Referrals.Claim(New(8), 500, T0, Rng());
            Assert.AreEqual(Referrals.MaxRewardedInvites, r.profile.referral.rewardedInvites);
            Assert.AreEqual(Referrals.Milestones.Length, r.profile.referral.milestonesClaimed);
            Assert.IsFalse(Referrals.Claim(r.profile, 600, T0, Rng()).Ok);
        }

        [Test]
        public void OldProfilesWithoutReferralFieldStillWork()
        {
            var p = New(9);
            p.referral = null;
            Assert.IsTrue(Referrals.CanRedeem(p, T0));
            Assert.IsNotNull(p.Clone().referral);
            Assert.IsNotNull(Rules.Migrate(p).referral);
            Assert.IsTrue(Referrals.Claim(p, 1, T0, Rng()).Ok);
        }
    }
}

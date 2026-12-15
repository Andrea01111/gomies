using System;
using Gomies.Core;
using NUnit.Framework;

namespace Gomies.Meta.Tests
{
    /// <summary>Récompenses selon le mode de jeu (Rules.ApplyMatch + MatchResult.mode).</summary>
    public class MatchModeRulesTests
    {
        const long T0 = 1_765_000_000_000L;

        static PlayerProfile Fresh()
        {
            uint s = 7;
            Func<double> rng = () => { s = s * 1664525u + 1013904223u; return (s >> 8) / (double)(1 << 24); };
            var p = Rules.NewProfile(T0, rng);
            p.trophies = 300;
            return p;
        }

        static MatchResult Win(string mode) => new MatchResult
        {
            win = true, reason = "GOMYSSAH", scoreYou = 30, scoreAi = 10, mode = mode,
            stats = new MatchStats { fusions = 6, perfects = 2, best = 6 },
        };

        [Test]
        public void Ranked_IsDefault_FullRewards()
        {
            var p = Fresh();
            Assert.AreEqual("ranked", new MatchResult().mode);
            var r = Rules.ApplyMatch(p, Win("ranked"), T0);
            Assert.AreEqual(Catalog.TrophiesWin, r.rewards.trophies);
            Assert.IsNotNull(r.rewards.chest);
        }

        [Test]
        public void Duel_NoTrophiesNoChest_HalfGold_StatsCount()
        {
            var p = Fresh();
            var ranked = Rules.ApplyMatch(p, Win("ranked"), T0);
            var duel = Rules.ApplyMatch(p, Win("duel"), T0);
            Assert.AreEqual(0, duel.rewards.trophies);
            Assert.AreEqual(p.trophies, duel.profile.trophies);
            Assert.IsNull(duel.rewards.chest);
            Assert.AreEqual(ranked.rewards.gold / Rules.DuelRewardFactor, duel.rewards.gold);
            Assert.AreEqual(ranked.rewards.xp / Rules.DuelRewardFactor, duel.rewards.xp);
            Assert.AreEqual(p.stats.played + 1, duel.profile.stats.played);
            Assert.AreEqual(6, duel.profile.stats.bestTier);       // record : capitaliser sur ses acquis
            Assert.Greater(duel.rewards.gems, 0);
        }

        [Test]
        public void Duel_Loss_DoesNotLoseTrophies()
        {
            var p = Fresh();
            var r = Rules.ApplyMatch(p, new MatchResult { win = false, reason = "SCORE", mode = "duel" }, T0);
            Assert.AreEqual(p.trophies, r.profile.trophies);
        }

        [Test]
        public void Training_ChangesNothing()
        {
            var p = Fresh();
            var r = Rules.ApplyMatch(p, Win("training"), T0);
            Assert.IsTrue(r.Ok);
            Assert.AreSame(p, r.profile);
            Assert.AreEqual(0, r.rewards.gold);
            Assert.AreEqual(0, r.events.Count);
        }
    }
}

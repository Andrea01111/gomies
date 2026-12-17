using System.Threading;
using Gomies.Core;
using Gomies.Meta;
using NUnit.Framework;

namespace Gomies.Match.Tests
{
    public class AiProfileTests
    {
        [Test]
        public void Normal_MatchesPrototypeConfig()
        {
            var n = AiProfiles.For(AiDifficulty.Normal);
            Assert.AreEqual(0.22f, n.reaction, 1e-5);
            Assert.AreEqual(0.14f, n.mistake, 1e-5);
            Assert.AreEqual(0.55f, n.drift, 1e-5);
            Assert.AreEqual(0.85f, n.skill, 1e-5);
            Assert.AreEqual(0.5f, n.landSkill, 1e-5);
            Assert.AreEqual(1.2f, n.landErrorMin, 1e-5);
            Assert.AreEqual(2.8f, n.landErrorMax, 1e-5);
            Assert.AreEqual(4.5f, n.dragEvery, 1e-5);
            Assert.AreEqual(7f, n.pullAccel, 1e-5);
            Assert.AreEqual(0.7f, n.spellEvery, 1e-5);
            Assert.IsTrue(n.active);
        }

        [Test]
        public void Difficulties_AreStrictlyOrdered()
        {
            float prev = -1f;
            for (var d = AiDifficulty.Mannequin; d <= AiDifficulty.Expert; d++)
            {
                float s = AiProfiles.For(d).Strength;
                Assert.Greater(s, prev, d.ToString());
                prev = s;
            }
            Assert.IsFalse(AiProfiles.For(AiDifficulty.Mannequin).active);
        }

        [Test]
        public void AtRating_InterpolatesBetweenLevels()
        {
            Assert.AreEqual(AiProfiles.For(AiDifficulty.Facile).landSkill, AiProfiles.AtRating(0f).landSkill, 1e-5);
            Assert.AreEqual(AiProfiles.For(AiDifficulty.Normal).landSkill, AiProfiles.AtRating(1f / 3f).landSkill, 1e-4);
            Assert.AreEqual(AiProfiles.For(AiDifficulty.Expert).landSkill, AiProfiles.AtRating(1f).landSkill, 1e-5);
            float prev = -1f;
            for (int i = 0; i <= 20; i++)
            {
                float s = AiProfiles.AtRating(i / 20f).Strength;
                Assert.GreaterOrEqual(s, prev - 1e-5f);
                prev = s;
            }
        }

        [Test]
        public void Clone_IsIndependent()
        {
            var a = AiProfiles.For(AiDifficulty.Expert);
            var b = a.Clone();
            b.skill = 0f;
            Assert.AreEqual(0.98f, a.skill, 1e-5);
        }
    }

    public class HeadlessDuelTests
    {
        static int Wins(AiDifficulty you, AiDifficulty ai, int games)
        {
            int w = 0;
            for (uint i = 1; i <= games; i++)
                if (HeadlessDuel.Run(AiProfiles.For(you), AiProfiles.For(ai), i * 7919u).win) w++;
            return w;
        }

        [Test]
        public void Expert_BeatsFacile_MostOfTheTime()
        {
            int w = Wins(AiDifficulty.Expert, AiDifficulty.Facile, 40);
            Assert.GreaterOrEqual(w, 32, $"Expert n'a gagné que {w}/40");
        }

        [Test]
        public void EachLevel_BeatsTheOneBelow()
        {
            for (var d = AiDifficulty.Normal; d <= AiDifficulty.Expert; d++)
            {
                int w = Wins(d, d - 1, 40);
                Assert.Greater(w, 20, $"{d} contre {d - 1} : {w}/40");
            }
        }

        // équilibrage (déc. 2026) : un joueur « Normal » gagne ~85 % contre Facile, ~30 % contre
        // Difficile et ~10 % contre Expert ; les niveaux du haut restent battables
        [Test]
        public void Normal_StillBeatsHigherLevels_Sometimes()
        {
            int d = Wins(AiDifficulty.Normal, AiDifficulty.Difficile, 100);
            int e = Wins(AiDifficulty.Normal, AiDifficulty.Expert, 100);
            Assert.That(d, Is.InRange(18, 45), $"Normal contre Difficile : {d}/100");
            Assert.That(e, Is.InRange(5, 25), $"Normal contre Expert : {e}/100");
            Assert.Greater(d, e);
        }

        [Test]
        public void Mannequin_NeverScores()
        {
            var r = HeadlessDuel.Run(AiProfiles.For(AiDifficulty.Normal), AiProfiles.For(AiDifficulty.Mannequin), 3);
            Assert.IsTrue(r.win);
            Assert.AreEqual(0, r.scoreAi);
            Assert.Greater(r.stats.drops, 0);
        }

        [Test]
        public void SameSeed_SameResult()
        {
            var a = HeadlessDuel.Run(AiProfiles.For(AiDifficulty.Normal), AiProfiles.For(AiDifficulty.Difficile), 99);
            var b = HeadlessDuel.Run(AiProfiles.For(AiDifficulty.Normal), AiProfiles.For(AiDifficulty.Difficile), 99);
            Assert.AreEqual(a.scoreYou, b.scoreYou);
            Assert.AreEqual(a.scoreAi, b.scoreAi);
            Assert.AreEqual(a.reason, b.reason);
        }

        [Test]
        public void DropsAreCapped()
        {
            var r = HeadlessDuel.Run(AiProfiles.For(AiDifficulty.Expert), AiProfiles.For(AiDifficulty.Expert), 5);
            Assert.LessOrEqual(r.stats.drops, new MatchConfig().fallsPerPlayer);
        }
    }

    public class MatchmakingTests
    {
        [Test]
        public void Pair_IsDeterministic_AndNearPlayerTrophies()
        {
            var req = new MatchRequest { trophies = 520, level = 4, seed = 1234 };
            var a = LocalMatchmaker.Pair(req);
            var b = LocalMatchmaker.Pair(req);
            Assert.AreEqual(a.matchId, b.matchId);
            Assert.AreEqual(a.opponent.name, b.opponent.name);
            Assert.AreEqual(a.seed, b.seed);
            Assert.LessOrEqual(System.Math.Abs(a.opponent.trophies - 520), LocalMatchmaker.TrophySpread);
            Assert.IsTrue(a.opponent.isBot);
            Assert.GreaterOrEqual(a.searchSeconds, 1.5f);
            Assert.AreNotEqual(a.matchId, LocalMatchmaker.Pair(new MatchRequest { trophies = 520, seed = 1235 }).matchId);
        }

        [Test]
        public void AiSpellLevel_FollowsPlayerLeague()
        {
            foreach (var l in Catalog.Leagues)
            {
                var t = LocalMatchmaker.Pair(new MatchRequest { trophies = l.Min, seed = 7 });
                Assert.AreEqual(l.AiLevel, t.aiSpellLevel, l.Id);
            }
        }

        [Test]
        public void Rating_GrowsWithTrophies_AndLossStreakHelps()
        {
            float prev = -1f;
            for (int tr = 0; tr <= 2600; tr += 100)
            {
                float r = LocalMatchmaker.RatingFor(tr);
                Assert.GreaterOrEqual(r, prev, tr.ToString());
                prev = r;
            }
            Assert.Less(LocalMatchmaker.RatingFor(600, LocalMatchmaker.AidStreak), LocalMatchmaker.RatingFor(600, 0));
            Assert.AreEqual(LocalMatchmaker.RatingFor(600, 2), LocalMatchmaker.RatingFor(600, 0), 1e-6);
        }

        [Test]
        public void FindMatch_ReturnsTicket_AndCanBeCancelled()
        {
            var mm = new LocalMatchmaker { WaitScale = 0f };
            var t = mm.FindMatch(new MatchRequest { seed = 3 }, CancellationToken.None).Result;
            Assert.IsNotEmpty(t.matchId);

            var cts = new CancellationTokenSource();
            cts.Cancel();
            var task = mm.FindMatch(new MatchRequest { seed = 3 }, cts.Token);
            Assert.IsTrue(task.IsCanceled || task.IsFaulted);
        }
    }

    public class MatchSetupsTests
    {
        static readonly MatchConfig Cfg = new MatchConfig();

        static PlayerProfile Profile(int trophies, int cardLevel)
        {
            var p = new PlayerProfile { id = "p1", name = "Andrea", trophies = trophies, level = 3 };
            foreach (var c in Catalog.Cards) p.cards.Add(new CardState { id = c.Id, level = cardLevel });
            return p;
        }

        [Test]
        public void Ranked_UsesTicket()
        {
            var t = LocalMatchmaker.Pair(MatchSetups.RequestFor(Profile(1100, 4), 42));
            var s = MatchSetups.Ranked(t, Cfg);
            Assert.AreEqual(GameMode.Ranked, s.mode);
            Assert.AreEqual(t.seed, s.seed);
            Assert.AreEqual(t.matchId, s.matchId);
            Assert.AreEqual(5, s.aiSpellLevel);            // Ciel Sucré
            Assert.AreEqual(180f, s.duration);
            Assert.AreSame(t.opponent, s.opponent);
            Assert.Greater(s.ai.Strength, AiProfiles.For(AiDifficulty.Normal).Strength);
        }

        [Test]
        public void Duel_SpellLevelFollowsCardsAndDifficulty()
        {
            var p = Profile(0, 4);
            Assert.AreEqual(3, MatchSetups.Duel(p, AiDifficulty.Facile, Cfg, 1).aiSpellLevel);
            Assert.AreEqual(4, MatchSetups.Duel(p, AiDifficulty.Normal, Cfg, 1).aiSpellLevel);
            Assert.AreEqual(6, MatchSetups.Duel(p, AiDifficulty.Expert, Cfg, 1).aiSpellLevel);
            Assert.AreEqual(1, MatchSetups.Duel(Profile(0, 1), AiDifficulty.Facile, Cfg, 1).aiSpellLevel);
            var m = MatchSetups.Duel(p, AiDifficulty.Mannequin, Cfg, 1);
            Assert.AreEqual(AiDifficulty.Facile, m.ai.difficulty);   // pas de mannequin en duel
            Assert.AreEqual(GameMode.Duel, m.mode);
        }

        [Test]
        public void Training_Options()
        {
            var s = MatchSetups.Training(Profile(0, 2), new TrainingOptions { difficulty = AiDifficulty.Mannequin, duration = 0f, pressure = false }, Cfg, 9);
            Assert.AreEqual(GameMode.Training, s.mode);
            Assert.IsFalse(s.Timed);
            Assert.IsFalse(s.pressure);
            Assert.IsFalse(s.ai.active);
            Assert.AreEqual(0, s.fallsPerPlayer);
            Assert.AreEqual("Mannequin", s.opponent.name);
        }

        [Test]
        public void LossStreak_CountsLeadingLosses()
        {
            var p = Profile(0, 1);
            p.history.Add(new HistoryEntry { win = false });
            p.history.Add(new HistoryEntry { win = false });
            p.history.Add(new HistoryEntry { win = true });
            p.history.Add(new HistoryEntry { win = false });
            Assert.AreEqual(2, MatchSetups.LossStreak(p));
        }
    }
}

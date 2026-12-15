using System.Collections.Generic;
using Gomies.Core;
using NUnit.Framework;

namespace Gomies.Match.Tests
{
    public class MatchFlowTests
    {
        static MatchFlow Started(out List<MatchPhase> phases, float duration = 180f, int falls = 8)
        {
            var f = new MatchFlow();
            var ph = new List<MatchPhase>();
            f.PhaseChanged += ph.Add;
            f.Start(new MatchSetup { duration = duration, fallsPerPlayer = falls });
            phases = ph;
            return f;
        }

        static void Run(MatchFlow f, float seconds, float dt = 0.05f)
        {
            for (float t = 0f; t < seconds - 1e-4f; t += dt) f.Tick(dt);
        }

        static MatchFlow Playing(float duration = 180f, int falls = 8)
        {
            var f = Started(out _, duration, falls);
            Run(f, f.Config.countdown + 0.05f);
            Assert.AreEqual(FlowState.Playing, f.State);
            return f;
        }

        [Test]
        public void Countdown_TicksThreeTwoOne_ThenGo()
        {
            var f = Started(out var phases);
            var ticks = new List<int>();
            int go = 0;
            f.CountdownTick += ticks.Add;
            f.Go += () => go++;
            Assert.AreEqual(FlowState.Countdown, f.State);
            Assert.AreEqual(MatchPhase.Deck, f.Phase);
            Run(f, 4.1f);
            CollectionAssert.AreEqual(new[] { 3, 2, 1 }, ticks);
            Assert.AreEqual(1, go);
            Assert.AreEqual(FlowState.Playing, f.State);
            CollectionAssert.AreEqual(new[] { MatchPhase.Deck, MatchPhase.Fall }, phases);
        }

        [Test]
        public void Gomyssah_Wins_AfterSlowMotion()
        {
            var f = Playing();
            MatchResult result = null;
            f.Finished += r => result = r;
            f.OnMerged(Owner.You, Tiers.FinalTier);
            Assert.AreEqual(FlowState.Ending, f.State);
            Assert.AreEqual(f.Config.endingTimeScale, f.TimeScale, 1e-5);
            Run(f, f.Config.endingTime + 0.1f);
            Assert.AreEqual(FlowState.Ended, f.State);
            Assert.AreEqual(MatchPhase.End, f.Phase);
            Assert.NotNull(result);
            Assert.IsTrue(result.win);
            Assert.AreEqual(MatchReasons.Gomyssah, result.reason);
            Assert.AreEqual(Tiers.FinalTier, result.stats.best);
            Assert.AreEqual(1, result.stats.fusions);
        }

        [Test]
        public void TimeUp_HigherScoreWins()
        {
            var f = Playing(duration: 10f);
            f.OnScore(Owner.Ai, 5);
            f.OnScore(Owner.You, 3);
            Run(f, 10.1f);
            Assert.AreEqual(FlowState.Ending, f.State);
            Assert.AreEqual(Owner.Ai, f.Winner);
            Assert.AreEqual(MatchReasons.Score, f.Reason);
        }

        [Test]
        public void Tie_GoesToOvertime_FirstScoreWins()
        {
            var f = Playing(duration: 5f);
            int ot = 0;
            f.OvertimeStarted += () => ot++;
            Run(f, 6f);
            Assert.AreEqual(1, ot);
            Assert.IsTrue(f.Overtime);
            Assert.AreEqual(FlowState.Playing, f.State);
            f.OnScore(Owner.You, 1);
            Assert.AreEqual(FlowState.Ending, f.State);
            Assert.AreEqual(Owner.You, f.Winner);
            Assert.AreEqual(MatchReasons.Overtime, f.Reason);
        }

        [Test]
        public void Untimed_NeverEndsOnTime()
        {
            var f = Playing(duration: 0f);
            Assert.IsTrue(float.IsPositiveInfinity(f.TimeLeft));
            Run(f, 400f, 0.5f);
            Assert.AreEqual(FlowState.Playing, f.State);
        }

        [Test]
        public void Pause_FreezesClockAndEnergy()
        {
            var f = Playing(duration: 60f);
            float t = f.TimeLeft, e = f.Energy(Owner.You);
            f.SetPaused(true);
            Run(f, 5f);
            Assert.AreEqual(t, f.TimeLeft, 1e-5);
            Assert.AreEqual(e, f.Energy(Owner.You), 1e-5);
            Assert.IsFalse(f.TrySpend(Owner.You, 1f));
            f.SetPaused(false);
            Run(f, 1f);
            Assert.Less(f.TimeLeft, t);
        }

        [Test]
        public void Energy_RegenCatchupAndSpend()
        {
            var f = Playing();
            var c = f.Config.energy;
            Assert.AreEqual(c.start, f.Energy(Owner.You), 0.5);
            f.OnSpawned(Owner.Ai, 2);                 // l'IA a une meilleure évolution
            float y0 = f.Energy(Owner.You), a0 = f.Energy(Owner.Ai);
            Run(f, 1f);
            Assert.AreEqual(c.regenCatchup, f.Energy(Owner.You) - y0, 0.05);
            Assert.AreEqual(c.regen, f.Energy(Owner.Ai) - a0, 0.05);
            Assert.IsTrue(f.TrySpend(Owner.You, c.spellCost));
            Assert.IsFalse(f.TrySpend(Owner.You, 1000f));
            Run(f, 60f);
            Assert.AreEqual(c.max, f.Energy(Owner.Ai), 1e-4);
        }

        [Test]
        public void Energy_FromMergeAndPerfect()
        {
            var f = Playing();
            float e0 = f.Energy(Owner.You);
            f.OnMerged(Owner.You, 1);
            f.Record(Owner.You, MatchStat.Perfect);
            Assert.AreEqual(e0 + f.Config.energy.fromMerge + f.Config.energy.fromPerfect, f.Energy(Owner.You), 1e-4);
            Assert.AreEqual(1, f.Stats(Owner.You).perfects);
        }

        [Test]
        public void Drops_Exhausted_SwitchesToArenaPhase()
        {
            var f = Playing(falls: 2);
            f.OnLanded(Owner.You, 0); f.OnLanded(Owner.You, 0);
            Assert.AreEqual(MatchPhase.Fall, f.Phase);
            f.OnLanded(Owner.Ai, 0);
            f.OnExhausted(Owner.Ai);
            Assert.AreEqual(MatchPhase.Arena, f.Phase);
            Assert.AreEqual(2, f.Stats(Owner.You).drops);
        }

        [Test]
        public void Forfeit_IsImmediateLoss()
        {
            var f = Playing();
            f.OnScore(Owner.You, 10);
            MatchResult r = null;
            f.Finished += x => r = x;
            f.Forfeit();
            Assert.AreEqual(FlowState.Ended, f.State);
            Assert.IsFalse(r.win);
            Assert.AreEqual(MatchReasons.Forfeit, r.reason);
            Assert.AreEqual(10, r.scoreYou);
        }

        [Test]
        public void EventsIgnoredOutsidePlay_AndRestartResets()
        {
            var f = Started(out _);
            f.OnScore(Owner.You, 5);                  // compte à rebours : ignoré
            Assert.AreEqual(0, f.Score(Owner.You));
            Run(f, 4.1f);
            f.OnScore(Owner.You, 5);
            f.OnMerged(Owner.Ai, Tiers.FinalTier);
            f.OnScore(Owner.You, 50);                 // ralenti : ignoré
            Assert.AreEqual(5, f.Score(Owner.You));
            Run(f, 2f);
            f.Start(new MatchSetup { mode = GameMode.Duel });
            Assert.AreEqual(0, f.Score(Owner.You));
            Assert.AreEqual(-1, f.Stats(Owner.Ai).best);
            Assert.AreEqual(FlowState.Countdown, f.State);
            f.Abort();
            Assert.AreEqual(FlowState.Idle, f.State);
            Assert.AreEqual(MatchPhase.Home, f.Phase);
        }

        [Test]
        public void Result_CarriesModeAndOpponent()
        {
            var f = new MatchFlow();
            f.Start(new MatchSetup { mode = GameMode.Duel, ai = AiProfiles.For(AiDifficulty.Expert),
                opponent = new OpponentInfo { name = "IA · Expert" } });
            Run(f, 4.1f);
            f.OnMerged(Owner.Ai, Tiers.FinalTier);
            Run(f, 2f);
            Assert.AreEqual("duel", f.Result.mode);
            Assert.AreEqual((int)AiDifficulty.Expert, f.Result.difficulty);
            Assert.AreEqual("IA · Expert", f.Result.opponent);
            Assert.IsFalse(f.Result.win);
        }
    }
}

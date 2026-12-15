using System.Collections.Generic;
using Gomies.Core;
using NUnit.Framework;

namespace Gomies.Online.Tests
{
    public class RefereeTests
    {
        static readonly RefereeLimits Lim = new RefereeLimits { duration = 180f, fallsPerPlayer = 8 };

        /// <summary>Journal honnête : chaque siège lâche n Gomies, fusions Suika comme FakeArena.</summary>
        static List<DuelEvent> Honest(int dropsA, int dropsB, float every = 4f)
        {
            var log = new List<DuelEvent>();
            var arena = new FakeArena();
            float t = 0f;
            arena.Emit = (k, o, tier, v) => log.Add(new DuelEvent { t = t, kind = k, seat = (DuelSeat)(int)o, tier = (byte)tier, value = v });
            for (int i = 0; i < System.Math.Max(dropsA, dropsB); i++)
            {
                t += every;
                if (i < dropsA) arena.Land(Owner.You, 0, 0);
                if (i < dropsB) arena.Land(Owner.Ai, 0, 0);
            }
            return log;
        }

        [Test]
        public void HonestLog_IsConfirmed_WithReplayedScores()
        {
            var log = Honest(8, 4);
            var v = DuelReferee.JudgeOnline("m", log, 4, null, null, null, Lim, out var st);
            Assert.AreEqual(VerdictStatus.Confirmed, v.status, v.note);
            Assert.AreEqual(DuelSeat.A, v.winner);
            Assert.AreEqual(DuelReferee_Points(8), v.scoreA);
            Assert.AreEqual(8, st.drops[0]);
            Assert.AreEqual(3, st.best[0]); // 8 P'tits Goms → un Gomax
            var r = v.ResultFor(DuelSeat.B, st, "Hôte", 120f);
            Assert.IsFalse(r.win);
            Assert.AreEqual(v.scoreB, r.scoreYou);
            Assert.IsTrue(r.online);
            Assert.AreEqual("ranked", r.mode);
        }

        static int DuelReferee_Points(int drops)
        {
            // 8 → 4 Gomit (2) + 2 Gomie (4) + 1 Gomax (7)
            int s = 0, n = drops, tier = 0;
            while (n > 1) { n /= 2; tier++; s += n * Tiers.All[tier].Points; }
            return s;
        }

        [Test]
        public void TierJump_IsRejected_HostLoses()
        {
            var log = Honest(2, 2);
            log.Add(new DuelEvent { t = 20f, kind = DuelEventKind.Merged, seat = DuelSeat.A, tier = 6 });
            var v = DuelReferee.JudgeOnline("m", log, 2, null, null, null, Lim, out _);
            Assert.AreEqual(VerdictStatus.Rejected, v.status);
            Assert.AreEqual(DuelSeat.B, v.winner);
            StringAssert.Contains("palier 6", v.note);
        }

        [Test]
        public void TooManyDrops_ScoreSpike_MergeBurst_AndOutOfTime_AreRejected()
        {
            Assert.IsNotNull(DuelReferee.Replay(Honest(9, 0), Lim, new DuelStats()), "9 lâchers pour 8");
            var spike = Honest(2, 0);
            spike.Add(new DuelEvent { t = 9f, kind = DuelEventKind.Score, seat = DuelSeat.A, value = 500 });
            Assert.IsNotNull(DuelReferee.Replay(spike, Lim, new DuelStats()), "500 points d'un coup");
            var late = Honest(1, 0);
            late.Add(new DuelEvent { t = 999f, kind = DuelEventKind.Score, seat = DuelSeat.A, value = 2 });
            Assert.IsNotNull(DuelReferee.Replay(late, Lim, new DuelStats()), "après la fin");
            var back = Honest(2, 0);
            back.Add(new DuelEvent { t = 1f, kind = DuelEventKind.Score, seat = DuelSeat.A, value = 2 });
            Assert.IsNotNull(DuelReferee.Replay(back, Lim, new DuelStats()), "horodatage en arrière");
            // rafale : 6 fusions dans la même seconde
            var burst = new List<DuelEvent>();
            for (int i = 0; i < 12; i++) burst.Add(new DuelEvent { t = 5f, kind = DuelEventKind.Spawned, seat = DuelSeat.A, tier = 0 });
            for (int i = 0; i < 6; i++) burst.Add(new DuelEvent { t = 5.1f, kind = DuelEventKind.Merged, seat = DuelSeat.A, tier = 1 });
            StringAssert.Contains("fusions en 1 s", DuelReferee.Replay(burst, Lim, new DuelStats()));
        }

        [Test]
        public void HostIgnoringGuestLandings_IsRejected()
        {
            var log = Honest(8, 2);
            var v = DuelReferee.JudgeOnline("m", log, 6, null, null, null, Lim, out _);
            Assert.AreEqual(VerdictStatus.Rejected, v.status);
            StringAssert.Contains("atterrissages", v.note);
        }

        [Test]
        public void Forfeit_GivesWinToOtherSeat_EvenIfBehind()
        {
            var v = DuelReferee.JudgeOnline("m", Honest(8, 0), 0, null, null, DuelSeat.A, Lim, out _);
            Assert.AreEqual(VerdictStatus.Forfeit, v.status);
            Assert.AreEqual(DuelSeat.B, v.winner);
        }

        [Test]
        public void Gomyssah_WinsEvenWhenBehindOnPoints()
        {
            var log = new List<DuelEvent>();
            for (int t = 0; t <= 6; t++)
            {
                if (t == 0) log.Add(new DuelEvent { t = 1, kind = DuelEventKind.Landed, seat = DuelSeat.B, tier = 0 });
                else log.Add(new DuelEvent { t = 1 + t * 2, kind = DuelEventKind.Merged, seat = DuelSeat.B, tier = (byte)t });
            }
            log.Add(new DuelEvent { t = 30, kind = DuelEventKind.Score, seat = DuelSeat.A, value = 25 });
            var v = DuelReferee.JudgeOnline("m", log, 1, null, null, null, Lim, out _);
            Assert.AreEqual(VerdictStatus.Confirmed, v.status, v.note);
            Assert.AreEqual(DuelSeat.B, v.winner);
            Assert.AreEqual("GOMYSSAH", v.reason);
        }

        [Test]
        public void GuestDisagreement_IsNoted_ButLogWins()
        {
            var log = Honest(8, 4);
            var b = new DuelReport { seat = DuelSeat.B, winner = DuelSeat.B, eventCount = log.Count - 2 };
            var v = DuelReferee.JudgeOnline("m", log, 4, null, b, null, Lim, out _);
            Assert.AreEqual(VerdictStatus.Confirmed, v.status);
            Assert.AreEqual(DuelSeat.A, v.winner);
            StringAssert.Contains("B annonce", v.note);
        }

        [Test]
        public void Solo_ClaimedScoreMustMatchReplay()
        {
            var rep = new DuelReport { matchId = "m", seat = DuelSeat.A, winner = DuelSeat.A, reason = "SCORE" };
            rep.events.AddRange(Honest(8, 2));
            var st0 = new DuelStats();
            DuelReferee.Replay(rep.events, Lim, st0);
            rep.scoreA = st0.score[0]; rep.scoreB = st0.score[1];
            Assert.AreEqual(VerdictStatus.Confirmed, DuelReferee.JudgeSolo("m", rep, Lim, out _).status);

            rep.scoreA += 50;
            var v = DuelReferee.JudgeSolo("m", rep, Lim, out _);
            Assert.AreEqual(VerdictStatus.Rejected, v.status);
            Assert.AreEqual(DuelSeat.B, v.winner);

            rep.scoreA -= 50;
            rep.winner = DuelSeat.A;
            var lose = new DuelReport { matchId = "m", winner = DuelSeat.A, reason = "SCORE" };
            lose.events.AddRange(Honest(2, 8));
            var st = new DuelStats(); DuelReferee.Replay(lose.events, Lim, st);
            lose.scoreA = st.score[0]; lose.scoreB = st.score[1];
            Assert.AreEqual(VerdictStatus.Rejected, DuelReferee.JudgeSolo("m", lose, Lim, out _).status, "victoire annoncée contraire au journal");
        }

        [Test]
        public void LogHash_IsStableAndOrderSensitive()
        {
            var a = new DuelLog();
            var log = Honest(4, 4);
            foreach (var e in log) a.Add(e);
            Assert.AreEqual(DuelLog.Hash(log), a.Hash());
            log.Reverse();
            Assert.AreNotEqual(DuelLog.Hash(log), a.Hash());
        }
    }
}

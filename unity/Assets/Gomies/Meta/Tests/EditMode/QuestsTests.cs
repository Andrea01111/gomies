using System;
using Gomies.Core;
using NUnit.Framework;

namespace Gomies.Meta.Tests
{
    public class QuestsTests
    {
        const long T0 = 1_765_000_000_000L; // date fixe (ms)
        const long Day = 24L * 3600 * 1000;

        static Func<double> Rng(uint seed = 7)
        {
            uint s = seed;
            return () => { s = s * 1664525u + 1013904223u; return (s >> 8) / (double)(1 << 24); };
        }

        static PlayerProfile Fresh() => Quests.Refresh(Rules.NewProfile(T0, Rng()), T0, Rng());

        /// <summary>Profil avec exactement ces quêtes (ordre conservé).</summary>
        static PlayerProfile With(params string[] ids)
        {
            var p = Fresh();
            p.quests.list.Clear();
            foreach (var id in ids) p.quests.list.Add(new QuestProgress { id = id });
            return p;
        }

        static QuestProgress Q(PlayerProfile p, string id) => p.quests.list.Find(q => q.id == id);

        static MatchResult Match(bool win, int fusions = 0, int perfects = 0, int kills = 0, int best = -1) =>
            new MatchResult { win = win, scoreYou = 10, scoreAi = 5, stats = new MatchStats { fusions = fusions, perfects = perfects, kills = kills, best = best } };

        [Test]
        public void Refresh_DrawsThreeDistinctQuestsPerDay()
        {
            var p = Fresh();
            Assert.AreEqual(Rules.DayKey(T0), p.quests.day);
            Assert.AreEqual(Quests.PerDay, p.quests.list.Count);
            CollectionAssert.AllItemsAreUnique(p.quests.list.ConvertAll(q => q.id));
            foreach (var q in p.quests.list) Assert.IsNotNull(Quests.Def(q.id));

            // même jour : rien ne change (même instance)
            Assert.AreSame(p, Quests.Refresh(p, T0 + 1000, Rng(99)));
            // jour suivant : nouveau tirage, progression remise à zéro, profil d'entrée intact
            p.quests.list[0].progress = 1;
            var next = Quests.Refresh(p, T0 + Day, Rng(99));
            Assert.AreNotSame(p, next);
            Assert.AreEqual(Rules.DayKey(T0 + Day), next.quests.day);
            foreach (var q in next.quests.list) Assert.AreEqual(0, q.progress);
            Assert.AreEqual(1, p.quests.list[0].progress);
        }

        [Test]
        public void TrackMatch_IgnoresTraining()
        {
            var p = With("play3", "win2", "fuse15");
            var training = Match(true, fusions: 9);
            training.mode = GameMode.Training.Key();
            var after = Quests.TrackMatch(p, training, T0, Rng());
            Assert.AreEqual(0, Q(after, "play3").progress);
            Assert.AreEqual(0, Q(after, "win2").progress);
            Assert.AreEqual(0, Q(after, "fuse15").progress);

            var duel = Match(true, fusions: 9);
            duel.mode = GameMode.Duel.Key();
            Assert.AreEqual(1, Q(Quests.TrackMatch(p, duel, T0, Rng()), "play3").progress);
        }

        [Test]
        public void ReportMatch_ProgressesMatchQuests_Capped()
        {
            var p = With("play3", "win2", "fuse15");
            var res = ActionTable.Execute(p, MetaActions.ReportMatch, new ActionArgs { result = Match(true, fusions: 9) }, T0, Rng());
            Assert.IsTrue(res.Ok);
            Assert.AreEqual(1, Q(res.profile, "play3").progress);
            Assert.AreEqual(1, Q(res.profile, "win2").progress);
            Assert.AreEqual(9, Q(res.profile, "fuse15").progress);
            Assert.AreEqual(0, Q(p, "play3").progress, "le profil d'entrée n'est pas modifié");

            res = ActionTable.Execute(res.profile, MetaActions.ReportMatch, new ActionArgs { result = Match(false, fusions: 9) }, T0, Rng());
            Assert.AreEqual(2, Q(res.profile, "play3").progress);
            Assert.AreEqual(1, Q(res.profile, "win2").progress, "une défaite ne compte pas");
            Assert.AreEqual(15, Q(res.profile, "fuse15").progress, "plafonné à l'objectif");
        }

        [Test]
        public void ReachTier_CompletesOnlyFromTargetTier()
        {
            var p = With("tier", "perfect3", "kill5");
            var res = ActionTable.Execute(p, MetaActions.ReportMatch,
                new ActionArgs { result = Match(true, perfects: 2, kills: 7, best: Quests.ReachTierIndex - 1) }, T0, Rng());
            Assert.AreEqual(0, Q(res.profile, "tier").progress);
            Assert.AreEqual(2, Q(res.profile, "perfect3").progress);
            Assert.AreEqual(5, Q(res.profile, "kill5").progress);
            res = ActionTable.Execute(res.profile, MetaActions.ReportMatch,
                new ActionArgs { result = Match(false, best: Quests.ReachTierIndex) }, T0, Rng());
            Assert.IsTrue(Quests.IsComplete(Q(res.profile, "tier")));
        }

        [Test]
        public void UpgradeAndChests_ProgressTheirQuests()
        {
            var p = With("upgrade1", "chest2", "play3");
            p.Card("shield").count = 10;
            var res = ActionTable.Execute(p, MetaActions.UpgradeCard, new ActionArgs { cardId = "shield" }, T0, Rng());
            Assert.IsTrue(res.Ok, res.error);
            Assert.AreEqual(1, Q(res.profile, "upgrade1").progress);

            res = ActionTable.Execute(res.profile, MetaActions.ClaimFree, null, T0, Rng());
            Assert.IsTrue(res.Ok, res.error);
            res = ActionTable.Execute(res.profile, MetaActions.OpenChest, new ActionArgs { slot = 0, pay = true }, T0, Rng());
            Assert.IsTrue(res.Ok, res.error);
            Assert.AreEqual(2, Q(res.profile, "chest2").progress);
            Assert.AreEqual(0, Q(res.profile, "play3").progress);
        }

        [Test]
        public void FailedAction_DoesNotProgress()
        {
            var p = With("upgrade1", "chest2", "play3");
            var res = ActionTable.Execute(p, MetaActions.UpgradeCard, new ActionArgs { cardId = "shield" }, T0, Rng());
            Assert.IsFalse(res.Ok);
            Assert.AreEqual(0, Q(res.profile, "upgrade1").progress);
        }

        [Test]
        public void Claim_PaysRewards_OnceOnly_AndBonusOnLast()
        {
            var p = With("play3", "win2", "upgrade1");
            foreach (var q in p.quests.list) q.progress = Quests.Def(q.id).Target;
            int gold0 = p.gold, gems0 = p.gems;

            var res = ActionTable.Execute(p, MetaActions.ClaimQuest, new ActionArgs { questId = "play3" }, T0, Rng());
            Assert.IsTrue(res.Ok, res.error);
            Assert.AreEqual(gold0 + Quests.Def("play3").Gold, res.profile.gold);
            Assert.IsTrue(Q(res.profile, "play3").claimed);
            Assert.IsFalse(Q(p, "play3").claimed, "le profil d'entrée n'est pas modifié");

            var again = ActionTable.Execute(res.profile, MetaActions.ClaimQuest, new ActionArgs { questId = "play3" }, T0, Rng());
            Assert.IsFalse(again.Ok);

            res = ActionTable.Execute(res.profile, MetaActions.ClaimQuest, new ActionArgs { questId = "win2" }, T0, Rng());
            Assert.IsFalse(res.profile.quests.bonusClaimed);
            res = ActionTable.Execute(res.profile, MetaActions.ClaimQuest, new ActionArgs { questId = "upgrade1" }, T0, Rng());
            Assert.IsTrue(res.Ok, res.error);
            Assert.IsTrue(res.profile.quests.bonusClaimed);
            int expectedGems = gems0 + Quests.Def("play3").Gems + Quests.Def("win2").Gems + Quests.Def("upgrade1").Gems + Quests.BonusGems;
            Assert.GreaterOrEqual(res.profile.gems, expectedGems, "bonus versé (+ éventuelles gemmes de niveau)");
            Assert.AreEqual(0, Quests.Claimable(res.profile));
        }

        [Test]
        public void Claim_RefusesUnfinishedOrUnknown()
        {
            var p = With("play3", "win2", "upgrade1");
            Assert.IsFalse(ActionTable.Execute(p, MetaActions.ClaimQuest, new ActionArgs { questId = "play3" }, T0, Rng()).Ok);
            Assert.IsFalse(ActionTable.Execute(p, MetaActions.ClaimQuest, new ActionArgs { questId = "nope" }, T0, Rng()).Ok);
        }

        [Test]
        public void Clone_CopiesQuestsDeeply()
        {
            var p = With("play3");
            var c = p.Clone();
            c.quests.list[0].progress = 2;
            Assert.AreEqual(0, p.quests.list[0].progress);
        }
    }
}

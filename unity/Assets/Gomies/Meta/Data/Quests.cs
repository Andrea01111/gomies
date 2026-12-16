// QUÊTES DU JOUR : 3 objectifs tirés chaque jour (UTC) dans un catalogue,
// progressés par les actions de la méta (fin de partie, amélioration, coffres),
// réclamés contre de l'or / des gemmes / de l'XP. Bonus quand les 3 sont réclamées.
// Fonctions PURES comme Rules : ne modifient jamais le profil reçu (sauf Track,
// qui travaille sur le profil NEUF renvoyé par une règle).
using System;
using System.Collections.Generic;
using Gomies.Core;

namespace Gomies.Meta
{
    public enum QuestGoal { Play, Win, Fusions, Perfects, Kills, ReachTier, Upgrade, OpenChests }

    public sealed class QuestDef
    {
        public string Id; public QuestGoal Goal; public int Target; public string Title;
        public int Gold, Gems, Xp;
    }

    [Serializable]
    public sealed class QuestProgress
    {
        public string id;
        public int progress;
        public bool claimed;

        public QuestProgress Clone() => (QuestProgress)MemberwiseClone();
    }

    [Serializable]
    public sealed class QuestState
    {
        /// <summary>Jour UTC "yyyy-MM-dd" des quêtes, "" = jamais tirées.</summary>
        public string day = "";
        public List<QuestProgress> list = new List<QuestProgress>();
        public bool bonusClaimed;

        public QuestState Clone()
        {
            var s = new QuestState { day = day, bonusClaimed = bonusClaimed };
            foreach (var q in list) s.list.Add(q.Clone());
            return s;
        }
    }

    public static class Quests
    {
        public const int PerDay = 3;
        /// <summary>Bonus versé avec la dernière quête réclamée du jour.</summary>
        public const int BonusGems = 10;

        /// <summary>Palier visé par la quête ReachTier (0-based : 3 = Gomax).</summary>
        public const int ReachTierIndex = 3;

        public static readonly QuestDef[] Pool =
        {
            new QuestDef { Id = "play3",    Goal = QuestGoal.Play,       Target = 3,  Title = "Joue 3 duels",                  Gold = 40, Xp = 6 },
            new QuestDef { Id = "win2",     Goal = QuestGoal.Win,        Target = 2,  Title = "Gagne 2 duels",                 Gold = 60, Gems = 2, Xp = 8 },
            new QuestDef { Id = "fuse15",   Goal = QuestGoal.Fusions,    Target = 15, Title = "Réalise 15 fusions",            Gold = 50, Xp = 6 },
            new QuestDef { Id = "perfect3", Goal = QuestGoal.Perfects,   Target = 3,  Title = "Réussis 3 chutes parfaites",    Gems = 5, Xp = 6 },
            new QuestDef { Id = "kill5",    Goal = QuestGoal.Kills,      Target = 5,  Title = "Élimine 5 Gomies adverses",     Gold = 50, Xp = 6 },
            new QuestDef { Id = "tier",     Goal = QuestGoal.ReachTier,  Target = 1,  Title = "Crée un " + Tiers.Get(ReachTierIndex).Name + " en duel", Gems = 5, Xp = 8 },
            new QuestDef { Id = "upgrade1", Goal = QuestGoal.Upgrade,    Target = 1,  Title = "Améliore une carte",            Gold = 30, Xp = 10 },
            new QuestDef { Id = "chest2",   Goal = QuestGoal.OpenChests, Target = 2,  Title = "Ouvre 2 coffres",               Gold = 40, Xp = 6 },
        };

        public static QuestDef Def(string id)
        {
            foreach (var d in Pool) if (d.Id == id) return d;
            return null;
        }

        public static bool IsComplete(QuestProgress q)
        {
            var d = Def(q.id);
            return d != null && q.progress >= d.Target;
        }

        public static int Claimable(PlayerProfile p)
        {
            int n = 0;
            if (p?.quests == null) return 0;
            foreach (var q in p.quests.list) if (!q.claimed && IsComplete(q)) n++;
            return n;
        }

        public static int ClaimedCount(PlayerProfile p)
        {
            int n = 0;
            if (p?.quests == null) return 0;
            foreach (var q in p.quests.list) if (q.claimed) n++;
            return n;
        }

        /// <summary>Tire les quêtes du jour si le jour UTC a changé (sinon renvoie le profil tel quel).</summary>
        public static PlayerProfile Refresh(PlayerProfile profile, long now, Func<double> rng)
        {
            string day = Rules.DayKey(now);
            if (profile.quests != null && profile.quests.day == day && profile.quests.list.Count > 0) return profile;
            var p = profile.Clone();
            p.quests = new QuestState { day = day };
            var pool = new List<QuestDef>(Pool);
            for (int i = 0; i < PerDay && pool.Count > 0; i++)
            {
                int k = (int)Math.Floor(rng() * pool.Count);
                if (k >= pool.Count) k = pool.Count - 1;
                p.quests.list.Add(new QuestProgress { id = pool[k].Id });
                pool.RemoveAt(k);
            }
            return p;
        }

        /// <summary>
        /// Fait progresser les quêtes d'un objectif. `fresh` doit être un profil NEUF
        /// (celui renvoyé par une règle, jamais le profil d'entrée) : il peut être modifié sur place.
        /// </summary>
        public static PlayerProfile Bump(PlayerProfile fresh, QuestGoal goal, int amount, long now, Func<double> rng)
        {
            var p = Refresh(fresh, now, rng);
            if (amount <= 0) return p;
            foreach (var q in p.quests.list)
            {
                var d = Def(q.id);
                if (d == null || q.claimed || d.Goal != goal) continue;
                q.progress = d.Goal == QuestGoal.ReachTier ? d.Target : Math.Min(d.Target, q.progress + amount);
            }
            return p;
        }

        /// <summary>Progression apportée par une fin de partie.</summary>
        public static PlayerProfile TrackMatch(PlayerProfile fresh, MatchResult r, long now, Func<double> rng)
        {
            var p = Refresh(fresh, now, rng);
            // l'entraînement ne fait pas progresser les quêtes (comme les récompenses, Rules.ApplyMatch)
            if (r == null || GameModeUtil.Parse(r.mode) == GameMode.Training) return p;
            var s = r.stats ?? new MatchStats();
            p = Bump(p, QuestGoal.Play, 1, now, rng);
            p = Bump(p, QuestGoal.Win, r.win ? 1 : 0, now, rng);
            p = Bump(p, QuestGoal.Fusions, s.fusions, now, rng);
            p = Bump(p, QuestGoal.Perfects, s.perfects, now, rng);
            p = Bump(p, QuestGoal.Kills, s.kills, now, rng);
            p = Bump(p, QuestGoal.ReachTier, s.best >= ReachTierIndex ? 1 : 0, now, rng);
            return p;
        }

        /// <summary>Réclame la récompense d'une quête terminée (+ bonus si c'est la dernière du jour).</summary>
        public static RuleResult Claim(PlayerProfile profile, string questId, long now)
        {
            if (profile.quests == null) return RuleResult.Fail(profile, "Quête inconnue");
            int idx = profile.quests.list.FindIndex(q => q.id == questId);
            if (idx < 0) return RuleResult.Fail(profile, "Quête inconnue");
            var cur = profile.quests.list[idx];
            if (cur.claimed) return RuleResult.Fail(profile, "Déjà récupérée");
            if (!IsComplete(cur)) return RuleResult.Fail(profile, "Quête pas terminée");

            var d = Def(questId);
            var p = profile.Clone();
            var res = RuleResult.Of(p);
            p.quests.list[idx].claimed = true;
            var loot = new Loot { gold = d.Gold, gems = d.Gems };
            p.gold += d.Gold; p.gems += d.Gems;

            if (!p.quests.bonusClaimed && ClaimedCount(p) >= p.quests.list.Count)
            {
                p.quests.bonusClaimed = true;
                p.gems += BonusGems;
                loot.gems += BonusGems;
            }
            Rules.AddXp(p, d.Xp, res.events);
            p.updatedAt = now;
            res.loot = loot;
            return res;
        }
    }
}

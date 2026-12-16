// Actions de la méta (ActionArgs, MetaActions, ActionTable) : C# pur, partagées par
// l'adaptateur local, le serveur (server/) et le serveur simulé (Gomies.Online.Server).
// Déplacées de Meta/Runtime/ProfileAdapters.cs (même namespace, même API).
using System;
using Gomies.Core;

namespace Gomies.Meta
{
    /// <summary>
    /// Arguments d'une action méta. Mêmes noms que les futurs endpoints serveur
    /// (POST /me/actions/&lt;action&gt;) et que la table ACTIONS de store.js.
    /// </summary>
    [Serializable]
    public sealed class ActionArgs
    {
        public MatchResult result;   // reportMatch
        public int slot = -1;        // startUnlock, openChest
        public bool pay;             // openChest
        public string cardId;        // upgradeCard
        public string skinId;        // buySkin, equipSkin
        public int index = -1;       // buyDaily
        public string offerId;       // buyOffer
        public string name;          // rename
        public string questId;       // claimQuest
        public string referralCode;  // redeemReferral
        public int referralConfirmed; // claimReferral (nombre d'amis confirmés, donné par le backend de parrainage)
    }

    public static class MetaActions
    {
        public const string ReportMatch = "reportMatch";
        public const string StartUnlock = "startUnlock";
        public const string OpenChest = "openChest";
        public const string ClaimFree = "claimFree";
        public const string UpgradeCard = "upgradeCard";
        public const string BuySkin = "buySkin";
        public const string EquipSkin = "equipSkin";
        public const string BuyDaily = "buyDaily";
        public const string BuyOffer = "buyOffer";
        public const string Rename = "rename";
        public const string ClaimQuest = "claimQuest";
        public const string RedeemReferral = "redeemReferral";
        public const string ClaimReferral = "claimReferral";
        public const string ReferralQualified = "referralQualified";
    }

    /// <summary>Exécute une action sur un profil (partagé par l'adaptateur local et les tests).</summary>
    public static class ActionTable
    {
        public static RuleResult Execute(PlayerProfile p, string action, ActionArgs a, long now, Func<double> rng)
        {
            a ??= new ActionArgs();
            RuleResult res;
            switch (action)
            {
                case MetaActions.ReportMatch: res = Rules.ApplyMatch(p, a.result ?? new MatchResult(), now); break;
                case MetaActions.StartUnlock: res = Rules.StartUnlock(p, a.slot, now); break;
                case MetaActions.OpenChest:   res = Rules.OpenChest(p, a.slot, now, rng, a.pay); break;
                case MetaActions.ClaimFree:   res = Rules.ClaimFreeChest(p, now, rng); break;
                case MetaActions.UpgradeCard: res = Rules.UpgradeCard(p, a.cardId, now); break;
                case MetaActions.BuySkin:     res = Rules.BuySkin(p, a.skinId, now); break;
                case MetaActions.EquipSkin:   res = Rules.EquipSkin(p, a.skinId, now); break;
                case MetaActions.BuyDaily:    res = Rules.BuyDaily(p, a.index, now); break;
                case MetaActions.BuyOffer:    res = Rules.BuyOffer(p, a.offerId, now, rng); break;
                case MetaActions.Rename:      res = Rules.Rename(p, a.name, now); break;
                case MetaActions.ClaimQuest:  res = Quests.Claim(Quests.Refresh(p, now, rng), a.questId, now); break;
                case MetaActions.RedeemReferral:    res = Referrals.Redeem(p, a.referralCode, now, rng); break;
                case MetaActions.ClaimReferral:     res = Referrals.Claim(p, a.referralConfirmed, now, rng); break;
                case MetaActions.ReferralQualified: res = Referrals.MarkQualified(p, now); break;
                default: throw new ArgumentException("Action inconnue : " + action);
            }
            if (!res.Ok) return res;

            // quêtes du jour : progression apportée par l'action (res.profile est toujours une copie neuve)
            switch (action)
            {
                case MetaActions.ReportMatch: res.profile = Quests.TrackMatch(res.profile, a.result, now, rng); break;
                case MetaActions.UpgradeCard: res.profile = Quests.Bump(res.profile, QuestGoal.Upgrade, 1, now, rng); break;
                case MetaActions.OpenChest:
                case MetaActions.ClaimFree:   res.profile = Quests.Bump(res.profile, QuestGoal.OpenChests, 1, now, rng); break;
            }
            return res;
        }
    }
}

// Profil du joueur : même contenu que newProfile() de prototype/js/meta/rules.js,
// en classes [Serializable] compatibles JsonUtility (pas de dictionnaires, pas de null :
// coffre vide = type "", coffre verrouillé = unlockAt -1).
using System;
using System.Collections.Generic;

namespace Gomies.Meta
{
    [Serializable]
    public sealed class CardState
    {
        public string id;
        public int level = 1;
        public int count;

        public CardState Clone() => new CardState { id = id, level = level, count = count };
    }

    [Serializable]
    public sealed class ChestSlot
    {
        /// <summary>"" = emplacement vide.</summary>
        public string type = "";
        /// <summary>-1 = verrouillé (ouverture pas lancée), sinon date (ms Unix) de fin d'ouverture.</summary>
        public long unlockAt = -1;

        public bool IsEmpty => string.IsNullOrEmpty(type);
        public ChestSlot Clone() => new ChestSlot { type = type, unlockAt = unlockAt };
        public static ChestSlot Empty() => new ChestSlot();
    }

    [Serializable]
    public sealed class SkinState
    {
        public List<string> owned = new List<string>();
        public string color;
        public string acc;

        public SkinState Clone() => new SkinState { owned = new List<string>(owned), color = color, acc = acc };
    }

    [Serializable]
    public sealed class ShopOffer
    {
        public int i;
        public string cardId;
        public int qty;
        public int price;
        public bool bought;

        public ShopOffer Clone() => (ShopOffer)MemberwiseClone();
    }

    [Serializable]
    public sealed class ShopState
    {
        /// <summary>Jour UTC "yyyy-MM-dd" des offres, "" = jamais tirées.</summary>
        public string day = "";
        public List<ShopOffer> offers = new List<ShopOffer>();

        public ShopState Clone()
        {
            var s = new ShopState { day = day };
            foreach (var o in offers) s.offers.Add(o.Clone());
            return s;
        }
    }

    [Serializable]
    public sealed class ProfileStats
    {
        public int played, wins, losses, fusions, gomyssah, perfects, kills;
        public int bestTier = -1;

        public ProfileStats Clone() => (ProfileStats)MemberwiseClone();
    }

    [Serializable]
    public sealed class HistoryEntry
    {
        public long at;
        public bool win;
        public int scoreYou, scoreAi;
        public int trophies;
        public int best;

        public HistoryEntry Clone() => (HistoryEntry)MemberwiseClone();
    }

    [Serializable]
    public sealed class PlayerProfile
    {
        public int schema;
        public string id;
        public string name;
        public long createdAt, updatedAt;
        public int level = 1, xp;
        public int gold, gems;
        public int trophies, bestTrophies;
        public List<CardState> cards = new List<CardState>();
        public SkinState skins = new SkinState();
        public List<ChestSlot> chests = new List<ChestSlot>();
        public int chestCycle;
        public long freeChestAt;
        public ShopState shop = new ShopState();
        public ProfileStats stats = new ProfileStats();
        public List<HistoryEntry> history = new List<HistoryEntry>();
        /// <summary>Quêtes du jour (Quests.cs). Champ ajouté sans changer de schéma : absent = tirées au chargement.</summary>
        public QuestState quests = new QuestState();
        /// <summary>Parrainage (Referrals.cs). Champ ajouté sans changer de schéma : absent = état vide.</summary>
        public ReferralState referral = new ReferralState();

        public CardState Card(string cardId)
        {
            foreach (var c in cards) if (c.id == cardId) return c;
            return null;
        }

        public int CardLevel(string cardId) => Card(cardId)?.level ?? 1;

        public int Balance(Currency c) => c == Currency.Gems ? gems : gold;

        public void AddCurrency(Currency c, int amount)
        {
            if (c == Currency.Gems) gems += amount; else gold += amount;
        }

        /// <summary>Copie profonde (les règles ne modifient jamais le profil reçu).</summary>
        public PlayerProfile Clone()
        {
            var p = (PlayerProfile)MemberwiseClone();
            p.cards = new List<CardState>(cards.Count);
            foreach (var c in cards) p.cards.Add(c.Clone());
            p.skins = skins.Clone();
            p.chests = new List<ChestSlot>(chests.Count);
            foreach (var c in chests) p.chests.Add(c.Clone());
            p.shop = shop.Clone();
            p.stats = stats.Clone();
            p.history = new List<HistoryEntry>(history.Count);
            foreach (var h in history) p.history.Add(h.Clone());
            p.quests = (quests ?? new QuestState()).Clone();
            p.referral = (referral ?? new ReferralState()).Clone();
            return p;
        }
    }
}

using System.Collections.Generic;

namespace Gomies.Meta
{
    /// <summary>Contenu d'un coffre / d'un achat.</summary>
    public sealed class Loot
    {
        public int gold;
        public int gems;
        /// <summary>id de carte → nombre de copies (ordre de tirage conservé).</summary>
        public readonly List<KeyValuePair<string, int>> cards = new List<KeyValuePair<string, int>>();

        public void AddCards(string id, int n)
        {
            for (int i = 0; i < cards.Count; i++)
                if (cards[i].Key == id) { cards[i] = new KeyValuePair<string, int>(id, cards[i].Value + n); return; }
            cards.Add(new KeyValuePair<string, int>(id, n));
        }

        public int CardsOf(string id)
        {
            foreach (var kv in cards) if (kv.Key == id) return kv.Value;
            return 0;
        }

        public int TotalCards
        {
            get { int t = 0; foreach (var kv in cards) t += kv.Value; return t; }
        }
    }

    public enum MetaEventType { LevelUp, League, Record, SlotsFull }

    public sealed class MetaEvent
    {
        public MetaEventType type;
        public int level;            // LevelUp
        public int rewardGold;       // LevelUp
        public int rewardGems;       // LevelUp
        public LeagueDef league;     // League
        public int tier;             // Record
    }

    public sealed class MatchRewards
    {
        public int trophies, gold, xp, gems;
        /// <summary>Coffre gagné (null si aucun : défaite ou emplacements pleins).</summary>
        public string chest;
    }

    /// <summary>Résultat d'une règle : nouveau profil (ou l'ancien + error), et détails.</summary>
    public sealed class RuleResult
    {
        public PlayerProfile profile;
        public string error;
        /// <summary>Avertissement non bloquant (ex. sauvegarde impossible).</summary>
        public string warning;
        public Loot loot;
        public string chest;
        public MatchRewards rewards;
        public readonly List<MetaEvent> events = new List<MetaEvent>();

        public bool Ok => error == null;

        public static RuleResult Fail(PlayerProfile p, string error) => new RuleResult { profile = p, error = error };
        public static RuleResult Of(PlayerProfile p) => new RuleResult { profile = p };
    }
}

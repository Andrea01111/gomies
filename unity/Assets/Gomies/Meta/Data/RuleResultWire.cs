// ============================================================
// GOMIES — Forme réseau d'un RuleResult (réponses du serveur de profil).
// RuleResult n'est pas sérialisable tel quel (paires clé/valeur, listes
// en lecture seule, LeagueDef) : cette copie à plat l'est, avec les
// mêmes noms de champs pour JsonUtility (client) et System.Text.Json
// (serveur, IncludeFields). Pas de null côté JsonUtility : has* indique
// la présence d'un bloc. C# pur.
// ============================================================
using System;
using System.Collections.Generic;

namespace Gomies.Meta
{
    [Serializable]
    public sealed class LootWire
    {
        public int gold, gems;
        public List<string> cardIds = new List<string>();
        public List<int> cardCounts = new List<int>();
    }

    [Serializable]
    public sealed class MatchRewardsWire
    {
        public int trophies, gold, xp, gems;
        public string chest = "";
    }

    [Serializable]
    public sealed class MetaEventWire
    {
        public int type;
        public int level, rewardGold, rewardGems, tier;
        public string leagueId = "";
    }

    [Serializable]
    public sealed class RuleResultWire
    {
        public PlayerProfile profile;
        /// <summary>Refus métier (« Pas assez d'or ») ; "" = succès.</summary>
        public string error = "";
        public string warning = "";
        /// <summary>Révision du profil côté serveur (croît à chaque écriture).</summary>
        public long revision;
        /// <summary>Profil neuf, jamais joué : le client peut proposer d'importer sa partie invitée.</summary>
        public bool fresh;
        /// <summary>Le serveur n'a pas encore le verdict de cette partie : réessayer.</summary>
        public bool pending;
        public string chest = "";
        public bool hasLoot;
        public LootWire loot = new LootWire();
        public bool hasRewards;
        public MatchRewardsWire rewards = new MatchRewardsWire();
        public List<MetaEventWire> events = new List<MetaEventWire>();

        public bool Ok => string.IsNullOrEmpty(error);

        public static RuleResultWire From(RuleResult r, long revision = 0)
        {
            var w = new RuleResultWire
            {
                profile = r.profile, error = r.error ?? "", warning = r.warning ?? "", revision = revision, chest = r.chest ?? "",
            };
            if (r.loot != null)
            {
                w.hasLoot = true;
                w.loot.gold = r.loot.gold;
                w.loot.gems = r.loot.gems;
                foreach (var kv in r.loot.cards) { w.loot.cardIds.Add(kv.Key); w.loot.cardCounts.Add(kv.Value); }
            }
            if (r.rewards != null)
            {
                w.hasRewards = true;
                w.rewards = new MatchRewardsWire
                {
                    trophies = r.rewards.trophies, gold = r.rewards.gold, xp = r.rewards.xp, gems = r.rewards.gems, chest = r.rewards.chest ?? "",
                };
            }
            foreach (var e in r.events)
                w.events.Add(new MetaEventWire
                {
                    type = (int)e.type, level = e.level, rewardGold = e.rewardGold, rewardGems = e.rewardGems, tier = e.tier,
                    leagueId = e.league?.Id ?? "",
                });
            return w;
        }

        public RuleResult ToResult()
        {
            var r = new RuleResult
            {
                profile = profile,
                error = string.IsNullOrEmpty(error) ? null : error,
                warning = string.IsNullOrEmpty(warning) ? null : warning,
                chest = string.IsNullOrEmpty(chest) ? null : chest,
            };
            if (hasLoot && loot != null)
            {
                r.loot = new Loot { gold = loot.gold, gems = loot.gems };
                int n = Math.Min(loot.cardIds?.Count ?? 0, loot.cardCounts?.Count ?? 0);
                for (int i = 0; i < n; i++) r.loot.AddCards(loot.cardIds[i], loot.cardCounts[i]);
            }
            if (hasRewards && rewards != null)
                r.rewards = new MatchRewards
                {
                    trophies = rewards.trophies, gold = rewards.gold, xp = rewards.xp, gems = rewards.gems,
                    chest = string.IsNullOrEmpty(rewards.chest) ? null : rewards.chest,
                };
            if (events != null)
                foreach (var e in events)
                    r.events.Add(new MetaEvent
                    {
                        type = (MetaEventType)e.type, level = e.level, rewardGold = e.rewardGold, rewardGems = e.rewardGems, tier = e.tier,
                        league = string.IsNullOrEmpty(e.leagueId) ? null : Array.Find(Catalog.Leagues, l => l.Id == e.leagueId),
                    });
            return r;
        }
    }

    /// <summary>
    /// Reprise d'une partie invitée hors ligne par le serveur (une seule fois par compte) :
    /// le profil local n'est pas vérifiable, on le borne pour qu'un fichier trafiqué ne rapporte rien d'énorme.
    /// </summary>
    public static class ImportPolicy
    {
        public const int MaxTrophies = 1500;
        public const int MaxGold = 20000;
        public const int MaxGems = 500;
        public const int MaxLevel = Catalog.MaxAccountLevel;

        public static PlayerProfile Sanitize(PlayerProfile p, long now, Func<double> rng)
        {
            p = Rules.Migrate(p?.Clone());
            if (p == null) return null;
            p.trophies = Clamp(p.trophies, 0, MaxTrophies);
            p.bestTrophies = Clamp(Math.Max(p.bestTrophies, p.trophies), p.trophies, MaxTrophies);
            p.gold = Clamp(p.gold, 0, MaxGold);
            p.gems = Clamp(p.gems, 0, MaxGems);
            p.level = Clamp(p.level, 1, MaxLevel);
            p.xp = Math.Max(0, p.xp);
            foreach (var c in p.cards)
            {
                var def = Array.Find(Catalog.Cards, d => d.Id == c.id);
                int max = def != null ? Catalog.Rarities[def.Rarity].MaxLevel : 1;
                c.level = Clamp(c.level, 1, max);
                c.count = Clamp(c.count, 0, 5000);
            }
            // coffres en cours : minuteurs repartis de zéro côté serveur (pas d'ouverture instantanée importée)
            foreach (var c in p.chests) if (!c.IsEmpty) c.unlockAt = -1;
            p.updatedAt = now;
            return Rules.GrantLeagueUnlocks(Rules.RefreshShop(p, now, rng));
        }

        static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;
    }
}

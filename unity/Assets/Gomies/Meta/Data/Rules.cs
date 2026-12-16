// RÈGLES de la méta-progression : portage de prototype/js/meta/rules.js.
// Fonctions PURES : (profil, entrée, now, rng) → RuleResult. Elles ne touchent
// ni à l'UI ni au stockage et ne modifient jamais le profil reçu (copie), pour
// pouvoir tourner telles quelles côté serveur lors du duel en ligne.
//   now : date en millisecondes Unix (UTC).
//   rng : générateur uniforme [0, 1).
using System;
using System.Collections.Generic;
using Gomies.Core;

namespace Gomies.Meta
{
    public static class Rules
    {
        public const int SchemaVersion = 1;
        const double H = 3600.0 * 1000.0;

        static int RandInt(Func<double> rng, int a, int b) => a + (int)Math.Floor(rng() * (b - a + 1));

        public static long ChestDurationMs(string type) =>
            (long)Math.Round(Catalog.Chests[type].Hours * H * Catalog.DemoTimeScale);

        public static CardDef CardById(string id)
        {
            foreach (var c in Catalog.Cards) if (c.Id == id) return c;
            return null;
        }

        public static SkinDef SkinById(string id)
        {
            foreach (var s in Catalog.Skins) if (s.Id == id) return s;
            return null;
        }

        // ---------------- profil neuf ----------------
        public static PlayerProfile NewProfile(long now, Func<double> rng)
        {
            var p = new PlayerProfile
            {
                schema = SchemaVersion,
                id = "local-" + ToBase36(now) + "-" + ToBase36((long)Math.Floor(rng() * 1e9)),
                name = "Gomeur" + RandInt(rng, 100, 999),
                createdAt = now,
                updatedAt = now,
                level = 1, xp = 0,
                gold = Catalog.StarterGold, gems = Catalog.StarterGems,
                trophies = 0, bestTrophies = 0,
                chestCycle = 0,
                freeChestAt = now, // le 1er coffre gratuit est prêt
            };
            foreach (var c in Catalog.Cards) p.cards.Add(new CardState { id = c.Id, level = Catalog.StarterCardLevel, count = 0 });
            foreach (var s in Catalog.Skins) if (s.Price == 0 && s.Unlock == null) p.skins.owned.Add(s.Id);
            p.skins.color = Catalog.StarterColorSkin;
            p.skins.acc = Catalog.StarterAccSkin;
            p.chests.Add(new ChestSlot { type = "wood", unlockAt = -1 });
            for (int i = 1; i < Catalog.ChestSlots; i++) p.chests.Add(ChestSlot.Empty());
            return p;
        }

        /// <summary>Migration de schéma. Null = format inconnu (on repart d'un profil neuf).</summary>
        public static PlayerProfile Migrate(PlayerProfile p)
        {
            if (p == null || p.schema != SchemaVersion || string.IsNullOrEmpty(p.id)) return null;
            // nouvelles cartes ajoutées au catalogue → niveau 1
            foreach (var c in Catalog.Cards)
                if (p.Card(c.Id) == null) p.cards.Add(new CardState { id = c.Id, level = 1, count = 0 });
            while (p.chests.Count < Catalog.ChestSlots) p.chests.Add(ChestSlot.Empty());
            if (p.quests == null) p.quests = new QuestState(); // profils d'avant les quêtes
            if (p.referral == null) p.referral = new ReferralState(); // profils d'avant le parrainage
            return p;
        }

        // ---------------- dérivés ----------------
        public static LeagueDef LeagueFor(int trophies)
        {
            var l = Catalog.Leagues[0];
            foreach (var x in Catalog.Leagues) if (trophies >= x.Min) l = x;
            return l;
        }

        public static LeagueDef NextLeague(int trophies)
        {
            foreach (var x in Catalog.Leagues) if (x.Min > trophies) return x;
            return null;
        }

        /// <summary>Bonus EN PARTIE d'une carte : 1 + 6 % par niveau au-dessus de 1.</summary>
        public static float SpellMultiplier(int level) => 1f + Catalog.LevelBonus * (Math.Max(1, level) - 1);

        public sealed class UpgradeCost { public int cards, gold, xp; }

        /// <summary>Coût pour passer au niveau suivant ; null au niveau max.</summary>
        public static UpgradeCost UpgradeCostFor(CardDef card, int level)
        {
            if (level >= Catalog.Rarities[card.Rarity].MaxLevel) return null;
            return new UpgradeCost
            {
                cards = Math.Max(1, (int)Math.Ceiling(Catalog.UpgradeCards[level] * Catalog.RarityCardMult[card.Rarity])),
                gold = Catalog.UpgradeGold[level],
                xp = Catalog.UpgradeXp[level],
            };
        }

        public static int GemsToOpen(long msLeft) =>
            Math.Max(1, (int)Math.Ceiling(msLeft / (10.0 * 60 * 1000 * Catalog.DemoTimeScale)) * Catalog.GemsPer10Min);

        public enum ChestStateKind { Empty, Locked, Unlocking, Ready }

        public static ChestStateKind ChestState(ChestSlot slot, long now)
        {
            if (slot == null || slot.IsEmpty) return ChestStateKind.Empty;
            if (slot.unlockAt < 0) return ChestStateKind.Locked;
            return now >= slot.unlockAt ? ChestStateKind.Ready : ChestStateKind.Unlocking;
        }

        // ---------------- XP / niveau de compte ----------------
        internal static void AddXp(PlayerProfile p, int amount, List<MetaEvent> events)
        {
            p.xp += amount;
            while (p.level < Catalog.MaxAccountLevel && p.xp >= Catalog.XpForLevel(p.level))
            {
                p.xp -= Catalog.XpForLevel(p.level);
                p.level++;
                var r = Catalog.LevelUpReward(p.level);
                p.gold += r.gold; p.gems += r.gems;
                events.Add(new MetaEvent { type = MetaEventType.LevelUp, level = p.level, rewardGold = r.gold, rewardGems = r.gems });
            }
        }

        // ---------------- coffres ----------------
        /// <summary>Tire le contenu d'un coffre (or, gemmes, cartes réparties par rareté).</summary>
        public static Loot RollChest(string type, Func<double> rng)
        {
            var c = Catalog.Chests[type];
            var loot = new Loot { gold = RandInt(rng, c.GoldMin, c.GoldMax), gems = RandInt(rng, c.GemsMin, c.GemsMax) };

            int Qty(double n) => n >= 1 ? (int)Math.Round(n, MidpointRounding.AwayFromZero) : (rng() < n ? 1 : 0);

            void Give(Rarity r, int n)
            {
                var pool = new List<CardDef>();
                foreach (var cd in Catalog.Cards) if (cd.Rarity == r) pool.Add(cd);
                if (pool.Count == 0 || n <= 0) return;
                // 1 à 2 cartes différentes par rareté, comme une ouverture Clash
                int picks = pool.Count > 1 && n >= 4 ? 2 : 1;
                for (int i = pool.Count - 1; i > 0; i--) // mélange Fisher-Yates
                {
                    int j = (int)Math.Floor(rng() * (i + 1));
                    (pool[i], pool[j]) = (pool[j], pool[i]);
                }
                int left = n;
                for (int i = 0; i < picks; i++)
                {
                    int k = i == picks - 1 ? left : (int)Math.Ceiling(left * (0.45 + rng() * 0.3));
                    if (k > 0) loot.AddCards(pool[i].Id, k);
                    left -= k;
                }
            }

            int nEpic = Qty(c.Cards * (double)c.EpicP);
            int nRare = Qty(c.Cards * (double)c.RareP);
            Give(Rarity.Common, Math.Max(1, c.Cards - nEpic - nRare));
            Give(Rarity.Rare, nRare);
            Give(Rarity.Epic, nEpic);
            return loot;
        }

        static void ApplyLoot(PlayerProfile p, Loot loot)
        {
            p.gold += loot.gold; p.gems += loot.gems;
            foreach (var kv in loot.cards)
            {
                var c = p.Card(kv.Key);
                if (c != null) c.count += kv.Value;
            }
        }

        static bool ValidSlot(PlayerProfile p, int i) => i >= 0 && i < p.chests.Count;

        public static RuleResult StartUnlock(PlayerProfile profile, int i, long now)
        {
            if (!ValidSlot(profile, i) || profile.chests[i].IsEmpty || profile.chests[i].unlockAt >= 0)
                return RuleResult.Fail(profile, "Coffre indisponible");
            foreach (var c in profile.chests)
                if (!c.IsEmpty && c.unlockAt >= 0 && now < c.unlockAt)
                    return RuleResult.Fail(profile, "Un coffre est déjà en cours d’ouverture");
            var p = profile.Clone();
            p.chests[i].unlockAt = now + ChestDurationMs(p.chests[i].type);
            return RuleResult.Of(p);
        }

        public static RuleResult OpenChest(PlayerProfile profile, int i, long now, Func<double> rng, bool pay = false)
        {
            if (!ValidSlot(profile, i) || profile.chests[i].IsEmpty) return RuleResult.Fail(profile, "Emplacement vide");
            var p = profile.Clone();
            var s = p.chests[i];
            var state = ChestState(s, now);
            if (state != ChestStateKind.Ready)
            {
                if (!pay) return RuleResult.Fail(profile, "Pas encore prêt");
                long left = state == ChestStateKind.Locked ? ChestDurationMs(s.type) : s.unlockAt - now;
                int cost = GemsToOpen(left);
                if (p.gems < cost) return RuleResult.Fail(profile, "Pas assez de gemmes");
                p.gems -= cost;
            }
            var loot = RollChest(s.type, rng);
            ApplyLoot(p, loot);
            p.chests[i] = ChestSlot.Empty();
            p.updatedAt = now;
            return new RuleResult { profile = p, loot = loot, chest = s.type };
        }

        public static RuleResult ClaimFreeChest(PlayerProfile profile, long now, Func<double> rng)
        {
            if (now < profile.freeChestAt) return RuleResult.Fail(profile, "Pas encore prêt");
            var p = profile.Clone();
            var loot = RollChest("free", rng);
            ApplyLoot(p, loot);
            p.freeChestAt = now + (long)Math.Round(Catalog.FreeChestHours * H * Catalog.DemoTimeScale);
            p.updatedAt = now;
            return new RuleResult { profile = p, loot = loot, chest = "free" };
        }

        // ---------------- fin de partie ----------------
        // Modes (MatchResult.mode) : "ranked" = règles du prototype ; "duel" (amical contre l'IA) =
        // ni trophées ni coffre, or et XP divisés par DuelRewardFactor, records et stats comptés ;
        // "training" = rien n'est enregistré.
        public const int DuelRewardFactor = 2;

        public static RuleResult ApplyMatch(PlayerProfile profile, MatchResult result, long now)
        {
            if (result.mode == GameMode.Training.Key())
                return new RuleResult { profile = profile, rewards = new MatchRewards() };

            bool ranked = GameModeUtil.Parse(result.mode) == GameMode.Ranked;
            var p = profile.Clone();
            var s = result.stats ?? new MatchStats();
            var res = new RuleResult { profile = p };
            int best = s.best;

            int delta = !ranked ? 0 : result.win ? Catalog.TrophiesWin : Catalog.TrophiesLose;
            int floor = LeagueFor(p.trophies).Min; // pas de descente de ligue
            int oldTrophies = p.trophies;
            p.trophies = Math.Max(floor, p.trophies + delta);
            p.bestTrophies = Math.Max(p.bestTrophies, p.trophies);
            var oldLeague = LeagueFor(oldTrophies);
            var newLeague = LeagueFor(p.trophies);
            if (newLeague.Id != oldLeague.Id) res.events.Add(new MetaEvent { type = MetaEventType.League, league = newLeague });

            int gold = Math.Min(120, (result.win ? 25 : 8) + s.fusions + 2 * s.perfects + 3 * Math.Max(0, best));
            int xp = (result.win ? 12 : 5) + 2 * Math.Max(0, best);
            if (!ranked) { gold /= DuelRewardFactor; xp /= DuelRewardFactor; }
            p.gold += gold;

            // Capitaliser sur ses acquis : record de palier = gemmes bonus
            int recordGems = 0;
            if (best > p.stats.bestTier)
            {
                recordGems = 5 * Math.Max(1, best);
                p.gems += recordGems;
                res.events.Add(new MetaEvent { type = MetaEventType.Record, tier = best });
            }

            // coffre de victoire (si un emplacement est libre)
            string chest = null;
            if (result.win && ranked)
            {
                int free = p.chests.FindIndex(c => c.IsEmpty);
                if (free >= 0)
                {
                    chest = Catalog.ChestCycle[p.chestCycle % Catalog.ChestCycle.Length];
                    p.chests[free] = new ChestSlot { type = chest, unlockAt = -1 };
                    p.chestCycle++;
                }
                else res.events.Add(new MetaEvent { type = MetaEventType.SlotsFull });
            }

            var st = p.stats;
            st.played++;
            if (result.win) st.wins++; else st.losses++;
            st.fusions += s.fusions; st.perfects += s.perfects; st.kills += s.kills;
            if (result.reason == "GOMYSSAH" && result.win) st.gomyssah++;
            st.bestTier = Math.Max(st.bestTier, best);

            AddXp(p, xp, res.events);
            p.history.Insert(0, new HistoryEntry
            {
                at = now, win = result.win, scoreYou = result.scoreYou, scoreAi = result.scoreAi,
                trophies = p.trophies - oldTrophies, best = best,
            });
            if (p.history.Count > 10) p.history.RemoveRange(10, p.history.Count - 10);
            p.updatedAt = now;
            res.rewards = new MatchRewards { trophies = p.trophies - oldTrophies, gold = gold, xp = xp, gems = recordGems, chest = chest };
            return res;
        }

        // ---------------- cartes ----------------
        public static RuleResult UpgradeCard(PlayerProfile profile, string cardId, long now)
        {
            var card = CardById(cardId);
            if (card == null || profile.Card(cardId) == null) return RuleResult.Fail(profile, "Carte inconnue");
            var cost = UpgradeCostFor(card, profile.Card(cardId).level);
            if (cost == null) return RuleResult.Fail(profile, "Niveau max");
            if (profile.Card(cardId).count < cost.cards) return RuleResult.Fail(profile, "Pas assez de cartes");
            if (profile.gold < cost.gold) return RuleResult.Fail(profile, "Pas assez d’or");
            var p = profile.Clone();
            var c = p.Card(cardId);
            c.count -= cost.cards; p.gold -= cost.gold; c.level++;
            var res = RuleResult.Of(p);
            AddXp(p, cost.xp, res.events);
            p.updatedAt = now;
            return res;
        }

        // ---------------- cosmétiques ----------------
        public static RuleResult BuySkin(PlayerProfile profile, string skinId, long now)
        {
            var s = SkinById(skinId);
            if (s == null || s.Unlock != null) return RuleResult.Fail(profile, "Indisponible");
            if (profile.skins.owned.Contains(skinId)) return RuleResult.Fail(profile, "Déjà possédé");
            if (profile.Balance(s.Currency) < s.Price)
                return RuleResult.Fail(profile, s.Currency == Currency.Gems ? "Pas assez de gemmes" : "Pas assez d’or");
            var p = profile.Clone();
            p.AddCurrency(s.Currency, -s.Price);
            p.skins.owned.Add(skinId);
            p.updatedAt = now;
            return RuleResult.Of(p);
        }

        public static RuleResult EquipSkin(PlayerProfile profile, string skinId, long now)
        {
            var s = SkinById(skinId);
            if (s == null || !profile.skins.owned.Contains(skinId)) return RuleResult.Fail(profile, "Non possédé");
            var p = profile.Clone();
            if (s.Kind == SkinKind.Color) p.skins.color = skinId; else p.skins.acc = skinId;
            p.updatedAt = now;
            return RuleResult.Of(p);
        }

        /// <summary>Récompenses débloquées par la ligue (ex. couronne en Olympe).</summary>
        public static PlayerProfile GrantLeagueUnlocks(PlayerProfile profile)
        {
            if (LeagueFor(profile.bestTrophies).Id != "olympe" || profile.skins.owned.Contains("a-crown")) return profile;
            var p = profile.Clone();
            p.skins.owned.Add("a-crown");
            return p;
        }

        // ---------------- boutique ----------------
        public static string DayKey(long now) =>
            DateTimeOffset.FromUnixTimeMilliseconds(now).UtcDateTime.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        public static PlayerProfile RefreshShop(PlayerProfile profile, long now, Func<double> rng)
        {
            string day = DayKey(now);
            if (profile.shop.day == day) return profile;
            var p = profile.Clone();

            CardDef Pick(Rarity r)
            {
                var pool = new List<CardDef>();
                foreach (var c in Catalog.Cards) if (c.Rarity == r) pool.Add(c);
                return pool[(int)Math.Floor(rng() * pool.Count)];
            }

            var picks = new[] { Pick(Rarity.Common), Pick(Rarity.Common), Pick(Rarity.Rare), rng() < 0.5 ? Pick(Rarity.Epic) : Pick(Rarity.Rare) };
            p.shop = new ShopState { day = day };
            for (int i = 0; i < picks.Length; i++)
            {
                var c = picks[i];
                int qty = Catalog.DailyCardQty[c.Rarity];
                p.shop.offers.Add(new ShopOffer { i = i, cardId = c.Id, qty = qty, price = Catalog.DailyCardPrice[c.Rarity] * qty, bought = false });
            }
            // cadeau du jour
            p.shop.offers[0].price = 0;
            p.shop.offers[0].qty = 3;
            return p;
        }

        public static RuleResult BuyDaily(PlayerProfile profile, int i, long now)
        {
            if (i < 0 || i >= profile.shop.offers.Count || profile.shop.offers[i].bought) return RuleResult.Fail(profile, "Déjà acheté");
            if (profile.gold < profile.shop.offers[i].price) return RuleResult.Fail(profile, "Pas assez d’or");
            var p = profile.Clone();
            var o = p.shop.offers[i];
            p.gold -= o.price; o.bought = true;
            var c = p.Card(o.cardId);
            if (c != null) c.count += o.qty;
            p.updatedAt = now;
            var loot = new Loot();
            loot.AddCards(o.cardId, o.qty);
            return new RuleResult { profile = p, loot = loot };
        }

        public static RuleResult BuyOffer(PlayerProfile profile, string offerId, long now, Func<double> rng)
        {
            foreach (var g in Catalog.ShopGold)
            {
                if (g.Id != offerId) continue;
                if (profile.gems < g.Price) return RuleResult.Fail(profile, "Pas assez de gemmes");
                var p = profile.Clone();
                p.gems -= g.Price; p.gold += g.Qty; p.updatedAt = now;
                return new RuleResult { profile = p, loot = new Loot { gold = g.Qty } };
            }
            foreach (var c in Catalog.ShopChests)
            {
                if (c.Id != offerId) continue;
                if (profile.gems < c.Price) return RuleResult.Fail(profile, "Pas assez de gemmes");
                var p = profile.Clone();
                p.gems -= c.Price;
                var loot = RollChest(c.Chest, rng);
                ApplyLoot(p, loot); p.updatedAt = now;
                return new RuleResult { profile = p, loot = loot, chest = c.Chest };
            }
            foreach (var gm in Catalog.ShopGems)
            {
                if (gm.Id != offerId) continue;
                // ACHAT FICTIF : aucun paiement, démo uniquement
                var p = profile.Clone();
                p.gems += gm.Qty; p.updatedAt = now;
                return new RuleResult { profile = p, loot = new Loot { gems = gm.Qty } };
            }
            return RuleResult.Fail(profile, "Offre inconnue");
        }

        public static RuleResult Rename(PlayerProfile profile, string name, long now)
        {
            name = (name ?? "").Trim();
            if (name.Length > 16) name = name.Substring(0, 16);
            if (name.Length < 2) return RuleResult.Fail(profile, "Pseudo trop court");
            var p = profile.Clone();
            p.name = name; p.updatedAt = now;
            return RuleResult.Of(p);
        }

        static string ToBase36(long v)
        {
            const string digits = "0123456789abcdefghijklmnopqrstuvwxyz";
            if (v <= 0) return "0";
            var chars = new System.Text.StringBuilder();
            while (v > 0) { chars.Insert(0, digits[(int)(v % 36)]); v /= 36; }
            return chars.ToString();
        }
    }
}

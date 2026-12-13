using System;
using Gomies.Core;
using NUnit.Framework;
using UnityEngine;

namespace Gomies.Meta.Tests
{
    public class RulesTests
    {
        const long T0 = 1_765_000_000_000L; // date fixe (ms)

        // RNG déterministe (LCG) pour des tirages reproductibles
        static Func<double> Rng(uint seed = 42)
        {
            uint s = seed;
            return () => { s = s * 1664525u + 1013904223u; return (s >> 8) / (double)(1 << 24); };
        }

        static PlayerProfile Fresh() => Rules.NewProfile(T0, Rng());

        [Test]
        public void NewProfile_StarterValues()
        {
            var p = Fresh();
            Assert.AreEqual(Rules.SchemaVersion, p.schema);
            Assert.AreEqual(Catalog.StarterGold, p.gold);
            Assert.AreEqual(Catalog.StarterGems, p.gems);
            Assert.AreEqual(Catalog.Cards.Length, p.cards.Count);
            Assert.AreEqual(Catalog.ChestSlots, p.chests.Count);
            Assert.AreEqual("wood", p.chests[0].type);
            Assert.IsTrue(p.chests[1].IsEmpty);
            CollectionAssert.Contains(p.skins.owned, "c-gelee");
            CollectionAssert.DoesNotContain(p.skins.owned, "a-crown");
            StringAssert.StartsWith("local-", p.id);
        }

        [Test]
        public void SpellMultiplier_SixPercentPerLevel()
        {
            Assert.AreEqual(1f, Rules.SpellMultiplier(1), 1e-5);
            Assert.AreEqual(1.06f, Rules.SpellMultiplier(2), 1e-5);
            Assert.AreEqual(1.54f, Rules.SpellMultiplier(10), 1e-5);
            Assert.AreEqual(1f, Rules.SpellMultiplier(0), 1e-5);
        }

        [Test]
        public void League_Thresholds()
        {
            Assert.AreEqual("prairie", Rules.LeagueFor(0).Id);
            Assert.AreEqual("lagon", Rules.LeagueFor(200).Id);
            Assert.AreEqual("olympe", Rules.LeagueFor(5000).Id);
            Assert.AreEqual("chateau", Rules.NextLeague(250).Id);
            Assert.IsNull(Rules.NextLeague(1800));
        }

        [Test]
        public void ApplyMatch_Win_GivesTrophiesGoldChest_AndDoesNotMutateInput()
        {
            var p = Fresh();
            var r = Rules.ApplyMatch(p, new MatchResult { win = true, reason = "GOMYSSAH", stats = new MatchStats { fusions = 5, perfects = 2, best = 6 } }, T0 + 1);
            Assert.IsTrue(r.Ok);
            Assert.AreEqual(0, p.trophies, "le profil d'entrée ne doit pas changer");
            Assert.AreEqual(Catalog.TrophiesWin, r.profile.trophies);
            Assert.AreEqual(Math.Min(120, 25 + 5 + 4 + 18), r.rewards.gold);
            Assert.AreEqual("silver", r.rewards.chest);
            Assert.AreEqual(30, r.rewards.gems, "record de palier 6 → 5 × 6 gemmes");
            Assert.AreEqual(1, r.profile.stats.gomyssah);
            Assert.AreEqual(1, r.profile.history.Count);
        }

        [Test]
        public void ApplyMatch_Loss_NeverDropsBelowLeagueFloor()
        {
            var p = Fresh();
            p.trophies = 205; // ligue Lagon (200)
            var r = Rules.ApplyMatch(p, new MatchResult { win = false }, T0);
            Assert.AreEqual(200, r.profile.trophies);
            Assert.IsNull(r.rewards.chest);
        }

        [Test]
        public void ApplyMatch_SlotsFull_Event()
        {
            var p = Fresh();
            for (int i = 0; i < p.chests.Count; i++) p.chests[i] = new ChestSlot { type = "wood" };
            var r = Rules.ApplyMatch(p, new MatchResult { win = true }, T0);
            Assert.IsNull(r.rewards.chest);
            Assert.IsTrue(r.events.Exists(e => e.type == MetaEventType.SlotsFull));
        }

        [Test]
        public void Chest_UnlockThenOpen()
        {
            var p = Fresh();
            Assert.IsFalse(Rules.OpenChest(p, 0, T0, Rng()).Ok, "verrouillé, sans payer");
            var r = Rules.StartUnlock(p, 0, T0);
            Assert.IsTrue(r.Ok);
            Assert.IsFalse(Rules.StartUnlock(r.profile, 0, T0).Ok);
            long ready = r.profile.chests[0].unlockAt;
            Assert.AreEqual(T0 + Rules.ChestDurationMs("wood"), ready);
            Assert.AreEqual(Rules.ChestStateKind.Unlocking, Rules.ChestState(r.profile.chests[0], ready - 1));
            var o = Rules.OpenChest(r.profile, 0, ready, Rng());
            Assert.IsTrue(o.Ok);
            Assert.IsTrue(o.profile.chests[0].IsEmpty);
            Assert.AreEqual(Catalog.Chests["wood"].Cards, o.loot.TotalCards);
            Assert.AreEqual(p.gold + o.loot.gold, o.profile.gold);
        }

        [Test]
        public void Chest_PayWithGems()
        {
            var p = Fresh();
            var o = Rules.OpenChest(p, 0, T0, Rng(), pay: true);
            Assert.IsTrue(o.Ok);
            Assert.AreEqual(p.gems - Rules.GemsToOpen(Rules.ChestDurationMs("wood")) + o.loot.gems, o.profile.gems);
        }

        [Test]
        public void RollChest_CardCountMatchesCatalog([Values("free", "wood", "silver", "gold", "magic")] string type)
        {
            var rng = Rng(7);
            for (int i = 0; i < 20; i++)
            {
                var loot = Rules.RollChest(type, rng);
                var c = Catalog.Chests[type];
                Assert.That(loot.gold, Is.InRange(c.GoldMin, c.GoldMax));
                Assert.That(loot.gems, Is.InRange(c.GemsMin, c.GemsMax));
                Assert.That(loot.TotalCards, Is.GreaterThanOrEqualTo(1));
            }
        }

        [Test]
        public void UpgradeCard_ConsumesCardsAndGold()
        {
            var p = Fresh();
            p.Card("shield").count = 2;
            var r = Rules.UpgradeCard(p, "shield", T0);
            Assert.IsTrue(r.Ok, r.error);
            Assert.AreEqual(2, r.profile.CardLevel("shield"));
            Assert.AreEqual(0, r.profile.Card("shield").count);
            Assert.AreEqual(p.gold - Catalog.UpgradeGold[1], r.profile.gold);
            Assert.AreEqual("Pas assez de cartes", Rules.UpgradeCard(r.profile, "shield", T0).error);
        }

        [Test]
        public void Skins_BuyEquip_AndCrownUnlock()
        {
            var p = Fresh();
            p.gold = 1000;
            var b = Rules.BuySkin(p, "c-jaune", T0);
            Assert.IsTrue(b.Ok);
            Assert.AreEqual(700, b.profile.gold);
            Assert.AreEqual("Déjà possédé", Rules.BuySkin(b.profile, "c-jaune", T0).error);
            var e = Rules.EquipSkin(b.profile, "c-jaune", T0);
            Assert.AreEqual("c-jaune", e.profile.skins.color);
            Assert.AreEqual("Indisponible", Rules.BuySkin(p, "a-crown", T0).error);

            p.bestTrophies = 1800;
            CollectionAssert.Contains(Rules.GrantLeagueUnlocks(p).skins.owned, "a-crown");
        }

        [Test]
        public void Shop_RefreshOncePerDay_FirstOfferIsGift()
        {
            var p = Rules.RefreshShop(Fresh(), T0, Rng());
            Assert.AreEqual(4, p.shop.offers.Count);
            Assert.AreEqual(0, p.shop.offers[0].price);
            Assert.AreEqual(3, p.shop.offers[0].qty);
            Assert.AreSame(p, Rules.RefreshShop(p, T0 + 1000, Rng()), "même jour → inchangé");
            var b = Rules.BuyDaily(p, 0, T0);
            Assert.IsTrue(b.Ok);
            Assert.AreEqual("Déjà acheté", Rules.BuyDaily(b.profile, 0, T0).error);
        }

        [Test]
        public void LocalAdapter_PersistsAndRecoversCorruptProfile()
        {
            var storage = new MemoryProfileStorage();
            var a = new LocalProfileAdapter(storage, () => T0, Rng());
            a.Load().Wait();
            var r = a.Run(MetaActions.Rename, new ActionArgs { name = "Gomeur42" }).Result;
            Assert.IsTrue(r.Ok);

            var b = new LocalProfileAdapter(storage, () => T0, Rng());
            b.Load().Wait();
            Assert.AreEqual("Gomeur42", b.Profile.name);

            storage.Data = "{pas du json";
            var c = new LocalProfileAdapter(storage, () => T0, Rng());
            c.Load().Wait();
            Assert.AreEqual(Rules.SchemaVersion, c.Profile.schema);
        }

        [Test]
        public void MetaStore_SpellMultiplier_UsesCardLevelForYou_LeagueForAi()
        {
            var a = new LocalProfileAdapter(new MemoryProfileStorage(), () => T0, Rng());
            var store = new MetaStore(a);
            store.Init().Wait();
            store.Profile.Card("wave").level = 3;
            store.Profile.trophies = 1000; // Ciel Sucré : aiLevel 5
            Assert.AreEqual(Rules.SpellMultiplier(3), store.SpellMultiplier(Owner.You, "wave"), 1e-5);
            Assert.AreEqual(Rules.SpellMultiplier(5), store.SpellMultiplier(Owner.Ai, "wave"), 1e-5);
            store.Detach();
        }

        [Test]
        public void Profile_JsonRoundTrip()
        {
            var p = Rules.RefreshShop(Fresh(), T0, Rng());
            var back = JsonUtility.FromJson<PlayerProfile>(JsonUtility.ToJson(p));
            Assert.AreEqual(p.id, back.id);
            Assert.AreEqual(p.cards.Count, back.cards.Count);
            Assert.AreEqual(-1, back.chests[0].unlockAt);
            Assert.AreEqual(p.shop.offers[2].cardId, back.shop.offers[2].cardId);
        }
    }
}

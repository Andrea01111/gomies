using System;
using System.Collections.Generic;
using Gomies.Core;
using Gomies.Meta;
using NUnit.Framework;

namespace Gomies.Spells.Tests
{
    public class SpellBookTests
    {
        [Test]
        public void EveryCatalogCard_HasSpell_WithSameSlot_AndBoost()
        {
            Assert.AreEqual(Catalog.Cards.Length, SpellBook.All.Length);
            foreach (var card in Catalog.Cards)
            {
                var s = SpellBook.Get(card.Id);
                Assert.IsNotNull(s, card.Id);
                Assert.AreEqual(card.Slot, s.Slot, card.Id);
                var boosted = SpellStat.None;
                foreach (var key in card.Boost) boosted |= SpellBook.BoostKeys[key];
                Assert.AreEqual(boosted, s.Boosted, card.Id + " : Boosted doit refléter Catalog.Boost");
                Assert.AreSame(card, s.Card);
            }
        }

        [Test]
        public void Slots_AreUnique_AndContiguous()
        {
            var seen = new HashSet<int>();
            foreach (var s in SpellBook.All) Assert.IsTrue(seen.Add(s.Slot), "slot en double " + s.Slot);
            for (int i = 0; i < SpellBook.All.Length; i++) Assert.IsNotNull(SpellBook.AtSlot(i));
        }

        [Test]
        public void BaseValues_MatchPrototype()
        {
            Assert.AreEqual(3.5f, SpellBook.Get("shield").Duration);
            Assert.AreEqual(3.0f, SpellBook.Get("turbo").Duration);
            Assert.AreEqual(3.0f, SpellBook.Get("magnet").Duration);
            var w = SpellBook.Get("wave");
            Assert.AreEqual(12f, w.Damage);
            Assert.AreEqual(22f, w.Push);
            Assert.AreEqual(8.5f, w.Radius);
        }
    }

    public class BalanceTests
    {
        static readonly SpellBalance B = new SpellBalance();

        [Test]
        public void Costs_FitTheGauge_AndKeepPrototypeTempo()
        {
            float sum = 0f;
            foreach (var s in SpellBook.All)
            {
                Assert.That(s.Cost, Is.InRange(1, (int)B.EnergyMax), s.CardId);
                Assert.That(s.Cooldown, Is.GreaterThanOrEqualTo(0f), s.CardId);
                sum += s.Cost;
            }
            // prototype : 35 pour tous ; on garde une moyenne proche
            Assert.That(sum / SpellBook.All.Length, Is.InRange(30f, 40f));
        }

        [Test]
        public void EveryOpeningSpell_IsAffordable_AtStart()
        {
            Assert.That(B.EnergyStart, Is.GreaterThanOrEqualTo(SpellBook.CheapestCost));
            // la chute arrive en premier : ses deux sorts doivent être lançables d'entrée
            foreach (var s in SpellBook.All)
                if (s.Zone == SpellZone.Fall) Assert.That(B.EnergyStart, Is.GreaterThanOrEqualTo(s.Cost), s.CardId);
        }

        [Test]
        public void Wave_IsTheMostExpensive_AndCannotBeChained()
        {
            var w = SpellBook.Get("wave");
            foreach (var s in SpellBook.All) Assert.That(w.Cost, Is.GreaterThanOrEqualTo(s.Cost));
            // deux Ondes d'affilée à jauge pleine : séparées par la recharge
            Assert.That(w.Cooldown, Is.GreaterThanOrEqualTo(3f));
            // sans bonus, une Onde se recharge en moins de 15 s
            Assert.That(w.Cost / B.Regen, Is.LessThan(15f));
        }

        [Test]
        public void LevelBonus_IsCapped_AtMaxCardLevel()
        {
            Assert.AreEqual(1f + 0.06f * 9, B.MaxMultiplier, 1e-5f);
            var p = SpellParams.For(SpellBook.Get("shield"), 3f, B.MaxMultiplier);
            Assert.AreEqual(B.MaxMultiplier, p.Multiplier, 1e-5f);
        }
    }

    public class SpellParamsTests
    {
        [Test]
        public void Level1_GivesBaseValues()
        {
            var w = SpellBook.Get("wave");
            var p = SpellParams.For(w, Rules.SpellMultiplier(1));
            Assert.AreEqual(1f, p.Multiplier);
            Assert.AreEqual(w.Damage, p.Damage);
            Assert.AreEqual(w.Push, p.Push);
            Assert.AreEqual(w.Radius, p.Radius);
        }

        [Test]
        public void Level_BoostsOnlyBoostedStats()
        {
            var w = SpellBook.Get("wave");
            var p = SpellParams.For(w, Rules.SpellMultiplier(5)); // x1.24
            Assert.AreEqual(1.24f, p.Multiplier, 1e-5f);
            Assert.AreEqual(12f * 1.24f, p.Damage, 1e-4f);
            Assert.AreEqual(22f * 1.24f, p.Push, 1e-4f);
            Assert.AreEqual(8.5f, p.Radius, "le rayon n'est pas dans Catalog.Boost");
            var sh = SpellParams.For(SpellBook.Get("shield"), Rules.SpellMultiplier(5));
            Assert.AreEqual(3.5f * 1.24f, sh.Duration, 1e-4f);
            Assert.AreEqual(0f, sh.Damage);
        }

        [Test]
        public void InvalidMultiplier_FallsBackToOne()
        {
            var s = SpellBook.Get("turbo");
            Assert.AreEqual(1f, SpellParams.For(s, float.NaN).Multiplier);
            Assert.AreEqual(1f, SpellParams.For(s, 0.5f).Multiplier);
            Assert.Throws<ArgumentNullException>(() => SpellParams.For(null, 1f));
        }
    }

    public class EnergyMeterTests
    {
        [Test]
        public void StartsAtStart_AndClamps()
        {
            var e = new EnergyMeter(new SpellBalance());
            Assert.AreEqual(50f, e[Owner.You]);
            Assert.AreEqual(50f, e[Owner.Ai]);
            e.Add(Owner.You, 1000f);
            Assert.AreEqual(100f, e[Owner.You]);
            Assert.AreEqual(1f, e.Fill(Owner.You));
            e.Add(Owner.You, -1000f);
            Assert.AreEqual(0f, e[Owner.You]);
        }

        [Test]
        public void Regen_And_CatchupWhenBehind()
        {
            var b = new SpellBalance();
            var e = new EnergyMeter(b);
            e.Set(Owner.You, 0f); e.Set(Owner.Ai, 0f);
            e.Tick(1f, -1, -1);                     // égalité : recharge normale
            Assert.AreEqual(b.Regen, e[Owner.You], 1e-5f);
            Assert.AreEqual(b.Regen, e[Owner.Ai], 1e-5f);
            e.Set(Owner.You, 0f); e.Set(Owner.Ai, 0f);
            e.Tick(1f, 1, 3);                       // tu es en retard
            Assert.AreEqual(b.RegenCatchup, e[Owner.You], 1e-5f);
            Assert.AreEqual(b.Regen, e[Owner.Ai], 1e-5f);
            e.Set(Owner.You, 0f); e.Set(Owner.Ai, 0f);
            e.Tick(1f, 4, 2);                       // l'IA est en retard
            Assert.AreEqual(b.Regen, e[Owner.You], 1e-5f);
            Assert.AreEqual(b.RegenCatchup, e[Owner.Ai], 1e-5f);
        }

        [Test]
        public void TrySpend_FailsWithoutEnough()
        {
            var e = new EnergyMeter(new SpellBalance());
            Assert.IsFalse(e.TrySpend(Owner.You, 51f));
            Assert.AreEqual(50f, e[Owner.You]);
            Assert.IsTrue(e.TrySpend(Owner.You, 50f));
            Assert.AreEqual(0f, e[Owner.You]);
        }
    }

    public class SpellLoadoutTests
    {
        [Test]
        public void Build_SortsBySlot_AndUsesPerCardLevel()
        {
            var shuffled = new[] { SpellBook.All[3], SpellBook.All[0], SpellBook.All[2], SpellBook.All[1] };
            var levels = new Dictionary<string, int> { { "shield", 3 }, { "turbo", 1 }, { "magnet", 2 }, { "wave", 7 } };
            var lo = SpellLoadout.Build(shuffled, id => Rules.SpellMultiplier(levels[id]));
            for (int i = 0; i < lo.Count; i++) Assert.AreEqual(i, lo[i].Slot);
            Assert.AreEqual(1.12f, lo.Multiplier(0), 1e-5f);
            Assert.AreEqual(1f, lo.Multiplier(1), 1e-5f);
            Assert.AreEqual(1.36f, lo.Multiplier(lo.SlotOf("wave")), 1e-5f);
            Assert.AreEqual(-1, lo.SlotOf("inconnu"));
        }

        [Test]
        public void NullMultiplier_MeansLevelOne()
        {
            var lo = SpellLoadout.Build(SpellBook.All, null);
            for (int i = 0; i < lo.Count; i++) Assert.AreEqual(1f, lo.Multiplier(i));
        }
    }

    public class SpellCasterTests
    {
        sealed class FakeEffects : ISpellEffects
        {
            public bool Can = true, Ok = true;
            public readonly List<(Owner, string, SpellParams)> Applied = new List<(Owner, string, SpellParams)>();
            public bool CanApply(Owner owner, SpellDef spell) => Can;
            public bool Apply(Owner owner, SpellDef spell, SpellParams p)
            {
                if (Ok) Applied.Add((owner, spell.CardId, p));
                return Ok;
            }
        }

        static (SpellCaster c, FakeEffects fx) Running(int youLevel = 1, int aiLevel = 1)
        {
            var fx = new FakeEffects();
            var c = new SpellCaster(new SpellBalance(), fx);
            c.BeginMatch(SpellLoadout.AtLevel(youLevel, c.Balance), SpellLoadout.AtLevel(aiLevel, c.Balance));
            return (c, fx);
        }

        [Test]
        public void NothingBeforeMatch()
        {
            var c = new SpellCaster(new SpellBalance(), new FakeEffects());
            Assert.AreEqual(CastOutcome.NotRunning, c.TryCast(Owner.You, 0));
            c.Tick(10f, -1, -1);
            Assert.AreEqual(50f, c.Energy[Owner.You]);
            c.OnMerge(Owner.You);
            Assert.AreEqual(50f, c.Energy[Owner.You]);
        }

        [Test]
        public void Cast_SpendsCost_AppliesLevel_AndLocksSlot()
        {
            var (c, fx) = Running(youLevel: 6);
            SpellCastInfo? seen = null;
            c.Cast += i => seen = i;
            int slot = c.Loadout(Owner.You).SlotOf("shield");
            Assert.AreEqual(CastOutcome.Cast, c.TryCast(Owner.You, slot));
            Assert.AreEqual(50f - SpellBook.Get("shield").Cost, c.Energy[Owner.You], 1e-4f);
            Assert.AreEqual(3.5f * 1.30f, fx.Applied[0].Item3.Duration, 1e-4f);
            Assert.IsTrue(seen.HasValue);
            Assert.AreEqual("shield", seen.Value.Spell.CardId);

            Assert.AreEqual(CastOutcome.Cooldown, c.TryCast(Owner.You, slot));
            c.Tick(SpellBook.Get("shield").Cooldown + 0.01f, -1, -1);
            Assert.AreEqual(0f, c.CooldownLeft(Owner.You, slot));
        }

        [Test]
        public void NoEnergy_And_BadSlot()
        {
            var (c, _) = Running();
            c.Energy.Set(Owner.You, 10f);
            Assert.AreEqual(CastOutcome.NoEnergy, c.TryCast(Owner.You, 0));
            Assert.AreEqual(CastOutcome.BadSlot, c.TryCast(Owner.You, 9));
            Assert.AreEqual(CastOutcome.BadSlot, c.TryCast(Owner.You, "inconnu"));
        }

        [Test]
        public void NotApplicable_OrFailedEffect_SpendsNothing()
        {
            var (c, fx) = Running();
            fx.Can = false;
            Assert.AreEqual(CastOutcome.NotApplicable, c.Check(Owner.You, 0));
            Assert.AreEqual(CastOutcome.NotApplicable, c.TryCast(Owner.You, 0));
            fx.Can = true; fx.Ok = false;
            Assert.AreEqual(CastOutcome.NotApplicable, c.TryCast(Owner.You, 0));
            Assert.AreEqual(50f, c.Energy[Owner.You]);
            Assert.AreEqual(0f, c.CooldownLeft(Owner.You, 0));
        }

        [Test]
        public void NoEffectsBranched_IsNotApplicable()
        {
            var c = new SpellCaster(new SpellBalance());
            c.BeginMatch(SpellLoadout.AtLevel(1), SpellLoadout.AtLevel(1));
            Assert.AreEqual(CastOutcome.NotApplicable, c.TryCast(Owner.You, 0));
        }

        [Test]
        public void Ai_UsesItsOwnLevel_AndOwnEnergy()
        {
            var (c, fx) = Running(youLevel: 1, aiLevel: 7);
            Assert.AreEqual(CastOutcome.Cast, c.TryCast(Owner.Ai, "wave"));
            Assert.AreEqual(12f * 1.36f, fx.Applied[0].Item3.Damage, 1e-4f);
            Assert.AreEqual(50f, c.Energy[Owner.You]);
            Assert.AreEqual(5f, c.Energy[Owner.Ai], 1e-4f);
            Assert.AreEqual(0f, c.CooldownLeft(Owner.You, 3), "recharges séparées par camp");
        }

        [Test]
        public void Gains_FromMergePerfectPad()
        {
            var (c, _) = Running();
            c.Energy.Set(Owner.You, 0f);
            c.OnMerge(Owner.You);
            c.OnPerfectFall(Owner.You);
            c.OnPad(Owner.You);
            var b = c.Balance;
            Assert.AreEqual(b.FromMerge + b.FromPerfect + b.FromPad, c.Energy[Owner.You], 1e-4f);
        }

        [Test]
        public void BeginMatch_ResetsEnergyAndCooldowns()
        {
            var (c, _) = Running();
            c.TryCast(Owner.You, 0);
            c.EndMatch();
            Assert.AreEqual(CastOutcome.NotRunning, c.TryCast(Owner.You, 1));
            c.BeginMatch(SpellLoadout.AtLevel(1), SpellLoadout.AtLevel(1));
            Assert.AreEqual(50f, c.Energy[Owner.You]);
            Assert.AreEqual(0f, c.CooldownLeft(Owner.You, 0));
        }

        [Test]
        public void HigherCardLevel_OutlastsLevelOne()
        {
            // « capitaliser sur ses acquis » : même partie, carte niveau 9 contre niveau 1
            var (c, fx) = Running(youLevel: 9, aiLevel: 1);
            c.TryCast(Owner.You, "shield");
            c.TryCast(Owner.Ai, "shield");
            float you = fx.Applied[0].Item3.Duration, ai = fx.Applied[1].Item3.Duration;
            Assert.AreEqual(1.48f, you / ai, 1e-4f);
        }
    }

    public class SpellEffectsTests
    {
        [Test]
        public void Registry_RoutesByCardId_AndChecksCanApply()
        {
            bool can = false; int applied = 0;
            var fx = new SpellEffects().Register("magnet", _ => can, (_, __) => { applied++; return true; });
            var magnet = SpellBook.Get("magnet");
            Assert.IsFalse(fx.CanApply(Owner.You, SpellBook.Get("wave")), "carte non branchée");
            Assert.IsFalse(fx.Apply(Owner.You, magnet, default));
            can = true;
            Assert.IsTrue(fx.CanApply(Owner.You, magnet));
            Assert.IsTrue(fx.Apply(Owner.You, magnet, default));
            Assert.AreEqual(1, applied);
            Assert.Throws<ArgumentException>(() => fx.Register("", null, (_, __) => true));
        }
    }
}

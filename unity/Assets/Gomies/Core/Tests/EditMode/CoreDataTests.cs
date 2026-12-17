// Tests EditMode de Gomies.Core.Data (C# pur partagé par le client, le serveur et les bots) :
// chaîne des paliers, camps, modes de jeu, profils d'IA, couleurs des camps.
// Aussi exécutés hors éditeur par la CI (unity/tools/ci/ci.py tests).
using System;
using System.Linq;
using NUnit.Framework;

namespace Gomies.Core.Tests
{
    public class TiersTests
    {
        [Test]
        public void Chain_HasSevenTiers_EndingWithGomyssah()
        {
            Assert.AreEqual(7, Tiers.Count);
            Assert.AreEqual(6, Tiers.FinalTier);
            Assert.AreEqual("GOMYSSAH", Tiers.All[Tiers.FinalTier].Name);
            Assert.AreEqual(0, Tiers.DropTier);
            for (int i = 0; i < Tiers.Count; i++) Assert.AreEqual(i, Tiers.All[i].Index, "Index = position dans la chaîne");
        }

        [Test]
        public void Chain_GrowsAtEveryStep()
        {
            for (int i = 1; i < Tiers.Count; i++)
            {
                TierDef a = Tiers.All[i - 1], b = Tiers.All[i];
                Assert.Greater(b.R, a.R, $"rayon {a.Name} -> {b.Name}");
                Assert.Greater(b.Points, a.Points, $"points {a.Name} -> {b.Name}");
                if (i >= 2) Assert.Greater(b.Hp, a.Hp, $"PV {a.Name} -> {b.Name}");
            }
            Assert.AreEqual(0, Tiers.All[0].Points, "lâcher un P'tit Gom ne rapporte rien");
        }

        [Test]
        public void Attacks_StartAtTierTwo_AndGetStrongerAndFaster()
        {
            Assert.IsNull(Tiers.All[0].Attack);
            Assert.IsNull(Tiers.All[1].Attack);
            for (int i = 2; i < Tiers.Count; i++) Assert.IsNotNull(Tiers.All[i].Attack, Tiers.All[i].Name);
            for (int i = 3; i < Tiers.Count; i++)
            {
                TierAttack a = Tiers.All[i - 1].Attack.Value, b = Tiers.All[i].Attack.Value;
                Assert.Greater(b.Damage, a.Damage, "dégâts");
                Assert.Greater(b.Range, a.Range, "portée");
                Assert.Less(b.Cooldown, a.Cooldown, "recharge");
            }
        }

        [Test]
        public void Get_ClampsOutOfRange()
        {
            Assert.AreSame(Tiers.All[0], Tiers.Get(-5));
            Assert.AreSame(Tiers.All[Tiers.FinalTier], Tiers.Get(99));
            Assert.AreSame(Tiers.All[3], Tiers.Get(3));
        }

        [Test]
        public void HitRadius_IsVisualRadiusTimesHitR()
        {
            foreach (var t in Tiers.All) Assert.AreEqual(t.R * Tiers.HitR, t.HitRadius, 1e-6f);
            Assert.AreEqual(Tiers.Count, Tiers.Accessory.Length, "un accessoire (ou null) par palier");
        }
    }

    public class OwnerAndModeTests
    {
        [Test]
        public void Opponent_IsAnInvolution()
        {
            foreach (Owner o in Enum.GetValues(typeof(Owner)))
            {
                Assert.AreNotEqual(o, o.Opponent());
                Assert.AreEqual(o, o.Opponent().Opponent());
            }
            Assert.AreEqual(OwnerUtil.Count, Enum.GetValues(typeof(Owner)).Length);
            Assert.AreEqual("you", Owner.You.Key());
            Assert.AreEqual("ai", Owner.Ai.Key());
        }

        [Test]
        public void GameMode_KeyRoundTrips_UnknownIsRanked()
        {
            foreach (GameMode m in Enum.GetValues(typeof(GameMode))) Assert.AreEqual(m, GameModeUtil.Parse(m.Key()));
            Assert.AreEqual(GameMode.Ranked, GameModeUtil.Parse(null));
            Assert.AreEqual(GameMode.Ranked, GameModeUtil.Parse("n'importe quoi"));
        }

        [Test]
        public void MatchSetup_Defaults_AreARankedTimedMatchAgainstNormalAi()
        {
            var s = new MatchSetup();
            Assert.IsTrue(s.Ranked);
            Assert.IsTrue(s.Timed);
            Assert.AreEqual(AiDifficulty.Normal, s.ai.difficulty);
            Assert.IsNotNull(s.opponent);
            s.duration = 0f;
            Assert.IsFalse(s.Timed, "durée 0 = match sans chrono");
            s.mode = GameMode.Training;
            Assert.IsFalse(s.Ranked);
        }
    }

    public class AiProfileTests
    {
        static readonly AiDifficulty[] Ladder =
            { AiDifficulty.Mannequin, AiDifficulty.Facile, AiDifficulty.Normal, AiDifficulty.Difficile, AiDifficulty.Expert };

        [Test]
        public void Strength_GrowsWithDifficulty_MannequinIsZero()
        {
            Assert.AreEqual(0f, AiProfiles.For(AiDifficulty.Mannequin).Strength);
            for (int i = 1; i < Ladder.Length; i++)
                Assert.Greater(AiProfiles.For(Ladder[i]).Strength, AiProfiles.For(Ladder[i - 1]).Strength, Ladder[i].ToString());
            foreach (var d in Ladder) Assert.That(AiProfiles.For(d).Strength, Is.InRange(0f, 1f), d.ToString());
        }

        [Test]
        public void Profiles_AreConsistent()
        {
            foreach (var d in Ladder)
            {
                var p = AiProfiles.For(d);
                Assert.AreEqual(d, p.difficulty);
                Assert.LessOrEqual(p.landErrorMin, p.landErrorMax, d + " : erreur d'atterrissage min <= max");
                Assert.GreaterOrEqual(p.jumpDelay, 0f, d.ToString());
            }
            Assert.IsFalse(AiProfiles.For(AiDifficulty.Mannequin).active);
            Assert.AreSame(typeof(AiProfile), AiProfiles.For((AiDifficulty)200).GetType());
            Assert.AreEqual(AiDifficulty.Normal, AiProfiles.For((AiDifficulty)200).difficulty, "valeur inconnue = Normal");
        }

        [Test]
        public void For_ReturnsAFreshCopy()
        {
            var a = AiProfiles.For(AiDifficulty.Expert);
            a.skill = 0f;
            Assert.AreNotEqual(0f, AiProfiles.For(AiDifficulty.Expert).skill);
            var c = a.Clone();
            c.reaction = 42f;
            Assert.AreNotEqual(42f, a.reaction);
        }

        [Test]
        public void Lerp_HitsEndpoints_AndClampsT()
        {
            AiProfile a = AiProfiles.For(AiDifficulty.Facile), b = AiProfiles.For(AiDifficulty.Expert);
            Assert.AreEqual(a.skill, AiProfile.Lerp(a, b, 0f).skill, 1e-6f);
            Assert.AreEqual(b.skill, AiProfile.Lerp(a, b, 1f).skill, 1e-6f);
            Assert.AreEqual(a.reaction, AiProfile.Lerp(a, b, -3f).reaction, 1e-6f);
            Assert.AreEqual(b.reaction, AiProfile.Lerp(a, b, 7f).reaction, 1e-6f);
            Assert.AreEqual((a.pullAccel + b.pullAccel) / 2f, AiProfile.Lerp(a, b, 0.5f).pullAccel, 1e-5f);
        }

        [Test]
        public void AtRating_SpansFacileToExpert_Monotonically()
        {
            Assert.AreEqual(AiProfiles.For(AiDifficulty.Facile).skill, AiProfiles.AtRating(0f).skill, 1e-6f);
            Assert.AreEqual(AiProfiles.For(AiDifficulty.Expert).skill, AiProfiles.AtRating(1f).skill, 1e-6f);
            Assert.AreEqual(AiProfiles.AtRating(1f).skill, AiProfiles.AtRating(5f).skill, 1e-6f, "note bornée");
            float prev = -1f;
            for (int i = 0; i <= 30; i++)
            {
                float s = AiProfiles.AtRating(i / 30f).Strength;
                Assert.GreaterOrEqual(s, prev - 1e-5f, $"force à la note {i / 30f:0.00}");
                prev = s;
            }
        }
    }

    public class OwnerColorsTests
    {
        [Test]
        public void Camps_StayDistinct_InEveryColorVisionMode()
        {
            foreach (ColorVision v in Enum.GetValues(typeof(ColorVision)))
            {
                int you = OwnerColors.Main(Owner.You, v), ai = OwnerColors.Main(Owner.Ai, v);
                Assert.AreNotEqual(you, ai, v.ToString());
                Assert.AreNotEqual(you, OwnerColors.Deep(Owner.You, v), v + " : teinte foncée distincte");
                Assert.GreaterOrEqual(ColorVisionSim.DeltaE(you, ai, v), 20.0, v + " : camps distinguables");
            }
        }

        [Test]
        public void Simulation_KeepsGreyGrey_AndStaysInGamut()
        {
            foreach (ColorVision v in Enum.GetValues(typeof(ColorVision)))
            {
                Assert.AreEqual(0.0, ColorVisionSim.DeltaE(0x808080, 0x808080, v), 1e-9);
                var p = ColorVisionSim.Perceived(0x35E0FF, v);
                Assert.IsTrue(p.All(c => c >= 0.0 && c <= 1.0), v.ToString());
            }
            Assert.Greater(ColorVisionSim.DeltaE(0x000000, 0xFFFFFF, ColorVision.Normal), 99.0, "noir/blanc ≈ 100");
        }
    }
}

// Tests EditMode de la logique pure de la chute (RNG seedé, maths, plateau, réglages par défaut).
// Sans GameObject : aussi exécutés hors éditeur par la CI (unity/tools/ci/ci.py tests).
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Gomies.Fall.Tests
{
    public class FallLogicTests
    {
        FallConfig _cfg;

        [SetUp] public void SetUp() => _cfg = ScriptableObject.CreateInstance<FallConfig>();
        [TearDown] public void TearDown() => Object.DestroyImmediate(_cfg);

        [Test]
        public void SeededRng_SameSeedSameSequence_DifferentSeedDifferentSequence()
        {
            SeededRng a = new SeededRng(42), b = new SeededRng(42), c = new SeededRng(43);
            bool differs = false;
            for (int i = 0; i < 64; i++)
            {
                float x = a.Next();
                Assert.AreEqual(x, b.Next());
                differs |= x != c.Next();
            }
            Assert.IsTrue(differs);
            Assert.AreEqual(42u, a.Seed);
        }

        [Test]
        public void SeededRng_StaysInRange()
        {
            var r = new SeededRng(7);
            var ints = new HashSet<int>();
            for (int i = 0; i < 5000; i++)
            {
                float f = r.Next();
                Assert.That(f, Is.GreaterThanOrEqualTo(0f).And.LessThan(1f));
                Assert.That(r.Range(-3f, 5f), Is.InRange(-3f, 5f));
                int n = r.Int(2, 4);
                Assert.That(n, Is.InRange(2, 4), "Int(a, b) inclut b");
                ints.Add(n);
                Assert.That(r.Sign(), Is.EqualTo(1).Or.EqualTo(-1));
                Assert.That(r.Angle(), Is.InRange(0f, Mathf.PI * 2f));
            }
            CollectionAssert.AreEquivalent(new[] { 2, 3, 4 }, ints, "toutes les valeurs sont atteintes");
            Assert.IsFalse(r.Chance(0f));
            Assert.IsTrue(r.Chance(1f));
        }

        [Test]
        public void AngleDelta_IsShortestSignedTurn()
        {
            Assert.AreEqual(0.2f, FallMath.AngleDelta(0.1f, 0.3f), 1e-5f);
            Assert.AreEqual(-0.2f, FallMath.AngleDelta(0.3f, 0.1f), 1e-5f);
            Assert.AreEqual(0.2f, FallMath.AngleDelta(Mathf.PI * 2f - 0.1f, 0.1f), 1e-5f, "passe par 0");
            Assert.AreEqual(-0.2f, FallMath.AngleDelta(0.1f, -0.1f + Mathf.PI * 4f), 1e-4f, "plusieurs tours");
            for (float a = -10f; a < 10f; a += 0.37f)
                Assert.That(FallMath.AngleDelta(1f, a), Is.InRange(-Mathf.PI - 1e-4f, Mathf.PI + 1e-4f));
        }

        [Test]
        public void Damp_IsFramerateIndependent()
        {
            float one = FallMath.Damp(0f, 10f, 4f, 0.1f);
            float two = FallMath.Damp(FallMath.Damp(0f, 10f, 4f, 0.05f), 10f, 4f, 0.05f);
            Assert.AreEqual(one, two, 1e-4f, "deux demi-pas = un pas");
            Assert.AreEqual(0f, FallMath.Damp(0f, 10f, 4f, 0f));
            Assert.AreEqual(10f, FallMath.Damp(0f, 10f, 4f, 100f), 1e-4f);
        }

        [Test]
        public void Polar_AndYaw_FollowPrototypeConvention()
        {
            var p = FallMath.Polar(Mathf.PI / 2f, 3f, 7f);
            Assert.AreEqual(0f, p.x, 1e-5f);
            Assert.AreEqual(7f, p.y);
            Assert.AreEqual(3f, p.z, 1e-5f);
            Assert.AreEqual(5f, FallMath.Polar(1.234f, 5f).magnitude, 1e-4f);
            var fwd = FallMath.Yaw(Mathf.PI / 2f) * Vector3.forward;
            Assert.AreEqual(1f, fwd.x, 1e-5f, "lacet +90° : +Z vers +X");
            Assert.AreEqual(0f, fwd.z, 1e-5f);
        }

        [Test]
        public void DeckLayout_SlotsAreEvenlySpacedOnTheDeckCircle()
        {
            for (int n = 1; n <= 4; n++)
            {
                for (int i = 0; i < n; i++)
                {
                    var s = DeckLayout.Slot(i, n, _cfg);
                    Assert.AreEqual(_cfg.tube.deckSlotR, new Vector2(s.x, s.z).magnitude, 1e-4f);
                    var next = DeckLayout.Slot((i + 1) % n, n, _cfg);
                    if (n > 1) Assert.AreEqual(Mathf.PI * 2f / n, Mathf.Repeat(next.a - s.a, Mathf.PI * 2f), 1e-4f);
                }
                Assert.AreEqual(_cfg.tube.deckSlotR, DeckLayout.Slot(0, n, _cfg).z, 1e-4f, "joueur 0 côté caméra");
            }
            var pos = DeckLayout.Slot(1, 2, _cfg).Position(12f);
            Assert.AreEqual(12f, pos.y);
            Assert.AreEqual(DeckLayout.Slot(0, 0, _cfg).a, DeckLayout.Slot(0, 1, _cfg).a, 1e-6f, "n = 0 ne divise pas par zéro");
        }

        [Test]
        public void DefaultConfig_TubeGeometryIsCoherent()
        {
            var t = _cfg.tube;
            Assert.Less(t.exit, t.obstacleMinY, "la sortie est sous le plus bas obstacle");
            Assert.Less(t.obstacleMinY, t.top);
            Assert.Less(t.deckHoleR, t.deckSlotR, "les emplacements sont hors du trou central");
            Assert.Less(t.deckSlotR, t.deckR, "les emplacements tiennent sur le plateau");
            Assert.LessOrEqual(t.deckR, t.radius, "le plateau tient dans le verre");
            Assert.LessOrEqual(t.obstacleStep.x, t.obstacleStep.y);
            Assert.LessOrEqual(t.platformStep.x, t.platformStep.y);
            Assert.AreEqual(t.top + t.deckRise, _cfg.DeckY);
        }

        [Test]
        public void Hex_DecodesRgb()
        {
            var c = FallConfig.Hex(0xFF8000, 0.5f);
            Assert.AreEqual(1f, c.r, 1e-6f);
            Assert.AreEqual(128f / 255f, c.g, 1e-6f);
            Assert.AreEqual(0f, c.b, 1e-6f);
            Assert.AreEqual(0.5f, c.a);
            Assert.AreEqual(_cfg.youColor, _cfg.OwnerColor(0));
            Assert.AreEqual(_cfg.aiColor, _cfg.OwnerColor(1));
        }
    }
}

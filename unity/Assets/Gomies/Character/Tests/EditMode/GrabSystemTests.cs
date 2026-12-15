using Gomies.Core;
using NUnit.Framework;
using UnityEngine;

namespace Gomies.Character.Tests
{
    public class GrabSystemTests
    {
        sealed class FakeBody : IGrabBody
        {
            public Vector3 Pos;
            public Vector3 Position => Pos;
            public Vector3 Velocity { get; set; }
            public float Radius => 0.38f;
        }

        GrabTuning G;
        FallTuning F;
        GrabSystem S;
        FakeBody you, ai;

        [SetUp]
        public void SetUp()
        {
            G = new GrabTuning();
            F = new FallTuning();
            S = new GrabSystem(G, F, seed: 7) { AiControlled = new[] { false, false } };
            you = new FakeBody { Pos = new Vector3(0, 100, 0), Velocity = new Vector3(0, -27, 0) };
            ai = new FakeBody { Pos = new Vector3(2f, 100, 0), Velocity = new Vector3(0, -27, 0) };
            S.BindBody(Owner.You, you, null);
            S.BindBody(Owner.Ai, ai, null);
        }

        [Test]
        public void Status_ReflectsRangeAndBinding()
        {
            Assert.AreEqual(GrabStatus.Ready, S.Status(Owner.You));
            ai.Pos = new Vector3(10, 100, 0);
            Assert.AreEqual(GrabStatus.Idle, S.Status(Owner.You));
            S.Unbind(Owner.You);
            Assert.AreEqual(GrabStatus.Off, S.Status(Owner.You));
        }

        [Test]
        public void Press_Grabs_ThenDrop_WithCooldown()
        {
            Owner by = Owner.Ai, victim = Owner.Ai;
            S.Grabbed += (b, v) => { by = b; victim = v; };
            S.Press(Owner.You);
            Assert.AreEqual(Owner.You, by);
            Assert.AreEqual(Owner.Ai, victim);
            Assert.AreEqual(GrabStatus.Grab, S.Status(Owner.You));
            Assert.AreEqual(GrabStatus.Held, S.Status(Owner.Ai));
            Assert.IsTrue(S.FuseLocked(Owner.You) && S.FuseLocked(Owner.Ai));
            S.Press(Owner.You);   // lâcher
            Assert.AreEqual(GrabEnd.Drop, S.LastEnd);
            Assert.AreEqual(GrabStatus.Idle, S.Status(Owner.You), "recharge");
            Assert.IsTrue(S.FuseLocked(Owner.You), "courte immunité de fusion après la prise");
            for (int i = 0; i < (int)(G.cooldown * 120) + 2; i++) S.Tick(1f / 120f);
            Assert.AreEqual(GrabStatus.Ready, S.Status(Owner.You));
            Assert.IsFalse(S.FuseLocked(Owner.You));
        }

        [Test]
        public void Hold_LastsAtMostMaxTime_StruggleShortensIt()
        {
            S.Press(Owner.You);
            S.Press(Owner.Ai);    // la victime se débat
            S.Press(Owner.Ai);
            float t = 0f;
            while (S.Status(Owner.You) == GrabStatus.Grab && t < 10f)
            {
                S.Tick(1f / 120f);
                t += 1f / 120f;
                you.Pos += you.Velocity / 120f;
                ai.Pos += ai.Velocity / 120f;
            }
            Assert.AreEqual(GrabEnd.Time, S.LastEnd);
            Assert.AreEqual(G.maxTime - 2 * G.struggle, t, 0.05f);
        }

        [Test]
        public void Constraint_VictimFollowsCaptor_AndPairFallsSlower()
        {
            you.Velocity = new Vector3(6f, -27f, 0f);
            ai.Velocity = new Vector3(-3f, -27f, 0f);
            S.Press(Owner.You);
            S.Tick(1f / 120f);
            Assert.Greater(ai.Velocity.x, -3f, "la victime est entraînée vers le capteur");
            Assert.GreaterOrEqual(you.Velocity.y, -F.maxSpeed * G.slowFall - 1e-4f);
        }

        [Test]
        public void Unbind_DuringHold_ReleasesAsLost()
        {
            S.Press(Owner.You);
            S.Unbind(Owner.Ai);
            Assert.AreEqual(GrabEnd.Lost, S.LastEnd);
            Assert.AreEqual(GrabStatus.Idle, S.Status(Owner.You));
        }

        [Test]
        public void TornApart_BreaksTheHold()
        {
            S.Press(Owner.You);
            ai.Pos = new Vector3(50, 100, 0);
            S.Tick(1f / 120f);
            Assert.AreEqual(GrabEnd.Lost, S.LastEnd);
        }

        [Test]
        public void Ai_GrabsWhenInRange()
        {
            S.AiControlled = new[] { false, true };
            for (int i = 0; i < 1200 && S.Count == 0; i++) S.Tick(1f / 120f);
            Assert.AreEqual(1, S.Count);
            Assert.AreEqual(GrabStatus.Held, S.Status(Owner.You));
        }
    }
}

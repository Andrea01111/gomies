using NUnit.Framework;
using UnityEngine;

namespace Gomies.Character.Tests
{
    public class FallGesturesTests
    {
        ControlsTuning C;
        FallGestures G;

        [SetUp]
        public void SetUp()
        {
            C = new ControlsTuning();
            G = new FallGestures(C);
        }

        [Test]
        public void ShortStillTap_IsJump()
        {
            G.Down(1, new Vector2(100, 100), 0f);
            Assert.AreEqual(GestureAction.Jump, G.Up(1, 0.1f));
        }

        [Test]
        public void TwoQuickTaps_AreDive()
        {
            G.Down(1, Vector2.zero, 0f);
            Assert.AreEqual(GestureAction.Jump, G.Up(1, 0.05f));
            G.Down(2, Vector2.zero, 0.2f);
            Assert.AreEqual(GestureAction.Dive, G.Up(2, 0.25f));
            // un troisième tap repart sur un saut
            G.Down(3, Vector2.zero, 0.4f);
            Assert.AreEqual(GestureAction.Jump, G.Up(3, 0.45f));
        }

        [Test]
        public void LongPress_IsNotATap_ButMovesForward()
        {
            G.Down(1, Vector2.zero, 0f);
            Assert.AreEqual(0f, G.ForwardTouch(0.1f));
            Assert.AreEqual(1f, G.ForwardTouch(C.holdToGo + 0.01f));
            Assert.AreEqual(GestureAction.None, G.Up(1, C.tapMax + 0.1f));
        }

        [Test]
        public void HorizontalSlideRight_TurnsRight_HeadingIncreases()
        {
            G.Down(1, Vector2.zero, 0f);
            G.Move(1, new Vector2(20, 0));     // dépasse le seuil : verrouillé 'h'
            G.Move(1, new Vector2(60, 0));
            Assert.AreEqual(60 * C.turnPerPx, G.Heading, 1e-5f);
            Assert.AreEqual(0f, G.CamPitch);
            Assert.AreEqual(1f, G.ForwardTouch(0.01f), "un slide horizontal fait avancer");
            Assert.AreEqual(GestureAction.None, G.Up(1, 0.1f));
        }

        [Test]
        public void VerticalSlide_OnlyTiltsCamera_DownIsPositive()
        {
            G.Down(1, new Vector2(0, 500), 0f);
            G.Move(1, new Vector2(2, 470));    // doigt vers le BAS (y Unity décroît)
            Assert.AreEqual(0f, G.Heading);
            Assert.Greater(G.CamPitch, 0f);
            G.Move(1, new Vector2(2, -2000));
            Assert.AreEqual(C.pitchMax, G.CamPitch, 1e-6f);
            Assert.AreEqual(0f, G.ForwardTouch(5f), "un slide vertical ne fait pas avancer");
        }

        [Test]
        public void AxisLock_VerticalThenHorizontal_NeverTurns()
        {
            G.Down(1, Vector2.zero, 0f);
            G.Move(1, new Vector2(0, -30));
            G.Move(1, new Vector2(200, -30));
            Assert.AreEqual(0f, G.Heading);
        }

        [Test]
        public void Resolve_HeadingZero_GoesTowardMinusZ()
        {
            Vector2 s = G.Resolve(0f, 1f, 0.016f, 0f);
            Assert.AreEqual(0f, s.x, 1e-5f);
            Assert.AreEqual(-C.forward, s.y, 1e-5f);
        }

        [Test]
        public void Resolve_KeyRight_IncreasesHeading_AndStrafesTowardMinusX()
        {
            G.Resolve(1f, 0f, 0.5f, 0f);
            Assert.AreEqual(C.keyTurnSpeed * 0.5f, G.Heading, 1e-5f);
            Vector2 s = G.Resolve(0f, 1f, 0f, 0f);
            Assert.Less(s.x, 0f, "cap à droite (caméra en +Z) = vers -X en Unity");
        }

        [Test]
        public void Heading_StaysWrapped()
        {
            for (int i = 0; i < 50; i++) G.Resolve(1f, 0f, 0.2f, 0f);
            Assert.LessOrEqual(Mathf.Abs(G.Heading), Mathf.PI + 1e-4f);
        }

        [Test]
        public void Reset_ClearsEverything()
        {
            G.Down(1, Vector2.zero, 0f);
            G.Move(1, new Vector2(100, 0));
            G.Reset();
            Assert.AreEqual(0f, G.Heading);
            Assert.AreEqual(0, G.ActiveCount);
        }
    }
}

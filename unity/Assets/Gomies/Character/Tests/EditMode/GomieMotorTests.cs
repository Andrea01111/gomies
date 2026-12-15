using NUnit.Framework;
using UnityEngine;

namespace Gomies.Character.Tests
{
    public class GomieMotorTests
    {
        FallTuning T;

        [SetUp]
        public void SetUp() => T = new FallTuning();

        // intégration d'une rotation par une vitesse angulaire monde (sans API native)
        static Quaternion Integrate(Quaternion q, Vector3 w, float dt)
        {
            var wq = new Quaternion(w.x, w.y, w.z, 0f);
            var d = wq * q;
            q = new Quaternion(q.x + 0.5f * dt * d.x, q.y + 0.5f * dt * d.y, q.z + 0.5f * dt * d.z, q.w + 0.5f * dt * d.w);
            float n = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            return new Quaternion(q.x / n, q.y / n, q.z / n, q.w / n);
        }

        static Quaternion AxisAngle(Vector3 axis, float rad)
        {
            axis = axis.normalized;
            float s = Mathf.Sin(rad * 0.5f);
            return new Quaternion(axis.x * s, axis.y * s, axis.z * s, Mathf.Cos(rad * 0.5f));
        }

        static float Tilt(Quaternion q) => Mathf.Acos(Mathf.Clamp((q * Vector3.up).y, -1f, 1f));

        [Test]
        public void Steer_ConvergesToInputTimesSteerSpeed()
        {
            var v = new Vector3(0, -20, 0);
            for (int i = 0; i < 240; i++) v = GomieMotor.Steer(v, new Vector2(1f, -0.5f), 1f / 120f, T);
            Assert.AreEqual(T.steerSpeed, v.x, 0.01f);
            Assert.AreEqual(-0.5f * T.steerSpeed, v.z, 0.01f);
            Assert.AreEqual(-20f, v.y, "la vitesse verticale n'est pas pilotée");
        }

        [Test]
        public void StandUp_RightsATiltedBody()
        {
            var q = AxisAngle(new Vector3(1, 0, 0.3f), 1.2f);
            var w = Vector3.zero;
            float dt = 1f / 120f;
            for (int i = 0; i < 360; i++)   // 3 s
            {
                w = GomieMotor.StandUp(q, w, 0f, false, dt, T);
                q = Integrate(q, w, dt);
            }
            Assert.Less(Tilt(q) * Mathf.Rad2Deg, 3f);
        }

        [Test]
        public void StandUp_AlignsFaceWithHeading()
        {
            float heading = 1.0f;
            var q = Quaternion.identity;
            var w = Vector3.zero;
            float dt = 1f / 120f;
            for (int i = 0; i < 360; i++)
            {
                w = GomieMotor.StandUp(q, w, heading, false, dt, T);
                q = Integrate(q, w, dt);
            }
            Vector3 face = q * Vector3.forward;
            Vector3 want = GomieMotor.Forward(heading);
            Assert.Greater(Vector3.Dot(face, want), 0.995f, $"face {face} / voulu {want}");
        }

        [Test]
        public void StandUp_FreeDuringHitStun_DoesNotForceYaw()
        {
            var w = GomieMotor.StandUp(Quaternion.identity, new Vector3(0, 2f, 0), 2f, true, 1f / 120f, T);
            Assert.AreEqual(2f, w.y, 1e-5f);
        }

        [Test]
        public void StandUp_CapsSpin()
        {
            var w = GomieMotor.StandUp(Quaternion.identity, new Vector3(30, 0, 30), 0f, true, 1f / 120f, T);
            Assert.LessOrEqual(w.magnitude, T.maxSpin + 1e-4f);
        }

        [Test]
        public void Flip_RollsAroundNormalCrossTangent()
        {
            // tombe en glissant vers +X, touche une surface dont la normale est +Y
            var vel = new Vector3(5f, -10f, 0f);
            var w = GomieMotor.Flip(vel, Vector3.zero, Vector3.up, 1f, 0.5f, T);
            Assert.Greater(w.magnitude, 0.5f);
            // axe ∝ n × v_t = Y × X = -Z
            Assert.Less(w.z, 0f);
            Assert.AreEqual(0f, w.x, 1e-4f);
        }

        [Test]
        public void Flip_FrontalHit_UsesSmallHorizontalTilt()
        {
            var w = GomieMotor.Flip(new Vector3(0, 0, -6f), Vector3.zero, new Vector3(0, 0, 1f), 1f, 0f, T);
            Assert.AreEqual(T.hitSpin * 0.45f * 0.85f, w.magnitude, 1e-3f);
            Assert.AreEqual(0f, w.y, 1e-5f);
        }

        [Test]
        public void Jump_And_Dive_Velocities()
        {
            Assert.AreEqual(T.jumpVy * 0.88f, GomieMotor.Jump(Vector3.zero, 0f, T).y, 1e-4f);
            Assert.AreEqual(T.jumpVy * 1.16f, GomieMotor.Jump(Vector3.zero, 1f, T).y, 1e-4f);
            Assert.AreEqual(-T.diveSpeed * 0.85f, GomieMotor.Dive(new Vector3(1, 3, 1), T).y, 1e-4f);
        }

        [Test]
        public void ClampFall_UsesDiveThenTurboThenCruise()
        {
            var v = new Vector3(0, -100f, 0);
            Assert.AreEqual(-T.maxSpeed, GomieMotor.ClampFall(v, false, false, T).y);
            Assert.AreEqual(-T.turboSpeed, GomieMotor.ClampFall(v, false, true, T).y);
            Assert.AreEqual(-T.diveSpeed, GomieMotor.ClampFall(v, true, true, T).y);
            Assert.AreEqual(5f, GomieMotor.ClampFall(new Vector3(0, 5f, 0), false, false, T).y);
        }

        [Test]
        public void Walk_KeepsDirection_AndJumpsAtTheEdge()
        {
            var p = new WalkPlatform(new Vector3(0, 10, 0), 4f, 4f, 10.3f);
            var dir = new Vector2(1, 0);
            var v = new Vector3(0, -3, 0);
            Assert.IsTrue(GomieMotor.Walk(ref v, new Vector3(0, 10.4f, 0), p, Vector2.zero, ref dir, T, out bool jump));
            Assert.IsFalse(jump);
            Assert.AreEqual(T.walkSpeed, v.x, 1e-5f);
            Assert.AreEqual(-3f, v.y, "ne remonte jamais");
            GomieMotor.Walk(ref v, new Vector3(3.5f, 10.4f, 0), p, new Vector2(0, 1), ref dir, T, out jump);
            Assert.IsTrue(jump);
            Assert.AreEqual(new Vector2(0, 1), dir);
            Assert.IsFalse(GomieMotor.Walk(ref v, new Vector3(0, 8f, 0), p, Vector2.zero, ref dir, T, out _), "tombé dessous");
        }

        [Test]
        public void ImpactStrength_IsClamped()
        {
            Assert.AreEqual(0.45f, GomieMotor.ImpactStrength(0f));
            Assert.AreEqual(1f, GomieMotor.ImpactStrength(14f), 1e-5f);
            Assert.AreEqual(1.5f, GomieMotor.ImpactStrength(100f));
        }

        [Test]
        public void HeadingFromVelocity_RoundTripsWithForward()
        {
            for (float h = -3f; h < 3f; h += 0.5f)
                Assert.AreEqual(0f, GomieMotor.AngleDelta(h, GomieMotor.HeadingFromVelocity(GomieMotor.Forward(h))), 1e-4f);
        }
    }
}

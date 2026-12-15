using NUnit.Framework;
using Gomies.Core;
using UnityEngine;

namespace Gomies.Character.Tests
{
    public class JellySpringTests
    {
        [Test]
        public void Kick_SquashesThenSettlesBackToOne()
        {
            var j = new JellySpring(new JellyTuning());
            j.SquashKick(1f);
            float min = 1f;
            for (int i = 0; i < 30; i++) { j.Step(1f / 60f); min = Mathf.Min(min, j.ScaleY); }
            Assert.Less(min, 0.85f, "le choc écrase visiblement");
            for (int i = 0; i < 600; i++) j.Step(1f / 60f);
            Assert.AreEqual(1f, j.ScaleY, 0.01f);
            Assert.AreEqual(0f, j.ShaderWobble, 0.005f);
        }

        [Test]
        public void HugeKick_IsSaturated_AndVolumeIsPreserved()
        {
            var t = new JellyTuning();
            var j = new JellySpring(t);
            j.SquashKick(50f);
            for (int i = 0; i < 120; i++)
            {
                j.Step(1f / 60f);
                Assert.GreaterOrEqual(j.ScaleY, t.min);
                Assert.LessOrEqual(j.ScaleY, t.max);
                Assert.AreEqual(1f, j.ScaleXZ * j.ScaleXZ * j.ScaleY, 1e-4f);
            }
        }

        [Test]
        public void Stretch_ElongatesImmediately()
        {
            var j = new JellySpring(new JellyTuning());
            j.Stretch(0.5f);
            Assert.Greater(j.ScaleY, 1.2f);
        }
    }

    public class GltfSpaceTests
    {
        static Quaternion Axis(Vector3 a, float r) =>
            new Quaternion(a.x * Mathf.Sin(r / 2), a.y * Mathf.Sin(r / 2), a.z * Mathf.Sin(r / 2), Mathf.Cos(r / 2));

        [Test]
        public void EulerXYZ_IsXThenYThenZComposition()
        {
            float x = 0.3f, y = -0.7f, z = 1.1f;
            Quaternion expect = Axis(Vector3.right, x) * Axis(Vector3.up, y) * Axis(Vector3.forward, z);
            Quaternion q = GltfSpace.EulerXYZ(x, y, z);
            Assert.AreEqual(1f, Mathf.Abs(Quaternion.Dot(expect, q)), 1e-5f);
        }

        [Test]
        public void Mirror_PreservesRotationOfMirroredVectors()
        {
            // M(q · v) == ToUnity(q) · M(v), M = miroir en X (conversion glTFast)
            Quaternion q = GltfSpace.EulerXYZ(0.4f, 0.9f, -0.6f);
            var v = new Vector3(0.2f, -0.5f, 0.8f);
            Vector3 a = GltfSpace.ToUnity(q * v);
            Vector3 b = GltfSpace.ToUnity(q) * GltfSpace.ToUnity(v);
            Assert.Less((a - b).magnitude, 1e-5f);
        }

        [Test]
        public void RotationZ_RecoversArmRestAngle()
        {
            // ArmL de gomie.glb : quaternion (0, 0, 0.0799, 0.9968) ≈ 0.16 rad
            var glb = new Quaternion(0f, 0f, 0.07991469f, 0.99680173f);
            float z = GltfSpace.RotationZ(GltfSpace.FromUnity(GltfSpace.ToUnity(glb)));
            Assert.AreEqual(0.16f, z, 1e-3f);
        }
    }

    public class GomiePoseTests
    {
        static GomieAnimState Fall(float speed01, bool dive = false) =>
            new GomieAnimState { Mode = GomieAnimMode.Fall, Speed01 = speed01, Dive = dive, Rotation = Quaternion.identity };

        [Test]
        public void FreeFall_RaisesArms_DiveTucksThem()
        {
            var p = new GomiePose();
            for (int i = 0; i < 120; i++) p.Step(1f / 60f, Fall(0f), Vector2.zero, 0f, 0.9f, float.NaN, false);
            // bras droit (index 2, sx = +1) : rotation.z = base + raise ≈ 0.95
            Assert.AreEqual(0.95f, p.Limbs[2].Euler.z, 0.08f);
            Assert.AreEqual(-0.95f, p.Limbs[0].Euler.z, 0.08f);
            for (int i = 0; i < 120; i++) p.Step(1f / 60f, Fall(1f, true), Vector2.zero, 0f, 0.9f, float.NaN, false);
            Assert.Less(p.Limbs[2].Euler.z, -0.4f, "plongeon : bras collés le long du corps");
            Assert.AreEqual(0.55f, p.LeanPitch, 0.05f, "plongeon : corps penché en avant");
        }

        [Test]
        public void Walking_StrideFollowsDistance_AndLegsSwing()
        {
            var p = new GomiePose();
            var s = GomieAnimState.Arena(new Vector3(0, 0, 3f), Quaternion.identity);
            float minX = 9f, maxX = -9f;
            for (int i = 0; i < 180; i++)
            {
                p.Step(1f / 60f, s, new Vector2(0f, 3f), 3f, 0.9f, float.NaN, false);
                minX = Mathf.Min(minX, p.Limbs[1].Euler.x);
                maxX = Mathf.Max(maxX, p.Limbs[1].Euler.x);
            }
            Assert.Greater(maxX - minX, 0.6f, "la jambe balance en marchant");
            Assert.Greater(p.LeanPitch, 0.05f, "penche vers l'avant en avançant");
        }

        [Test]
        public void Reach_ExtendsArmsForward_NoNaN()
        {
            var p = new GomiePose();
            for (int i = 0; i < 60; i++) p.Step(1f / 60f, Fall(0.5f), Vector2.zero, 0f, 0.9f, 0.4f, true);
            foreach (var l in p.Limbs)
            {
                Assert.IsFalse(float.IsNaN(l.Euler.x + l.Euler.y + l.Euler.z));
            }
            // bras droit : rotation.y = -sx·fwd + reach·yaw·0.8, fwd ≈ 1.45 → négatif marqué
            Assert.Less(p.Limbs[2].Euler.y, -0.5f);
        }
    }
}

using System.Collections;
using Gomies.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Gomies.Character.Tests
{
    /// <summary>Physique réelle (PhysX) : gravité -30, pas 1/120 comme le jeu.</summary>
    public class GomieCharacterPlayTests
    {
        Vector3 _g; float _fixed;
        GameObject _root;

        [SetUp]
        public void SetUp()
        {
            _g = Physics.gravity; _fixed = Time.fixedDeltaTime;
            Physics.gravity = new Vector3(0, -30f, 0);
            Time.fixedDeltaTime = 1f / 120f;
            _root = new GameObject("TestRoot");
        }

        [TearDown]
        public void TearDown()
        {
            Object.Destroy(_root);
            Physics.gravity = _g; Time.fixedDeltaTime = _fixed;
        }

        GomieCharacter NewGomie(Vector3 pos, bool autoStep = true)
        {
            var t = GomieTuning.Default;
            var c = GomieCharacter.Spawn(Owner.You, pos, GomieBodyFactory.PhysicalRadius(0, t), t.body.massDrop,
                                         t.fall.angularDamping, t, _root.transform);
            c.autoStep = autoStep;
            return c;
        }

        static IEnumerator Fixed(int n)
        {
            for (int i = 0; i < n; i++) yield return new WaitForFixedUpdate();
        }

        [UnityTest]
        public IEnumerator Body_HasTwoSpheres_AndJellyMaterial()
        {
            var c = NewGomie(new Vector3(0, 50, 0));
            yield return null;
            var cols = c.GetComponents<SphereCollider>();
            Assert.AreEqual(2, cols.Length);
            Assert.AreEqual(c.Radius * 0.7f, cols[0].radius, 1e-5f);
            Assert.AreEqual(Layers.Gomie, c.gameObject.layer);
            Assert.AreEqual(0.42f, cols[0].sharedMaterial.bounciness, 1e-4f);
        }

        [UnityTest]
        public IEnumerator FallSpeed_IsCapped()
        {
            var c = NewGomie(new Vector3(0, 500, 0));
            yield return Fixed(240);
            Assert.AreEqual(-GomieTuning.Default.fall.maxSpeed, c.Body.linearVelocity.y, 0.6f);
        }

        [UnityTest]
        public IEnumerator TiltedGomie_StandsBackUp_AndFacesHeading()
        {
            var c = NewGomie(new Vector3(0, 500, 0));
            c.Heading = 1.2f;
            c.Body.rotation = Quaternion.Euler(70f, 0f, 30f);
            yield return Fixed(480);
            Vector3 up = c.Body.rotation * Vector3.up;
            Assert.Greater(up.y, 0.99f, "debout");
            Vector3 face = c.Body.rotation * Vector3.forward;
            Assert.Greater(Vector3.Dot(face, GomieMotor.Forward(1.2f)), 0.98f, "face au cap");
        }

        [UnityTest]
        public IEnumerator Jump_And_Dive_RespectCooldowns()
        {
            var c = NewGomie(new Vector3(0, 500, 0));
            yield return Fixed(2);
            Assert.IsTrue(c.Jump(0f, false));
            Assert.Greater(c.Body.linearVelocity.y, 9f);
            Assert.IsFalse(c.Jump(0f, false), "recharge du saut");
            c.Dive();
            Assert.Less(c.Body.linearVelocity.y, -40f);
            Assert.IsTrue(c.Diving);
            yield return Fixed(120);
            Assert.IsFalse(c.Diving);
            Assert.IsFalse(c.DiveReady);
        }

        [UnityTest]
        public IEnumerator LandingOnACube_RaisesHit_WithUpwardNormal()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.SetParent(_root.transform);
            floor.transform.localScale = new Vector3(20, 1, 20);
            var c = NewGomie(new Vector3(0, 6, 0));
            float impact = -1f; Vector3 normal = Vector3.zero; Collider other = null;
            c.Hit += (o, i, n) => { if (other == null) { other = o; impact = i; normal = n; } };
            for (int i = 0; i < 240 && other == null; i++) yield return new WaitForFixedUpdate();
            Assert.AreSame(floor.GetComponent<Collider>(), other);
            Assert.Greater(impact, 10f);
            Assert.Greater(normal.y, 0.9f);
        }

        [UnityTest]
        public IEnumerator Steer_MovesTowardInput()
        {
            var c = NewGomie(new Vector3(0, 500, 0));
            for (int i = 0; i < 120; i++)
            {
                c.SetSteer(new Vector3(1f, 0f, 0f), Time.fixedDeltaTime);
                yield return new WaitForFixedUpdate();
            }
            Assert.Greater(c.Body.linearVelocity.x, 12f);
        }

        [UnityTest]
        public IEnumerator View_WithoutModelLibrary_UsesFallback_AndTicks()
        {
            var v = GomieView.Create(Owner.Ai, 3, 2, _root.transform);
            Assert.IsNotNull(v.Root);
            Assert.AreEqual(Palette.Candy[2], v.Candy);
            v.SquashKick(1f);
            v.SetHp(0.4f);
            v.SetShield(true);
            v.SetReach(new Vector3(1, 0, 0));
            for (int i = 0; i < 120; i++)
            {
                v.Tick(1f / 60f, GomieAnimState.Arena(new Vector3(1, 0, 2), Quaternion.identity));
                yield return null;
            }
            Assert.AreEqual(1f, v.Jelly.ScaleY, 0.05f);
            v.Dispose();
            yield return null;
            Assert.IsTrue(v == null);
        }

        [UnityTest]
        public IEnumerator View_ChildOfTumblingBody_KeepsRingsFlat_AndSpinsWithBody()
        {
            var c = NewGomie(new Vector3(0, 300, 0), autoStep: false);
            var v = GomieView.Create(Owner.You, 0, 0, c.transform);
            c.Body.angularVelocity = new Vector3(4f, 1f, 3f);
            for (int i = 0; i < 30; i++)
            {
                yield return new WaitForFixedUpdate();
                v.Tick(Time.fixedDeltaTime, c.FallAnimState());
            }
            yield return null;   // LateUpdate
            Assert.Greater(Quaternion.Dot(v.Root.rotation, Quaternion.identity) * Quaternion.Dot(v.Root.rotation, Quaternion.identity), 0.9999f);
            Assert.Less(Vector3.Distance(v.Root.position, c.transform.position), 1e-3f);
            Assert.Less(Quaternion.Angle(v.Root.GetChild(0).rotation, c.transform.rotation), 0.5f);
        }

        [UnityTest]
        public IEnumerator Services_AreRegistered()
        {
            yield return null;
            Assert.IsTrue(Services.TryGet<IGomieViewFactory>(out _));
            Assert.IsTrue(Services.TryGet<IFallMotorFactory>(out var f));
            Assert.IsTrue(Services.TryGet<IGrabService>(out _));
            var m = f.Create(Owner.Ai, new Vector3(0, 80, 0), 0.38f, 4f, 2.4f);
            Assert.IsNotNull(m.Body);
            Object.Destroy(m.Body.gameObject);
        }
    }
}

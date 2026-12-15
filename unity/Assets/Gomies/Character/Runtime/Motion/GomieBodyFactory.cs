// ============================================================
// GOMIES — Corps physique d'un Gomie (phys.js gomieBody).
// Composé de 2 sphères (capsule crédible, bornes ±r), rotation
// LIBRE (pas de contraintes), matériau « gelée dense ».
// r = rayon PHYSIQUE (Tiers.R × hitR) ; l'échelle visuelle reste Tiers.R.
// ============================================================
using Gomies.Core;
using UnityEngine;

namespace Gomies.Character
{
    public static class GomieBodyFactory
    {
        static PhysicsMaterial _jelly;

        /// <summary>Matériau partagé (Rapier moyenne les paires : Average ici aussi).</summary>
        public static PhysicsMaterial JellyMaterial(BodyTuning t)
        {
            if (_jelly != null) return _jelly;
            _jelly = new PhysicsMaterial("GomieJelly")
            {
                dynamicFriction = t.friction,
                staticFriction = t.friction,
                bounciness = t.restitution,
                frictionCombine = PhysicsMaterialCombine.Average,
                bounceCombine = PhysicsMaterialCombine.Average,
            };
            return _jelly;
        }

        /// <summary>
        /// Ajoute Rigidbody + 2 SphereCollider à <paramref name="host"/> (centrés à ±0.3 r, rayon 0.7 r).
        /// </summary>
        public static Rigidbody Create(GameObject host, float r, float mass, float angularDamping,
                                       GomieTuning tuning = null, float linearDamping = 0f)
        {
            tuning = tuning != null ? tuning : GomieTuning.Default;
            host.layer = Layers.Gomie;
            var rb = host.GetComponent<Rigidbody>();
            if (rb == null) rb = host.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.linearDamping = linearDamping;
            rb.angularDamping = angularDamping;
            rb.useGravity = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            // chute jusqu'à 58 u/s pour un rayon ~0.4 : continu obligatoire
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.maxAngularVelocity = tuning.fall.maxSpin * 1.5f;
            rb.sleepThreshold = 0f;   // setCanSleep(false)

            var mat = JellyMaterial(tuning.body);
            foreach (var old in host.GetComponents<SphereCollider>()) Object.Destroy(old);
            for (int i = 0; i < 2; i++)
            {
                var c = host.AddComponent<SphereCollider>();
                c.radius = r * 0.7f;
                c.center = new Vector3(0f, i == 0 ? r * 0.3f : -r * 0.3f, 0f);
                c.sharedMaterial = mat;
            }
            return rb;
        }

        /// <summary>Rayon physique d'un palier.</summary>
        public static float PhysicalRadius(int tier, GomieTuning tuning = null)
        {
            tuning = tuning != null ? tuning : GomieTuning.Default;
            return Tiers.Get(tier).R * tuning.body.hitR;
        }
    }
}

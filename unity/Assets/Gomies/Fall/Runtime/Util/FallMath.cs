using UnityEngine;

namespace Gomies.Fall
{
    public static class FallMath
    {
        /// <summary>Lissage exponentiel indépendant du framerate (utils.js damp).</summary>
        public static float Damp(float a, float b, float lambda, float dt) =>
            Mathf.Lerp(a, b, 1f - Mathf.Exp(-lambda * dt));

        /// <summary>Distance angulaire signée la plus courte, en radians.</summary>
        public static float AngleDelta(float from, float to)
        {
            float d = (to - from) % (Mathf.PI * 2f);
            if (d > Mathf.PI) d -= Mathf.PI * 2f;
            if (d < -Mathf.PI) d += Mathf.PI * 2f;
            return d;
        }

        /// <summary>Point du cercle horizontal (convention du prototype : x = cos a, z = sin a).</summary>
        public static Vector3 Polar(float a, float d, float y = 0f) =>
            new Vector3(Mathf.Cos(a) * d, y, Mathf.Sin(a) * d);

        /// <summary>
        /// Lacet Unity équivalent au rotation.y (radians) de Three.js. Les
        /// deux conventions donnent la même matrice pour une rotation autour
        /// de Y, on garde donc les mêmes coordonnées que le prototype.
        /// </summary>
        public static Quaternion Yaw(float radians) => Quaternion.Euler(0f, radians * Mathf.Rad2Deg, 0f);
    }

    /// <summary>Compatibilité Rigidbody Unity 6 (linearVelocity) / 2022 (velocity).</summary>
    public static class RbCompat
    {
        public static Vector3 Vel(this Rigidbody rb)
        {
#if UNITY_6000_0_OR_NEWER
            return rb.linearVelocity;
#else
            return rb.velocity;
#endif
        }

        public static void SetVel(this Rigidbody rb, Vector3 v)
        {
#if UNITY_6000_0_OR_NEWER
            rb.linearVelocity = v;
#else
            rb.velocity = v;
#endif
        }
    }
}

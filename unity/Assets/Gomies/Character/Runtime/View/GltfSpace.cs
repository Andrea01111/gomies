// ============================================================
// GOMIES — Passage repère glTF/Three.js (main droite) → Unity (main
// gauche), comme glTFast à l'import : x → -x, quaternion (x, -y, -z, w).
// L'animation procédurale du prototype est calculée dans le repère du
// modèle glTF (mêmes signes que gomie.js) puis convertie ici.
// Uniquement des opérations managées (testables hors éditeur).
// ============================================================
using UnityEngine;

namespace Gomies.Character
{
    public static class GltfSpace
    {
        /// <summary>Quaternion d'un Euler Three.js (ordre 'XYZ', radians), dans le repère glTF.</summary>
        public static Quaternion EulerXYZ(float x, float y, float z)
        {
            float cx = Mathf.Cos(x * 0.5f), sx = Mathf.Sin(x * 0.5f);
            float cy = Mathf.Cos(y * 0.5f), sy = Mathf.Sin(y * 0.5f);
            float cz = Mathf.Cos(z * 0.5f), sz = Mathf.Sin(z * 0.5f);
            // three.js Quaternion.setFromEuler, ordre XYZ
            return new Quaternion(
                sx * cy * cz + cx * sy * sz,
                cx * sy * cz - sx * cy * sz,
                cx * cy * sz + sx * sy * cz,
                cx * cy * cz - sx * sy * sz);
        }

        /// <summary>Rotation glTF → Unity.</summary>
        public static Quaternion ToUnity(Quaternion q) => new Quaternion(q.x, -q.y, -q.z, q.w);

        /// <summary>Rotation Unity → glTF (involution).</summary>
        public static Quaternion FromUnity(Quaternion q) => new Quaternion(q.x, -q.y, -q.z, q.w);

        public static Vector3 ToUnity(Vector3 v) => new Vector3(-v.x, v.y, v.z);
        public static Vector3 FromUnity(Vector3 v) => new Vector3(-v.x, v.y, v.z);

        /// <summary>Euler Three.js 'XYZ' (repère glTF) converti en rotation locale Unity.</summary>
        public static Quaternion EulerToUnity(float x, float y, float z) => ToUnity(EulerXYZ(x, y, z));

        /// <summary>Conjugué (inverse d'un quaternion unitaire), sans appel natif.</summary>
        public static Quaternion Conjugate(Quaternion q) => new Quaternion(-q.x, -q.y, -q.z, q.w);

        /// <summary>Angle (rad) d'une rotation pure autour de Z, dans le repère glTF.</summary>
        public static float RotationZ(Quaternion gltf) => 2f * Mathf.Atan2(gltf.z, gltf.w);
    }
}

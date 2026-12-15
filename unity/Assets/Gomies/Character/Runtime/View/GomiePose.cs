// ============================================================
// GOMIES — GomiePose : animation procédurale « réaliste » du Gomie
// (portage de gomie.js _animate), en C# pur :
//   poses mélangées en douceur (chute libre bras écartés, plongeon
//   profilé, marche à foulée calée sur la distance parcourue — pas de
//   pieds qui glissent —, idle qui respire, prise bras tendus, victime
//   qui se débat) + inertie secondaire (le corps penche dans
//   l'accélération via un ressort amorti, comme une gelée lestée).
// Toutes les valeurs de sortie sont dans le repère glTF (mêmes signes
// que le prototype) : GomieView les convertit avec GltfSpace.
// ============================================================
using Gomies.Core;
using UnityEngine;

namespace Gomies.Character
{
    public sealed class GomiePose
    {
        /// <summary>Membres dans l'ordre du prototype : ArmL, FootL, ArmR, FootR.</summary>
        public const int LimbCount = 4;
        public static readonly string[] LimbNames = { "ArmL", "FootL", "ArmR", "FootR" };
        public static bool IsArm(int i) => i == 0 || i == 2;

        public struct LimbBase
        {
            public float RotZ;        // bras : rotation.z de repos (glTF)
            public Vector3 Pos;       // pieds : position de repos (glTF)
            public bool Hip;          // pivot à la hanche (jambe boudin) ou au pied
            public float Phase;
        }

        public struct LimbOut
        {
            public Vector3 Euler;     // Euler 'XYZ' glTF (rad)
            public Vector3 Pos;       // position glTF (pieds)
            public bool HasPos;
        }

        public readonly LimbBase[] Base = new LimbBase[LimbCount];
        public readonly LimbOut[] Limbs = new LimbOut[LimbCount];

        // sortie corps
        public Vector3 LeanEuler;     // glTF
        public float LeanPosY;
        public Vector3 LeanScale = Vector3.one;

        // état interne
        float _leanX, _leanZ, _leanVX, _leanVZ;
        float _plx, _plz; bool _plOk;
        float _stride;
        float _raise = 0.1f, _swing, _back, _reach, _tuck;
        public float Time;

        public GomiePose(float seed01 = 0f)
        {
            _stride = seed01 * Mathf.PI * 2f;
            Base[0] = new LimbBase { Phase = 0f };
            Base[1] = new LimbBase { Phase = Mathf.PI * 0.5f, Hip = true };
            Base[2] = new LimbBase { Phase = Mathf.PI };
            Base[3] = new LimbBase { Phase = Mathf.PI * 1.5f, Hip = true };
        }

        /// <param name="localVel">vitesse horizontale dans le repère du CORPS, glTF (x, z).</param>
        /// <param name="hSpeed">norme de la vitesse horizontale monde.</param>
        /// <param name="reachYaw">direction de la prise dans le repère du corps (rad, glTF), NaN = pas de prise.</param>
        public void Step(float dt, in GomieAnimState s, Vector2 localVel, float hSpeed, float r,
                         float reachYaw, bool struggle)
        {
            Time += dt;
            bool fall = s.Mode == GomieAnimMode.Fall;
            float speed01 = Mathf.Clamp01(s.Speed01);
            bool air = fall && !s.Walking;
            bool ground = !air && (fall || s.Grounded);
            float lx = localVel.x, lz = localVel.y;

            // ---- inertie : accélération locale → penche (ressort 2e ordre) ----
            float ax = 0f, az = 0f;
            if (_plOk && dt > 0f)
            {
                ax = Mathf.Clamp((lx - _plx) / dt, -60f, 60f);
                az = Mathf.Clamp((lz - _plz) / dt, -60f, 60f);
            }
            _plx = lx; _plz = lz; _plOk = true;
            float tX = Mathf.Clamp(lz * 0.035f + az * 0.010f, -0.38f, 0.38f);   // tangage (+ = avant)
            float tZ = Mathf.Clamp(-lx * 0.03f - ax * 0.010f, -0.32f, 0.32f);   // roulis
            if (s.Dive) tX = 0.55f;
            const float K = 60f, C = 9f;   // ζ ≈ 0.58 : un léger ballant puis stable
            _leanVX += (K * (tX - _leanX) - C * _leanVX) * dt;
            _leanVZ += (K * (tZ - _leanZ) - C * _leanVZ) * dt;
            _leanX += _leanVX * dt;
            _leanZ += _leanVZ * dt;

            // ---- foulée calée sur la distance ----
            float strideLen = 0.9f * r * 2.2f;
            if (ground && hSpeed > 0.25f) _stride += hSpeed / strideLen * Mathf.PI * dt;
            float st = _stride;
            float gait = ground ? Mathf.Clamp01(hSpeed / 4f) : 0f;

            // ---- pose cible ----
            float raise, swingAmp, back, reach = 0f, tuck = 0f;
            if (air)
            {
                raise = 0.95f - speed01 * 0.35f;
                back = 0.25f + speed01 * 0.35f;
                swingAmp = 0f;
                if (s.Dive) { raise = -0.55f; back = 1.25f; tuck = 1f; }
            }
            else
            {
                raise = -0.05f + gait * 0.1f;
                back = 0f;
                swingAmp = 0.15f + gait * 0.55f;
            }
            bool reaching = !float.IsNaN(reachYaw);
            if (reaching) { reach = 1f; raise = 0.15f; back = 0f; }
            float kp = Mathf.Clamp01(10f * dt);
            _raise += (raise - _raise) * kp;
            _back += (back - _back) * kp;
            _swing += (swingAmp - _swing) * kp;
            _reach += (reach - _reach) * kp;
            _tuck += (tuck - _tuck) * kp;
            float rYaw = reaching ? Mathf.Clamp(reachYaw, -0.9f, 0.9f) : 0f;

            // ---- secousses : vent en chute, débat de la victime, choc ----
            float t = Time;
            float buffet = air ? 0.05f + speed01 * 0.12f : 0f;
            float strug = struggle ? 0.55f : 0f;
            float hitF = s.Hit ? 0.35f : 0f;

            for (int i = 0; i < LimbCount; i++)
            {
                var L = Base[i];
                float sx = i < 2 ? -1f : 1f;
                var o = new LimbOut();
                if (IsArm(i))
                {
                    float sw = Mathf.Sin(st + (sx < 0f ? 0f : Mathf.PI)) * _swing;
                    float n1 = Mathf.Sin(t * 13.7f + L.Phase * 3.1f) * Mathf.Sin(t * 5.3f + i);
                    float wob = n1 * (buffet + strug + hitF);
                    float rz = L.RotZ + sx * (_raise + wob * 0.8f);
                    float fwd = sw - _back * 0.6f + _reach * 1.45f + wob * 0.6f;
                    float ry = -sx * fwd + _reach * rYaw * 0.8f;
                    o.Euler = new Vector3(0f, ry, rz);
                }
                else
                {
                    float ph = st + (sx < 0f ? Mathf.PI : 0f);
                    float g = ground ? gait : 0f;
                    float lift = Mathf.Max(0f, Mathf.Sin(ph)) * (0.05f + g * 0.09f);
                    float dangle = air ? Mathf.Sin(t * 7f + L.Phase) * (0.02f + buffet * 0.3f + strug * 0.08f) : 0f;
                    o.HasPos = true;
                    if (L.Hip)
                    {
                        float rx = ground ? -Mathf.Cos(ph) * (0.12f + g * 0.45f) : 0.3f + _tuck * 0.55f + dangle * 4f;
                        o.Euler = new Vector3(rx, 0f, 0f);
                        o.Pos = new Vector3(L.Pos.x, L.Pos.y + (ground ? lift * 0.5f : 0f), L.Pos.z);
                    }
                    else
                    {
                        float strideZ = Mathf.Cos(ph) * (0.04f + g * 0.11f);
                        o.Pos = new Vector3(L.Pos.x,
                            L.Pos.y + (ground ? lift : 0.04f + _tuck * 0.06f),
                            L.Pos.z + (ground ? strideZ : -0.05f - _tuck * 0.12f + dangle));
                        o.Euler = new Vector3(ground ? -Mathf.Cos(ph) * 0.35f * g : 0.4f + _tuck * 0.5f, 0f, 0f);
                    }
                }
                Limbs[i] = o;
            }

            // ---- corps : roulis de marche + respiration au repos ----
            float sway = ground ? Mathf.Sin(st) * 0.05f * gait : 0f;
            float breathe = ground && gait < 0.2f ? Mathf.Sin(t * 2.4f) * 0.012f : 0f;
            LeanEuler = new Vector3(_leanX + (struggle ? Mathf.Sin(t * 17f) * 0.06f : 0f), 0f, _leanZ + sway);
            LeanPosY = ground ? Mathf.Abs(Mathf.Sin(st)) * 0.05f * r * gait : 0f;
            LeanScale = new Vector3(1f - breathe * 0.5f, 1f + breathe, 1f - breathe * 0.5f);
        }

        public float LeanPitch => _leanX;
        public float LeanRoll => _leanZ;
    }
}

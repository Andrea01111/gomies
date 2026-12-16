// ============================================================
// GOMIES — GomieMotor : la physique du PERSONNAGE en fonctions
// pures (portage de fall.js : preStep, _standUp, _flip, jump,
// dive, _updateWalk, clamp de vitesse). Aucune dépendance à un
// Rigidbody : testable en EditMode, appliqué par GomieCharacter.
//
// Repère : celui de Unity, cap en convention main.js (0 = face à -Z,
// la face du modèle est +Z local, donc yaw du corps = cap + π).
// Les formules (ω × v, atan2(fw.x, fw.z)) sont identiques au
// prototype : seul le sens des gestes change (voir FallGestures).
// ============================================================
using UnityEngine;

namespace Gomies.Character
{
    public static class GomieMotor
    {
        public static float Damp(float a, float b, float lambda, float dt) =>
            a + (b - a) * (1f - Mathf.Exp(-lambda * dt));

        /// <summary>Distance angulaire signée la plus courte (rad), utils.js angleDelta.</summary>
        public static float AngleDelta(float from, float to)
        {
            float d = (to - from) % (Mathf.PI * 2f);
            if (d > Mathf.PI) d -= Mathf.PI * 2f;
            if (d < -Mathf.PI) d += Mathf.PI * 2f;
            return d;
        }

        public static float WrapAngle(float a)
        {
            if (a > Mathf.PI) a -= Mathf.PI * 2f;
            else if (a < -Mathf.PI) a += Mathf.PI * 2f;
            return a;
        }

        /// <summary>Direction avant (monde) pour un cap donné.</summary>
        public static Vector3 Forward(float heading) => new Vector3(-Mathf.Sin(heading), 0f, -Mathf.Cos(heading));

        /// <summary>Rotation debout qui fait face au cap (face du modèle = +Z local).</summary>
        public static Quaternion FacingRotation(float heading)
        {
            float h = (heading + Mathf.PI) * 0.5f;   // = Quaternion.AngleAxis(cap + π, up), sans appel natif
            return new Quaternion(0f, Mathf.Sin(h), 0f, Mathf.Cos(h));
        }

        /// <summary>Cap qui regarde dans le sens d'une vitesse horizontale (IA : « regarde là où elle va »).</summary>
        public static float HeadingFromVelocity(Vector3 v) => Mathf.Atan2(-v.x, -v.z);

        // ---------------------------------------------------------
        // Pilotage horizontal en chute libre (preStep)
        // ---------------------------------------------------------
        /// <summary>input : x = X monde, y = Z monde, composantes dans [-1, 1].</summary>
        public static Vector3 Steer(Vector3 vel, Vector2 input, float dt, FallTuning t)
        {
            float ix = Mathf.Clamp(input.x, -1f, 1f), iz = Mathf.Clamp(input.y, -1f, 1f);
            vel.x = Damp(vel.x, ix * t.steerSpeed, t.steerLerp, dt);
            vel.z = Damp(vel.z, iz * t.steerSpeed, t.steerLerp, dt);
            return vel;
        }

        /// <summary>Plafond de vitesse verticale selon plongeon / turbo.</summary>
        public static float FallCap(bool diving, bool turbo, FallTuning t) =>
            diving ? t.diveSpeed : turbo ? t.turboSpeed : t.maxSpeed;

        public static Vector3 ClampFall(Vector3 vel, bool diving, bool turbo, FallTuning t)
        {
            float cap = FallCap(diving, turbo, t);
            if (vel.y < -cap) vel.y = -cap;
            return vel;
        }

        // ---------------------------------------------------------
        // Orientation : DEBOUT, rotation SEULEMENT sur un choc (_standUp)
        // ---------------------------------------------------------
        /// <summary>
        /// Redressement amorti + alignement du lacet sur le cap + plafond de
        /// vitesse angulaire. free = rotation libre (hitStun) : redressement
        /// plus doux et lacet non imposé. uprightGain permet de réutiliser
        /// la fonction en arène (CFG.wander.upright) ; ≤ 0 = t.upright.
        /// </summary>
        public static Vector3 StandUp(Quaternion rot, Vector3 angVel, float heading, bool free, float dt,
                                      FallTuning t, float uprightGain = -1f, bool alignYaw = true)
        {
            Vector3 up = rot * Vector3.up;
            float k = Mathf.Clamp01(6f * dt);
            float wx = angVel.x, wy = angVel.y, wz = angVel.z;
            float gainBase = uprightGain > 0f ? uprightGain : t.upright;
            if (up.y < 0.995f)
            {
                float angle = Mathf.Acos(Mathf.Clamp(up.y, -1f, 1f));
                // axe = up × Y : fait revenir « up » vers la verticale
                float ax = -up.z, az = up.x;
                float al = Mathf.Sqrt(ax * ax + az * az);
                if (al < 1e-6f) { ax = 1f; az = 0f; al = 1f; }   // tête en bas exacte
                ax /= al; az /= al;
                float gain = gainBase * angle * (free ? 0.3f : 1f);
                float kk = free ? k * 0.35f : k;
                wx += (ax * gain * 2.2f - wx) * kk;
                wz += (az * gain * 2.2f - wz) * kk;
            }
            if (!free && alignYaw)
            {
                Vector3 fw = rot * Vector3.forward;
                if (Mathf.Sqrt(fw.x * fw.x + fw.z * fw.z) > 0.3f)
                {
                    float err = AngleDelta(Mathf.Atan2(fw.x, fw.z), heading + Mathf.PI);
                    float want = Mathf.Clamp(err * t.yawGain, -t.yawMax, t.yawMax);
                    wy += (want - wy) * Mathf.Clamp01(12f * dt);
                }
                else wy *= 1f - k;
            }
            return CapSpin(new Vector3(wx, wy, wz), t.maxSpin);
        }

        public static Vector3 CapSpin(Vector3 w, float maxSpin)
        {
            float m = w.magnitude;
            return m > maxSpin ? w * (maxSpin / m) : w;
        }

        // ---------------------------------------------------------
        // Culbute sur un choc (_flip)
        // ---------------------------------------------------------
        /// <summary>
        /// Couple de contact : le frottement fait rouler le Gomie autour de
        /// n × v_tangentielle. rand01 ∈ [0,1] remplace Math.random (testable).
        /// Retourne la nouvelle vitesse angulaire ; l'appelant arme hitStun.
        /// </summary>
        public static Vector3 Flip(Vector3 vel, Vector3 angVel, Vector3 normal, float strength, float rand01, FallTuning t)
        {
            float s = strength * t.hitSpin;
            Vector3 n = normal;
            // normale orientée obstacle → Gomie (il allait VERS l'obstacle)
            if (Vector3.Dot(vel, n) > 0f) n = -n;
            float vn = Vector3.Dot(vel, n);
            Vector3 tan = vel - vn * n;
            Vector3 a = Vector3.Cross(n, tan);
            float l = a.magnitude;
            float k = 1f;
            if (l < 0.5f)
            {
                // choc frontal : petite bascule autour de la tangente horizontale
                a = new Vector3(-n.z, 0f, n.x);
                l = Mathf.Sqrt(a.x * a.x + a.z * a.z);
                if (l < 1e-6f) l = 1f;
                k = 0.45f;
            }
            k *= 0.85f + Mathf.Clamp01(rand01) * 0.25f;
            float f = s * k / l;
            return angVel + new Vector3(a.x * f, a.y * f * 0.5f, a.z * f);
        }

        /// <summary>Intensité d'un choc (fall.js _onCollide) : f = clamp(impact/14, 0.45, 1.5).</summary>
        public static float ImpactStrength(float impact) => Mathf.Clamp(impact / 14f, 0.45f, 1.5f);

        /// <summary>Squash d'un choc : clamp(impact × impactSquash, 0.18, 1.7).</summary>
        public static float ImpactSquash(float impact, FallTuning t) => Mathf.Clamp(impact * t.impactSquash, 0.18f, 1.7f);

        // ---------------------------------------------------------
        // Saut / plongeon
        // ---------------------------------------------------------
        public static float JumpVy(float charge, FallTuning t) => t.jumpVy * (0.88f + 0.28f * Mathf.Clamp01(charge));

        public static Vector3 Jump(Vector3 vel, float charge, FallTuning t)
        {
            vel.y = JumpVy(charge, t);
            return vel;
        }

        public static Vector3 Dive(Vector3 vel, FallTuning t)
        {
            vel.y = -t.diveSpeed * 0.85f;
            return vel;
        }

        // ---------------------------------------------------------
        // Marche automatique sur une plateforme (_updateWalk)
        // ---------------------------------------------------------
        /// <summary>
        /// Il avance seul dans la direction du joueur (ou la dernière) et
        /// demande un saut automatique au bord (autoJump). walkDir est mis à jour.
        /// Retourne false si la plateforme est quittée (il est tombé dessous).
        /// </summary>
        public static bool Walk(ref Vector3 vel, Vector3 pos, in WalkPlatform p, Vector2 input, ref Vector2 walkDir,
                                FallTuning t, out bool autoJump)
        {
            autoJump = false;
            if (pos.y < p.Top - 1.0f) return false;
            float ix = Mathf.Clamp(input.x, -1f, 1f), iz = Mathf.Clamp(input.y, -1f, 1f);
            float m = Mathf.Sqrt(ix * ix + iz * iz);
            if (m > 0.25f) walkDir = new Vector2(ix / m, iz / m);
            vel.x = walkDir.x * t.walkSpeed;
            vel.y = Mathf.Min(vel.y, 0f);
            vel.z = walkDir.y * t.walkSpeed;
            float dx = (pos.x - p.Center.x) / Mathf.Max(p.HalfX, 1e-4f);
            float dz = (pos.z - p.Center.z) / Mathf.Max(p.HalfZ, 1e-4f);
            autoJump = Mathf.Sqrt(dx * dx + dz * dz) > t.platformEdge;   // plateau rond
            return true;
        }
    }

    /// <summary>Plateforme praticable sur laquelle le Gomie marche (centre + demi-tailles X/Z, Top = y du dessus + 0.3).</summary>
    public readonly struct WalkPlatform
    {
        public readonly Vector3 Center;
        public readonly float HalfX, HalfZ, Top;

        public WalkPlatform(Vector3 center, float halfX, float halfZ, float top)
        {
            Center = center; HalfX = halfX; HalfZ = halfZ; Top = top;
        }
    }
}

// ============================================================
// GOMIES — Ressorts de la gelée (gomie.js : SQ + wobble des sommets).
// C# pur : squash & stretch 2e ordre (ζ ≈ 0.42, ~1.7 Hz) à amplitude
// saturée, et « anneaux amortis » du wobble envoyé au shader.
// ============================================================
using UnityEngine;

namespace Gomies.Character
{
    public sealed class JellySpring
    {
        JellyTuning _t;
        public float SquashY = 1f, SquashV;
        public float WobbleA, WobbleV;

        public JellySpring(JellyTuning t) { _t = t; }
        public JellyTuning Tuning { get => _t; set => _t = value; }

        /// <summary>Écrase (amplitude saturée 1 - e^-k : la gelée ne s'écrase jamais en galette) et fait frémir.</summary>
        public void SquashKick(float k)
        {
            float a = _t.amp * (1f - Mathf.Exp(-Mathf.Max(0f, k) * 1.3f));
            SquashV -= a * Mathf.Sqrt(_t.k);
            WobbleV -= Mathf.Min(k, 1.6f) * 4f;
        }

        public void Stretch(float k = 0.4f)
        {
            SquashY = Mathf.Min(_t.max, SquashY + k * 0.6f);
            SquashV += k * 3f;
            WobbleV -= k * 2f;
        }

        public void Wobble(float k) { WobbleV -= k * 8f; }

        public void Step(float dt)
        {
            float a = -_t.k * (SquashY - 1f) - _t.c * SquashV;
            SquashV += a * dt;
            SquashY += SquashV * dt;
            float wa = -_t.wobbleK * WobbleA - _t.wobbleC * WobbleV;
            WobbleV += wa * dt;
            WobbleA += WobbleV * dt;
        }

        /// <summary>Échelle Y bornée ; X/Z conservent le volume (1/√sy).</summary>
        public float ScaleY => Mathf.Clamp(SquashY, _t.min, _t.max);
        public float ScaleXZ => 1f / Mathf.Sqrt(ScaleY);
        /// <summary>Valeur envoyée au shader (_Wobble).</summary>
        public float ShaderWobble => Mathf.Clamp(WobbleA, 0f, _t.wobbleClamp) * _t.wobbleGain;
    }
}

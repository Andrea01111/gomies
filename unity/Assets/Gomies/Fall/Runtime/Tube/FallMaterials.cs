// Matériaux de la phase de chute. Opaque : GomieMaterials.Toon du socle
// (shader Gomies/Toon) dès que la ModelLibrary est active, sinon repli
// URP / Built-in. Halos : Gomies/FallGlow (opacité animable, pulsation).
using System.Collections.Generic;
using Gomies.Rendering;
using UnityEngine;

namespace Gomies.Fall
{
    public static class FallMaterials
    {
        static readonly Dictionary<int, Material> _toon = new Dictionary<int, Material>();
        static readonly Dictionary<long, Material> _glow = new Dictionary<long, Material>();
        static Shader _toonSh, _glowSh;

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");

        static Shader ToonShader => _toonSh ? _toonSh : (_toonSh =
            Shader.Find("Gomies/Toon") ??
            Shader.Find("Universal Render Pipeline/Simple Lit") ??
            Shader.Find("Standard"));

        static Shader GlowShader => _glowSh ? _glowSh : (_glowSh =
            Shader.Find("Gomies/FallGlow") ??      // opacité animable (anneaux qui pulsent)
            Shader.Find("Gomies/Glow") ??
            Shader.Find("Universal Render Pipeline/Unlit") ??
            Shader.Find("Unlit/Color"));

        /// <summary>Matériau opaque « toon » partagé par couleur (comme toonMat du prototype).</summary>
        public static Material Toon(int rgb)
        {
            if (ModelLibrary.Active) return GomieMaterials.Toon(FallConfig.Hex(rgb));
            if (_toon.TryGetValue(rgb, out var m) && m) return m;
            m = new Material(ToonShader) { name = $"FallToon_{rgb:X6}", enableInstancing = true };
            SetColor(m, FallConfig.Hex(rgb));
            _toon[rgb] = m;
            return m;
        }

        /// <summary>Matériau lumineux transparent ; opacity animable via SetAlpha.</summary>
        public static Material Glow(int rgb, float alpha, bool shared = true)
        {
            long key = ((long)rgb << 8) | (long)Mathf.RoundToInt(alpha * 255f);
            if (shared && _glow.TryGetValue(key, out var m) && m) return m;
            m = new Material(GlowShader) { name = $"FallGlow_{rgb:X6}" };
            SetColor(m, FallConfig.Hex(rgb, alpha));
            if (shared) _glow[key] = m;
            return m;
        }

        static Material _streak;
        /// <summary>Lignes de vitesse : Gomies/Glow additif, couleur par particule.</summary>
        public static Material Streak()
        {
            if (_streak) return _streak;
            var sh = Shader.Find("Gomies/Glow") ?? Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? GlowShader;
            _streak = new Material(sh) { name = "FallStreak", enableInstancing = true };
            SetColor(_streak, Color.white);
            return _streak;
        }

        static Material _particle;
        /// <summary>Matériau de particules qui lit la couleur par particule (gouttes de gelée).</summary>
        public static Material Particle()
        {
            if (_particle) return _particle;
            var sh = Shader.Find("Universal Render Pipeline/Particles/Simple Lit") ??
                     Shader.Find("Particles/Standard Surface") ??
                     ToonShader;
            _particle = new Material(sh) { name = "FallGoo", enableInstancing = true };
            return _particle;
        }

        public static void SetColor(Material m, Color c)
        {
            if (m.HasProperty(BaseColor)) m.SetColor(BaseColor, c);
            if (m.HasProperty(ColorId)) m.SetColor(ColorId, c);
        }

        public static void SetAlpha(Material m, float a)
        {
            var c = m.HasProperty(BaseColor) ? m.GetColor(BaseColor) : m.HasProperty(ColorId) ? m.GetColor(ColorId) : Color.white;
            c.a = a;
            SetColor(m, c);
        }
    }
}

// ============================================================
// GOMIES — Sorts · valeurs effectives d'un sort pour un lanceur.
// Équivalent de meta/index.js withSpell() : les valeurs « Boost » de la
// carte sont multipliées par 1 + 6 % × (niveau − 1), plafonné.
// ============================================================
using System;

namespace Gomies.Spells
{
    public readonly struct SpellParams
    {
        public readonly float Multiplier;
        public readonly float Duration, Damage, Push, Radius;

        public SpellParams(float multiplier, float duration, float damage, float push, float radius)
        {
            Multiplier = multiplier; Duration = duration; Damage = damage; Push = push; Radius = radius;
        }

        /// <summary>Valeurs de <paramref name="def"/> avec le multiplicateur de niveau (borné à [1, maxMultiplier]).</summary>
        public static SpellParams For(SpellDef def, float multiplier, float maxMultiplier = float.MaxValue)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            float k = float.IsNaN(multiplier) ? 1f : Math.Max(1f, Math.Min(multiplier, maxMultiplier));
            float S(SpellStat stat, float v) => (def.Boosted & stat) != 0 ? v * k : v;
            return new SpellParams(k,
                S(SpellStat.Duration, def.Duration),
                S(SpellStat.Damage, def.Damage),
                S(SpellStat.Push, def.Push),
                S(SpellStat.Radius, def.Radius));
        }

        public override string ToString() =>
            $"x{Multiplier:0.00} (durée {Duration:0.##}, dégâts {Damage:0.##}, poussée {Push:0.##}, rayon {Radius:0.##})";
    }
}

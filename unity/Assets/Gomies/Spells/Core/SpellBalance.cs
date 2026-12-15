// ============================================================
// GOMIES — Sorts · jauge d'énergie (CFG.energy du prototype).
// Classe [Serializable] : SpellSystem l'expose dans l'inspecteur.
// ============================================================
using System;
using Gomies.Meta;

namespace Gomies.Spells
{
    [Serializable]
    public sealed class SpellBalance
    {
        public float EnergyMax = 100f;
        public float EnergyStart = 50f;
        /// <summary>Recharge par seconde.</summary>
        public float Regen = 3.6f;
        /// <summary>Recharge quand l'adversaire a une meilleure évolution (rattrapage).</summary>
        public float RegenCatchup = 6.0f;
        public float FromMerge = 12f;
        public float FromPerfect = 10f;
        public float FromPad = 7f;

        /// <summary>Niveau de carte maximal pris en compte (Catalog.Rarities[*].MaxLevel).</summary>
        public int MaxCardLevel = 10;

        /// <summary>Multiplicateur maximal autorisé (+6 %/niveau plafonné, choix d'Andrea).</summary>
        public float MaxMultiplier => Rules.SpellMultiplier(MaxCardLevel);

        public SpellBalance Clone() => (SpellBalance)MemberwiseClone();
    }
}

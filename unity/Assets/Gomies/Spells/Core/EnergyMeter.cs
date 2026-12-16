// ============================================================
// GOMIES — Sorts · jauge d'énergie des deux camps (main.js energy).
// ============================================================
using System;
using Gomies.Core;

namespace Gomies.Spells
{
    public sealed class EnergyMeter
    {
        readonly float[] _e = new float[OwnerUtil.Count];
        public SpellBalance Balance { get; }

        public EnergyMeter(SpellBalance balance)
        {
            Balance = balance ?? throw new ArgumentNullException(nameof(balance));
            Reset();
        }

        public float this[Owner o] => _e[(int)o];

        /// <summary>0..1 pour la jauge du HUD.</summary>
        public float Fill(Owner o) => Balance.EnergyMax > 0f ? _e[(int)o] / Balance.EnergyMax : 0f;

        public void Reset()
        {
            for (int i = 0; i < _e.Length; i++) _e[i] = Clamp(Balance.EnergyStart);
        }

        /// <summary>
        /// Recharge. Rattrapage (RegenCatchup) pour le camp dont le meilleur palier
        /// est STRICTEMENT inférieur à celui de l'adversaire (-1 = aucun Gomie).
        /// </summary>
        public void Tick(float dt, int bestTierYou, int bestTierAi)
        {
            if (dt <= 0f) return;
            Add(Owner.You, (bestTierYou < bestTierAi ? Balance.RegenCatchup : Balance.Regen) * dt);
            Add(Owner.Ai, (bestTierAi < bestTierYou ? Balance.RegenCatchup : Balance.Regen) * dt);
        }

        public void Add(Owner o, float amount)
        {
            if (float.IsNaN(amount) || amount == 0f) return;
            _e[(int)o] = Clamp(_e[(int)o] + amount);
        }

        public bool CanAfford(Owner o, float cost) => _e[(int)o] + 1e-4f >= cost;

        public bool TrySpend(Owner o, float cost)
        {
            if (!CanAfford(o, cost)) return false;
            _e[(int)o] = Clamp(_e[(int)o] - cost);
            return true;
        }

        /// <summary>Force une valeur (tests, triche de démo).</summary>
        public void Set(Owner o, float value) => _e[(int)o] = Clamp(value);

        float Clamp(float v) => Math.Max(0f, Math.Min(Balance.EnergyMax, v));
    }
}

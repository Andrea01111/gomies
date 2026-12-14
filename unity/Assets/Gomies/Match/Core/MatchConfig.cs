// ============================================================
// GOMIES — Réglages du flux de match (CFG.match, CFG.energy du
// prototype). Sérialisable : MatchDirector l'expose dans l'inspecteur.
// ============================================================
using System;

namespace Gomies.Match
{
    [Serializable]
    public sealed class EnergyConfig
    {
        public float max = 100f;
        public float start = 50f;
        /// <summary>Recharge par seconde.</summary>
        public float regen = 3.6f;
        /// <summary>Recharge quand l'adversaire a une meilleure évolution (rattrapage).</summary>
        public float regenCatchup = 6f;
        public float fromMerge = 12f;
        public float fromPerfect = 10f;
        public float spellCost = 35f;
    }

    [Serializable]
    public sealed class MatchConfig
    {
        /// <summary>Durée d'une partie classée / duel (s).</summary>
        public float duration = 180f;
        public int fallsPerPlayer = 8;
        /// <summary>Compte à rebours « 3, 2, 1, GO ! » (le prototype part de 3,99).</summary>
        public float countdown = 3.99f;
        /// <summary>Ralenti de fin (s réelles) avant l'écran de fin.</summary>
        public float endingTime = 1.5f;
        public float endingTimeScale = 0.22f;
        /// <summary>Le premier point marqué en prolongation gagne.</summary>
        public bool overtime = true;
        public EnergyConfig energy = new EnergyConfig();
    }
}

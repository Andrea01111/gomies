using UnityEngine;

namespace Gomies.Core
{
    /// <summary>
    /// Façade de la qualité adaptative pour les modules (comme <see cref="Accessibility"/>) :
    /// valeurs par défaut du palier High tant que Gomies.Performance n'est pas chargé.
    /// </summary>
    public static class Perf
    {
        static IPerformanceInfo P => Services.TryGet<IPerformanceInfo>(out var p) ? p : null;

        public static QualityTier Tier => P?.Tier ?? QualityTier.High;
        public static float ParticleScale => P?.ParticleScale ?? 1f;

        /// <summary>Images par seconde visées ; <paramref name="fallback"/> sans le module.</summary>
        public static int FrameRate(int fallback) => P?.TargetFrameRate ?? fallback;

        /// <summary>Nombre de particules à émettre après réduction (au moins 1 si n &gt; 0).</summary>
        public static int Count(int n)
        {
            if (n <= 0) return 0;
            return Mathf.Max(1, Mathf.RoundToInt(n * ParticleScale));
        }
    }
}

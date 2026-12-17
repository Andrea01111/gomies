// Contrat de la qualité graphique adaptative (module Gomies.Performance).
// C# pur (Core.Data) pour que le cœur du module soit testable hors éditeur.
// Les autres modules ne lisent que la façade Perf (Core/Runtime/Perf.cs).
using System;

namespace Gomies.Core
{
    /// <summary>Palier de qualité choisi selon l'appareil (ou forcé par le joueur).</summary>
    public enum QualityTier
    {
        Low = 0,
        Medium = 1,
        High = 2,
    }

    /// <summary>
    /// Implémenté par Gomies.Performance (Services.Register&lt;IPerformanceInfo&gt;).
    /// Sans le module, <see cref="Perf"/> renvoie les valeurs du palier High.
    /// </summary>
    public interface IPerformanceInfo
    {
        /// <summary>Palier appliqué.</summary>
        QualityTier Tier { get; }
        /// <summary>Palier détecté pour cet appareil (avant le choix du joueur).</summary>
        QualityTier DetectedTier { get; }
        /// <summary>Vrai si le joueur n'a rien forcé (palier = détection).</summary>
        bool TierIsAuto { get; }
        /// <summary>Images par seconde visées (30 en économie de batterie ou en Low).</summary>
        int TargetFrameRate { get; }
        /// <summary>Part des particules gardées (1 = toutes).</summary>
        float ParticleScale { get; }
        /// <summary>Économie de batterie : 30 FPS.</summary>
        bool BatterySaver { get; }

        /// <summary>null = automatique (détection).</summary>
        void SetTierOverride(QualityTier? tier);
        void SetBatterySaver(bool on);

        event Action<QualityTier> TierChanged;
        /// <summary>L'OS signale un manque de mémoire : vider les caches non essentiels.</summary>
        event Action LowMemory;
    }
}

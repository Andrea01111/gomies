using System;
using Gomies.Core;

namespace Gomies.Performance
{
    /// <summary>
    /// Réglages d'un palier. Appliqués à une COPIE de l'asset URP au démarrage
    /// (l'asset du projet n'est jamais modifié), sauf la résolution qui suit
    /// ensuite le FrameGovernor.
    /// </summary>
    [Serializable]
    public sealed class QualityProfile
    {
        public QualityTier tier;

        // ---- résolution
        /// <summary>Petit côté maximal du rendu 3D, en pixels (l'UI reste nette).</summary>
        public int maxShortSidePx;
        /// <summary>Échelle de rendu minimale que la régulation peut atteindre.</summary>
        public float minRenderScale;

        // ---- image
        public int msaa;
        public bool hdr;
        public bool bloom;
        public int colorGradingLutSize;

        // ---- ombres (soleil seulement)
        public bool shadows;
        public bool softShadows;
        public int shadowResolution;
        public float shadowDistance;

        // ---- divers
        public int targetFrameRate;
        public float particleScale;
        public float lodBias;

        public QualityProfile Clone() => (QualityProfile)MemberwiseClone();
    }

    /// <summary>Table des paliers (valeurs de départ, à affiner sur appareils réels).</summary>
    public static class QualityProfiles
    {
        public static QualityProfile For(QualityTier tier)
        {
            switch (tier)
            {
                case QualityTier.Low:
                    return new QualityProfile
                    {
                        tier = tier,
                        maxShortSidePx = 720, minRenderScale = 0.5f,
                        msaa = 1, hdr = false, bloom = false, colorGradingLutSize = 16,
                        shadows = true, softShadows = false, shadowResolution = 512, shadowDistance = 55f,
                        targetFrameRate = 30, particleScale = 0.5f, lodBias = 0.6f,
                    };
                case QualityTier.Medium:
                    return new QualityProfile
                    {
                        tier = tier,
                        maxShortSidePx = 900, minRenderScale = 0.6f,
                        msaa = 2, hdr = true, bloom = true, colorGradingLutSize = 32,
                        shadows = true, softShadows = false, shadowResolution = 1024, shadowDistance = 70f,
                        targetFrameRate = 60, particleScale = 0.75f, lodBias = 0.8f,
                    };
                default:
                    return new QualityProfile
                    {
                        tier = QualityTier.High,
                        maxShortSidePx = 1080, minRenderScale = 0.7f,
                        msaa = 4, hdr = true, bloom = true, colorGradingLutSize = 32,
                        shadows = true, softShadows = true, shadowResolution = 1024, shadowDistance = 90f,
                        targetFrameRate = 60, particleScale = 1f, lodBias = 1f,
                    };
            }
        }

        /// <summary>Économie de batterie : 30 FPS, le reste inchangé.</summary>
        public const int BatterySaverFrameRate = 30;

        /// <summary>
        /// Échelle de rendu de départ : plafonne le petit côté à <see cref="QualityProfile.maxShortSidePx"/>
        /// (un écran 1440p en High rend en 1080p), jamais au-dessus de 1.
        /// </summary>
        public static float StartRenderScale(QualityProfile p, int screenShortSide)
        {
            if (screenShortSide <= 0 || p.maxShortSidePx <= 0) return 1f;
            float s = (float)p.maxShortSidePx / screenShortSide;
            if (s > 1f) s = 1f;
            if (s < p.minRenderScale) s = p.minRenderScale;
            return Quantize(s);
        }

        /// <summary>Arrondi au 1/20 : évite de réallouer les cibles de rendu pour des écarts infimes.</summary>
        public static float Quantize(float s) => (float)Math.Round(s * 20f) / 20f;
    }
}

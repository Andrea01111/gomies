// Réglages des clips de partage. Format VERTICAL (9:16) : le jeu est en portrait,
// la capture prend le centre de l'écran à ce ratio (bandes coupées sur les écrans plus longs).
using System;

namespace Gomies.Clips
{
    [Serializable]
    public sealed class ClipSettings
    {
        /// <summary>Taille de capture (multiples de 16 pour les encodeurs H.264), 9:16.</summary>
        public int width = 288, height = 512;
        /// <summary>Images par seconde capturées et exportées.</summary>
        public int fps = 15;
        /// <summary>Tampon circulaire « dernières secondes ».</summary>
        public float bufferSeconds = 12f;
        /// <summary>Durée maximale du montage des meilleurs moments.</summary>
        public float maxBestSeconds = 15f;
        /// <summary>Durée conservée en mémoire pour les moments forts (candidats au montage).</summary>
        public float maxRetainedSeconds = 26f;
        /// <summary>Plafond mémoire des images (index 8 bits), en Mo.</summary>
        public int memoryBudgetMb = 48;
        /// <summary>Deux moments plus proches que cet écart sont fusionnés en un seul plan (combo).</summary>
        public float mergeGapSeconds = 0.6f;
        /// <summary>Carte de fin (logo + code d'invitation), en secondes. 0 = aucune.</summary>
        public float endCardSeconds = 1.4f;
        /// <summary>GIF : images par seconde et durée max (un GIF est lourd).</summary>
        public int gifFps = 10;
        public float gifMaxSeconds = 10f;
        /// <summary>GIF : divise la taille (2 = 144x256). 1 = taille de capture.</summary>
        public int gifDownscale = 1;
        /// <summary>MP4 : débit visé (bits/s).</summary>
        public int mp4Bitrate = 1_600_000;
        /// <summary>Tramage ordonné à la quantification (évite les aplats en bandes).</summary>
        public bool dither = true;
        /// <summary>Filigrane « GOMIES » en haut à gauche.</summary>
        public bool watermark = true;

        public ClipSettings Validated()
        {
            var s = (ClipSettings)MemberwiseClone();
            s.width = Math.Max(64, s.width / 16 * 16);
            s.height = Math.Max(112, s.height / 16 * 16);
            s.fps = Math.Max(1, Math.Min(60, s.fps));
            s.gifFps = Math.Max(1, Math.Min(s.fps, s.gifFps));
            s.gifDownscale = Math.Max(1, s.gifDownscale);
            s.bufferSeconds = Math.Max(1f, s.bufferSeconds);
            s.maxBestSeconds = Math.Max(1f, s.maxBestSeconds);
            s.maxRetainedSeconds = Math.Max(s.maxBestSeconds, s.maxRetainedSeconds);
            return s;
        }

        public int FrameBytes => width * height;

        /// <summary>Nombre d'images maximal en mémoire (tampon + moments forts), borné par le budget.</summary>
        public int MaxFrames
        {
            get
            {
                long budget = (long)memoryBudgetMb * 1024 * 1024 / Math.Max(1, FrameBytes);
                long wanted = (long)Math.Ceiling((bufferSeconds + maxRetainedSeconds) * fps) + 8;
                return (int)Math.Max(fps, Math.Min(budget, wanted));
            }
        }
    }
}

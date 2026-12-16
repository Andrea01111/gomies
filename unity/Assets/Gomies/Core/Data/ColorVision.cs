using System;

namespace Gomies.Core
{
    /// <summary>Mode daltonien choisi dans les réglages (couleurs des camps adaptées).</summary>
    public enum ColorVision : byte
    {
        Normal = 0,
        /// <summary>Rouge mal perçu.</summary>
        Protanopia = 1,
        /// <summary>Vert mal perçu (le plus fréquent).</summary>
        Deuteranopia = 2,
        /// <summary>Bleu mal perçu.</summary>
        Tritanopia = 3,
    }

    /// <summary>
    /// Couleurs des camps (outline, anneau, HUD) selon le mode daltonien, en 0xRRGGBB.
    /// Normal = cyan / rose du prototype ; protanopie et deutéranopie = bleu / orange
    /// (paire d'Okabe-Ito) ; tritanopie = turquoise / rouge.
    /// </summary>
    public static class OwnerColors
    {
        //                                     You       YouDeep   Ai        AiDeep
        static readonly int[] Normal = { 0x35E0FF, 0x0FA6D6, 0xFF6FB5, 0xD2418B };
        static readonly int[] RedGreen = { 0x3D9BFF, 0x1C64C8, 0xFFA21F, 0xC86A00 };
        static readonly int[] BlueYellow = { 0x1FD1BE, 0x0C9384, 0xFF4D5E, 0xC22536 };

        static int[] Set(ColorVision v)
        {
            switch (v)
            {
                case ColorVision.Protanopia:
                case ColorVision.Deuteranopia: return RedGreen;
                case ColorVision.Tritanopia: return BlueYellow;
                default: return Normal;
            }
        }

        public static int Main(Owner o, ColorVision v) => Set(v)[o == Owner.You ? 0 : 2];
        public static int Deep(Owner o, ColorVision v) => Set(v)[o == Owner.You ? 1 : 3];
    }

    /// <summary>
    /// Simulation de la vision daltonienne (Machado, Oliveira, Fernandes 2009, sévérité 1)
    /// et écart perceptuel CIE76 : sert aux tests qui vérifient que les camps restent distincts.
    /// </summary>
    public static class ColorVisionSim
    {
        static readonly double[,] Protan = { { 0.152286, 1.052583, -0.204868 }, { 0.114503, 0.786281, 0.099216 }, { -0.003882, -0.048116, 1.051998 } };
        static readonly double[,] Deutan = { { 0.367322, 0.860646, -0.227968 }, { 0.280085, 0.672501, 0.047413 }, { -0.011820, 0.042940, 0.968881 } };
        static readonly double[,] Tritan = { { 1.255528, -0.076749, -0.178779 }, { -0.078411, 0.930809, 0.147602 }, { 0.004733, 0.691367, 0.303900 } };

        static double ToLinear(double c) => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);

        /// <summary>Couleur 0xRRGGBB → RGB linéaire telle que perçue avec le déficit <paramref name="v"/>.</summary>
        public static double[] Perceived(int rgb, ColorVision v)
        {
            var c = new[] { ToLinear(((rgb >> 16) & 0xFF) / 255.0), ToLinear(((rgb >> 8) & 0xFF) / 255.0), ToLinear((rgb & 0xFF) / 255.0) };
            double[,] m = v == ColorVision.Protanopia ? Protan : v == ColorVision.Deuteranopia ? Deutan : v == ColorVision.Tritanopia ? Tritan : null;
            if (m == null) return c;
            var r = new double[3];
            for (int i = 0; i < 3; i++)
                r[i] = Math.Max(0, Math.Min(1, m[i, 0] * c[0] + m[i, 1] * c[1] + m[i, 2] * c[2]));
            return r;
        }

        static double[] Lab(double[] lin)
        {
            double x = (0.4124 * lin[0] + 0.3576 * lin[1] + 0.1805 * lin[2]) / 0.95047;
            double y = 0.2126 * lin[0] + 0.7152 * lin[1] + 0.0722 * lin[2];
            double z = (0.0193 * lin[0] + 0.1192 * lin[1] + 0.9505 * lin[2]) / 1.08883;
            double F(double t) => t > 0.008856 ? Math.Pow(t, 1.0 / 3.0) : 7.787 * t + 16.0 / 116.0;
            double fx = F(x), fy = F(y), fz = F(z);
            return new[] { 116 * fy - 16, 500 * (fx - fy), 200 * (fy - fz) };
        }

        /// <summary>Écart CIE76 entre deux couleurs vues avec le déficit <paramref name="v"/> (≥ 20 : bien distinctes).</summary>
        public static double DeltaE(int a, int b, ColorVision v)
        {
            var la = Lab(Perceived(a, v));
            var lb = Lab(Perceived(b, v));
            double dl = la[0] - lb[0], da = la[1] - lb[1], db = la[2] - lb[2];
            return Math.Sqrt(dl * dl + da * da + db * db);
        }
    }
}

// Palette fixe de 256 couleurs : les images sont stockées en index 8 bits dès la capture
// (4x moins de mémoire que RGBA, et directement encodables en GIF). Cube 6x7x6 (le vert,
// mieux perçu, a un niveau de plus) + 3 couleurs de la charte + 1 index transparent réservé.
using System;

namespace Gomies.Clips
{
    public static class ClipPalette
    {
        public const int Size = 256;
        /// <summary>Index jamais produit par la quantification : transparent dans les GIF (pixel inchangé).</summary>
        public const byte Transparent = 255;
        public const byte Black = 0;
        /// <summary>(255,255,255) = r5*42 + g6*6 + b5.</summary>
        public const byte White = 251;
        /// <summary>Couleurs de la charte (doré des boutons, rose IA, cyan joueur).</summary>
        public const byte Gold = 252, Pink = 253, Cyan = 254;

        static readonly byte[] Rgb = Build();
        static byte[] _lut;      // RGB555 → index
        static byte[] _darken;   // index → index assombri (carte de fin)
        static byte[] _y, _u, _v;
        static readonly object Gate = new object();

        static readonly int[] Bayer =
        {
            0, 8, 2, 10,
            12, 4, 14, 6,
            3, 11, 1, 9,
            15, 7, 13, 5,
        };

        static byte[] Build()
        {
            var p = new byte[Size * 3];
            int i = 0;
            for (int r = 0; r < 6; r++)
            for (int g = 0; g < 7; g++)
            for (int b = 0; b < 6; b++)
            {
                p[i * 3] = (byte)(r * 51);
                p[i * 3 + 1] = (byte)Math.Round(g * 255 / 6.0);
                p[i * 3 + 2] = (byte)(b * 51);
                i++;
            }
            void Set(int idx, int r, int g, int b) { p[idx * 3] = (byte)r; p[idx * 3 + 1] = (byte)g; p[idx * 3 + 2] = (byte)b; }
            Set(Gold, 255, 201, 60);
            Set(Pink, 255, 111, 181);
            Set(Cyan, 47, 211, 255);
            Set(Transparent, 0, 0, 0);
            return p;
        }

        /// <summary>Table RGB (768 octets), index 255 inclus (noir).</summary>
        public static byte[] RgbTable => Rgb;

        public static void Color(byte index, out byte r, out byte g, out byte b)
        {
            r = Rgb[index * 3]; g = Rgb[index * 3 + 1]; b = Rgb[index * 3 + 2];
        }

        /// <summary>Index le plus proche (distance pondérée 2/4/3, proche de la perception).</summary>
        public static byte Nearest(int r, int g, int b)
        {
            int best = 0, bestD = int.MaxValue;
            for (int i = 0; i < Transparent; i++)
            {
                int dr = r - Rgb[i * 3], dg = g - Rgb[i * 3 + 1], db = b - Rgb[i * 3 + 2];
                int d = 2 * dr * dr + 4 * dg * dg + 3 * db * db;
                if (d < bestD) { bestD = d; best = i; }
            }
            return (byte)best;
        }

        static void EnsureTables()
        {
            if (_lut != null) return;
            lock (Gate)
            {
                if (_lut != null) return;
                var lut = new byte[32768];
                for (int c = 0; c < 32768; c++)
                {
                    int r = (c >> 10) & 31, g = (c >> 5) & 31, b = c & 31;
                    lut[c] = Nearest((r << 3) | (r >> 2), (g << 3) | (g >> 2), (b << 3) | (b >> 2));
                }
                var dk = new byte[Size];
                var y = new byte[Size]; var u = new byte[Size]; var v = new byte[Size];
                for (int i = 0; i < Size; i++)
                {
                    int r = Rgb[i * 3], g = Rgb[i * 3 + 1], b = Rgb[i * 3 + 2];
                    dk[i] = i == Transparent ? Transparent : Nearest(r * 35 / 100, g * 35 / 100, b * 40 / 100 + 12);
                    // BT.601 « limited range », ce qu'attendent MediaCodec / AVFoundation
                    y[i] = Clamp(16 + (66 * r + 129 * g + 25 * b + 128) / 256);
                    u[i] = Clamp(128 + (-38 * r - 74 * g + 112 * b + 128) / 256);
                    v[i] = Clamp(128 + (112 * r - 94 * g - 18 * b + 128) / 256);
                }
                _darken = dk; _y = y; _u = u; _v = v;
                _lut = lut;
            }
        }

        static byte Clamp(int x) => (byte)(x < 0 ? 0 : x > 255 ? 255 : x);

        public static byte Darken(byte index) { EnsureTables(); return _darken[index]; }
        public static byte[] YTable { get { EnsureTables(); return _y; } }
        public static byte[] UTable { get { EnsureTables(); return _u; } }
        public static byte[] VTable { get { EnsureTables(); return _v; } }

        public static byte Lookup(int r, int g, int b)
        {
            EnsureTables();
            return _lut[((r >> 3) << 10) | ((g >> 3) << 5) | (b >> 3)];
        }

        /// <summary>
        /// Recadre au centre (ratio de la destination), échantillonne au plus proche et quantifie.
        /// rgba : sw x sh, lignes de bas en haut si bottomUp (lecture GPU). dst : dw x dh, lignes de haut en bas.
        /// </summary>
        public static void Quantize(byte[] rgba, int sw, int sh, bool bottomUp, byte[] dst, int dw, int dh, bool dither)
        {
            if (rgba == null || rgba.Length < sw * sh * 4) throw new ArgumentException("Image source trop petite");
            if (dst == null || dst.Length < dw * dh) throw new ArgumentException("Destination trop petite");
            EnsureTables();
            var lut = _lut;

            // zone source au ratio de la destination, centrée
            double dstRatio = (double)dw / dh, srcRatio = (double)sw / sh;
            double cw = sw, ch = sh;
            if (srcRatio > dstRatio) cw = sh * dstRatio; else ch = sw / dstRatio;
            double ox = (sw - cw) * 0.5, oy = (sh - ch) * 0.5;
            double sx = cw / dw, sy = ch / dh;

            var xs = new int[dw];
            for (int x = 0; x < dw; x++) xs[x] = Math.Min(sw - 1, (int)(ox + (x + 0.5) * sx)) * 4;

            for (int y = 0; y < dh; y++)
            {
                int srcY = Math.Min(sh - 1, (int)(oy + (y + 0.5) * sy));
                if (bottomUp) srcY = sh - 1 - srcY;
                int row = srcY * sw * 4;
                int o = y * dw;
                int by = (y & 3) << 2;
                for (int x = 0; x < dw; x++)
                {
                    int s = row + xs[x];
                    int r = rgba[s], g = rgba[s + 1], b = rgba[s + 2];
                    if (dither)
                    {
                        int d = (Bayer[by | (x & 3)] * 5 >> 1) - 19; // -19..+18
                        r += d; g += d; b += d;
                        r = r < 0 ? 0 : r > 255 ? 255 : r;
                        g = g < 0 ? 0 : g > 255 ? 255 : g;
                        b = b < 0 ? 0 : b > 255 ? 255 : b;
                    }
                    dst[o + x] = lut[((r >> 3) << 10) | ((g >> 3) << 5) | (b >> 3)];
                }
            }
        }
    }
}

// Police bitmap 5x7 pour graver le filigrane, les bandeaux et la carte de fin directement
// dans les images indexées (pas de dépendance au rendu Unity : identique en test et sur mobile).
using System.Collections.Generic;
using System.Text;

namespace Gomies.Clips
{
    public static class PixelFont
    {
        public const int GlyphW = 5, GlyphH = 7, Advance = 6;

        // 7 lignes de 5 bits par glyphe (bit 4 = colonne de gauche)
        static readonly Dictionary<char, byte[]> Glyphs = new Dictionary<char, byte[]>
        {
            ['A'] = new byte[] { 14, 17, 17, 31, 17, 17, 17 },
            ['B'] = new byte[] { 30, 17, 17, 30, 17, 17, 30 },
            ['C'] = new byte[] { 14, 17, 16, 16, 16, 17, 14 },
            ['D'] = new byte[] { 30, 17, 17, 17, 17, 17, 30 },
            ['E'] = new byte[] { 31, 16, 16, 30, 16, 16, 31 },
            ['F'] = new byte[] { 31, 16, 16, 30, 16, 16, 16 },
            ['G'] = new byte[] { 14, 17, 16, 23, 17, 17, 15 },
            ['H'] = new byte[] { 17, 17, 17, 31, 17, 17, 17 },
            ['I'] = new byte[] { 14, 4, 4, 4, 4, 4, 14 },
            ['J'] = new byte[] { 7, 2, 2, 2, 2, 18, 12 },
            ['K'] = new byte[] { 17, 18, 20, 24, 20, 18, 17 },
            ['L'] = new byte[] { 16, 16, 16, 16, 16, 16, 31 },
            ['M'] = new byte[] { 17, 27, 21, 21, 17, 17, 17 },
            ['N'] = new byte[] { 17, 17, 25, 21, 19, 17, 17 },
            ['O'] = new byte[] { 14, 17, 17, 17, 17, 17, 14 },
            ['P'] = new byte[] { 30, 17, 17, 30, 16, 16, 16 },
            ['Q'] = new byte[] { 14, 17, 17, 17, 21, 18, 13 },
            ['R'] = new byte[] { 30, 17, 17, 30, 20, 18, 17 },
            ['S'] = new byte[] { 15, 16, 16, 14, 1, 1, 30 },
            ['T'] = new byte[] { 31, 4, 4, 4, 4, 4, 4 },
            ['U'] = new byte[] { 17, 17, 17, 17, 17, 17, 14 },
            ['V'] = new byte[] { 17, 17, 17, 17, 17, 10, 4 },
            ['W'] = new byte[] { 17, 17, 17, 21, 21, 21, 10 },
            ['X'] = new byte[] { 17, 17, 10, 4, 10, 17, 17 },
            ['Y'] = new byte[] { 17, 17, 10, 4, 4, 4, 4 },
            ['Z'] = new byte[] { 31, 1, 2, 4, 8, 16, 31 },
            ['0'] = new byte[] { 14, 17, 19, 21, 25, 17, 14 },
            ['1'] = new byte[] { 4, 12, 4, 4, 4, 4, 14 },
            ['2'] = new byte[] { 14, 17, 1, 2, 4, 8, 31 },
            ['3'] = new byte[] { 31, 2, 4, 2, 1, 17, 14 },
            ['4'] = new byte[] { 2, 6, 10, 18, 31, 2, 2 },
            ['5'] = new byte[] { 31, 16, 30, 1, 1, 17, 14 },
            ['6'] = new byte[] { 6, 8, 16, 30, 17, 17, 14 },
            ['7'] = new byte[] { 31, 1, 2, 4, 8, 8, 8 },
            ['8'] = new byte[] { 14, 17, 17, 14, 17, 17, 14 },
            ['9'] = new byte[] { 14, 17, 17, 15, 1, 2, 12 },
            [' '] = new byte[] { 0, 0, 0, 0, 0, 0, 0 },
            ['-'] = new byte[] { 0, 0, 0, 31, 0, 0, 0 },
            ['!'] = new byte[] { 4, 4, 4, 4, 4, 0, 4 },
            ['?'] = new byte[] { 14, 17, 1, 2, 4, 0, 4 },
            [':'] = new byte[] { 0, 12, 12, 0, 12, 12, 0 },
            ['.'] = new byte[] { 0, 0, 0, 0, 0, 12, 12 },
            ['/'] = new byte[] { 0, 1, 2, 4, 8, 16, 0 },
            ['\''] = new byte[] { 4, 4, 8, 0, 0, 0, 0 },
            ['#'] = new byte[] { 10, 10, 31, 10, 31, 10, 10 },
            ['+'] = new byte[] { 0, 4, 4, 31, 4, 4, 0 },
        };

        /// <summary>Majuscules sans accents, caractères inconnus remplacés par une espace.</summary>
        public static string Normalize(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var sb = new StringBuilder(text.Length);
            foreach (var raw in text.Normalize(NormalizationForm.FormD))
            {
                if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(raw) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
                char c = char.ToUpperInvariant(raw);
                if (c == '’') c = '\'';
                sb.Append(Glyphs.ContainsKey(c) ? c : ' ');
            }
            return sb.ToString();
        }

        public static int Measure(string text, int scale) => text.Length == 0 ? 0 : (text.Length * Advance - 1) * scale;

        /// <summary>Grave le texte (déjà normalisé ou non) dans une image indexée, avec un contour d'1 pixel x scale.</summary>
        public static void Draw(byte[] img, int w, int h, string text, int x, int y, int scale, byte color, byte outline = ClipPalette.Black)
        {
            text = Normalize(text);
            if (outline != ClipPalette.Transparent)
                for (int oy = -1; oy <= 1; oy++)
                for (int ox = -1; ox <= 1; ox++)
                    if (ox != 0 || oy != 0) Stamp(img, w, h, text, x + ox * scale, y + oy * scale, scale, outline);
            Stamp(img, w, h, text, x, y, scale, color);
        }

        /// <summary>Plus grande échelle (≤ wanted) pour que le texte tienne dans maxWidth pixels.</summary>
        public static int Fit(string text, int wanted, int maxWidth)
        {
            text = Normalize(text);
            int scale = System.Math.Max(1, wanted);
            while (scale > 1 && Measure(text, scale) > maxWidth) scale--;
            return scale;
        }

        /// <summary>Texte centré horizontalement (échelle réduite s'il dépasse 86 % de la largeur). Renvoie l'échelle utilisée.</summary>
        public static int DrawCentered(byte[] img, int w, int h, string text, int y, int scale, byte color, byte outline = ClipPalette.Black)
        {
            text = Normalize(text);
            scale = Fit(text, scale, w * 86 / 100);
            Draw(img, w, h, text, (w - Measure(text, scale)) / 2, y, scale, color, outline);
            return scale;
        }

        static void Stamp(byte[] img, int w, int h, string text, int x0, int y0, int scale, byte color)
        {
            for (int i = 0; i < text.Length; i++)
            {
                var g = Glyphs[text[i]];
                int gx = x0 + i * Advance * scale;
                for (int row = 0; row < GlyphH; row++)
                {
                    int bits = g[row];
                    if (bits == 0) continue;
                    for (int col = 0; col < GlyphW; col++)
                    {
                        if ((bits & (16 >> col)) == 0) continue;
                        int px = gx + col * scale, py = y0 + row * scale;
                        for (int sy = 0; sy < scale; sy++)
                        {
                            int yy = py + sy;
                            if ((uint)yy >= (uint)h) continue;
                            int o = yy * w;
                            for (int sx = 0; sx < scale; sx++)
                            {
                                int xx = px + sx;
                                if ((uint)xx < (uint)w) img[o + xx] = color;
                            }
                        }
                    }
                }
            }
        }
    }
}

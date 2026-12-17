// Montage prêt à encoder : suite d'images à cadence fixe tirée des plans retenus,
// + bandeau du moment fort, filigrane et carte de fin (code d'invitation) gravés à la lecture.
// Tient une référence sur chaque image utilisée : la capture peut continuer pendant l'export.
using System;
using System.Collections.Generic;

namespace Gomies.Clips
{
    /// <summary>Textes gravés dans le clip.</summary>
    public sealed class ClipOverlay
    {
        public bool watermark = true;
        /// <summary>Durée du bandeau en début de plan (s).</summary>
        public float bannerSeconds = 1.6f;
        /// <summary>Carte de fin : titre, accroche, code (ex. "ABCD-EFGH"), lien court.</summary>
        public string endTitle = "GOMIES";
        public string endLine = ClipText.T("clip.end_line", "Rejoins-moi !");
        public string code = "";
        public string link = "";
        public float endCardSeconds = 1.4f;
    }

    public sealed class ClipReel : IDisposable
    {
        struct Slot { public IndexedFrame frame; public string banner; }

        readonly FrameStore _store;
        readonly List<Slot> _slots = new List<Slot>();
        readonly HashSet<IndexedFrame> _held = new HashSet<IndexedFrame>();
        readonly ClipOverlay _overlay;
        readonly int _srcW, _srcH, _scale;
        readonly int _endFrames;
        byte[] _scratch;
        bool _disposed;

        /// <summary>Taille de sortie (capture / downscale).</summary>
        public int Width { get; }
        public int Height { get; }
        public int Fps { get; }
        /// <summary>Images de contenu + images de la carte de fin.</summary>
        public int Count => _slots.Count + _endFrames;
        public int ContentFrames => _slots.Count;
        public float Seconds => Count / (float)Fps;

        public ClipReel(FrameStore store, IList<ClipSpan> spans, int srcW, int srcH, int fps, int downscale, ClipOverlay overlay)
        {
            _store = store;
            _srcW = srcW; _srcH = srcH;
            _scale = Math.Max(1, downscale);
            Width = srcW / _scale / 2 * 2;
            Height = srcH / _scale / 2 * 2;
            Fps = Math.Max(1, fps);
            _overlay = overlay ?? new ClipOverlay();

            double step = 1.0 / Fps;
            double maxGap = 2.5 / Fps + 0.05;
            foreach (var sp in spans)
            {
                int n = Math.Max(1, (int)Math.Round(sp.Duration * Fps));
                for (int i = 0; i < n; i++)
                {
                    double t = sp.start + i * step;
                    var f = store.Nearest(t);
                    if (f == null || f.pixels == null || Math.Abs(f.time - t) > maxGap) continue; // trou de capture
                    if (_held.Add(f)) store.Acquire(f);
                    bool banner = !string.IsNullOrEmpty(sp.label) && i * step < _overlay.bannerSeconds;
                    _slots.Add(new Slot { frame = f, banner = banner ? sp.label : null });
                }
            }
            _endFrames = _slots.Count > 0 && _overlay.endCardSeconds > 0 ? (int)Math.Round(_overlay.endCardSeconds * Fps) : 0;
        }

        /// <summary>Image i en index de palette (Width x Height, lignes de haut en bas).</summary>
        public void ReadIndexed(int i, byte[] dst)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(ClipReel));
            if ((uint)i >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(i));
            if (dst.Length < Width * Height) throw new ArgumentException("Destination trop petite");

            bool end = i >= _slots.Count;
            var slot = end ? _slots[_slots.Count - 1] : _slots[i];
            Copy(slot.frame.pixels, dst);

            if (end)
            {
                DrawEndCard(dst, i - _slots.Count);
                return;
            }
            int s = Math.Max(1, Width / 144);
            if (_overlay.watermark) PixelFont.Draw(dst, Width, Height, "GOMIES", 4 * s, 4 * s, s, ClipPalette.White);
            if (slot.banner != null) PixelFont.DrawCentered(dst, Width, Height, slot.banner, Height / 7, 2 * s, ClipPalette.Gold);
        }

        void Copy(byte[] src, byte[] dst)
        {
            if (_scale == 1 && Width == _srcW && Height == _srcH) { Buffer.BlockCopy(src, 0, dst, 0, Width * Height); return; }
            for (int y = 0; y < Height; y++)
            {
                int so = (y * _scale) * _srcW, o = y * Width;
                for (int x = 0; x < Width; x++) dst[o + x] = src[so + x * _scale];
            }
        }

        void DrawEndCard(byte[] img, int k)
        {
            int n = Width * Height;
            for (int p = 0; p < n; p++) img[p] = ClipPalette.Darken(img[p]);
            int s = Math.Max(1, Width / 144);
            int ts = PixelFont.Fit(_overlay.endTitle, 6 * s, Width * 72 / 100);
            // le titre « tombe » en place sur les premières images, comme un Gomie qui atterrit
            int drop = Math.Max(0, 6 - k) * 5 * s;
            int y = Height * 28 / 100;
            PixelFont.DrawCentered(img, Width, Height, _overlay.endTitle, y - drop, ts, ClipPalette.Gold);
            y += PixelFont.GlyphH * ts + 12 * s;
            int ls = PixelFont.DrawCentered(img, Width, Height, _overlay.endLine, y, 2 * s, ClipPalette.White);
            y += PixelFont.GlyphH * ls;
            if (!string.IsNullOrEmpty(_overlay.code))
            {
                y += 14 * s;
                int cs = PixelFont.DrawCentered(img, Width, Height, ClipText.T("clip.code", "Code"), y, s + s / 2, ClipPalette.Cyan);
                y += PixelFont.GlyphH * cs + 5 * s;
                PixelFont.DrawCentered(img, Width, Height, _overlay.code, y, 3 * s, ClipPalette.White, ClipPalette.Pink);
            }
            if (!string.IsNullOrEmpty(_overlay.link))
                PixelFont.DrawCentered(img, Width, Height, _overlay.link, Height - PixelFont.GlyphH * s - 14 * s, s, ClipPalette.White);
        }

        byte[] Scratch() => _scratch ??= new byte[Width * Height];

        /// <summary>RGBA 8 bits, lignes de haut en bas.</summary>
        public void ReadRgba(int i, byte[] dst, bool bgra = false)
        {
            var idx = Scratch();
            ReadIndexed(i, idx);
            var pal = ClipPalette.RgbTable;
            int n = Width * Height;
            for (int p = 0, o = 0; p < n; p++, o += 4)
            {
                int c = idx[p] * 3;
                dst[o] = pal[bgra ? c + 2 : c];
                dst[o + 1] = pal[c + 1];
                dst[o + 2] = pal[bgra ? c : c + 2];
                dst[o + 3] = 255;
            }
        }

        /// <summary>YUV 4:2:0 planaire (I420) : y = W*H, u et v = W/2 * H/2 (moyenne des 4 pixels).</summary>
        public void ReadI420(int i, byte[] y, byte[] u, byte[] v)
        {
            var idx = Scratch();
            ReadIndexed(i, idx);
            var ty = ClipPalette.YTable; var tu = ClipPalette.UTable; var tv = ClipPalette.VTable;
            int w = Width, h = Height, cw = w / 2;
            for (int p = 0; p < w * h; p++) y[p] = ty[idx[p]];
            for (int cy = 0; cy < h / 2; cy++)
            {
                int r0 = cy * 2 * w, r1 = r0 + w;
                for (int cx = 0; cx < cw; cx++)
                {
                    int a = idx[r0 + 2 * cx], b = idx[r0 + 2 * cx + 1], c = idx[r1 + 2 * cx], d = idx[r1 + 2 * cx + 1];
                    u[cy * cw + cx] = (byte)((tu[a] + tu[b] + tu[c] + tu[d] + 2) >> 2);
                    v[cy * cw + cx] = (byte)((tv[a] + tv[b] + tv[c] + tv[d] + 2) >> 2);
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var f in _held) _store.Release(f);
            _held.Clear();
        }
    }
}

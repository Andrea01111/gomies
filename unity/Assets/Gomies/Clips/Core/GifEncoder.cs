// Encodeur GIF89a en C# pur (toutes plateformes, aucun plugin) : palette globale fixe,
// boucle infinie, et pour chaque image seul le rectangle qui a changé, les pixels identiques
// à l'image précédente devenant transparents (fichier 3 à 6x plus léger sur un clip de jeu).
using System;
using System.IO;
using System.Threading;

namespace Gomies.Clips
{
    public sealed class GifEncoder
    {
        readonly Stream _out;
        readonly int _w, _h;
        byte[] _prev;
        byte[] _work;
        readonly Lzw _lzw = new Lzw();
        bool _finished;

        public int FramesWritten { get; private set; }

        public GifEncoder(Stream output, int width, int height, int loops = 0)
        {
            if (width <= 0 || height <= 0 || width > 65535 || height > 65535) throw new ArgumentOutOfRangeException(nameof(width));
            _out = output; _w = width; _h = height;

            WriteAscii("GIF89a");
            U16(_w); U16(_h);
            _out.WriteByte(0xF7);          // table globale, 8 bits/couleur, 256 entrées
            _out.WriteByte(0);             // fond
            _out.WriteByte(0);             // ratio
            _out.Write(ClipPalette.RgbTable, 0, ClipPalette.Size * 3);

            // NETSCAPE2.0 : boucle
            _out.WriteByte(0x21); _out.WriteByte(0xFF); _out.WriteByte(11);
            WriteAscii("NETSCAPE2.0");
            _out.WriteByte(3); _out.WriteByte(1); U16(loops); _out.WriteByte(0);
        }

        /// <summary>Ajoute une image indexée (W x H). delayCs = durée en centièmes de seconde.</summary>
        public void AddFrame(byte[] indices, int delayCs)
        {
            if (_finished) throw new InvalidOperationException("GIF déjà terminé");
            int x0 = 0, y0 = 0, x1 = _w - 1, y1 = _h - 1;
            bool useTransparency = false;
            byte[] data = indices;
            int rw = _w, rh = _h;

            if (_prev != null)
            {
                // rectangle des changements
                x0 = _w; y0 = _h; x1 = -1; y1 = -1;
                for (int y = 0; y < _h; y++)
                {
                    int o = y * _w;
                    for (int x = 0; x < _w; x++)
                    {
                        if (indices[o + x] == _prev[o + x]) continue;
                        if (x < x0) x0 = x;
                        if (x > x1) x1 = x;
                        if (y < y0) y0 = y;
                        y1 = y;
                    }
                }
                if (x1 < 0) { x0 = y0 = 0; x1 = y1 = 0; } // image identique : 1 pixel transparent
                rw = x1 - x0 + 1; rh = y1 - y0 + 1;
                _work ??= new byte[_w * _h];
                data = _work;
                useTransparency = true;
                for (int y = 0; y < rh; y++)
                {
                    int so = (y0 + y) * _w + x0, o = y * rw;
                    for (int x = 0; x < rw; x++)
                    {
                        byte c = indices[so + x];
                        data[o + x] = c == _prev[so + x] ? ClipPalette.Transparent : c;
                    }
                }
            }

            // Graphic Control Extension : disposition 1 (laisser en place), transparence éventuelle
            _out.WriteByte(0x21); _out.WriteByte(0xF9); _out.WriteByte(4);
            _out.WriteByte((byte)((1 << 2) | (useTransparency ? 1 : 0)));
            U16(Math.Max(2, delayCs));
            _out.WriteByte(ClipPalette.Transparent);
            _out.WriteByte(0);

            // Image Descriptor (pas de table locale)
            _out.WriteByte(0x2C);
            U16(x0); U16(y0); U16(rw); U16(rh);
            _out.WriteByte(0);

            _lzw.Encode(_out, data, rw * rh, 8);

            _prev ??= new byte[_w * _h];
            Buffer.BlockCopy(indices, 0, _prev, 0, _w * _h);
            FramesWritten++;
        }

        public void Finish()
        {
            if (_finished) return;
            _finished = true;
            _out.WriteByte(0x3B);
            _out.Flush();
        }

        void U16(int v) { _out.WriteByte((byte)(v & 0xFF)); _out.WriteByte((byte)((v >> 8) & 0xFF)); }

        void WriteAscii(string s) { foreach (char c in s) _out.WriteByte((byte)c); }

        /// <summary>Encode un montage entier dans un flux (synchrone ; à lancer hors du thread principal).</summary>
        public static int Encode(ClipReel reel, Stream output, IProgress<float> progress = null, CancellationToken ct = default)
        {
            var enc = new GifEncoder(output, reel.Width, reel.Height);
            var buf = new byte[reel.Width * reel.Height];
            // délais en centièmes cumulés sans dérive (10 i/s = 10 cs ; 15 i/s = 7/7/6…)
            double acc = 0;
            int emitted = 0;
            for (int i = 0; i < reel.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                reel.ReadIndexed(i, buf);
                acc += 100.0 / reel.Fps;
                int delay = (int)Math.Round(acc) - emitted;
                emitted += delay;
                enc.AddFrame(buf, delay);
                progress?.Report((i + 1) / (float)reel.Count);
            }
            enc.Finish();
            return enc.FramesWritten;
        }

        /// <summary>
        /// Compression LZW du GIF (codes de longueur variable, table de 4096, hachage ouvert
        /// façon « compress » d'Unix), écrite en sous-blocs de 255 octets.
        /// </summary>
        sealed class Lzw
        {
            const int Bits = 12, MaxCode = 1 << Bits, HSize = 5003;
            readonly int[] _hashKey = new int[HSize];
            readonly int[] _hashCode = new int[HSize];
            readonly byte[] _block = new byte[256];
            int _blockLen;
            int _acc, _accBits;
            Stream _s;

            public void Encode(Stream s, byte[] data, int length, int minCodeSize)
            {
                _s = s;
                _blockLen = 0; _acc = 0; _accBits = 0;
                s.WriteByte((byte)minCodeSize);

                int clear = 1 << minCodeSize, eoi = clear + 1;
                int codeSize = minCodeSize + 1;
                int next = clear + 2;
                Reset();
                Emit(clear, codeSize);

                if (length > 0)
                {
                    int prefix = data[0];
                    for (int i = 1; i < length; i++)
                    {
                        int c = data[i];
                        int key = (c << Bits) | prefix;
                        int h = ((c << 4) ^ prefix) % HSize;
                        if (h < 0) h += HSize;
                        int found = -1;
                        while (_hashKey[h] != -1)
                        {
                            if (_hashKey[h] == key) { found = _hashCode[h]; break; }
                            h = h + 1 == HSize ? 0 : h + 1;
                        }
                        if (found >= 0) { prefix = found; continue; }

                        Emit(prefix, codeSize);
                        if (next < MaxCode)
                        {
                            _hashKey[h] = key; _hashCode[h] = next;
                            // le décodeur passe à codeSize+1 dès que next atteint 2^codeSize
                            if (next == 1 << codeSize && codeSize < Bits) codeSize++;
                            next++;
                        }
                        else
                        {
                            Emit(clear, codeSize);
                            Reset();
                            codeSize = minCodeSize + 1;
                            next = clear + 2;
                        }
                        prefix = c;
                    }
                    Emit(prefix, codeSize);
                }
                Emit(eoi, codeSize);
                if (_accBits > 0) Byte((byte)(_acc & 0xFF));
                FlushBlock();
                s.WriteByte(0); // fin des sous-blocs
            }

            void Reset() { for (int i = 0; i < HSize; i++) _hashKey[i] = -1; }

            void Emit(int code, int size)
            {
                _acc |= code << _accBits;
                _accBits += size;
                while (_accBits >= 8)
                {
                    Byte((byte)(_acc & 0xFF));
                    _acc >>= 8;
                    _accBits -= 8;
                }
            }

            void Byte(byte b)
            {
                _block[_blockLen++] = b;
                if (_blockLen == 255) FlushBlock();
            }

            void FlushBlock()
            {
                if (_blockLen == 0) return;
                _s.WriteByte((byte)_blockLen);
                _s.Write(_block, 0, _blockLen);
                _blockLen = 0;
            }
        }
    }
}

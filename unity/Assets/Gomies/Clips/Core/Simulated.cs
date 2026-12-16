// Adaptateurs simulés (C# pur) : capture synthétique et feuille de partage factice.
// Servent aux tests hors éditeur, à l'éditeur sans GPU et au banc d'essai.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Gomies.Core;

namespace Gomies.Clips
{
    /// <summary>
    /// Capture simulée : Tick(t) produit une image RGBA (ciel en dégradé + bonbons qui rebondissent)
    /// à la taille demandée. Déterministe : même t = même image.
    /// </summary>
    public sealed class SimulatedClipCapture : IClipCapture
    {
        Action<ClipFrame> _sink;
        int _w, _h;
        byte[] _rgba;

        public bool IsSupported { get; set; } = true;
        public bool Running => _sink != null;
        /// <summary>Simule une lecture GPU (lignes de bas en haut).</summary>
        public bool BottomUp = true;

        public bool Begin(int width, int height, int fps, Action<ClipFrame> sink)
        {
            if (!IsSupported) return false;
            _w = width; _h = height; _sink = sink;
            _rgba = new byte[width * height * 4];
            return true;
        }

        public void End() => _sink = null;

        public void Tick(double time)
        {
            var sink = _sink;
            if (sink == null) return;
            Render(time, _rgba, _w, _h, BottomUp);
            sink(new ClipFrame { time = time, width = _w, height = _h, rgba = _rgba, bottomUp = BottomUp });
        }

        public static void Render(double t, byte[] rgba, int w, int h, bool bottomUp)
        {
            for (int y = 0; y < h; y++)
            {
                int row = bottomUp ? h - 1 - y : y;
                int sky = 255 * y / Math.Max(1, h - 1);
                for (int x = 0; x < w; x++)
                {
                    int o = (row * w + x) * 4;
                    rgba[o] = (byte)(60 + sky / 3);
                    rgba[o + 1] = (byte)(40 + sky / 4);
                    rgba[o + 2] = (byte)(140 + sky / 3);
                    rgba[o + 3] = 255;
                }
            }
            // 3 bonbons
            for (int k = 0; k < 3; k++)
            {
                double ph = t * (1.3 + 0.4 * k) + k * 2.1;
                int cx = (int)(w * (0.25 + 0.25 * k));
                int cy = (int)(h * (0.35 + 0.3 * Math.Abs(Math.Sin(ph))));
                int r = w / 10 + k * 4;
                byte cr = (byte)(k == 0 ? 255 : k == 1 ? 47 : 255), cg = (byte)(k == 0 ? 111 : k == 1 ? 211 : 201), cb = (byte)(k == 0 ? 181 : k == 1 ? 255 : 60);
                for (int y = Math.Max(0, cy - r); y < Math.Min(h, cy + r); y++)
                for (int x = Math.Max(0, cx - r); x < Math.Min(w, cx + r); x++)
                {
                    int dx = x - cx, dy = y - cy;
                    if (dx * dx + dy * dy > r * r) continue;
                    int row = bottomUp ? h - 1 - y : y;
                    int o = (row * w + x) * 4;
                    rgba[o] = cr; rgba[o + 1] = cg; rgba[o + 2] = cb;
                }
            }
        }
    }

    /// <summary>Feuille de partage factice : garde les demandes, renvoie Outcome.</summary>
    public sealed class SimulatedShareSheet : IShareSheet
    {
        public readonly List<ShareRequest> Requests = new List<ShareRequest>();
        public ShareOutcome Outcome = ShareOutcome.Shared;
        public bool IsAvailable { get; set; } = true;

        public Task<ShareOutcome> Share(ShareRequest request)
        {
            if (!IsAvailable) return Task.FromResult(ShareOutcome.Unavailable);
            Requests.Add(request);
            return Task.FromResult(Outcome);
        }
    }
}

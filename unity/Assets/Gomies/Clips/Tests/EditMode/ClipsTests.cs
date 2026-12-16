using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gomies.Core;
using NUnit.Framework;

namespace Gomies.Clips.Tests
{
    public class PaletteTests
    {
        [Test]
        public void ExactColorsMapToThemselves()
        {
            Assert.AreEqual(ClipPalette.White, ClipPalette.Lookup(255, 255, 255));
            Assert.AreEqual(ClipPalette.Black, ClipPalette.Lookup(0, 0, 0));
            ClipPalette.Color(ClipPalette.White, out var r, out var g, out var b);
            Assert.AreEqual((255, 255, 255), (r, g, b));
        }

        [Test]
        public void QuantizeNeverProducesTransparentIndex()
        {
            var rng = new Random(3);
            var rgba = new byte[64 * 64 * 4];
            rng.NextBytes(rgba);
            var dst = new byte[32 * 32];
            ClipPalette.Quantize(rgba, 64, 64, false, dst, 32, 32, true);
            Assert.IsFalse(dst.Contains(ClipPalette.Transparent));
        }

        [Test]
        public void QuantizeCropsCenterToPortraitAndFlipsGpuRows()
        {
            // source paysage 160x90 : bandes gauche rouge, centre vert, droite bleu ; ligne du haut (GPU : dernière) blanche
            int sw = 160, sh = 90;
            var rgba = new byte[sw * sh * 4];
            for (int y = 0; y < sh; y++)
            for (int x = 0; x < sw; x++)
            {
                int o = (y * sw + x) * 4;
                bool top = y >= sh - 3; // bottomUp : les dernières lignes mémoire sont le haut de l'image
                if (top) { rgba[o] = rgba[o + 1] = rgba[o + 2] = 255; }
                else if (x < 50) rgba[o] = 255;
                else if (x < 110) rgba[o + 1] = 255;
                else rgba[o + 2] = 255;
                rgba[o + 3] = 255;
            }
            int dw = 18, dh = 32;
            var dst = new byte[dw * dh];
            ClipPalette.Quantize(rgba, sw, sh, true, dst, dw, dh, false);
            byte green = ClipPalette.Lookup(0, 255, 0);
            Assert.AreEqual(ClipPalette.White, dst[dw / 2], "haut de l'image en première ligne");
            for (int y = 1; y < dh; y++)
            for (int x = 0; x < dw; x++)
                Assert.AreEqual(green, dst[y * dw + x], "seul le centre (vert) est gardé au ratio 9:16");
        }

        [Test]
        public void I420OfWhiteIsLimitedRangeWhite()
        {
            Assert.AreEqual(235, ClipPalette.YTable[ClipPalette.White]);
            Assert.AreEqual(128, ClipPalette.UTable[ClipPalette.White], 1);
            Assert.AreEqual(128, ClipPalette.VTable[ClipPalette.White], 1);
            Assert.AreEqual(16, ClipPalette.YTable[ClipPalette.Black]);
        }
    }

    public class HighlightTests
    {
        static readonly ClipSettings S = new ClipSettings().Validated();

        static HighlightMark M(HighlightKind k, double t, int v = 0) =>
            new HighlightMark { kind = k, time = t, value = v, score = HighlightRules.Score(k, v), label = HighlightRules.Label(k, v) };

        [Test]
        public void HigherTiersScoreMore()
        {
            float prev = 0;
            for (int t = 1; t < Tiers.FinalTier; t++)
            {
                float s = HighlightRules.Score(HighlightKind.Fusion, t);
                Assert.Greater(s, prev);
                prev = s;
            }
            Assert.Greater(HighlightRules.Score(HighlightKind.Fusion, Tiers.FinalTier), HighlightRules.Score(HighlightKind.Victory, 0));
        }

        [Test]
        public void CloseMomentsMergeIntoComboShot()
        {
            var p = new HighlightReelPlanner();
            p.Add(M(HighlightKind.Fusion, 10, 2), 0, S);
            p.Add(M(HighlightKind.Fusion, 11, 3), 0, S);
            p.Add(M(HighlightKind.Fusion, 30, 1), 0, S);
            Assert.AreEqual(2, p.Segments.Count);
            var combo = p.Segments[0];
            Assert.AreEqual(2, combo.marks);
            Assert.AreEqual(3, combo.best.value);
            Assert.Greater(combo.score, HighlightRules.Score(HighlightKind.Fusion, 2) + HighlightRules.Score(HighlightKind.Fusion, 3));
        }

        [Test]
        public void RetentionBudgetDropsWeakestButKeepsVictory()
        {
            var s = new ClipSettings { maxBestSeconds = 6, maxRetainedSeconds = 10 }.Validated();
            var p = new HighlightReelPlanner();
            p.Add(M(HighlightKind.Victory, 100), 0, s);
            for (int i = 0; i < 8; i++) p.Add(M(HighlightKind.Spell, 10 + i * 10), 0, s);
            p.Add(M(HighlightKind.Fusion, 85, 4), 0, s);
            Assert.LessOrEqual(p.RetainedSeconds, s.maxRetainedSeconds + 1e-6);
            Assert.IsTrue(p.Segments.Any(x => x.best.kind == HighlightKind.Victory));
            Assert.IsTrue(p.Segments.Any(x => x.best.kind == HighlightKind.Fusion));
        }

        [Test]
        public void PlanFitsBudgetIsChronologicalAndClampedToFrames()
        {
            var p = new HighlightReelPlanner();
            p.Add(M(HighlightKind.Kill, 5), 0, S);
            p.Add(M(HighlightKind.Fusion, 20, 5), 0, S);
            p.Add(M(HighlightKind.Victory, 40), 0, S);
            p.Add(M(HighlightKind.Perfect, 60), 0, S);
            var plan = p.PlanBest(1, 41, 10);
            Assert.LessOrEqual(plan.Sum(x => x.Duration), 10 + 1e-6);
            for (int i = 1; i < plan.Count; i++) Assert.Less(plan[i - 1].start, plan[i].start);
            Assert.IsTrue(plan.All(x => x.start >= 1 && x.end <= 41));
            Assert.IsTrue(plan.Any(x => x.label == "Victoire !"), "la victoire est prioritaire");
        }

        [Test]
        public void LongSingleShotIsTrimmedAroundItsPeak()
        {
            var p = new HighlightReelPlanner();
            p.Add(M(HighlightKind.Gomyssah, 50, Tiers.FinalTier), 0, S);
            var plan = p.PlanBest(0, 100, 3);
            Assert.AreEqual(1, plan.Count);
            Assert.AreEqual(3, plan[0].Duration, 1e-6);
            Assert.IsTrue(plan[0].start < 50 && plan[0].end > 50);
        }
    }

    public class RecorderTests
    {
        static ClipSettings Small(float buffer = 4, float retained = 6) => new ClipSettings
        {
            width = 64, height = 112, fps = 10, bufferSeconds = buffer, maxBestSeconds = 5, maxRetainedSeconds = retained,
            endCardSeconds = 0.5f, gifFps = 5, gifMaxSeconds = 4,
        };

        static void Feed(ClipRecorderCore c, double from, double to, Action<double> each = null)
        {
            var px = new byte[c.Settings.FrameBytes];
            for (double t = from; t < to; t += 0.1)
            {
                each?.Invoke(t);
                for (int i = 0; i < px.Length; i++) px[i] = (byte)((int)(t * 10) % 200);
                c.PushIndexed(t, px);
            }
        }

        [Test]
        public void RingKeepsOnlyTheLastSecondsWithoutHighlights()
        {
            var c = new ClipRecorderCore(Small());
            c.Begin(0);
            Feed(c, 0, 20);
            Assert.LessOrEqual(c.Store.LastTime - c.Store.FirstTime, 4.0 + 1e-6);
            Assert.AreEqual(41, c.FrameCount, 1);
            Assert.Greater(c.Store.PooledBuffers + c.FrameCount, 0);
        }

        [Test]
        public void HighlightFramesSurviveTheRing()
        {
            var c = new ClipRecorderCore(Small());
            c.Begin(0);
            Feed(c, 0, 30, t => { if (Math.Abs(t - 8) < 0.05) c.Mark(HighlightKind.Fusion, 4, null, t); });
            Assert.Less(c.Store.FirstTime, 7, "les images autour de la fusion (t=8) restent");
            var plan = c.Plan(ClipScope.BestMoments, 5);
            Assert.AreEqual(1, plan.Count);
            Assert.IsTrue(plan[0].start < 8 && plan[0].end > 8);
            var last = c.Plan(ClipScope.LastSeconds, 5);
            Assert.AreEqual(c.Store.LastTime, last[0].end, 1e-9);
        }

        [Test]
        public void MemoryBudgetIsNeverExceeded()
        {
            var s = Small(buffer: 3, retained: 40);
            s.memoryBudgetMb = 1; // 1 Mo / (64*112) = 146 images max
            var c = new ClipRecorderCore(s);
            c.Begin(0);
            Feed(c, 0, 60, t => { if (Math.Abs(t % 5) < 0.05) c.Mark(HighlightKind.Kill, 1, null, t); });
            Assert.LessOrEqual(c.FrameCount, c.Settings.MaxFrames);
        }

        [Test]
        public void CadenceSkipsTooFrequentFrames()
        {
            var c = new ClipRecorderCore(Small());
            c.Begin(0);
            var rgba = new byte[8 * 8 * 4];
            int kept = 0;
            for (int i = 0; i < 60; i++)
                if (c.PushFrame(new ClipFrame { time = i / 60.0, width = 8, height = 8, rgba = rgba })) kept++;
            Assert.AreEqual(10, kept, 1);
        }

        [Test]
        public void ReelHoldsFramesAndReleasesThemOnDispose()
        {
            var c = new ClipRecorderCore(Small());
            c.Begin(0);
            Feed(c, 0, 5);
            var reel = c.BuildReel(ClipScope.LastSeconds, ClipFormat.Mp4, new ClipOverlay { endCardSeconds = 0.5f, code = "ABCD-EFGH" });
            Assert.AreEqual(10, reel.Fps);
            Assert.AreEqual(40 + 5, reel.Count, 2);
            Feed(c, 5, 15); // le tampon tourne pendant l'export
            var buf = new byte[reel.Width * reel.Height];
            Assert.DoesNotThrow(() => { for (int i = 0; i < reel.Count; i++) reel.ReadIndexed(i, buf); });
            int pooled = c.Store.PooledBuffers;
            reel.Dispose();
            Assert.Greater(c.Store.PooledBuffers, pooled, "buffers rendus à la réserve");
        }

        [Test]
        public void GifReelUsesGifCadenceAndDuration()
        {
            var c = new ClipRecorderCore(Small(buffer: 10));
            c.Begin(0);
            Feed(c, 0, 10);
            using (var reel = c.BuildReel(ClipScope.LastSeconds, ClipFormat.Gif, new ClipOverlay { endCardSeconds = 0 }))
            {
                Assert.AreEqual(5, reel.Fps);
                Assert.AreEqual(4 * 5, reel.Count, 1);
            }
        }
    }

    public class GifTests
    {
        [Test]
        public void RoundTripsThroughDecoder()
        {
            int w = 40, h = 24;
            var frames = new List<byte[]>();
            var rng = new Random(7);
            for (int f = 0; f < 5; f++)
            {
                var img = new byte[w * h];
                for (int i = 0; i < img.Length; i++) img[i] = (byte)((i / 7 + f * 3) % 40);
                for (int k = 0; k < 30; k++) img[rng.Next(img.Length)] = (byte)rng.Next(250);
                frames.Add(img);
            }
            frames.Add((byte[])frames[4].Clone()); // image identique

            var ms = new MemoryStream();
            var enc = new GifEncoder(ms, w, h);
            foreach (var f in frames) enc.AddFrame(f, 10);
            enc.Finish();

            var decoded = GifTestDecoder.Decode(ms.ToArray(), out int dw, out int dh);
            Assert.AreEqual((w, h), (dw, dh));
            Assert.AreEqual(frames.Count, decoded.Count);
            for (int i = 0; i < frames.Count; i++) CollectionAssert.AreEqual(frames[i], decoded[i], "image " + i);
        }

        [Test]
        public void LargeNoisyFrameExercisesTableResets()
        {
            int w = 200, h = 200;
            var img = new byte[w * h];
            new Random(1).NextBytes(img);
            for (int i = 0; i < img.Length; i++) if (img[i] == ClipPalette.Transparent) img[i] = 0;
            var ms = new MemoryStream();
            var enc = new GifEncoder(ms, w, h);
            enc.AddFrame(img, 5);
            enc.Finish();
            var d = GifTestDecoder.Decode(ms.ToArray(), out _, out _);
            CollectionAssert.AreEqual(img, d[0]);
        }
    }

    public class ControllerTests
    {
        sealed class FakeReferral : IReferralService
        {
            public ReferralSnapshot Snapshot { get; } = new ReferralSnapshot { myCode = "GOMI-E5TQ", inviteLink = "https://gomies.app/i/GOMIE5TQ" };
            public event Action<ReferralSnapshot> Changed { add { } remove { } }
            public System.Threading.Tasks.Task<ReferralSnapshot> Refresh() => System.Threading.Tasks.Task.FromResult(Snapshot);
            public System.Threading.Tasks.Task<ReferralResult> Redeem(string code) => null;
            public System.Threading.Tasks.Task<ReferralResult> Claim() => null;
            public string InviteText(string context = null) => "Code GOMI-E5TQ " + Snapshot.inviteLink;
        }

        string _dir;

        [SetUp] public void SetUp() { _dir = Path.Combine(Path.GetTempPath(), "gomies-clips-" + Guid.NewGuid().ToString("N")); }
        [TearDown] public void TearDown() { try { Directory.Delete(_dir, true); } catch { } }

        [Test]
        public void MatchToShareWithSimulatedAdapters()
        {
            double now = 0;
            var cap = new SimulatedClipCapture();
            var share = new SimulatedShareSheet();
            var settings = new ClipSettings { width = 96, height = 160, fps = 10, gifFps = 10, endCardSeconds = 1 };
            var ctl = new ClipController(settings, cap, share, new IClipEncoder[] { new GifClipEncoder { UseThreadPool = false } },
                () => now, _dir, () => new FakeReferral());
            int stamp = 0;
            ctl.Now = () => new DateTime(2026, 12, 15, 3, 0, 0).AddSeconds(stamp++);

            ctl.BeginMatch();
            Assert.IsTrue(ctl.CaptureActive);
            for (; now < 40; now += 1 / 30.0)
            {
                cap.Tick(now);
                if (Math.Abs(now - 12) < 1e-3) ctl.OnGomieMerged(Owner.You, 3);
                if (Math.Abs(now - 12.5) < 0.02) ctl.OnGomieMerged(Owner.Ai, 5); // fusion adverse : ignorée
                if (Math.Abs(now - 25) < 0.02) ctl.OnGomieDied(Owner.Ai, 2);
                if (Math.Abs(now - 37) < 0.02) ctl.EndMatch(new MatchResult { win = true, reason = "time" });
            }
            ctl.StopCapture();
            Assert.IsFalse(ctl.IsRecording);
            Assert.IsTrue(ctl.HasClip);
            Assert.IsNotNull(ctl.BestMomentLabel);

            var outcome = ctl.ShareBest().GetAwaiter().GetResult();
            Assert.AreEqual(ShareOutcome.Shared, outcome, ctl.LastError);
            var req = share.Requests.Single();
            Assert.AreEqual("image/gif", req.mime, "pas d'encodeur MP4 ici : repli GIF");
            Assert.IsTrue(File.Exists(req.filePath));
            StringAssert.Contains("GOMI-E5TQ", req.text);
            StringAssert.Contains("sur Gomies", req.text);
            Assert.AreEqual("https://gomies.app/i/GOMIE5TQ", req.url);
            Assert.LessOrEqual(ctl.LastExport.seconds, settings.maxBestSeconds + settings.endCardSeconds + 0.2f);

            var frames = GifTestDecoder.Decode(File.ReadAllBytes(req.filePath), out int w, out int h);
            Assert.AreEqual((96, 160), (w, h));
            Assert.AreEqual(ctl.LastExport.frames, frames.Count);

            for (int i = 0; i < 4; i++) ctl.Export(ClipScope.LastSeconds, ClipFormat.Gif).GetAwaiter().GetResult();
            Assert.AreEqual(ClipController.KeepFiles, Directory.GetFiles(_dir).Length);
        }

        [Test]
        public void NothingToExportBeforeAMatch()
        {
            var ctl = new ClipController(new ClipSettings(), new SimulatedClipCapture(), new SimulatedShareSheet(),
                new IClipEncoder[] { new GifClipEncoder { UseThreadPool = false } }, () => 0, _dir);
            Assert.IsFalse(ctl.HasClip);
            var res = ctl.Export(ClipScope.BestMoments, ClipFormat.Mp4).GetAwaiter().GetResult();
            Assert.IsFalse(res.Ok);
        }

        [Test]
        public void CaptionNamesTheMomentAndInvites()
        {
            var m = new HighlightMark { kind = HighlightKind.Fusion, value = 4, label = HighlightRules.Label(HighlightKind.Fusion, 4) };
            string c = ClipCaption.Build(m, true, "Rejoins-moi avec le code ABCD-EFGH");
            StringAssert.StartsWith("Fusion en " + Tiers.All[4].Name + " sur Gomies !", c);
            StringAssert.Contains("ABCD-EFGH", c);
            Assert.AreEqual("gomies.app/i/X", ClipCaption.ShortLink("https://www.gomies.app/i/X/"));
        }

        [Test]
        public void PixelFontStripsAccents()
        {
            Assert.AreEqual("ELIMINATION !", PixelFont.Normalize("Élimination !"));
            Assert.AreEqual("A B", PixelFont.Normalize("a~b"));
        }
    }

    /// <summary>Décodeur GIF minimal pour les tests (palette globale, transparence, disposition 1).</summary>
    public static class GifTestDecoder
    {
        public static List<byte[]> Decode(byte[] gif, out int w, out int h)
        {
            int p = 0;
            string sig = System.Text.Encoding.ASCII.GetString(gif, 0, 6);
            if (sig != "GIF89a") throw new InvalidDataException("signature " + sig);
            p = 6;
            w = gif[p] | gif[p + 1] << 8; h = gif[p + 2] | gif[p + 3] << 8;
            int flags = gif[p + 4];
            p += 7;
            if ((flags & 0x80) != 0) p += 3 * (1 << ((flags & 7) + 1));
            var canvas = new byte[w * h];
            var frames = new List<byte[]>();
            int transparent = -1;
            while (p < gif.Length)
            {
                int b = gif[p++];
                if (b == 0x3B) break;
                if (b == 0x21)
                {
                    int label = gif[p++];
                    if (label == 0xF9) { int pk = gif[p + 1]; transparent = (pk & 1) != 0 ? gif[p + 4] : -1; }
                    while (gif[p] != 0) p += gif[p] + 1;
                    p++;
                    continue;
                }
                if (b != 0x2C) throw new InvalidDataException("bloc inattendu " + b);
                int x0 = gif[p] | gif[p + 1] << 8, y0 = gif[p + 2] | gif[p + 3] << 8, rw = gif[p + 4] | gif[p + 5] << 8, rh = gif[p + 6] | gif[p + 7] << 8;
                p += 9;
                int min = gif[p++];
                var data = new List<byte>();
                while (gif[p] != 0) { int n = gif[p++]; for (int i = 0; i < n; i++) data.Add(gif[p++]); }
                p++;
                var px = Lzw(data.ToArray(), min, rw * rh);
                for (int y = 0; y < rh; y++)
                for (int x = 0; x < rw; x++)
                {
                    int c = px[y * rw + x];
                    if (c != transparent) canvas[(y0 + y) * w + x0 + x] = (byte)c;
                }
                frames.Add((byte[])canvas.Clone());
                transparent = -1;
            }
            return frames;
        }

        static byte[] Lzw(byte[] data, int min, int count)
        {
            int clear = 1 << min, eoi = clear + 1;
            var prefix = new int[4096]; var suffix = new byte[4096]; var len = new int[4096];
            int size = min + 1, next = clear + 2, prev = -1;
            for (int i = 0; i < clear; i++) { prefix[i] = -1; suffix[i] = (byte)i; len[i] = 1; }
            var outp = new List<byte>(count);
            int bitPos = 0, total = data.Length * 8;
            var tmp = new byte[4096];
            while (bitPos + size <= total)
            {
                int code = 0;
                for (int i = 0; i < size; i++) code |= ((data[(bitPos + i) >> 3] >> ((bitPos + i) & 7)) & 1) << i;
                bitPos += size;
                if (code == clear) { size = min + 1; next = clear + 2; prev = -1; continue; }
                if (code == eoi) break;
                int cur = code;
                byte first;
                if (code < next)
                {
                    int c = code, n = len[code];
                    for (int i = n - 1; i >= 0; i--) { tmp[i] = suffix[c]; c = prefix[c]; }
                    first = tmp[0];
                    for (int i = 0; i < n; i++) outp.Add(tmp[i]);
                }
                else if (code == next && prev >= 0)
                {
                    int c = prev, n = len[prev];
                    for (int i = n - 1; i >= 0; i--) { tmp[i] = suffix[c]; c = prefix[c]; }
                    first = tmp[0];
                    for (int i = 0; i < n; i++) outp.Add(tmp[i]);
                    outp.Add(first);
                }
                else throw new InvalidDataException("code LZW invalide " + code + " (next " + next + ")");
                if (prev >= 0 && next < 4096)
                {
                    prefix[next] = prev; suffix[next] = first; len[next] = len[prev] + 1;
                    next++;
                    if (next == 1 << size && size < 12) size++;
                }
                prev = cur;
            }
            if (outp.Count < count) throw new InvalidDataException("pixels manquants " + outp.Count + "/" + count);
            return outp.Take(count).ToArray();
        }
    }
}

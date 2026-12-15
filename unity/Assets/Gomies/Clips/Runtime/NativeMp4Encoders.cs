using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Gomies.Core;
using UnityEngine;

namespace Gomies.Clips
{
    /// <summary>
    /// MP4 H.264 sur Android : MediaCodec + MediaMuxer (plugin GomiesMp4Encoder.java), images en I420.
    /// Appels JNI sur le thread principal, quelques images par frame pour ne pas figer l'écran de fin.
    /// </summary>
    public sealed class AndroidMp4Encoder : IClipEncoder
    {
        const string Plugin = "com.gomies.clips.GomiesMp4Encoder";
        const int FramesPerYield = 4;
        readonly int _bitrate;

        public AndroidMp4Encoder(int bitrate) { _bitrate = bitrate; }

        public ClipFormat Format => ClipFormat.Mp4;
        public bool IsSupported => Application.platform == RuntimePlatform.Android;
        public string Extension => ".mp4";
        public string Mime => "video/mp4";

        public async Task<ClipExport> Encode(ClipReel reel, string path, IProgress<float> progress, CancellationToken ct)
        {
            int w = reel.Width, h = reel.Height, cs = w / 2 * (h / 2);
            var y = new byte[w * h]; var u = new byte[cs]; var v = new byte[cs];
            var sy = new sbyte[w * h]; var su = new sbyte[cs]; var sv = new sbyte[cs];
            using (var enc = new AndroidJavaObject(Plugin, path, w, h, reel.Fps, _bitrate))
            {
                if (!enc.Call<bool>("start")) return ClipExport.Fail("Encodeur vidéo indisponible");
                bool ok = true;
                try
                {
                    for (int i = 0; i < reel.Count && ok; i++)
                    {
                        ct.ThrowIfCancellationRequested();
                        reel.ReadI420(i, y, u, v);
                        Buffer.BlockCopy(y, 0, sy, 0, y.Length);
                        Buffer.BlockCopy(u, 0, su, 0, cs);
                        Buffer.BlockCopy(v, 0, sv, 0, cs);
                        ok = enc.Call<bool>("addFrame", sy, su, sv, i * 1_000_000L / reel.Fps);
                        progress?.Report((i + 1) / (float)reel.Count);
                        if (i % FramesPerYield == FramesPerYield - 1) await Task.Yield();
                    }
                }
                finally
                {
                    // finish() libère toujours le codec, même après une erreur ou une annulation
                    bool done = enc.Call<bool>("finish");
                    ok &= done;
                }
                if (!ok) { TryDelete(path); return ClipExport.Fail("Encodage vidéo interrompu"); }
            }
            return ClipExports.Done(path, Mime, Format, reel);
        }

        static void TryDelete(string p) { try { if (File.Exists(p)) File.Delete(p); } catch { } }
    }

    /// <summary>MP4 H.264 sur iOS : AVAssetWriter (plugin GomiesClips.mm), images en BGRA.</summary>
    public sealed class IosMp4Encoder : IClipEncoder
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern IntPtr _GomiesMp4Begin(string path, int width, int height, int fps, int bitrate);
        [DllImport("__Internal")] static extern int _GomiesMp4Append(IntPtr handle, byte[] bgra, int frameIndex);
        [DllImport("__Internal")] static extern int _GomiesMp4Finish(IntPtr handle);
        [DllImport("__Internal")] static extern void _GomiesMp4Cancel(IntPtr handle);
#else
        static IntPtr _GomiesMp4Begin(string path, int width, int height, int fps, int bitrate) => IntPtr.Zero;
        static int _GomiesMp4Append(IntPtr handle, byte[] bgra, int frameIndex) => 0;
        static int _GomiesMp4Finish(IntPtr handle) => 0;
        static void _GomiesMp4Cancel(IntPtr handle) { }
#endif
        const int FramesPerYield = 4;
        readonly int _bitrate;

        public IosMp4Encoder(int bitrate) { _bitrate = bitrate; }

        public ClipFormat Format => ClipFormat.Mp4;
        public bool IsSupported => Application.platform == RuntimePlatform.IPhonePlayer;
        public string Extension => ".mp4";
        public string Mime => "video/mp4";

        public async Task<ClipExport> Encode(ClipReel reel, string path, IProgress<float> progress, CancellationToken ct)
        {
            var h = _GomiesMp4Begin(path, reel.Width, reel.Height, reel.Fps, _bitrate);
            if (h == IntPtr.Zero) return ClipExport.Fail("Encodeur vidéo indisponible");
            var bgra = new byte[reel.Width * reel.Height * 4];
            try
            {
                for (int i = 0; i < reel.Count; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    reel.ReadRgba(i, bgra, bgra: true);
                    if (_GomiesMp4Append(h, bgra, i) == 0)
                    {
                        _GomiesMp4Cancel(h);
                        h = IntPtr.Zero;
                        return ClipExport.Fail("Encodage vidéo interrompu");
                    }
                    progress?.Report((i + 1) / (float)reel.Count);
                    if (i % FramesPerYield == FramesPerYield - 1) await Task.Yield();
                }
                bool ok = _GomiesMp4Finish(h) != 0;
                h = IntPtr.Zero;
                return ok ? ClipExports.Done(path, Mime, Format, reel) : ClipExport.Fail("Finalisation vidéo impossible");
            }
            finally
            {
                if (h != IntPtr.Zero) _GomiesMp4Cancel(h); // annulation / exception
            }
        }
    }
}

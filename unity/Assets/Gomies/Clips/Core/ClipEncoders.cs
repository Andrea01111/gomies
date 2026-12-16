// Encodeurs de clips. GIF : C# pur, partout. MP4 : adaptateurs natifs dans le module Runtime
// (MediaCodec sur Android, AVAssetWriter sur iOS, MediaEncoder dans l'éditeur).
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Gomies.Core;

namespace Gomies.Clips
{
    public interface IClipEncoder
    {
        ClipFormat Format { get; }
        bool IsSupported { get; }
        string Extension { get; }
        string Mime { get; }
        /// <summary>Encode le montage dans path. Le montage reste à la charge de l'appelant (Dispose).</summary>
        Task<ClipExport> Encode(ClipReel reel, string path, IProgress<float> progress, CancellationToken ct);
    }

    public sealed class GifClipEncoder : IClipEncoder
    {
        public ClipFormat Format => ClipFormat.Gif;
        public bool IsSupported => true;
        public string Extension => ".gif";
        public string Mime => "image/gif";
        /// <summary>false = encode sur le thread appelant (tests, plateformes sans threads comme WebGL).</summary>
        public bool UseThreadPool = true;

        public Task<ClipExport> Encode(ClipReel reel, string path, IProgress<float> progress, CancellationToken ct)
        {
            ClipExport Run()
            {
                string tmp = path + ".part";
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
                    GifEncoder.Encode(reel, fs, progress, ct);
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
                return ClipExports.Done(path, Mime, Format, reel);
            }
            return UseThreadPool ? Task.Run(Run, ct) : Task.FromResult(Run());
        }
    }

    public static class ClipExports
    {
        public static ClipExport Done(string path, string mime, ClipFormat format, ClipReel reel) => new ClipExport
        {
            path = path, mime = mime, format = format,
            width = reel.Width, height = reel.Height, frames = reel.Count, seconds = reel.Seconds,
            bytes = File.Exists(path) ? new FileInfo(path).Length : 0,
        };
    }
}

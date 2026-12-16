// Implémentation C# pure de IClipRecorder : relie capture → cœur → encodeur → partage.
// ClipService (Unity) la construit avec les adaptateurs de la plateforme ; les tests,
// avec les adaptateurs simulés.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Gomies.Core;

namespace Gomies.Clips
{
    public sealed class ClipController : IClipRecorder
    {
        public const string FilePrefix = "gomies-clip-";
        /// <summary>Clips gardés sur le disque (les plus anciens sont supprimés).</summary>
        public const int KeepFiles = 3;

        readonly IClipCapture _capture;
        readonly IShareSheet _share;
        readonly List<IClipEncoder> _encoders;
        readonly Func<double> _clock;
        readonly Func<IReferralService> _referral;
        bool _exporting;
        bool? _win;
        int _scoreYou, _scoreAi, _worstDeficit;
        bool _comebackMarked;

        /// <summary>Retard (en points) à rattraper pour qu'une prise d'avantage compte comme remontada.</summary>
        public const int ComebackDeficit = 12;

        public ClipRecorderCore Core { get; }
        public string OutputDir { get; set; }
        /// <summary>Horloge de nommage des fichiers (remplaçable en test).</summary>
        public Func<DateTime> Now = () => DateTime.Now;

        public ClipController(ClipSettings settings, IClipCapture capture, IShareSheet share, IEnumerable<IClipEncoder> encoders,
            Func<double> clock, string outputDir, Func<IReferralService> referral = null)
        {
            Core = new ClipRecorderCore(settings);
            _capture = capture;
            _share = share;
            _encoders = new List<IClipEncoder>(encoders ?? Array.Empty<IClipEncoder>());
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            OutputDir = outputDir;
            _referral = referral;
        }

        // ------------------------------------------------------------------ partie

        public bool IsRecording => Core.IsRecording;
        public bool HasClip => Core.HasFrames;
        public float BestSeconds => Core.PlannedSeconds(ClipScope.BestMoments, Core.Settings.maxBestSeconds);
        public string BestMomentLabel => Core.BestMark?.label;
        public bool CaptureActive { get; private set; }

        /// <summary>Début de partie (plateau de départ) : vide le tampon, lance la capture.</summary>
        public void BeginMatch()
        {
            StopCapture();
            Core.Begin(_clock());
            _win = null;
            _scoreYou = _scoreAi = _worstDeficit = 0;
            _comebackMarked = false;
            var s = Core.Settings;
            CaptureActive = _capture != null && _capture.IsSupported && _capture.Begin(s.width, s.height, s.fps, OnFrame);
        }

        /// <summary>Fin de partie : note victoire / défaite, arrête la capture un peu après (fin du plan).</summary>
        public void EndMatch(MatchResult result)
        {
            if (!Core.IsRecording) return;
            _win = result?.win;
            if (result != null)
            {
                if (result.win && result.reason == "GOMYSSAH") Mark(HighlightKind.Gomyssah, Tiers.FinalTier);
                Mark(result.win ? HighlightKind.Victory : HighlightKind.Defeat);
            }
        }

        /// <summary>Arrête la capture (appelé ~2,5 s après EndMatch pour garder la célébration).</summary>
        public void StopCapture()
        {
            if (CaptureActive) _capture.End();
            CaptureActive = false;
            Core.End();
        }

        void OnFrame(ClipFrame f) => Core.PushFrame(f);

        public void MarkHighlight(HighlightKind kind, int value = 0, string label = null)
        {
            if (Core.IsRecording) Core.Mark(kind, value, label, _clock());
        }

        void Mark(HighlightKind kind, int value = 0) => MarkHighlight(kind, value);

        /// <summary>Traduction des événements de partie (camp du joueur = Owner.You).</summary>
        public void OnGomieMerged(Owner owner, int tier)
        {
            if (owner == Owner.You) Mark(tier >= Tiers.FinalTier ? HighlightKind.Gomyssah : HighlightKind.Fusion, tier);
        }

        public void OnGomieDied(Owner owner, int tier)
        {
            if (owner == Owner.Ai) Mark(HighlightKind.Kill, tier);
        }

        /// <summary>Score : repère la remontada (le joueur mène après avoir été mené de ComebackDeficit points).</summary>
        public void OnScoreAdded(Owner owner, int points)
        {
            if (!Core.IsRecording) return;
            if (owner == Owner.You) _scoreYou += points; else _scoreAi += points;
            _worstDeficit = Math.Max(_worstDeficit, _scoreAi - _scoreYou);
            if (!_comebackMarked && _worstDeficit >= ComebackDeficit && _scoreYou > _scoreAi)
            {
                _comebackMarked = true;
                Mark(HighlightKind.Comeback);
            }
        }

        // ------------------------------------------------------------------ export

        IClipEncoder EncoderFor(ClipFormat format)
        {
            foreach (var e in _encoders) if (e.Format == format && e.IsSupported) return e;
            return null;
        }

        public bool CanExport(ClipFormat format) => EncoderFor(format) != null;

        ClipOverlay Overlay()
        {
            var s = Core.Settings;
            var o = new ClipOverlay { watermark = s.watermark, endCardSeconds = s.endCardSeconds };
            var snap = SafeReferral()?.Snapshot;
            if (snap != null)
            {
                o.code = snap.myCode ?? "";
                o.link = ClipCaption.ShortLink(snap.inviteLink);
            }
            return o;
        }

        IReferralService SafeReferral()
        {
            try { return _referral?.Invoke(); } catch { return null; }
        }

        public async Task<ClipExport> Export(ClipScope scope, ClipFormat format, IProgress<float> progress = null, CancellationToken ct = default)
        {
            if (_exporting) return ClipExport.Fail("Un export est déjà en cours");
            if (!HasClip) return ClipExport.Fail("Aucun clip enregistré");
            var enc = EncoderFor(format) ?? EncoderFor(ClipFormat.Gif);
            if (enc == null) return ClipExport.Fail("Aucun encodeur disponible");

            _exporting = true;
            ClipReel reel = null;
            string path = null;
            try
            {
                reel = Core.BuildReel(scope, enc.Format, Overlay());
                if (reel.ContentFrames < 2) return ClipExport.Fail("Clip trop court");
                Directory.CreateDirectory(OutputDir);
                path = Path.Combine(OutputDir, FilePrefix + Now().ToString("yyyyMMdd-HHmmss") + enc.Extension);
                var res = await enc.Encode(reel, path, progress, ct);
                if (res.Ok)
                {
                    res.caption = Caption();
                    Cleanup(path);
                }
                return res;
            }
            catch (OperationCanceledException)
            {
                TryDelete(path);
                return ClipExport.Fail("Export annulé");
            }
            catch (Exception e)
            {
                TryDelete(path);
                return ClipExport.Fail("Export impossible : " + e.Message);
            }
            finally
            {
                reel?.Dispose();
                _exporting = false;
            }
        }

        public string Caption() => ClipCaption.Build(Core.BestMark, _win, SafeReferral()?.InviteText("clip"));

        public async Task<ShareOutcome> ShareBest(IProgress<float> progress = null, CancellationToken ct = default)
        {
            if (_share == null || !_share.IsAvailable) return ShareOutcome.Unavailable;
            var clip = await Export(ClipScope.BestMoments, ClipFormat.Mp4, progress, ct);
            if (!clip.Ok) { LastError = clip.error; return ShareOutcome.Failed; }
            LastExport = clip;
            var snap = SafeReferral()?.Snapshot;
            return await _share.Share(new ShareRequest
            {
                filePath = clip.path, mime = clip.mime, title = ClipText.T("clip.share_title", "Partager mon clip Gomies"),
                text = clip.caption, url = snap?.inviteLink,
            });
        }

        public ClipExport LastExport { get; private set; }
        public string LastError { get; private set; }

        void Cleanup(string keep)
        {
            try
            {
                string full = Path.GetFullPath(keep);
                var clips = new List<FileInfo>();
                foreach (var f in new DirectoryInfo(OutputDir).GetFiles(FilePrefix + "*"))
                {
                    if (f.Name.EndsWith(".part")) f.Delete(); // reste d'un export interrompu
                    else if (f.FullName != full) clips.Add(f);
                }
                clips.Sort((a, b) => b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
                for (int i = KeepFiles - 1; i < clips.Count; i++) clips[i].Delete();
            }
            catch { /* nettoyage au mieux */ }
        }

        static void TryDelete(string path)
        {
            try
            {
                if (path == null) return;
                if (File.Exists(path)) File.Delete(path);
                if (File.Exists(path + ".part")) File.Delete(path + ".part");
            }
            catch { /* ignore */ }
        }
    }
}

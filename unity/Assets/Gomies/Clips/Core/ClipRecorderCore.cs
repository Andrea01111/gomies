// Cœur de l'enregistreur, sans Unity : reçoit des images RGBA horodatées et des moments forts,
// garde les dernières secondes + les plans des meilleurs moments sous un budget mémoire,
// et fabrique les montages (ClipReel) à encoder. L'adaptateur Unity (ClipService) ne fait
// que brancher la capture GPU, les GameEvents et les encodeurs natifs dessus.
using System;
using System.Collections.Generic;
using Gomies.Core;

namespace Gomies.Clips
{
    public sealed class ClipRecorderCore
    {
        readonly object _gate = new object();
        readonly HighlightReelPlanner _planner = new HighlightReelPlanner();
        readonly List<HighlightMark> _marks = new List<HighlightMark>();
        FrameStore _store;
        double _start, _nextFrameAt;

        public ClipSettings Settings { get; }
        public bool IsRecording { get; private set; }
        public int FramesReceived { get; private set; }
        public int FramesSkipped { get; private set; }

        public ClipRecorderCore(ClipSettings settings = null)
        {
            Settings = (settings ?? new ClipSettings()).Validated();
            _store = new FrameStore(Settings.FrameBytes);
        }

        public FrameStore Store => _store;
        public IReadOnlyList<HighlightSegment> Segments => _planner.Segments;
        public IReadOnlyList<HighlightMark> Marks => _marks;
        public int FrameCount => _store.Count;
        public bool HasFrames => _store.Count >= 2;

        /// <summary>Nouvelle partie : efface le tampon et les moments forts.</summary>
        public void Begin(double now)
        {
            lock (_gate)
            {
                _store.Clear();
                _planner.Clear();
                _marks.Clear();
                _start = now;
                _nextFrameAt = now;
                FramesReceived = FramesSkipped = 0;
                IsRecording = true;
            }
        }

        /// <summary>Fin de capture : les images restent disponibles pour l'export jusqu'au prochain Begin.</summary>
        public void End() { lock (_gate) IsRecording = false; }

        /// <summary>Une image capturée (hors cadence ou après End : ignorée). Renvoie true si gardée.</summary>
        public bool PushFrame(ClipFrame frame)
        {
            if (!IsRecording || frame.rgba == null) return false;
            lock (_gate)
            {
                // cadence : une image tous les 1/fps (tolérance d'un quart de pas pour l'irrégularité)
                double step = 1.0 / Settings.fps;
                if (frame.time < _nextFrameAt - step * 0.25) { FramesSkipped++; return false; }
                _nextFrameAt = Math.Max(_nextFrameAt + step, frame.time + step * 0.5);
            }
            var f = _store.Rent(frame.time);
            ClipPalette.Quantize(frame.rgba, frame.width, frame.height, frame.bottomUp, f.pixels, Settings.width, Settings.height, Settings.dither);
            return Commit(f);
        }

        /// <summary>Image déjà en index de palette (tests, capture qui quantifie elle-même).</summary>
        public bool PushIndexed(double time, byte[] indices)
        {
            if (!IsRecording) return false;
            var f = _store.Rent(time);
            Buffer.BlockCopy(indices, 0, f.pixels, 0, Settings.FrameBytes);
            return Commit(f);
        }

        bool Commit(IndexedFrame f)
        {
            lock (_gate)
            {
                if (!_store.Add(f)) return false;
                FramesReceived++;
                _store.Evict(f.time - Settings.bufferSeconds, _planner.Covers);
                // budget mémoire : d'abord les vieilles images hors plans, puis les plans les plus faibles
                int max = Settings.MaxFrames;
                while (_store.Trim(max, t => t >= f.time - Settings.bufferSeconds || _planner.Covers(t)) > max)
                {
                    if (!_planner.DropWeakest()) { _store.Trim(max, _ => false); break; }
                }
                return true;
            }
        }

        public HighlightMark Mark(HighlightKind kind, int value, string label, double now)
        {
            lock (_gate)
            {
                var m = new HighlightMark
                {
                    time = now, kind = kind, value = value,
                    label = string.IsNullOrEmpty(label) ? HighlightRules.Label(kind, value) : label,
                    score = HighlightRules.Score(kind, value),
                };
                _marks.Add(m);
                _planner.Add(m, Math.Max(_start, _store.FirstTime), Settings);
                return m;
            }
        }

        /// <summary>Moment le plus fort retenu (null si aucun).</summary>
        public HighlightMark BestMark
        {
            get { lock (_gate) return _planner.Best?.best; }
        }

        /// <summary>Intervalles à monter pour une portée et une durée max.</summary>
        public List<ClipSpan> Plan(ClipScope scope, float maxSeconds)
        {
            lock (_gate)
            {
                double first = _store.FirstTime, last = _store.LastTime;
                var spans = new List<ClipSpan>();
                if (_store.Count < 2) return spans;
                if (scope == ClipScope.BestMoments)
                {
                    spans = _planner.PlanBest(first, last, maxSeconds);
                    if (spans.Count > 0) return spans;
                }
                double len = Math.Min(maxSeconds, Settings.bufferSeconds);
                spans.Add(new ClipSpan { start = Math.Max(first, last - len), end = last });
                return spans;
            }
        }

        public float PlannedSeconds(ClipScope scope, float maxSeconds)
        {
            double t = 0;
            foreach (var s in Plan(scope, maxSeconds)) t += s.Duration;
            return (float)t;
        }

        /// <summary>Montage à encoder (à Dispose après l'encodage). fps et downscale propres au format.</summary>
        public ClipReel BuildReel(ClipScope scope, ClipFormat format, ClipOverlay overlay)
        {
            bool gif = format == ClipFormat.Gif;
            float max = gif ? Math.Min(Settings.maxBestSeconds, Settings.gifMaxSeconds) : Settings.maxBestSeconds;
            int fps = gif ? Settings.gifFps : Settings.fps;
            int down = gif ? Settings.gifDownscale : 1;
            var spans = Plan(scope, max);
            lock (_gate) return new ClipReel(_store, spans, Settings.width, Settings.height, fps, down, overlay);
        }
    }
}

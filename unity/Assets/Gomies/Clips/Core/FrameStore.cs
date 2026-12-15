// Stockage des images indexées : tampon chronologique + réserve de buffers réutilisés.
// Une image sort du stockage quand elle est plus vieille que le tampon ET hors de tout plan
// de moment fort ; son buffer ne retourne à la réserve que si aucun montage (ClipReel) ne la lit.
using System;
using System.Collections.Generic;

namespace Gomies.Clips
{
    public sealed class IndexedFrame
    {
        public double time;
        public byte[] pixels;
        internal int refs;
        internal bool stored;
    }

    public sealed class FrameStore
    {
        readonly int _frameBytes;
        readonly List<IndexedFrame> _frames = new List<IndexedFrame>();
        readonly Stack<byte[]> _pool = new Stack<byte[]>();
        readonly object _gate = new object();

        public FrameStore(int frameBytes) { _frameBytes = frameBytes; }

        public int Count { get { lock (_gate) return _frames.Count; } }
        public int PooledBuffers { get { lock (_gate) return _pool.Count; } }
        public double FirstTime { get { lock (_gate) return _frames.Count > 0 ? _frames[0].time : 0; } }
        public double LastTime { get { lock (_gate) return _frames.Count > 0 ? _frames[_frames.Count - 1].time : 0; } }
        public long Bytes { get { lock (_gate) return (long)_frames.Count * _frameBytes; } }

        public IndexedFrame Rent(double time)
        {
            byte[] buf;
            lock (_gate) buf = _pool.Count > 0 ? _pool.Pop() : null;
            return new IndexedFrame { time = time, pixels = buf ?? new byte[_frameBytes] };
        }

        /// <summary>Rend une image louée mais jamais ajoutée (capture abandonnée).</summary>
        public void Discard(IndexedFrame f)
        {
            lock (_gate) if (!f.stored && f.refs == 0 && f.pixels != null) { _pool.Push(f.pixels); f.pixels = null; }
        }

        /// <summary>Ajoute en fin (temps croissant ; une image plus ancienne que la dernière est ignorée).</summary>
        public bool Add(IndexedFrame f)
        {
            lock (_gate)
            {
                if (_frames.Count > 0 && f.time <= _frames[_frames.Count - 1].time) { Discard(f); return false; }
                f.stored = true;
                _frames.Add(f);
                return true;
            }
        }

        /// <summary>Retire les images plus vieilles que minTime que keep(time) ne protège pas.</summary>
        public int Evict(double minTime, Func<double, bool> keep)
        {
            lock (_gate)
            {
                int removed = 0, w = 0;
                for (int i = 0; i < _frames.Count; i++)
                {
                    var f = _frames[i];
                    if (f.time < minTime && !keep(f.time)) { Drop(f); removed++; }
                    else _frames[w++] = f;
                }
                if (removed > 0) _frames.RemoveRange(w, _frames.Count - w);
                return removed;
            }
        }

        /// <summary>Retire les plus anciennes images non protégées jusqu'à maxCount. Renvoie le nombre restant.</summary>
        public int Trim(int maxCount, Func<double, bool> keep)
        {
            lock (_gate)
            {
                int over = _frames.Count - maxCount;
                if (over <= 0) return _frames.Count;
                int w = 0;
                for (int i = 0; i < _frames.Count; i++)
                {
                    var f = _frames[i];
                    if (over > 0 && !keep(f.time)) { Drop(f); over--; }
                    else _frames[w++] = f;
                }
                _frames.RemoveRange(w, _frames.Count - w);
                return _frames.Count;
            }
        }

        public void Clear()
        {
            lock (_gate)
            {
                foreach (var f in _frames) Drop(f);
                _frames.Clear();
            }
        }

        void Drop(IndexedFrame f)
        {
            f.stored = false;
            if (f.refs == 0 && f.pixels != null) { _pool.Push(f.pixels); f.pixels = null; }
        }

        /// <summary>Image la plus proche de t (null si le stockage est vide).</summary>
        public IndexedFrame Nearest(double t)
        {
            lock (_gate)
            {
                int n = _frames.Count;
                if (n == 0) return null;
                int lo = 0, hi = n - 1;
                while (lo < hi)
                {
                    int mid = (lo + hi) >> 1;
                    if (_frames[mid].time < t) lo = mid + 1; else hi = mid;
                }
                if (lo > 0 && Math.Abs(_frames[lo - 1].time - t) <= Math.Abs(_frames[lo].time - t)) lo--;
                return _frames[lo];
            }
        }

        public void Acquire(IndexedFrame f) { lock (_gate) f.refs++; }

        public void Release(IndexedFrame f)
        {
            lock (_gate)
            {
                f.refs--;
                if (f.refs <= 0 && !f.stored && f.pixels != null) { _pool.Push(f.pixels); f.pixels = null; }
            }
        }
    }
}

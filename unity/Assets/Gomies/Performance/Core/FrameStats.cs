using System;

namespace Gomies.Performance
{
    /// <summary>Fenêtre glissante des durées d'image (ms), sans allocation après construction.</summary>
    public sealed class FrameStats
    {
        readonly float[] _ring;
        readonly float[] _sorted;
        int _count, _head;

        public FrameStats(int window = 120)
        {
            _ring = new float[Math.Max(8, window)];
            _sorted = new float[_ring.Length];
        }

        public int Count => _count;

        public void Add(float ms)
        {
            _ring[_head] = ms;
            _head = (_head + 1) % _ring.Length;
            if (_count < _ring.Length) _count++;
        }

        public void Clear() { _count = 0; _head = 0; }

        public float Average
        {
            get
            {
                if (_count == 0) return 0f;
                float s = 0f;
                for (int i = 0; i < _count; i++) s += _ring[i];
                return s / _count;
            }
        }

        public float Max
        {
            get
            {
                float m = 0f;
                for (int i = 0; i < _count; i++) if (_ring[i] > m) m = _ring[i];
                return m;
            }
        }

        /// <summary>Centile (0..1), ex. 0.95 : 95 % des images sont plus rapides.</summary>
        public float Percentile(float p)
        {
            if (_count == 0) return 0f;
            Array.Copy(_ring, _sorted, _count);
            Array.Sort(_sorted, 0, _count);
            int i = (int)Math.Ceiling(p * _count) - 1;
            if (i < 0) i = 0;
            if (i >= _count) i = _count - 1;
            return _sorted[i];
        }

        /// <summary>Images plus longues que <paramref name="ms"/> (saccades) dans la fenêtre.</summary>
        public int CountAbove(float ms)
        {
            int n = 0;
            for (int i = 0; i < _count; i++) if (_ring[i] > ms) n++;
            return n;
        }
    }
}

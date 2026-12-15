// RNG seedé identique au prototype (mulberry32, prototype/js/utils.js) :
// un même seed donne le même récif que la version web.
namespace Gomies.Fall
{
    public sealed class SeededRng
    {
        uint _a;
        public readonly uint Seed;

        public SeededRng(uint seed = 1234) { _a = seed; Seed = seed; }

        public float Next()
        {
            unchecked
            {
                _a += 0x6D2B79F5;
                uint t = _a;
                t = (uint)((int)(t ^ (t >> 15)) * (int)(1 | t));
                t = (t + (uint)((int)(t ^ (t >> 7)) * (int)(61 | t))) ^ t;
                return (float)((t ^ (t >> 14)) / 4294967296.0);
            }
        }

        public float Range(float a, float b) => a + Next() * (b - a);
        public int Int(int a, int b) => (int)System.Math.Floor(Range(a, b + 1));
        public int Sign() => Next() < 0.5f ? -1 : 1;
        public float Angle() => Next() * UnityEngine.Mathf.PI * 2f;
        public bool Chance(float p) => Next() < p;
    }
}

// GOMIES — RNG déterministe (xorshift32) du module Match : même graine = même adversaire, même partie simulée.
namespace Gomies.Match
{
    public sealed class MatchRng
    {
        uint _s;

        public MatchRng(uint seed) { _s = seed == 0 ? 0x9E3779B9u : seed; }

        public uint NextUInt()
        {
            uint x = _s;
            x ^= x << 13; x ^= x >> 17; x ^= x << 5;
            return _s = x;
        }

        /// <summary>[0, 1[</summary>
        public float Value() => (NextUInt() >> 8) * (1f / (1 << 24));

        public float Range(float min, float max) => min + (max - min) * Value();

        /// <summary>[min, max[ ; max ≤ min renvoie min.</summary>
        public int Range(int min, int max) => max <= min ? min : min + (int)(NextUInt() % (uint)(max - min));

        public bool Chance(float p) => Value() < p;

        public T Pick<T>(T[] items) => items[Range(0, items.Length)];
    }
}

// mulberry32, bit-identical to packages/core/src/rng.js (contract fixture: packages/sim-contracts/fixtures/rng.json).
// NOT cryptographic.
namespace DriveSim.Sim
{
    public sealed class Rng
    {
        uint a;

        public Rng(uint seed) { a = seed != 0 ? seed : 0x9e3779b9u; }

        /// <summary>FNV-1a 32-bit over UTF-16 code units, like hashSeed() in the JS version.</summary>
        public static uint HashSeed(string s)
        {
            uint h = 0x811c9dc5u;
            foreach (char c in s) { h ^= c; unchecked { h *= 0x01000193u; } }
            return h;
        }

        public Rng(string seed) : this(HashSeed(seed)) { }

        /// <summary>Next float in [0,1).</summary>
        public double Next()
        {
            unchecked
            {
                a += 0x6d2b79f5u;
                uint t = a;
                t = Mul(t ^ (t >> 15), t | 1u);
                t ^= t + Mul(t ^ (t >> 7), t | 61u);
                return (double)(t ^ (t >> 14)) / 4294967296.0;
            }
        }

        static uint Mul(uint x, uint y) { unchecked { return x * y; } }
    }
}

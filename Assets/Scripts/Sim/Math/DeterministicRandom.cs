namespace Wasteland.Sim
{
    /// <summary>
    /// Seeded random numbers that come out the same on every machine (xorshift64*).
    /// Use this, never UnityEngine.Random or System.Random, for anything the simulation decides.
    /// </summary>
    public sealed class DeterministicRandom
    {
        ulong state;

        public DeterministicRandom(int seed)
        {
            state = (ulong)(uint)seed * 0x9E3779B97F4A7C15UL + 0x2545F4914F6CDD1DUL;
            if (state == 0) state = 0x2545F4914F6CDD1DUL;
            for (int i = 0; i < 4; i++) NextULong();
        }

        public ulong State => state;

        public ulong NextULong()
        {
            state ^= state >> 12;
            state ^= state << 25;
            state ^= state >> 27;
            return state * 0x2545F4914F6CDD1DUL;
        }

        /// <summary>Whole number from min (inclusive) to max (exclusive).</summary>
        public int Range(int min, int max)
        {
            if (max <= min) return min;
            return min + (int)(NextULong() % (ulong)(max - min));
        }

        /// <summary>True with a chance of numerator / denominator.</summary>
        public bool Chance(int numerator, int denominator) => Range(0, denominator) < numerator;
    }
}

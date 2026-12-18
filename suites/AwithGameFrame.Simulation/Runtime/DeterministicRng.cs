using System;

namespace AwithGameFrame.Simulation
{
    /// <summary>
    /// Platform-independent deterministic pseudo-random generator based on SplitMix64 seeding
    /// and XorShift64* stepping, avoiding runtime-specific <see cref="Random"/> differences.
    /// </summary>
    public sealed class DeterministicRng
    {
        private const ulong DefaultFallbackState = 0x9E3779B97F4A7C15UL;
        private ulong state;

        /// <summary>Initializes a new generator from an explicit 64-bit seed.</summary>
        public DeterministicRng(ulong seed)
        {
            ulong mixed = SplitMix64(seed);
            state = mixed == 0UL ? DefaultFallbackState : mixed;
        }

        /// <summary>Gets the current internal 64-bit generator state for snapshotting or hashing.</summary>
        public ulong State => state;

        /// <summary>Restores a previously captured generator state.</summary>
        public void RestoreState(ulong savedState)
        {
            if (savedState == 0UL)
            {
                throw new ArgumentOutOfRangeException(nameof(savedState), "Generator state cannot be zero.");
            }

            state = savedState;
        }

        /// <summary>Advances the generator and returns the next unsigned 64-bit value.</summary>
        public ulong NextUInt64()
        {
            ulong x = state;
            x ^= x >> 12;
            x ^= x << 25;
            x ^= x >> 27;
            state = x;
            return x * 0x2545F4914F6CDD1DUL;
        }

        /// <summary>Returns a uniformly distributed deterministic integer in [<paramref name="minInclusive"/>, <paramref name="maxExclusive"/>).</summary>
        public int NextInt(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive)
            {
                throw new ArgumentOutOfRangeException(nameof(maxExclusive), "Upper bound must be strictly greater than lower bound.");
            }

            ulong range = (ulong)((long)maxExclusive - minInclusive);
            ulong limit = ulong.MaxValue - (ulong.MaxValue % range);
            ulong sample;
            do
            {
                sample = NextUInt64();
            }
            while (sample >= limit);

            return (int)(minInclusive + (long)(sample % range));
        }

        /// <summary>Returns an integer in [0, 1000) suitable for deterministic integer probability rolls.</summary>
        public int NextPermille()
        {
            return NextInt(0, 1000);
        }

        /// <summary>Returns a deterministic double in [0.0, 1.0) derived from the top 53 bits of <see cref="NextUInt64"/>.</summary>
        public double NextUnitDouble()
        {
            return (NextUInt64() >> 11) * (1.0 / (1UL << 53));
        }

        private static ulong SplitMix64(ulong value)
        {
            ulong z = value + 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }
}

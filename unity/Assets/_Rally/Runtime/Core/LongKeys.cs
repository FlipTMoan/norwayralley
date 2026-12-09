using System.Collections.Generic;

namespace Rally.Core
{
    /// <summary>
    /// The hash for dictionaries and sets keyed by a <c>long</c> that packs two coordinates (grid cells <c>(x &lt;&lt; 32) ^ z</c>,
    /// node keys from centimetres). <c>long.GetHashCode</c> is the XOR of the two halves, so neighbouring cells collide in whole
    /// rows: a 64 × 64 block of 48 m cells had 216 distinct hashes (chains of ~19), 128 × 128 cells of 8 m had 412 (~40), and the
    /// lookups were the largest self time of the road build and the car's ground queries in the browser profile (2026-12-09).
    /// Fibonacci hashing spreads every bit of the key into the high half.
    /// </summary>
    public sealed class LongKeys : IEqualityComparer<long>
    {
        public static readonly LongKeys Comparer = new LongKeys();

        public bool Equals(long a, long b) => a == b;

        public int GetHashCode(long key) => (int)(((ulong)key * 0x9E3779B97F4A7C15UL) >> 32);
    }
}

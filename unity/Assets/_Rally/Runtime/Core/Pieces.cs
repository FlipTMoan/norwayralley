using System;

namespace Rally.Core
{
    /// <summary>
    /// An array of a known length in pieces of 8,192 values (phone memory, 2026-12-27). The web heap never shrinks, and an array of a megabyte or more needs one free hole of its
    /// size: unpacking central Oslo's map cell found none in 250 MB with 40 free and grew the heap by 32 MB, twice on one drive. A piece fits in any hole.
    /// </summary>
    public sealed class Pieces<T>
    {
        const int Bits = 13, Size = 1 << Bits;
        readonly T[][] p;
        public readonly int Length;
        public Pieces(int length)
        {
            Length = length; p = new T[(length + Size - 1) >> Bits][];
            for (int k = 0; k < p.Length; k++) p[k] = new T[Math.Min(Size, length - (k << Bits))];
        }
        public T this[int i] { get => p[i >> Bits][i & (Size - 1)]; set => p[i >> Bits][i & (Size - 1)] = value; }
        /// <summary>Fills it in order: <paramref name="read"/> (into, from, count) gives how many values it wrote, 0 at the end. Returns how many in all.</summary>
        public int Fill(Func<T[], int, int, int> read)
        {
            int all = 0;
            foreach (var b in p)
                for (int at = 0; at < b.Length;) { int k = read(b, at, b.Length - at); if (k <= 0) return all; at += k; all += k; }
            return all;
        }
        public T[] ToArray() => Slice(0, Length);
        public T[] Slice(int from, int count)
        {
            var r = new T[count];
            for (int i = 0; i < count;) { int o = (from + i) & (Size - 1), n = Math.Min(count - i, Size - o); Array.Copy(p[(from + i) >> Bits], o, r, i, n); i += n; }
            return r;
        }
    }
}

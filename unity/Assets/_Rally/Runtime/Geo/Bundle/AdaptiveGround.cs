using System;

namespace Rally.Geo
{
    /// <summary>
    /// Reader of the bundle's adaptive ground coding (bake/gtad.py is the spec and the writer): a square of heights as an error-bounded
    /// pyramid, dense near the roads and coarse away from them except where the landscape needs more. From the widest spacing down, the
    /// samples halfway between are predicted from those already there (4-point cubic) and corrected by a stored difference, 0 wherever the
    /// prediction is good enough. An edge depends on itself only, so two neighbouring squares agree on theirs exactly. All in whole
    /// millimetres: the same heights as the baker's, bit for bit. A 129 × 129 tile takes about a millisecond.
    /// </summary>
    public sealed class AdaptiveGround
    {
        const int StepMm = 200, SeaMm = 50, Classes = 5, Run = 12, Near = 7, Contexts = Classes * 2 * Near + 2;
        static readonly int[] Rate = { 1, 2, 2, 3, 3, 3, 4, 4, 4, 4, 4, 4, 5, 5, 5, 5 };

        readonly byte[] data;
        readonly int end;
        readonly int[] chance = new int[Contexts * Run], seen = new int[Contexts * Run];
        uint code, range = 0xFFFFFFFF;
        int at;

        AdaptiveGround(byte[] data, int from, int length)
        {
            this.data = data; at = from; end = from + length;
            for (int k = 0; k < chance.Length; k++) chance[k] = 32768;
            for (int k = 0; k < 4; k++) code = code << 8 | Next();
        }

        /// <summary>The heights in millimetres, <paramref name="n"/>² from the south-west sample, of the bytes at <paramref name="from"/>;
        /// <paramref name="top"/>: the widest spacing, <paramref name="lattice"/>: between the class points (both in samples).
        /// Damaged bytes give wrong heights, never an exception (the block's offsets are checked, and the web checks what it delivers).</summary>
        public static int[] Decode(byte[] data, int from, int length, int n, int top, int lattice)
        {
            var g = new int[n * n];
            if (length == 0) return g;   // sea
            new AdaptiveGround(data, from, length).Read(g, n, top, lattice);
            return g;
        }

        void Read(int[] g, int n, int top, int lattice)
        {
            int before = 0;
            for (int r = 0; r < n; r += top)
                for (int c = 0; c < n; c += top)
                {
                    before = r + c == 0 ? Plain(16) : before + Signed(Contexts - 2);
                    g[r * n + c] = before * StepMm;
                }
            int points = (n - 1) / lattice + 1;
            var cls = new int[points * points];
            before = 0;
            for (int k = 0; k < cls.Length; k++) cls[k] = before = Math.Min(Math.Max(before + Signed(Contexts - 1), 0), Classes - 1);

            int[] south = new int[n / 2 + 4], here = new int[n / 2 + 4];   // |difference| of the row before and of this one, column m at m + 1
            for (int s = top / 2; s >= 1; s /= 2)
            {
                int last = (n - 1) / s, fine = s <= 2 ? 1 : 0;
                for (int kind = 0; kind < 3; kind++)   // along the rows, along the columns, the centres
                {
                    Array.Clear(south, 0, south.Length);
                    Array.Clear(here, 0, here.Length);
                    for (int r = kind == 0 ? 0 : 1; r <= last; r += 2)
                    {
                        var t = south; south = here; here = t;
                        Array.Clear(here, 0, here.Length);
                        int row = r * s * n, latticeRow = (r * s + lattice / 2) / lattice * points;
                        for (int c = kind == 1 ? 0 : 1; c <= last; c += 2)
                        {
                            int i = row + c * s, m = c >> 1;
                            int h = kind == 0 ? Between(g, i, s, c, last) : kind == 1 ? Between(g, i, s * n, r, last)
                                : (Between(g, i, s, c, last) + Between(g, i, s * n, r, last) + 1) >> 1;
                            if (h <= SeaMm) h = 0;
                            int k = cls[latticeRow + (c * s + lattice / 2) / lattice];
                            int near = 2 * (here[m] + south[m + 1]) + south[m] + south[m + 2];
                            int d = Signed((k * 2 + fine) * Near + (near == 0 ? 0 : near <= 1 ? 1 : near <= 3 ? 2 : near <= 6 ? 3 : near <= 12 ? 4 : near <= 24 ? 5 : 6));
                            here[m + 1] = Math.Min(Math.Abs(d), 1000);
                            h += d * (StepMm << k);
                            g[i] = h > SeaMm ? h : 0;
                        }
                    }
                }
            }
        }

        /// <summary>The value halfway between g[i − step] and g[i + step]; k: the place along the line, last: its end, in steps.</summary>
        static int Between(int[] g, int i, int step, int k, int last)
        {
            int b = g[i - step], c = g[i + step];
            int a = k >= 3 ? g[i - 3 * step] : 2 * b - c, d = k + 3 <= last ? g[i + 3 * step] : 2 * c - b;
            return (9 * (b + c) - a - d + 8) >> 4;
        }

        /// <summary>The value halfway between b and c in metres from millimetres, as the pyramid would go on (1 m from the 2 m samples).</summary>
        public static int Between(int a, int b, int c, int d)
        {
            int h = (9 * (b + c) - a - d + 8) >> 4;
            return h > SeaMm ? h : 0;
        }

        // ---- range coder (LZMA style) ---------------------------------------------------------------------------------------

        uint Next() => at < end ? data[at++] : 0u;   // the writer cuts trailing zeros

        void Refill()
        {
            while (range < 1u << 24) { range <<= 8; code = code << 8 | Next(); }
        }

        bool Bit(int i)
        {
            int p = chance[i], n = seen[i], rate = Rate[n];
            uint bound = (range >> 16) * (uint)(p < 256 ? 256 : p > 65280 ? 65280 : p);
            bool bit = code >= bound;
            if (bit) { code -= bound; range -= bound; chance[i] = p - (p >> rate); }
            else { range = bound; chance[i] = p + ((65536 - p) >> rate); }
            if (n < 15) seen[i] = n + 1;
            Refill();
            return bit;
        }

        int Plain(int bits)
        {
            int v = 0;
            for (; bits > 0; bits--)
            {
                range >>= 1;
                bool bit = code >= range;
                if (bit) code -= range;
                v = v << 1 | (bit ? 1 : 0);
                Refill();
            }
            return v;
        }

        int Signed(int context)
        {
            int i = context * Run;
            if (!Bit(i)) return 0;
            bool negative = Plain(1) == 1;
            int a = 1;
            while (a < Run && Bit(i + a)) a++;
            if (a == Run)
            {
                int n = 0;
                while (Plain(1) == 1) if (++n > 20) return 0;
                a = Run - 1 + (1 << n | Plain(n));
            }
            return negative ? -a : a;
        }
    }
}

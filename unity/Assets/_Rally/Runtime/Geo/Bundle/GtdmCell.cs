using System;
using System.IO;
using System.IO.Compression;
using System.Runtime.CompilerServices;

namespace Rally.Geo
{
    /// <summary>
    /// One GTDM cell of the bundle's coarse terrain (bake/bake_terrain.py is the byte-level spec and the reference reader): the
    /// 8192 m cell (i, j) as <see cref="N"/> × <see cref="N"/> heights <see cref="Spacing"/> apart, row 0 the south edge, sample
    /// (r, c) at E = 8192 i + Spacing c, N = 8192 j + Spacing r. The edges are shared with the neighbours (column N − 1 of cell i is
    /// column 0 of cell i + 1), so a point is always read from one cell and the surface is continuous across cells.
    /// The heights are decoded once, when the cell is made (0.3 MB packed into ~20–100 KB). Reads version 2 (the bake's
    /// default since 2026-12-09: per-cell least-squares predictor, zig-zag varints) and version 1 (planar predictor, int16), so
    /// cells cached from an older bundle still work.
    /// </summary>
    public sealed class GtdmCell
    {
        const int HeaderBytes = 16;

        public readonly int N;
        public readonly float Spacing;
        /// <summary>The file's GTDM version (1 or 2); 0 for <see cref="Sea"/>.</summary>
        public readonly int Version;
        /// <summary>Metres, row-major from the south-west sample; null for <see cref="Sea"/>. Decoded when first asked for (the web's worker decodes its own, <see cref="Unpacker"/>).</summary>
        public float[] Heights { get { if (heights == null && Packed != null) Decode(); return heights; } }
        float[] heights;
        readonly float quantum;

        /// <summary>Heights nobody reads any more, for the next cell of that size: the far mountains' (0.6 MB each) are packed into a texture at once, and in the web player eleven of them were still in
        /// memory at the end of a drive (2026-12-28).</summary>
        public static void Give(float[] heights) { if (heights != null) lock (room) if (room.Count < 2 && (room.Count == 0 || room.Peek().Length == heights.Length)) room.Push(heights); }
        static readonly System.Collections.Generic.Stack<float[]> room = new System.Collections.Generic.Stack<float[]>();
        /// <summary>The file's bytes; null for <see cref="Sea"/>.</summary>
        internal readonly byte[] Packed;
        /// <summary>The cell's number in the worker, 0 when it is not there (<see cref="Unpacker"/>).</summary>
        internal int WorkerId;

        /// <summary>A covered cell without a file: open sea, 0 everywhere.</summary>
        public static readonly GtdmCell Sea = new GtdmCell();

        GtdmCell() { N = 401; Spacing = 20.48f; }

        /// <summary>The file's bytes; throws <see cref="InvalidDataException"/> on a wrong magic or version (a wrong length or damaged heights: <see cref="Decode"/>).</summary>
        public GtdmCell(byte[] bytes)
        {
            if (bytes == null || bytes.Length < HeaderBytes || bytes[0] != 'G' || bytes[1] != 'T' || bytes[2] != 'D' || bytes[3] != 'M') throw new InvalidDataException("not a GTDM cell");
            Version = bytes[4] | bytes[5] << 8;
            if (Version != 1 && Version != 2) throw new InvalidDataException($"GTDM version {Version}, expected 1 or 2");
            N = bytes[6] | bytes[7] << 8;
            Spacing = BitConverter.ToSingle(bytes, 8);
            quantum = BitConverter.ToSingle(bytes, 12);
            if (N < 2) throw new InvalidDataException($"GTDM n {N}");
            Packed = bytes;
        }

        /// <summary>Unpacks the heights (once); throws <see cref="InvalidDataException"/> on damaged data.</summary>
        public GtdmCell Decode()
        {
            if (heights != null || Packed == null) return this;
            var v = Version == 1 ? DecodeV1(Packed, N) : DecodeV2(Packed, N);
            float[] h = null; lock (room) if (room.Count > 0 && room.Peek().Length == N * N) h = room.Pop();
            h ??= new float[N * N];
            for (int i = 0; i < v.Length; i++) h[i] = v[i] * quantum;
            heights = h;
            return this;
        }

        /// <summary>The deflate-raw block from <paramref name="offset"/> on; <paramref name="length"/> bytes of the result are data.</summary>
        static byte[] Inflate(byte[] bytes, int offset, int capacity, out int length)
        {
            using (var ms = new MemoryStream(bytes, offset, bytes.Length - offset, false))
            using (var z = new DeflateStream(ms, CompressionMode.Decompress))
            using (var o = new MemoryStream(capacity))
            {
                z.CopyTo(o);
                length = (int)o.Length;
                return o.GetBuffer();
            }
        }

        /// <summary>The next residual of version 2: a uvarint (7 bits per byte, low group first, high bit = more), un-zig-zagged.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static int Residual(byte[] u, ref int pos, int end)
        {
            if (pos >= end) throw new InvalidDataException("GTDM v2: short");
            uint z = u[pos++];
            if (z >= 0x80)
            {
                z &= 0x7F;
                for (int s = 7; ; s += 7)
                {
                    if (pos >= end || s > 28) throw new InvalidDataException("GTDM v2: bad varint");
                    uint b = u[pos++];
                    z |= (b & 0x7F) << s;
                    if (b < 0x80) break;
                }
            }
            return (int)(z >> 1) ^ -(int)(z & 1);
        }

        /// <summary>The planar prediction (left + below − below-left; first row: left; first column: below; first sample: 0).</summary>
        static int Planar(int[] v, int n, int r, int c, int i) =>
            r == 0 ? (c == 0 ? 0 : v[i - 1]) : c == 0 ? v[i - n] : v[i - 1] + v[i - n] - v[i - n - 1];

        /// <summary>Version 1: n·n int16 residuals of the planar predictor, in quanta.</summary>
        static int[] DecodeV1(byte[] bytes, int n)
        {
            var raw = Inflate(bytes, HeaderBytes, n * n * 2, out int got);
            if (got != n * n * 2) throw new InvalidDataException($"GTDM: {got} bytes, expected {n * n * 2}");
            var v = new int[n * n];
            for (int r = 0, i = 0; r < n; r++)
                for (int c = 0; c < n; c++, i++)
                    v[i] = (short)(raw[2 * i] | raw[2 * i + 1] << 8) + Planar(v, n, r, c, i);
            return v;
        }

        /// <summary>
        /// Version 2: u8 K, u8 S, K taps (i8 dr, i8 dc, i16 w), then n·n zig-zag uvarint residuals. Inside (row ≥ 2,
        /// 2 ≤ col ≤ n − 3, n ≥ 5) the prediction is (Σ w · v[row + dr, col + dc] + 2^(S−1)) >> S, elsewhere the planar rule.
        /// </summary>
        static int[] DecodeV2(byte[] bytes, int n)
        {
            if (bytes.Length < HeaderBytes + 2) throw new InvalidDataException("GTDM v2: no taps");
            int k = bytes[16], sh = bytes[17], body = HeaderBytes + 2 + 4 * k;
            if (bytes.Length < body || sh > 30) throw new InvalidDataException($"GTDM v2: {k} taps, shift {sh}");
            var off = new int[k];
            var w = new long[k];
            for (int t = 0; t < k; t++)
            {
                int p = 18 + 4 * t, dr = (sbyte)bytes[p], dc = (sbyte)bytes[p + 1];
                if (dr < -2 || dr > 0 || dc < -2 || dc > 2 || (dr == 0 && dc >= 0)) throw new InvalidDataException($"GTDM v2: tap ({dr}, {dc})");
                off[t] = dr * n + dc;
                w[t] = (short)(bytes[p + 2] | bytes[p + 3] << 8);
            }
            long half = sh > 0 ? 1L << (sh - 1) : 0;
            var u = Inflate(bytes, body, n * n * 2, out int end);
            var v = new int[n * n];
            int pos = 0;
            for (int r = 0; r < n; r++)
            {
                int row = r * n;
                if (r < 2 || n < 5)
                {
                    for (int c = 0; c < n; c++) v[row + c] = Residual(u, ref pos, end) + Planar(v, n, r, c, row + c);
                    continue;
                }
                v[row] = Residual(u, ref pos, end) + v[row - n];
                v[row + 1] = Residual(u, ref pos, end) + v[row] + v[row + 1 - n] - v[row - n];
                for (int i = row + 2, last = row + n - 3; i <= last; i++)
                {
                    long acc = half;
                    for (int t = 0; t < k; t++) acc += w[t] * v[i + off[t]];
                    v[i] = Residual(u, ref pos, end) + (int)(acc >> sh);
                }
                for (int i = row + n - 2; i < row + n; i++) v[i] = Residual(u, ref pos, end) + v[i - 1] + v[i - n] - v[i - n - 1];
            }
            if (pos != end) throw new InvalidDataException($"GTDM v2: {end - pos} bytes left over");
            return v;
        }

        /// <summary>The height at fractional sample (x east, y north), bilinear, clamped to the cell; 0 for <see cref="Sea"/>.</summary>
        public float Bilinear(double x, double y)
        {
            var Heights = this.Heights;
            if (Heights == null) return 0f;
            int m = N - 1;
            x = x < 0 ? 0 : x > m ? m : x;
            y = y < 0 ? 0 : y > m ? m : y;
            int c = Math.Min((int)x, m - 1), r = Math.Min((int)y, m - 1);
            float tx = (float)(x - c), ty = (float)(y - r);
            int i = r * N + c;
            float h00 = Heights[i], h10 = Heights[i + 1], h01 = Heights[i + N], h11 = Heights[i + N + 1];
            return (h00 + (h10 - h00) * tx) * (1 - ty) + (h01 + (h11 - h01) * tx) * ty;
        }
    }
}

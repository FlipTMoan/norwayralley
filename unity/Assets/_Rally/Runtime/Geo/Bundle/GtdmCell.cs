using System;
using System.IO;
using System.IO.Compression;

namespace Rally.Geo
{
    /// <summary>
    /// One GTDM cell of the bundle's coarse terrain (bake/bake_terrain.py is the byte-level spec and the reference reader): the
    /// 8192 m cell (i, j) as <see cref="N"/> × <see cref="N"/> heights <see cref="Spacing"/> apart, row 0 the south edge, sample
    /// (r, c) at E = 8192 i + Spacing c, N = 8192 j + Spacing r. The edges are shared with the neighbours (column N − 1 of cell i is
    /// column 0 of cell i + 1), so a point is always read from one cell and the surface is continuous across cells.
    /// The heights are decoded once, when the cell is made (0.3 MB packed into ~50–150 KB).
    /// </summary>
    public sealed class GtdmCell
    {
        public const int Version = 1;
        const int HeaderBytes = 16;

        public readonly int N;
        public readonly float Spacing;
        /// <summary>Metres, row-major from the south-west sample; null for <see cref="Sea"/>.</summary>
        public readonly float[] Heights;

        /// <summary>A covered cell without a file: open sea, 0 everywhere.</summary>
        public static readonly GtdmCell Sea = new GtdmCell();

        GtdmCell() { N = 401; Spacing = 20.48f; }

        /// <summary>The file's bytes; throws <see cref="InvalidDataException"/> on a wrong magic, version or length.</summary>
        public GtdmCell(byte[] bytes)
        {
            if (bytes == null || bytes.Length < HeaderBytes || bytes[0] != 'G' || bytes[1] != 'T' || bytes[2] != 'D' || bytes[3] != 'M') throw new InvalidDataException("not a GTDM cell");
            int version = bytes[4] | bytes[5] << 8;
            if (version != Version) throw new InvalidDataException($"GTDM version {version}, expected {Version}");
            N = bytes[6] | bytes[7] << 8;
            Spacing = BitConverter.ToSingle(bytes, 8);
            float quantum = BitConverter.ToSingle(bytes, 12);
            if (N < 2) throw new InvalidDataException($"GTDM n {N}");
            var raw = new byte[N * N * 2];
            using (var ms = new MemoryStream(bytes, HeaderBytes, bytes.Length - HeaderBytes, false))
            using (var z = new DeflateStream(ms, CompressionMode.Decompress))
            {
                int got = 0;
                while (got < raw.Length) { int k = z.Read(raw, got, raw.Length - got); if (k <= 0) break; got += k; }
                if (got != raw.Length) throw new InvalidDataException($"GTDM: {got} bytes, expected {raw.Length}");
            }
            // The inverse of the planar predictor (left + up − upleft; first row: left; first column: up), in quanta.
            var v = new int[N * N];
            for (int r = 0; r < N; r++)
                for (int c = 0; c < N; c++)
                {
                    int i = r * N + c;
                    int res = (short)(raw[2 * i] | raw[2 * i + 1] << 8);
                    int p = r == 0 ? (c == 0 ? 0 : v[i - 1]) : c == 0 ? v[i - N] : v[i - 1] + v[i - N] - v[i - N - 1];
                    v[i] = res + p;
                }
            Heights = new float[N * N];
            for (int i = 0; i < v.Length; i++) Heights[i] = v[i] * quantum;
        }

        /// <summary>The height at fractional sample (x east, y north), bilinear, clamped to the cell; 0 for <see cref="Sea"/>.</summary>
        public float Bilinear(double x, double y)
        {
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

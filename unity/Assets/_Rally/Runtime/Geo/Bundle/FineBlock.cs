using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Rally.Core;

namespace Rally.Geo
{
    /// <summary>
    /// One GTFN file of the bundle's fine ground (bake/bake_fine.py is the byte-level spec): the baked 256 m tiles of a 2048 m block
    /// (the game's coarse tile), each 129 × 129 samples 2 m apart from Kartverket's 1 m model in the adaptive coding (<see cref="AdaptiveGround"/>:
    /// within 10 cm near every road, coarser away from them). The block stays packed (10–100 KB); a tile is decoded when it is asked
    /// for and not kept, the world holds its own copy.
    /// </summary>
    public sealed class FineBlock
    {
        public const int TileM = 256, Side = 8, BlockM = TileM * Side, TileSamples = 129;
        const int Top = 64, Lattice = 16;
        const int HeaderBytes = 16;

        readonly byte[] bytes;
        readonly ulong mask;

        /// <summary>The file's bytes; throws <see cref="InvalidDataException"/> on a wrong magic, version, side or offset.</summary>
        public FineBlock(byte[] bytes)
        {
            if (bytes == null || bytes.Length < HeaderBytes || bytes[0] != 'G' || bytes[1] != 'T' || bytes[2] != 'F' || bytes[3] != 'N') throw new InvalidDataException("not a GTFN block");
            int version = BitConverter.ToUInt16(bytes, 4), side = BitConverter.ToUInt16(bytes, 6);
            if (version != 1 || side != Side) throw new InvalidDataException($"GTFN version {version}, side {side}; expected 1 and {Side}");
            this.bytes = bytes;
            mask = BitConverter.ToUInt64(bytes, 8);
            int n = Bits(mask), at = HeaderBytes + 4 * (n + 1);
            if (bytes.Length < at) throw new InvalidDataException("GTFN: short");
            for (int k = 0; k <= n; k++)
            {
                int o = Offset(k);
                if (o < at || o > bytes.Length || k == n && o != bytes.Length) throw new InvalidDataException("GTFN: bad offsets");
                at = o;
            }
        }

        static int Bits(ulong v) { int n = 0; for (; v != 0; v &= v - 1) n++; return n; }

        int Offset(int k) => BitConverter.ToInt32(bytes, HeaderBytes + 4 * k);

        /// <summary>Is the tile (column from the west, row from the south, 0–7) baked?</summary>
        public bool Has(int col, int row) => (mask >> (row * Side + col) & 1) != 0;

        /// <summary>Where the tile's bytes stand in <see cref="Bytes"/> (a tile the block has).</summary>
        public (int from, int length) Span(int col, int row)
        {
            int k = Bits(mask & ((1UL << (row * Side + col)) - 1)), from = Offset(k);
            return (from, Offset(k + 1) - from);
        }

        internal byte[] Bytes => bytes;

        /// <summary>The tile's samples 2 m apart, in millimetres from the south-west; null where the block has none.</summary>
        public int[] Tile(int col, int row)
        {
            if (!Has(col, row)) return null;
            var (from, length) = Span(col, row);
            return AdaptiveGround.Decode(bytes, from, length, TileSamples, Top, Lattice);
        }

        /// <summary>
        /// The tile as the game's 257 × 257 heights 1 m apart (metres), cubic between the 2 m samples (a third less error on road edges and
        /// banks than linear), within the frame's streaming budget (WorkBudget). An edge depends on that edge's samples only: tiles meet exactly.
        /// </summary>
        public static async Task Fill(int[] mm, HeightGrid grid, CancellationToken ct)
        {
            const int m = TileSamples, n = 2 * m - 1;
            await WorkBudget.Slice();
            ct.ThrowIfCancellationRequested();
            long t0 = FrameProbe.Start();
            var fine = new int[n * n];
            for (int r = 0; r < m; r++)
                for (int c = 0; c < m; c++)
                {
                    int i = r * m + c, o = 2 * r * n + 2 * c, h = mm[i];
                    fine[o] = h;
                    if (c + 1 < m) fine[o + 1] = AdaptiveGround.Between(c > 0 ? mm[i - 1] : 2 * h - mm[i + 1], h, mm[i + 1], c + 2 < m ? mm[i + 2] : 2 * mm[i + 1] - h);
                }
            for (int r = 1; r < n; r += 2)
                for (int c = 0; c < n; c++)
                {
                    int o = r * n + c, a = fine[o - n], b = fine[o + n];
                    fine[o] = AdaptiveGround.Between(r > 1 ? fine[o - 3 * n] : 2 * a - b, a, b, r + 3 < n ? fine[o + 3 * n] : 2 * b - a);
                }
            FrameProbe.Stop("dem.fine", t0);
            await WorkBudget.Slice();
            ct.ThrowIfCancellationRequested();
            t0 = FrameProbe.Start();
            var heights = grid.Heights;
            for (int k = 0; k < fine.Length; k++) heights[k] = fine[k] * 0.001f;
            FrameProbe.Stop("dem.fine", t0);
            grid.Version++;
        }
    }
}

using System;
using Unity.Collections;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// Heights of a baked tile (plan_20261130_baked_tracks §2): whole millimetres as int32, each sample stored as the
    /// difference to the sample above it (row r − row r−1; row 0 to its west neighbour), so smooth ground and an all-zero
    /// carve delta deflate to little. A round trip is within 0.5 mm (rounding to the millimetre), and a grid restored from
    /// the bytes encodes to the same bytes again.
    /// </summary>
    public static class HeightCodec
    {
        /// <summary>Metres → whole millimetres (rounded to nearest).</summary>
        public static int Mm(float h) => (int)math.round(h * 1000.0);

        /// <summary>
        /// <paramref name="heights"/> (n × n, row-major) as row-delta millimetres; with <paramref name="minus"/> the millimetres of
        /// heights − minus (the carve delta HGT1 over the base), each side rounded on its own so <see cref="Decode"/> with the
        /// restored base gives the heights to the rounded millimetre.
        /// </summary>
        public static byte[] Encode(NativeArray<float> heights, int n, NativeArray<float> minus = default)
        {
            if (heights.Length != n * n) throw new ArgumentException("heights is not n × n", nameof(heights));
            var mm = new int[n * n];
            for (int i = 0; i < mm.Length; i++) mm[i] = Mm(heights[i]) - (minus.IsCreated ? Mm(minus[i]) : 0);
            var bytes = new byte[mm.Length * 4];
            for (int r = n - 1; r >= 0; r--)
                for (int c = n - 1; c >= 0; c--)
                {
                    int i = r * n + c;
                    int prev = r > 0 ? mm[i - n] : c > 0 ? mm[i - 1] : 0;
                    Put(bytes, i, mm[i] - prev);
                }
            return bytes;
        }

        /// <summary>The bytes of <see cref="Encode"/> back into <paramref name="into"/>; with <paramref name="plus"/> (the restored base) added in millimetres.</summary>
        public static void Decode(byte[] bytes, int n, NativeArray<float> into, NativeArray<float> plus = default)
        {
            if (bytes == null || bytes.Length != n * n * 4 || into.Length != n * n) throw new ArgumentException("height chunk is not n × n int32");
            var mm = new int[n * n];
            for (int r = 0; r < n; r++)
                for (int c = 0; c < n; c++)
                {
                    int i = r * n + c;
                    int prev = r > 0 ? mm[i - n] : c > 0 ? mm[i - 1] : 0;
                    mm[i] = prev + BitConverter.ToInt32(bytes, i * 4);
                }
            for (int i = 0; i < mm.Length; i++) into[i] = (mm[i] + (plus.IsCreated ? Mm(plus[i]) : 0)) / 1000f;
        }

        static void Put(byte[] b, int i, int v) { b[i * 4] = (byte)v; b[i * 4 + 1] = (byte)(v >> 8); b[i * 4 + 2] = (byte)(v >> 16); b[i * 4 + 3] = (byte)(v >> 24); }
    }
}

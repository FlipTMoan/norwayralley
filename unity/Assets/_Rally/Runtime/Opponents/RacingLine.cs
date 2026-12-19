using Unity.Mathematics;

namespace Rally.Opponents
{
    /// <summary>
    /// The racing line inside the road (plan §3.2): every point may move sideways within the corridor [−(half − keep), half − keep] of
    /// its stage-line sample; a few passes of "move toward the midpoint of the neighbours, clamp to the corridor" pull the line tight,
    /// an approximation of the minimum-curvature line that costs O(n) a pass. It works on every <see cref="Stride"/>-th sample (the
    /// pull spreads that much further a pass) and interpolates the offsets between. On a closed stage the whole carriageway is used.
    /// </summary>
    public static class RacingLine
    {
        public const int Stride = 3;
        public const int Passes = 120;

        static readonly float2[] c = new float2[PathBuffer.Capacity / Stride + 2], n = new float2[PathBuffer.Capacity / Stride + 2];
        static readonly float[] o = new float[PathBuffer.Capacity / Stride + 2], lim = new float[PathBuffer.Capacity / Stride + 2];
        static readonly int[] idx = new int[PathBuffer.Capacity / Stride + 2];

        /// <summary>Relax the line over samples [<paramref name="a"/>, <paramref name="b"/>): the first point and the last keep their offsets.</summary>
        public static void Relax(PathBuffer path, int a, int b, float keep)
        {
            int m = 0;
            for (int i = a; i < b; i += Stride) idx[m++] = i;
            if (idx[m - 1] != b - 1) idx[m++] = b - 1;
            if (m < 3) return;
            for (int k = 0; k < m; k++)
            {
                int i = idx[k];
                c[k] = path.Centre(i);
                n[k] = path.Right(i);
                lim[k] = math.max(0f, path.Half(i) - keep);
                o[k] = math.clamp(path.Offset(i), -lim[k], lim[k]);
            }
            for (int pass = 0; pass < Passes; pass++)
                for (int k = 1; k < m - 1; k++)
                {
                    var mid = 0.5f * (c[k - 1] + n[k - 1] * o[k - 1] + c[k + 1] + n[k + 1] * o[k + 1]);
                    o[k] = math.clamp(math.dot(mid - c[k], n[k]), -lim[k], lim[k]);
                }
            for (int k = 0; k + 1 < m; k++)
            {
                int i0 = idx[k], i1 = idx[k + 1];
                for (int i = i0; i < i1; i++)
                {
                    float t = (float)(i - i0) / (i1 - i0);
                    float l = math.max(0f, path.Half(i) - keep);
                    path.Offset(i) = math.clamp(math.lerp(o[k], o[k + 1], t), -l, l);
                }
            }
            path.Offset(b - 1) = o[m - 1];
        }
    }
}

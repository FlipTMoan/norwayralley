using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Rally.Core;
using Rally.Geo;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// The ground at the sharp cliffs (Resources/Nature/Ground.bytes, bake/bake_nature.py --ground): squares of Kartverket's DTM 10 heights every
    /// 8–12 m, where the bundle's 20 m heights round a cliff's edge off. The coarse tiles there take them (<see cref="Override"/>, as
    /// <see cref="Torghatten.OverrideGround"/>), and <see cref="CliffMesh"/> draws the square as rock of its own that keeps its edges at a distance.
    /// No square holds a road (the bake checks it).
    /// </summary>
    public sealed class NatureGround
    {
        public string Name;
        public double E0, N0;
        public float Cell;
        /// <summary>Samples a side, 2^k + 1.</summary>
        public int N;
        byte[] packed;
        float[] h;
        /// <summary>The heights (m), rows south to north; unpacked when first asked for.</summary>
        public float[] H
        {
            get { if (h == null) { h = Unpack(packed, N); packed = null; } return h; }
            set => h = value;
        }

        static float[] Unpack(byte[] b, int n)
        {
            var raws = new MemoryStream(n * n * 2);
            using (var z = new DeflateStream(new MemoryStream(b), CompressionMode.Decompress)) z.CopyTo(raws);
            var d = raws.GetBuffer();
            int at = 0;
            var v = new int[n * n];
            var h = new float[n * n];
            for (int k = 0; k < v.Length; k++)
            {
                int raw = 0, shift = 0, x;
                do { x = d[at++]; raw |= (x & 127) << shift; shift += 7; } while (x > 127);
                int row = k / n, col = k % n;
                int left = col > 0 ? v[k - 1] : 0, down = row > 0 ? v[k - n] : 0, dl = col > 0 && row > 0 ? v[k - n - 1] : 0;
                v[k] = ((raw >> 1) ^ -(raw & 1)) + left + down - dl;
                h[k] = v[k] * 0.1f;
            }
            return h;
        }

        public float Span => (N - 1) * Cell;
        public double2 Centre => new double2(E0 + Span / 2, N0 + Span / 2);
        /// <summary>Metres from the edge over which a square blends into the tile's own ground.</summary>
        public const float Blend = 64f;

        /// <summary>The square's height at a point (bilinear) and how much it counts there: 0 at its edge and outside … 1 from <see cref="Blend"/> m in.</summary>
        public float Sample(double e, double n, out float weight)
        {
            double fx = (e - E0) / Cell, fy = (n - N0) / Cell, edge = math.min(math.min(fx, fy), math.min(N - 1 - fx, N - 1 - fy)) * Cell;
            weight = math.smoothstep(0f, Blend, (float)edge);
            if (edge < 0) { weight = 0f; return float.NaN; }
            int c = math.min((int)fx, N - 2), r = math.min((int)fy, N - 2);
            float u = (float)(fx - c), v = (float)(fy - r);
            return math.lerp(math.lerp(H[r * N + c], H[r * N + c + 1], u), math.lerp(H[(r + 1) * N + c], H[(r + 1) * N + c + 1], u), v);
        }

        /// <summary>The square with every second sample (phones: a quarter of the work).</summary>
        public NatureGround Halved()
        {
            int n = (N + 1) / 2;
            var o = new NatureGround { Name = Name, E0 = E0, N0 = N0, Cell = Cell * 2, N = n, H = new float[n * n] };
            for (int r = 0; r < n; r++) for (int c = 0; c < n; c++) o.H[r * n + c] = H[r * 2 * N + c * 2];
            return o;
        }

        /// <summary>The squares of a Ground.bytes file (the format: bake_nature.py write_ground); empty if it is not one.</summary>
        public static List<NatureGround> Parse(byte[] b)
        {
            var list = new List<NatureGround>();
            if (b == null || b.Length < 8 || Encoding.ASCII.GetString(b, 0, 4) != "NGRD") return list;
            using var r = new BinaryReader(new MemoryStream(b, 4, b.Length - 4), Encoding.UTF8);
            int count = r.ReadInt32();
            var packed = new int[count];
            for (int i = 0; i < count; i++)
            {
                var g = new NatureGround { Name = Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32())), E0 = r.ReadDouble(), N0 = r.ReadDouble(), Cell = r.ReadSingle(), N = r.ReadInt32() };
                packed[i] = r.ReadInt32();
                list.Add(g);
            }
            for (int i = 0; i < count; i++) list[i].packed = r.ReadBytes(packed[i]);
            return list;
        }

        static List<NatureGround> all;
        /// <summary>The squares of the game's own file (read once).</summary>
        public static List<NatureGround> All
        {
            get
            {
                if (all == null)
                {
                    var t = Resources.Load<TextAsset>("Nature/Ground");
                    all = Parse(t != null ? t.bytes : null);
                    if (t != null) Resources.UnloadAsset(t);
                }
                return all;
            }
        }

        /// <summary>
        /// A coarse tile's heights (<paramref name="n"/> × <paramref name="n"/>, <paramref name="cell"/> m apart from <paramref name="origin"/>, rows south to
        /// north) take the squares' ground (TileWorld.OnTileData, before the edges are stitched: tiles that share an edge take the same). Returns the samples changed.
        /// </summary>
        public static int Override(Utm33 origin, float cell, int n, NativeArray<float> h, List<NatureGround> squares = null)
        {
            int changed = 0;
            foreach (var g in squares ?? All)
            {
                int c0 = math.max(0, (int)math.ceil((g.E0 - origin.E) / cell)), c1 = math.min(n - 1, (int)math.floor((g.E0 + g.Span - origin.E) / cell));
                int r0 = math.max(0, (int)math.ceil((g.N0 - origin.N) / cell)), r1 = math.min(n - 1, (int)math.floor((g.N0 + g.Span - origin.N) / cell));
                for (int r = r0; r <= r1; r++)
                    for (int c = c0; c <= c1; c++)
                    {
                        float y = g.Sample(origin.E + c * cell, origin.N + r * cell, out float w);
                        if (w <= 0f) continue;
                        h[r * n + c] = math.lerp(h[r * n + c], y, w);
                        changed++;
                    }
            }
            return changed;
        }
    }
}

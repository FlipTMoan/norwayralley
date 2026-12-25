using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// Saltstraumen: whirlpools (the largest about 10 m across; drawn up to 26 m with the foam round them) and streaks of foam on the strongest tidal current in the world (up to 20 knots, 400 million m³ each
    /// way every six hours: Wikipedia), drawn on the sea with Rally/Fall (parts 3 and 4). They follow <see cref="Tide.Current"/>: gone when the tide turns.
    /// </summary>
    public static class Maelstrom
    {
        /// <summary>The strait's middle from Saltfjorden (north) into Skjerstadfjorden (EPSG:25833, from the shoreline in Kartverket's heights).</summary>
        public static readonly double2[] Line =
        {
            new double2(483190, 7457600), new double2(483200, 7457400), new double2(483330, 7457240), new double2(483470, 7457080), new double2(483520, 7456900), new double2(483650, 7456780), new double2(483900, 7456650),
        };
        public static readonly double2 Centre = new double2(483450, 7457080);
        public const float Range = 3500f, Half = 70f, Lift = Water.SeaLevel + 0.2f;
        public const int Whirls = 18;

        static double2 At(float s, out float2 dir)
        {
            for (int i = 1; i < Line.Length; i++)
            {
                float l = (float)math.distance(Line[i - 1], Line[i]);
                dir = (float2)((Line[i] - Line[i - 1]) / l);
                if (s <= l || i == Line.Length - 1) return Line[i - 1] + (double2)dir * math.min(s, l);
                s -= l;
            }
            dir = new float2(0, 1); return Line[0];
        }

        public static float Length { get { float l = 0; for (int i = 1; i < Line.Length; i++) l += (float)math.distance(Line[i - 1], Line[i]); return l; } }

        /// <summary>The whirls' places and radii (m): seeded, spread along the strait, off its middle, none near another.</summary>
        public static List<(double2 p, float r, bool left)> Places()
        {
            var o = new List<(double2, float, bool)>();
            var rng = new Unity.Mathematics.Random(8055);
            float len = Length;
            for (int k = 0; k < 400 && o.Count < Whirls; k++)
            {
                float s = rng.NextFloat(0.12f, 0.85f) * len, lat = rng.NextFloat(-1f, 1f) * Half * 0.75f, r = rng.NextFloat(4.5f, 13f);
                var c = At(s, out var d) + (double2)(new float2(d.y, -d.x) * lat);
                bool free = true;
                foreach (var (p, r2, _) in o) free &= math.distance(p, c) > (r + r2) * 1.7;
                if (free) o.Add((c, r, lat < 0));   // the current is faster in the middle: each side turns its own way
            }
            return o;
        }

        /// <summary>The mesh in the frame of <see cref="Centre"/> at sea level; <paramref name="water"/>: is there sea at a point (null: everywhere).</summary>
        public static Mesh Build(Func<double2, bool> water)
        {
            var pos = new List<Vector3>(); var nrm = new List<Vector3>(); var col = new List<Color32>(); var uv = new List<Vector4>(); var idx = new List<int>();
            void V(double2 p, float y, Vector4 t, float a) { var q = (float2)(p - Centre); pos.Add(new Vector3(q.x, y, q.y)); nrm.Add(Vector3.up); uv.Add(t); col.Add(new Color32(255, 0, 40, (byte)(255 * a))); }
            // The foam streaks: a sheet along the strait, 9 across.
            float len = Length; int rows = (int)(len / 14f), cols = 9;
            for (int i = 0; i <= rows; i++)
            {
                float s = len * i / rows;
                var c = At(s, out var d); At(math.max(0, s - 25), out var d0); At(math.min(len, s + 25), out var d1);
                d = math.normalize(d0 + d1); var side = new float2(d.y, -d.x);
                for (int k = 0; k < cols; k++)
                {
                    float u = k / (float)(cols - 1), x = (u * 2 - 1) * Half;
                    var p = c + (double2)(side * x);
                    float a = math.saturate(math.min(i, rows - i) / 6f) * math.saturate((1 - math.abs(u * 2 - 1)) * 3f) * (water == null || water(p) ? 1f : 0f);
                    V(p, Lift, new Vector4(x, s, 4, 0.3f), a);
                }
            }
            for (int i = 0; i < rows; i++)
                for (int k = 0; k + 1 < cols; k++) { int a = i * cols + k; idx.Add(a); idx.Add(a + cols); idx.Add(a + cols + 1); idx.Add(a); idx.Add(a + cols + 1); idx.Add(a + 1); }
            foreach (var (p, r, left) in Places())
            {
                if (water != null && !(water(p) && water(p + new double2(r, 0)) && water(p - new double2(r, 0)) && water(p + new double2(0, r)) && water(p - new double2(0, r)))) continue;
                int b = pos.Count; float seed = math.frac((float)p.x * 0.0371f + r);
                foreach (var q in new[] { new float2(-1, -1), new float2(-1, 1), new float2(1, 1), new float2(1, -1) })
                    V(p + (double2)(q * r), Lift + 0.05f, new Vector4(left ? q.x : -q.x, q.y, 3, seed), 1f);
                idx.Add(b); idx.Add(b + 1); idx.Add(b + 2); idx.Add(b); idx.Add(b + 2); idx.Add(b + 3);
            }
            var m = new Mesh { name = "Saltstraumen" };
            m.SetVertices(pos); m.SetNormals(nrm); m.SetColors(col); m.SetUVs(0, uv); m.SetTriangles(idx, 0);
            m.RecalculateBounds(); m.UploadMeshData(true);
            return m;
        }
    }
}

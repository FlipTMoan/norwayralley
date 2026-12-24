using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>One arm of a named waterfall: its line downstream (EPSG:25833, from OSM's river and Kartverket's heights) with the heights, and its width.</summary>
    public sealed class FallStrand
    {
        /// <summary>E, N, height (m), E, N, height … from the lip down (bake/bake_nature.py).</summary>
        public double[] Line;
        /// <summary>Width of the water at spring flood (m), at the lip and at the foot.</summary>
        public float Top, Foot;
        public int Count => Line.Length / 3;
        public double2 At(int i) => new double2(Line[i * 3], Line[i * 3 + 1]);
        public float HeightAt(int i) => (float)Line[i * 3 + 2];
    }

    /// <summary>A named waterfall (<see cref="NatureSites.Falls"/>).</summary>
    public sealed class FallSpec
    {
        public string Name;
        public FallStrand[] Strands;
        /// <summary>A regulated river: the days of the year it runs full (0: free).</summary>
        public int FromDay, ToDay;
        /// <summary>How far (m) its spray wets a road and the windscreen at spring flood; 0: none reaches a road.</summary>
        public float SprayM;
        public double2 Centre { get { var s = Strands[0]; return (s.At(0) + s.At(s.Count - 1)) / 2; } }
        /// <summary>From the highest lip to the lowest foot (m).</summary>
        public float Drop
        {
            get
            {
                float hi = float.MinValue, lo = float.MaxValue;
                foreach (var s in Strands) { hi = math.max(hi, s.HeightAt(0)); lo = math.min(lo, s.HeightAt(s.Count - 1)); }
                return hi - lo;
            }
        }
    }

    /// <summary>
    /// A waterfall's mesh for Rally/Fall (the parts and vertex data: Fall.shader). The water follows the drawn ground column by column;
    /// where the rock falls away faster than water can fall it leaves the rock (<see cref="Leap"/>), so a cliff gets a free veil and a
    /// slope a cascade, without a word about it in the table. Mist stands where the water lands.
    /// </summary>
    public sealed class FallMesh
    {
        public const float Lift = 0.35f, Gravity = 9.81f, LipSpeed = 2.6f, MaxSpeed = 32f;
        /// <summary>A landing gets mist from this much fall (m) in one go.</summary>
        public const float MistFrom = 7f;

        readonly List<Vector3> pos = new List<Vector3>(), nrm = new List<Vector3>();
        readonly List<Color32> col = new List<Color32>();
        readonly List<Vector4> uv = new List<Vector4>();
        readonly List<int> idx = new List<int>();
        /// <summary>Where the water lands (mesh-local; w: the size of its mist, m): the spray over a road, the sound, the tests.</summary>
        public readonly List<float4> Landings = new List<float4>();
        public int Vertices => pos.Count;
        public int Triangles => idx.Count / 3;
        public void Clear() { pos.Clear(); nrm.Clear(); col.Clear(); uv.Clear(); idx.Clear(); Landings.Clear(); }
        public IReadOnlyList<Vector3> Positions => pos;
        public IReadOnlyList<Vector4> Uvs => uv;

        /// <summary>
        /// The water's height along one column: <paramref name="ground"/> every <paramref name="step"/> m, or higher where water that ran off a
        /// point above at <see cref="LipSpeed"/> is still in the air (a parabola from each point before it).
        /// </summary>
        public static void Leap(float[] ground, float step, float[] water)
        {
            int n = ground.Length;
            for (int i = 0; i < n; i++) water[i] = ground[i];
            for (int i = 0; i < n; i++)
            {
                if (water[i] > ground[i]) continue;   // still in the air here: it does not leap again
                for (int k = 1; i + k < n; k++)
                {
                    float t = k * step / LipSpeed, y = ground[i] - 0.5f * Gravity * t * t;
                    if (y <= ground[i + k]) break;
                    water[i + k] = math.max(water[i + k], y);
                }
            }
        }

        /// <summary>
        /// Adds <paramref name="fall"/> in the frame of <paramref name="origin"/>. <paramref name="ground"/>: the drawn ground, NaN where none is
        /// loaded (the table's heights then). <paramref name="blocked"/>: a road on the ground crosses here: no water over it.
        /// <paramref name="detail"/> 1, or less on phones (fewer rows, columns and mist).
        /// </summary>
        public void Add(FallSpec fall, Func<double2, float> ground, Func<double2, bool> blocked, double2 origin, float detail)
        {
            for (int s = 0; s < fall.Strands.Length; s++) Strand(fall.Strands[s], s + 1, ground, blocked, origin, detail);
        }

        void Strand(FallStrand st, int salt, Func<double2, float> ground, Func<double2, bool> blocked, double2 origin, float detail)
        {
            // The line every `step` m.
            int m = st.Count;
            var at = new float[m];
            for (int i = 1; i < m; i++) at[i] = at[i - 1] + (float)math.distance(st.At(i), st.At(i - 1));
            float len = at[m - 1], step = math.clamp(len / 160f, 1.5f, 4f) / math.clamp(detail, 0.4f, 1f);
            int n = math.max(4, (int)math.ceil(len / step) + 1);
            step = len / (n - 1);
            var p = new double2[n]; var baked = new float[n];
            for (int i = 0, k = 0; i < n; i++)
            {
                float d = i * step;
                while (k < m - 2 && at[k + 1] < d) k++;
                float t = math.saturate((d - at[k]) / math.max(at[k + 1] - at[k], 1e-3f));
                p[i] = math.lerp(st.At(k), st.At(k + 1), t); baked[i] = math.lerp(st.HeightAt(k), st.HeightAt(k + 1), t);
            }
            var side = new float2[n];
            for (int i = 0; i < n; i++)
            {
                var d = (float2)(p[math.min(i + 4, n - 1)] - p[math.max(i - 4, 0)]);
                d = math.normalizesafe(d, new float2(0, 1));
                side[i] = new float2(d.y, -d.x);
            }
            float widest = math.max(st.Top, st.Foot);
            int cols = math.clamp((int)math.round(widest / 3f * math.clamp(detail, 0.4f, 1f)) + 2, 3, 9);
            float Width(int i) => math.lerp(st.Top, st.Foot, i / (float)(n - 1));
            float G(int i, float lat, bool lift)
            {
                var q = p[i] + (double2)(side[i] * lat);
                float g = ground != null ? ground(q) : float.NaN;
                return (float.IsNaN(g) ? baked[i] : g) + (lift ? Lift : 0f);
            }
            var open = new float[n];
            for (int i = 0; i < n; i++) open[i] = blocked != null && blocked(p[i]) ? 0f : 1f;

            // Each column's own water line.
            var y = new float[cols, n]; var free = new float[cols, n]; var wet = new float[cols, n];
            var bed = new float[n];
            for (int i = 0; i < n; i++) bed[i] = math.min(G(i, 0f, true), math.min(G(i, -0.2f * Width(i), true), G(i, 0.2f * Width(i), true)));
            var g0 = new float[n]; var w0 = new float[n];
            for (int c = 0; c < cols; c++)
            {
                float u = c / (float)(cols - 1) - 0.5f;
                for (int i = 0; i < n; i++) g0[i] = G(i, u * Width(i), true);
                Leap(g0, step, w0);
                for (int i = 0; i < n; i++)
                {
                    y[c, i] = w0[i]; free[c, i] = math.saturate((w0[i] - g0[i]) / 3f);
                    // Water fills the bed, it does not climb its walls: gone where the rock stands well over the middle.
                    float over = g0[i] - bed[i] - 0.45f * math.abs(u) * Width(i);
                    wet[c, i] = 1f - math.smoothstep(0.8f, 2.8f, over);
                }
            }
            // The middle column's travel time (s) and steepness.
            int mid = cols / 2;
            var time = new float[n]; var steep = new float[n];
            float v = LipSpeed;
            for (int i = 1; i < n; i++)
            {
                float drop = y[mid, i - 1] - y[mid, i], d = math.sqrt(step * step + drop * drop);
                float keep = math.exp(-0.06f * d * (1f - 0.7f * free[mid, i]));   // the rock brakes it, the air hardly
                v = math.clamp(math.sqrt(math.max(0f, v * v * keep + 2f * Gravity * 0.55f * drop)), 1.2f, MaxSpeed);
                time[i] = time[i - 1] + d / v;
                steep[i] = math.max(0f, drop) / step;
            }
            for (int i = 0; i < n; i++)   // whiteness lags: foam runs on below a drop
            {
                float w = math.saturate(steep[i] * 1.6f + 0.1f);
                steep[i] = i == 0 ? w : math.max(w, steep[i - 1] - step / 18f);
            }

            float seed = math.frac(salt * 0.377f + widest * 0.131f);
            // The wet rock: wider than the water, close to the ground.
            Sheet(3, 2, 0f, (c, i, u) => new float3((float2)(p[i] - origin) + side[i] * (u * (Width(i) * 1.9f + 5f)), G(i, u * (Width(i) * 1.9f + 5f), false) + 0.18f));
            Sheet(cols, 0, 0f, (c, i, u) => new float3((float2)(p[i] - origin) + side[i] * (u * Width(i)), y[c, i]));
            if (detail > 0.7f)   // a second, thinner sheet in front of it: depth in the streaks
                Sheet(cols, 0, 0.37f, (c, i, u) => new float3((float2)(p[i] - origin) + side[i] * (u * Width(i) * 0.8f), y[c, i] + 0.25f + 0.5f * steep[i]));

            void Sheet(int nc, int part, float salt2, Func<int, int, float, float3> place)
            {
                int i0 = pos.Count;
                for (int i = 0; i < n; i++)
                    for (int c = 0; c < nc; c++)
                    {
                        float u = c / (float)(nc - 1) - 0.5f;
                        var q = place(c, i, u);
                        pos.Add(new Vector3(q.x, q.z, q.y));
                        nrm.Add(Vector3.up);
                        float a = (part == 0 ? wet[c, i] : 1f) * open[i] * math.saturate(i * step / 4f) * math.saturate((n - 1 - i) * step / 5f + 0.15f);
                        col.Add(new Color32(B(steep[i]), B(part == 0 ? free[math.min(c, cols - 1), i] : 0f), B(Width(i) / 60f), B(a)));
                        uv.Add(new Vector4(c / (float)(nc - 1), time[i], part, math.frac(seed + salt2)));
                    }
                for (int i = 0; i + 1 < n; i++)
                {
                    if (open[i] + open[i + 1] <= 0f) continue;
                    for (int c = 0; c + 1 < nc; c++)
                    {
                        int a = i0 + i * nc + c, b = a + 1, d = a + nc, e = d + 1;
                        idx.Add(a); idx.Add(b); idx.Add(e); idx.Add(a); idx.Add(e); idx.Add(d);
                    }
                }
                for (int i = 0; i < n; i++)
                    for (int c = 0; c < nc; c++)
                    {
                        Vector3 P(int ii, int cc) => pos[i0 + math.clamp(ii, 0, n - 1) * nc + math.clamp(cc, 0, nc - 1)];
                        var nn = Vector3.Cross(P(i + 1, c) - P(i - 1, c), P(i, c + 1) - P(i, c - 1));
                        if (nn.y < 0) nn = -nn;
                        nrm[i0 + i * nc + c] = nn.sqrMagnitude > 1e-9f ? nn.normalized : Vector3.up;
                    }
            }

            // Landings: a run of steep water that ends (or eases) has thrown its fall into spray there; the foot of the whole arm always does.
            float fell = 0f;
            for (int i = 1; i < n; i++)
            {
                float drop = y[mid, i - 1] - y[mid, i];
                bool last = i == n - 1;
                if (drop > step * 0.9f && !last) { fell += drop; continue; }
                if (last) fell = math.max(fell, 0.5f * (y[mid, math.max(0, i - (int)(50f / step))] - y[mid, i]));
                if (fell >= MistFrom && open[i] > 0f) Land(i, fell);
                fell = 0f;
            }
            void Land(int i, float height)
            {
                float size = math.clamp(4f + height * 0.16f, 6f, 34f) * math.clamp(widest / 9f, 0.55f, 1.35f);
                var q = (float2)(p[i] - origin);
                Landings.Add(new float4(q.x, y[mid, i], q.y, size));
                Puffs(new float3(q.x, y[mid, i], q.y), size, math.max(3, (int)math.round(9 * detail)), new float3(side[i].x, 0, side[i].y) * Width(i) * 0.45f, seed + i * 0.0137f);
            }
            // Spray that hangs over the whole of it: a few puffs every 14 m of white water, more by a big river.
            float run = 0f;
            for (int i = 3; i < n - 1; i++)
            {
                run += math.sqrt(step * step + math.square(y[mid, i - 1] - y[mid, i])) * math.saturate(steep[i] * 1.5f - 0.35f);
                if (run < 14f / math.clamp(detail, 0.4f, 1f) || open[i] <= 0f) continue;
                run = 0f;
                var q = (float2)(p[i] - origin);
                Puffs(new float3(q.x, y[mid, i], q.y), math.clamp(widest * 0.95f, 5f, 20f), widest > 10f ? 3 : 2, new float3(side[i].x, 0, side[i].y) * Width(i) * 0.4f, seed + i * 0.0213f, 0.5f);
            }
        }

        void Puffs(float3 foot, float size, int count, float3 across, float seed, float alpha = 0.8f)
        {
            for (int k = 0; k < count; k++)
            {
                float s = math.frac(seed * 13.7f + k * 0.618f), x = math.frac(s * 7.13f + k * 0.37f) * 2f - 1f;
                var c = foot + across * x;
                float z = size * (0.6f + 0.6f * math.frac(s * 5.3f));
                int i = pos.Count;
                for (int j = 0; j < 4; j++)
                {
                    float cx = j == 0 || j == 3 ? -1f : 1f, cy = j < 2 ? -1f : 1f;
                    pos.Add(c); nrm.Add(new Vector3(cx, cy, z)); col.Add(new Color32(255, 0, 0, B(alpha)));
                    uv.Add(new Vector4(cx * 0.5f + 0.5f, cy * 0.5f + 0.5f, 1, s));
                }
                idx.Add(i); idx.Add(i + 1); idx.Add(i + 2); idx.Add(i); idx.Add(i + 2); idx.Add(i + 3);
            }
        }

        static byte B(float v) => (byte)math.round(math.saturate(v) * 255f);

        public Mesh Finish(string name)
        {
            if (pos.Count == 0) return null;
            var m = new Mesh { name = name, indexFormat = pos.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(pos); m.SetNormals(nrm); m.SetColors(col); m.SetUVs(0, uv); m.SetTriangles(idx, 0);
            m.RecalculateBounds();
            var b = m.bounds; b.Expand(40f); m.bounds = b;   // the mist opens and rises in the shader
            m.UploadMeshData(true);
            return m;
        }
    }
}

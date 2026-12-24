using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>
    /// Rock for Rally/Cliff at the sharp cliffs: a <see cref="NatureGround"/> square as triangles no further than a given error from its heights (a
    /// right-triangulated irregular network: large ones on the plateau, small ones along the edges), and the shapes no height map holds
    /// (<see cref="Pulpit"/>, <see cref="Tongue"/>, <see cref="Boulder"/>). Vertex colour: r heath and moss (0 bare rock), g light in the hollows, b 1 on the built shapes (paler rock), a how
    /// solid (the shader thins the square out with a dither towards its edge and on gentle ground, where the terrain itself is right).
    /// </summary>
    public sealed class CliffMesh
    {
        readonly List<Vector3> pos = new List<Vector3>(), nrm = new List<Vector3>();
        readonly List<Color32> col = new List<Color32>();
        readonly List<int> idx = new List<int>();
        public int Vertices => pos.Count;
        public int Triangles => idx.Count / 3;
        public IReadOnlyList<Vector3> Positions => pos;
        public IReadOnlyList<Vector3> Normals => nrm;
        public IReadOnlyList<int> Indices => idx;
        public void Clear() { pos.Clear(); nrm.Clear(); col.Clear(); idx.Clear(); }

        /// <summary>The drawn rock thins out over this far (m) from the square's edge.</summary>
        public const float FadeM = 190f;

        /// <summary>The errors of the network: for each sample the largest height error of leaving it (and all under it) out.</summary>
        public static float[] Errors(float[] h, int size)
        {
            int tile = size - 1;
            if (!math.ispow2(tile)) throw new ArgumentException("2^k + 1 samples a side");
            int tris = tile * tile * 2 - 2, parents = tris - tile * tile;
            var e = new float[size * size];
            for (int i = tris - 1; i >= 0; i--)
            {
                // The triangle's corners from its number (its path down from the two halves of the square).
                int id = i + 2, ax = 0, ay = 0, bx = 0, by = 0, cx = 0, cy = 0;
                if ((id & 1) != 0) bx = by = cx = tile; else ax = ay = cy = tile;
                while ((id >>= 1) > 1)
                {
                    int px = (ax + bx) >> 1, py = (ay + by) >> 1;
                    if ((id & 1) != 0) { bx = ax; by = ay; ax = cx; ay = cy; } else { ax = bx; ay = by; bx = cx; by = cy; }
                    cx = px; cy = py;
                }
                int mx = (ax + bx) >> 1, my = (ay + by) >> 1, m = my * size + mx;
                float err = math.abs((h[ay * size + ax] + h[by * size + bx]) * 0.5f - h[m]);
                if (i < parents)
                {
                    int l = ((ay + cy) >> 1) * size + ((ax + cx) >> 1), r = ((by + cy) >> 1) * size + ((bx + cx) >> 1);
                    err = math.max(err, math.max(e[l], e[r]));
                }
                e[m] = math.max(e[m], err);
            }
            return e;
        }

        /// <summary>The square <paramref name="g"/> in the frame of <paramref name="origin"/>, at most <paramref name="maxError"/> m off its heights (<paramref name="errors"/>: <see cref="Errors"/> worked out before).</summary>
        public void Ground(NatureGround g, double2 origin, float maxError, float[] errors = null)
        {
            int size = g.N, tile = size - 1;
            var e = errors ?? Errors(g.H, size);
            var at = new int[size * size];   // vertex + 1
            var off = (float2)(new double2(g.E0, g.N0) - origin);
            float H(int x, int y) => g.H[math.clamp(y, 0, tile) * size + math.clamp(x, 0, tile)];
            int Vertex(int x, int y)
            {
                int k = y * size + x;
                if (at[k] > 0) return at[k] - 1;
                var d = new float2(H(x + 1, y) - H(x - 1, y), H(x, y + 1) - H(x, y - 1)) / (2f * g.Cell);
                // Steep here or within two cells: rock; hollows are darker (the mean round it over the point).
                float steep = 0f, mean = 0f;
                for (int j = -2; j <= 2; j++)
                    for (int i = -2; i <= 2; i++)
                    {
                        mean += H(x + i, y + j) / 25f;
                        steep = math.max(steep, math.abs(H(x + i + 1, y + j) - H(x + i, y + j)) + math.abs(H(x + i, y + j + 1) - H(x + i, y + j)));
                    }
                float slope = math.length(d), edge = math.min(math.min(x, y), math.min(tile - x, tile - y)) * g.Cell;
                float solid = math.smoothstep(0.75f, 1.25f, steep / g.Cell) * math.smoothstep(0f, FadeM, edge);
                float moss = 1f - math.smoothstep(0.45f, 1.0f, slope);
                float light = math.saturate(0.8f - (mean - H(x, y)) / (g.Cell * 3f));
                pos.Add(new Vector3(off.x + x * g.Cell, H(x, y), off.y + y * g.Cell));
                nrm.Add(((Vector3)math.normalize(new float3(-d.x, 1f, -d.y))));
                col.Add(new Color32(B(moss), B(light), 0, B(solid)));
                at[k] = pos.Count;
                return pos.Count - 1;
            }
            void Split(int ax, int ay, int bx, int by, int cx, int cy)
            {
                int mx = (ax + bx) >> 1, my = (ay + by) >> 1;
                if (math.abs(ax - cx) + math.abs(ay - cy) > 1 && e[my * size + mx] > maxError)
                {
                    Split(cx, cy, ax, ay, mx, my); Split(bx, by, cx, cy, mx, my);
                    return;
                }
                int a = Vertex(ax, ay), b = Vertex(bx, by), c = Vertex(cx, cy);
                if (col[a].a == 0 && col[b].a == 0 && col[c].a == 0) return;   // the terrain draws it
                // Clockwise seen from above (Unity's front).
                if ((bx - ax) * (cy - ay) - (by - ay) * (cx - ax) > 0) { idx.Add(a); idx.Add(c); idx.Add(b); } else { idx.Add(a); idx.Add(b); idx.Add(c); }
            }
            Split(0, 0, tile, tile, tile, 0);
            Split(tile, tile, 0, 0, 0, tile);
        }

        // ---- shapes ------------------------------------------------------------------------------------------------------------

        static float Noise(float3 p) { p += 137.13f; return noise.snoise(p); }

        /// <summary>
        /// A solid through rings of equally many points from the first ring to the last, closed at both ends; every face has its own flat normal, so the rock is broken, not smooth. <paramref name="rough"/>: metres the points are moved by noise.
        /// </summary>
        void Loft(List<float3[]> rings, float rough, float moss)
        {
            int m = rings[0].Length;
            var centre = float3.zero; int cn = 0;
            foreach (var r in rings) for (int i = 0; i < m; i++) { centre += r[i]; cn++; }
            centre /= cn;
            var p = new List<float3[]>();
            foreach (var r in rings)
            {
                var q = new float3[m];
                for (int i = 0; i < m; i++) q[i] = r[i] + new float3(Noise(r[i] * 0.23f), Noise(r[i] * 0.31f + 40f) * 0.35f, Noise(r[i] * 0.27f + 80f)) * rough;
                p.Add(q);
            }
            for (int k = 0; k + 1 < p.Count; k++)
                for (int i = 0; i < m; i++)
                {
                    int j = (i + 1) % m;
                    Tri(p[k][i], p[k + 1][i], p[k + 1][j], Mid(k), moss); Tri(p[k][i], p[k + 1][j], p[k][j], Mid(k), moss);
                }
            float3 Mid(int k) { var c = float3.zero; for (int i = 0; i < m; i++) c += p[k][i] + p[k + 1][i]; return c / (2 * m); }
            foreach (int k in new[] { 0, p.Count - 1 })
            {
                var c = float3.zero; for (int i = 0; i < m; i++) c += p[k][i] / m;
                for (int i = 0; i < m; i++) Tri(c, p[k][i], p[k][(i + 1) % m], centre, moss);
            }
        }

        /// <summary>A face turned away from <paramref name="inside"/>.</summary>
        void Tri(float3 a, float3 b, float3 c, float3 inside, float moss)
        {
            var n = math.cross(b - a, c - a);
            if (math.lengthsq(n) < 1e-8f) return;
            n = math.normalize(n);
            if (math.dot(n, (a + b + c) / 3f - inside) < 0f) { (b, c) = (c, b); n = -n; }
            var k = new Color32(B(moss * math.smoothstep(0.75f, 0.95f, n.y)), 225, 255, 255);
            foreach (var v in new[] { a, b, c }) { idx.Add(pos.Count); pos.Add(v); nrm.Add(n); col.Add(k); }
        }

        /// <summary>A block with a flat top: <paramref name="outline"/> (x east, z north, mesh-local) at <paramref name="top"/>, sheer walls down to <paramref name="foot"/>;
        /// <paramref name="worn"/>: how far (m) its edge is rounded off.</summary>
        public void Pulpit(float2[] outline, float top, float foot, float rough = 0.9f, float worn = 0f)
        {
            var ring = new List<float2>();
            for (int i = 0; i < outline.Length; i++)
            {
                float2 a = outline[i], b = outline[(i + 1) % outline.Length];
                int n = math.max(1, (int)math.round(math.distance(a, b) / (worn > 0f ? 1.8f : 4f)));
                for (int k = 0; k < n; k++) ring.Add(math.lerp(a, b, k / (float)n));
            }
            var rings = new List<float3[]>();
            var c = float2.zero; foreach (var q in ring) c += q / ring.Count;
            for (float y = top; ; )
            {
                float out1 = 1f + 0.10f * (top - y) / math.max(top - foot, 1f);   // a hair wider at the foot
                var r = new float3[ring.Count];
                for (int i = 0; i < r.Length; i++) { var q = c + (ring[i] - c) * out1; q -= math.normalizesafe(ring[i] - c) * worn * math.square(math.saturate(1f - (top - y) / math.max(worn * 1.6f, 0.01f))); r[i] = new float3(q.x, y, q.y); }
                rings.Add(r);
                if (y <= foot) break;
                y = math.max(foot, y - (y > top - math.max(1f, worn * 1.6f) ? (worn > 0f ? 0.7f : 1.2f) : math.clamp((top - y) * 0.35f, 3f, 14f)));
            }
            for (int k = 2; k < rings.Count; k++)   // the top stays flat and its edge sharp; below, the wall is broken
                for (int i = 0; i < ring.Count; i++)
                {
                    var q = rings[k][i];
                    rings[k][i] = q + new float3(Noise(new float3(q.x * 0.22f, q.y * 0.02f, q.z * 0.22f)), 0, Noise(new float3(q.x * 0.22f + 50f, q.y * 0.02f, q.z * 0.22f))) * rough;
                }
            Loft(rings, 0f, 0.15f);
        }

        /// <summary>A tongue of rock out of a cliff: from <paramref name="root"/> (its top) towards <paramref name="dir"/>, <paramref name="length"/> m, thinning to a blade.</summary>
        public void Tongue(float3 root, float2 dir, float length, float rootWidth, float rootThick)
        {
            dir = math.normalize(dir);
            var side = new float2(dir.y, -dir.x);
            var rings = new List<float3[]>();
            const int n = 9;
            for (int k = 0; k < n; k++)
            {
                float t = k / (float)(n - 1), s = -4f + t * (length + 4f);          // it begins 4 m inside the rock
                float w = math.lerp(rootWidth, rootWidth * 0.26f, math.pow(t, 1.3f)), th = math.lerp(rootThick, 0.45f, math.pow(t, 0.7f));
                float y = root.y + 0.9f * t * t;                                    // it rises a little towards the tip
                var c = root.xz + dir * s;
                float3 P(float x, float dy) { var q = c + side * x; return new float3(q.x, y + dy, q.y); }
                // Seven points: a flat top, sharp edges, a stepped underside.
                rings.Add(new[] { P(-w * 0.5f, 0), P(-w * 0.08f, 0.08f), P(w * 0.46f, 0), P(w * 0.5f, -th * 0.3f), P(w * 0.27f, -th * 0.75f), P(-w * 0.06f, -th), P(-w * 0.4f, -th * 0.6f) });
            }
            Loft(rings, 0.14f, 0.05f);
        }

        /// <summary>A pinnacle on a crest at <paramref name="foot"/>, <paramref name="height"/> m over it: a broken six-sided blade, its foot well inside the rock.</summary>
        public void Spire(float3 foot, float height, float radius)
        {
            var rings = new List<float3[]>();
            float lean = Noise(foot * 0.013f), turn = Noise(foot * 0.021f) * 3f;
            foreach (float t in new[] { -1.6f, -0.5f, 0.1f, 0.45f, 0.75f, 1f })
            {
                var r = new float3[6];
                float w = radius * (t < 0 ? 1.15f - 0.4f * t : math.lerp(1.1f, 0.10f, math.pow(t, 0.8f)));
                for (int i = 0; i < 6; i++)
                {
                    float a = turn + i * math.PI / 3f, x = math.cos(a) * w, z = math.sin(a) * w * 0.62f;
                    r[i] = foot + new float3(x + lean * math.max(t, 0f) * height * 0.12f, t * height, z);
                }
                rings.Add(r);
            }
            Loft(rings, math.min(1.6f, height * 0.07f), 0f);
        }

        /// <summary>A worn boulder: half sizes <paramref name="half"/> (x across, y up, z along <paramref name="yaw"/>), flattened on top, narrower below.</summary>
        public void Boulder(float3 centre, float3 half, float yaw, float rough = 0.12f)
        {
            float sn = math.sin(yaw), cs = math.cos(yaw);
            var rings = new List<float3[]>();
            const int n = 10, m = 16;
            for (int k = 0; k < n; k++)
            {
                float v = math.lerp(-1f, 1f, k / (float)(n - 1)), y = v > 0 ? 0.92f * v : v;
                float r = math.pow(math.max(0f, 1f - math.pow(math.abs(v), 3.2f)), 0.42f) * (v < 0 ? 1f + 0.22f * v : 1f);
                r = math.max(r, 0.35f);
                var ring = new float3[m];
                for (int i = 0; i < m; i++)
                {
                    float a = i * 2f * math.PI / m, x = math.cos(a), z = math.sin(a);
                    float sq = math.pow(math.pow(math.abs(x), 3f) + math.pow(math.abs(z), 3f), -1f / 3f);   // squarish
                    x *= sq * r * half.x; z *= sq * r * half.z;
                    ring[i] = centre + new float3(x * cs + z * sn, y * half.y, -x * sn + z * cs);
                }
                rings.Add(ring);
            }
            Loft(rings, rough, 0.1f);
        }

        static byte B(float v) => (byte)math.round(math.saturate(v) * 255f);

        public Mesh Finish(string name)
        {
            if (idx.Count == 0) return null;
            var m = new Mesh { name = name, indexFormat = pos.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(pos); m.SetNormals(nrm); m.SetColors(col); m.SetTriangles(idx, 0);
            m.RecalculateBounds();
            m.UploadMeshData(true);
            return m;
        }
    }
}

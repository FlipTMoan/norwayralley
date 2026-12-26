using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>
    /// The meshes of the near scenery (<see cref="SceneryBuilder"/>, <see cref="PowerLines"/>). None carries a ground height: each
    /// vertex has the xz of its root (UV0.xy, object-local) and its height over the ground there (position y), and the shaders put
    /// it on the drawn ground (TerrainGround.hlsl), as the verges do, so the scenery follows re-carves and fine tiles without a
    /// rebuild.
    ///   Props (Rally/Props): faceted boulders, fence posts, H-poles and portal towers; colour = albedo, alpha = snow it takes;
    ///                        UV0 = (root x, root z, fade rank, 0). A tower's leg feet have roots of their own (long legs on a slope).
    ///   Wires (Rally/Wire):  a ribbon per span, expanded in the vertex shader; position = end A (x, height over ground, z),
    ///                        UV0 = (root A xz, root B xz), UV1 = (t, side, sag, radius), UV2 = (end B x, height, z, 0), colour.
    ///   Shore (Rally/Shore): the draped 2 m patch; position = (x, 0, z), colour = (wet, rim, rocky, sea).
    /// </summary>
    public static class SceneryMesh
    {
        static readonly List<Vector3> pos = new List<Vector3>(), nrm = new List<Vector3>();
        static readonly List<Vector4> uv0 = new List<Vector4>(), uv1 = new List<Vector4>(), uv2 = new List<Vector4>();
        static readonly List<Color32> col = new List<Color32>();
        static readonly List<int> idx = new List<int>();

        static void Clear() { pos.Clear(); nrm.Clear(); uv0.Clear(); uv1.Clear(); uv2.Clear(); col.Clear(); idx.Clear(); }

        static Mesh Finish(string name, Bounds bounds, bool normals, int uvSets, bool readable = false)
        {
            if (idx.Count == 0) return null;
            var mesh = new Mesh { name = name };
            if (pos.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(pos);
            if (normals) mesh.SetNormals(nrm);
            mesh.SetColors(col);
            if (uvSets > 0) mesh.SetUVs(0, uv0);
            if (uvSets > 1) mesh.SetUVs(1, uv1);
            if (uvSets > 2) mesh.SetUVs(2, uv2);
            mesh.SetTriangles(idx, 0, false);
            mesh.bounds = bounds;
            mesh.UploadMeshData(!readable);
            return mesh;
        }

        /// <summary>Bounds of a square of <paramref name="size"/> m whose ground lies between <paramref name="minY"/> and <paramref name="maxY"/>, things up to <paramref name="tall"/> m over it.</summary>
        public static Bounds Box(float size, float minY, float maxY, float tall, float pad = 8f)
        {
            float lo = float.IsInfinity(minY) ? -10 : minY - 3, hi = float.IsInfinity(maxY) ? 10 : maxY + tall + 3;
            return new Bounds(new Vector3(size / 2, (lo + hi) / 2, size / 2), new Vector3(size + 2 * pad, hi - lo, size + 2 * pad));
        }

        // ---- props ----------------------------------------------------------------------------------------------------

        static readonly float3[] ico = Icosahedron();
        static readonly int[] icoFaces =
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };

        static float3[] Icosahedron()
        {
            float t = (1f + math.sqrt(5f)) / 2f;
            var v = new[]
            {
                new float3(-1, t, 0), new float3(1, t, 0), new float3(-1, -t, 0), new float3(1, -t, 0),
                new float3(0, -1, t), new float3(0, 1, t), new float3(0, -1, -t), new float3(0, 1, -t),
                new float3(t, 0, -1), new float3(t, 0, 1), new float3(-t, 0, -1), new float3(-t, 0, 1),
            };
            for (int i = 0; i < v.Length; i++) v[i] = math.normalize(v[i]);
            return v;
        }

        static readonly float3[] rockScratch = new float3[12];

        /// <summary>A square bar between two points over the ground (local xz, heights over the ground at each end): a rail, a post, a gate's tube.</summary>
        public struct Bar { public float2 A, B; public float Ha, Hb, W; public Color32 C; }

        /// <summary>Boulders, fence posts and power poles of one cell or tile, and a pasture's rails and gate, in one mesh (null: nothing).</summary>
        public static Mesh Props(List<Boulder> boulders, List<FencePost> posts, List<PowerPole> poles, float size, float minY, float maxY, string name, bool readable = false, List<Bar> bars = null)
        {
            Clear();
            float tall = 2f;
            if (boulders != null) foreach (var b in boulders) { Rock(b); tall = math.max(tall, b.Radius * 2); }
            if (posts != null) foreach (var p in posts) Post(p);
            if (bars != null) foreach (var b in bars) Beam(new float3(b.A.x, b.Ha, b.A.y), new float3(b.B.x, b.Hb, b.B.y), b.W, b.W, b.C, new Vector4(b.A.x, b.A.y, 0.2f, 0), new Vector4(b.B.x, b.B.y, 0.2f, 0));
            if (poles != null) foreach (var p in poles) { if (p.Tower) Tower(p); else HPole(p); tall = math.max(tall, p.Tower ? SceneryRules.LineHeight + 2 : SceneryRules.MinorHeight + 1); }
            return Finish(name, Box(size, minY, maxY, tall), true, 1, readable);
        }

        static void Rock(in Boulder b)
        {
            float c = math.cos(b.Yaw), s = math.sin(b.Yaw);
            uint h = b.Seed;
            for (int i = 0; i < 12; i++)
            {
                h = h * 1664525u + 1013904223u;
                float bump = 0.78f + 0.44f * ((h >> 8) & 0xffff) / 65535f;
                var v = ico[i] * bump;
                v = new float3(v.x * b.Stretch, v.y * b.Squash, v.z) * b.Radius;
                rockScratch[i] = new float3(v.x * c - v.z * s, v.y - b.Radius * b.Squash * 0.3f, v.x * s + v.z * c);   // a third sunk into the ground
            }
            var root = new Vector4(b.Pos.x, b.Pos.y, b.Rank, 0);
            var baseCol = (Color)b.Tint;
            for (int f = 0; f < 20; f++)
            {
                var p0 = rockScratch[icoFaces[f * 3]]; var p1 = rockScratch[icoFaces[f * 3 + 1]]; var p2 = rockScratch[icoFaces[f * 3 + 2]];
                if (p0.y < -0.05f && p1.y < -0.05f && p2.y < -0.05f) continue;   // under the ground
                var n = math.normalize(math.cross(p1 - p0, p2 - p0));
                if (math.dot(n, (p0 + p1 + p2) / 3 - new float3(0, -b.Radius * b.Squash * 0.3f, 0)) < 0) { (p1, p2) = (p2, p1); n = -n; }   // outward
                h = h * 1664525u + 1013904223u;
                var fc = baseCol * (0.86f + 0.28f * ((h >> 8) & 0xffff) / 65535f);
                if (b.Moss && n.y > 0.55f) fc = Color.Lerp(fc, new Color(0.20f, 0.26f, 0.11f), 0.55f);
                fc.a = 1;
                int i0 = pos.Count;
                // Unity draws a triangle's front where cross(p1 − p0, p2 − p0) points (clockwise seen from the front, left-handed)
                pos.Add(new Vector3(b.Pos.x + p0.x, p0.y, b.Pos.y + p0.z)); pos.Add(new Vector3(b.Pos.x + p1.x, p1.y, b.Pos.y + p1.z)); pos.Add(new Vector3(b.Pos.x + p2.x, p2.y, b.Pos.y + p2.z));
                for (int k = 0; k < 3; k++) { nrm.Add(n); col.Add(fc); uv0.Add(root); }
                idx.Add(i0); idx.Add(i0 + 1); idx.Add(i0 + 2);
            }
        }

        static void Post(in FencePost p)
        {
            var root = new Vector4(p.Pos.x, p.Pos.y, 0.3f, 0);
            float shade = 0.85f + 0.3f * (p.Seed & 0xff) / 255f;
            var c = (Color32)(new Color(0.34f, 0.29f, 0.23f) * shade); c.a = 150;
            var top = new float3(p.Pos.x + p.Lean, p.Height, p.Pos.y + p.Lean * 0.5f);
            Beam(new float3(p.Pos.x, -0.4f, p.Pos.y), top, 0.11f, 0.1f, c, root, root);
        }

        static void HPole(in PowerPole p)
        {
            var root = new Vector4(p.Pos.x, p.Pos.y, 0f, 0);
            var c = new Color32(66, 52, 40, 110);   // creosoted pine
            float h = SceneryRules.MinorHeight;
            for (int s = -1; s <= 1; s += 2)
            {
                var foot = p.Pos + p.Across * (s * SceneryRules.MinorLegs / 2);
                var footRoot = new Vector4(foot.x, foot.y, 0f, 0);
                Beam(new float3(foot.x, -0.8f, foot.y), new float3(foot.x, h, foot.y), 0.3f, 0.24f, c, footRoot, root);
            }
            float arm = SceneryRules.MinorLegs / 2 + 1.5f;
            var a = p.Pos - p.Across * arm; var b = p.Pos + p.Across * arm;
            Beam(new float3(a.x, h - 0.25f, a.y), new float3(b.x, h - 0.25f, b.y), 0.14f, 0.14f, c, root, root);
        }

        static void Tower(in PowerPole p)
        {
            var root = new Vector4(p.Pos.x, p.Pos.y, 0f, 0);
            var c = new Color32(128, 134, 136, 60);   // galvanised steel
            float h = SceneryRules.LineHeight, half = SceneryRules.LineBeam / 2;
            for (int s = -1; s <= 1; s += 2)
            {
                var foot = p.Pos + p.Across * (s * (half - 0.5f));
                var top = p.Pos + p.Across * (s * (half - 2.5f));
                var footRoot = new Vector4(foot.x, foot.y, 0f, 0);
                Beam(new float3(foot.x, -0.5f, foot.y), new float3(top.x, h, top.y), 1.3f, 0.6f, c, footRoot, root);
                // V bracing: from the beam's middle down to each leg at a third of its height
                var mid = math.lerp(foot, top, 0.35f);
                Beam(new float3(p.Pos.x, h - 0.6f, p.Pos.y), new float3(mid.x, h * 0.35f, mid.y), 0.25f, 0.25f, c, root, root);
            }
            var a = p.Pos - p.Across * (half + 0.5f); var b = p.Pos + p.Across * (half + 0.5f);
            Beam(new float3(a.x, h, a.y), new float3(b.x, h, b.y), 1.2f, 1.2f, c, root, root);
        }

        /// <summary>A square beam from <paramref name="a"/> to <paramref name="b"/> (xz object-local, y over the ground), <paramref name="wa"/> → <paramref name="wb"/> wide, four sides and the top; the vertices at a take <paramref name="ra"/> as their root, those at b <paramref name="rb"/>.</summary>
        static void Beam(float3 a, float3 b, float wa, float wb, Color32 c, Vector4 ra, Vector4 rb)
        {
            var axis = math.normalizesafe(b - a, new float3(0, 1, 0));
            var u = math.abs(axis.y) > 0.9f ? new float3(1, 0, 0) : new float3(0, 1, 0);
            var x = math.normalize(math.cross(u, axis)); var z = math.cross(axis, x);
            var cornersA = new float3[4]; var cornersB = new float3[4];
            for (int k = 0; k < 4; k++)
            {
                float sx = (k == 0 || k == 3) ? -1 : 1, sz = k < 2 ? -1 : 1;
                cornersA[k] = a + (x * sx + z * sz) * (wa / 2);
                cornersB[k] = b + (x * sx + z * sz) * (wb / 2);
            }
            for (int k = 0; k < 4; k++)
            {
                int k2 = (k + 1) % 4;
                var n = math.normalize(math.cross(cornersB[k] - cornersA[k], cornersA[k2] - cornersA[k]));
                if (math.dot(n, (cornersA[k] + cornersA[k2]) / 2 - a) < 0) n = -n;   // outward
                Quad(cornersA[k], cornersA[k2], cornersB[k2], cornersB[k], n, c, ra, ra, rb, rb);
            }
            // the end at b (the top of a post, the end of an arm)
            Quad(cornersB[0], cornersB[1], cornersB[2], cornersB[3], axis, c, rb, rb, rb, rb);
        }

        static void Quad(float3 p0, float3 p1, float3 p2, float3 p3, float3 n, Color32 c, Vector4 r0, Vector4 r1, Vector4 r2, Vector4 r3)
        {
            int i0 = pos.Count;
            pos.Add(p0); pos.Add(p1); pos.Add(p2); pos.Add(p3);
            for (int k = 0; k < 4; k++) { nrm.Add(n); col.Add(c); }
            uv0.Add(r0); uv0.Add(r1); uv0.Add(r2); uv0.Add(r3);
            // the winding whose front faces along n (Unity: the front is where cross(p1 − p0, p2 − p0) points)
            var face = math.cross(p1 - p0, p2 - p0);
            if (math.dot(face, n) > 0) { idx.Add(i0); idx.Add(i0 + 1); idx.Add(i0 + 2); idx.Add(i0); idx.Add(i0 + 2); idx.Add(i0 + 3); }
            else { idx.Add(i0); idx.Add(i0 + 2); idx.Add(i0 + 1); idx.Add(i0); idx.Add(i0 + 3); idx.Add(i0 + 2); }
        }

        // ---- wires ----------------------------------------------------------------------------------------------------

        public static Mesh Wires(List<WireSpan> spans, float size, float minY, float maxY, float tall, string name, bool readable = false)
        {
            Clear();
            foreach (var w in spans)
            {
                int n = math.max(1, w.Segments);
                int b0 = pos.Count;
                var a = new Vector3(w.A.x, w.Ha, w.A.y);
                var roots = new Vector4(w.RootA.x, w.RootA.y, w.RootB.x, w.RootB.y);
                var b = new Vector4(w.B.x, w.Hb, w.B.y, 0);
                for (int k = 0; k <= n; k++)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        pos.Add(a); uv0.Add(roots); uv1.Add(new Vector4(k / (float)n, side, w.Sag, w.Radius)); uv2.Add(b); col.Add(w.Colour);
                    }
                for (int k = 0; k < n; k++)
                {
                    int i = b0 + k * 2;
                    idx.Add(i); idx.Add(i + 2); idx.Add(i + 1);
                    idx.Add(i + 1); idx.Add(i + 2); idx.Add(i + 3);
                }
            }
            return Finish(name, Box(size, minY, maxY, tall, 400f), false, 3, readable);
        }

        // ---- shore ----------------------------------------------------------------------------------------------------

        public static Mesh Shore(List<ShoreVertex> verts, List<int> indices, float size, float minY, float maxY, string name)
        {
            Clear();
            foreach (var v in verts) { pos.Add(new Vector3(v.Pos.x, 0, v.Pos.y)); col.Add(v.W); }
            idx.AddRange(indices);
            return Finish(name, Box(size, minY, maxY, 1f), false, 0);
        }
    }
}

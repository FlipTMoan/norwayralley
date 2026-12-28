using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>
    /// The geometry of a tile's street lights, for the Rally/Tunnel shader (vertex colours; alpha 0 = lit like the world, 1 =
    /// the lamp): a tapered galvanised steel mast (sunk <see cref="SignMesh.PostSink"/> m so a finer DTM never shows its foot),
    /// an arm (or a short bracket) rising slightly towards the road, and a flat LED head with a light grey housing and an LED
    /// panel underneath: dull grey-white by day, warm white at night (the street-lights material sets _StreetLamp; UV0.y is the
    /// mast's switch point, <see cref="LampSwitch.MastAt"/>). One mesh per tile, positions relative to the tile origin (x = E,
    /// z = N, y = height). <see cref="BuildPools"/>: the light the heads throw on the road, a second mesh (Rally/LightPool).
    /// </summary>
    public static class LightMesh
    {
        public const float FootRadius = 0.09f, TopRadius = 0.05f, ArmRadius = 0.035f, ArmRise = 0.12f;
        public const float HeadLength = 0.65f, HeadWidth = 0.28f, HeadThick = 0.09f;
        static readonly Color MastColour = new Color(0.62f, 0.64f, 0.64f, 0f), HousingColour = new Color(0.76f, 0.77f, 0.78f, 0f),
            CapColour = new Color(0.35f, 0.36f, 0.37f, 0f), GlowColour = new Color(0.80f, 0.80f, 0.78f, 1f);
        /// <summary>Light pool: half length along the road and half width across as shares of the mast height, its centre this far
        /// from under the head towards the road (LED optics throw the light onto the carriageway), and its lift over the drawn ground.</summary>
        public const float PoolAlong = 1.1f, PoolAcross = 0.65f, PoolToRoad = 1f, PoolLift = 0.04f;
        /// <summary>Pool grid: samples along and across (the ground is sampled at each, so the pool follows slope, bank and crown).</summary>
        public const int PoolAlongN = 5, PoolAcrossN = 5;

        /// <summary>A mast mesh being built (<see cref="AddMast"/> post by post, then <see cref="Finish"/>): LightLayer spreads a town tile over frames.</summary>
        public sealed class Builder
        {
            // In blocks: as lists they asked for 6 MB in one frame of central Oslo, and the web heap keeps what it grew to (2026-12-28).
            public readonly ChunkList<Vector3> V = new ChunkList<Vector3>(), N = new ChunkList<Vector3>();
            public readonly ChunkList<Color32> C = new ChunkList<Color32>(); public readonly ChunkList<int> T = new ChunkList<int>();
            public readonly ChunkList<Vector2> U = new ChunkList<Vector2>();
            public float MastAt;
            public int Add(float3 p, float3 n, Color c) { V.Add(p); N.Add(n); C.Add(c); U.Add(new Vector2(0, MastAt)); return V.Count - 1; }
            /// <summary>The quad a→b→c→d (a loop), wound front-facing towards <paramref name="n"/> (Unity: cross(b − a, c − a) points at the viewer).</summary>
            public void Quad(int a, int b, int c, int d, float3 n)
            {
                if (math.dot(math.cross((float3)V[b] - (float3)V[a], (float3)V[c] - (float3)V[a]), n) >= 0) { T.Add(a); T.Add(b); T.Add(c); T.Add(a); T.Add(c); T.Add(d); }
                else { T.Add(a); T.Add(c); T.Add(b); T.Add(a); T.Add(d); T.Add(c); }
            }
        }

        /// <summary>
        /// Builds the mesh for <paramref name="posts"/> relative to <paramref name="origin"/>; null when there are none.
        /// <paramref name="heads"/> receives each lamp head's centre (origin-relative, for tests).
        /// </summary>
        public static Mesh Build(IReadOnlyList<LightPost> posts, Utm33 origin, Func<Utm33, float> ground, List<float3> heads = null)
        {
            if (posts == null || posts.Count == 0) return null;
            var b = new Builder();
            foreach (var post in posts) AddMast(b, post, origin, ground, heads);
            return Finish(b);
        }

        /// <summary>One post's mast, arm and head into <paramref name="b"/> (see <see cref="Build"/>).</summary>
        public static void AddMast(Builder b, LightPost post, Utm33 origin, Func<Utm33, float> ground, List<float3> heads = null)
        {
            var foot = new float3((float)(post.Position.E - origin.E), ground(post.Position), (float)(post.Position.N - origin.N));
            var toRoad = math.normalizesafe(new float3((float)post.ToRoad.x, 0, (float)post.ToRoad.y), new float3(1, 0, 0));
            float h = post.Height;
            b.MastAt = LampSwitch.MastAt(post.Position.E, post.Position.N);
            Tube(b, foot + new float3(0, -SignMesh.PostSink, 0), foot + new float3(0, h, 0), FootRadius, TopRadius, 8, MastColour);
            Cap(b, foot + new float3(0, h, 0), TopRadius * 1.2f);
            // the arm leaves the mast just under its top and rises towards the road
            var armStart = foot + new float3(0, h - 0.15f, 0);
            var armEnd = foot + toRoad * post.Arm + new float3(0, h - 0.15f + post.Arm * ArmRise, 0);
            Tube(b, armStart, armEnd, ArmRadius, ArmRadius * 0.9f, 6, MastColour);
            var head = armEnd + toRoad * (HeadLength / 2 - 0.1f);
            Head(b, head, toRoad);
            heads?.Add(head);
        }

        /// <summary>The mesh of what <paramref name="b"/> holds; null when it holds nothing.</summary>
        public static Mesh Finish(Builder b)
        {
            if (b.V.Count == 0) return null;
            var mesh = new Mesh { name = "Lights", indexFormat = b.V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            using (var v = b.V.ToNative()) mesh.SetVertices(v);
            using (var n = b.N.ToNative()) mesh.SetNormals(n);
            using (var c = b.C.ToNative()) mesh.SetColors(c);
            using (var u = b.U.ToNative()) mesh.SetUVs(0, u);
            using (var t = b.T.ToNative()) mesh.SetIndices(t, MeshTopology.Triangles, 0, false);
            b.V.Free(); b.N.Free(); b.C.Free(); b.U.Free(); b.T.Free();
            mesh.RecalculateBounds();
            if (!Application.isEditor) mesh.UploadMeshData(true);   // only drawn: no copy kept in the heap
            return mesh;
        }

        /// <summary>
        /// The light pools of <paramref name="posts"/> (relative to <paramref name="origin"/>): per mast an ellipse along the road
        /// under its head, a <see cref="PoolAlongN"/> × <see cref="PoolAcrossN"/> grid whose every vertex sits <see cref="PoolLift"/>
        /// over <paramref name="ground"/> (the drawn surface, as the car drives on it), so it follows slope, bank and crown. UV0 =
        /// (along, across) in −1 … 1 of the ellipse and the mast's switch point. Null when there are none.
        /// </summary>
        public static Mesh BuildPools(IReadOnlyList<LightPost> posts, Utm33 origin, Func<Utm33, float> ground)
        {
            if (posts == null || posts.Count == 0) return null;
            var v = new ChunkList<Vector3>(); var uv = new ChunkList<Vector3>(); var t = new ChunkList<int>();
            foreach (var post in posts) AddPool(post, origin, ground, v, uv, t);
            return PoolMesh(v, uv, t);
        }

        /// <summary>One mast's pool into the lists (LightLayer builds a tile's pools a few masts per frame: each costs 25 ground samples).</summary>
        public static void AddPool(LightPost post, Utm33 origin, Func<Utm33, float> ground, ChunkList<Vector3> v, ChunkList<Vector3> uv, ChunkList<int> t)
        {
            var toRoad = math.normalizesafe(new double2(post.ToRoad.x, post.ToRoad.y), new double2(1, 0));
            var along = new double2(-toRoad.y, toRoad.x);
            // under the head (arm + half the head) and a little further towards the road
            var centre = new double2(post.Position.E, post.Position.N) + toRoad * (post.Arm + HeadLength / 2 - 0.1f + PoolToRoad);
            double ra = PoolAlong * post.Height, rc = PoolAcross * post.Height;
            float at = LampSwitch.MastAt(post.Position.E, post.Position.N);
            int k = v.Count;
            for (int j = 0; j < PoolAcrossN; j++)
            for (int i = 0; i < PoolAlongN; i++)
            {
                float u = -1f + 2f * i / (PoolAlongN - 1), w = -1f + 2f * j / (PoolAcrossN - 1);
                var p = centre + along * (u * ra) + toRoad * (w * rc);
                v.Add(new Vector3((float)(p.x - origin.E), ground(new Utm33(p.x, p.y)) + PoolLift, (float)(p.y - origin.N)));
                uv.Add(new Vector3(u, w, at));
            }
            // wound to face up (Unity: cross(b − a, c − a) towards the viewer)
            bool flip = along.x * toRoad.y - along.y * toRoad.x > 0;
            for (int j = 0; j + 1 < PoolAcrossN; j++)
            for (int i = 0; i + 1 < PoolAlongN; i++)
            {
                int a = k + j * PoolAlongN + i, b = a + 1, c = a + PoolAlongN + 1, d = a + PoolAlongN;
                if (flip) { t.Add(a); t.Add(c); t.Add(b); t.Add(a); t.Add(d); t.Add(c); }
                else { t.Add(a); t.Add(b); t.Add(c); t.Add(a); t.Add(c); t.Add(d); }
            }
        }

        public static Mesh PoolMesh(ChunkList<Vector3> v, ChunkList<Vector3> uv, ChunkList<int> t)
        {
            if (v.Count == 0) return null;
            var mesh = new Mesh { name = "Light pools", indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            using (var a = v.ToNative()) mesh.SetVertices(a);
            using (var a = uv.ToNative()) mesh.SetUVs(0, a);
            using (var a = t.ToNative()) mesh.SetIndices(a, MeshTopology.Triangles, 0, false);
            v.Free(); uv.Free(); t.Free();
            mesh.RecalculateBounds();
            if (!Application.isEditor) mesh.UploadMeshData(true);
            return mesh;
        }

        /// <summary>A tapered tube from <paramref name="a"/> (radius <paramref name="ra"/>) to <paramref name="c"/> (radius <paramref name="rc"/>), open ends.</summary>
        static void Tube(Builder b, float3 a, float3 c, float ra, float rc, int sides, Color col)
        {
            var axis = math.normalizesafe(c - a, new float3(0, 1, 0));
            var u = math.normalizesafe(math.cross(axis, math.abs(axis.y) > 0.9f ? new float3(1, 0, 0) : new float3(0, 1, 0)));
            var v = math.cross(axis, u);
            int k = b.V.Count;
            for (int i = 0; i <= sides; i++)
            {
                float ang = i * math.PI * 2 / sides;
                var dir = u * math.cos(ang) + v * math.sin(ang);
                b.Add(a + dir * ra, dir, col);
                b.Add(c + dir * rc, dir, col);
            }
            for (int i = 0; i < sides; i++)
            {
                int p = k + i * 2, q = p + 2;
                b.Quad(p, p + 1, q + 1, q, (float3)b.N[p] + (float3)b.N[q]);
            }
        }

        static void Cap(Builder b, float3 top, float r)
        {
            int centre = b.Add(top + new float3(0, 0.02f, 0), new float3(0, 1, 0), CapColour);
            int ring = b.V.Count;
            for (int i = 0; i < 8; i++) { float a = i * math.PI / 4; b.Add(top + new float3(math.cos(a) * r, 0, math.sin(a) * r), new float3(0, 1, 0), CapColour); }
            for (int i = 0; i < 8; i++) { b.T.Add(centre); b.T.Add(ring + (i + 1) % 8); b.T.Add(ring + i); }
        }

        /// <summary>The flat LED head: a housing box along the arm, its underside a glowing panel a hair below.</summary>
        static void Head(Builder b, float3 c, float3 along)
        {
            var up = new float3(0, 1, 0);
            var side = math.cross(up, along);
            float3 ax = along * (HeadLength / 2), ay = up * (HeadThick / 2), az = side * (HeadWidth / 2);
            float3[] n = { along, -along, up, -up, side, -side };
            float3[] o = { ax, -ax, ay, -ay, az, -az };
            float3[] e1 = { ay, ay, az, az, ax, ax }, e2 = { az, az, ax, ax, ay, ay };
            for (int f = 0; f < 6; f++) Face(b, c + o[f], e1[f], e2[f], n[f], HousingColour);
            Face(b, c - ay * 1.05f, ax * 0.8f, az * 0.75f, -up, GlowColour);
        }

        static void Face(Builder b, float3 centre, float3 e1, float3 e2, float3 n, Color col)
        {
            int k = b.V.Count;
            b.Add(centre - e1 - e2, n, col); b.Add(centre + e1 - e2, n, col); b.Add(centre + e1 + e2, n, col); b.Add(centre - e1 + e2, n, col);
            b.Quad(k, k + 1, k + 2, k + 3, n);
        }
    }
}

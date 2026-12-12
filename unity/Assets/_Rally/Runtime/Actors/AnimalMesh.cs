using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Actors
{
    /// <summary>
    /// Builds skinned animal meshes from smooth tubes (key cross-sections interpolated with Catmull-Rom, shared ring vertices
    /// for smooth normals), solid plates (antler palms) and thin double-sided pieces (ears, dewlap). Every vertex carries a
    /// colour (sRGB, alpha 0), up to two bone weights, and its rest position in UV0 (x, y) and UV1 (z, hair length) so the
    /// fur shader's streaks stay on the coat while the skeleton moves (Rally/Fur, Resources/Animals/Fur.shader).
    /// </summary>
    public sealed class AnimalMesh
    {
        /// <summary>A key cross-section: centre, half width, height above / below the centre, a ridge on top, squareness (1 = ellipse, &lt;1 = boxier).</summary>
        public struct Ring
        {
            public float3 C; public float W, Top, Bot, Hump, Square;
            public Ring(float3 c, float w, float top, float bot, float hump = 0f, float square = 1f) { C = c; W = w; Top = top; Bot = bot; Hump = hump; Square = square; }
            public static Ring Lerp(Ring a, Ring b, float t) => new Ring(math.lerp(a.C, b.C, t), math.lerp(a.W, b.W, t), math.lerp(a.Top, b.Top, t), math.lerp(a.Bot, b.Bot, t), math.lerp(a.Hump, b.Hump, t), math.lerp(a.Square, b.Square, t));
        }

        readonly List<Vector3> v = new List<Vector3>();
        readonly List<Color32> c = new List<Color32>();
        readonly List<BoneWeight> w = new List<BoneWeight>();
        readonly List<Vector2> uv0 = new List<Vector2>(), uv1 = new List<Vector2>();
        readonly List<int> t = new List<int>();
        /// <summary>Hair length written with the next vertices (0 short coat .. 1 the muskox's long hair).</summary>
        public float Shag;

        public static BoneWeight One(int b) => new BoneWeight { boneIndex0 = b, weight0 = 1f };
        public static BoneWeight Two(int a, int b, float wb)
        {
            wb = math.saturate(wb);
            if (wb <= 0.001f) return One(a);
            if (wb >= 0.999f) return One(b);
            return new BoneWeight { boneIndex0 = a, weight0 = 1f - wb, boneIndex1 = b, weight1 = wb };
        }

        public static Color32 Mix(Color32 a, Color32 b, float k) => Color32.Lerp(a, b, math.saturate(k));

        /// <summary>A small per-position variation (±amount) so the coat is not one flat colour.</summary>
        public static Color32 Vary(Color32 col, float3 p, float amount)
        {
            float h = math.frac(math.sin(math.dot(p, new float3(12.9898f, 78.233f, 37.719f))) * 43758.5453f) * 2f - 1f;
            float k = 1f + amount * h;
            return new Color32((byte)math.clamp(col.r * k, 0, 255), (byte)math.clamp(col.g * k, 0, 255), (byte)math.clamp(col.b * k, 0, 255), col.a);
        }

        public int Vert(float3 p, BoneWeight bw, Color32 col)
        {
            v.Add(p); c.Add(col); w.Add(bw);   // alpha: Rally/Fur's grizzle (banded guard hairs, the wolf's back; 0 = plain coat)
            uv0.Add(new Vector2(p.x, p.y)); uv1.Add(new Vector2(p.z, Shag));
            return v.Count - 1;
        }

        /// <summary>A triangle facing away from <paramref name="inside"/> (Unity's clockwise front face).</summary>
        public void Tri(int a, int b, int cc, float3 inside)
        {
            float3 pa = v[a], pb = v[b], pc = v[cc];
            if (math.dot(math.cross(pb - pa, pc - pa), (pa + pb + pc) / 3f - inside) < 0f) (b, cc) = (cc, b);
            t.Add(a); t.Add(b); t.Add(cc);
        }

        static float CR(float p0, float p1, float p2, float p3, float s) =>
            0.5f * (2f * p1 + (-p0 + p2) * s + (2f * p0 - 5f * p1 + 4f * p2 - p3) * s * s + (-p0 + 3f * p1 - 3f * p2 + p3) * s * s * s);
        static float3 CR(float3 p0, float3 p1, float3 p2, float3 p3, float s) =>
            new float3(CR(p0.x, p1.x, p2.x, p3.x, s), CR(p0.y, p1.y, p2.y, p3.y, s), CR(p0.z, p1.z, p2.z, p3.z, s));

        /// <summary>
        /// A smooth tube through key rings, <paramref name="sub"/> rings per key interval. <paramref name="weigh"/> gives the bone
        /// weights of a vertex from its position, <paramref name="colour"/> its colour from its position and its height around
        /// the ring (s: −1 underside .. +1 top). <paramref name="shape"/> may move a vertex (ragged hair hems).
        /// </summary>
        public void Loft(Ring[] keys, int sides, int sub, Func<float3, BoneWeight> weigh, Func<float3, float, Color32> colour,
            bool capStart = true, bool capEnd = true, Func<float3, float, float3> shape = null)
        {
            int n = keys.Length;
            var rings = new List<Ring>();
            for (int i = 0; i + 1 < n; i++)
                for (int j = 0; j < sub; j++)
                {
                    float s = (float)j / sub;
                    Ring a = keys[math.max(i - 1, 0)], b = keys[i], cc = keys[i + 1], d = keys[math.min(i + 2, n - 1)];
                    rings.Add(new Ring(CR(a.C, b.C, cc.C, d.C, s), math.max(0.005f, CR(a.W, b.W, cc.W, d.W, s)), math.max(0.005f, CR(a.Top, b.Top, cc.Top, d.Top, s)),
                        math.max(0.005f, CR(a.Bot, b.Bot, cc.Bot, d.Bot, s)), math.max(0f, CR(a.Hump, b.Hump, cc.Hump, d.Hump, s)), math.lerp(b.Square, cc.Square, s)));
                }
            rings.Add(keys[n - 1]);
            int m = rings.Count;
            var first = new int[m];
            for (int i = 0; i < m; i++)
            {
                var r = rings[i];
                float3 dir = math.normalizesafe(rings[math.min(i + 1, m - 1)].C - rings[math.max(i - 1, 0)].C, new float3(0, 0, 1));
                float3 reference = math.abs(dir.y) > 0.9f ? new float3(0f, 0f, 1f) : new float3(0f, 1f, 0f);
                float3 right = math.normalize(math.cross(reference, dir));
                float3 up = math.cross(dir, right);
                if (math.abs(dir.y) <= 0.9f && up.y < 0f) up = -up;
                if (math.abs(dir.y) > 0.9f && up.z < 0f) up = -up;   // vertical tubes (legs): "top" is the front
                first[i] = v.Count;
                for (int k = 0; k < sides; k++)
                {
                    float a = 2f * math.PI * k / sides;
                    float sa = math.sin(a), ca = math.cos(a);
                    float sq = math.sign(sa) * math.pow(math.abs(sa), r.Square), cq = math.sign(ca) * math.pow(math.abs(ca), r.Square);
                    float lift = sa > 0f ? sq * r.Top + r.Hump * math.saturate((sa - 0.6f) / 0.4f) : sq * r.Bot;
                    float3 p = r.C + right * cq * r.W + up * lift;
                    if (shape != null) p = shape(p, sa);
                    Vert(p, weigh(p), colour(p, sa));
                }
            }
            for (int i = 0; i + 1 < m; i++)
            {
                float3 mid = (rings[i].C + rings[i + 1].C) * 0.5f;
                for (int k = 0; k < sides; k++)
                {
                    int a = first[i] + k, b = first[i] + (k + 1) % sides, cc = first[i + 1] + k, e = first[i + 1] + (k + 1) % sides;
                    Tri(a, b, e, mid); Tri(a, e, cc, mid);
                }
            }
            if (capStart) Cap(first[0], sides, rings[0].C, rings[math.min(1, m - 1)].C, weigh, colour);
            if (capEnd) Cap(first[m - 1], sides, rings[m - 1].C, rings[math.max(m - 2, 0)].C, weigh, colour);
        }

        void Cap(int ring, int sides, float3 centre, float3 neighbour, Func<float3, BoneWeight> weigh, Func<float3, float, Color32> colour)
        {
            float3 outward = math.normalizesafe(centre - neighbour);
            float3 tip = centre + outward * 0.01f;
            int ti = Vert(tip, weigh(tip), colour(tip, 0f));
            for (int k = 0; k < sides; k++) Tri(ti, ring + k, ring + (k + 1) % sides, centre - outward);
        }

        /// <summary>A thin piece seen from both sides (own vertices per side): a fan from <paramref name="fan"/>[0].</summary>
        public void Flat(BoneWeight bw, Color32 col, params float3[] fan)
        {
            float3 n = math.normalize(math.cross(fan[1] - fan[0], fan[2] - fan[0]));
            for (int side = -1; side <= 1; side += 2)
            {
                int first = v.Count;
                foreach (var p in fan) Vert(p + n * side * 0.004f, bw, Vary(col, p, 0.06f));
                for (int i = 1; i + 1 < fan.Length; i++) Tri(first, first + i, first + i + 1, (fan[0] + fan[i] + fan[i + 1]) / 3f - n * side);
            }
        }

        /// <summary>A solid plate (an antler palm): a fan polygon round <paramref name="centre"/> given a thickness, with a rim.</summary>
        public void Plate(BoneWeight bw, Func<float3, Color32> colour, float thick, float3 centre, float3[] rim)
        {
            float3 n = math.normalize(math.cross(rim[0] - centre, rim[rim.Length / 2] - centre));
            if (n.y < 0f) n = -n;
            int k = rim.Length;
            int top = v.Count;
            Vert(centre + n * thick, bw, colour(centre));
            foreach (var p in rim) Vert(p + n * thick * 0.5f, bw, colour(p));
            int bot = v.Count;
            Vert(centre - n * thick, bw, colour(centre));
            foreach (var p in rim) Vert(p - n * thick * 0.5f, bw, colour(p));
            for (int i = 0; i < k; i++)
            {
                int a = 1 + i, b = 1 + (i + 1) % k;
                Tri(top, top + a, top + b, centre - n);
                Tri(bot, bot + a, bot + b, centre + n);
                Tri(top + a, top + b, bot + b, centre);
                Tri(top + a, bot + b, bot + a, centre);
            }
        }

        /// <summary>The finished mesh: bind poses from the rig's pivots, normals, bounds.</summary>
        public Mesh Finish(string name, AnimalRig rig)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(v);
            mesh.SetColors(c);
            mesh.SetUVs(0, uv0);
            mesh.SetUVs(1, uv1);
            mesh.SetTriangles(t, 0);
            mesh.boneWeights = w.ToArray();
            var bind = new Matrix4x4[AnimalRig.Bones];
            for (int i = 0; i < bind.Length; i++) bind[i] = Matrix4x4.Translate(-(Vector3)rig.Pivot(i));
            mesh.bindposes = bind;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}

using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Actors
{
    /// <summary>
    /// Builds the skinned animals from smooth tubes: key cross-sections along a line, interpolated with Catmull-Rom. Since 2026-12-23 the tubes
    /// of an animal are one body (owner: "refresh all the mammals so they look more realistic"): a tube that joins the trunk (a leg, the
    /// neck, the tail) is filleted into it (<see cref="Loft"/>'s join: the surfaces swell towards each other and share their normals and
    /// bone weights where they meet, what lies inside the trunk is cut away), muscles and bones are soft bulges (<see cref="Bulge"/>), and one
    /// painter colours every vertex from its place and the way it faces, so no seam shows. Three levels of detail from the same description:
    /// 0 near (up to ~4000 triangles), 1 (~40 %), 2 (~12 %, no eyes or toes). Every vertex carries its colour (sRGB; alpha: grizzle), up to two bone
    /// weights and, for Rally/Fur, its rest position (times <see cref="Hair"/>) in UV0 and in UV1 the hair length (0..1; 2 curly wool), spots (0..1) or gloss (−1: a wet eye or nose), how far
    /// it faces sideways (the hair lies back and down along the flank, straight back over the spine) and how far into the lie of the hair (a brow or a chest seen from in front shows no strands; a fillet no ragged edge).
    /// </summary>
    public sealed class AnimalMesh
    {
        /// <summary>A key cross-section: centre, half width, height above / below the centre (a leg: in front / behind), squareness (1 = ellipse, &lt;1 = boxier).</summary>
        public struct Ring
        {
            public float3 C; public float W, Top, Bot, Square;
            public Ring(float x, float y, float z, float w, float top, float bot, float square = 1f) { C = new float3(x, y, z); W = w; Top = top; Bot = bot; Square = square; }
            public Ring(float3 c, float r) { C = c; W = Top = Bot = r; Square = 1f; }
        }

        public enum Part : byte { Body, Head, Leg, Hoof, Ear, EarInside, Tail, Horn, Eye, Mane, Pack, Tape }   // the last three: people (PersonMesh)

        /// <summary>What the painter sees of a vertex: rest position and normal, the part, 0..1 along its tube, −1 (underside / back) .. 1 (top / front) round it, the leg's number.</summary>
        public struct Spot { public float3 P, N; public Part Part; public float U, S; public int Leg; }
        /// <summary>What it answers: the colour (alpha 0..255 grizzle), hair length 0..1 (2: wool), spots 0..1 or −1 gloss.</summary>
        public struct Coat { public Color32 C; public float Shag, Fx; }
        public delegate Coat Painter(in Spot at);

        /// <summary>The finished arrays (also the editor's offline review).</summary>
        public sealed class Shape
        {
            public float3[] P, N; public Coat[] Coat; public BoneWeight[] W; public int[] T; public Part[] Part; public float[] Calm; public float Hair;
        }

        sealed class Tube { public float3[] C, Up; public float[] W, Top, Bot; public float3 Lo, Hi; public float K; public Func<float3, BoneWeight> Weigh; }
        struct Lump { public float3 C, R; public float H; }

        public readonly int Lod;
        readonly List<float3> pos = new List<float3>();
        readonly List<Spot> spots = new List<Spot>();
        readonly List<BoneWeight> weights = new List<BoneWeight>();
        readonly List<int> tubeOf = new List<int>(), tris = new List<int>();
        readonly List<Tube> tubes = new List<Tube>();
        readonly List<Lump> lumps = new List<Lump>();

        /// <summary>How fine the hair is drawn: 1 on a reindeer, 2 on a fox half its size (UV0 is the rest position times this).</summary>
        public readonly float Hair;

        public AnimalMesh(int lod, float hair) { Lod = lod; Hair = hair; }

        public static BoneWeight One(int b) => new BoneWeight { boneIndex0 = b, weight0 = 1f };
        public static BoneWeight Two(int a, int b, float wb)
        {
            wb = math.saturate(wb);
            if (wb <= 0.001f) return One(a);
            if (wb >= 0.999f) return One(b);
            return new BoneWeight { boneIndex0 = a, weight0 = 1f - wb, boneIndex1 = b, weight1 = wb };
        }

        // ---- colours ----

        public static Color32 Mix(Color32 a, Color32 b, float k) => Color32.Lerp(a, b, math.saturate(k));
        /// <summary>0 at <paramref name="a"/>, 1 at <paramref name="b"/>, smooth between (either order).</summary>
        public static float Step(float a, float b, float x) => math.smoothstep(0f, 1f, math.saturate((x - a) / (b - a)));
        /// <summary>1 at <paramref name="c"/>, 0 from <paramref name="r"/> m off.</summary>
        public static float Near(float3 p, float3 c, float r) => Step(r, r * 0.35f, math.distance(p, c));

        /// <summary>A small per-position variation (±amount) so the coat is not one flat colour.</summary>
        public static Color32 Vary(Color32 col, float3 p, float amount)
        {
            float h = math.frac(math.sin(math.dot(math.floor(p * 60f), new float3(12.9898f, 78.233f, 37.719f))) * 43758.5453f) * 2f - 1f;
            return Shade(col, 1f + amount * h);
        }
        public static Color32 Shade(Color32 col, float k) => new Color32((byte)math.clamp(col.r * k, 0, 255), (byte)math.clamp(col.g * k, 0, 255), (byte)math.clamp(col.b * k, 0, 255), col.a);

        // ---- shapes ----

        int Vert(float3 p, BoneWeight bw, Part part, float u, float s, int leg, int tube)
        {
            pos.Add(p); weights.Add(bw); tubeOf.Add(tube);
            spots.Add(new Spot { Part = part, U = u, S = s, Leg = leg });
            return pos.Count - 1;
        }

        /// <summary>A triangle facing away from <paramref name="inside"/> (Unity's clockwise front face).</summary>
        void Tri(int a, int b, int c, float3 inside)
        {
            float3 pa = pos[a], pb = pos[b], pc = pos[c];
            if (math.dot(math.cross(pb - pa, pc - pa), (pa + pb + pc) / 3f - inside) < 0f) (b, c) = (c, b);
            tris.Add(a); tris.Add(b); tris.Add(c);
        }

        static float CR(float p0, float p1, float p2, float p3, float s) =>
            0.5f * (2f * p1 + (-p0 + p2) * s + (2f * p0 - 5f * p1 + 4f * p2 - p3) * s * s + (-p0 + 3f * p1 - 3f * p2 + p3) * s * s * s);
        static float3 CR(float3 p0, float3 p1, float3 p2, float3 p3, float s) =>
            new float3(CR(p0.x, p1.x, p2.x, p3.x, s), CR(p0.y, p1.y, p2.y, p3.y, s), CR(p0.z, p1.z, p2.z, p3.z, s));

        int Sides(int full) => Lod == 0 ? full : Lod == 1 ? math.max(5, (int)math.round(full * 0.62f)) : math.max(4, (int)math.round(full * 0.4f));

        /// <summary>
        /// A smooth tube through key rings, <paramref name="sub"/> rings per key interval near (1 from level 1 or 2 on). The first tube is the trunk;
        /// a tube with <paramref name="join"/> &gt; 0 is filleted into it over that many metres. <paramref name="round"/>: a horn or a tine
        /// (any direction, circular); otherwise the tube runs in a plane x = const, its rings' width across it.
        /// </summary>
        public void Loft(Part part, Ring[] keys, int sides, int sub, Func<float3, BoneWeight> weigh, float join = 0f, int leg = -1, bool capStart = true, bool capEnd = true, bool round = false)
        {
            int n = keys.Length;
            sides = Sides(sides); sub = Lod == 0 ? sub : Lod == 1 ? math.max(1, sub - 1) : 1;
            var rings = new List<Ring>();
            for (int i = 0; i + 1 < n; i++)
            {
                if (Lod == 2 && n > 6 && i % 2 == 1) continue;   // far away: every other key
                for (int j = 0; j < sub; j++)
                {
                    float s = (float)j / sub;
                    Ring a = keys[math.max(i - 1, 0)], b = keys[i], c = keys[i + 1], d = keys[math.min(i + 2, n - 1)];
                    var r = new Ring { C = CR(a.C, b.C, c.C, d.C, s), Square = math.lerp(b.Square, c.Square, s) };
                    r.W = math.max(0.003f, CR(a.W, b.W, c.W, d.W, s)); r.Top = math.max(0.003f, CR(a.Top, b.Top, c.Top, d.Top, s)); r.Bot = math.max(0.003f, CR(a.Bot, b.Bot, c.Bot, d.Bot, s));
                    rings.Add(r);
                }
            }
            rings.Add(keys[n - 1]);
            int m = rings.Count, index = tubes.Count;
            var tube = new Tube { C = new float3[m], Up = new float3[m], W = new float[m], Top = new float[m], Bot = new float[m], K = join, Weigh = weigh, Lo = float.MaxValue, Hi = float.MinValue };
            var first = new int[m];
            float3 right = new float3(1f, 0f, 0f);
            for (int i = 0; i < m; i++)
            {
                var r = rings[i];
                float3 dir = math.normalizesafe(rings[math.min(i + 1, m - 1)].C - rings[math.max(i - 1, 0)].C, new float3(0, 0, 1));
                if (round) right = math.normalizesafe(math.cross(math.abs(dir.y) > 0.9f ? new float3(0f, 0f, 1f) : new float3(0f, 1f, 0f), dir), new float3(1f, 0f, 0f));
                float3 up = math.normalize(math.cross(dir, right));
                tube.C[i] = r.C; tube.Up[i] = up; tube.W[i] = r.W; tube.Top[i] = r.Top; tube.Bot[i] = r.Bot;
                float reach = math.max(r.W, math.max(r.Top, r.Bot));
                tube.Lo = math.min(tube.Lo, r.C - reach); tube.Hi = math.max(tube.Hi, r.C + reach);
                first[i] = pos.Count;
                for (int k = 0; k < sides; k++)
                {
                    float a = 2f * math.PI * k / sides + 0.5f * math.PI, sa = math.sin(a), ca = math.cos(a);   // a vertex on the spine
                    float sq = math.sign(sa) * math.pow(math.abs(sa), r.Square), cq = math.sign(ca) * math.pow(math.abs(ca), r.Square);
                    float3 p = r.C + right * cq * r.W + up * sq * (sa > 0f ? r.Top : r.Bot);
                    Vert(p, weigh(p), part, (float)i / (m - 1), sa, leg, index);
                }
            }
            for (int i = 0; i + 1 < m; i++)
            {
                float3 mid = (rings[i].C + rings[i + 1].C) * 0.5f;
                for (int k = 0; k < sides; k++)
                {
                    int a = first[i] + k, b = first[i] + (k + 1) % sides, c = first[i + 1] + k, e = first[i + 1] + (k + 1) % sides;
                    Tri(a, b, e, mid); Tri(a, e, c, mid);
                }
            }
            if (capStart) Cap(0, 1); if (capEnd) Cap(m - 1, m - 2);
            tubes.Add(tube);

            void Cap(int ring, int from)
            {
                float3 outward = math.normalizesafe(rings[ring].C - rings[from].C), c = rings[ring].C;
                float bulge = 0.35f * math.min(rings[ring].W, math.min(rings[ring].Top, rings[ring].Bot));
                int tip = Vert(c + outward * bulge, weigh(c), part, ring == 0 ? 0f : 1f, 0f, leg, index);
                for (int k = 0; k < sides; k++) Tri(tip, first[ring] + k, first[ring] + (k + 1) % sides, c - outward);
            }
        }

        /// <summary>A muscle, a bone under the skin or (negative) a hollow: the tubes' surfaces move out by <paramref name="h"/> m at <paramref name="c"/>, fading over the radii <paramref name="r"/>. Both sides of the animal.</summary>
        public void Bulge(float3 c, float3 r, float h)
        {
            lumps.Add(new Lump { C = c, R = r, H = h });
            if (c.x != 0f) lumps.Add(new Lump { C = new float3(-c.x, c.y, c.z), R = r, H = h });
        }

        /// <summary>
        /// An ear: a cupped leaf from <paramref name="root"/> to <paramref name="tip"/>, open towards <paramref name="open"/>, widest at
        /// <paramref name="widest"/> of its length; its hollow is <see cref="Part.EarInside"/>. <paramref name="blunt"/> 0 a point .. 1 a round top.
        /// </summary>
        public void Ear(int bone, float3 root, float3 tip, float3 open, float width, float widest, float blunt, float cup = 0.45f)
        {
            int rows = Lod == 0 ? 5 : Lod == 1 ? 3 : 2, cols = Lod == 0 ? 4 : 2;
            float3 along = tip - root, dir = math.normalize(along);
            float3 across = math.normalize(math.cross(dir, open)), back = -math.normalize(math.cross(across, dir));
            if (math.dot(back, open) > 0f) back = -back;
            for (int side = 0; side < 2; side++)
            {
                int first = pos.Count;
                for (int i = 0; i <= rows; i++)
                {
                    float u = (float)i / rows;
                    float w = u < widest ? math.lerp(0.55f, 1f, math.sin(0.5f * math.PI * u / widest)) : math.pow(math.max(0f, 1f - math.pow((u - widest) / (1f - widest), blunt > 0.5f ? 2.6f : 1.5f)), blunt > 0.5f ? 0.55f : 0.9f);
                    w *= width * 0.5f;
                    for (int j = 0; j <= cols; j++)
                    {
                        float t = 2f * j / cols - 1f;
                        float3 p = root + along * u + across * (t * w) + back * (w * cup * (1f - t * t) + (side == 0 ? 0.0035f : 0f));
                        Vert(p, One(bone), side == 0 ? Part.Ear : Part.EarInside, u, 1f - math.abs(t), -1, -1);
                    }
                }
                for (int i = 0; i < rows; i++)
                    for (int j = 0; j < cols; j++)
                    {
                        int a = first + i * (cols + 1) + j, b = a + 1, c = a + cols + 1, d = c + 1;
                        float3 mid = (pos[a] + pos[d]) * 0.5f - back * (side == 0 ? 0.05f : -0.05f);
                        Tri(a, b, d, mid); Tri(a, d, c, mid);
                    }
            }
        }

        /// <summary>A small ball on a bone: an eye.</summary>
        public void Eye(int bone, float3 c, float r)
        {
            if (Lod == 2) return;
            int around = Lod == 0 ? 8 : 5, rows = Lod == 0 ? 4 : 2;
            for (int e = 0; e < 2; e++)
            {
                float3 o = e == 0 ? c : new float3(-c.x, c.y, c.z), axis = math.normalize(new float3(o.x, 0f, 0f));
                float3 ex = new float3(0f, 1f, 0f), ey = math.cross(axis, ex);
                int tip = Vert(o + axis * r, One(bone), Part.Eye, 0f, 1f, -1, -1), first = pos.Count;
                for (int i = 1; i <= rows; i++)
                    for (int k = 0; k < around; k++)
                    {
                        float th = 0.5f * math.PI * i / rows, ph = 2f * math.PI * k / around;
                        Vert(o + r * (axis * math.cos(th) + (ex * math.cos(ph) + ey * math.sin(ph)) * math.sin(th)), One(bone), Part.Eye, (float)i / rows, 0f, -1, -1);
                    }
                for (int k = 0; k < around; k++) Tri(tip, first + k, first + (k + 1) % around, o);
                for (int i = 0; i + 1 < rows; i++)
                    for (int k = 0; k < around; k++)
                    {
                        int a = first + i * around + k, b = first + i * around + (k + 1) % around, d = a + around, f = b + around;
                        Tri(a, b, f, o); Tri(a, f, d, o);
                    }
            }
        }

        /// <summary>A horn, an antler beam or a tine: a round tube through points, thinning from <paramref name="r0"/> to <paramref name="r1"/>.</summary>
        public void Tine(int bone, float r0, float r1, params float3[] pts)
        {
            var keys = new Ring[pts.Length];
            for (int i = 0; i < pts.Length; i++) keys[i] = new Ring(pts[i], math.lerp(r0, r1, (float)i / (pts.Length - 1)));
            Loft(Part.Horn, keys, pts.Length > 3 ? 6 : 5, pts.Length > 3 ? 2 : 1, _ => One(bone), capStart: false, round: true);
        }

        /// <summary>A solid plate (a moose's antler palm): a fan round <paramref name="centre"/> given a thickness, with a rim.</summary>
        public void Plate(int bone, float thick, float3 centre, float3[] rim)
        {
            float3 n = math.normalize(math.cross(rim[0] - centre, rim[rim.Length / 2] - centre));
            if (n.y < 0f) n = -n;
            int k = rim.Length, top = pos.Count;
            for (int side = 0; side < 2; side++)
            {
                float t = side == 0 ? thick : -thick;
                Vert(centre + n * t, One(bone), Part.Horn, 0f, 1f, -1, -1);
                foreach (var p in rim) Vert(p + n * t * 0.45f, One(bone), Part.Horn, 1f, 1f, -1, -1);
            }
            int bot = top + k + 1;
            for (int i = 0; i < k; i++)
            {
                int a = 1 + i, b = 1 + (i + 1) % k;
                Tri(top, top + a, top + b, centre - n); Tri(bot, bot + a, bot + b, centre + n);
                Tri(top + a, top + b, bot + b, centre); Tri(top + a, bot + b, bot + a, centre);
            }
        }

        // ---- one body ----

        /// <summary>Signed distance (about) from p to a tube's surface, and the tube's outward direction there.</summary>
        static float Field(Tube t, float3 p, out float3 grad)
        {
            float best = float.MaxValue; grad = new float3(0f, 1f, 0f);
            for (int i = 0; i + 1 < t.C.Length; i++)
            {
                float3 a = t.C[i], ab = t.C[i + 1] - a;
                float k = math.dot(p - a, ab) / math.max(1e-8f, math.lengthsq(ab)), kc = math.saturate(k);
                float3 up = math.normalize(math.lerp(t.Up[i], t.Up[i + 1], kc)), q = p - (a + ab * kc);
                float y = math.dot(q, up), w = math.lerp(t.W[i], t.W[i + 1], kc), v = y > 0f ? math.lerp(t.Top[i], t.Top[i + 1], kc) : math.lerp(t.Bot[i], t.Bot[i + 1], kc);
                float len = math.sqrt(q.x * q.x + y * y), e = math.sqrt(q.x * q.x / (w * w) + y * y / (v * v));
                float d = e < 1e-4f ? -math.min(w, v) : len * (1f - 1f / e);
                float over = (k < 0f ? -k : k > 1f ? k - 1f : 0f) * math.length(ab);
                if (over > 0f) d = math.sqrt(math.max(d, 0f) * math.max(d, 0f) + over * over);
                if (d >= best) continue;
                best = d;
                grad = math.normalizesafe(new float3(q.x / (w * w), 0f, 0f) + up * (y / (v * v)), up);
            }
            return best;
        }

        /// <summary>The tubes made one body, muscles raised, normals, colours.</summary>
        public Shape Build(Painter paint)
        {
            int n = pos.Count;
            var p = pos.ToArray();
            // Muscles: out along the tube's own normal.
            var own = Normals(p, tris);
            if (lumps.Count > 0)
            {
                for (int i = 0; i < n; i++)
                {
                    if (tubeOf[i] < 0 || spots[i].Part == Part.Horn) continue;
                    float h = 0f;
                    foreach (var l in lumps) { float3 d = (pos[i] - l.C) / l.R; float q = math.lengthsq(d); if (q < 4f) h += l.H * math.exp(-1.6f * q); }
                    p[i] += own[i] * h;
                }
                own = Normals(p, tris);
            }
            // Fillets: a joined tube and the trunk swell towards each other (a polynomial smooth union), share normals, crease shade and weights.
            var inside = new uint[n];     // one bit per tube the vertex lies deep in
            var crease = new float[n];
            var lean = new float3[n];
            var share = new float[n];
            for (int i = 0; i < n; i++)
            {
                int ti = tubeOf[i];
                if (ti < 0) continue;
                float3 at = p[i];
                for (int j = ti == 0 ? 1 : 0; j < (ti == 0 ? tubes.Count : 1); j++)
                {
                    var o = tubes[j];
                    float k = ti == 0 ? o.K : tubes[ti].K;
                    if (k <= 0f || math.any(at < o.Lo - k) || math.any(at > o.Hi + k)) continue;
                    float b = Field(o, at, out float3 g);
                    if (b >= k) continue;
                    if (b < -0.5f * k - 0.004f) inside[i] |= 1u << (j & 31);
                    float h = 1f - math.saturate(math.abs(b) / k);
                    p[i] += math.normalizesafe(own[i] + g * h) * (h * h * k * 0.25f);
                    if (h > crease[i]) { crease[i] = h; lean[i] = g; }
                    if (ti == 0)
                    {
                        var w = o.Weigh(at);
                        float wo = w.boneIndex0 != 0 ? w.weight0 : w.weight1;
                        int bone = w.boneIndex0 != 0 ? w.boneIndex0 : w.boneIndex1;
                        wo *= b < 0f ? 1f : h;
                        if (wo > share[i]) { share[i] = wo; weights[i] = Two(0, bone, wo); }
                    }
                }
            }
            for (int i = 0; i < n; i++) if (spots[i].Part == Part.Leg || spots[i].Part == Part.Hoof) p[i].y = math.max(p[i].y, 0f);   // soles flat on the ground
            var keep = new List<int>(tris.Count);
            for (int i = 0; i < tris.Count; i += 3)
                if ((inside[tris[i]] & inside[tris[i + 1]] & inside[tris[i + 2]]) == 0u) { keep.Add(tris[i]); keep.Add(tris[i + 1]); keep.Add(tris[i + 2]); }
            var normal = Normals(p, keep);
            var map = new int[n]; int used = 0;
            for (int i = 0; i < n; i++) map[i] = -1;
            foreach (int i in keep) if (map[i] < 0) map[i] = used++;
            var s = new Shape { P = new float3[used], N = new float3[used], Coat = new Coat[used], W = new BoneWeight[used], Part = new Part[used], T = new int[keep.Count], Hair = Hair, Calm = new float[used] };
            for (int i = 0; i < n; i++)
            {
                int m = map[i];
                if (m < 0) continue;
                float3 nn = crease[i] > 0f ? math.normalizesafe(math.lerp(normal[i], lean[i], 0.5f * crease[i]), normal[i]) : normal[i];
                var spot = spots[i]; spot.P = pos[i]; spot.N = nn;
                var coat = paint(spot);
                if (crease[i] > 0f && spot.Part != Part.Horn) coat.C = Shade(coat.C, 1f - 0.18f * crease[i] * crease[i]);
                if (spot.Part == Part.EarInside) coat.C = Shade(coat.C, 0.8f - 0.35f * spot.S);   // the shade in the cup
                s.P[m] = p[i]; s.N[m] = nn; s.Coat[m] = coat; s.W[m] = weights[i]; s.Part[m] = spot.Part; s.Calm[m] = math.max(Calm(nn), 0.6f * crease[i]);
            }
            for (int i = 0; i < keep.Count; i++) s.T[i] = map[keep[i]];
            return s;
        }

        static float3[] Normals(float3[] p, List<int> t)
        {
            var n = new float3[p.Length];
            for (int i = 0; i < t.Count; i += 3)
            {
                float3 c = math.cross(p[t[i + 1]] - p[t[i]], p[t[i + 2]] - p[t[i]]);
                n[t[i]] += c; n[t[i + 1]] += c; n[t[i + 2]] += c;
            }
            for (int i = 0; i < n.Length; i++) n[i] = math.normalizesafe(n[i], new float3(0f, 1f, 0f));
            return n;
        }

        /// <summary>1 where the surface faces along the hair's lie (0, −0.55, −0.83), where strands would show as dots; 0 where they lie on it.</summary>
        public static float Calm(float3 n) => Step(0.7f, 0.95f, math.abs(n.y * 0.55f + n.z * 0.83f));

        /// <summary>The finished mesh: bind poses from the rig's pivots, bounds.</summary>
        public Mesh Finish(string name, AnimalRig rig, Painter paint)
        {
            var s = Build(paint);
            int n = s.P.Length;
            var v = new Vector3[n]; var nn = new Vector3[n]; var c = new Color32[n]; var uv0 = new Vector3[n]; var uv1 = new Vector4[n];
            for (int i = 0; i < n; i++)
            {
                v[i] = s.P[i]; nn[i] = s.N[i]; c[i] = s.Coat[i].C;
                uv0[i] = s.P[i] * Hair; uv1[i] = new Vector4(s.Coat[i].Shag, s.Coat[i].Fx, s.N[i].x * s.N[i].x, s.Calm[i]);
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(v); mesh.SetNormals(nn); mesh.SetColors(c); mesh.SetUVs(0, uv0); mesh.SetUVs(1, uv1);
            mesh.SetTriangles(s.T, 0);
            mesh.boneWeights = s.W;
            var bind = new Matrix4x4[AnimalRig.Bones];
            for (int i = 0; i < bind.Length; i++) bind[i] = Matrix4x4.Translate(-(Vector3)rig.Pivot(i));
            mesh.bindposes = bind;
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}

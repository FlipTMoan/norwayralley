using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>
    /// Torghatten's hole (tasks/plan_20261217_torghatten.md; owner 2026-12-17): the landmark record <c>torghatten</c>
    /// (<see cref="LandmarkShape.Arch"/>). The terrain is one height per point, so it cannot hold a hole: the terrain shader cuts the
    /// hole's profile out of it (TerrainClipmap.shader TunnelClip, an entry with b.w &lt; 0; <see cref="AddHoles"/> from
    /// TileWorld.UpdateTunnelHoles, as the road tunnels' mouths), and this mesh draws the rock round it: walls, floor and roof, Rally/Rock.
    /// Axis: OSM w231514348 (the footpath through the hole, <c>tunnel=yes</c>), its end nodes, bearing 46° / 226° (NE–SW). Hole: 35 m
    /// high, 20 m wide (Wikipedia); its mouths, length and floor from Kartverket's 1 m DTM (2026-12-18, <see cref="GroundPatch"/>): the
    /// cliffs stand at 100 m SW and 72 m NE of the centre (172 m; Wikipedia: 160 m), the ground at their foot 124 m SW and 145 m NE
    /// (Wikipedia: 112–124 m). The coarse tiles round the hole take that ground (<see cref="OverrideGround"/>), so the mouths are real
    /// cliffs; where the ground still lies over the floor outside a mouth the profile is <see cref="Flare"/> times wider and higher (a
    /// forecourt) up to where it is under the floor, and a step face marks each true mouth. The rock is pushed 0.6–2.4 m outward from the cut by noise (never inward: no gap), and Rally/Rock
    /// hides what lies above the natural ground (+ <see cref="ClipMargin"/>), so the mesh opens where the slope does. No collider: the
    /// car cannot get there.
    /// </summary>
    public static class Torghatten
    {
        /// <summary>The ends of OSM w231514348 (EPSG:25833) and the hole's centre between them.</summary>
        public static readonly double2 SwEnd = new double2(364828.2, 7255822.9), NeEnd = new double2(364963.9, 7255952.5);
        public static readonly double2 Centre = (SwEnd + NeEnd) / 2;
        /// <summary>Towards the NE mouth; <see cref="Left"/> is to its left (NW).</summary>
        public static readonly float2 Axis = (float2)math.normalize(NeEnd - SwEnd);
        public static float2 Left => new float2(-Axis.y, Axis.x);
        /// <summary>The profile's height over its base (<see cref="Base"/> + <see cref="Height"/> = the hole's 35 m); the true mouths (m from
        /// the centre towards NE, where the 1 m DTM's cliffs stand) and the floor there (the ground at the cliffs' foot).</summary>
        public const float Height = 34f, HalfWidth = 10f, SwMouth = -100f, NeMouth = 72f, FloorSW = 124f, FloorNE = 145f;
        public const float HoleLength = NeMouth - SwMouth;
        /// <summary>The forecourts' profile against the hole's.</summary>
        public const float Flare = 1.3f;
        /// <summary>The profile starts this far over the floor (a short vertical foot under it); the terrain is cut from 0.25 m over that.</summary>
        public const float Base = 1f;
        /// <summary>The floor is drawn where the natural ground is this far over it (the terrain keeps up to <see cref="Base"/> + 0.25 m: the
        /// two overlap by ~1 m of ground height, under the terrain, so neither a ring's straight edges nor the drawn ground leave a slit).</summary>
        public const float FloorKeep = 0.3f;
        public const float Step = 4f, MaxReach = 260f;
        /// <summary>The rock is drawn and the terrain cut while the camera is this close (m): the clipmap's reach.</summary>
        public const float DrawRange = 4000f;
        /// <summary>The vertex budget with rock all the way to <see cref="MaxReach"/> both ways (the bundle's ground at the hole: ~2 300).</summary>
        public const int ArchSegments = 16, FloorSegments = 4, VertexBudget = 3500;
        /// <summary>How far the rock lies outside the cut: <see cref="PushRim"/> within a metre of the natural ground (more than a 16-segment
        /// chord's sag, 0.17 m; the terrain's edge over this shell is the only thing a grazing look from inside can pass under), up to
        /// <see cref="PushMax"/> by noise from 5 m off it (rough rock where no terrain meets it).</summary>
        public const float PushRim = 0.3f, PushMax = 2.4f;
        /// <summary>Granite (sRGB): the walls, their damp foot, the floor's blocks and gravel.</summary>
        public const uint RockRgb = 0x8a847c, DampRgb = 0x67625b, FloorRgb = 0x746c5f;

        public static float FloorAt(float s) => math.lerp(FloorSW, FloorNE, math.saturate((s - SwMouth) / HoleLength));
        /// <summary>The hole's profile scale at <paramref name="s"/>: 1 between the true mouths, <see cref="Flare"/> in the forecourts.</summary>
        public static float ScaleAt(float s) => s >= SwMouth - 1e-3f && s <= NeMouth + 1e-3f ? 1f : Flare;

        /// <summary>
        /// The margin (m) over the natural ground up to which the rock is drawn, <paramref name="distance"/> m from the camera along x or z:
        /// the clipmap ring there has 2·2^k m cells (32 each way per ring). Out to the 8 m ring (~250 m) the drawn ground keeps close to
        /// the DTM and the margin stays small (rock over the drawn ground shows as fins). From the 16 m ring on, a ring smears the 1 m DTM's
        /// cliffs by tens of metres (44 m over the SW mouth's foot at the 32 m ring), so the whole tube is drawn: the ray probes
        /// (TorghattenTests) found a look into the rock there with any finite margin. Rock.shader ClipRock.
        /// </summary>
        public static float ClipMargin(float distance) => RingCell(distance) >= 16f ? FarMargin : 1.5f + math.max(0f, 0.35f * RingCell(distance) - 2.2f);
        /// <summary>The margin from the 16 m ring on: more than the tube's height, so nothing of it is clipped.</summary>
        public const float FarMargin = 1e4f;
        /// <summary>The clipmap ring's cell at <paramref name="distance"/> (Chebyshev) m from the camera, with 10 % for the rings' snapping.</summary>
        public static float RingCell(float distance) => 2f * math.exp2(math.max(0f, math.ceil(math.log2(math.max(distance * 1.1f, 1f) / 64f))));
        /// <summary>The floor's clip sits this far under the walls' (−0.3 m near: <see cref="FloorKeep"/>).</summary>
        public const float FloorLift = 1.8f;

        /// <summary>
        /// The profile at θ (0: the left / NW foot of the arch, π/2: the crown, π: the right foot): lateral (+ left) and height over the
        /// base, scale <paramref name="k"/>. A superellipse |x|³ + u³ = 1: walls near vertical low down, a rounded roof.
        /// </summary>
        public static float2 Arch(float th, float k)
        {
            float c = math.cos(th), sn = math.sin(th);
            return new float2(k * HalfWidth * math.sign(c) * math.pow(math.abs(c), 2f / 3f), k * Height * math.pow(math.abs(sn), 2f / 3f));
        }

        /// <summary>The terrain shader's test for one piece (TerrainClipmap.shader TunnelClip): CPU twin (tests).</summary>
        public static bool ShaderCuts(Vector4 a, Vector4 b, float3 p)
        {
            float2 A = new float2(a.x, a.y), ab = new float2(a.z, a.w) - A;
            float len = math.max(math.length(ab), 1e-3f);
            float2 dir = ab / len, rel = p.xz - A;
            float t = math.dot(rel, dir), lat = math.abs(math.dot(rel, new float2(-dir.y, dir.x)));
            if (t < -2.5f || t > len + 2.5f || lat > b.z) return false;
            float floorY = math.lerp(b.x, b.y, math.saturate(t / len)), top = math.abs(b.w);
            if (!(p.y > floorY + 0.25f && p.y < floorY + top)) return false;
            if (b.w >= 0) return true;
            float x = lat / b.z, u = (p.y - floorY) / top;
            return x * x * x + u * u * u < 1f;
        }

        /// <summary>
        /// The three pieces the terrain shader cuts: the hole (reaching 2.5 m into each forecourt, inside their bigger profile) and the two
        /// forecourts out to <paramref name="sFrom"/> / <paramref name="sTo"/> (m from the centre towards NE). TunnelClip entries:
        /// a = the ends in the frame <paramref name="place"/> maps a UTM point into, b = (floor + <see cref="Base"/> at each end, half width, −height).
        /// </summary>
        public static void CutPieces(float sFrom, float sTo, Func<double2, float2> place, List<(Vector4 a, Vector4 b)> into)
        {
            const float o = 2.5f, gap = 0.3f;   // TunnelClip reaches 2.5 m past a piece's ends; the forecourts stop short of the step faces
            void Add(float s0, float s1, float k)
            {
                if (s1 - s0 < 0.5f) return;
                float2 A = place(Centre + (double2)(Axis * s0)), B = place(Centre + (double2)(Axis * s1));
                into.Add((new Vector4(A.x, A.y, B.x, B.y), new Vector4(FloorAt(s0) + Base, FloorAt(s1) + Base, k * HalfWidth, -k * Height)));
            }
            Add(SwMouth, NeMouth, 1f);
            Add(sFrom + o, SwMouth - o - gap, Flare);
            Add(NeMouth + o + gap, sTo - o, Flare);
        }

        /// <summary>The rock's vertices (tile-local), normals, colours (alpha: the sky it sees), UV0 (natural ground, part: 0 rock, 1 floor), triangles.</summary>
        public sealed class MeshData
        {
            public readonly List<Vector3> Pos = new List<Vector3>(2048), Nrm = new List<Vector3>(2048);
            public readonly List<Color32> Col = new List<Color32>(2048);
            public readonly List<Vector2> Uv = new List<Vector2>(2048);
            public readonly List<int> Idx = new List<int>(8192);
            /// <summary>Where the rock begins and ends (m from the centre towards NE).</summary>
            public float SFrom, STo;
            public float Top;
        }

        static float Noise(float x, float y, uint salt)
        {
            float2 p = new float2(x, y), c = math.floor(p), f = p - c, u = f * f * (3 - 2 * f);
            float H(float2 q) => (math.hash(new int3((int)q.x, (int)q.y, (int)salt)) & 0xffff) / 65535f;
            return math.lerp(math.lerp(H(c), H(c + new float2(1, 0)), u.x), math.lerp(H(c + new float2(0, 1)), H(c + 1), u.x), u.y);
        }

        /// <summary>
        /// The rock round the hole in the frame of <paramref name="origin"/> (EPSG:25833 metres, the tile's corner); <paramref name="ground"/>
        /// samples the natural ground at a UTM point. Rings every ≤ <see cref="Step"/> m along the axis: the arch (two feet, 17 points of
        /// the profile) and the floor (5 points), the step faces at the true mouths; faces wound to the inside.
        /// </summary>
        public static MeshData BuildData(Func<double2, float> ground, double2 origin)
        {
            var d = new MeshData();
            float2 c = (float2)(Centre - origin), ax = Axis, lf = Left;
            float G(float s, float lat) => ground(Centre + (double2)(ax * s + lf * lat));
            float Scale(float s) => ScaleAt(s);
            // The ends: where the ground across the whole profile is under the floor (+ FloorKeep), and 2 m on.
            bool Open(float s) { float k = Scale(s), f = FloorAt(s); for (int i = -2; i <= 2; i++) if (G(s, i * 0.5f * k * HalfWidth) >= f + FloorKeep) return false; return true; }
            float sTo = NeMouth + 2, sFrom = SwMouth - 2, mid = (SwMouth + NeMouth) / 2;
            while (sTo < MaxReach && !Open(sTo)) sTo += 2;
            while (sFrom > -MaxReach && !Open(sFrom)) sFrom -= 2;
            d.STo = sTo = math.min(sTo + 2, MaxReach); d.SFrom = sFrom = math.max(sFrom - 2, -MaxReach);
            // Sky: 1 where the roof is open to the sky (the ground over the crown under the roof), down to 0.55 40 m into the rock.
            float roofNE = sTo, roofSW = sFrom;
            for (float s = mid; s <= sTo; s += 2) if (G(s, 0) < FloorAt(s) + Base + Scale(s) * Height) { roofNE = s; break; }
            for (float s = mid; s >= sFrom; s -= 2) if (G(s, 0) < FloorAt(s) + Base + Scale(s) * Height) { roofSW = s; break; }
            float Sky(float s) => 1f - 0.45f * math.saturate(math.min(roofNE - s, s - roofSW) / 40f);

            int arch = ArchSegments + 3, floorN = FloorSegments + 1;
            // One ring: arch points (left foot, profile θ = 0 … π, right foot), then the floor (right foot … left foot). Returns its first vertex.
            int Ring(float s, float k, bool step)
            {
                int first = d.Pos.Count;
                float f = FloorAt(s), sky = Sky(s);
                var centre = new float2(0, f + Base);   // the half-superellipse is convex: pushed away from here a point leaves it
                // The profile's points before the push: the feet, then θ = 0 … π.
                var raw = new float2[arch];
                raw[0] = new float2(k * HalfWidth, f); raw[arch - 1] = new float2(-k * HalfWidth, f);
                for (int j = 1; j < arch - 1; j++) { raw[j] = Arch(math.PI * (j - 1) / ArchSegments, k); raw[j].y += f + Base; }
                // Near the ground line (a face of this point, here or on the next rings, within a metre of it or across it) the rock keeps to
                // PushRim; 5 m off it the noise pushes it out up to PushMax.
                float Off(int j, float ds) => raw[j].y - G(s + ds, raw[j].x);
                float Push(int j)
                {
                    float near = float.MaxValue;
                    for (int i = -1; i <= 1; i++)
                    {
                        float ds = i * Step, o = Off(j, ds);
                        near = math.min(near, math.abs(o));
                        for (int jj = math.max(0, j - 1); jj <= math.min(arch - 1, j + 1); jj++)
                        {
                            float on = Off(jj, ds);
                            near = math.min(near, math.abs(on));
                            if (o * on < 0) near = 0;
                        }
                    }
                    return PushRim + (PushMax - PushRim) * math.saturate((near - 1f) / 4f) * (0.65f * Noise(s / 7f, j * 0.55f, 1) + 0.35f * Noise(s / 23f, j * 0.17f, 2));
                }
                float2 foot0 = raw[0] + new float2(Push(0), 0), foot1 = raw[arch - 1] - new float2(Push(arch - 1), 0);
                void Add(float2 q, int part, float shade)
                {
                    var p = c + ax * s + lf * q.x;
                    d.Pos.Add(new Vector3(p.x, q.y, p.y));
                    // The walls' and roof's ground: the highest round the vertex (half a ring and half a segment each way), so the clip
                    // interpolated over a face is not under the ground between the vertices; the floor's: the ground at the vertex.
                    float gy = G(s, q.x);
                    if (part == 0) gy = math.max(gy, math.max(math.max(G(s - Step / 2, q.x), G(s + Step / 2, q.x)), math.max(G(s, q.x - 2.5f), G(s, q.x + 2.5f))));
                    d.Uv.Add(new Vector2(gy, part));
                    d.Col.Add(part == 1 ? Lerp(FloorRgb, FloorRgb, 0, shade, sky) : Lerp(DampRgb, RockRgb, math.saturate((q.y - f) / 6f), shade, sky));
                    d.Top = math.max(d.Top, q.y);
                }
                for (int j = 0; j < arch; j++)
                {
                    float2 q;
                    if (j == 0) q = foot0;
                    else if (j == arch - 1) q = foot1;
                    else q = raw[j] + math.normalize(raw[j] - centre) * Push(j);
                    Add(q, 0, 0.86f + 0.28f * Noise(s / 5f, j * 0.9f, 3));
                }
                for (int j = 0; j < floorN; j++)
                {
                    float t = (float)j / FloorSegments;
                    var q = math.lerp(foot1, foot0, t);
                    if (j > 0 && j < floorN - 1 && !step) q.y -= 0.25f * Noise(s / 3f, j * 1.3f, 4);
                    Add(q, 1, 0.85f + 0.3f * Noise(s / 2.5f, j * 1.7f, 5));
                }
                return first;
            }
            void Quad(int a, int b, int cc, int dd) { d.Idx.Add(a); d.Idx.Add(b); d.Idx.Add(cc); d.Idx.Add(b); d.Idx.Add(dd); d.Idx.Add(cc); }
            void Join(int r0, int r1)
            {
                for (int j = 0; j + 1 < arch; j++) Quad(r0 + j, r0 + j + 1, r1 + j, r1 + j + 1);
                for (int j = 0; j + 1 < floorN; j++) Quad(r0 + arch + j, r0 + arch + j + 1, r1 + arch + j, r1 + arch + j + 1);
            }
            // Three runs of rings (SW forecourt, hole, NE forecourt); each run's end rings sit on the true mouths.
            int[] Run(float s0, float s1, float k)
            {
                int n = math.max(1, (int)math.ceil((s1 - s0) / Step));
                var rings = new int[n + 1];
                for (int i = 0; i <= n; i++)
                {
                    float s = math.lerp(s0, s1, (float)i / n);
                    rings[i] = Ring(s, k, math.abs(s - SwMouth) < 0.01f || math.abs(s - NeMouth) < 0.01f);
                    if (i > 0) Join(rings[i - 1], rings[i]);
                }
                return rings;
            }
            var sw = Run(sFrom, SwMouth, Flare);
            var hole = Run(SwMouth, NeMouth, 1f);
            var ne = Run(NeMouth, sTo, Flare);
            // The step faces at the true mouths (their own vertices: a sharp edge): from the hole's arch out to the forecourt's, facing out.
            void StepFace(int inner, int outer, bool facesNE)
            {
                int i0 = d.Pos.Count;
                for (int j = 0; j < arch; j++) Copy(inner + j);
                int o0 = d.Pos.Count;
                for (int j = 0; j < arch; j++) Copy(outer + j);
                for (int j = 0; j + 1 < arch; j++)
                {
                    if (facesNE) { d.Idx.Add(i0 + j); d.Idx.Add(i0 + j + 1); d.Idx.Add(o0 + j); d.Idx.Add(i0 + j + 1); d.Idx.Add(o0 + j + 1); d.Idx.Add(o0 + j); }
                    else { d.Idx.Add(i0 + j); d.Idx.Add(o0 + j); d.Idx.Add(i0 + j + 1); d.Idx.Add(i0 + j + 1); d.Idx.Add(o0 + j); d.Idx.Add(o0 + j + 1); }
                }
            }
            void Copy(int v) { d.Pos.Add(d.Pos[v]); d.Uv.Add(d.Uv[v]); d.Col.Add(d.Col[v]); }
            StepFace(hole[hole.Length - 1], ne[0], true);
            StepFace(hole[0], sw[sw.Length - 1], false);
            Normals(d);
            return d;
        }

        static Color32 Lerp(uint a, uint b, float t, float shade, float sky)
        {
            float C(int sh) => math.lerp((a >> sh) & 0xff, (b >> sh) & 0xff, t) * shade;
            return new Color32((byte)math.clamp(C(16), 0, 255), (byte)math.clamp(C(8), 0, 255), (byte)math.clamp(C(0), 0, 255), (byte)math.round(math.saturate(sky) * 255));
        }

        /// <summary>Area-weighted vertex normals (the side the faces are wound to: the inside of the hole).</summary>
        static void Normals(MeshData d)
        {
            var n = new float3[d.Pos.Count];
            for (int t = 0; t < d.Idx.Count; t += 3)
            {
                float3 a = d.Pos[d.Idx[t]], b = d.Pos[d.Idx[t + 1]], cc = d.Pos[d.Idx[t + 2]];
                var w = math.cross(b - a, cc - a);
                n[d.Idx[t]] += w; n[d.Idx[t + 1]] += w; n[d.Idx[t + 2]] += w;
            }
            d.Nrm.Clear();
            foreach (var v in n) d.Nrm.Add(math.normalizesafe(v, new float3(0, 1, 0)));
        }

        /// <summary>One built rock: where it begins and ends along the axis, its size (log, tests, the cut pieces).</summary>
        public sealed class Piece
        {
            public float SFrom, STo;
            public int Vertices, Triangles;
        }

        /// <summary>The record on the tile that holds its centre (<see cref="Buildings"/>' point records): the mesh is <see cref="StaveChurchPiece.Lods"/>[0].</summary>
        public static StaveChurchPiece Build(LandmarkSpec spec, Utm33 origin, Func<Utm33, float> groundUtm)
        {
            var d = BuildData(p => groundUtm(new Utm33(p.x, p.y)), new double2(origin.E, origin.N));
            var arch = new Piece { SFrom = d.SFrom, STo = d.STo, Vertices = d.Pos.Count, Triangles = d.Idx.Count / 3 };
            var m = new Mesh { name = "Torghatten", indexFormat = d.Pos.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(d.Pos); m.SetNormals(d.Nrm); m.SetColors(d.Col); m.SetUVs(0, d.Uv); m.SetTriangles(d.Idx, 0);
            m.RecalculateBounds();
            var piece = new StaveChurchPiece { Id = 0, Name = spec.Name, FromTable = true, Top = d.Top, Arch = arch };
            piece.Lods[0] = m; piece.Triangles[0] = arch.Triangles;
            Debug.Log(FormattableString.Invariant($"torghatten: rock {arch.SFrom:0}…{arch.STo:0} m along the axis, {arch.Vertices} vertices, {arch.Triangles} triangles, {MeshBytes(arch.Vertices, arch.Triangles) / 1024} KB"));
            return piece;
        }

        /// <summary>GPU bytes of the mesh: position, normal (12 + 12), colour 4, UV0 8, 16-bit indices.</summary>
        public static int MeshBytes(int vertices, int triangles) => vertices * 36 + triangles * 6;

        // ---- The ground from the 1 m DTM ---------------------------------------------------------------------------------------

        /// <summary>
        /// Kartverket's 1 m DTM round the hole (hoydedata.no WCS, CC BY 4.0, fetched 2026-12-18; bake/bake_torghatten_dtm.py): 640 × 640 m
        /// as 4 m block means, Resources/Rock/TorghattenGround.bytes (51 KB). The bundle's 20 m DTM smooths Torghatten's cliffs into
        /// slopes; the coarse tiles here take this instead (<see cref="OverrideGround"/>), blended into the bundle's ground over the
        /// outer <see cref="Blend"/> m.
        /// </summary>
        public sealed class GroundPatch
        {
            public double E0, N0;
            public float Cell;
            public int N;
            public float[] H;
            /// <summary>Metres from the patch's edge over which it blends into the tile's own ground.</summary>
            public const float Blend = 48f;

            public static GroundPatch Parse(byte[] b)
            {
                if (b == null || b.Length < 32 || b[0] != (byte)'T' || b[1] != (byte)'H' || b[2] != (byte)'G' || b[3] != (byte)'D' || BitConverter.ToInt32(b, 4) != 1) return null;
                var p = new GroundPatch { E0 = BitConverter.ToDouble(b, 8), N0 = BitConverter.ToDouble(b, 16), Cell = BitConverter.ToSingle(b, 24), N = BitConverter.ToInt32(b, 28) };
                if (b.Length != 32 + p.N * p.N * 2) return null;
                p.H = new float[p.N * p.N];
                for (int i = 0; i < p.H.Length; i++) p.H[i] = BitConverter.ToInt16(b, 32 + 2 * i) * 0.1f;
                return p;
            }

            /// <summary>The 1 m DTM's ground (bilinear between the 4 m samples) and how much it counts here (0 outside … 1 inside the blend).</summary>
            public float Sample(double e, double n, out float weight)
            {
                double fx = (e - E0) / Cell, fy = (n - N0) / Cell;
                double edge = math.min(math.min(fx, fy), math.min(N - 1 - fx, N - 1 - fy)) * Cell;
                weight = (float)math.saturate(edge / Blend);
                weight = weight * weight * (3 - 2 * weight);
                if (edge < 0) { weight = 0; return float.NaN; }
                int c = math.min((int)fx, N - 2), r = math.min((int)fy, N - 2);
                float u = (float)(fx - c), v = (float)(fy - r);
                return math.lerp(math.lerp(H[r * N + c], H[r * N + c + 1], u), math.lerp(H[(r + 1) * N + c], H[(r + 1) * N + c + 1], u), v);
            }
        }

        static GroundPatch ground;
        static bool groundLoaded;

        /// <summary>The 1 m DTM patch from Resources (null if it is missing).</summary>
        public static GroundPatch Ground
        {
            get
            {
                if (!groundLoaded)
                {
                    groundLoaded = true;
                    var t = Resources.Load<TextAsset>("Rock/TorghattenGround");
                    ground = t != null ? GroundPatch.Parse(t.bytes) : null;
                    if (t != null) Resources.UnloadAsset(t);
                }
                return ground;
            }
        }

        /// <summary>
        /// A coarse tile's heights (<paramref name="n"/> × <paramref name="n"/> samples <paramref name="cell"/> m apart from
        /// <paramref name="origin"/>, rows south to north) take the 1 m DTM's ground where the patch reaches (TileWorld.OnTileData, before
        /// the edges are stitched: the tiles sharing an edge apply the same patch). Returns the samples changed.
        /// </summary>
        public static int OverrideGround(Utm33 origin, float cell, int n, Unity.Collections.NativeArray<float> h, GroundPatch patch = null)
        {
            patch ??= Ground;
            if (patch == null) return 0;
            double pe1 = patch.E0 + (patch.N - 1) * patch.Cell, pn1 = patch.N0 + (patch.N - 1) * patch.Cell;
            int c0 = math.max(0, (int)math.floor((patch.E0 - origin.E) / cell)), c1 = math.min(n - 1, (int)math.ceil((pe1 - origin.E) / cell));
            int r0 = math.max(0, (int)math.floor((patch.N0 - origin.N) / cell)), r1 = math.min(n - 1, (int)math.ceil((pn1 - origin.N) / cell));
            int changed = 0;
            for (int r = r0; r <= r1; r++)
                for (int c = c0; c <= c1; c++)
                {
                    float g = patch.Sample(origin.E + c * cell, origin.N + r * cell, out float w);
                    if (w <= 0) continue;
                    h[r * n + c] = math.lerp(h[r * n + c], g, w);
                    changed++;
                }
            return changed;
        }

        // ---- In the scene ------------------------------------------------------------------------------------------------------

        static Material material;

        public static Material Material
        {
            get
            {
                if (material == null)
                {
                    var s = Resources.Load<Shader>("Rock/Rock");
                    if (s != null && s.isSupported) material = new Material(s) { name = "Rock" };
                }
                return material;
            }
        }

        /// <summary>The rock (MeshRenderer, shown within <see cref="DrawRange"/>) and its <see cref="View"/>, which lets the terrain cut.</summary>
        public static void CreateObject(StaveChurchPiece p, Transform parent)
        {
            var mat = Material;
            if (mat == null || p.Lods[0] == null) return;
            var go = new GameObject("Landmark " + p.Name) { layer = parent.gameObject.layer, isStatic = true };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = p.Lods[0];
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.TwoSided; mr.receiveShadows = true;
            p.Lods[0].UploadMeshData(true);
            go.AddComponent<View>().Init(p.Arch, mr);
        }

        /// <summary>Shows the rock within <see cref="DrawRange"/> of the camera; the live one lets <see cref="AddHoles"/> cut the terrain.</summary>
        public sealed class View : MonoBehaviour
        {
            /// <summary>The rock in the scene now (one record), or null.</summary>
            public static View Live { get; private set; }
            public Piece Piece { get; private set; }
            MeshRenderer mr;
            Camera cam;

            public void Init(Piece p, MeshRenderer renderer) { Piece = p; mr = renderer; Live = this; }
            void OnEnable() { if (Piece != null) Live = this; }
            void OnDisable() { if (Live == this) Live = null; }

            void LateUpdate()
            {
                if (cam == null || !cam.isActiveAndEnabled) cam = Camera.main;
                if (cam == null || mr == null) return;
                var c = FloatingOrigin.ToWorldXZ(new Utm33(Centre.x, Centre.y));
                var cp = cam.transform.position;
                mr.enabled = math.distance(new float2(cp.x, cp.z), c) < DrawRange;
            }
        }

        static readonly List<(Vector4 a, Vector4 b)> scratch = new List<(Vector4, Vector4)>(4);

        /// <summary>
        /// TileWorld.UpdateTunnelHoles: Torghatten's cut pieces go first in <paramref name="holes"/> (the shader takes the first 48), while
        /// its rock is in the scene and the camera (Unity world) within <see cref="DrawRange"/>.
        /// </summary>
        public static void AddHoles(float3 camera, List<(float d, Vector4 a, Vector4 b)> holes)
        {
            var v = View.Live;
            if (v == null || v.Piece == null) return;
            float d = math.distance(camera.xz, FloatingOrigin.ToWorldXZ(new Utm33(Centre.x, Centre.y)));
            if (d > DrawRange) return;
            scratch.Clear();
            CutPieces(v.Piece.SFrom, v.Piece.STo, p => FloatingOrigin.ToWorldXZ(new Utm33(p.x, p.y)), scratch);
            for (int i = 0; i < scratch.Count; i++) holes.Insert(i, (d, scratch[i].a, scratch[i].b));
        }
    }
}

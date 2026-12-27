using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Roads
{
    /// <summary>
    /// Tracks (tasks/road_types_20261211.md). Where a tram line runs in a street (or crosses a junction piece or paved area: flush there too, 2026-12-17), its two grooved
    /// rails as dark steel strips <see cref="Lift"/> over the car's ground; where a track lies on its bed (RibbonMesh.LinePoly: the railway's
    /// gravel strip, a tram's own right of way) the rails stand <see cref="RailTop"/> over it on sleepers every <see cref="SleeperStep"/>; at a
    /// level crossing the rails run on flush across the road surface, which goes on unbroken (the bed is cut away there). Heights from
    /// <see cref="SurfaceY"/>: the graded ribbon, the junction polygon, the area or the bed, never the streamed fine terrain. The rails follow <see cref="RailCurve"/>, round in a bend, as strips of
    /// cross sections that share their vertices: many in a bend or on uneven ground, few on a straight. A tile's mesh has two parts: decks and mouths in the house material (as the bridges), and the
    /// rails and sleepers in Rally/Rail, which draws them over the road at any distance (the ribbon's depth offset hid 3 cm high rails from some 30 m on; owner 2026-12-26). Each tile draws the
    /// stretches whose middle lies in its own bounds.
    /// Bridges, tunnels, yards, sidings and spurs are left out (as their beds), but not of a track trains run on (<see cref="RailTracks"/>): its bridges get a deck,
    /// its tunnels a mouth, its sidings at a platform are drawn.
    /// </summary>
    public static class RailMesh
    {
        /// <summary>Standard gauge (railways, Oslo trams), the width of a rail's head and of a tram rail's groove, the lift over a road surface (m).</summary>
        public const float Gauge = 1.435f, NarrowGauge = 1.067f, HeadWidth = 0.07f, GrooveWidth = 0.04f, Lift = 0.03f;
        /// <summary>On a bed: the rail head over the ballast, the sleepers' spacing, length past the gauge, width and lift (m).</summary>
        public const float RailTop = 0.16f, SleeperOut = 0.55f, SleeperLift = 0.04f, SleeperStep = 0.6f, SleeperWidth = 0.24f;
        /// <summary>A tile with more track than this (m) gets no sleepers (bed and rails only).</summary>
        public const double SleeperMaxMetres = 4000;
        /// <summary>Sample spacing along a track (m).</summary>
        public const double Step = 2;
        /// <summary>A sample is in a street when it lies this far inside the carriageway edge or nearer the centre (the outer rail stays on it).</summary>
        public const float EdgeMargin = 0.8f;
        // Linear, as Rally/Rail takes them: the head is worn steel, dark at its outer edge and brighter where the wheels run, the groove beside it almost black. (One light grey read as a painted line.)
        static readonly Color32 Head = new Color32(41, 42, 44, 255), Edge = new Color32(23, 22, 21, 255), Groove = new Color32(6, 6, 7, 255),
            Side = new Color32(0x4a, 0x40, 0x38, 255), Sleeper = new Color32(0x86, 0x83, 0x7c, 255);

        /// <summary>The drawn surface at <paramref name="p"/>: a street's carriageway (<paramref name="street"/>), else a junction polygon, paved
        /// area or railway bed; NaN elsewhere.</summary>
        public static float SurfaceY(RoadGraph roads, double2 p, out bool street)
        {
            var u = new Utm33(p.x, p.y);
            bool patch = roads.JunctionSurfaceAt(u, out float jy, out Surface ps);
            bool near = roads.Nearest(u, 16, RoadLayer.Ground, out var q);
            street = near && q.Distance <= q.Half - EdgeMargin + Gauge * 0.5f;
            // On a paved polygon (a junction piece, a car park, a square) the rails lie flush in it as in a street (owner 2026-12-17: a tram
            // turning through a junction's corner stood 16 cm high on sleepers there); on a bed (gravel) they stand on their sleepers.
            if (patch) { street |= RibbonMesh.RoadWinsOverBeds && ps == Surface.Asphalt; return jy; }
            // Past that, out to the shoulder's edge (a level crossing: the bed is cut away to the carriageway, the rails go on flush).
            if (near && q.Distance <= RoadConstants.FlatHalf(q.Half)) street = true;
            if (street)
            {
                float d = (float)q.Distance;
                return q.RoadY + RoadConstants.RoadLift + RoadConstants.BankHeight(q.Bank, d * q.Side, RoadConstants.FlatHalf(q.Half)) + RoadConstants.SurfaceLift(d, q.Half);
            }
            return float.NaN;
        }

        public static float SurfaceY(RoadGraph roads, double2 p) => SurfaceY(roads, p, out _);

        /// <summary>The tracks drawn: tram, railway, narrow gauge and light rail, on the ground (no bridge, no tunnel), no yards or sidings.</summary>
        public static bool Drawn(RoadWay w)
        {
            var k = w.Tag("railway");
            if (k != "tram" && k != "rail" && k != "narrow_gauge" && k != "light_rail") return false;
            var b = w.Tag("bridge"); var t = w.Tag("tunnel"); var s = w.Tag("service");
            if (b != null && b != "no" || t != null && t != "no") return false;
            return s != "yard" && s != "siding" && s != "spur" && s != "crossover";
        }

        /// <summary>A track's gauge (m): its <c>gauge</c> tag in millimetres, else by kind.</summary>
        public static float GaugeOf(RoadWay w)
        {
            if (int.TryParse(w.Tag("gauge"), out int mm) && mm >= 600 && mm <= 1700) return mm / 1000f;
            return w.Tag("railway") == "narrow_gauge" ? NarrowGauge : Gauge;
        }

        public delegate float SurfaceFn(double2 p, out bool street);

        /// <summary>
        /// The tile's tracks (metres from <paramref name="origin"/>, heights absolute), or null when none lies on a drawn surface in
        /// <paramref name="own"/>. <paramref name="metres"/>: track drawn.
        /// </summary>
        public static Mesh Build(List<RoadWay> rails, Utm33 origin, Bounds25833 own, SurfaceFn surfaceY, out float metres, Func<double2, float> ground = null, Func<double2, bool> clear = null, double? trackInTile = null, bool mouths = true, RailCurve curve = null)
        {
            metres = 0;
            if (rails == null || rails.Count == 0) return null;
            var b = new BridgeMesh.Buf();
            double2 o = new double2(origin.E, origin.N);
            // Sleepers only where the tile has little track (a line through the countryside): a station's or yard's tens of kilometres of
            // sleepers cost Oslo ~150 MB of wasm heap (measured 2026-12-11); there the bed and rails are drawn without them.
            double trackHere = trackInTile ?? 0;
            if (trackInTile == null) foreach (var w in rails)
                if (w.Nodes != null && Drawn(w))
                    for (int i = 0; i + 1 < w.Nodes.Count; i++)
                    {
                        double2 p0 = new double2(w.Nodes[i].E, w.Nodes[i].N), p1 = new double2(w.Nodes[i + 1].E, w.Nodes[i + 1].N);
                        if (RibbonMesh.Owns(own, (p0 + p1) * 0.5)) trackHere += math.distance(p0, p1);
                    }
            bool sleepers = trackHere <= SleeperMaxMetres;
            var pts = new List<double2>(); curve ??= new RailCurve(rails); var steel = new Steel();
            bool trains = false;
            // the drawn surface, and on a train's bridge its deck
            float At(double2 p, out bool street)
            {
                float y = surfaceY(p, out street); if (!trains) return y;
                float deck = RailTracks.BedTop(p, 4, out byte kind);
                if (kind == RailLines.Bridge) { street = false; return deck; }
                return kind == RailLines.Tunnel ? float.NaN : float.IsNaN(y) ? deck : y;   // at a tile's edge the next tile's bed may not be there yet: its height is known
            }
            foreach (var w in rails)
            {
                if (w.Nodes == null || w.Nodes.Count < 2) continue;
                trains = RailTracks.Carries(w);
                if (!trains && !Drawn(w)) continue;
                float gauge = GaugeOf(w);
                pts.Clear();
                var line = curve.Line(w); pts.Add(line[0]);
                for (int i = 0; i + 1 < line.Count; i++)
                {
                    int n = math.max(1, (int)math.ceil(math.distance(line[i], line[i + 1]) / Step));
                    for (int k = 1; k <= n; k++) pts.Add(math.lerp(line[i], line[i + 1], (double)k / n));
                }
                if (trains && RailTracks.HasDeck(w)) Decks(b, o, own, pts, ground, clear);
                // the stretches in this tile that lie on something drawn, each with the heights along it
                float prevY = float.NaN; bool prevStreet = false; double along = 0; steel.Begin(pts, o, gauge);
                for (int i = 0; i + 1 < pts.Count; i++)
                {
                    double2 a = pts[i], c = pts[i + 1]; double len = math.distance(a, c);
                    // Only this tile's stretches are sampled (a railway way runs on for kilometres through the neighbours' tiles).
                    if (len < 1e-3 || !RibbonMesh.Owns(own, (a + c) * 0.5)) { prevY = float.NaN; steel.Cut(); continue; }
                    bool sa = prevStreet, sc;
                    float ya = float.IsNaN(prevY) ? At(a, out sa) : prevY, yc = At(c, out sc);
                    prevY = yc; prevStreet = sc;
                    if (float.IsNaN(ya) || float.IsNaN(yc)) { steel.Cut(); continue; }
                    bool street = RibbonMesh.RoadWinsOverBeds ? sa || sc : sa && sc;   // the road wins: a step that reaches onto a street is flush on it
                    steel.Add(i, ya, yc, street);
                    // Sleepers every SleeperStep (a band read as a pale slab with a dark core). Only where a bed is drawn, i.e. in tiles under
                    // RibbonMesh.MaxLineMetresPerTile of line: Oslo S's 32 km of track, a quad per sleeper, had been a million vertices.
                    if (!street && sleepers)
                        for (double at = math.ceil(along / SleeperStep) * SleeperStep; at < along + len; at += SleeperStep) steel.Sleeper(a, c, ya, yc, (at - along) / len);
                    metres += (float)len;
                    along += len;
                }
                steel.Cut();
            }
            if (mouths) RailTracks.Mouths(b, o, own);
            return b.V.Count == 0 && steel.V.Count == 0 ? null : steel.ToMesh(b);
        }

        /// <summary>The metres of a way's track in a box (segments by their middle).</summary>
        public static double MetresIn(RoadWay w, Bounds25833 own)
        {
            double m = 0; if (w.Nodes != null) for (int i = 0; i + 1 < w.Nodes.Count; i++) { double2 p0 = new double2(w.Nodes[i].E, w.Nodes[i].N), p1 = new double2(w.Nodes[i + 1].E, w.Nodes[i + 1].N); if (RibbonMesh.Owns(own, (p0 + p1) * 0.5)) m += math.distance(p0, p1); }
            return m;
        }

        /// <summary>The decks of a train's way (its points at most <see cref="Step"/> m apart) in this tile, in pieces of about 6 m.</summary>
        static void Decks(BridgeMesh.Buf b, double2 o, Bounds25833 own, List<double2> pts, Func<double2, float> ground, Func<double2, bool> clear)
        {
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                RailTracks.BedTop((pts[i] + pts[i + 1]) * 0.5, 4, out byte kind); if (kind != RailLines.Bridge) continue;
                int e = i + 1; double len = math.distance(pts[i], pts[e]);
                while (e + 1 < pts.Count) { RailTracks.BedTop((pts[e] + pts[e + 1]) * 0.5, 4, out kind); if (kind != RailLines.Bridge) break; len += math.distance(pts[e], pts[e + 1]); e++; }
                double at = 0;
                for (int k = i; k < e;)
                {
                    int m = k; double d = 0; while (m < e && d < 6) { d += math.distance(pts[m], pts[m + 1]); m++; }
                    if (RibbonMesh.Owns(own, (pts[k] + pts[m]) * 0.5))
                        RailTracks.Deck(b, o, pts[k], pts[m], RailTracks.BedTop(pts[k], 4, out _), RailTracks.BedTop(pts[m], 4, out _), (float)at, (float)len, ground, clear);
                    at += d; k = m;
                }
                i = e - 1;
            }
        }

        /// <summary>
        /// The rails of a tile, 24 bytes a vertex. Every vertex carries its place across its own rail (m, from the rail's middle), so that Rally/Rail can keep a rail as wide as a pixel far away.
        /// </summary>
        sealed class Steel
        {
            public struct Vertex { public float3 Pos; public uint Normal; public Color32 Color; public half2 Across; }
            public readonly List<Vertex> V = new List<Vertex>(4096); readonly List<int> I = new List<int>(8192);
            /// <summary>A straight piece at most this long (m); a point is left out when the piece passes it this near, to the side and in height (m).</summary>
            const double Longest = 16, Aside = 0.01, Height = 0.008;
            List<double2> pts; double2 o; float gauge; int first = -1, last; bool flush; readonly List<float> y = new List<float>();

            public void Begin(List<double2> line, double2 origin, float width) { pts = line; o = origin; gauge = width; first = -1; }

            /// <summary>One step of the line, from point i to the next, with its heights and whether it lies in a street.</summary>
            public void Add(int i, float ya, float yc, bool street)
            {
                if (first >= 0 && (street != flush || last != i || math.abs(y[y.Count - 1] - ya) > 1e-4f)) Cut();
                if (first < 0) { first = i; flush = street; y.Clear(); y.Add(ya); }
                y.Add(yc); last = i + 1;
            }

            /// <summary>The stretch so far is made.</summary>
            public void Cut()
            {
                if (first < 0) return;
                int from = Section(first), at = first;
                while (at < last)
                {
                    int to = at + 1; while (to < last && Fits(at, to + 1)) to++;
                    int next = Section(to), n = 4;
                    for (int rail = 0; rail < 2; rail++) for (int strip = 0; strip < 2; strip++)
                    {
                        int k = rail * n + strip * 2, a = from + k, b = a + 1, c = next + k + 1, d = next + k; bool turn = rail == 0;
                        if (turn) { I.Add(a); I.Add(d); I.Add(c); I.Add(a); I.Add(c); I.Add(b); } else { I.Add(a); I.Add(b); I.Add(c); I.Add(a); I.Add(c); I.Add(d); }
                    }
                    from = next; at = to;
                }
                first = -1;
            }

            bool Fits(int a, int b)
            {
                double2 d = pts[b] - pts[a]; double len = math.length(d); if (len > Longest) return false; if (len < 1e-6) return true; d /= len; float ya = y[a - first], yb = y[b - first];
                for (int k = a + 1; k < b; k++)
                {
                    var v = pts[k] - pts[a]; double s = math.dot(v, d); if (math.abs(v.x * d.y - v.y * d.x) > Aside || math.abs(y[k - first] - math.lerp(ya, yb, (float)(s / len))) > Height) return false;
                }
                return true;
            }

            /// <summary>The two rails' cross section at a point of the line, square to it (halfway between the directions before and after, also at a tile's edge). Returns its first vertex.</summary>
            int Section(int i)
            {
                double2 into = i > 0 ? math.normalizesafe(pts[i] - pts[i - 1]) : 0, on = i + 1 < pts.Count ? math.normalizesafe(pts[i + 1] - pts[i]) : 0, t = math.normalizesafe(into + on, math.lengthsq(on) > 0.5 ? on : into);
                double wide = math.lengthsq(into) > 0.5 && math.lengthsq(on) > 0.5 ? 1 / math.max(0.8, math.dot(t, on)) : 1; double2 n = new double2(-t.y, t.x) * wide, p = pts[i] - o; int k = V.Count; float h = y[i - first];
                for (int side = -1; side <= 1; side += 2)
                {
                    double inner = side * gauge * 0.5, outer = side * (gauge * 0.5 + HeadWidth);
                    if (flush)
                    {
                        // In a street: grooved rails flush with the road (the flangeway faces the track's middle).
                        double groove = side * (gauge * 0.5 - GrooveWidth), mid = (outer + groove) * 0.5;
                        Put(p, n, outer, mid, h + Lift, 0, Edge); Put(p, n, inner, mid, h + Lift, 0, Head); Put(p, n, inner, mid, h + Lift, 0, Groove); Put(p, n, groove, mid, h + Lift, 0, Groove);
                    }
                    else
                    {
                        // On the bed: the head RailTop up, its outer side down to the sleepers.
                        double mid = (outer + inner) * 0.5;
                        Put(p, n, outer, outer, h + SleeperLift, side, Side); Put(p, n, outer, outer, h + RailTop, side, Side); Put(p, n, outer, mid, h + RailTop, 0, Edge); Put(p, n, inner, mid, h + RailTop, 0, Head);
                    }
                }
                return k;
            }

            void Put(double2 p, double2 n, double off, double mid, float h, int facing, Color32 c)
            {
                var q = p + n * off; var a = n * (off - mid);
                V.Add(new Vertex { Pos = new float3((float)q.x, h, (float)q.y), Normal = Pack(facing == 0 ? new float3(0, 1, 0) : new float3((float)n.x, 0, (float)n.y) * facing), Color = c, Across = new half2(new float2((float)a.x, (float)a.y)) });
            }

            public void Sleeper(double2 a, double2 c, float ya, float yc, double f)
            {
                double2 t = math.normalizesafe(c - a), n = new double2(-t.y, t.x), p = math.lerp(a, c, f) - o; float h = math.lerp(ya, yc, (float)f) + SleeperLift; double half = gauge * 0.5 + SleeperOut, hw = SleeperWidth * 0.5; int k = V.Count;
                foreach (var (al, ac) in new[] { (-hw, -half), (-hw, half), (hw, half), (hw, -half) })
                {
                    var q = p + t * al + n * ac; V.Add(new Vertex { Pos = new float3((float)q.x, h, (float)q.y), Normal = Pack(new float3(0, 1, 0)), Color = RailMesh.Sleeper, Across = default });
                }
                I.Add(k); I.Add(k + 1); I.Add(k + 2); I.Add(k); I.Add(k + 2); I.Add(k + 3);
            }

            static uint Pack(float3 n) { int3 v = (int3)math.round(math.normalizesafe(n) * 127f); return (uint)(v.x & 255) | (uint)(v.y & 255) << 8 | (uint)(v.z & 255) << 16; }

            /// <summary>One mesh: part 0 what stands (the house material), part 1 the rails and sleepers.</summary>
            public Mesh ToMesh(BridgeMesh.Buf stands)
            {
                int nv = stands.V.Count + V.Count, ns = stands.I.Count; var data = Mesh.AllocateWritableMeshData(1); var md = data[0];
                md.SetVertexBufferParams(nv, new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3), new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
                    new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4), new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float16, 2));
                var vb = md.GetVertexData<Vertex>(); for (int k = 0; k < stands.V.Count; k++) { var q = stands.V[k]; vb[k] = new Vertex { Pos = q.Pos, Normal = Pack(q.Normal), Color = q.Color }; }
                for (int k = 0; k < V.Count; k++) vb[stands.V.Count + k] = V[k];
                bool small = nv < 65536; md.SetIndexBufferParams(ns + I.Count, small ? IndexFormat.UInt16 : IndexFormat.UInt32);
                if (small) { var ib = md.GetIndexData<ushort>(); for (int k = 0; k < ns; k++) ib[k] = (ushort)stands.I[k]; for (int k = 0; k < I.Count; k++) ib[ns + k] = (ushort)(stands.V.Count + I[k]); }
                else { var ib = md.GetIndexData<uint>(); for (int k = 0; k < ns; k++) ib[k] = (uint)stands.I[k]; for (int k = 0; k < I.Count; k++) ib[ns + k] = (uint)(stands.V.Count + I[k]); }
                md.subMeshCount = 2; md.SetSubMesh(0, new SubMeshDescriptor(0, ns), MeshUpdateFlags.DontRecalculateBounds); md.SetSubMesh(1, new SubMeshDescriptor(ns, I.Count), MeshUpdateFlags.DontRecalculateBounds);
                var mesh = new Mesh { name = "Tracks" }; Mesh.ApplyAndDisposeWritableMeshData(data, mesh, MeshUpdateFlags.DontRecalculateBounds); mesh.RecalculateBounds(); return mesh;
            }
        }
    }
}

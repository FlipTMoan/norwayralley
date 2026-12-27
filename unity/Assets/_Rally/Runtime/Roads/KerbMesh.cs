using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Roads
{
    /// <summary>
    /// Kerbs (kantstein) along town streets (owner 2026-12-17: town and city roads get kerbs, not a gravel shoulder). A street whose style
    /// carries <see cref="RoadMarkings.KerbBit"/> (<see cref="RoadMarkings.IsTownStreet"/>, paved) gets a granite stone <see cref="RoadConstants.KerbWidth"/>
    /// wide and <see cref="RoadConstants.KerbRise"/> high on each side at the carriageway edge; the shoulder band beyond it is drawn as pavement
    /// (Rally/Road). Drawn only: the car's ground stays flush (no collider, no carve change), so a wheel over the kerb does not jolt.
    /// The kerb opens where another surface meets the street (a junction or area polygon, another road's carriageway: side roads,
    /// driveways, car parks) and is left out on bridges, in tunnels and galleries and on samples lying on another road (<see cref="RoadSample.Covered"/>).
    /// One vertex-coloured mesh per tile (the house material, as <see cref="RailMesh"/>), each tile drawing the stretches whose middle lies in its bounds.
    /// </summary>
    public static class KerbMesh
    {
        /// <summary>Kerb stones are drawn in pieces at most this long (m), so an opening at a mouth is no longer than needed.</summary>
        public const double Step = 1.0;
        /// <summary>The kerb's foot goes this far under the drawn surface, so no gap shows where the ribbon dips.</summary>
        public const float Foot = 0.05f;
        static readonly Color32 Top = new Color32(0x9a, 0x98, 0x93, 255), Face = new Color32(0x84, 0x82, 0x7e, 255);

        /// <summary>Whether a point on the kerb line is open: another drawn surface is there (<paramref name="open"/>: a junction or area polygon, another road's carriageway).</summary>
        public delegate bool OpenFn(double2 p, long way);

        /// <summary>The road graph's openings: a junction or area polygon at the point, or another way's carriageway over it.</summary>
        public static bool OpenAt(IRoadQuery roads, IJunctionSurfaces patches, double2 p, long way)
        {
            var u = new Utm33(p.x, p.y);
            if (patches != null && patches.JunctionSurfaceAt(u, out _, out _)) return true;
            // Any other way's carriageway, not only the nearest road: where the street's own line is nearer (a mouth at a slant, a way
            // overlapping it) the kerb stood on the other road (-previewKerbs, 2026-12-18: 288 m at the Oslo start).
            if (roads is RoadGraph g)
            {
                if (!g.Nearest(u, 20, RoadLayer.Ground, way, out var other)) return false;
                if (other.Distance < other.Half + RoadConstants.KerbWidth) return true;
                // Two streets' kerbs on one line (back to back at a median, or meeting along a mouth): the way with the lower id draws it
                // (-previewKerbs duplicates, 2026-12-18: 6 m at the Oslo start).
                return other.Id < way && other.Distance < other.Half + 2 * RoadConstants.KerbWidth + 0.2;
            }
            return roads != null && roads.Nearest(u, 20, RoadLayer.Ground, out var hit) && hit.Id != way && hit.Distance < hit.Half + RoadConstants.KerbWidth;
        }

        /// <summary>The tile's kerb mesh (vertices local to <paramref name="origin"/>), null without one; <paramref name="metres"/> of kerb drawn.
        /// Each side's unbroken stretch is one strip: a station at every road sample (5 m) and at each opening's ends (found on
        /// <see cref="Step"/> pieces), 6 vertices a station (top, inner and outer face), shared along the strip. The 1 m pieces as separate
        /// quads were 24 vertices a metre of street: 4.7 M vertices (114 MB) on 4 Oslo tiles in NEAR (iPhone, 2026-12-18).</summary>
        public static Mesh Build(List<RoadPolyline> lines, Utm33 origin, Bounds25833 own, OpenFn open, out float metres)
        {
            if (Legacy) return BuildPieces(lines, origin, own, open, out metres);
            (Mesh mesh, float metres) r = default;
            for (var steps = BuildSteps(lines, origin, own, open, (m, d) => r = (m, d)); steps.MoveNext();) { }
            metres = r.metres;
            return r.mesh;
        }

        /// <summary><see cref="Build"/> in steps of a few streets (48 km of kerbs in an Oslo tile were one frame of 0.8 s, 2026-12-24).</summary>
        public static System.Collections.IEnumerator BuildSteps(List<RoadPolyline> lines, Utm33 origin, Bounds25833 own, OpenFn open, System.Action<Mesh, float> done)
        {
            float metres = 0;
            if (lines == null) { done(null, 0); yield break; }
            var b = new BridgeMesh.Buf();
            var o = new double2(origin.E, origin.N);
            var run = new List<Station>(64);
            int sinceStep = 0;
            foreach (var line in lines)
            {
                if (!Kerbed(line)) continue;
                metres += Line(b, line, o, own, open, run);
                sinceStep += line.Samples.Count;
                if (sinceStep < SamplesPerStep) continue;
                sinceStep = 0;
                yield return null;
            }
            metres *= 0.5f;   // both sides counted: metres of street kerbed
            done(b.V.Count == 0 ? null : BridgeMesh.ToMesh(b, null, "Kerbs"), metres);
        }

        /// <summary>Road samples (5 m) per step of <see cref="BuildSteps"/>: about 5 ms on a desktop.</summary>
        const int SamplesPerStep = 60;

        /// <summary>Both sides of one street; the metres drawn, each side counted.</summary>
        static float Line(BridgeMesh.Buf b, RoadPolyline line, double2 o, Bounds25833 own, OpenFn open, List<Station> run)
        {
            float metres = 0;
            var s = line.Samples; float half = line.Lanes.Half, flat = RoadConstants.FlatHalf(half);
            for (int side = -1; side <= 1; side += 2)
            {
                double inner = side * half, outer = side * (half + RoadConstants.KerbWidth);
                float Y(float y, float bank, double off) => y + RoadConstants.RoadLift + RoadConstants.BankHeight(bank, (float)off, flat) + RoadConstants.SurfaceLift((float)math.abs(off), half);
                Station At(RoadSample sa, RoadSample sc, double f, double2 n)
                {
                    float y = math.lerp(sa.RoadY, sc.RoadY, (float)f), bank = math.lerp(sa.Bank, sc.Bank, (float)f);
                    return new Station { P = math.lerp(sa.P, sc.P, f) - o, N = n, Inner = Y(y, bank, inner), Outer = Y(y, bank, outer) };
                }
                run.Clear(); curWay = line.Id; curOrigin = o;
                for (int i = 0; i + 1 < s.Count; i++)
                {
                    RoadSample sa = s[i], sc = s[i + 1];
                    double2 t = sc.P - sa.P; double len = math.length(t);
                    if (Skip(sa) || Skip(sc) || len < 1e-3) { Flush(b, run, inner, outer, side); continue; }
                    t /= len; var n = new double2(-t.y, t.x);
                    int pieces = (int)math.ceil(len / Step);
                    bool Drawn(int k)
                    {
                        double2 a = math.lerp(sa.P, sc.P, k / (double)pieces), c = math.lerp(sa.P, sc.P, (k + 1) / (double)pieces);
                        return RibbonMesh.Owns(own, (a + c) * 0.5) && !Opens(open, a, c, n * (inner + outer) * 0.5, line.Id);
                    }
                    bool joined = run.Count > 0;   // the strip goes on from the last segment: one station at the sample, its normal the mean
                    bool draw = Drawn(0);
                    for (int k = 0; k < pieces; k++)
                    {
                        bool next = k + 1 < pieces && Drawn(k + 1);   // each piece is looked up once
                        if (!draw) { Flush(b, run, inner, outer, side); joined = false; draw = next; continue; }
                        if (run.Count == 0) run.Add(At(sa, sc, k / (double)pieces, n));
                        else if (k == 0 && joined) { var last = run[run.Count - 1]; last.N = math.normalizesafe(last.N + n); run[run.Count - 1] = last; }
                        // A station where the strip may break or bend: at the segment's end, or before a piece that is open.
                        bool end = k == pieces - 1;
                        if (end || !next) run.Add(At(sa, sc, (k + 1) / (double)pieces, n));
                        metres += (float)(len / pieces);
                        if (!end && !next) { Flush(b, run, inner, outer, side); joined = false; }
                        draw = next;
                    }
                }
                Flush(b, run, inner, outer, side);
            }
            return metres;
        }

        static long curWay; static double2 curOrigin;

        /// <summary>A piece is open where the kerb's middle line meets another surface at its middle or near either end (0.1 m in, so a
        /// neighbour's opening does not widen it; the middle alone let a
        /// piece's half reach onto a crossing road: 2 m at the Oslo start, -previewKerbs).</summary>
        static bool Opens(OpenFn open, double2 a, double2 c, double2 off, long way)
            => open != null && (open((a + c) * 0.5 + off, way) || open(math.lerp(a, c, 0.1) + off, way) || open(math.lerp(a, c, 0.9) + off, way));
        struct Station { public double2 P, N; public float Inner, Outer; }

        /// <summary>Surveys (-previewKerbs): when set, every strip drawn is kept here (way, side, the kerb's middle line in EPSG:25833).</summary>
        public static List<(long way, int side, List<double2> line)> Record;

        /// <summary>A station is left out where the strip without it runs within this of it, across and in height (m).</summary>
        const double ThinTolerance = 0.01;
        const int ThinReach = 12;

        /// <summary>Leaves out the stations the strip does not need: on a straight, evenly graded stretch only its ends say anything (a kerb had one every 5 m,
        /// 32 MB of vertices on seven Oslo tiles, 2026-12-27). Every one left out lies within <see cref="ThinTolerance"/> of what is drawn.</summary>
        static void Thin(List<Station> run)
        {
            if (run.Count < 3) return;
            // One pass (as RibbonMesh.Thin): the slopes, per metre along the kerb, a straight line from the last station kept may have so that all those passed lie on it.
            int kept = 1, from = 0; var a = run[0];
            double4 lo = double.NegativeInfinity, hi = double.PositiveInfinity; double s = 0;
            static double4 Of(in Station c) => new double4(c.P.x, c.P.y, c.Inner, c.Outer);
            for (int i = 1; i < run.Count; i++)
            {
                var m = run[i];
                bool needed = i == run.Count - 1 || i + 1 - from > ThinReach;
                double sm = s + math.distance(run[i - 1].P, m.P);
                if (!needed)
                {
                    var c = run[i + 1]; double sc = sm + math.distance(m.P, c.P);
                    double4 d = Of(m) - Of(a);
                    lo = math.max(lo, (d - ThinTolerance) / sm); hi = math.min(hi, (d + ThinTolerance) / sm);
                    double4 slope = (Of(c) - Of(a)) / sc;
                    // a bend under 0.6 degrees moves the outer edge by millimetres
                    needed = sm < 1e-6 || math.any(slope < lo) || math.any(slope > hi) || math.dot(a.N, m.N) < 0.99995 || math.dot(a.N, c.N) < 0.99995;
                }
                s = sm;
                if (!needed) continue;
                a = m; from = i; run[kept++] = a; s = 0;
                lo = double.NegativeInfinity; hi = double.PositiveInfinity;
            }
            run.RemoveRange(kept, run.Count - kept);
        }

        /// <summary>One side's unbroken stretch as a strip: the top, the face to the carriageway and the face to the pavement, each a pair of
        /// vertices a station, the foot <see cref="Foot"/> under the drawn surface. Clears <paramref name="run"/>.</summary>
        static void Flush(BridgeMesh.Buf b, List<Station> run, double inner, double outer, int side)
        {
            if (run.Count >= 2 && Record != null)
            {
                var ml = new List<double2>(run.Count);
                foreach (var st in run) ml.Add(st.P + curOrigin + st.N * (inner + outer) * 0.5);
                Record.Add((curWay, side, ml));
            }
            Thin(run);
            if (run.Count >= 2)
            {
                float rise = RoadConstants.KerbRise;
                float3 P(Station st, double off, float y) { var q = st.P + st.N * off; return new float3((float)q.x, y, (float)q.y); }
                // (edge A, edge B, normal of the face) per face: top, inner face (looks at the road), outer face (looks at the pavement)
                for (int face = 0; face < 3; face++)
                {
                    int k0 = b.V.Count;
                    for (int j = 0; j < run.Count; j++)
                    {
                        var st = run[j]; float topI = st.Inner + rise;
                        float3 a, c, nrm; Color32 col;
                        if (face == 0) { a = P(st, inner, topI); c = P(st, outer, topI); nrm = new float3(0, 1, 0); col = Top; }
                        else
                        {
                            double off = face == 1 ? inner : outer;
                            float foot = (face == 1 ? st.Inner : st.Outer) - Foot;
                            a = P(st, off, foot); c = P(st, off, topI);
                            float f = face == 1 ? -side : side;
                            nrm = new float3((float)(st.N.x * f), 0, (float)(st.N.y * f)); col = Face;
                        }
                        b.V.Add(new BridgeMesh.Vertex { Pos = a, Normal = nrm, Color = col });
                        b.V.Add(new BridgeMesh.Vertex { Pos = c, Normal = nrm, Color = col });
                    }
                    // Winding from the first quad (Unity: clockwise seen from the front), the same along the strip.
                    float3 q0 = b.V[k0].Pos, q1 = b.V[k0 + 2].Pos, q2 = b.V[k0 + 3].Pos;
                    bool flip = math.dot(math.cross(q1 - q0, q2 - q0), b.V[k0].Normal) < 0;
                    for (int j = 0; j + 1 < run.Count; j++)
                    {
                        int a0 = k0 + 2 * j, a1 = a0 + 1, c0 = a0 + 2, c1 = a0 + 3;
                        if (!flip) { b.I.Add(a0); b.I.Add(c0); b.I.Add(c1); b.I.Add(a0); b.I.Add(c1); b.I.Add(a1); }
                        else { b.I.Add(a0); b.I.Add(c1); b.I.Add(c0); b.I.Add(a0); b.I.Add(a1); b.I.Add(c1); }
                    }
                }
            }
            // The stone's two ends (2026-12-26: a kerb that stopped was hollow).
            if (run.Count >= 2 && RibbonMesh.CloseEnds)
                for (int e = 0; e < 2; e++)
                {
                    var st = run[e == 0 ? 0 : run.Count - 1]; float top = st.Inner + RoadConstants.KerbRise;
                    float3 P(double off, float y) { var q = st.P + st.N * off; return new float3((float)q.x, y, (float)q.y); }
                    double sign = e == 0 ? -1 : 1;
                    b.Quad(P(inner, st.Inner - Foot), P(outer, st.Outer - Foot), P(outer, top), P(inner, top), new float3((float)(st.N.y * sign), 0, (float)(-st.N.x * sign)), Face);
                }
            run.Clear();
        }

        /// <summary>The 2026-12-17 build, each 1 m piece three separate quads a side: kept for before/after surveys and renders
        /// (<c>-previewKerbsOld</c>), never used by the game.</summary>
        public static bool Legacy;

        static Mesh BuildPieces(List<RoadPolyline> lines, Utm33 origin, Bounds25833 own, OpenFn open, out float metres)
        {
            metres = 0;
            if (lines == null) return null;
            var b = new BridgeMesh.Buf();
            var o = new double2(origin.E, origin.N);
            foreach (var line in lines)
            {
                if (!Kerbed(line)) continue;
                var s = line.Samples; float half = line.Lanes.Half, flat = RoadConstants.FlatHalf(half);
                for (int i = 0; i + 1 < s.Count; i++)
                {
                    RoadSample sa = s[i], sc = s[i + 1];
                    if (Skip(sa) || Skip(sc)) continue;
                    double2 t = sc.P - sa.P; double len = math.length(t);
                    if (len < 1e-3) continue;
                    t /= len; var n = new double2(-t.y, t.x);
                    int pieces = (int)math.ceil(len / Step);
                    for (int k = 0; k < pieces; k++)
                    {
                        double f0 = k / (double)pieces, f1 = (k + 1) / (double)pieces;
                        double2 a = math.lerp(sa.P, sc.P, f0), c = math.lerp(sa.P, sc.P, f1);
                        if (!RibbonMesh.Owns(own, (a + c) * 0.5)) continue;
                        float ya = math.lerp(sa.RoadY, sc.RoadY, (float)f0), yc = math.lerp(sa.RoadY, sc.RoadY, (float)f1);
                        float ba = math.lerp(sa.Bank, sc.Bank, (float)f0), bc = math.lerp(sa.Bank, sc.Bank, (float)f1);
                        for (int side = -1; side <= 1; side += 2)
                        {
                            double inner = side * half, outer = side * (half + RoadConstants.KerbWidth);
                            if (open != null && open((a + c) * 0.5 + n * (inner + outer) * 0.5, line.Id)) continue;
                            float Y(float y, float bank, double off) => y + RoadConstants.RoadLift + RoadConstants.BankHeight(bank, (float)off, flat) + RoadConstants.SurfaceLift((float)math.abs(off), half);
                            float yai = Y(ya, ba, inner), yci = Y(yc, bc, inner), yao = Y(ya, ba, outer), yco = Y(yc, bc, outer);
                            float rise = RoadConstants.KerbRise;
                            float topA = yai + rise, topC = yci + rise;
                            double2 la = a - o, lc = c - o;
                            Strip(b, la, lc, n, inner, outer, topA, topC);
                            Wall(b, la, lc, n, inner, yai - Foot, yci - Foot, topA, topC, -side);
                            Wall(b, la, lc, n, outer, yao - Foot, yco - Foot, topA, topC, side);
                            metres += (float)(len / pieces);
                        }
                    }
                }
            }
            metres *= 0.5f;   // both sides counted: metres of street kerbed
            return b.V.Count == 0 ? null : BridgeMesh.ToMesh(b, null, "Kerbs");
        }

        /// <summary>A run drawn with kerbs: a paved town street (<see cref="RoadMarkings.KerbBit"/>).</summary>
        public static bool Kerbed(RoadPolyline line) => line != null && line.Paved && (line.Style & RoadMarkings.KerbBit) != 0 && line.Samples != null && line.Samples.Count >= 2;

        static bool Skip(RoadSample s) => s.Bridge || s.Tunnel || s.Gallery || s.Covered;

        static void Strip(BridgeMesh.Buf b, double2 a, double2 c, double2 n, double from, double to, float ya, float yc)
        {
            float3 P(double2 p, double off, float y) { var q = p + n * off; return new float3((float)q.x, y, (float)q.y); }
            b.Quad(P(a, from, ya), P(c, from, yc), P(c, to, yc), P(a, to, ya), new float3(0, 1, 0), Top);
        }

        static void Wall(BridgeMesh.Buf b, double2 a, double2 c, double2 n, double off, float ya0, float yc0, float ya1, float yc1, int facing)
        {
            var qa = a + n * off; var qc = c + n * off;
            b.Quad(new float3((float)qa.x, ya0, (float)qa.y), new float3((float)qc.x, yc0, (float)qc.y), new float3((float)qc.x, yc1, (float)qc.y),
                new float3((float)qa.x, ya1, (float)qa.y), new float3((float)(n.x * facing), 0, (float)(n.y * facing)), Face);
        }
    }
}

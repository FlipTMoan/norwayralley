using System.Collections.Generic;
using Clipper2Lib;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>
    /// The meshes of one sports area (World/Sports, tasks/plan_20261217_sports_areas.md), local to <c>origin</c> (x east, z north, metres):
    /// <see cref="Ground"/> the playing surface as a grid patch for Rally/Sports (laid on the drawn ground in its vertex shader), the roads
    /// and the smaller sports areas on top of it cut out; <see cref="PropsBuilder"/> boards, floodlight masts and stands for Rally/Props.
    /// </summary>
    public static class SportsMesh
    {
        const double Cm = 100.0;

        /// <summary>What a ground build drew: vertices, triangles, the drawn area and the area the road cut took (m²).</summary>
        public struct GroundStats { public int Vertices, Triangles, FailedCells; public double Drawn, Outline, Cut, Meshed; }

        /// <summary>The playing surface (outer ring minus holes; a track line as a band of its width) in local centimetres, before any cut.</summary>
        public static Paths64 Outline(SportArea a, Utm33 origin)
        {
            var outer = PathOf(a.Outer, origin);
            if (a.Line)
            {
                float half = (a.Width > 0 ? a.Width : a.Lanes > 0 ? a.Lanes * SportsRules.LaneM + 0.3f : SportsRules.TrackLineWidth) / 2f;
                return Clipper.InflatePaths(new Paths64 { outer }, half * Cm, JoinType.Round, EndType.Joined, 2.0, 5.0);
            }
            var paths = new Paths64 { outer };
            foreach (var h in a.Holes) paths.Add(PathOf(h, origin));
            return Clipper.Union(paths, FillRule.EvenOdd);
        }

        public static Path64 PathOf(IReadOnlyList<Utm33> ring, Utm33 origin)
        {
            var p = new Path64(ring.Count);
            foreach (var q in ring) p.Add(new Point64(math.round((q.E - origin.E) * Cm), math.round((q.N - origin.N) * Cm)));
            if (p.Count > 1 && p[0] == p[p.Count - 1]) p.RemoveAt(p.Count - 1);
            return p;
        }

        /// <summary>A road's flat band (centre line A→B in local metres, half width) as a capsule in local centimetres.</summary>
        public static Path64 Capsule(float2 a, float2 b, float half)
        {
            const int Arc = 6;
            var d = b - a; float len = math.length(d);
            var ax = len > 1e-4f ? d / len : new float2(1, 0);
            var n = new float2(-ax.y, ax.x);
            var p = new Path64(2 * Arc + 2);
            for (int k = 0; k <= Arc; k++) { float t = math.PI * k / Arc; var v = b + (-n * math.cos(t) + ax * math.sin(t)) * half; p.Add(new Point64(math.round(v.x * Cm), math.round(v.y * Cm))); }
            for (int k = 0; k <= Arc; k++) { float t = math.PI * k / Arc; var v = a + (n * math.cos(t) - ax * math.sin(t)) * half; p.Add(new Point64(math.round(v.x * Cm), math.round(v.y * Cm))); }
            return p;
        }

        /// <summary>Whether a path (local cm) comes within a metre of the frame's rectangle, its centre at <paramref name="centre"/> (local m): by its box along the frame's axes.</summary>
        public static bool Reaches(Path64 path, in SportFrame f, float2 centre)
        {
            float2 lo = float.PositiveInfinity, hi = float.NegativeInfinity;
            foreach (var q in path) { var d = new float2((float)(q.X / Cm), (float)(q.Y / Cm)) - centre; var p = new float2(math.dot(d, f.Axis), math.dot(d, f.Side)); lo = math.min(lo, p); hi = math.max(hi, p); }
            var half = new float2(f.HalfL, f.HalfW) + 1f;
            return math.all(hi >= -half) && math.all(lo <= half);
        }

        /// <summary>
        /// The ground mesh: <paramref name="outline"/> minus <paramref name="cuts"/> (roads, smaller areas; local cm, any overlap), on a grid
        /// of <paramref name="step"/> m cells (whole cells as quads, the edge cells clipped and triangulated), every vertex carrying the frame
        /// (UV0: u, v, half length, half width) and the look (UV1: summer marking, surface, winter marking, lanes). Null when nothing is left.
        /// <paramref name="drawn"/> (optional) receives the drawn polygons (local cm) for the survey.
        /// </summary>
        public static Mesh Ground(Paths64 outline, Paths64 cuts, in SportFrame f, Utm33 origin, SportLook look, int lanes, float step, out GroundStats stats, Paths64 drawn = null)
        {
            stats = default;
            stats.Outline = math.abs(Clipper.Area(outline)) / (Cm * Cm);
            // Only the cuts that reach the area: joining all 956 road pieces round a pitch in Hamar (60.79, 11.03) was the 387 ms its ground took in one frame in the browser (31 Dec 2026).
            if (cuts != null) { var at = (float2)(f.Centre - new double2(origin.E, origin.N)); var near = new Paths64(); foreach (var cut in cuts) if (Reaches(cut, f, at)) near.Add(cut); cuts = near; }
            var shape = cuts != null && cuts.Count > 0 ? Clipper.Difference(outline, Clipper.Union(cuts, FillRule.NonZero), FillRule.NonZero) : outline;
            double area = math.abs(Clipper.Area(shape)) / (Cm * Cm);
            stats.Cut = stats.Outline - area;
            if (area < 1.0) return null;
            drawn?.AddRange(shape);
            var b = Clipper.GetBounds(shape);
            long s = (long)math.round(step * Cm);
            long x0 = FloorTo(b.left, s), y0 = FloorTo(b.top, s);
            var verts = new List<Vector3>(); var uv0 = new List<Vector4>(); var tris = new List<int>();
            var index = new Dictionary<(long, long), int>();
            var frameOrigin = (float2)(f.Centre - new double2(origin.E, origin.N));
            var look4 = new Vector4((float)look.Summer, (float)look.Surface, (float)look.Winter, lanes);
            var fr = f;   // an in parameter cannot be read in a local function
            double meshed = 0;
            int V(long x, long y)
            {
                if (index.TryGetValue((x, y), out int k)) return k;
                k = verts.Count; index[(x, y)] = k;
                var p = new float2((float)(x / Cm), (float)(y / Cm));
                var d = p - frameOrigin;
                verts.Add(new Vector3(p.x, 0, p.y));
                uv0.Add(new Vector4(math.dot(d, fr.Axis), math.dot(d, fr.Side), fr.HalfL, fr.HalfW));
                return k;
            }
            void Tri(long ax, long ay, long bx, long by, long cx, long cy)
            {
                // Unity's front face is clockwise seen from above: a negative signed area in (east, north)
                double cr = (double)(bx - ax) * (cy - ay) - (double)(by - ay) * (cx - ax);
                if (math.abs(cr) < 1.0) return;
                meshed += math.abs(cr) / 2;
                int ia = V(ax, ay), ib = V(bx, by), ic = V(cx, cy);
                if (cr > 0) { tris.Add(ia); tris.Add(ic); tris.Add(ib); } else { tris.Add(ia); tris.Add(ib); tris.Add(ic); }
            }
            double full = (double)s * s;
            int failed = 0;
            for (long y = y0; y < b.bottom; y += s)
                for (long x = x0; x < b.right; x += s)
                {
                    var cell = Clipper.RectClip(new Rect64(x, y, x + s, y + s), shape);
                    if (cell.Count == 0) continue;
                    double a = math.abs(Clipper.Area(cell));
                    if (a < 1.0) continue;
                    if (a >= full * 0.9999)
                    {
                        Tri(x, y, x + s, y, x + s, y + s); Tri(x, y, x + s, y + s, x, y + s);
                        continue;
                    }
                    if (Clipper.Triangulate(cell, out var pieces) != TriangulateResult.success) { failed++; continue; }
                    foreach (var t in pieces) if (t.Count == 3) Tri(t[0].X, t[0].Y, t[1].X, t[1].Y, t[2].X, t[2].Y);
                }
            if (tris.Count == 0) return null;
            var mesh = new Mesh { name = "SportsGround", indexFormat = verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uv0);
            var look1 = new List<Vector4>(verts.Count);
            for (int i = 0; i < verts.Count; i++) look1.Add(look4);
            mesh.SetUVs(1, look1);
            mesh.SetTriangles(tris, 0, false);
            var c = new Vector3((float)((b.left + b.right) / 2 / Cm), 0, (float)((b.top + b.bottom) / 2 / Cm));
            mesh.bounds = new Bounds(c, new Vector3((float)(b.Width / Cm) + 2, 6000f, (float)(b.Height / Cm) + 2));   // y: the shader puts it on the ground
            stats.Vertices = verts.Count; stats.Triangles = tris.Count / 3; stats.Drawn = area; stats.Meshed = meshed / (Cm * Cm); stats.FailedCells = failed;
            return mesh;
        }

        /// <summary>
        /// <see cref="Ground"/> without Clipper2 types for callers that do not reference it (tests): the roads as (A, B, half width) in local
        /// metres; the outline's area (m²) in <paramref name="outlineM2"/>.
        /// </summary>
        public static Mesh GroundFor(SportArea a, Utm33 origin, IReadOnlyList<(float2 a, float2 b, float half)> roads, in SportFrame f, SportLook look, int lanes, float step, out GroundStats stats)
        {
            var cuts = new Paths64();
            if (roads != null) foreach (var r in roads) cuts.Add(Capsule(r.a, r.b, r.half));
            return Ground(Outline(a, origin), cuts, f, origin, look, lanes, step, out stats);
        }

        /// <summary>The area (m²) of <see cref="Outline"/> (a track line: its band).</summary>
        public static double OutlineArea(SportArea a, Utm33 origin) => math.abs(Clipper.Area(Outline(a, origin))) / (Cm * Cm);

        /// <summary>Whether a point (EPSG:25833) lies on the drawn polygons <paramref name="drawn"/> (local cm to <paramref name="origin"/>).</summary>
        public static bool DrawnContains(Paths64 drawn, Utm33 origin, double2 p)
        {
            var pt = new Point64(math.round((p.x - origin.E) * Cm), math.round((p.y - origin.N) * Cm));
            int inside = 0;
            foreach (var path in drawn) if (Clipper.PointInPolygon(pt, path) != PointInPolygonResult.IsOutside) inside += Clipper.IsPositive(path) ? 1 : -1;
            return inside > 0;
        }

        /// <summary>The box (EPSG:25833: min E, min N, max E, max N) of the drawn polygons.</summary>
        public static double4 DrawnBox(Paths64 drawn, Utm33 origin)
        {
            var b = Clipper.GetBounds(drawn);
            return new double4(origin.E + b.left / Cm, origin.N + b.top / Cm, origin.E + b.right / Cm, origin.N + b.bottom / Cm);
        }

        static long FloorTo(long v, long s) => (long)math.floor(v / (double)s) * s;

        /// <summary>
        /// Boxes for Rally/Props: positions are local xz and height over the ground, every vertex rooted at its piece's base (UV0.xy) so a
        /// piece stands level on the ground there; colour alpha = how much snow its top takes; UV0.z = fade rank.
        /// </summary>
        public sealed class PropsBuilder
        {
            readonly List<Vector3> pos = new List<Vector3>(), nrm = new List<Vector3>();
            readonly List<Color32> col = new List<Color32>();
            readonly List<Vector4> root = new List<Vector4>();
            readonly List<int> tri = new List<int>();
            public int Pieces { get; private set; }
            public int Count => pos.Count;

            /// <summary>A box centred on <paramref name="c"/> (local xz), long side along <paramref name="axis"/>, from y0 to y1 over the ground at <paramref name="rootAt"/>.</summary>
            public void Box(float2 c, float2 axis, float halfL, float halfW, float y0, float y1, Color32 colour, float2 rootAt, float rank)
            {
                var side = new float2(-axis.y, axis.x);
                var r = new Vector4(rootAt.x, rootAt.y, rank, 0);
                Vector3 P(float u, float v, float y) { var q = c + axis * u + side * v; return new Vector3(q.x, y, q.y); }
                var ax3 = new Vector3(axis.x, 0, axis.y); var sd3 = new Vector3(side.x, 0, side.y);
                void Quad(Vector3 a, Vector3 b, Vector3 cc, Vector3 d, Vector3 n)
                {
                    int k = pos.Count;
                    pos.Add(a); pos.Add(b); pos.Add(cc); pos.Add(d);
                    for (int i = 0; i < 4; i++) { nrm.Add(n); col.Add(colour); root.Add(r); }
                    // wound so that n faces out: Unity's front face is clockwise seen from outside, its cross(b - a, c - a) towards the viewer
                    var cr = Vector3.Cross(b - a, cc - a);
                    if (Vector3.Dot(cr, n) > 0) { tri.Add(k); tri.Add(k + 1); tri.Add(k + 2); tri.Add(k); tri.Add(k + 2); tri.Add(k + 3); }
                    else { tri.Add(k); tri.Add(k + 2); tri.Add(k + 1); tri.Add(k); tri.Add(k + 3); tri.Add(k + 2); }
                }
                float l = halfL, w = halfW;
                Quad(P(-l, -w, y1), P(l, -w, y1), P(l, w, y1), P(-l, w, y1), Vector3.up);
                Quad(P(-l, -w, y0), P(l, -w, y0), P(l, -w, y1), P(-l, -w, y1), -sd3);
                Quad(P(l, w, y0), P(-l, w, y0), P(-l, w, y1), P(l, w, y1), sd3);
                Quad(P(l, -w, y0), P(l, w, y0), P(l, w, y1), P(l, -w, y1), ax3);
                Quad(P(-l, w, y0), P(-l, -w, y0), P(-l, -w, y1), P(-l, w, y1), -ax3);
                Pieces++;
            }

            public Mesh Build(string name)
            {
                if (pos.Count == 0) return null;
                var m = new Mesh { name = name, indexFormat = pos.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(pos); m.SetNormals(nrm); m.SetColors(col); m.SetUVs(0, root);
                m.SetTriangles(tri, 0, false);
                m.RecalculateBounds();
                var bb = m.bounds; bb.Expand(new Vector3(2, 6000, 2)); m.bounds = bb;   // the shader puts each piece on the ground
                return m;
            }
        }

        static readonly Color32 BoardWhite = new Color32(232, 232, 228, 60), BoardBlue = new Color32(30, 60, 140, 60), KickYellow = new Color32(220, 180, 30, 0),
            Galvanised = new Color32(150, 155, 160, 40), LampHead = new Color32(70, 72, 76, 120), Concrete = new Color32(140, 138, 132, 255),
            SeatBlue = new Color32(40, 70, 130, 255), Roof = new Color32(90, 92, 96, 255);

        /// <summary>Boards along an outline (local metres), each edge piece rooted at its middle; edges <paramref name="keep"/> refuses are left open.</summary>
        public static void Boards(PropsBuilder pb, IReadOnlyList<float2> ring, float height, System.Func<float2, bool> keep)
        {
            bool bandy = height < 0.5f;
            for (int i = 0; i < ring.Count; i++)
            {
                var a = ring[i]; var b = ring[(i + 1) % ring.Count];
                float len = math.length(b - a);
                if (len < 0.3f) continue;
                var ax = (b - a) / len;
                // pieces of at most 4 m, so each stands level on the ground under its middle
                int n = (int)math.ceil(len / 4f);
                for (int k = 0; k < n; k++)
                {
                    var p0 = a + ax * (len * k / n); var p1 = a + ax * (len * (k + 1) / n);
                    var mid = (p0 + p1) / 2;
                    if (!keep(mid)) continue;
                    float hl = math.length(p1 - p0) / 2 + 0.03f;
                    if (bandy) pb.Box(mid, ax, hl, 0.03f, -0.1f, height, BoardBlue, mid, 0.6f);
                    else
                    {
                        pb.Box(mid, ax, hl, 0.04f, -0.1f, 0.15f, KickYellow, mid, 0.6f);
                        pb.Box(mid, ax, hl, 0.04f, 0.15f, height, BoardWhite, mid, 0.6f);
                    }
                }
            }
        }

        /// <summary>A floodlight mast (local metres) of <paramref name="height"/>, its lamp head turned towards <paramref name="facing"/>.</summary>
        public static void Mast(PropsBuilder pb, float2 at, float height, float2 facing)
        {
            var f = math.lengthsq(facing - at) > 1e-4f ? math.normalize(facing - at) : new float2(0, 1);
            var side = new float2(-f.y, f.x);
            pb.Box(at, f, 0.22f, 0.22f, -0.5f, height, Galvanised, at, 0.15f);
            float w = math.clamp(height * 0.12f, 1.2f, 3.5f);
            pb.Box(at + f * 0.4f, side, w, 0.25f, height - 1.4f, height + 0.2f, LampHead, at, 0.15f);
        }

        /// <summary>A simple stepped stand (local metres): tiers rising away from the pitch, a back wall and a roof, rooted at its centre.</summary>
        public static void Stand(PropsBuilder pb, float2 centre, float2 outward, float halfLen, float depth)
        {
            var along = new float2(outward.y, -outward.x);
            const int Tiers = 6;
            float tread = depth / (Tiers + 1), rise = 0.45f;
            for (int k = 0; k < Tiers; k++)
            {
                var c = centre + outward * (-depth / 2 + tread * (k + 0.5f));
                float top = 0.3f + rise * (k + 1);
                pb.Box(c, along, halfLen, tread / 2, -1f, top, Concrete, centre, 0.2f);
                pb.Box(c - outward * (tread * 0.2f), along, halfLen - 0.3f, tread * 0.18f, top, top + 0.42f, SeatBlue, centre, 0.2f);
            }
            float back = 0.3f + rise * Tiers;
            var bc = centre + outward * (depth / 2 - tread / 2);
            pb.Box(bc, along, halfLen, tread / 2, -1f, back + 3.2f, Concrete, centre, 0.2f);
            pb.Box(centre + outward * (depth * 0.15f), along, halfLen + 0.5f, depth * 0.38f, back + 3.2f, back + 3.45f, Roof, centre, 0.2f);
        }
    }
}

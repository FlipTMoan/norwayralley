using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Roads
{
    /// <summary>
    /// The tracks the timetable's trains run on, as they are drawn (tasks/plan_20261226_trains.md). OSM's railways are drawn with the roads (<see cref="RailMesh"/>,
    /// RibbonMesh.LineAreasOf); a track <see cref="RailLines"/> knows also gets that table's even height instead of the smoothed ground, a deck over its bridges, a mouth at its
    /// tunnels, and is drawn where others are left out: a platform's siding, a city centre's dense tile. Without a table (<see cref="Lines"/> null) nothing changes.
    /// </summary>
    public static class RailTracks
    {
        static RailLines lines; static readonly Dictionary<long, bool> carries = new Dictionary<long, bool>(LongKeys.Comparer);
        /// <summary>The table in use; set once when the game's world is made.</summary>
        public static RailLines Lines { get => lines; set { lines = RailLines.InUse = value; carries.Clear(); onGround.Clear(); behind = null; } }
        static readonly Dictionary<long, List<List<double2>>> onGround = new Dictionary<long, List<List<double2>>>(LongKeys.Comparer);

        /// <summary>The bed's drawn top over the table's height (as every paved area and strip over its ground).</summary>
        public static float Top => RoadConstants.RoadLift + RoadConstants.SurfaceLift(0, 1);

        /// <summary>Trains of the timetable run on this way.</summary>
        public static bool Carries(RoadWay w)
        {
            if (lines == null || w.Nodes == null || w.Tag("railway") != "rail") return false;
            if (!carries.TryGetValue(w.Id, out bool c)) carries[w.Id] = c = lines.Carries(w.Nodes);
            return c;
        }

        /// <summary>The track bed's drawn height (its top) near a point, and what carries it there; NaN without a train's track within <paramref name="reach"/> m.</summary>
        public static float BedTop(double2 p, double reach, out byte kind)
        {
            kind = RailLines.Ground;
            if (lines == null || !lines.Nearest(p, default, reach, out int link, out float s, out _)) return float.NaN;
            kind = lines.KindAt(link, s);
            return lines.Height(link, s) + Top;
        }

        /// <summary>
        /// A train's track in a box, for its bed: the bed's top at any point beside it is the height of the track's own middle there, so the bed is level across. (The nearest track to a
        /// bed's edge may be the one next to it, a hand higher: at Vinstra, 2026-12-26, one rail lay under a tilted bed.) A road pulls it to its own height only where the track crosses it:
        /// one that runs beside the railway, metres lower, does not (Flåm, 2026-12-26: 4 m).
        /// </summary>
        public sealed class Bed
        {
            readonly List<(double2 a, double2 d)> near = new List<(double2, double2)>(); readonly List<double2> crossings = new List<double2>();
            /// <summary>A road's pull reaches this far (m) from a level crossing.</summary>
            public const double CrossingReach = 40;

            public Bed(List<double2> line, double2 lo, double2 hi)
            {
                for (int i = 0; i + 1 < line.Count; i++) { double2 a = line[i], b = line[i + 1]; if (math.all(math.max(a, b) > lo - 12) && math.all(math.min(a, b) < hi + 12)) near.Add((a, b - a)); }
                if (lines != null) foreach (var c in lines.SiteAt) if (math.all(c > lo - 60) && math.all(c < hi + 60)) crossings.Add(c);
            }

            public float Top(double2 p)
            {
                double best = double.MaxValue; double2 at = p, dir = default;
                foreach (var (a, d) in near) { double l2 = math.lengthsq(d); if (l2 < 1e-9) continue; var q = a + d * math.saturate(math.dot(p - a, d) / l2); double o = math.distancesq(p, q); if (o < best) { best = o; at = q; dir = d / math.sqrt(l2); } }
                return lines != null && lines.Nearest(at, dir, 2.5, out int link, out float s, out _) ? lines.Height(link, s) + RailTracks.Top : float.NaN;
            }

            public bool AtCrossing(double2 p) { foreach (var c in crossings) if (math.distancesq(p, c) < CrossingReach * CrossingReach) return true; return false; }
        }

        /// <summary>The point of the drawn tracks beside a point of the table's line (they lie within <see cref="RailLines.Near"/> m); false: none there.</summary>
        public static bool Snap(List<RoadWay> rails, double2 p, double2 dir, out double2 on)
        {
            double best = RailLines.Near; on = p; var curve = RailCurve.Of(rails);
            foreach (var w in rails)
            {
                if (!Carries(w)) continue;
                var l = curve.Line(w);   // the drawn, round line
                for (int i = 0; i + 1 < l.Count; i++)
                {
                    double2 a = l[i], d = l[i + 1] - a; double l2 = math.lengthsq(d); if (l2 < 1e-9) continue;
                    double t = math.saturate(math.dot(p - a, d) / l2); var q = a + d * t; double o = math.distance(p, q);
                    if (o < best && math.abs(math.dot(d, dir)) > 0.94 * math.sqrt(l2)) { best = o; on = q; }
                }
            }
            return best < RailLines.Near;
        }

        /// <summary>A way's points at most <paramref name="step"/> m apart.</summary>
        public static List<double2> Fine(RoadWay w, double step)
        {
            var l = new List<double2> { new double2(w.Nodes[0].E, w.Nodes[0].N) };
            for (int i = 0; i + 1 < w.Nodes.Count; i++)
            {
                double2 a = new double2(w.Nodes[i].E, w.Nodes[i].N), b = new double2(w.Nodes[i + 1].E, w.Nodes[i + 1].N);
                int n = math.max(1, (int)math.ceil(math.distance(a, b) / step));
                for (int k = 1; k <= n; k++) l.Add(math.lerp(a, b, (double)k / n));
            }
            return l;
        }

        /// <summary>The stretches of a train's way that lie on the ground: where the table has no bridge and no tunnel (a line built after the ground model runs under or over it).</summary>
        public static List<List<double2>> OnGround(RoadWay w)
        {
            if (onGround.TryGetValue(w.Id, out var known)) return known;   // (asked for the bed, the trees and the verges of every tile the way runs through)
            if (onGround.Count > 1500) onGround.Clear();
            var parts = new List<List<double2>>(); List<double2> now = null; double2 was = default; bool cut = false;
            var pts = Fine(w, 4);
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                BedTop((pts[i] + pts[i + 1]) * 0.5, 4, out byte kind);
                if (kind != RailLines.Ground) { cut = true; now = null; continue; }
                if (now == null) { now = new List<double2> { pts[i] }; parts.Add(now); }
                now.Add(pts[i + 1]); was = pts[i + 1];
            }
            if (!cut) { parts.Clear(); var all = new List<double2>(w.Nodes.Count); foreach (var n in w.Nodes) all.Add(new double2(n.E, n.N)); parts.Add(all); }
            return onGround[w.Id] = parts;
        }

        /// <summary>Some of the way lies on a bridge (by its tag, or where the table has one).</summary>
        public static bool HasDeck(RoadWay w)
        {
            var b = w.Tag("bridge"); if (b != null && b != "no") return true;
            var t = w.Tag("tunnel"); if (t != null && t != "no") return false;
            var parts = OnGround(w); return parts.Count != 1 || parts[0].Count != w.Nodes.Count;   // (whole: its own points)
        }

        // ---- bridges ------------------------------------------------------------------------------------------------------------------

        /// <summary>Half the deck (m), its thickness on a short bridge and on a long one, its edge beam over the ballast, a pier's half size, the metres between piers.</summary>
        public const float DeckHalf = 2.35f, DeckThick = 0.9f, DeckThickLong = 1.7f, Beam = 0.45f, PierHalf = 0.8f, PierStep = 24f;
        static readonly Color32 Concrete = new Color32(0x9a, 0x97, 0x8f, 255), Dark = new Color32(0x6a, 0x68, 0x63, 255), Ballast = new Color32(0x77, 0x72, 0x6b, 255), Steel = new Color32(0x5c, 0x63, 0x62, 255),
            Mouth = new Color32(0x03, 0x03, 0x04, 255);

        /// <summary>
        /// The piece of a deck from a to c (heights: the ballast's top), <paramref name="along"/> metres into its bridge, <paramref name="of"/> m long. A pier every
        /// <see cref="PierStep"/> m down to the ground where <paramref name="clear"/> has nothing against it.
        /// </summary>
        internal static void Deck(BridgeMesh.Buf b, double2 origin, double2 a, double2 c, float ya, float yc, float along, float of, Func<double2, float> ground, Func<double2, bool> clear)
        {
            double2 t = math.normalizesafe(c - a), n = new double2(-t.y, t.x);
            float thick = of > 45f ? DeckThickLong : DeckThick, len = (float)math.distance(a, c);
            float3 P(double2 p, double off, float y) { var q = p - origin + n * off; return new float3((float)q.x, y, (float)q.y); }
            var up = new float3(0, 1, 0); var side = new float3((float)n.x, 0, (float)n.y); var body = of > 45f ? Steel : Concrete;
            b.Quad(P(a, -DeckHalf, ya), P(c, -DeckHalf, yc), P(c, DeckHalf, yc), P(a, DeckHalf, ya), up, Ballast);
            b.Quad(P(a, -DeckHalf, ya - thick), P(c, -DeckHalf, yc - thick), P(c, DeckHalf, yc - thick), P(a, DeckHalf, ya - thick), -up, Dark);
            for (int s = -1; s <= 1; s += 2)
            {
                double o = s * DeckHalf, i = s * (DeckHalf - 0.25);
                b.Quad(P(a, o, ya - thick), P(c, o, yc - thick), P(c, o, yc + Beam), P(a, o, ya + Beam), side * s, body);
                b.Quad(P(a, i, ya), P(c, i, yc), P(c, i, yc + Beam), P(a, i, ya + Beam), -side * s, Concrete);
                b.Quad(P(a, i, ya + Beam), P(c, i, yc + Beam), P(c, o, yc + Beam), P(a, o, ya + Beam), up, Concrete);
            }
            // piers: evenly between the ends (none on a bridge of one span)
            int spans = (int)math.round(of / PierStep); if (spans < 2 || ground == null) return;
            float step = of / spans; int k = (int)math.ceil(along / step - 1e-4f);
            if (k < 1 || k >= spans || k * step >= along + len) return;
            float f = (k * step - along) / math.max(0.01f, len); var at = math.lerp(a, c, f); float top = math.lerp(ya, yc, f) - thick, foot = ground(at);
            if (float.IsNaN(foot) || top - foot < 1.5f || clear != null && !clear(at)) return;
            var m = at - origin; float h = (top - foot + 1.5f) * 0.5f;
            b.Box(new float3((float)m.x, top - h, (float)m.y), new float2((float)t.x, (float)t.y), PierHalf, 1.5f, h, Concrete, Dark);
        }

        // ---- tunnel mouths ------------------------------------------------------------------------------------------------------------

        /// <summary>A tunnel's end: the middle of the track there, the way out of the hill, the bed's top.</summary>
        public struct Portal { public double2 At, Out; public float Y; }

        /// <summary>The tunnel ends of the trains' tracks in a box.</summary>
        public static List<Portal> Portals(double2 lo, double2 hi)
        {
            var l = new List<Portal>(); if (lines == null) return l;
            for (int i = 0; i < lines.Links.Length; i++)
            {
                ref var k = ref lines.Links[i];
                if (k.Hi.x < lo.x || k.Lo.x > hi.x || k.Hi.y < lo.y || k.Lo.y > hi.y) continue;
                for (int s = k.Span0; s < k.Span0 + k.Spans; s++)
                {
                    var sp = lines.Spans[s]; if (sp.Kind != RailLines.Tunnel) continue;
                    for (int e = 0; e < 2; e++)
                    {
                        float at = e == 0 ? sp.From : sp.To;
                        if (e == 0 ? at < 1.5f && GoesOn(i * 2) : at > k.Length - 1.5f && GoesOn(i * 2 + 1)) continue;   // the tunnel goes on in the next link
                        var p = lines.At(i, at, out var d);
                        if (p.x < lo.x || p.x >= hi.x || p.y < lo.y || p.y >= hi.y) continue;
                        l.Add(new Portal { At = p, Out = e == 0 ? -d : d, Y = lines.Height(i, at) + Top });
                    }
                }
            }
            return l;
        }

        /// <summary>So far (m) into the hill a railway tunnel holds the ground over it: past that no bed's cut reaches.</summary>
        const float HoldRun = 40;
        /// <summary>A/B switch for previews: false cuts the ground behind railway tunnels' mouths as before 2027-01-01.</summary>
        public static bool HoldHills = true;
        static List<(double2 a, double2 b, float ya, float yb)> behind;   // the tracks' first HoldRun metres in every tunnel, made when first asked for

        /// <summary>
        /// The tunnels' claims on the ground behind their mouths, as a road tunnel's (<see cref="CarveSegment.TunnelOnly"/>): without them the bed's cut went round its end and dug a crater into the hill
        /// over and beside the mouth (Hovedbanen, 59.90873, 10.79450 and 59.90640, 10.79472: 10 m deep; 1 January 2027).
        /// </summary>
        public static void Claims(Bounds25833 box, Utm33 origin, List<CarveSegment> output)
        {
            if (lines == null || !HoldHills) return;
            if (behind == null)
            {
                behind = new List<(double2, double2, float, float)>();
                for (int i = 0; i < lines.Links.Length; i++)
                    for (int s = lines.Links[i].Span0; s < lines.Links[i].Span0 + lines.Links[i].Spans; s++)
                    {
                        var sp = lines.Spans[s]; if (sp.Kind != RailLines.Tunnel) continue;
                        for (int e = 0; e < 2; e++)
                        {
                            float at = e == 0 ? sp.From : sp.To, run = math.min(HoldRun, sp.To - sp.From) * (e == 0 ? 1 : -1);
                            if (e == 0 ? at < 1.5f && GoesOn(i * 2) : at > lines.Links[i].Length - 1.5f && GoesOn(i * 2 + 1)) continue;
                            for (int k = 0; k < 4; k++) { float from = at + run * k / 4, to = at + run * (k + 1) / 4; behind.Add((lines.At(i, from, out _), lines.At(i, to, out _), lines.Height(i, from) + Top, lines.Height(i, to) + Top)); }
                        }
                    }
            }
            const float half = MouthHalf + MouthWall; double reach = half + RoadConstants.MaxEarthwork; var o = new double2(origin.E, origin.N);
            foreach (var (a, b, ya, yb) in behind)
            {
                double2 lo = math.min(a, b) - reach, hi = math.max(a, b) + reach; if (hi.x < box.MinE || lo.x > box.MaxE || hi.y < box.MinN || lo.y > box.MaxN || math.distancesq(a, b) < 0.01) continue;
                output.Add(new CarveSegment { A = (float2)(a - o), B = (float2)(b - o), Ha = ya, Hb = yb, HalfWidth = half, Shoulder = RoadConstants.MaxEarthwork, Flags = CarveSegment.TunnelOnly });
            }
        }

        /// <summary>The track past a link's end (leaving in that state's direction) is in the tunnel too, or ends there.</summary>
        static bool GoesOn(int state)
        {
            int n = lines.WaysOn(state); if (n == 0) return true;
            for (int k = 0; k < n; k++) { int w = lines.WayOn(state, k); float len = lines.Links[w >> 1].Length; if (lines.KindAt(w >> 1, (w & 1) != 0 ? math.min(3f, len * 0.5f) : math.max(len - 3f, len * 0.5f)) == RailLines.Tunnel) return true; }
            return false;
        }

        /// <summary>The opening's half width for one track and its height over the bed, the wall's width beside and above it, its depth.</summary>
        public const float MouthHalf = 2.75f, MouthHeight = 6.1f, MouthWall = 0.9f, MouthDepth = 5f;

        /// <summary>
        /// The tile's tunnel mouths: a concrete frame round a dark opening, one for tracks side by side. The opening is a face the train runs through: what is behind it lies in
        /// the hill. <paramref name="own"/>: the mouths this tile draws.
        /// </summary>
        internal static void Mouths(BridgeMesh.Buf b, double2 origin, Bounds25833 own)
        {
            if (lines == null) return;
            var all = Portals(new double2(own.MinE - 20, own.MinN - 20), new double2(own.MaxE + 20, own.MaxN + 20)); var done = new bool[all.Count];
            for (int i = 0; i < all.Count; i++)
            {
                if (done[i]) continue;
                var p = all[i]; double2 d = p.Out, n = new double2(-d.y, d.x); double lo = 0, hi = 0, front = 0; float y = p.Y;
                for (int j = i + 1; j < all.Count; j++)
                {
                    if (done[j] || math.dot(all[j].Out, d) < 0.95) continue;
                    var v = all[j].At - p.At; double side = math.dot(v, n), fwd = math.dot(v, d);
                    if (side < lo - 7 || side > hi + 7 || math.abs(fwd) > 9 || math.abs(all[j].Y - y) > 2) continue;
                    done[j] = true; lo = math.min(lo, side); hi = math.max(hi, side); front = math.max(front, fwd); y = math.min(y, all[j].Y);
                }
                if (!RibbonMesh.Owns(own, p.At)) continue;
                double2 c = p.At + n * ((lo + hi) * 0.5) + d * (front + 0.3) - origin; float half = (float)(hi - lo) * 0.5f + MouthHalf, bottom = y - 1.2f, top = y + MouthHeight;
                float3 P(double f, double s, float h) { var q = c + d * f + n * s; return new float3((float)q.x, h, (float)q.y); }
                var fw = new float3((float)d.x, 0, (float)d.y); var sd = new float3((float)n.x, 0, (float)n.y); var up = new float3(0, 1, 0); float w = half + MouthWall, t2 = top + MouthWall;
                b.Quad(P(-0.35, -half, bottom), P(-0.35, half, bottom), P(-0.35, half, top), P(-0.35, -half, top), fw, Mouth);
                for (int s = -1; s <= 1; s += 2)
                {
                    b.Quad(P(0, s * half, bottom), P(0, s * w, bottom), P(0, s * w, t2), P(0, s * half, t2), fw, Concrete);
                    b.Quad(P(0, s * half, bottom), P(-0.35, s * half, bottom), P(-0.35, s * half, top), P(0, s * half, top), -sd * s, Dark);
                    b.Quad(P(0, s * w, bottom), P(-MouthDepth, s * w, bottom), P(-MouthDepth, s * w, t2), P(0, s * w, t2), sd * s, Concrete);
                }
                b.Quad(P(0, -half, top), P(0, half, top), P(0, half, t2), P(0, -half, t2), fw, Concrete);
                b.Quad(P(0, -half, top), P(-0.35, -half, top), P(-0.35, half, top), P(0, half, top), -up, Dark);
                b.Quad(P(0, -w, t2), P(-MouthDepth, -w, t2), P(-MouthDepth, w, t2), P(0, w, t2), up, Concrete);
            }
        }
    }
}

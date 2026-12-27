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
    /// Tracks (tasks/road_types_20261211.md). Where a tram line runs in a street (or crosses a junction piece or paved area: flush there too, 2026-12-17), its two grooved
    /// rails as dark steel strips <see cref="Lift"/> over the car's ground; where a track lies on its bed (RibbonMesh.LinePoly: the railway's
    /// gravel strip, a tram's own right of way) the rails stand <see cref="RailTop"/> over it on sleepers every <see cref="SleeperStep"/>; at a
    /// level crossing the rails run on flush across the road surface, which goes on unbroken (the bed is cut away there). Heights from
    /// <see cref="SurfaceY"/>: the graded ribbon, the junction polygon, the area or the bed, never the streamed fine terrain. One flat-shaded,
    /// vertex-coloured mesh per tile (the house material, as the bridges), each tile drawing the stretches whose middle lies in its own bounds.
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
        static readonly Color32 Head = new Color32(0x4e, 0x50, 0x52, 255), Groove = new Color32(0x1c, 0x1c, 0x1e, 255),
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
        public static Mesh Build(List<RoadWay> rails, Utm33 origin, Bounds25833 own, SurfaceFn surfaceY, out float metres, Func<double2, float> ground = null, Func<double2, bool> clear = null, double? trackInTile = null, bool mouths = true)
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
            var pts = new List<double2>();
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
                pts.Add(new double2(w.Nodes[0].E, w.Nodes[0].N));
                for (int i = 0; i + 1 < w.Nodes.Count; i++)
                {
                    double2 a = new double2(w.Nodes[i].E, w.Nodes[i].N), c = new double2(w.Nodes[i + 1].E, w.Nodes[i + 1].N);
                    int n = math.max(1, (int)math.ceil(math.distance(a, c) / Step));
                    for (int k = 1; k <= n; k++) pts.Add(math.lerp(a, c, (double)k / n));
                }
                if (trains && RailTracks.HasDeck(w)) Decks(b, o, own, pts, ground, clear);
                float prevY = float.NaN; bool prevStreet = false;
                double along = 0;   // metres along the drawn stretches (the sleepers keep their spacing)
                for (int i = 0; i + 1 < pts.Count; i++)
                {
                    double2 a = pts[i], c = pts[i + 1], mid = (a + c) * 0.5;
                    double len = math.distance(a, c);
                    // Only this tile's stretches are sampled (a railway way runs on for kilometres through the neighbours' tiles).
                    if (!RibbonMesh.Owns(own, mid)) { prevY = float.NaN; continue; }
                    bool sa = prevStreet, sc;
                    float ya = float.IsNaN(prevY) ? At(a, out sa) : prevY, yc = At(c, out sc);
                    prevY = yc; prevStreet = sc;
                    if (float.IsNaN(ya) || float.IsNaN(yc)) continue;
                    double2 t = math.normalizesafe(c - a); if (math.lengthsq(t) < 0.5) continue;
                    double2 n2 = new double2(-t.y, t.x);
                    bool street = RibbonMesh.RoadWinsOverBeds ? sa || sc : sa && sc;   // the road wins: a step that reaches onto a street is flush on it
                    for (int side = -1; side <= 1; side += 2)
                    {
                        if (street)
                        {
                            // In a street: grooved rails flush with the road (the flangeway faces the track's middle).
                            Strip(b, a - o, c - o, n2, side * gauge * 0.5, side * (gauge * 0.5 - GrooveWidth), ya + Lift, yc + Lift, Groove);
                            Strip(b, a - o, c - o, n2, side * gauge * 0.5, side * (gauge * 0.5 + HeadWidth), ya + Lift, yc + Lift, Head);
                        }
                        else
                        {
                            // On the bed: the head RailTop up, its outer side down to the sleepers.
                            double inner = side * gauge * 0.5, outer = side * (gauge * 0.5 + HeadWidth);
                            Strip(b, a - o, c - o, n2, inner, outer, ya + RailTop, yc + RailTop, Head);
                            Wall(b, a - o, c - o, n2, outer, ya + SleeperLift, yc + SleeperLift, ya + RailTop, yc + RailTop, side, Side);
                        }
                    }
                    // Sleepers every SleeperStep (a band read as a pale slab with a dark core). Only where a bed is drawn, i.e. in tiles under
                    // RibbonMesh.MaxLineMetresPerTile of line: Oslo S's 32 km of track, a quad per sleeper, had been a million vertices.
                    if (!street && sleepers)
                        for (double s = math.ceil(along / SleeperStep) * SleeperStep; s < along + len; s += SleeperStep)
                        {
                            double f = (s - along) / len;
                            double2 sp = math.lerp(a, c, f) - o; float sy = math.lerp(ya, yc, (float)f) + SleeperLift;
                            double half = gauge * 0.5 + SleeperOut, hw = SleeperWidth * 0.5;
                            float3 P(double al, double ac) { var q = sp + t * al + n2 * ac; return new float3((float)q.x, sy, (float)q.y); }
                            b.Quad(P(-hw, -half), P(hw, -half), P(hw, half), P(-hw, half), new float3(0, 1, 0), Sleeper);
                        }
                    metres += (float)len;
                    along += len;
                }
            }
            if (mouths) RailTracks.Mouths(b, o, own);
            return b.V.Count == 0 ? null : BridgeMesh.ToMesh(b, null, "Tracks");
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

        /// <summary>A flat strip between the offsets <paramref name="from"/> and <paramref name="to"/> along the normal, from a to c, facing up.</summary>
        static void Strip(BridgeMesh.Buf b, double2 a, double2 c, double2 n, double from, double to, float ya, float yc, Color32 col)
        {
            float3 P(double2 p, double off, float y) { var q = p + n * off; return new float3((float)q.x, y, (float)q.y); }
            b.Quad(P(a, from, ya), P(c, from, yc), P(c, to, yc), P(a, to, ya), new float3(0, 1, 0), col);
        }

        /// <summary>An upright face at offset <paramref name="off"/> from y0 to y1, facing <paramref name="facing"/> × the normal.</summary>
        static void Wall(BridgeMesh.Buf b, double2 a, double2 c, double2 n, double off, float ya0, float yc0, float ya1, float yc1, int facing, Color32 col)
        {
            var qa = a + n * off; var qc = c + n * off;
            b.Quad(new float3((float)qa.x, ya0, (float)qa.y), new float3((float)qc.x, yc0, (float)qc.y), new float3((float)qc.x, yc1, (float)qc.y),
                new float3((float)qa.x, ya1, (float)qa.y), new float3((float)(n.x * facing), 0, (float)(n.y * facing)), col);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Roads
{
    /// <summary>
    /// The visible bridge structure of a tile's runs (bridges.js buildBridgeParts): per span a concrete deck slab under the
    /// road ribbon (out to <see cref="RoadConstants.DeckHalf"/>), a kerb beam and a steel guard rail on posts along its
    /// outer edges (<see cref="DeckRails"/>), piers down to the ground every ~30 m and an abutment wall at each end. One flat-shaded, vertex-coloured mesh
    /// (the house material: one draw call, casts shadows) in metres relative to the tile origin, and a second mesh of the
    /// solid parts for a MeshCollider: the rails (a band from just under the deck to above the rail, so a car on the deck
    /// is held but one in the river below passes under) and the piers and abutments.
    /// </summary>
    public static class BridgeMesh
    {
        public const float RailHeight = 0.85f, KerbHeight = 0.25f, KerbWidth = 0.45f;
        static readonly Color32 Concrete = new Color32(0x9a, 0x97, 0x8f, 255), ConcreteDark = new Color32(0x6a, 0x68, 0x63, 255),
            Rail = new Color32(0xc4, 0xc7, 0xc6, 255), Post = new Color32(0x77, 0x79, 0x7a, 255);

        [StructLayout(LayoutKind.Sequential)]
        internal struct Vertex { public float3 Pos; public float3 Normal; public Color32 Color; }

        internal sealed class Buf
        {
            public readonly ChunkList<Vertex> V = new ChunkList<Vertex>();
            public readonly ChunkList<int> I = new ChunkList<int>();

            /// <summary>One flat quad; the winding is chosen so its face looks along <paramref name="outward"/> (Unity: clockwise is front).</summary>
            public void Quad(float3 a, float3 b, float3 c, float3 d, float3 outward, Color32 col)
            {
                float3 n = math.normalizesafe(math.cross(b - a, c - a));
                // Two corners in one point leave the first triangle without a normal and the second one drawn with it: 0, which the shader normalises to NaN and the bloom makes a white sun of
                // (the bridge over the E18 south of 59.3144, 10.3701; 27 Dec 2026).
                if (math.lengthsq(n) < 0.5f) n = math.normalizesafe(math.cross(c - a, d - a), math.normalizesafe(outward, new float3(0, 1, 0)));
                if (math.dot(n, outward) < 0) { (b, d) = (d, b); n = -n; }
                int k = V.Count;
                V.Add(new Vertex { Pos = a, Normal = n, Color = col }); V.Add(new Vertex { Pos = b, Normal = n, Color = col });
                V.Add(new Vertex { Pos = c, Normal = n, Color = col }); V.Add(new Vertex { Pos = d, Normal = n, Color = col });
                I.Add(k); I.Add(k + 1); I.Add(k + 2); I.Add(k); I.Add(k + 2); I.Add(k + 3);
            }

            /// <summary>Oriented box: centre, unit along-direction (horizontal), half length / half width / half height.</summary>
            public void Box(float3 c, float2 t, float hl, float hw, float hh, Color32 col, Color32 under)
            {
                float3 T = new float3(t.x, 0, t.y) * hl, N = new float3(-t.y, 0, t.x) * hw, U = new float3(0, hh, 0);
                float3 P(int a, int b, int u) => c + T * a + N * b + U * u;
                Quad(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), new float3(0, 1, 0), col);
                Quad(P(-1, -1, -1), P(1, -1, -1), P(1, 1, -1), P(-1, 1, -1), new float3(0, -1, 0), under);
                Quad(P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1), T, col);
                Quad(P(-1, -1, -1), P(-1, 1, -1), P(-1, 1, 1), P(-1, -1, 1), -T, col);
                Quad(P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1), N, col);
                Quad(P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), -N, col);
            }

            /// <summary>A beam from <paramref name="a"/> to <paramref name="b"/> along the slope between them, its cross-section on each end's own normal (so pieces meet without a step), from height a0 to a1 over a and b0 to b1 over b.</summary>
            public void Beam(float3 a, float3 b, float2 na, float2 nb, float hw, float a0, float a1, float b0, float b1, Color32 col, Color32 under)
            {
                float3 A(int side, float y) => a + new float3(na.x * hw * side, y, na.y * hw * side); float3 B(int side, float y) => b + new float3(nb.x * hw * side, y, nb.y * hw * side);
                float3 n = new float3(na.x + nb.x, 0, na.y + nb.y), t = new float3(b.x - a.x, 0, b.z - a.z);
                Quad(A(-1, a1), B(-1, b1), B(1, b1), A(1, a1), new float3(0, 1, 0), col); Quad(A(-1, a0), B(-1, b0), B(1, b0), A(1, a0), new float3(0, -1, 0), under);
                Quad(A(1, a0), B(1, b0), B(1, b1), A(1, a1), n, col); Quad(A(-1, a0), B(-1, b0), B(-1, b1), A(-1, a1), -n, col);
                Quad(A(-1, a0), A(1, a0), A(1, a1), A(-1, a1), -t, col); Quad(B(-1, b0), B(1, b0), B(1, b1), B(-1, b1), t, col);
            }
        }

        /// <summary>The narrowest pier (m) left of one that a road beside it cuts.</summary>
        const float NarrowPier = 2f;

        /// <summary>Spans <c>[i0, i1]</c> of the run's samples flagged <see cref="RoadSample.Bridge"/>.</summary>
        public static List<BridgeSpan> Spans(List<RoadSample> s)
        {
            var spans = new List<BridgeSpan>();
            for (int i = 0; i < s.Count; i++)
            {
                if (!s[i].Bridge) continue;
                int j = i;
                while (j + 1 < s.Count && s[j + 1].Bridge) j++;
                if (j > i) spans.Add(new BridgeSpan(i, j));
                i = j;
            }
            return spans;
        }

        /// <summary>
        /// Build the drawn mesh (null without bridges) and the collider mesh (<paramref name="collider"/>, null without
        /// bridges) for a tile's runs. <paramref name="ground"/> is the natural ground the piers stand on. With
        /// <paramref name="own"/> a span is built only by the tile that holds its middle sample (RibbonMesh.Owns), not by
        /// both tiles whose padded runs reach it.
        /// </summary>
        public static Mesh Build(List<RoadPolyline> lines, Utm33 origin, Func<Utm33, float> ground, out Mesh collider, Bounds25833? own = null)
        {
            var draw = new Buf(); var solid = new Buf();
            Fill(lines, origin, ground, draw, solid, own);
            collider = solid.V.Count > 0 ? ToSolid(solid, "BridgeSolids") : null;
            return draw.V.Count > 0 ? ToMesh(draw, "Bridges") : null;
        }

        /// <summary><see cref="Build"/> without Unity's meshes. <paramref name="parts"/> (surveys, tests): each piece's first drawn vertex, what it is and its way.</summary>
        internal static void Fill(List<RoadPolyline> lines, Utm33 origin, Func<Utm33, float> ground, Buf draw, Buf solid, Bounds25833? own = null, List<(int v0, string kind, long way)> parts = null)
        {
            var o = new double2(origin.E, origin.N);
            DeckRails rails = null; RoadRoom room = null; var clear = new List<float2>(4);
            bool DeckGoesOn(int me, double2 p)
            {
                for (int li = 0; li < lines.Count; li++)
                {
                    var ss = lines[li].Samples; if (li == me || ss == null || ss.Count < 2) continue;
                    if (ss[0].Bridge && ss[1].Bridge && math.distance(ss[0].P, p) < 0.5 || ss[ss.Count - 1].Bridge && ss[ss.Count - 2].Bridge && math.distance(ss[ss.Count - 1].P, p) < 0.5) return true;
                }
                return false;
            }
            // The road tubes in the tile: a deck over one is no thicker than there is room over its roof, and no pier or abutment goes down into it (owner
            // 2026-12-24, "no other graphics elements intersect the walls and space inside": Lysaker's decks hung 0.5 m into the tubes under them).
            var tubes = new List<(float2 a, float2 b, float ya, float yb, float half, float top)>();
            foreach (var l in lines)
                for (int i = 0; l.Samples != null && i + 1 < l.Samples.Count; i++)
                    if (l.Samples[i].Tunnel && l.Samples[i + 1].Tunnel)
                        tubes.Add(((float2)(l.Samples[i].P - o), (float2)(l.Samples[i + 1].P - o), l.Samples[i].RoadY, l.Samples[i + 1].RoadY, RoadConstants.TunnelHalf(l.Lanes.Half, l.Lanes.Tube) + RoadConstants.TunnelWallThick,
                            RoadConstants.TunnelCrown(l.Lanes.Half, l.Lanes.Tube) + RoadConstants.TunnelRoofThick(l.Lanes.Tube)));
            // The highest tube roof under a level (its road at least PassOver under it) within reach of p; −∞ for none.
            float RoofUnder(float2 p, float reach, float level)
            {
                float top = float.NegativeInfinity;
                foreach (var (a, b, ya, yb, half, crown) in tubes)
                {
                    var ab = b - a; float t = math.saturate(math.dot(p - a, ab) / math.max(1e-6f, math.lengthsq(ab)));
                    if (math.distance(p, a + ab * t) < half + reach && math.lerp(ya, yb, t) < level - RoadConstants.PassOver) top = math.max(top, math.lerp(ya, yb, t) + crown);
                }
                return top;
            }
            for (int lineIndex = 0; lineIndex < lines.Count; lineIndex++)
            {
                var line = lines[lineIndex];
                var s = line.Samples;
                if (s == null || s.Count < 2) continue;
                float W = RoadConstants.DeckHalf(line.Lanes.Half);
                bool registered = BridgePiers.For(line.Id, out var register) && register.Span / 22f > RoadConstants.DeckThickness;   // a long span has a girder under its slab
                foreach (var sp in Spans(s))
                {
                    if (!RibbonMesh.Owns(own, s[(sp.I0 + sp.I1) / 2].P)) continue;
                    float2 L(int i) => (float2)(s[i].P - o);
                    float Top(int i) => RoadConstants.DeckTop(s[i].RoadY);
                    float Under(int i) => tubes.Count == 0 ? Top(i) - RoadConstants.DeckThickness : math.clamp(RoofUnder(L(i), W, Top(i)), Top(i) - RoadConstants.DeckThickness, Top(i) - 0.1f);
                    float2 Tangent(int i)
                    {
                        float2 d = L(math.min(sp.I1, i + 1)) - L(math.max(sp.I0, i - 1));
                        return math.normalizesafe(d, new float2(0, 1));
                    }
                    float[] deep = null;
                    if (registered && BridgeTable.Of(line.Samples.ConvertAll(x => x.P)) == null)
                    {
                        deep = new float[sp.I1 - sp.I0 + 1];
                        for (int i = sp.I0; i <= sp.I1; i++) { var q = L(i); var side = Tangent(i); var n = new float2(-side.y, side.x) * W; float G(float2 at) => ground(new Utm33(origin.E + at.x, origin.N + at.y)); deep[i - sp.I0] = BridgePiers.Girder(register, Top(i), math.max(G(q), math.max(G(q + n), G(q - n)))); }
                        for (int i = 1; i < deep.Length; i++) deep[i] = math.min(deep[i], deep[i - 1] + 0.5f);   // no step where the bank falls away
                        for (int i = deep.Length - 2; i >= 0; i--) deep[i] = math.min(deep[i], deep[i + 1] + 0.5f);
                    }
                    float Bottom(int i) => deep == null || deep[i - sp.I0] < RoadConstants.DeckThickness + 0.05f ? Under(i) : math.max(Top(i) - deep[i - sp.I0], tubes.Count == 0 ? float.MinValue : RoofUnder(L(i), W, Top(i)));
                    parts?.Add((draw.V.Count, "deck", line.Id));
                    // Deck slab: top, bottom and both faces between consecutive cross-sections, end caps at the abutments.
                    for (int i = sp.I0; i < sp.I1; i++)
                    {
                        float2 pa = L(i), pb = L(i + 1), ta = Tangent(i), tb = Tangent(i + 1);
                        float2 na = new float2(-ta.y, ta.x) * W, nb = new float2(-tb.y, tb.x) * W;
                        float ya = Top(i), yb = Top(i + 1);
                        float3 V(float2 p, float y) => new float3(p.x, y, p.y);
                        float3 up = new float3(0, 1, 0);
                        float2 seg = math.normalizesafe(pb - pa);
                        float3 left = new float3(-seg.y, 0, seg.x);
                        draw.Quad(V(pa - na, ya), V(pb - nb, yb), V(pb + nb, yb), V(pa + na, ya), up, Concrete);
                        float da = Under(i), db = Under(i + 1);
                        draw.Quad(V(pa - na, da), V(pb - nb, db), V(pb + nb, db), V(pa + na, da), -up, ConcreteDark);
                        draw.Quad(V(pa + na, da), V(pb + nb, db), V(pb + nb, yb), V(pa + na, ya), left, Concrete);
                        draw.Quad(V(pa - na, da), V(pb - nb, db), V(pb - nb, yb), V(pa - na, ya), -left, Concrete);
                        if (deep != null && (Bottom(i) < da - 0.05f || Bottom(i + 1) < db - 0.05f))
                        {
                            float2 ga = na * 0.6f, gb = nb * 0.6f; float ba = math.min(da, Bottom(i)), bb = math.min(db, Bottom(i + 1));
                            draw.Quad(V(pa - ga, ba), V(pb - gb, bb), V(pb + gb, bb), V(pa + ga, ba), -up, ConcreteDark);
                            draw.Quad(V(pa + ga, ba), V(pb + gb, bb), V(pb + gb, db), V(pa + ga, da), left, Concrete);
                            draw.Quad(V(pa - ga, ba), V(pb - gb, bb), V(pb - gb, db), V(pa - ga, da), -left, Concrete);
                        }
                    }
                    // A span end where the run is only cut (a tile or a lane-width change inside the deck: the deck goes on in the next run)
                    // gets no end face and no abutment wall: they stood across the road under the deck (Lillehammer 2026-12-16, the E6 under
                    // Gudbrandsdalsvegen's deck).
                    // Nor does an end where the next way's deck begins (a deck split into OSM ways stood on a wall in the fjord at every split:
                    // Hardangerbrua 2026-12-24, 222 m from its north end).
                    bool Cut(int i) => (i == 0 || i == s.Count - 1) && (!s[i].WayEnd || DeckGoesOn(lineIndex, s[i].P));
                    parts?.Add((draw.V.Count, "rail", line.Id));
                    // A piece of railing in a lane of another road at its own height (decks that fork, a road that joins). A road under the deck is not asked: there the slab is over it.
                    bool InLane(in DeckRails.Piece q)
                    {
                        int m = math.max(1, (int)math.ceil(math.distance(q.A, q.B) / 0.5f));
                        for (int k = 0; k <= m; k++) { float f = k / (float)m, y = math.lerp(q.Ya, q.Yb, f); if ((room ??= new RoadRoom(lines, o)).Taken(math.lerp(q.A, q.B, f), y, y + RailHeight * math.lerp(q.Ha, q.Hb, f), 0.1f, true, lineIndex, 2f)) return true; }
                        return false;
                    }
                    foreach (var r in (rails ??= new DeckRails(lines, o)).Of(lineIndex, sp, !Cut(sp.I0), !Cut(sp.I1)))
                        if (!InLane(r)) DrawRail(r, draw, solid);
                    parts?.Add((draw.V.Count, "end face", line.Id));
                    for (int end = 0; end < 2; end++)
                    {
                        int i = end == 0 ? sp.I0 : sp.I1;
                        if (Cut(i)) continue;
                        float2 p = L(i), t = Tangent(i), n = new float2(-t.y, t.x) * W;
                        float y = Top(i), d = Under(i);
                        float3 outward = new float3(t.x, 0, t.y) * (end == 0 ? -1 : 1);
                        draw.Quad(new float3(p.x - n.x, d, p.y - n.y), new float3(p.x + n.x, d, p.y + n.y), new float3(p.x + n.x, y, p.y + n.y), new float3(p.x - n.x, y, p.y - n.y), outward, Concrete);
                    }
                    // Piers and the two abutment walls from the deck's underside down into the ground, never in a road's room (RoadRoom): an end wall is cut where a road
                    // passes, a pier is not drawn there (false).
                    bool Stand(int i, bool isEnd, float2 axis, string what, bool narrow = false)
                    {
                        float2 p = L(i), t = Tangent(i), n = new float2(-t.y, t.x) * W;
                        float bottom = isEnd ? Under(i) : Bottom(i);
                        Utm33 U(float2 q) => new Utm33(origin.E + q.x, origin.N + q.y);
                        float g = math.min(ground(U(p)), math.min(ground(U(p + n)), ground(U(p - n)))) - 1f;
                        if (tubes.Count > 0) g = math.max(g, RoofUnder(p, W, Top(i)));
                        if (bottom - g < 0.3f) return true;
                        float hl = isEnd ? 0.5f : 0.7f, hw = isEnd ? W : W * 0.55f;
                        if (!isEnd && math.lengthsq(axis) > 0.5f)
                        {
                            // A wall parallel to the line under the span (Bridges.PierAxis), long enough to carry the deck's width.
                            hw = (float)Bridges.PierLength(axis, t, hw);
                            t = new float2(axis.y, -axis.x);   // Box's width runs along (-t.y, t.x) = axis
                        }
                        var across = new float2(-t.y, t.x); (room ??= new RoadRoom(lines, o)).Clear(p, across, hw, hl, g, bottom, clear);
                        if (!isEnd && (clear.Count != 1 || clear[0].x > -hw + 0.01f || clear[0].y < hw - 0.01f))
                        {
                            if (!narrow) return false;
                            var best = float2.zero; foreach (var u in clear) if (u.y - u.x > best.y - best.x) best = u;
                            if (best.y - best.x < NarrowPier) return false; clear.Clear(); clear.Add(best);
                        }
                        parts?.Add((draw.V.Count, what, line.Id));
                        foreach (var u in clear)
                        {
                            var m = p + across * ((u.x + u.y) / 2); var c = new float3(m.x, (bottom + g) / 2, m.y);
                            draw.Box(c, t, hl, (u.y - u.x) / 2, (bottom - g) / 2, Concrete, ConcreteDark);
                            solid.Box(c, t, hl, (u.y - u.x) / 2, (bottom - g) / 2, Concrete, Concrete);
                        }
                        return true;
                    }
                    // A pier whose place is a road as wide as it is drawn (the network placed it by the roads' usual widths) moves along the deck to the nearest free place, as far as the network's own rule
                    // lets it (Bridges.PierShift); none there (a road along the deck's edge): what of it stands clear, a narrower pier; not even that: a longer span.
                    bool Moved(int i)
                    {
                        int a = i - 1, b = i + 1; while (a > sp.I0 && !s[a].Pier) a--; while (b < sp.I1 && !s[b].Pier) b++;
                        float reach = (float)Bridges.PierShift * math.min(s[i].S - s[a].S, s[b].S - s[i].S);
                        for (int l = i - 1, r = i + 1; ;)
                        {
                            bool left = l > a && s[i].S - s[l].S <= reach, right = r < b && s[r].S - s[i].S <= reach; if (!left && !right) return false;
                            int j = left && (!right || s[i].S - s[l].S <= s[r].S - s[i].S) ? l-- : r++;
                            if (!s[j].NoPier && Stand(j, false, s[i].PierAxis, "pier moved")) return true;
                        }
                    }
                    for (int i = sp.I0; i <= sp.I1; i++)
                    {
                        bool isEnd = i == sp.I0 || i == sp.I1;
                        if (isEnd) { if (!Cut(i)) Stand(i, true, default, "end wall"); }
                        else if (s[i].Pier && !Stand(i, false, s[i].PierAxis, "pier") && !Moved(i) && !Stand(i, false, s[i].PierAxis, "pier narrower", true)) parts?.Add((draw.V.Count, "pier left out", line.Id));
                    }
                }
            }
            room?.Free(); rails?.Free();
        }

        /// <summary>One piece of railing: kerb beam (on a deck), rail, post and the solid band, all along the road's slope.</summary>
        static void DrawRail(DeckRails.Piece r, Buf draw, Buf solid)
        {
            float3 A(float up) => new float3(r.A.x, r.Ya + up, r.A.y); float3 B(float up) => new float3(r.B.x, r.Yb + up, r.B.y);
            float2 seg = math.normalizesafe(r.B - r.A);
            if (r.Fill > 0.01f)   // the slab goes on to the rail two decks share
            {
                float3 na = new float3(r.Na.x, 0, r.Na.y) * r.Fill, nb = new float3(r.Nb.x, 0, r.Nb.y) * r.Fill, dn = new float3(0, -RoadConstants.DeckThickness, 0);
                draw.Quad(A(0) - na, B(0) - nb, B(0), A(0), new float3(0, 1, 0), Concrete);
                draw.Quad(A(0) - na + dn, B(0) - nb + dn, B(0) + dn, A(0) + dn, new float3(0, -1, 0), ConcreteDark);
            }
            if (!r.Drawn) return;
            float ha = RailHeight * r.Ha, hb = RailHeight * r.Hb;
            if (r.OnDeck) draw.Beam(A(0), B(0), r.Na, r.Nb, KerbWidth / 2, 0, KerbHeight, 0, KerbHeight, Concrete, ConcreteDark);
            for (int k = r.Shared ? -1 : 0; k <= (r.Shared ? 1 : 0); k += 2)   // two decks' rail has a beam to each side
                draw.Beam(A(0) + new float3(r.Na.x, 0, r.Na.y) * (0.1f * k), B(0) + new float3(r.Nb.x, 0, r.Nb.y) * (0.1f * k), r.Na, r.Nb, r.Shared ? 0.04f : 0.06f, ha - 0.3f, ha, hb - 0.3f, hb, Rail, Rail);
            float foot = r.OnDeck ? 0 : -0.5f;
            draw.Box(new float3(r.A.x, r.Ya + (ha + foot) / 2, r.A.y), seg, 0.07f, 0.07f, math.max(0.02f, (ha - foot) / 2), Post, Post);
            // Solid band for the car: from 0.5 m under the deck top to 0.4 m over the rail, 0.3 m thick; none where the rail runs down into the ground.
            if (math.min(r.Ha, r.Hb) > 0.9f) solid.Beam(A(0), B(0), r.Na, r.Nb, 0.15f, -0.5f, RailHeight + 0.4f, -0.5f, RailHeight + 0.4f, Post, Post);
        }

        internal static Mesh ToMesh(Buf b, string name) => ToMesh(b, null, name);

        /// <summary>A drawn vertex as the graphics card holds it, 20 bytes (the builders' has 28): the normal as SNorm8.</summary>
        [StructLayout(LayoutKind.Sequential)]
        struct Packed { public float3 Pos; public uint Normal; public Color32 Color; }

        /// <summary>One mesh (and both lists empty again), <paramref name="b"/> as submesh 0 and <paramref name="second"/> (when given) as submesh 1 (TunnelMesh: tubes, then galleries).
        /// <paramref name="u"/>: a value a vertex, UV0.x, in a stream of its own (TunnelMesh: the ground's height).</summary>
        internal static Mesh ToMesh(Buf b, Buf second, string name, Unity.Collections.NativeArray<float> u = default)
        {
            int split = b.I.Count;
            if (second != null)
            {
                int baseV = b.V.Count;
                b.V.AddRange(second.V);
                for (int k = 0; k < second.I.Count; k++) b.I.Add(second.I[k] + baseV);
                second.V.Free(); second.I.Free();
            }
            var data = Mesh.AllocateWritableMeshData(1);
            var md = data[0]; int nv = b.V.Count;
            var pos = new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3);
            var normal = new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4);
            var colour = new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4);
            if (!u.IsCreated) md.SetVertexBufferParams(nv, pos, normal, colour);
            else md.SetVertexBufferParams(nv, pos, normal, colour, new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 1, 1));
            var vb = md.GetVertexData<Packed>();
            for (int k = 0; k < nv; k++) { var q = b.V[k]; vb[k] = new Packed { Pos = q.Pos, Normal = Snorm8(q.Normal), Color = q.Color }; }
            if (u.IsCreated) md.GetVertexData<float>(1).CopyFrom(u);
            return Finish(data, b, split, name);
        }

        /// <summary>A collider's mesh (and its list empty again): places and triangles only, the physics reads nothing else.</summary>
        internal static Mesh ToSolid(Buf b, string name)
        {
            var data = Mesh.AllocateWritableMeshData(1);
            var md = data[0]; int nv = b.V.Count;
            md.SetVertexBufferParams(nv, new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3));
            var vb = md.GetVertexData<float3>();
            for (int k = 0; k < nv; k++) vb[k] = b.V[k].Pos;
            return Finish(data, b, b.I.Count, name);
        }

        internal static uint Snorm8(float3 n) { var v = (int3)math.round(math.clamp(n, -1f, 1f) * 127f); return (uint)(v.x & 255) | (uint)(v.y & 255) << 8 | (uint)(v.z & 255) << 16; }

        static Mesh Finish(Mesh.MeshDataArray data, Buf b, int split, string name)
        {
            var md = data[0]; int n = b.I.Count; bool small = b.V.Count < 65536;
            md.SetIndexBufferParams(n, small ? IndexFormat.UInt16 : IndexFormat.UInt32);
            if (small) { var ib = md.GetIndexData<ushort>(); for (int i = 0; i < n; i++) ib[i] = (ushort)b.I[i]; }
            else { var ib = md.GetIndexData<uint>(); for (int i = 0; i < n; i++) ib[i] = (uint)b.I[i]; }
            md.subMeshCount = split < n ? 2 : 1;
            md.SetSubMesh(0, new SubMeshDescriptor(0, split), MeshUpdateFlags.DontRecalculateBounds);
            if (split < n) md.SetSubMesh(1, new SubMeshDescriptor(split, n - split), MeshUpdateFlags.DontRecalculateBounds);
            var mesh = new Mesh { name = name };
            Mesh.ApplyAndDisposeWritableMeshData(data, mesh);
            mesh.RecalculateBounds();
            b.V.Free(); b.I.Free();
            return mesh;
        }
    }
}

using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Roads
{
    /// <summary>The deck a large bridge's structure is built on: at a station, the middle of the deck (metres from <see cref="BridgeSpec.Origin"/>), its direction, the slab's top and half width.</summary>
    public delegate void DeckAt(float s, out float2 p, out float2 dir, out float top, out float half);

    /// <summary>A thin member (a cable, a hanger, a truss bar) from A to B, drawn by Rally/Cable at least about a pixel wide.</summary>
    public struct Bar { public float3 A, B; public float R; public Color32 Colour; }

    /// <summary>What one large bridge is drawn with. <see cref="Web"/>: hangers and truss bars, near only; <see cref="Feet"/>: boxes (centre, half sizes, direction) a car can hit.</summary>
    public sealed class BridgeParts
    {
        public readonly SightMesh Solid = new SightMesh();
        public readonly List<Bar> Main = new List<Bar>(), Web = new List<Bar>();
        public readonly List<(float3 c, float3 h, float2 dir)> Feet = new List<(float3, float3, float2)>();
    }

    /// <summary>
    /// The superstructures of Norway's large bridges (package 1 of tasks/plan_20261223_tourist_sites.md): towers, main cables in their parabola
    /// and hangers; pylons and stays; box girders deeper over the piers; arches under, through or over the deck; trusses; Gamle Bybro's gates.
    /// Pure geometry from a <see cref="BridgeSpec"/> and the deck as the road graph has it; everything beside or under the slab BridgeMesh draws,
    /// nothing in the car's space (<see cref="Clear"/> over the road). <c>near</c> false: the far shape, the same outline from fewer pieces.
    /// </summary>
    public static class BridgeShapes
    {
        /// <summary>Room (m) over the road under any cross beam or bracing (N100: 4.9 m), and beside the slab's edge to a tower or truss.</summary>
        public const float Clear = 5.6f, Side = 0.35f;
        /// <summary>A structure this tall over its foot carries red lights after dark (Norway marks obstacles from 60 m).</summary>
        public const float LightFrom = 60f;
        static readonly Color32 Cable = new Color32(0xb4, 0xb8, 0xb8, 255), Steel = new Color32(0x9a, 0xa0, 0xa0, 255);

        sealed class Site
        {
            public BridgeSpec B; public DeckAt Deck; public Func<float2, float> Ground; public IRoadQuery Roads; public BridgeParts O; public bool Near;
            public Color Col; public float Half;

            public float3 P(float s, float off, float y) { Deck(s, out var p, out var d, out _, out _); var q = p + new float2(-d.y, d.x) * off; return new float3(q.x, y, q.y); }
            public float Top(float s) { Deck(s, out _, out _, out float t, out _); return t; }
            /// <summary>The drawn slab's outer edge from the axis (0 where no deck is in).</summary>
            public float Edge(float s) { Deck(s, out _, out _, out _, out float h); return h; }
            public float2 Dir(float s) { Deck(s, out _, out var d, out _, out _); return d; }

            /// <summary>A quad seen from the side where a b c d run anticlockwise.</summary>
            public void Face(float3 a, float3 b, float3 c, float3 d, Color col) => O.Solid.Quad(a, d, c, b, col);

            /// <summary>A foot's height: 2 m into the ground; unknown ground (not loaded): deep enough for the far terrain or the water to hide it.</summary>
            public float Foot(float s, float off)
            {
                var p = P(s, off, 0); float g = Ground != null ? Ground(p.xz) : float.NaN;
                return float.IsNaN(g) ? math.max(-12f, Top(s) - 90f) : math.max(-12f, g - 2f);
            }

            /// <summary>A box from a to b: <paramref name="side"/> one cross direction, half sizes along it and across it at each end.</summary>
            public void Beam(float3 a, float3 b, float3 side, float2 ha, float2 hb, Color col)
            {
                float3 t = math.normalizesafe(b - a, new float3(0, 1, 0)), u = math.normalizesafe(side - t * math.dot(side, t), new float3(1, 0, 0)), v = math.cross(t, u);
                float3 A(int i, int j) => a + u * (i * ha.x) + v * (j * ha.y);
                float3 C(int i, int j) => b + u * (i * hb.x) + v * (j * hb.y);
                Face(A(1, -1), C(1, -1), C(1, 1), A(1, 1), col); Face(A(-1, 1), C(-1, 1), C(-1, -1), A(-1, -1), col);
                Face(A(1, 1), C(1, 1), C(-1, 1), A(-1, 1), col); Face(A(-1, -1), C(-1, -1), C(1, -1), A(1, -1), col);
                Face(C(-1, -1), C(-1, 1), C(1, 1), C(1, -1), col);
            }
            /// <summary>An upright leg from (s, off0) at y0 to off1 at y1; half sizes across the bridge and along it. Solid for the car.</summary>
            public void Leg(float s, float off0, float y0, float off1, float y1, float2 h0, float2 h1, Color col)
            {
                var d = Dir(s); Beam(P(s, off0, y0), P(s, off1, y1), new float3(-d.y, 0, d.x), h0, h1, col);
                // The part near the ground or the deck, as a box (the lean over a few metres is centimetres).
                float g = y0 + 2, r = Top(s);
                void Box(float lo, float hi) { if (hi - lo < 0.5f) return; float k = math.saturate(((lo + hi) / 2 - y0) / math.max(1, y1 - y0)); var h = math.lerp(h0, h1, k); O.Feet.Add((P(s, math.lerp(off0, off1, k), (lo + hi) / 2), new float3(h.y, (hi - lo) / 2, h.x), d)); }
                if (y1 - y0 < 24) Box(y0, y1); else { Box(y0, math.min(y1, g + 6)); if (y1 > r + 1 && r - g > 8) Box(r - 2, r + 5); }
            }
            /// <summary>A beam across the bridge at height y between ±off.</summary>
            public void Across(float s, float off, float y, float2 h, Color col) => Beam(P(s, -off, y), P(s, off, y), new float3(0, 1, 0), h, h, col);
            /// <summary>Whether a point is in the room over any drawn road: the bridge's own lanes, a ramp, a road below (to 5 m over it, within its shoulders).</summary>
            public bool InCar(float3 p)
            {
                var u = new Utm33(B.Origin.x + p.x, B.Origin.y + p.z);
                return On(RoadLayer.Ground) || On(RoadLayer.Deck);
                bool On(RoadLayer l) => Roads.Nearest(u, 12, l, out var h) && !h.Tunnel && h.Distance < h.Flat && p.y > h.RoadY + 0.35f && p.y < h.RoadY + 5;
            }
            /// <summary>Whether an upright box (half sizes across the bridge and along it) comes into the room over a road.</summary>
            public bool LegHits(float s, float off0, float y0, float off1, float y1, float2 h)
            {
                if (Roads == null) return false;
                float top = math.min(y1, Top(s) + 6); var d = Dir(s);
                for (float y = y0; ; y += 1)
                {
                    float at = math.min(y, top); var c = P(s, math.lerp(off0, off1, math.saturate((at - y0) / math.max(1, y1 - y0))), at);
                    for (int i = -1; i <= 1; i++) for (int j = -4; j <= 4; j++) { var q = d * (h.y * i) + new float2(-d.y, d.x) * (h.x * j / 4); if (InCar(c + new float3(q.x, 0, q.y))) return true; }
                    if (at >= top) return false;
                }
            }
            /// <summary>Where a pier meant for s stands: there, or the nearest metre within 8 m along the deck where it keeps out of the room over the roads; NaN: nowhere, so no pier (as Bridges.MarkSpans).</summary>
            public float Free(float s, float off, float2 h, Func<float, float> under)
            {
                for (int k = 0; k <= 16; k++)
                {
                    float at = s + (k + 1) / 2 * ((k & 1) == 0 ? 1 : -1); if (at < 0 || at > B.Length) continue;
                    if (!LegHits(at, off, Foot(at, 0), off, under(at), h) && (off == 0 || !LegHits(at, -off, Foot(at, 0), -off, under(at), h))) return at;
                }
                return float.NaN;
            }
            /// <summary>The half width a leg may have across the bridge: as asked, or down to 0.4 of it where a carriageway beside it leaves no more.</summary>
            public float Slim(float s, float off, float y0, float y1, float2 h)
            {
                for (float k = 1; k >= 0.4f; k -= 0.1f) if (!LegHits(s, off, y0, off, y1, new float2(h.x * k, h.y))) return h.x * k;
                return h.x;
            }
            bool FaceHits(float3 a, float3 b, float3 c, float3 d)
            {
                int n = math.clamp((int)math.ceil(math.max(math.distance(a, b), math.distance(d, c))), 1, 30), m = math.clamp((int)math.ceil(math.max(math.distance(a, d), math.distance(b, c))), 1, 30);
                for (int i = 0; i <= n; i++) for (int j = 0; j <= m; j++) if (InCar(math.lerp(math.lerp(a, b, (float)i / n), math.lerp(d, c, (float)i / n), (float)j / m))) return true;
                return false;
            }
            /// <summary>How deep (m under the slab's top) the structure may reach at a station: the roads under it keep their headroom (N100, as the deck itself: RoadConstants.OverpassClearance).</summary>
            public float Room(float s)
            {
                if (Roads == null) return 99;
                float top = Top(s), room = 99; var mid = P(s, 0, 0);
                if (!Roads.Nearest(new Utm33(B.Origin.x + mid.x, B.Origin.y + mid.z), Half + 12, RoadLayer.Ground, out _)) return room;   // water or open ground: one question
                for (int k = -2; k <= 2; k++)
                {
                    var p = P(s, k * Half / 2, 0);
                    if (Roads.Nearest(new Utm33(B.Origin.x + p.x, B.Origin.y + p.z), 14, RoadLayer.Ground, out var h) && !h.Tunnel && !h.Bridge && h.Distance < h.Flat + 1.5f) room = math.min(room, top - h.RoadY - RoadConstants.OverpassClearance - 0.5f);
                }
                return math.max(1.1f, room);
            }

            /// <summary>Whether a straight member comes into the room over the road (within the slab's rails, up to 5 m over it).</summary>
            public bool Blocked(float3 a, float3 b)
            {
                int n = (int)math.ceil(math.distance(a, b) / (Roads != null ? 1 : 2));
                for (int i = 0; i <= n; i++)
                {
                    var p = math.lerp(a, b, (float)i / math.max(1, n)); float s = B.Station(B.Origin + new double2(p.x, p.z), out _);
                    if (Roads != null && (s < 0 || s > B.Length || p.y < Top(s) + 6) && InCar(p)) return true;
                    if (s < -30 || s > B.Length + 30) continue;
                    Deck(s, out var c, out _, out float t, out float h); if (h == 0) h = Half - 0.4f;
                    if (p.y > t && p.y < t + 5 && math.distance(p.xz, c) < h) return true;
                }
                return false;
            }
            public void Bar(List<Bar> to, float3 a, float3 b, float r, Color32 c) => to.Add(new Bar { A = a, B = b, R = r, Colour = c });

            /// <summary>
            /// The girder under the slab from s0 to s1, <paramref name="depth"/> m deep under the slab's top at a station: flanges out to the slab's
            /// edge, webs at <paramref name="web"/> of it. Its top lies inside the slab, so from afar it is the deck.
            /// </summary>
            public void Girder(float s0, float s1, Func<float, float> depth, float web, float step, Color col)
            {
                if (s1 - s0 < 1) return;
                int n = math.max(1, (int)math.ceil((s1 - s0) / step));
                Span<float2> a = stackalloc float2[4], b = stackalloc float2[4];
                float sa = s0, ra = Section(sa, a); bool open = false;
                for (int i = 1; i <= n; i++)
                {
                    float sb = math.lerp(s0, s1, (float)i / n), rb = Section(sb, b);
                    if (Roads != null && math.min(ra, rb) < 3 | Tight(sa, sb) && (FaceHits(P(sa, -a[2].x, a[2].y), P(sb, -b[2].x, b[2].y), P(sb, b[2].x, b[2].y), P(sa, a[2].x, a[2].y)) || FaceHits(P(sa, -a[3].x, a[3].y), P(sb, -b[3].x, b[3].y), P(sb, b[3].x, b[3].y), P(sa, a[3].x, a[3].y))))
                    {   // no room for a girder over the lanes there: the slab alone, the girder closed on both sides of it
                        if (!open && i > 1) Cap(sa, a, 1); open = true; sa = sb; ra = rb; for (int k = 0; k < 4; k++) a[k] = b[k]; continue;
                    }
                    if (open) { Cap(sa, a, -1); open = false; }
                    for (int side = -1; side <= 1; side += 2)
                        for (int k = 0; k < 3; k++)
                        {
                            if (!Near && k == 1) continue;   // the flange's underside
                            float3 p0 = P(sa, a[k].x * side, a[k].y), p1 = P(sb, b[k].x * side, b[k].y), p2 = P(sb, b[k + 1].x * side, b[k + 1].y), p3 = P(sa, a[k + 1].x * side, a[k + 1].y);
                            if (side > 0) Face(p0, p1, p2, p3, col); else Face(p3, p2, p1, p0, col);
                        }
                    Face(P(sa, a[3].x, a[3].y), P(sb, b[3].x, b[3].y), P(sb, -b[3].x, b[3].y), P(sa, -a[3].x, a[3].y), col * 0.8f);
                    Face(P(sa, -a[0].x, a[0].y), P(sb, -b[0].x, b[0].y), P(sb, b[0].x, b[0].y), P(sa, a[0].x, a[0].y), col);
                    sa = sb; ra = rb; for (int k = 0; k < 4; k++) a[k] = b[k];
                }
                bool Tight(float from, float to)   // another deck beside or under it
                {
                    for (float at = from; ; at += 5)
                    {
                        float x = math.min(at, to), t = Top(x);
                        for (int k = -3; k <= 3; k++) { var m = P(x, k * Half / 3, 0); if (Roads.Nearest(new Utm33(B.Origin.x + m.x, B.Origin.y + m.z), 12, RoadLayer.Deck, out var h) && h.Distance < h.Flat && h.RoadY < t - 1.5f) return true; }
                        if (x >= to) return false;
                    }
                }
                void Cap(float s, Span<float2> q, int to)
                {
                    for (int k = 0; k < 3; k++) { float3 l0 = P(s, -q[k].x, q[k].y), r0 = P(s, q[k].x, q[k].y), l1 = P(s, -q[k + 1].x, q[k + 1].y), r1 = P(s, q[k + 1].x, q[k + 1].y); if (to > 0) Face(l0, r0, r1, l1, col); else Face(l1, r1, r0, l0, col); }
                }
                float Section(float s, Span<float2> q)   // the room under it there and one step to both sides
                {
                    float room = 99; if (Roads != null) for (float at = math.max(s0, s - step); at <= math.min(s1, s + step); at += 4) room = math.min(room, Room(at));
                    Deck(s, out _, out _, out float t, out float slab);
                    float d = math.max(1.1f, math.min(depth(s), room)), h = slab > 0 && (Half < slab + 0.35f || B.Kind > BridgeKind.CableStayed && B.Sep == 0) ? slab - 0.35f : Half - 0.06f;   // well inside a slab that is drawn: 6 cm flickered at 1 km
                    q[0] = new float2(h, t - 0.5f); q[1] = new float2(h, t - 0.94f); q[2] = new float2(h * web, t - 1.15f); q[3] = new float2(h * web * 0.94f, t - d);
                    return room;
                }
            }
        }

        /// <summary>Everything of one bridge (local to its origin, heights a.s.l.). <paramref name="ground"/>: the natural ground there, NaN where unknown;
        /// <paramref name="roads"/>: the drawn roads, whose room nothing enters.</summary>
        public static BridgeParts Build(BridgeSpec b, DeckAt deck, Func<float2, float> ground, bool near, IRoadQuery roads = null)
        {
            var w = new Site { B = b, Deck = deck, Ground = ground, Roads = near ? roads : null, O = new BridgeParts(), Near = near, Col = Lin(b.Colour) };
            // Where the slab is drawn the structure is as wide as it is (its neighbour carriageway may stand close); a hung deck at least as wide as the real one, its walkways outside the slab.
            float half = 0; foreach (float s in b.Supports) half = math.max(half, w.Edge(s));
            w.Half = half == 0 || b.Kind <= BridgeKind.CableStayed || b.Sep > 0 ? math.max(half, b.Half) : half;
            switch (b.Kind)
            {
                case BridgeKind.Suspension: Suspension(w); break;
                case BridgeKind.CableStayed: Stayed(w); break;
                case BridgeKind.Box: Box(w); break;
                case BridgeKind.Arch: Arch(w); break;
                case BridgeKind.Truss: Truss(w); break;
                default: Gates(w); break;
            }
            return w.O;
        }

        /// <summary>sRGB to linear light, alpha 0 (Rally/Sights: no lamp).</summary>
        static Color Lin(uint rgb)
        {
            static float L(uint c) { float v = (c & 255) / 255f; return v < 0.04045f ? v / 12.92f : math.pow((v + 0.055f) / 1.055f, 2.4f); }
            return new Color(L(rgb >> 16), L(rgb >> 8), L(rgb), 0);
        }

        /// <summary>A floating bridge (Nordhordlandsbrua, Bergsøysundbrua): in the sea a concrete pontoon 42 by 20 m across the deck, 3 m out of the water, two short walls up to the girder.</summary>
        static bool Pontoon(Site w, float s, float y0, float y1)
        {
            if ((w.B.Form & 32) == 0 || y1 > 24 || y0 >= 0) return false;
            w.Leg(s, 0, -6, 0, 3, new float2(21, 10), new float2(21, 10), w.Col);
            for (int k = -1; k <= 1; k += 2) w.Leg(s + k * 4, 0, 2.8f, 0, y1, new float2(w.Half * 0.5f, 0.6f), new float2(w.Half * 0.5f, 0.6f), w.Col);
            return true;
        }

        /// <summary>The approach piers: a wall under the girder, or two columns.</summary>
        static void Piers(Site w, Func<float, float> depth, bool columns = false)
        {
            foreach (float at in w.B.Piers)
            {
                float s = w.Free(at, columns ? w.Half * 0.42f : 0, columns ? 0.55f : new float2(w.Half * 0.42f, 0.7f), x => w.Top(x) - depth(x) + 0.1f); if (float.IsNaN(s)) continue;
                float y1 = w.Top(s) - depth(s) + 0.1f, y0 = w.Foot(s, 0);
                if (y1 - y0 < 2.4f) continue;
                if (Pontoon(w, s, y0, y1)) continue;
                if (columns) for (int k = -1; k <= 1; k += 2) w.Leg(s, k * w.Half * 0.42f, y0, k * w.Half * 0.42f, y1, 0.55f, 0.55f, w.Col);
                else w.Leg(s, 0, y0, 0, y1, new float2(w.Half * 0.42f, 0.7f), new float2(w.Half * 0.42f, 0.7f), w.Col);
            }
        }

        static void Light(Site w, float3 top, float height)
        {
            if (height < LightFrom) return;
            w.O.Solid.Box(top, 0.3f, 0.3f, 0.6f, 0, SightMesh.AviationRed);
        }

        /// <summary>How far from the middle the towers' legs stand: as asked, or up to 3 m wider where a road at the deck's end is wider than the deck.</summary>
        static float Wide(Site w, float clear)
        {
            for (float more = 0; more <= 3; more += 0.25f)
            {
                bool hit = false; foreach (float s in w.B.Supports) for (int k = -1; k <= 1; k += 2) { float o = k * (clear + more + 1); hit |= w.LegHits(s, o, w.Top(s) - 3, o, w.Top(s) + 6, new float2(1, 1.3f)); }
                if (!hit) return clear + more;
            }
            return clear;
        }

        static void Suspension(Site w)
        {
            var b = w.B; float s0 = b.Supports[0], s1 = b.Supports[1], span = s1 - s0, mid = (s0 + s1) / 2;
            bool aShape = (b.Form & 1) != 0, truss = (b.Form & 2) != 0;
            float clear = w.Half + Side, girder = math.clamp(span / 400, 1.5f, 3.2f);
            clear = Wide(w, clear);
            float yMid = w.Top(mid) + 2.4f;
            var top = new float[2]; float topOff = 0, lw = 0;
            for (int j = 0; j < 2; j++)
            {
                float s = b.Supports[j], road = w.Top(s); top[j] = b.Tops[j];
                float rise = top[j] - road; lw = math.clamp(rise / 42, 0.7f, 2.4f);
                topOff = aShape ? 1.2f + lw * 0.6f : clear + lw * 0.8f;
                float y0 = w.Foot(s, clear), H = top[j] - y0;
                float atRoad = clear + lw + 0.2f;   // the leg's middle where the deck passes it
                float lean = aShape ? (atRoad - topOff) / rise : 0.02f, foot = (aShape ? topOff : atRoad) + lean * (aShape ? H : math.max(0, road - y0));
                for (int k = -1; k <= 1; k += 2)
                    if (aShape) w.Leg(s, k * foot, y0, k * topOff, top[j], new float2(lw, lw * 1.35f), new float2(lw * 0.8f, lw * 1.1f), w.Col);
                    else { w.Leg(s, k * foot, y0, k * atRoad, road, new float2(lw, lw * 1.35f), new float2(lw, lw * 1.3f), w.Col); w.Leg(s, k * atRoad, road, k * topOff, top[j], new float2(lw, lw * 1.3f), new float2(lw * 0.8f, lw), w.Col); }
                var beam = new float2(lw * 1.1f, lw * 0.8f);
                if (w.Room(s) > girder + 0.2f + 2 * beam.x) w.Across(s, foot * 0.98f, math.max(y0 + 1, road - girder - 0.2f - beam.x), beam, w.Col);
                if (aShape) w.Across(s, topOff + 0.35f * (atRoad - topOff), road + 0.65f * rise, beam * 0.8f, w.Col);
                else
                {
                    w.Across(s, topOff, top[j] - beam.x - 0.6f, beam, w.Col);
                    if (rise > 34) w.Across(s, math.lerp(atRoad, topOff, 0.52f), road + rise * 0.52f, beam * 0.9f, w.Col);
                }
                for (int k = -1; k <= 1; k += 2) { Light(w, w.P(s, k * topOff, top[j]), H); if (aShape) break; }
            }
            // Main cables: a parabola between the tower tops, its low point just over the deck; the backstays straight to their anchorages.
            float r = math.clamp(span * 0.00023f, 0.07f, 0.3f), sag = (top[0] + top[1]) / 2 - yMid;
            float Y(float u) => math.lerp(top[0], top[1], u) - 4 * sag * u * (1 - u);
            float Off(float u) => aShape ? math.lerp(topOff, clear, math.saturate(4 * u * (1 - u) * 1.15f)) : math.lerp(clear, topOff, math.saturate((Y(u) - yMid) / sag));
            int seg = w.Near ? 48 : 24;
            for (int k = -1; k <= 1; k += 2)
            {
                float3 last = w.P(s0, k * Off(0), Y(0));
                for (int i = 1; i <= seg; i++) { float u = (float)i / seg; var p = w.P(math.lerp(s0, s1, u), k * Off(u), Y(u)); w.Bar(w.O.Main, last, p, r, Cable); last = p; }
                for (int e = 0; e < 2; e++) { var t = w.P(b.Supports[e], k * topOff, top[e]); if (Anchor(w, e, t, k * (clear + 1.5f - topOff), 4 * sag / span, out var to)) w.Bar(w.O.Main, t, to, r, Cable); }
                if (!w.Near) continue;
                float gap = math.clamp(span / 60, 8, 20); int n = (int)math.round(span / gap);
                for (int i = 1; i < n; i++)
                {
                    float u = (float)i / n, s = math.lerp(s0, s1, u), y = Y(u), d = w.Top(s) - 0.6f;
                    if (y - d < 0.4f) continue;
                    float3 up = w.P(s, k * Off(u), y), down = w.P(s, k * math.max(clear, w.Edge(s) + Side), d);
                    if (!w.Blocked(up, down)) w.Bar(w.O.Web, up, down, 0.035f + r * 0.08f, Cable);
                }
            }
            if (truss)
            {
                float deep = math.clamp(span / 110, 2.6f, 5);
                Lattice(w, s0, s1, w.Half * 0.86f, deep, deep * 1.7f);   // the hung span only: the side spans are girders on piers
                w.Girder(0, s0, _ => 2f, 0.62f, w.Near ? 20 : 60, w.Col); w.Girder(s0, s1, _ => 1.2f, 0.9f, w.Near ? 20 : 60, w.Col); w.Girder(s1, b.Length, _ => 2f, 0.62f, w.Near ? 20 : 60, w.Col);
                Piers(w, _ => 2f);
            }
            else { w.Girder(0, b.Length, _ => girder, 0.62f, w.Near ? 20 : 60, w.Col); Piers(w, _ => girder); }
        }

        /// <summary>
        /// Where a backstay ends: behind the tower at the slope the cable has over it (never flatter than 1:4), <paramref name="aside"/> m further out than the
        /// tower's top, down to where it meets the ground (unknown: the deck's height) or the deck's edge. Shorter and steeper where it would come
        /// into the room over a road; false when no such place is found.
        /// </summary>
        static bool Anchor(Site w, int end, float3 top, float aside, float slope, out float3 to)
        {
            var b = w.B; float s = b.Supports[end], side = end == 0 ? s : b.Length - s, sign = end == 0 ? -1 : 1, edge = w.Top(end == 0 ? 0 : b.Length) - 0.8f;
            var d = w.Dir(s) * sign; var n = new float2(-d.y, d.x) * sign * aside; float run = (top.y - edge) / math.max(0.25f, slope);
            float3 At(float r, float t) => new float3(top.x + (d.x * r + n.x) * t, top.y + (edge - top.y) * t, top.z + (d.y * r + n.y) * t);
            for (; run > 15; run *= 0.9f)
            {
                float stop = 1;
                for (float t = 0; t < 1.9f; t += 2 / run)
                {
                    var p = At(run, t); float g = w.Ground != null ? w.Ground(p.xz) : float.NaN;
                    if (t > 1 && float.IsNaN(g)) break;   // no ground known: at the deck's height
                    float on = b.Station(b.Origin + new double2(p.x, p.z), out float off);
                    if (on > 0 && on < b.Length && off < w.Half + 3 && p.y < w.Top(on) - 0.8f) { stop = t; break; }   // at the deck's edge
                    if (g > p.y || t * run > side && p.y < edge + 7.5f) { stop = t; break; }   // the hillside; or low over the road behind the bridge, where the hill has not come up to it
                }
                to = At(run, stop);
                if (!w.Blocked(top, to)) return true;
            }
            to = default; return false;
        }

        /// <summary>Two lattice girders hanging under the deck at ±off: chords and a zigzag, with cross frames near.</summary>
        static void Lattice(Site w, float s0, float s1, float off, float deep, float panel)
        {
            int n = math.max(2, (int)math.round((s1 - s0) / panel)); if (!w.Near) n = math.max(2, n / 5);
            Color32 c = Rgb(w.B.Colour);
            for (int k = -1; k <= 1; k += 2)
                for (int i = 0; i < n; i++)
                {
                    float a = math.lerp(s0, s1, (float)i / n), e = math.lerp(s0, s1, (i + 1f) / n), m = (a + e) / 2;
                    float ya = w.Top(a) - 1f, ye = w.Top(e) - 1f, ym = w.Top(m);
                    if (math.min(w.Room(m), math.min(w.Room(a), w.Room(e))) < deep + 0.3f) continue;   // a road close under it: the girder alone
                    w.Bar(w.O.Main, w.P(a, k * off, ya - deep + 1), w.P(e, k * off, ye - deep + 1), 0.24f, c);
                    if (!w.Near) continue;
                    w.Bar(w.O.Web, w.P(a, k * off, ya), w.P(m, k * off, ym - deep), 0.14f, c); w.Bar(w.O.Web, w.P(m, k * off, ym - deep), w.P(e, k * off, ye), 0.14f, c);
                    if (k > 0) w.Bar(w.O.Web, w.P(m, off, ym - deep), w.P(m, -off, ym - deep), 0.12f, c);
                }
        }
        static Color32 Rgb(uint c) => new Color32((byte)(c >> 16), (byte)(c >> 8), (byte)c, 255);

        static void Stayed(Site w)
        {
            var b = w.B; int n = b.Supports.Length; bool aShape = (b.Form & 1) != 0;
            float clear = Wide(w, w.Half + Side), girder = math.clamp(b.Span / 200, 1.6f, 3f);
            for (int j = 0; j < n; j++)
            {
                float s = b.Supports[j], road = w.Top(s), top = b.Tops[math.min(j, b.Tops.Length - 1)], rise = top - road, lw = math.clamp(rise / 38, 0.6f, 2.2f);
                float y0 = w.Foot(s, clear), H = top - y0, atRoad = clear + lw + 0.2f, topOff = aShape ? lw * 0.7f : clear + lw * 0.8f;
                if (aShape)
                {
                    // An A: the legs meet at 0.72 of the height over the road; one mast above, where the stays are.
                    float meet = road + rise * 0.7f, slope = (atRoad - topOff) / (meet - road), foot = math.min(atRoad + slope * (road - y0), atRoad * 1.6f);
                    for (int k = -1; k <= 1; k += 2)
                    {
                        w.Leg(s, k * foot, y0, k * atRoad, road, new float2(lw, lw * 1.4f), new float2(lw * 0.9f, lw * 1.3f), w.Col);
                        w.Leg(s, k * atRoad, road, k * topOff, meet, new float2(lw * 0.9f, lw * 1.3f), new float2(lw * 0.7f, lw * 1.2f), w.Col);
                    }
                    w.Leg(s, 0, meet - lw, 0, top, new float2(lw * 1.35f, lw * 1.2f), new float2(lw * 0.9f, lw), w.Col);
                    if (w.Room(s) > girder + 0.2f + 2 * lw) w.Across(s, foot * 0.97f, math.max(y0 + 1, road - girder - 0.2f - lw), new float2(lw, lw * 0.8f), w.Col);
                }
                else
                {
                    for (int k = -1; k <= 1; k += 2) w.Leg(s, k * atRoad, y0, k * topOff, top, new float2(lw, lw * 1.35f), new float2(lw * 0.75f, lw), w.Col);
                    if (w.Room(s) > girder + 0.2f + 2 * lw) w.Across(s, atRoad, math.max(y0 + 1, road - girder - 0.2f - lw), new float2(lw, lw * 0.8f), w.Col);
                    if (rise > 24) w.Across(s, topOff + 0.1f, road + rise * 0.62f, new float2(lw * 0.9f, lw * 0.7f), w.Col);
                }
                for (int k = -1; k <= 1; k += 2) { Light(w, w.P(s, aShape ? 0 : k * topOff, top), H); if (aShape) break; }
                // Stays in a fan to both sides: to the middle between two pylons, over the whole span from a single one.
                for (int dir = -1; dir <= 1; dir += 2)
                {
                    float next = dir > 0 ? (j + 1 < n ? (b.Supports[j + 1] - s) / 2 : b.Length - s) : (j > 0 ? (s - b.Supports[j - 1]) / 2 : s);
                    float reach = math.min(next - 2, n == 1 ? b.Span : b.Span * 0.5f);
                    if (reach < 8) continue;
                    float gap = math.clamp(b.Span / 32, 7, 16); int m = math.max(2, (int)(reach / gap)); if (!w.Near) m = math.max(3, m / 2);
                    for (int i = 1; i <= m; i++)
                    {
                        float u = (float)i / m, d = reach * u, yt = math.lerp(road + rise * 0.7f, top - 1.5f, u);
                        for (int k = -1; k <= 1; k += 2)
                        {
                            float3 from = w.P(s, aShape ? k * 0.3f : k * topOff, yt), to = w.P(s + dir * d, k * math.max(clear, w.Edge(s + dir * d) + Side), w.Top(s + dir * d) - 0.6f);
                            if (!w.Blocked(from, to)) w.Bar(w.O.Main, from, to, 0.075f, Cable);   // on a bend a long stay would cross the lanes
                        }
                    }
                }
            }
            w.Girder(0, b.Length, _ => girder, 0.7f, w.Near ? 20 : 50, w.Col);
            Piers(w, _ => girder);
        }

        /// <summary>The haunched girder's depth (m) at a station: span/18 over the main piers, span/45 in the middle, a parabola between; the side spans run out at 0.55 of the main span.</summary>
        public static float Haunch(BridgeSpec b, float s)
        {
            float over = math.max(3, b.Span / 18), mid = math.max(1.7f, b.Span / 45), best = mid;
            for (int j = 0; j < b.Supports.Length; j++)
            {
                float d = s - b.Supports[j]; bool inner = d > 0 ? j + 1 < b.Supports.Length : j > 0;
                float t = math.saturate(1 - math.abs(d) / (inner ? b.Span / 2 : b.Span * 0.5f)); best = math.max(best, mid + (over - mid) * t * t);
            }
            return best;
        }

        static void Box(Site w)
        {
            var b = w.B; float web = b.Half > 7 ? 0.5f : 0.6f, span = b.Span;
            float D(float s) => Haunch(b, s);
            float s0 = math.max(0, b.Supports[0] - 0.5f * span), s1 = math.min(b.Length, b.Supports[b.Supports.Length - 1] + 0.5f * span);
            w.Girder(0, s0, D, web, w.Near ? 20 : 60, w.Col);
            w.Girder(s0, s1, D, web, span / (w.Near ? 24 : 12), w.Col);
            w.Girder(s1, b.Length, D, web, w.Near ? 20 : 60, w.Col);
            float th = math.clamp(span / 75, 0.8f, 2.2f), hw = w.Half * web;
            foreach (float at in b.Supports)
            {
                float s = w.Free(at, 0, new float2(hw * 1.02f, (b.Form & 1) != 0 ? 3.4f : th * 1.15f), x => w.Top(x) - D(x) + 0.3f); if (float.IsNaN(s)) continue;
                float y1 = w.Top(s) - D(s) + 0.3f, y0 = w.Foot(s, 0);
                if (y1 - y0 < 1) continue;
                if ((b.Form & 1) != 0)   // Tromsøbrua: two leaves on a caisson at the water
                {
                    for (int k = -1; k <= 1; k += 2) w.Leg(s + k * 2.6f, 0, y0, 0, y1, new float2(hw, 0.75f), new float2(hw, 0.6f), w.Col);
                    var d = w.Dir(s); float g = math.max(y0 + 2, 0); if (!w.LegHits(s, 0, y0, 0, g + 1.6f, new float2(hw + 2.2f, 6))) w.Beam(w.P(s, 0, y0), w.P(s, 0, g + 1.6f), new float3(-d.y, 0, d.x), new float2(hw + 2.2f, 6), new float2(hw + 2.2f, 6), w.Col);
                }
                else w.Leg(s, 0, y0, 0, y1, new float2(hw * 1.02f, th * 1.15f), new float2(hw, th), w.Col);
            }
            Piers(w, D, (b.Form & 1) != 0);
        }

        static void Arch(Site w)
        {
            var b = w.B; int pos = b.Form & 3; bool ribTruss = (b.Form & 4) != 0, network = (b.Form & 8) != 0, single = (b.Form & 16) != 0, stone = b.Colour == 0x8c8a82;
            float s0 = b.Supports[0], s1 = b.Supports[1], span = s1 - s0, mid = (s0 + s1) / 2, road = w.Top(mid), girder = math.clamp(span / 90, 1.2f, 2.2f);
            float rd = math.clamp(span / (pos == 2 ? 90 : 65), 0.45f, 2.1f), rw = single ? 1.5f : rd * 0.8f;   // the rib's half depth and width
            float crown = pos == 0 ? road - girder - rd * 0.5f : b.Tops[0] - rd;
            float low = math.max(w.Foot(s0, 0), w.Foot(s1, 0)) + 2.5f;
            float onDeck = math.min(w.Top(s0), w.Top(s1)) + rd * 0.4f, spring = pos == 2 ? onDeck : pos == 0 ? math.max(low, crown - span / 4.2f) : math.max(1, road - (crown - road) * 1.1f);   // half through: the rib comes out of the hillside
            float off = single ? 0 : pos == 0 ? w.Half * 0.62f : w.Half + Side + rw + 0.15f;
            float Y(float u) => spring + (crown - spring) * 4 * u * (1 - u);
            if (pos == 1 && w.Near)   // a low bridge over a road (the timber arches over the E6): the ribs stand on the deck's ends, not beside the lanes below
                for (int i = 0; i < 24 && spring < road - 1; i++) { float u = i / 24f; for (int k = -1; k <= 1; k += 2) if (Y(u) < w.Top(math.lerp(s0, s1, u)) - 1 && w.Blocked(w.P(math.lerp(s0, s1, u), k * off, Y(u) - rd), w.P(math.lerp(s0, s1, u + 1 / 24f), k * off, Y(u + 1 / 24f) - rd))) spring = onDeck; }
            if (pos != 0 && w.Roads != null && !stone && !single)   // the ribs' ends hang a little under the deck beside it: up, clear of a road that passes close below
                for (int k = 0; k < 8 && RibHits(); k++) { spring += 0.25f; crown += 0.25f; }
            bool RibHits()
            {
                for (int i = 0; i <= 96; i++)
                {
                    float u = i / 96f, su = math.lerp(s0, s1, u), low = Y(u) - rd * (1 + 0.35f * math.abs(1 - 2 * u)); if (low > w.Top(su)) continue;
                    for (int k = -1; k <= 1; k += 2) for (int e = -1; e <= 1; e++) if (w.InCar(w.P(su, k * off + e * rw, low))) return true;
                }
                return false;
            }
            int n = w.Near ? 28 : 16; Color32 c = Rgb(b.Colour);
            if (stone)
            {
                // A masonry vault: the walls filled up to the deck.
                for (int i = 0; i < n; i++)
                {
                    float u0 = (float)i / n, u1 = (i + 1f) / n, a = math.lerp(s0, s1, u0), e = math.lerp(s0, s1, u1), h = w.Half - 0.1f, ya = Y(u0) - 0.4f, ye = Y(u1) - 0.4f;
                    for (int k = -1; k <= 1; k += 2) { float l = k > 0 ? a : e, r = k > 0 ? e : a; w.Face(w.P(l, k * h, k > 0 ? ya : ye), w.P(l, k * h, w.Top(l) - 0.4f), w.P(r, k * h, w.Top(r) - 0.4f), w.P(r, k * h, k > 0 ? ye : ya), w.Col); }
                    w.Face(w.P(a, h, ya), w.P(e, h, ye), w.P(e, -h, ye), w.P(a, -h, ya), w.Col * 0.7f);
                }
                w.Girder(0, s0, _ => 3f, 0.98f, 20, w.Col); w.Girder(s1, b.Length, _ => 3f, 0.98f, 20, w.Col);
                foreach (float s in b.Supports) w.Leg(s, 0, w.Foot(s, 0), 0, w.Top(s) - 1, new float2(w.Half - 0.05f, 1.6f), new float2(w.Half - 0.05f, 1.3f), w.Col);
                Piers(w, _ => 2.9f);
                return;
            }
            float deep = ribTruss ? span / 38 : 0;
            for (int k = -1; k <= 1; k += 2)
            {
                float o = k * off;
                for (int i = 0; i < n; i++)
                {
                    float u0 = (float)i / n, u1 = (i + 1f) / n, a = math.lerp(s0, s1, u0), e = math.lerp(s0, s1, u1);
                    float3 p = w.P(a, o, Y(u0)), q = w.P(e, o, Y(u1)); var d = w.Dir(mid); var side = new float3(-d.y, 0, d.x);
                    float t0 = 1 + 0.35f * math.abs(1 - 2 * u0), t1 = 1 + 0.35f * math.abs(1 - 2 * u1);   // thicker to the springings
                    if (!ribTruss) { w.Beam(p, q, side, new float2(rw, rd * t0), new float2(rw, rd * t1), w.Col); continue; }
                    float3 up0 = new float3(0, deep * t0, 0), up1 = new float3(0, deep * t1, 0); var h = new float2(0.32f, 0.32f);
                    w.Beam(p, q, side, h, h, w.Col); w.Beam(p - up0, q - up1, side, h, h, w.Col);
                    if (w.Near) { w.Bar(w.O.Web, p, q - up1, 0.14f, c); w.Bar(w.O.Web, p - up0, p, 0.14f, c); }
                }
                if (single) break;
            }
            // Hangers down to the deck where the rib is over it, columns from the rib where it is under it.
            int m = math.max(6, (int)math.round(span / math.clamp(span / 16, 5, 13)));
            for (int i = 1; i < m; i++)
            {
                float u = (float)i / m, s = math.lerp(s0, s1, u), y = Y(u) - (ribTruss ? deep : 0), t = w.Top(s);
                for (int k = -1; k <= 1; k += 2)
                {
                    float o = k * off, edge = single ? k * 1.2f : k * (w.Half + Side);
                    if (y > t + 1.5f)
                    {
                        if (!w.Near) continue;
                        if (network) for (int g = -1; g <= 1; g += 2) { float s2 = s + g * span / m * 1.6f; if (s2 > s0 && s2 < s1) w.Bar(w.O.Web, w.P(s, o, y), w.P(s2, edge, w.Top(s2) - 0.6f), 0.045f, Cable); }
                        else w.Bar(w.O.Web, w.P(s, o, y), w.P(s, edge, t - 0.6f), 0.05f, Cable);
                    }
                    else if (y < t - girder - 1.2f && (w.Near || i % 2 == 0)) w.Leg(s, o, y, pos == 0 ? o : k * w.Half * 0.7f, t - 1.1f, new float2(0.45f, 0.35f), new float2(0.45f, 0.35f), w.Col);
                }
                // Bracing between two ribs, well over the road.
                if (pos != 0 && !single && i % (network ? 3 : 2) == 0 && y - 0.6f > t + Clear) w.Across(s, off, y + rd * 0.3f, new float2(0.35f, 0.4f), w.Col);
            }
            foreach (float s in b.Supports)
            {
                float top = pos == 2 ? w.Top(s) - girder : spring;
                if (pos != 2) for (int k = -1; k <= 1; k += 2) { float y0 = math.min(w.Foot(s, k * off), spring - 3), hx = w.Slim(s, k * off, y0, spring + 0.5f, new float2(rw + 0.8f, rd + 1.4f)); w.Leg(s, k * off, y0, k * off, spring + 0.5f, new float2(hx, rd + 1.4f), new float2(math.min(hx, rw + 0.4f), rd + 0.8f), w.Col); if (single) break; }
                if (s > 6 && s < b.Length - 6 || pos == 2) { float hw = w.Half * (pos == 2 ? 0.95f : 0.5f), at = w.Free(s, 0, new float2(hw, 0.8f), x => w.Top(x) - girder + 0.1f); if (float.IsNaN(at)) { hw *= 0.5f; at = w.Free(s, 0, new float2(hw, 0.8f), x => w.Top(x) - girder + 0.1f); } float y0 = float.IsNaN(at) ? 0 : w.Foot(at, 0); if (!float.IsNaN(at) && w.Top(at) - girder - y0 > 2.4f) w.Leg(at, 0, y0, 0, w.Top(at) - girder + 0.1f, new float2(hw, 0.8f), new float2(hw, 0.7f), w.Col); }
            }
            w.Girder(0, b.Length, _ => girder, 0.72f, w.Near ? 15 : 40, w.Col);
            Piers(w, _ => girder);
        }

        static void Truss(Site w)
        {
            var b = w.B; bool through = (b.Form & 1) != 0; Color32 c = Rgb(b.Colour); int spans = b.Supports.Length - 1;
            bool timber = b.Colour == 0x6b543c; float bar = timber ? 0.3f : 0.2f;
            for (int j = 0; j < spans; j++)
            {
                float s0 = b.Supports[j], s1 = b.Supports[j + 1], span = s1 - s0;
                if (!through) { Lattice(w, s0, s1, w.Half * 0.8f, math.clamp(span / 10, 2.6f, 7), math.clamp(span / 10, 2.6f, 7)); continue; }
                float off = w.Half + Side + 0.1f, end = math.min(5.8f, span / 8 + 3), high = math.max(end, math.clamp(span / 7.5f, 6.2f, 11));
                int n = math.max(4, (int)math.round(span / 7.5f)); n += n & 1;
                float H(int i) => i == 0 || i == n ? 0 : end + (high - end) * 4 * ((float)i / n) * (1 - (float)i / n);
                for (int k = -1; k <= 1; k += 2)
                    for (int i = 0; i < n; i++)
                    {
                        float a = math.lerp(s0, s1, (float)i / n), e = math.lerp(s0, s1, (i + 1f) / n), ya = w.Top(a) - 0.5f, ye = w.Top(e) - 0.5f;
                        w.Bar(w.O.Main, w.P(a, k * off, ya), w.P(e, k * off, ye), bar * 1.2f, c);
                        w.Bar(w.O.Main, w.P(a, k * off, ya + H(i)), w.P(e, k * off, ye + H(i + 1)), bar * 1.3f, c);
                        if (!w.Near) continue;
                        if (i > 0) w.Bar(w.O.Web, w.P(a, k * off, ya), w.P(a, k * off, ya + H(i)), bar * 0.8f, c);
                        if (i > 0 && i < n - 1) { if (i < n / 2) w.Bar(w.O.Web, w.P(a, k * off, ya + H(i)), w.P(e, k * off, ye), bar * 0.7f, c); else w.Bar(w.O.Web, w.P(a, k * off, ya), w.P(e, k * off, ye + H(i + 1)), bar * 0.7f, c); }
                        if (k > 0 && i > 0 && H(i) - 0.5f > Clear) w.Bar(w.O.Web, w.P(a, off, ya + H(i)), w.P(a, -off, ya + H(i)), bar * 0.8f, c);
                    }
            }
            w.Girder(0, b.Length, _ => 1.15f, 0.9f, w.Near ? 20 : 60, w.Col);
            float deep(float s) { if (through) return 1.1f; for (int j = 0; j < spans; j++) if (s > b.Supports[j] - 1 && s < b.Supports[j + 1] + 1) return math.clamp((b.Supports[j + 1] - b.Supports[j]) / 10, 2.6f, 7); return 1.1f; }
            var stone = Lin(0x9a978f);
            foreach (float s in b.Supports)
            {
                if (s < 4 || s > b.Length - 4 || w.LegHits(s, 0, w.Foot(s, 0), 0, w.Top(s) - deep(s), new float2(w.Half * 0.95f, 1.1f))) continue;
                float y1 = w.Top(s) - deep(s) + 0.1f, y0 = w.Foot(s, 0);
                if (Pontoon(w, s, y0, y1)) continue;
                if (y1 - y0 > 1) w.Leg(s, 0, y0, 0, y1, new float2(w.Half * 0.95f, 1.1f), new float2(w.Half * 0.9f, 0.9f), stone);
            }
            Piers(w, deep);
        }

        /// <summary>Gamle Bybro, Trondheim: a timber deck on stone piers and the two red gates ("Lykkens portal") that once held the lifting gear.</summary>
        static void Gates(Site w)
        {
            var b = w.B; var stone = Lin(0x8c8a82); var red = w.Col; var dark = Lin(0x4a3a2c); Color32 c = Rgb(b.Colour);
            w.Girder(0, b.Length, _ => 1.5f, 0.95f, 10, dark);
            foreach (float s in b.Supports) { float y0 = w.Foot(s, 0); w.Leg(s, 0, y0, 0, w.Top(s) - 1.4f, new float2(w.Half + 0.9f, 1.7f), new float2(w.Half + 0.3f, 1.2f), stone); }
            float off = w.Half + Side + 0.1f;
            for (int g = 0; g < b.Supports.Length; g += b.Supports.Length - 1)
            {
                float s = b.Supports[g];
                for (int e = -1; e <= 1; e += 2)
                {
                    float at = s + e * 1.7f, road = w.Top(at); const float H = 7.4f;
                    for (int k = -1; k <= 1; k += 2)
                    {
                        w.Leg(at, k * off, road - 1.2f, k * off, road + H, new float2(0.24f, 0.24f), new float2(0.2f, 0.2f), red);
                        w.Beam(w.P(at, k * off, road + H), w.P(at, k * off, road + H + 1.3f), new float3(1, 0, 0), 0.26f, 0.03f, red);   // a spire on each post
                        // A pointed arch between the posts, the crown over the road's clearance.
                        for (int i = 0; i < 4; i++) { float u0 = i / 4f, u1 = (i + 1) / 4f; float X(float u) => off * (1 - u * u); float Yy(float u) => road + 4.7f + 2f * math.sqrt(u); w.Bar(w.O.Main, w.P(at, k * X(u0), Yy(u0)), w.P(at, k * X(u1), Yy(u1)), 0.13f, c); }
                        w.Beam(w.P(at, k * off, road + H - 0.3f), w.P(at, 0, road + H + 1.5f), new float3(0, 1, 0), 0.16f, 0.16f, red);   // the gable
                    }
                    w.Across(at, off, road + H - 0.4f, new float2(0.2f, 0.18f), red); w.Across(at, off, road + H - 1.2f, new float2(0.12f, 0.12f), red);
                }
                for (int k = -1; k <= 1; k += 2)
                {
                    float3 L(float ds, float y) => w.P(s + ds, k * off, w.Top(s) + y);
                    foreach (float y in new[] { 1.1f, 4.2f, 7.1f }) w.Bar(w.O.Main, L(-1.7f, y), L(1.7f, y), 0.12f, c);
                    w.Bar(w.O.Web, L(-1.7f, 1.1f), L(1.7f, 4.2f), 0.09f, c); w.Bar(w.O.Web, L(1.7f, 1.1f), L(-1.7f, 4.2f), 0.09f, c);
                    w.Bar(w.O.Web, L(-1.7f, 4.2f), L(1.7f, 7.1f), 0.09f, c); w.Bar(w.O.Web, L(1.7f, 4.2f), L(-1.7f, 7.1f), 0.09f, c);
                }
            }
            Piers(w, _ => 1.4f);
        }
    }
}

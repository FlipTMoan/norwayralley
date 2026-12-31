using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>
    /// Where a bridge's railings stand (owner 2026-12-26, Ring 3 over Gjerdrums vei: "Bridge at point is a mess"): one along each outer edge over the whole deck and <see cref="Past"/> m on along the road beyond
    /// its end, where it runs down into the ground. Two decks beside each other (their edges within <see cref="Gap"/> m, about one height) are one bridge: they share one rail midway instead of one each 0.2 m
    /// apart, and the slab goes on to it; none where that would stand on a lane (decks that merge), nor on another road at the deck's height (Tromsa bru, 2026-12-15).
    /// A rail keeps cars from a drop: on another road's shoulder it stands only where the two surfaces are more than <see cref="Level"/> apart, and then at its own road's edge, not over the other's shoulder
    /// (owner's rule, 2026-12-28; <see cref="Fit"/>). A deck's own edge with a drop always has one.
    /// </summary>
    public sealed class DeckRails
    {
        /// <summary>One bridge: the decks' edges are at most this far apart (m) and their heights this much; a rail stands this far from a lane.</summary>
        public const float Gap = 1.5f, Level = 1f, LaneClear = 0.25f;
        /// <summary>Metres of rail beyond a deck's end.</summary>
        public const float Past = 12f;
        const float Inset = 0.12f, Cell = 20, Stub = 8;

        /// <summary>A piece between two samples: plan points of the rail, deck top heights, the outward normals, the rail's height at the ends (1 whole, 0 in the ground), how far the slab is widened to it.</summary>
        public struct Piece { public float2 A, B, Na, Nb; public float Ya, Yb, Ha, Hb, Fill; public bool OnDeck, Shared, Drawn; public int Line, Along; }

        readonly List<RoadPolyline> lines; readonly double2 o;
        readonly RibbonMesh.SegCells cells = new RibbonMesh.SegCells();   // (run, piece), outside the managed heap; it was a list for every cell (2026-12-31)

        public DeckRails(List<RoadPolyline> lines, double2 origin)
        {
            this.lines = lines; o = origin;
            for (int round = 0; round < 2; round++)
            {
                for (int li = 0; li < lines.Count; li++)
                {
                    var s = lines[li].Samples; if (s == null) continue;
                    float r = RoadConstants.DeckHalf(lines[li].Lanes.Half) + Gap;
                    for (int i = 0; i + 1 < s.Count; i++)
                    {
                        if (s[i].Tunnel) continue;
                        float2 a = At(s, i), b = At(s, i + 1), lo = math.min(a, b) - r, hi = math.max(a, b) + r;
                        for (int x = (int)math.floor(lo.x / Cell); x <= (int)math.floor(hi.x / Cell); x++)
                            for (int y = (int)math.floor(lo.y / Cell); y <= (int)math.floor(hi.y / Cell); y++)
                                if (round == 0) cells.Count(RibbonMesh.GridKey(x, y)); else cells.Put(RibbonMesh.GridKey(x, y), li, i);
                    }
                }
                if (round == 0) cells.Ready();
            }
        }

        /// <summary>Asked no more: its store is given back.</summary>
        public void Free() => cells.Clear();

        float2 At(List<RoadSample> s, int i) => (float2)(s[i].P - o);
        static float2 Normal(float2 d) { d = math.normalizesafe(d, new float2(0, 1)); return new float2(-d.y, d.x); }

        /// <summary>The railings of a span, both sides; past its ends where <paramref name="startOpen"/> / <paramref name="endOpen"/> (an abutment, not a cut or the next deck).</summary>
        public List<Piece> Of(int me, BridgeSpan sp, bool startOpen, bool endOpen)
        {
            var s = lines[me].Samples; float W = RoadConstants.DeckHalf(lines[me].Lanes.Half); var list = new List<Piece>();
            float2 N(int i) => Normal(At(s, math.min(sp.I1, i + 1)) - At(s, math.max(sp.I0, i - 1)));
            for (int side = -1; side <= 1; side += 2)
            {
                bool first = false, last = false; int from = list.Count;
                for (int i = sp.I0; i < sp.I1; i++)
                {
                    float2 a = At(s, i), b = At(s, i + 1), na = N(i) * side, nb = N(i + 1) * side; if (math.distance(a, b) < 1e-3f) continue;
                    float ya = s[i].RoadY, yb = s[i + 1].RoadY;
                    var kind = Kind(me, (a + b) / 2, math.normalizesafe(na + nb), (ya + yb) / 2, W, out float off, out bool mine);
                    var p = new Piece { Na = na, Nb = nb, Ya = RoadConstants.DeckTop(ya), Yb = RoadConstants.DeckTop(yb), Ha = 1, Hb = 1, OnDeck = true, Line = me, Along = me, Drawn = true };
                    float oa = W - Inset, ob = oa;
                    if (kind == Side.Shared)
                    {
                        oa = Kind(me, a, na, ya, W, out float at, out _) == Side.Shared ? at : off; ob = Kind(me, b, nb, yb, W, out at, out _) == Side.Shared ? at : off;
                        p.Shared = true; p.Drawn = mine; p.Fill = math.max(0, math.max(oa, ob) - W);
                    }
                    p.A = a + na * oa; p.B = b + nb * ob; list.Add(p);   // (where it stands in another road's way, Fit takes that part out)
                    if (kind == Side.Own) { if (i == sp.I0) first = true; if (i == sp.I1 - 1) last = true; }
                }
                // Two decks of one bridge seldom end at the same metre: no stub of a rail of its own where one is a few metres longer (Ring 3: 3 m).
                if (list.FindIndex(from, p => p.Shared) >= 0)
                    for (int a = from; a < list.Count;)
                    {
                        int b = a; float len = 0; while (b < list.Count && list[b].Shared == list[a].Shared) { len += math.distance(list[b].A, list[b].B); b++; }
                        bool beside = !list[a].Shared && len < Stub; for (int k = a; beside && k < b; k++) beside = OnRoad(me, -1, (list[k].A + list[k].B) / 2, (list[k].Ya + list[k].Yb) / 2 - RoadConstants.DeckTop(0), Gap);   // the other's road goes on there: no drop
                        if (!beside) { a = b; continue; }
                        if (a == from) first = false; if (b == list.Count) last = false; list.RemoveRange(a, b - a);
                    }
                if (first && startOpen) Beyond(me, sp.I0, -1, side, W, list);
                if (last && endOpen) Beyond(me, sp.I1, 1, side, W, list);
            }
            return list;
        }

        /// <summary>The parts of a rail piece that keep a car from a drop: not where another road's lanes or shoulder lie within <see cref="Level"/> of its height under it. On a deck the rest of the piece stands
        /// (two arms that part leave a notch between them: Nylandsveien 59.91235, 10.75838, 5.6 m over the street); past its end the whole piece is left out. Where the other road lies further down or up, the rail
        /// is moved in to the edge of its own road's shoulder.</summary>
        public static void Fit(in Piece p, RoadRoom room, float half, List<Piece> into)
        {
            var q = p; int m = math.max(1, (int)math.ceil(math.distance(p.A, p.B) / 0.5f)), from = -1, first = into.Count; float inward = RoadConstants.DeckHalf(half) - Inset - RoadConstants.FlatHalf(half);
            float Apart(float2 at, float f) => room.Apart(at, math.lerp(q.Ya, q.Yb, f) - RoadConstants.DeckTop(0), q.Line, q.Along, q.OnDeck ? RoadRoom.OverLane : RoadRoom.High);   // past the deck's end nothing carries it over a lane
            // Each end by itself, so the next piece, which asks the same point, goes on from it.
            float2 Stand(float f, float2 n) { var at = math.lerp(q.A, q.B, f); return !q.Shared && !float.IsPositiveInfinity(Apart(at, f)) && Apart(at - n * inward, f) > Level ? at - n * inward : at; }
            for (int k = 0; k <= m + 1; k++)
            {
                bool free = k <= m && Apart(math.lerp(p.A, p.B, k / (float)m), k / (float)m) > Level;
                if (free) { if (from < 0) from = k; continue; }
                if (k <= m && !p.OnDeck) { into.RemoveRange(first, into.Count - first); return; }
                if (from >= 0 && k - 1 > from)
                {
                    float a = from / (float)m, b = (k - 1) / (float)m; var r = p; r.Fill = 0; r.Na = math.normalizesafe(math.lerp(p.Na, p.Nb, a)); r.Nb = math.normalizesafe(math.lerp(p.Na, p.Nb, b));
                    r.A = Stand(a, r.Na); r.B = Stand(b, r.Nb); r.Ya = math.lerp(p.Ya, p.Yb, a); r.Yb = math.lerp(p.Ya, p.Yb, b); r.Ha = math.lerp(p.Ha, p.Hb, a); r.Hb = math.lerp(p.Ha, p.Hb, b); into.Add(r);
                }
                from = -1;
            }
        }

        enum Side { None, Own, Shared }

        /// <summary>What stands at a deck's edge: its own rail, one shared with the deck beside it (<paramref name="off"/> m from the centre line; <paramref name="mine"/>: this deck draws it), or none.</summary>
        Side Kind(int me, float2 p, float2 n, float y, float W, out float off, out bool mine)
        {
            off = W - Inset; mine = true; float half = lines[me].Lanes.Half, best = float.PositiveInfinity; int by = -1; var q = p + n * off;
            if (cells.TryGetValue(CellOf(q), out var l))
                foreach (var (li, k) in l)
                {
                    if (li == me) continue;
                    var s = lines[li].Samples; if (!s[k].Bridge || !s[k + 1].Bridge) continue;
                    float2 a = At(s, k), ab = At(s, k + 1) - a; float l2 = math.lengthsq(ab); if (l2 < 1e-6f) continue;
                    float raw = math.dot(p - a, ab) / l2, t = math.saturate(raw); if (raw < -0.05f || raw > 1.05f) continue;
                    var to = a + ab * t - p; float d = math.length(to);
                    if (d < 0.5f || math.dot(to, n) < 0.9f * d || math.abs(math.lerp(s[k].RoadY, s[k + 1].RoadY, t) - y) > Level || d - W - RoadConstants.DeckHalf(lines[li].Lanes.Half) > Gap) continue;
                    // A slip road that has just left lies wholly within this deck: its edge is on this deck (OnRoad: no rail of its own), so the rail is this one's (E18 at Drammen, 59.62282, 10.19574: neither had one).
                    if (d + RoadConstants.DeckHalf(lines[li].Lanes.Half) - Inset < W - 0.3f) continue;
                    if (d < best) { best = d; by = li; }
                }
            if (by >= 0)
            {
                float other = lines[by].Lanes.Half; off = (best + W - RoadConstants.DeckHalf(other)) / 2;
                mine = lines[me].Id < lines[by].Id || lines[me].Id == lines[by].Id && me < by;
                return math.min(off - half, best - off - other) >= LaneClear ? Side.Shared : Side.None;
            }
            return OnRoad(me, -1, q, y) ? Side.None : Side.Own;
        }

        static long CellOf(float2 q) => RibbonMesh.GridKey((int)math.floor(q.x / Cell), (int)math.floor(q.y / Cell));

        /// <summary>On another road's band at this height (0.3 m within its edge).</summary>
        bool OnRoad(int me, int mine, float2 q, float y, float more = -0.3f, int nor = -1)
        {
            if (!cells.TryGetValue(CellOf(q), out var l)) return false;
            foreach (var (li, k) in l)
            {
                if (li == me || li == mine || li == nor) continue;
                var s = lines[li].Samples; float2 a = At(s, k), ab = At(s, k + 1) - a; float l2 = math.lengthsq(ab), t = l2 > 1e-6f ? math.dot(q - a, ab) / l2 : -1;
                if (t < -0.02f || t > 1.02f) continue;   // before or behind it: the same road's next stretch, perhaps wider (Ring 3 had no rail on the deck's first 8 m)
                float half = s[k].Bridge && s[k + 1].Bridge ? RoadConstants.DeckHalf(lines[li].Lanes.Half) : RoadConstants.FlatHalf(lines[li].Lanes.Half);
                if (math.distance(q, a + t * ab) < half + more && math.abs(math.lerp(s[k].RoadY, s[k + 1].RoadY, t) - y) <= Level) return true;
            }
            return false;
        }

        /// <summary>A rail from <paramref name="p"/> to <paramref name="q"/> would stand across another road at its height: the points of <see cref="OnRoad"/> lie 5 m apart, a narrow road passed between them (109 in the country, scan 2026-12-27).</summary>
        bool Blocks(int me, int mine, float2 p, float2 q, float yp, float yq)
        {
            for (int c = 0; c < 2; c++)
            {
                if (c == 1 && CellOf(p) == CellOf(q) || !cells.TryGetValue(CellOf(c == 0 ? p : q), out var l)) continue;
                foreach (var (li, k) in l)
                {
                    if (li == me || li == mine) continue;
                    var s = lines[li].Samples; float2 a = At(s, k), v = At(s, k + 1) - a, u = q - p, w = a - p; float den = u.x * v.y - u.y * v.x; if (math.abs(den) < 1e-6f) continue;
                    float t = (w.x * v.y - w.y * v.x) / den, r = (w.x * u.y - w.y * u.x) / den;
                    if (t >= 0 && t <= 1 && r >= 0 && r <= 1 && math.abs(math.lerp(s[k].RoadY, s[k + 1].RoadY, r) - math.lerp(yp, yq, t)) <= Level) return true;
                }
            }
            return false;
        }

        /// <summary>The line whose deck begins at a point, −1 for none.</summary>
        int DeckFrom(int not, int nor, double2 p)
        {
            for (int li = 0; li < lines.Count; li++)
            {
                var t = lines[li].Samples; if (li == not || li == nor || t == null || t.Count < 2) continue; int n = t.Count - 1;
                if (t[0].Bridge && t[1].Bridge && math.distance(t[0].P, p) < 0.5 || t[n].Bridge && t[n - 1].Bridge && math.distance(t[n].P, p) < 0.5) return li;
            }
            return -1;
        }

        /// <summary>The rail on beyond a deck's end, along the road that goes on straight (this run, or the next way's), the last piece down into the ground; it stops at another road.</summary>
        void Beyond(int me, int end, int dir, int side, float W, List<Piece> list)
        {
            var s = lines[me].Samples; int line = me, i = end, step = dir; float2 at = At(s, end), into = at - At(s, end - dir);
            if (i + dir < 0 || i + dir >= s.Count)
            {
                line = -1; float best = 0.82f;   // 35°
                for (int li = 0; li < lines.Count; li++)
                {
                    var t = lines[li].Samples; if (li == me || t == null || t.Count < 2) continue;
                    foreach (int e in new[] { 0, t.Count - 1 })
                    {
                        int d = e == 0 ? 1 : -1; if (math.distance(t[e].P, s[end].P) > 0.5 || t[e + d].Bridge || t[e].Tunnel) continue;
                        float c = math.dot(math.normalizesafe(into), math.normalizesafe(At(t, e + d) - At(t, e))); if (c > best) { best = c; line = li; i = e; step = d; }
                    }
                }
                if (line < 0) return;
                s = lines[line].Samples;
            }
            // Another deck within twice that: one rail over the road between them, drawn by the deck of the lower way.
            float past = Past; bool between = false; int next = -1;
            {
                float gap = 0; int k = i, other = -1;
                for (; gap <= 2 * Past; k += step)
                {
                    int to = k + step; if (to < 0 || to >= s.Count) { other = DeckFrom(line, me, s[k].P); break; }
                    if (s[k].Bridge && s[to].Bridge && (line != me || k != end)) { other = line; break; }
                    gap += math.distance(At(s, k), At(s, to));
                }
                if (other >= 0 && gap <= 2 * Past)
                {
                    if (gap < 0.5f || lines[other].Id < lines[me].Id || lines[other].Id == lines[me].Id && dir < 0) return;
                    past = gap; between = true; next = other;
                }
            }
            var pts = new List<(float2 p, float y)> { (at, lines[me].Samples[end].RoadY) }; float run = 0;
            for (int k = i + step; k >= 0 && k < s.Count && run < past - 0.05f; k += step)
            {
                if (s[k].Bridge && !between || s[k].Tunnel || s[k].Covered) break;
                var p = At(s, k); float len = math.distance(p, pts[pts.Count - 1].p); if (len < 0.05f) continue;
                float y = s[k].RoadY; if (run + len > past) { float f = (past - run) / len; p = math.lerp(pts[pts.Count - 1].p, p, f); y = math.lerp(pts[pts.Count - 1].y, y, f); len = past - run; }
                run += len; pts.Add((p, y));
            }
            // From the deck's edge over to the road's own (a road narrower than its bridge had its rail beside it in the air, 59.90345, 10.78325), and to the next deck's edge at the other end.
            // A road that is wider than the deck from the bridge's end on: the rail would run slanting over its asphalt to the new edge (Kristiansand, 58.14764, 7.98747). It ends with the deck.
            if (!between && RoadConstants.FlatHalf(lines[line].Lanes.Half) > W - Inset + 0.1f) return;
            float Off(int k) => (k == 0 ? W : RoadConstants.DeckHalf(lines[between && k == pts.Count - 1 ? next : line].Lanes.Half)) - Inset;
            float2 Nrm(int k) => Normal(pts[math.min(pts.Count - 1, k + 1)].p - pts[math.max(0, k - 1)].p) * (side * dir);
            int n = pts.Count - 1;
            for (int k = 0; k <= n; k++) if (k > 0 && (Blocks(me, -1, pts[k - 1].p + Nrm(k - 1) * Off(k - 1), pts[k].p + Nrm(k) * Off(k), pts[k - 1].y, pts[k].y) || OnRoad(me, line, pts[k].p + Nrm(k) * Off(k), pts[k].y, 1f, next))) { n = k - 1; break; }   // a side road's mouth
            // Nor in a lane of the very road it follows: on the inside of a sharp bend, or where that comes round to itself (a path's loop, 59.90954, 10.81230).
            bool InOwnLane(float2 q, float y)
            {
                for (int k = 0; k + 1 < s.Count; k++)
                {
                    float2 a = At(s, k), ab = At(s, k + 1) - a; float t = math.saturate(math.dot(q - a, ab) / math.max(1e-6f, math.lengthsq(ab)));
                    if (math.distance(q, a + ab * t) < lines[line].Lanes.Half + LaneClear && math.abs(math.lerp(s[k].RoadY, s[k + 1].RoadY, t) - y) <= Level) return true;
                }
                return false;
            }
            for (int k = 1; k <= n; k++)
                for (int j = 1; j <= 10; j++)
                    if (InOwnLane(math.lerp(pts[k - 1].p + Nrm(k - 1) * Off(k - 1), pts[k].p + Nrm(k) * Off(k), j / 10f), math.lerp(pts[k - 1].y, pts[k].y, j / 10f))) { n = k - 1; break; }
            if (n < 1) return;
            for (int k = 0; k < n; k++)
                list.Add(new Piece { A = pts[k].p + Nrm(k) * Off(k), B = pts[k + 1].p + Nrm(k + 1) * Off(k + 1), Na = Nrm(k), Nb = Nrm(k + 1), Ya = RoadConstants.DeckTop(pts[k].y), Yb = RoadConstants.DeckTop(pts[k + 1].y),
                    Ha = 1, Hb = k + 1 == n && !(between && n == pts.Count - 1) ? 0 : 1, Drawn = true, Line = me, Along = line });
        }
    }
}

using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>A bridge span of a graded way: sample indices of its two abutments (both on the bank).</summary>
    public readonly struct BridgeSpan
    {
        public readonly int I0, I1;
        public BridgeSpan(int i0, int i1) { I0 = i0; I1 = i1; }
    }

    /// <summary>
    /// Bridges where roads cross water (port of legacy-js/src/bridges.js). A road sample is on a bridge when its OSM way
    /// is tagged <c>bridge=*</c> (not <c>no</c> / <c>culvert</c>, not a tunnel), or, for untagged data, when the road
    /// crosses water (OSM lake / river or the sea) for at least <see cref="MinSpan"/> metres with water on both sides and
    /// the DTM at water level (a causeway stands on higher ground and stays a road). The water core is widened by one
    /// sample at each end so a span runs from bank to bank (the abutments).
    /// Over a span the road is graded as if the gap were filled between the banks (<see cref="BridgeRaw"/>), then the deck
    /// gets a gentle arch and, where it would pass too close to the water, a lift with ramps either side
    /// (<see cref="ApplyProfile"/>). The terrain under a span is never carved (RoadGraph.CollectCarveSegments), the deck,
    /// rails and piers are drawn by <see cref="BridgeMesh"/>, and the car rides on the deck (TileWorld.HeightAt).
    /// </summary>
    public static class Bridges
    {
        public const double MinSpan = 6;            // metres of water before an untagged crossing becomes a bridge
        public const float WaterClearance = 2.5f;   // deck above the water (DTM, or the sea plane) under it
        public const float DryClearance = 0.8f;     // deck above dry ground under it
        public const double PierSpacing = 30;
        /// <summary>A pier standing on something under the span moves at most this share of the spacing along it (<see cref="MarkSpans"/>) …</summary>
        public const double PierShift = 0.4;
        /// <summary>… and stays this far (m) from the abutments.</summary>
        public const double PierEndGap = 8;
        /// <summary>A pier's foot keeps this much (m) off a road's flat band or a rail bed under the span (half its 1.4 m length + 0.5 m).</summary>
        public const double PierClear = 1.2;

        /// <summary>
        /// Whether a pier at <paramref name="p"/> across a deck heading <paramref name="tangent"/> (its foot from −<paramref name="footHalf"/> to
        /// +<paramref name="footHalf"/> across the deck) stands within <see cref="PierClear"/> of a line under it: (a, b, half width of its flat band).
        /// </summary>
        public static bool PierOn(double2 p, double2 tangent, double footHalf, IEnumerable<(double2 a, double2 b, double half)> under)
        {
            var axis = PierAxis(p, tangent, under);
            var n = axis * PierLength(axis, tangent, footHalf);
            foreach (var (a, b, half) in under)
                if (SegmentDistance(p - n, p + n, a, b) < half + PierClear) return true;
            return false;
        }

        /// <summary>A pier wall turns parallel to a line under the span within this (m) of it (owner 2026-12-15: piers in rows along the road).</summary>
        public const double PierAlign = 30;
        /// <summary>A pier wall turns only where the line under it crosses the deck at more than this skew (sine; ~25°); else across the deck.</summary>
        public const double PierMinSkew = 0.42;

        /// <summary>
        /// The direction of a pier wall at <paramref name="p"/> under a deck heading <paramref name="tangent"/>: along the nearest line under the
        /// span within <see cref="PierAlign"/> (a road, railway or path: the wall parallel to it, so a row of piers stands beside the road, not
        /// across it; Lillehammer 2026-12-15, Gudbrandsdalsvegen over the E6 at 25°), else across the deck.
        /// </summary>
        public static double2 PierAxis(double2 p, double2 tangent, IEnumerable<(double2 a, double2 b, double half)> under)
        {
            var across = new double2(-tangent.y, tangent.x);
            if (under == null) return across;
            double best = PierAlign; double2 dir = across;
            foreach (var (a, b, half) in under)
            {
                var ab = b - a; double l2 = math.lengthsq(ab); if (l2 < 1e-6) continue;
                double d = math.distance(p, a + math.saturate(math.dot(p - a, ab) / l2) * ab) - half;
                if (d >= best) continue;
                var u = ab / math.sqrt(l2);
                if (math.abs(u.x * tangent.y - u.y * tangent.x) < PierMinSkew) continue;
                best = d; dir = u;
            }
            return dir;
        }

        /// <summary>
        /// Half length of a pier wall along <paramref name="axis"/> that spans the deck's <paramref name="footHalf"/> across it, at most 1.5 ×
        /// (a wall at a sharp skew reached past the deck onto the next road: Oslo, Ryen 2026-12-16).
        /// </summary>
        public static double PierLength(double2 axis, double2 tangent, double footHalf) => footHalf / math.max(0.67, math.abs(axis.x * tangent.y - axis.y * tangent.x));

        /// <summary>The shortest distance between segments a0–a1 and b0–b1 (0 when they cross).</summary>
        public static double SegmentDistance(double2 a0, double2 a1, double2 b0, double2 b1)
        {
            double2 da = a1 - a0, db = b1 - b0, w = b0 - a0;
            double den = da.x * db.y - da.y * db.x;
            if (math.abs(den) > 1e-12)
            {
                double t = (w.x * db.y - w.y * db.x) / den, u = (w.x * da.y - w.y * da.x) / den;
                if (t >= 0 && t <= 1 && u >= 0 && u <= 1) return 0;
            }
            double PointSeg(double2 p, double2 a, double2 b) { var ab = b - a; double l2 = math.lengthsq(ab); double t = l2 > 1e-12 ? math.saturate(math.dot(p - a, ab) / l2) : 0; return math.distance(p, a + t * ab); }
            return math.min(math.min(PointSeg(a0, b0, b1), PointSeg(a1, b0, b1)), math.min(PointSeg(b0, a0, a1), PointSeg(b1, a0, a1)));
        }
        /// <summary>A deck that climbs this much from end to end has no arch; a level one its whole arch (<see cref="ApplyProfile"/>).</summary>
        public const double ArchGrade = 0.04;
        /// <summary>Ramp length per metre of headroom lift (<see cref="KeepHeadroom"/>).</summary>
        public const double HeadroomRun = 40;
        /// <summary>A lifted deck stays level to an end at most this much (m) lower; from twice as much on it falls (<see cref="KeepHeadroom"/>).</summary>
        public const double LevelDrop = 2;
        /// <summary>A/B switch for previews: true holds a falling deck level from a road under it to its lower end, as before 2026-12-26 (<see cref="KeepHeadroom"/>).</summary>
        public static bool LevelToTheEnd;

        /// <summary>True when OSM tags make a way a bridge (<c>bridge=yes|viaduct|…</c>, not <c>no</c> / <c>culvert</c>, not a tunnel).</summary>
        public static bool IsBridgeTag(Dictionary<string, string> tags)
        {
            if (tags == null || !tags.TryGetValue("bridge", out var b) || string.IsNullOrEmpty(b) || b == "no" || b == "culvert") return false;
            return !tags.TryGetValue("tunnel", out var t) || t == "no";
        }

        /// <summary>
        /// A/B switch for previews: true lifts a deck until it clears dry land under it too, as before 2026-12-26. A deck clears the water (ApplyProfile), the roads and railways
        /// under it (KeepHeadroom); land that stands over the line between its ends is a cutting, or the terrain model's: the E18 at 58.1976, 8.1683 stood 9 m over the hillside it lies on.
        /// </summary>
        public static bool LiftOverLand;

        /// <summary>How far (m) a deck may rise or hang from the straight line between its ends: Hålogalandsbrua, the most in Norway, 33 m.</summary>
        public const double FarthestOffLine = 40;

        /// <summary>A deck no bridge has: a height that is no number, or a sample over <see cref="FarthestOffLine"/> from the line between its ends (a road tagged as a bridge by mistake, a hole or a peak in the terrain).</summary>
        public static bool Impossible(double[] s, double[] h, out double off)
        {
            off = 0; int n = h.Length; if (n < 2) return false; double len = math.max(1e-6, s[n - 1] - s[0]);
            for (int i = 0; i < n; i++)
            {
                double d = math.abs(h[i] - math.lerp(h[0], h[n - 1], (s[i] - s[0]) / len)); if (double.IsNaN(d) || double.IsInfinity(d)) { off = double.NaN; return true; }
                off = math.max(off, d);
            }
            return off > FarthestOffLine;
        }

        /// <summary>
        /// A road tagged as a bridge by mistake, too short for OverpassSource.CanBeBridge to tell: the land stands over the line between its ends along
        /// more than half of it (by 3 m, somewhere by 5), and it crosses no water, road or railway. Lifted over that land it stood in the sky
        /// (Altervikvegen, 228 m long, 64 m up); it lies on the ground.
        /// </summary>
        public static bool OverLand(double[] s, double[] ground, bool[] wetAt)
        {
            int n = ground.Length, over = 0; if (n < 3) return false; double most = 0, len = math.max(1e-6, s[n - 1] - s[0]);
            for (int i = 0; i < n; i++)
            {
                if (wetAt[i]) return false;
                double d = ground[i] - math.lerp(ground[0], ground[n - 1], (s[i] - s[0]) / len); if (d > 3) over++; most = math.max(most, d);
            }
            return most > 5 && over * 2 > n;
        }

        /// <summary>A ford is a road through the water on purpose: never a bridge by the water rule.</summary>
        public static bool IsFord(Dictionary<string, string> tags) => tags != null && tags.TryGetValue("ford", out var f) && f != "no";

        internal static double Smoothstep(double t) { t = math.saturate(t); return t * t * (3 - 2 * t); }

        /// <summary>
        /// Samples where the road crosses water. The line is walked in 1 m steps; a step is wet when the centre and both
        /// probes <paramref name="lateral"/> metres to the sides are wet and the ground at the centre is no higher than the
        /// lower side + 1.5 m (a causeway is land). Wet stretches shorter than <see cref="MinSpan"/> (culverts, ditches,
        /// streams) stay road. <paramref name="wetAt"/> gets the centre test of every sample (for the deck clearance).
        /// </summary>
        public static bool[] WetCore(IReadOnlyList<double2> pts, double[] s, Func<double2, bool> wet, double lateral, Func<double2, float> ground, bool[] wetAt)
        {
            int n = pts.Count;
            var core = new bool[n];
            if (n < 2 || wet == null) return core;
            bool any = false;
            for (int i = 0; i < n; i++) { wetAt[i] = wet(pts[i]); any |= wetAt[i]; }
            if (!any) return core;   // the common case: no water near the road at all
            var intervals = new List<double2>();
            bool open = false; double a0 = 0, b0 = 0;
            for (int k = 0; k + 1 < n; k++)
            {
                bool near = wetAt[k] || wetAt[k + 1] || (k > 0 && wetAt[k - 1]) || (k + 2 < n && wetAt[k + 2]);
                if (!near)
                {
                    if (open) { intervals.Add(new double2(a0, b0)); open = false; }
                    continue;
                }
                double2 a = pts[k], b = pts[k + 1];
                double len = math.distance(a, b);
                if (len < 1e-6) continue;
                double2 t = (b - a) / len, nrm = new double2(-t.y, t.x);
                for (double d = 0; d < len; d += 1)
                {
                    double2 p = a + t * d, l = p + nrm * lateral, r = p - nrm * lateral;
                    bool w = wet(p) && wet(l) && wet(r);
                    if (w && ground != null) w = ground(p) <= math.min(ground(l), ground(r)) + 1.5f;
                    if (!w) continue;
                    double at = s[k] + d;
                    if (open && at - b0 <= 4) b0 = at;
                    else { if (open) intervals.Add(new double2(a0, b0)); open = true; a0 = b0 = at; }
                }
            }
            if (open) intervals.Add(new double2(a0, b0));
            foreach (var iv in intervals)
            {
                if (iv.y - iv.x + 1 < MinSpan) continue;
                for (int i = 0; i < n; i++) if (s[i] >= iv.x - 1 && s[i] <= iv.y + 1) core[i] = true;
            }
            return core;
        }

        /// <summary>
        /// A per-sample core (tag or water) into bridge spans: each run of core samples widened by one sample at both ends
        /// (the abutments), runs one sample apart merged. Fills <paramref name="bridge"/> and <paramref name="pier"/> (every
        /// ~30 m on spans over 24 m, away from the ends) and returns the spans.
        /// </summary>
        public static List<BridgeSpan> MarkSpans(double[] s, bool[] core, bool[] bridge, bool[] pier, Func<int, bool> blocked = null)
        {
            int n = s.Length;
            Array.Clear(bridge, 0, n); Array.Clear(pier, 0, n);
            for (int i = 0; i < n; i++)
            {
                if (!core[i]) continue;
                for (int k = math.max(0, i - 1); k <= math.min(n - 1, i + 1); k++) bridge[k] = true;
            }
            for (int i = 1; i + 1 < n; i++) if (!bridge[i] && bridge[i - 1] && bridge[i + 1]) bridge[i] = true;
            var spans = new List<BridgeSpan>();
            for (int i = 0; i < n;)
            {
                if (!bridge[i]) { i++; continue; }
                int j = i;
                while (j + 1 < n && bridge[j + 1]) j++;
                if (j > i) spans.Add(new BridgeSpan(i, j)); else bridge[i] = false;
                i = j + 1;
            }
            foreach (var sp in spans)
            {
                double s0 = s[sp.I0], L = s[sp.I1] - s0;
                if (L <= 24) continue;
                int count = math.max(1, (int)math.floor(L / PierSpacing));
                for (int k = 1; k <= count; k++)
                {
                    double target = s0 + L * k / (count + 1);
                    int best = sp.I0; double bestD = double.PositiveInfinity;
                    for (int i = sp.I0 + 1; i < sp.I1; i++) { double d = math.abs(s[i] - target); if (d < bestD) { bestD = d; best = i; } }
                    if (best <= sp.I0 || best >= sp.I1) continue;
                    if (blocked != null && blocked(best))
                    {
                        // Owner 2026-12-14: no bridge leg on a road, railway or path under the span. The nearest free station within
                        // PierShift of the spacing and PierEndGap from the abutments; none: no pier (one longer span).
                        double reach = PierShift * L / (count + 1);
                        best = -1; bestD = double.PositiveInfinity;
                        for (int i = sp.I0 + 1; i < sp.I1; i++)
                        {
                            double d = math.abs(s[i] - target);
                            if (d > reach || s[i] - s0 < PierEndGap || s[sp.I1] - s[i] < PierEndGap || d >= bestD || blocked(i)) continue;
                            bestD = d; best = i;
                        }
                        if (best < 0) continue;
                    }
                    pier[best] = true;
                }
            }
            return spans;
        }

        /// <summary>The raw ground along the road with every span replaced by a straight line between its two ends, so the grade runs bank to bank instead of dipping into the valley.</summary>
        public static void BridgeRaw(double[] raw, double[] s, List<BridgeSpan> spans)
        {
            foreach (var sp in spans)
            {
                double s0 = s[sp.I0], L = math.max(1e-6, s[sp.I1] - s0), y0 = raw[sp.I0], y1 = raw[sp.I1];
                for (int i = sp.I0 + 1; i < sp.I1; i++) raw[i] = math.lerp(y0, y1, (s[i] - s0) / L);
            }
        }

        /// <summary>
        /// Shape the graded <paramref name="roadY"/> over each span: a cubic between the abutment heights that leaves each one
        /// at the grade of the road beyond it, plus a gentle arch (2 % of the span, at most 1 m, starting level), lifted where
        /// needed so the deck clears the water (<see cref="WaterClearance"/> over the higher of the ground and the sea plane) or
        /// dry ground (<see cref="DryClearance"/>) under every sample. The lift ramps out over 15–90 m (≈ 3 %) either side and
        /// tapers to nothing at the line's own ends, so a bridge that is its own OSM way still meets the roads at its ends.
        /// </summary>
        public static void ApplyProfile(IReadOnlyList<double2> pts, double[] s, double[] roadY, List<BridgeSpan> spans, bool[] wetAt, Func<double2, float> ground)
        {
            int n = s.Length;
            if (n < 2) return;
            double total = s[n - 1] - s[0];
            double EndWeight(int i, double ramp) => Smoothstep(math.min(s[i] - s[0], total - (s[i] - s[0])) / ramp);
            foreach (var sp in spans)
            {
                int i0 = sp.I0, i1 = sp.I1;
                double s0 = s[i0], L = math.max(1e-6, s[i1] - s0), y0 = roadY[i0], y1 = roadY[i1];
                double chord = (y1 - y0) / L;
                double m0 = i0 > 0 ? (y0 - roadY[i0 - 1]) / math.max(1e-6, s[i0] - s[i0 - 1]) : chord;
                double m1 = i1 + 1 < n ? (roadY[i1 + 1] - y1) / math.max(1e-6, s[i1 + 1] - s[i1]) : chord;
                double arch = math.min(1, 0.02 * L) * math.saturate(1 - math.abs(chord) / ArchGrade), need = 0;   // on a deck that climbs it would add up to 6 % to the climb
                for (int i = i0; i <= i1; i++)
                {
                    double t = (s[i] - s0) / L, t2 = t * t, t3 = t2 * t;
                    double hermite = (2 * t3 - 3 * t2 + 1) * y0 + (t3 - 2 * t2 + t) * L * m0 + (-2 * t3 + 3 * t2) * y1 + (t3 - t2) * L * m1;
                    roadY[i] = hermite + arch * 16 * t2 * (1 - t) * (1 - t);
                    if (i == i0 || i == i1) continue;   // the abutments stand on the bank
                    double g = ground(pts[i]);
                    if (!wetAt[i] && !LiftOverLand) continue;
                    double req = wetAt[i] ? math.max(g, Water.SeaLevel) + WaterClearance : g + DryClearance;
                    need = math.max(need, req - roadY[i]);
                }
                if (need <= 1e-3) continue;
                double ramp = math.clamp(need * 30, 15, 90), endRamp = math.min(ramp, math.max(15, total / 2));
                double s1 = s[i1];
                for (int i = 0; i < n; i++)
                {
                    double off = s[i] < s0 ? s0 - s[i] : s[i] > s1 ? s[i] - s1 : 0;
                    if (off >= ramp) continue;
                    roadY[i] += need * (off > 0 ? Smoothstep(1 - off / ramp) : 1) * EndWeight(i, endRamp);
                }
            }
        }

        /// <summary>
        /// Where roads pass under the tagged bridge way <paramref name="raw"/> (stations <paramref name="rawSt"/>): every segment of
        /// <paramref name="candidates"/> (drivable ways near it, already without tubes, other decks and the bridge itself) crossing it
        /// in plan, from a way that shares none of <paramref name="bridgeNodes"/> (the bridge's end nodes: a way meeting it there joins it). Per crossing:
        /// the station along the bridge, the ground there and how far along the bridge the road under it reaches (its half width +
        /// a 1.5 m shoulder, over the sine of the crossing angle).
        /// </summary>
        public static List<(double s, double ground, double reach)> UnderPasses(List<double2> raw, double[] rawSt, HashSet<long> bridgeNodes, IEnumerable<(RoadWay way, int seg)> candidates, Func<Utm33, float> ground, double selfHalf = 0, Func<RoadWay, int, double, double, double> under = null)
        {
            var list = new List<(double, double, double)>();
            var seen = new HashSet<(long, int)>();
            foreach (var (way, seg) in candidates)
            {
                if (!seen.Add((way.Id, seg))) continue;
                bool joins = false;
                foreach (var p in way.Nodes) if (bridgeNodes.Contains(RoadGraph.NodeKey(p))) { joins = true; break; }
                if (joins) continue;
                double2 b0 = new double2(way.Nodes[seg].E, way.Nodes[seg].N), b1 = new double2(way.Nodes[seg + 1].E, way.Nodes[seg + 1].N), db = b1 - b0;
                for (int i = 0; i + 1 < raw.Count; i++)
                {
                    double2 a0 = raw[i], da = raw[i + 1] - a0;
                    double den = da.x * db.y - da.y * db.x;
                    if (math.abs(den) < 1e-9) continue;
                    double2 w = b0 - a0;
                    double t = (w.x * db.y - w.y * db.x) / den, u = (w.x * da.y - w.y * da.x) / den;
                    if (t < 0 || t > 1 || u < 0 || u > 1) continue;
                    double2 at = a0 + da * t;
                    double sin = math.abs(den) / math.max(1e-9, math.length(da) * math.length(db));
                    float lane = (ProfileGrader.LaneSpecFor(way.Tags) ?? new LaneSpec(3, 0)).Half, half = selfHalf > 0 ? RoadConstants.FlatHalf(lane) : lane;   // a deck: the whole band under its width
                    // Reach: along the line, as far as the other road's band still lies under its width (selfHalf; at a shallow angle a long
                    // stretch: Lillehammer 2026-12-15, Gudbrandsdalsvegen over the E6 at 25°, the deck came down onto the E6 beside the crossing).
                    list.Add((rawSt[i] + t * (rawSt[i + 1] - rawSt[i]), Low(way, seg, u, math.max(RoadGraph.MinGradeGround, ground(new Utm33(at.x, at.y)))), (half + selfHalf + 1.5) / math.max(0.3, sin)));
                }
            }
            return list;
            double Low(RoadWay w, int k, double along, double g) => under != null ? under(w, k, along, g) : g;   // the road, not the bridge the terrain model has there
        }

        /// <summary>
        /// Lift the deck <paramref name="h"/> (stations <paramref name="s"/>) so its top stays <see cref="RoadConstants.OverpassClearance"/>
        /// + <see cref="RoadConstants.DeckThickness"/> over the ground of each road passing under it (<see cref="UnderPasses"/>): the deck
        /// becomes at least a bump on its height at the crossing, level over the road's width and ramped out over
        /// <see cref="HeadroomRun"/> m per metre of lift (20–150 m, a smoothstep: at most ≈ 4 %) either side (the highest bump wins).
        /// Not tapered at the way's ends: the approaches rise to the lifted deck ends in the network fit (an embankment).
        /// </summary>
        public static void KeepHeadroom(double[] s, double[] h, List<(double s, double ground, double reach)> under, bool levelToTheEnd = false)
        {
            int n = s.Length;
            if (under == null || under.Count == 0 || n < 2) return;
            var top = new double[n]; double chord = math.abs(h[n - 1] - h[0]) / math.max(1, s[n - 1] - s[0]), fall = math.max(math.clamp(chord + 0.02, 0.04, 0.05), chord);
            for (int i = 0; i < n; i++) top[i] = double.NegativeInfinity;
            foreach (var (sc, g, reach) in under)
            {
                double at = h[n - 1];
                for (int i = 0; i + 1 < n; i++) if (sc >= s[i] && sc <= s[i + 1]) { at = math.lerp(h[i], h[i + 1], (sc - s[i]) / math.max(1e-9, s[i + 1] - s[i])); break; }
                double need = g + RoadConstants.OverpassClearance + RoadConstants.DeckThickness - at;
                if (need <= 1e-3) continue;
                double ramp = math.clamp(need * HeadroomRun, 20, 150);
                for (int i = 0; i < n; i++)
                {
                    double off = math.abs(s[i] - sc) - reach;
                    double wgt = off <= 0 ? 1 : off < ramp ? Smoothstep(1 - off / ramp) : 0;
                    // Beyond the ramp the level it came down to falls away faster than the deck does: held, a deck that falls stood level from there to its lower end (Fetsund bru, 11 m too high).
                    // A lower end less than LevelDrop under it is held level all the same: the road up to it takes that, and the deck does not dip.
                    double drop = at - h[s[i] < sc ? 0 : n - 1];
                    top[i] = math.max(top[i], at + need * wgt - (LevelToTheEnd || levelToTheEnd ? 0 : fall * math.saturate(drop / LevelDrop - 1) * math.max(0, off - ramp)));
                }
            }
            for (int i = 0; i < n; i++) h[i] = math.max(h[i], top[i]);
        }

        /// <summary>
        /// A deck lifted for headroom whose end is fixed (a split on the bridge, a tunnel's mouth; NaN: free) comes down to that end over the way from the nearest road under it, at
        /// 5 % or as steep as the headroom there asks for. Lifted to the end it fell to the fixed height in the last few metres (Breivikskiftet bru 0.8 m in 3 m, Vesterveien 2.9 m in 5 m).
        /// <paramref name="graded"/>: the deck before the lift.
        /// </summary>
        public static void EaseToPins(double[] s, double[] h, double[] graded, List<(double s, double ground, double reach)> under, double y0, double y1)
        {
            int n = s.Length;
            for (int e = 0; e < 2; e++)
            {
                double y = e == 0 ? y0 : y1, at = e == 0 ? s[0] : s[n - 1], grade = 0.05; if (double.IsNaN(y)) continue;
                bool close = false;
                foreach (var (sc, g, reach) in under)
                {
                    double way = math.abs(sc - at) - reach, rise = g + RoadConstants.OverpassClearance + RoadConstants.DeckThickness - y; if (rise <= 0) continue;
                    if (way < 5) close = true; else grade = math.max(grade, rise / way);
                }
                if (close) grade = 0.1;   // no height can be won between it and the end: a deck cars can drive before the headroom
                for (int i = 0; i < n; i++) h[i] = math.min(h[i], math.max(graded[i], y + grade * math.abs(s[i] - at)));
            }
        }
    }

    /// <summary>
    /// "Is there water here?" for the bridge detection (bridges.js waterProbe): one tile's OSM lakes and rivers (culverts
    /// left out), the sea (natural ground at the DTM's sea value, only where a tile is loaded: an unloaded tile also reads
    /// 0) and, through <paramref name="more"/>, the water other loaded tiles already built.
    /// </summary>
    public sealed class WaterProbe
    {
        const double Cell = 32;
        readonly List<(List<double2> ring, double2 min, double2 max)> lakes = new List<(List<double2>, double2, double2)>();
        readonly Dictionary<long, List<(double2 a, double2 b, double half)>> buckets = new Dictionary<long, List<(double2, double2, double)>>(LongKeys.Comparer);
        readonly Func<Utm33, float> ground;
        readonly Func<Utm33, bool> loaded, more;

        static long Key(int i, int j) => ((long)i << 32) ^ (uint)j;

        public WaterProbe(Features features, Func<Utm33, float> ground, Func<Utm33, bool> loaded = null, Func<Utm33, bool> more = null)
        {
            this.ground = ground; this.loaded = loaded; this.more = more;
            if (features == null) return;
            foreach (var a in features.Areas)
            {
                if (!a.IsWater || a.Rings == null || a.Rings.Count == 0 || a.Rings[0].Count < 3) continue;
                var ring = new List<double2>(a.Rings[0].Count);
                double2 lo = new double2(double.MaxValue), hi = new double2(double.MinValue);
                foreach (var p in a.Rings[0]) { var q = new double2(p.E, p.N); ring.Add(q); lo = math.min(lo, q); hi = math.max(hi, q); }
                lakes.Add((ring, lo, hi));
            }
            foreach (var w in features.Waterways)
            {
                if (w.Culvert || w.Points == null || w.Points.Count < 2) continue;
                double half = Water.RiverWidth(w) / 2;
                for (int i = 0; i + 1 < w.Points.Count; i++)
                {
                    var a = new double2(w.Points[i].E, w.Points[i].N); var b = new double2(w.Points[i + 1].E, w.Points[i + 1].N);
                    int i0 = (int)math.floor((math.min(a.x, b.x) - half) / Cell), i1 = (int)math.floor((math.max(a.x, b.x) + half) / Cell);
                    int j0 = (int)math.floor((math.min(a.y, b.y) - half) / Cell), j1 = (int)math.floor((math.max(a.y, b.y) + half) / Cell);
                    for (int j = j0; j <= j1; j++)
                        for (int k = i0; k <= i1; k++)
                        {
                            if (!buckets.TryGetValue(Key(k, j), out var list)) buckets[Key(k, j)] = list = new List<(double2, double2, double)>();
                            list.Add((a, b, half));
                        }
                }
            }
        }

        public bool Wet(double2 q)
        {
            var p = new Utm33(q.x, q.y);
            if (loaded != null && !loaded(p)) return false;
            if (ground != null && ground(p) < 0.1f) return true;   // the sea (DTM sea cells are 0)
            foreach (var (ring, lo, hi) in lakes)
                if (q.x >= lo.x && q.x <= hi.x && q.y >= lo.y && q.y <= hi.y && PointInRing(q, ring)) return true;
            if (buckets.TryGetValue(Key((int)math.floor(q.x / Cell), (int)math.floor(q.y / Cell)), out var segs))
                foreach (var (a, b, half) in segs)
                {
                    double2 ab = b - a;
                    double l2 = math.lengthsq(ab);
                    double t = l2 > 0 ? math.saturate(math.dot(q - a, ab) / l2) : 0;
                    if (math.distancesq(q, a + ab * t) <= half * half) return true;
                }
            return more != null && more(p);
        }

        static bool PointInRing(double2 p, List<double2> ring)
        {
            bool inside = false;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                double2 a = ring[i], b = ring[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside;
        }
    }
}

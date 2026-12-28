using System;
using System.Collections;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>A power pole or tower: its root (tile-local xz), the unit vector along its cross-arm, and its kind.</summary>
    public struct PowerPole { public float2 Pos, Across; public bool Tower; }

    /// <summary>
    /// Poles and wires of the OSM power lines of one coarse tile (Features.PowerLines: power=line → steel portal towers, minor_line →
    /// wooden H-poles; tasks/plan_20261212_shores.md). A pole stands on every mapped vertex and, where a straight piece is longer
    /// than <see cref="SceneryRules.MinorSpan"/> / <see cref="SceneryRules.LineSpan"/>, evenly between. The cross-arm lies across the
    /// line (the bisector at a bend). Each tile's features hold the whole way, so a tile draws the poles inside its square and the spans
    /// that start at them: every pole and span is drawn once, whichever tiles are loaded. Three conductors a span, sagging
    /// (<see cref="SceneryRules.Sag"/>), each end on the drawn ground at its pole (Rally/Wire).
    /// </summary>
    public static class PowerLines
    {
        public static readonly Color32 Conductor = new Color32(96, 98, 100, 255);
        readonly static List<float2> pts = new List<float2>();
        readonly static List<float2> across = new List<float2>();

        public static void Build(Features f, Utm33 tileOrigin, float size, List<PowerPole> poles, List<WireSpan> wires, List<CarveSegment> roads = null, Func<float2, bool> water = null, Func<float2, float> ground = null)
        {
            var e = Steps(f, tileOrigin, size, poles, wires, roads, water, ground);
            while (e.MoveNext()) { }
        }

        /// <summary>Mapped poles looked at between two steps of <see cref="Steps"/>.</summary>
        const int PolesPerStep = 120;

        /// <summary>A conductor passes at least this (m) over a bridge deck, or this far under it.</summary>
        public const float OverDeck = 8f, UnderDeck = 5f;
        /// <summary>Spans left without wires in the last <see cref="Steps"/>: they would hang across a bridge deck.</summary>
        public static int SpansOverDecks;
        /// <summary>A conductor hangs at least this far (m) over water.</summary>
        public const float OverWater = 5f;

        /// <summary>
        /// No pole in the water (owner 2026-12-25, Hardangerfjorden: towers evenly between two mapped ones stood in the fjord): the wires hang
        /// in one longer span from shore to shore, as they do. A mapped point in open water is a bend of the drawn line, not a pole.
        /// </summary>
        static void OutOfWater(List<float2> pts, List<float2> across, Func<float2, bool> water)
        {
            for (int i = pts.Count - 1; i >= 0; i--) if (water(pts[i])) { pts.RemoveAt(i); across.RemoveAt(i); }
        }

        /// <summary>The sag a span may have, or NaN when its wires would hang in the room over (<see cref="OverDeck"/>) or just under a bridge deck it crosses, however tight.</summary>
        static float SagOverDecks(float2 a, float2 b, float ya, float yb, float sag, List<CarveSegment> roads)
        {
            var d = b - a;
            foreach (var sg in roads)
            {
                if ((sg.Flags & CarveSegment.DeckOnly) == 0) continue;
                var e = sg.B - sg.A; float den = d.x * e.y - d.y * e.x; if (math.abs(den) < 1e-3f) continue;
                var w = sg.A - a; float t = (w.x * e.y - w.y * e.x) / den, u = (w.x * d.y - w.y * d.x) / den, wide = sg.HalfWidth / math.max(1f, math.length(e));
                if (t < 0 || t > 1 || u < -wide || u > 1 + wide) continue;
                float line = math.lerp(ya, yb, t), hang = 4 * t * (1 - t), deck = math.lerp(sg.Ha, sg.Hb, math.saturate(u));
                if (line - sag * hang > deck + OverDeck || line < deck - UnderDeck) continue;
                if (line < deck + OverDeck) return float.NaN;
                sag = math.min(sag, (line - deck - OverDeck) / math.max(hang, 1e-3f));
            }
            return sag;
        }

        /// <summary>The sag a span may have to hang <see cref="OverWater"/> over the water it crosses, or NaN when it cannot, however tight.</summary>
        static float SagOverWater(float2 a, float2 b, float ya, float yb, float sag, Func<float2, bool> water, Func<float2, float> ground)
        {
            int n = math.clamp((int)(math.distance(a, b) / 40f), 1, 40); if (n < 3) return sag;   // an ordinary span: its poles are high enough
            for (int i = 1; i < n; i++)
            {
                float t = i / (float)n; var p = math.lerp(a, b, t); if (!water(p)) continue;
                float room = math.lerp(ya, yb, t) - ground(p) - OverWater; if (room < 0) return float.NaN;
                sag = math.min(sag, room / (4 * t * (1 - t)));
            }
            return sag;
        }

        /// <summary><see cref="Build"/> in steps of about <see cref="PolesPerStep"/> mapped and added poles (SceneryLayer runs ~1.5 ms of steps a frame); the same result.</summary>
        public static IEnumerator Steps(Features f, Utm33 tileOrigin, float size, List<PowerPole> poles, List<WireSpan> wires, List<CarveSegment> roads = null, Func<float2, bool> water = null, Func<float2, float> ground = null)
        {
            poles.Clear(); wires.Clear(); placed.Clear(); SpansOverDecks = 0;
            if (f?.PowerLines == null) yield break;
            index.Set(roads);
            yield return null;
            int work = 0;
            foreach (var line in f.PowerLines)
            {
                if (work >= PolesPerStep) { work = 0; yield return null; }
                if (line.Points == null || line.Points.Count < 2) continue;
                bool tower = SceneryRules.IsTransmission(line.Kind);
                Poles(line.Points, tileOrigin, tower, pts, across);
                if (water != null) OutOfWater(pts, across, water);
                if (roads != null && roads.Count > 0) OffRoads(pts, across, tower, index);
                // One tower for two lines (owner 2026-12-14): a pole within SharedPole of another line's pole is that pole, wires and all.
                shared.Clear();
                for (int i = 0; i < pts.Count; i++)
                {
                    bool same = false;
                    foreach (var q in placed) if (math.distancesq(q, pts[i]) < SharedPole * SharedPole) { pts[i] = q; same = true; break; }
                    shared.Add(same);
                }
                for (int i = 0; i < pts.Count; i++) if (!shared[i]) placed.Add(pts[i]);
                work += pts.Count;
                float h = tower ? SceneryRules.LineHeight - SceneryRules.LineWireDrop : SceneryRules.MinorHeight + SceneryRules.MinorWireDrop;
                var offsets = tower ? SceneryRules.LineConductors : SceneryRules.MinorConductors;
                for (int i = 0; i < pts.Count; i++)
                {
                    if ((i & 255) == 255) yield return null;   // a long line through the tile (hundreds of km of pylons)
                    if (!Inside(pts[i], size)) continue;
                    if (!shared[i]) poles.Add(new PowerPole { Pos = pts[i], Across = across[i], Tower = tower });
                    if (i + 1 >= pts.Count) continue;
                    float span = math.distance(pts[i], pts[i + 1]);
                    if (span < 1f) continue;
                    float sag = SceneryRules.Sag(span, tower);
                    if (ground != null && roads != null)
                    {
                        sag = SagOverDecks(pts[i], pts[i + 1], ground(pts[i]) + h, ground(pts[i + 1]) + h, sag, roads);
                        if (float.IsNaN(sag)) { SpansOverDecks++; continue; }
                        if (water != null) sag = SagOverWater(pts[i], pts[i + 1], ground(pts[i]) + h, ground(pts[i + 1]) + h, sag, water, ground);
                        if (float.IsNaN(sag)) continue;
                    }
                    int segs = math.clamp((int)math.ceil(span / 12f), 2, 16);
                    foreach (float o in offsets)
                        wires.Add(new WireSpan
                        {
                            A = pts[i] + across[i] * o, B = pts[i + 1] + across[i + 1] * o, RootA = pts[i], RootB = pts[i + 1],
                            Ha = h, Hb = h, Sag = sag, Radius = tower ? 0.016f : 0.007f, Segments = segs, Colour = Conductor,
                        });
                }
            }
        }

        /// <summary>The ground roads (no deck, tunnel or stream) of a power tile in 32 m cells, each segment in every cell its flat band + 1 m reaches.</summary>
        public sealed class RoadIndex
        {
            /// <summary>The list it was made of (no copy of it: 3 MB for a dense town tile, 2026-12-27); <see cref="Grid"/> has the numbers of the ground roads in it.</summary>
            public List<CarveSegment> Segs;
            public readonly Dictionary<(int, int), List<int>> Grid = new Dictionary<(int, int), List<int>>();
            const float Cell = 32;
            public static (int, int) CellOf(float2 p) => ((int)math.floor(p.x / Cell), (int)math.floor(p.y / Cell));
            public void Set(List<CarveSegment> roads)
            {
                Segs = roads; Grid.Clear();
                if (roads == null) return;
                for (int si = 0; si < roads.Count; si++)
                {
                    var sg = roads[si];
                    if ((sg.Flags & (CarveSegment.Layer | RoadBody.Stream)) != 0) continue;
                    float r = sg.HalfWidth + RoadClear;
                    var lo = math.min(sg.A, sg.B) - r; var hi = math.max(sg.A, sg.B) + r;
                    for (int x = (int)math.floor(lo.x / Cell); x <= (int)math.floor(hi.x / Cell); x++)
                        for (int y = (int)math.floor(lo.y / Cell); y <= (int)math.floor(hi.y / Cell); y++)
                        {
                            if (!Grid.TryGetValue((x, y), out var l)) Grid[(x, y)] = l = new List<int>(4);
                            l.Add(si);
                        }
                }
            }
        }
        /// <summary>
        /// Which road segments of a tile the lines can meet: bridge decks all, the others only within <see cref="Cell"/> m of a line. All segments of a dense Oslo tile (some 40 000) asked for 6 MB in one frame, for the few
        /// at the poles, and the web heap, which cannot collect within a frame, keeps such a step for good (2026-12-28).
        /// </summary>
        public sealed class Near
        {
            const float Cell = 64f, Out = 256f;
            readonly int n; readonly bool[] at;

            public Near(Features f, Utm33 tileOrigin, float size)
            {
                n = (int)math.ceil((size + 2 * Out) / Cell); at = new bool[n * n];
                foreach (var line in f.PowerLines)
                    for (int k = 0; line.Points != null && k + 1 < line.Points.Count; k++)
                    {
                        float2 a = Local(line.Points[k], tileOrigin) + Out, b = Local(line.Points[k + 1], tileOrigin) + Out;
                        if (math.any(math.max(a, b) < -Cell) || math.any(math.min(a, b) > n * Cell + Cell)) continue;
                        int steps = 1 + (int)(math.distance(a, b) / (Cell * 0.5f));
                        for (int s = 0; s <= steps; s++)
                        {
                            var c = (int2)math.floor(math.lerp(a, b, s / (float)steps) / Cell);
                            for (int y = math.max(c.y - 1, 0); y <= math.min(c.y + 1, n - 1); y++)
                                for (int x = math.max(c.x - 1, 0); x <= math.min(c.x + 1, n - 1); x++) at[y * n + x] = true;
                        }
                    }
            }

            public bool Keeps(in CarveSegment s)
            {
                if ((s.Flags & CarveSegment.DeckOnly) != 0) return true;
                float r = s.HalfWidth + RoadClear;
                int2 lo = math.max((int2)math.floor((math.min(s.A, s.B) - r + Out) / Cell), 0), hi = math.min((int2)math.floor((math.max(s.A, s.B) + r + Out) / Cell), n - 1);
                for (int y = lo.y; y <= hi.y; y++) for (int x = lo.x; x <= hi.x; x++) if (at[y * n + x]) return true;
                return false;
            }
        }

        readonly static RoadIndex index = new RoadIndex();
        readonly static List<float2> placed = new List<float2>();
        readonly static List<bool> shared = new List<bool>();

        /// <summary>Poles of different lines closer than this (m) are one pole (<see cref="Steps"/>).</summary>
        public const float SharedPole = 3f;
        /// <summary>A pole's feet keep this far (m) off a road's flat band (<see cref="OffRoads"/>).</summary>
        public const float RoadClear = 1f;
        /// <summary>A pole on a road slides along the line at most this share of its shorter span; further: no pole there.</summary>
        public const float MaxSlide = 0.25f;

        /// <summary>Whether a pole's feet (an H-pole's two legs, a tower's two legs at the beam's ends) stand within <see cref="RoadClear"/> of a road's flat band (tile-local ground segments).</summary>
        public static bool OnRoad(float2 pos, float2 across, bool tower, RoadIndex roads)
        {
            float half = (tower ? SceneryRules.LineBeam : SceneryRules.MinorLegs) / 2;
            for (int k = -1; k <= 1; k += 2)
            {
                var foot = pos + across * (k * half);
                if (!roads.Grid.TryGetValue(RoadIndex.CellOf(foot), out var list)) continue;
                foreach (int si in list)
                {
                    var sg = roads.Segs[si];
                    var ab = sg.B - sg.A; float l2 = math.lengthsq(ab);
                    float t = l2 > 1e-6f ? math.saturate(math.dot(foot - sg.A, ab) / l2) : 0;
                    if (math.distance(foot, sg.A + t * ab) < sg.HalfWidth + RoadClear) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Owner 2026-12-14, "pylons must not stand in the middle of roads": a pole whose feet are on a road slides along the line (towards
        /// either neighbour, 1 m steps, at most <see cref="MaxSlide"/> of the span) to the nearest free spot, a mapped vertex too (the line
        /// keeps its course, not the pole); none: the pole is left out and its neighbours carry one longer span.
        /// </summary>
        public static void OffRoads(List<float2> pts, List<float2> across, bool tower, RoadIndex roads)
        {
            for (int i = 0; i < pts.Count; i++)
            {
                if (!OnRoad(pts[i], across[i], tower, roads)) continue;
                float2 p = pts[i];
                float2 toPrev = i > 0 ? pts[i - 1] - p : 0, toNext = i + 1 < pts.Count ? pts[i + 1] - p : 0;
                // A pole left with no neighbour (the others removed) has no span to slide along: reach 0, it goes. float.MaxValue here made
                // the 1 m steps run until d + 1 == d (16.7 km) and then forever: the Tryvann preview hung 4 h (2026-12-14).
                float reach = i == 0 && pts.Count == 1 ? 0f : MaxSlide * math.min(i > 0 ? math.length(toPrev) : float.MaxValue, i + 1 < pts.Count ? math.length(toNext) : float.MaxValue);
                bool moved = false;
                for (float d = 1; d <= reach && !moved; d += 1)
                    foreach (var dir in new[] { toPrev, toNext })
                    {
                        if (math.lengthsq(dir) < 1e-6f) continue;
                        var q = p + math.normalize(dir) * d;
                        if (OnRoad(q, across[i], tower, roads)) continue;
                        pts[i] = q; moved = true; break;
                    }
                if (!moved) { pts.RemoveAt(i); across.RemoveAt(i); i--; }
            }
        }

        static bool Inside(float2 p, float size) => p.x >= 0 && p.y >= 0 && p.x < size && p.y < size;

        /// <summary>The poles along a way (tile-local) and their cross-arm directions (left of the way's direction: the same for every span, so a conductor keeps its side).</summary>
        public static void Poles(List<Utm33> way, Utm33 origin, bool tower, List<float2> outPts, List<float2> outAcross)
        {
            outPts.Clear(); outAcross.Clear();
            int m = way.Count;
            for (int k = 0; k < m; k++)
            {
                var a = Local(way[k], origin);
                float2 dirIn = k > 0 ? Dir(Local(way[k - 1], origin), a) : 0, dirOut = k + 1 < m ? Dir(a, Local(way[k + 1], origin)) : 0;
                var d = dirIn + dirOut;
                if (math.lengthsq(d) < 1e-6f) d = math.lengthsq(dirOut) > 0 ? dirOut : dirIn;
                d = math.normalizesafe(d, new float2(1, 0));
                outPts.Add(a); outAcross.Add(new float2(-d.y, d.x));
                if (k + 1 >= m) break;
                var b = Local(way[k + 1], origin);
                int spans = SceneryRules.Spans(math.distance(a, b), tower);
                var side = new float2(-dirOut.y, dirOut.x);
                for (int j = 1; j < spans; j++) { outPts.Add(math.lerp(a, b, j / (float)spans)); outAcross.Add(side); }
            }
        }

        static float2 Local(Utm33 p, Utm33 o) => new float2((float)(p.E - o.E), (float)(p.N - o.N));
        static float2 Dir(float2 a, float2 b) => math.normalizesafe(b - a);
    }
}

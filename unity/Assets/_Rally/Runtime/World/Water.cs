using System;
using System.Collections.Generic;
using Clipper2Lib;
using Rally.Core;
using Rally.Geo;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>The water of one tile, in tile-local metres: what <see cref="Water.WaterAt"/> tests (port of water.js bodies).</summary>
    public sealed class WaterBodies
    {
        public sealed class Lake
        {
            public List<float2> Ring; public float Level; public float2 Min, Max;
            /// <summary>Mapped as flowing water (a river, stream, canal or rapids area drawn flat): never freezes (<see cref="Water.CanFreeze"/>).</summary>
            public bool Flowing;
            /// <summary>A piece of a lake wider than a tile or with a baked level (one level in every tile): cut around a road under it, never lowered.</summary>
            public bool Wide;
            /// <summary>
            /// A river area that runs downhill (Gudbrandsdalslågen at Øyer, r9493849): its surface per <see cref="Water.SlopeStep"/> node
            /// (row-major from <see cref="SurfLo"/>, <see cref="SurfW"/> × <see cref="SurfH"/>), bilinear between; null: flat at <see cref="Level"/>.
            /// </summary>
            public float[] Surface; public float2 SurfLo; public int SurfW, SurfH;
            /// <summary>The water's surface at a tile-local point: <see cref="Level"/>, or the sloped surface there.</summary>
            public float LevelAt(float2 q)
            {
                if (Surface == null) return Level;
                float fx = math.clamp((q.x - SurfLo.x) / Water.SlopeStep, 0f, SurfW - 1.0001f), fy = math.clamp((q.y - SurfLo.y) / Water.SlopeStep, 0f, SurfH - 1.0001f);
                int c = (int)fx, r = (int)fy;
                float tx = fx - c, ty = fy - r;
                int i = r * SurfW + c;
                return math.lerp(math.lerp(Surface[i], Surface[i + 1], tx), math.lerp(Surface[i + SurfW], Surface[i + SurfW + 1], tx), ty);
            }
            float2 lastQ; float lastFree = -1f; bool lastIn;

            /// <summary>
            /// Inside the outline. The answer is kept with the point's distance to the outline: any later point nearer to it than
            /// that is on the same side (a frozen lake answers the car's ~100 height samples a frame, and a piece of Mjøsa has
            /// thousands of points). Main thread only.
            /// </summary>
            public bool Contains(float2 q)
            {
                if (q.x < Min.x || q.x > Max.x || q.y < Min.y || q.y > Max.y) return false;
                if (lastFree > 0f && math.distancesq(q, lastQ) < lastFree * lastFree) return lastIn;
                lastIn = Geometry2D.PointInRing(q, Ring);
                float2 a = Ring[Ring.Count - 1], ab = Ring[0] - a;   // the closing edge (PolylineDist2 is open)
                float t = math.lengthsq(ab) > 1e-12f ? math.saturate(math.dot(q - a, ab) / math.lengthsq(ab)) : 0f;
                lastFree = math.sqrt(math.min(Geometry2D.PolylineDist2(q, Ring), math.distancesq(q, a + ab * t)));
                lastQ = q;
                return lastIn;
            }
        }
        public sealed class River
        {
            public List<float2> Points; public float Half, Depth;
            /// <summary>Per point the highest the drawn ribbon may stand (a road on the ground beside it, Water.KeepUnderRoads); null: no cap.</summary>
            public float[] Cap;
            /// <summary>The drawn surface at a point of the ribbon over <paramref name="ground"/> (natural): ground + SurfaceLift, under the nearest point's cap.</summary>
            public float TopAt(float2 q, float ground)
            {
                float y = ground + Water.SurfaceLift;
                if (Cap == null) return y;
                int best = 0; float bd = float.MaxValue;
                for (int i = 0; i < Points.Count; i++) { float d = math.distancesq(q, Points[i]); if (d < bd) { bd = d; best = i; } }
                return math.min(y, Cap[best]);
            }
            float2 min, max; bool boxed;
            /// <summary>
            /// Within the river's box grown by its half width: the cheap reject before PolylineDist2. Every road sample's bridge
            /// test asks every river of the tile (WaterProbe → InMappedWater): 270 ms of a tile's grading in the editor drives.
            /// </summary>
            public bool InBox(float2 q)
            {
                if (!boxed)
                {
                    min = new float2(float.MaxValue); max = new float2(float.MinValue);
                    foreach (var p in Points) { min = math.min(min, p); max = math.max(max, p); }
                    min -= Half; max += Half; boxed = true;
                }
                return q.x >= min.x && q.y >= min.y && q.x <= max.x && q.y <= max.y;
            }
        }
        public readonly List<Lake> Lakes = new List<Lake>();
        public readonly List<River> Rivers = new List<River>();
        /// <summary>The named waterfalls' beds here (tile-local; World/Nature draws their water): no calm surface or ribbon in them.</summary>
        public readonly List<(float2 a, float2 b, float half)> Falls = new List<(float2, float2, float)>();
        public static bool InFall(List<(float2 a, float2 b, float half)> falls, float2 p, float grow = 0f)
        {
            foreach (var (a, b, half) in falls)
            {
                float2 ab = b - a;
                if (math.distance(p, a + ab * math.saturate(math.dot(p - a, ab) / math.max(math.dot(ab, ab), 1e-6f))) <= half + grow) return true;
            }
            return false;
        }
        public Utm33 Origin;
        public int Count => Lakes.Count + Rivers.Count;
    }

    /// <summary>
    /// Lakes, rivers and the sea (port of water.js). Lakes are flat polygons at a level taken from the
    /// 20th percentile of the ground around and inside their outline (the DTM shows the water surface, with
    /// noise, so a low percentile plus a lift is the true level). A lake up to a tile wide is built whole by the tile that
    /// holds its centroid; a wider one (or one with a baked level, <see cref="Area.Level"/>) is clipped into every tile it
    /// covers, all at one level: the baked one, else the first tile's percentile kept by id (<c>levels</c>). Rivers are ribbons draped on the ground
    /// that may run uphill between stations; the sea is a plane at <see cref="SeaLevel"/>. Water meshes
    /// have no colliders: the car's depth comes from WaterAt.
    /// </summary>
    public static class Water
    {
        public const float SeaLevel = 0.45f;      // the sea plane; DTM sea/nodata cells are height 0
        public const float SeaDepth = 2.5f;       // how deep the fjord counts once the ground is at 0
        public const float RiverStep = 6f;
        public const float TileMargin = 2f;
        public const float SurfaceLift = 0.12f;
        public const float LakeLift = 0.25f;
        /// <summary>A frozen lake's ice lies this far under the lake's level (LakeLift over the DTM's water): the shore ground meets it
        /// without a step, and the water shader lowers frozen lakes as much.</summary>
        public const float IceDrop = 0.15f;
        /// <summary>Lakes at or below this level (m) are taken as brackish, joined to the sea: they never freeze (<see cref="CanFreeze"/>).</summary>
        public const float MinIceLevel = 1f;
        public const float SkirtDrop = 0.6f, SkirtOut = 0.3f;
        public const float MinLakeArea = 60f;     // m² (twice the signed area in water.js, kept as is)
        public const int LakeGrid = 6;
        /// <summary>Flowing water (<see cref="Area.Water"/> river, stream …) whose ground spans more than this inside (10th to 90th
        /// percentile of the 6 × 6 grid) runs downhill: no flat level fits it, so it is not drawn as a lake (its centre line is a river).</summary>
        public const float SlopedSpreadM = 2f;
        /// <summary>Node spacing (m, world-aligned) of a sloped river area's surface (<see cref="WaterBodies.Lake.Surface"/>).</summary>
        public const float SlopeStep = 16f;

        /// <summary>water.js riverWidth: OSM width for rivers (4..40 m, default 9), fixed widths for the small kinds.</summary>
        public static float RiverWidth(Waterway way)
        {
            if (way.Kind == "river") return way.Width > 0 ? math.clamp(way.Width, 4f, 40f) : 9f;
            switch (way.Kind) { case "canal": return 5f; case "stream": return 2.4f; case "drain": return 1.4f; case "ditch": return 1.0f; default: return 2.4f; }
        }

        /// <param name="levels">Levels of the lakes without a baked one, by <see cref="LevelKey"/> (OSM id and first point): the first tile to
        /// build a lake sets it, later builds reuse it, so a wide lake has one level in all its tiles and a lake keeps its level once
        /// <see cref="LowerBeds"/> has lowered the ground under it (null: each build takes its own percentile).</param>
        /// <param name="roads">The roads loaded so far (null: none): a river is cut under every road on the ground it crosses
        /// (<see cref="CutUnderRoads"/>).</param>
        public static WaterBodies Build(Features features, TileKey key, Func<Utm33, float> ground, IDictionary<long, float> levels = null, IRoadQuery roads = null)
        {
            WaterBodies bodies = null;
            var steps = BuildSteps(features, key, ground, levels, roads, b => bodies = b, double.PositiveInfinity);
            while (steps.MoveNext()) { }
            return bodies;
        }

        /// <summary>
        /// <see cref="Build"/> in steps of about <paramref name="stepMs"/>, as Buildings.BuildSteps: a lake, river or road piece over it finishes first (a phone's "lakes and rivers" took
        /// 75–80 ms in one frame on Rv 27, 2027-01-01). <paramref name="done"/> gets the water at the end.
        /// </summary>
        public static System.Collections.IEnumerator BuildSteps(Features features, TileKey key, Func<Utm33, float> ground, IDictionary<long, float> levels, IRoadQuery roads, Action<WaterBodies> done, double stepMs = Buildings.StepMs)
        {
            var bodies = new WaterBodies { Origin = key.Origin };
            if (features == null) { done(bodies); yield break; }
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var origin = key.Origin;
            float size = key.SizeM;
            var beds = new List<(Utm33 a, Utm33 b, float half)>();
            NatureSites.Beds(key.Bounds, beds);
            foreach (var (a, b, half) in beds) bodies.Falls.Add((Local(a, origin), Local(b, origin), half));   // (the calm surface's 16 m cells: any that touches a bed goes)
            float2 lo = new float2(-TileMargin), hi = new float2(size + TileMargin);
            var pts = new List<float2>(64);
            var still = new List<WaterBodies.Lake>();   // every lake outline that reaches the tile, also those a neighbour builds: no stream drawn through them
            foreach (var area in features.Areas)
            {
                if (!area.IsWater || area.Rings == null || area.Rings.Count == 0 || area.Rings[0].Count < 3) continue;
                if (watch.Elapsed.TotalMilliseconds > stepMs) { yield return null; watch.Restart(); }
                var outer = area.Rings[0];
                var ring = new List<float2>(outer.Count);
                foreach (var p in outer) ring.Add(Local(p, origin));
                if (ring.Count >= 2 && math.all(ring[0] == ring[ring.Count - 1])) ring.RemoveAt(ring.Count - 1);
                if (ring.Count < 3) continue;
                float area2 = Geometry2D.SignedArea2(ring);
                if (math.abs(area2) < MinLakeArea) continue;
                if (!Flowing(area) && !area.Sloped)
                {
                    var o = new WaterBodies.Lake { Ring = ring, Min = new float2(float.MaxValue), Max = new float2(float.MinValue) };
                    foreach (var p in ring) { o.Min = math.min(o.Min, p); o.Max = math.max(o.Max, p); }
                    if (o.Max.x > lo.x && o.Min.x < hi.x && o.Max.y > lo.y && o.Min.y < hi.y) still.Add(o);
                }
                // A river area down a valley (baked rally:sloped, or no flat level fits here): its own sloped surface, not a 9 m
                // centre line (Gudbrandsdalslågen at Øyer was a thin stream in a 150 m bed, 2026-12-15).
                if (area.Sloped || float.IsNaN(area.Level) && Flowing(area) && RunsDownhill(ring, origin, ground)) { AddSloped(bodies, area, ring, size, origin, ground, levels); continue; }
                if (IsWide(area, ring, size)) { AddClipped(bodies, area, ring, size, origin, ground, levels); continue; }
                var c = Geometry2D.Centroid(ring);
                if (c.x < 0 || c.x >= size || c.y < 0 || c.y >= size) continue;   // the tile that holds the centroid owns the lake
                var lake = new WaterBodies.Lake { Ring = ring, Min = new float2(float.MaxValue), Max = new float2(float.MinValue), Flowing = Flowing(area) };
                foreach (var p in ring) { lake.Min = math.min(lake.Min, p); lake.Max = math.max(lake.Max, p); }
                // Kept by lake (levels): the second build of a tile reads ground that LowerBeds has put under the water.
                long lk = LevelKey(area);
                if (levels == null || lk == 0 || !levels.TryGetValue(lk, out lake.Level))
                {
                    lake.Level = LakeLevel(lake, origin, ground);
                    if (levels != null && lk != 0) levels[lk] = lake.Level;
                }
                bodies.Lakes.Add(lake);
            }
            // Centre lines after the areas: no ribbon inside a mapped river area (one water, not two).
            foreach (var way in features.Waterways)
            {
                // Culverted or tunnelled (Waterway.IsUnderground): no open water, nothing to wade in (Vikhammerelva under
                // Malvikvegen, w1550884548, was drawn across the junction, 2026-12-11).
                if (way.Culvert || way.Points == null || way.Points.Count < 2) continue;
                if (watch.Elapsed.TotalMilliseconds > stepMs) { yield return null; watch.Restart(); }
                float half = RiverWidth(way) / 2;
                pts.Clear();
                foreach (var p in way.Points) pts.Add(Local(p, origin));
                foreach (var clipped in ClipPolyline(pts, lo, hi))
                    foreach (var cut in CutUnderRoads(clipped, half, origin, roads))
                        foreach (var piece in OutsideFlowing(Resample(cut, RiverStep), bodies.Lakes))
                            foreach (var above in OutsideLakes(piece, still))
                                foreach (var open in OutsideFalls(above, bodies.Falls))
                                    bodies.Rivers.Add(new WaterBodies.River { Points = open, Half = half, Depth = math.min(0.7f, math.max(0.2f, half * 0.12f)) });
            }
            for (var keep = KeepUnderRoads(bodies, roads, watch, stepMs); keep.MoveNext(); watch.Restart()) yield return null;
            done(bodies);
        }

        /// <summary>How far under a road's surface (its graded height + ROAD_LIFT) the water beside or under it is kept.</summary>
        public const float RoadFreeboard = 0.3f;
        /// <summary>A lake is lowered at most this much for the roads (more: the road's grading is wrong there, the survey lists it).</summary>
        public const float MaxRoadLower = 2f;
        readonly static List<TunnelPiece> roadTubes = new List<TunnelPiece>(8);

        /// <summary>
        /// Drawn water never stands over a road on the ground (owner 2026-12-16, Fv258 Gamle Strynefjellsvegen: "a lake overflows the road").
        /// A lake's level comes from the DTM inside its outline, the road's from the network fit; where a road on the ground runs inside the
        /// outline or with its flat band over it, the lake is lowered to <see cref="RoadFreeboard"/> under that road's surface (by at most
        /// <see cref="MaxRoadLower"/>), a sloped river's surface only at its nodes within 24 m of the road. Real roads by lakes stand on an
        /// embankment over the water; lowering the water keeps that, where raising the road would move the network fit (Roads) and clipping
        /// the water would leave a wall of water beside a sunken road. The bed under the water follows (LowerBeds). Main thread.
        /// </summary>
        static System.Collections.IEnumerator KeepUnderRoads(WaterBodies bodies, IRoadQuery roads, System.Diagnostics.Stopwatch watch, double stepMs)
        {
            if (roads == null) yield break;
            var roadPts = new List<Utm33>(256);
            var origin = bodies.Origin;
            // River ribbons (drawn on the natural ground): capped under a road on the ground whose flat band they reach, e.g. the approach
            // road's end beside a short bridge, where the river is kept (CutUnderRoads) and the road may sit under the natural ground
            // (Hyrpo by Tveito, Granvin, 2026-12-16).
            foreach (var river in bodies.Rivers)
            {
                if (river.Points.Count < 2) continue;
                if (watch.Elapsed.TotalMilliseconds > stepMs) yield return null;   // the caller starts the watch again
                float2 lo = river.Points[0], hi = lo;
                foreach (var v in river.Points) { lo = math.min(lo, v); hi = math.max(hi, v); }
                roadPts.Clear();
                roads.PointsNear(origin + (double2)((lo + hi) / 2), math.length(hi - lo) / 2 + river.Half + 20, roadPts);
                foreach (var pt in roadPts)
                {
                    // Every road on the ground near the ribbon (not only the nearest to each river point: a higher side road nearer
                    // the centre line hid the low approach road beside a bridge, Erdalselvi by Selsvegen, Lærdal).
                    if (!roads.Nearest(pt, 1, RoadLayer.Ground, out var hit)) continue;
                    var q = Local(new Utm33(hit.Point.x, hit.Point.y), origin);
                    float reach = river.Half + RoadConstants.FlatHalf(hit.Half) + RiverStep / 2;   // + half a station: the ribbon between points
                    if (q.x < lo.x - reach || q.x > hi.x + reach || q.y < lo.y - reach || q.y > hi.y + reach) continue;
                    if (InTube(roads, new Utm33(hit.Point.x, hit.Point.y), hit.Half)) continue;
                    float cap = hit.RoadY + RoadConstants.RoadLift - RoadFreeboard;
                    for (int i = 0; i < river.Points.Count; i++)
                    {
                        if (math.distancesq(river.Points[i], q) > reach * reach) continue;
                        if (river.Cap == null) { river.Cap = new float[river.Points.Count]; for (int k = 0; k < river.Cap.Length; k++) river.Cap[k] = float.PositiveInfinity; }
                        river.Cap[i] = math.min(river.Cap[i], cap);
                    }
                }
            }
            if (bodies.Lakes.Count == 0) yield break;
            List<(WaterBodies.Lake lake, PathsD cut)> cuts = null;
            foreach (var lake in bodies.Lakes)
            {
                if (watch.Elapsed.TotalMilliseconds > stepMs) yield return null;
                float2 c = (lake.Min + lake.Max) / 2;
                double radius = math.length(lake.Max - lake.Min) / 2 + 20;
                roadPts.Clear();
                roads.PointsNear(origin + (double2)c, radius, roadPts);
                float floor = lake.Level - MaxRoadLower;
                PathsD band = null;
                foreach (var pt in roadPts)
                {
                    if (watch.Elapsed.TotalMilliseconds > stepMs) yield return null;   // thousands of them round a wide lake
                    if (!roads.Nearest(pt, 1, RoadLayer.Ground, out var hit)) continue;
                    var q = Local(new Utm33(hit.Point.x, hit.Point.y), origin);
                    float reach = RoadConstants.FlatHalf(hit.Half);
                    if (q.x < lake.Min.x - reach || q.x > lake.Max.x + reach || q.y < lake.Min.y - reach || q.y > lake.Max.y + reach) continue;
                    if (!lake.Contains(q) && Geometry2D.PolylineDist2(q, lake.Ring) > reach * reach) continue;
                    if (InTube(roads, new Utm33(hit.Point.x, hit.Point.y), hit.Half)) continue;
                    float target = hit.RoadY + RoadConstants.RoadLift - RoadFreeboard;
                    if (lake.Surface != null)
                    {
                        for (int j = 0; j < lake.SurfH; j++)
                            for (int i = 0; i < lake.SurfW; i++)
                            {
                                var node = lake.SurfLo + new float2(i, j) * SlopeStep;
                                if (math.distancesq(node, q) > 24f * 24f) continue;
                                int k = j * lake.SurfW + i;
                                lake.Surface[k] = math.min(lake.Surface[k], math.max(lake.Surface[k] - MaxRoadLower, target));
                            }
                    }
                    else if (lake.Wide)
                    {
                        // One level in every tile of the lake: lowering it here would leave a step at the tile edge. The road's band (and
                        // RoadCutAlong past the sample both ways) is cut out of this piece instead (Breiddalsvatnet by Fv258, 2026-12-16).
                        if (target >= lake.Level) continue;
                        float2 t = math.normalizesafe(new float2((float)hit.Tangent.x, (float)hit.Tangent.y)), n = new float2(-t.y, t.x);
                        float w = reach + 1f;
                        band ??= new PathsD();
                        band.Add(new PathD { P(q - t * RoadCutAlong - n * w), P(q + t * RoadCutAlong - n * w), P(q + t * RoadCutAlong + n * w), P(q - t * RoadCutAlong + n * w) });
                    }
                    else lake.Level = math.max(floor, math.min(lake.Level, target));
                }
                if (band != null) (cuts ??= new List<(WaterBodies.Lake, PathsD)>()).Add((lake, band));
            }
            if (cuts == null) yield break;
            foreach (var (lake, band) in cuts)
            {
                if (watch.Elapsed.TotalMilliseconds > stepMs) yield return null;
                var subject = new PathsD { new PathD(lake.Ring.Count) };
                foreach (var v in lake.Ring) subject[0].Add(new PointD(v.x, v.y));
                var cut = Clipper.Union(band, FillRule.NonZero);
                var left = Clipper.Difference(subject, cut, FillRule.NonZero);
                // A road inside the lake (not reaching its shore) leaves a hole, which a lake ring cannot hold: a 5 cm slit from each hole down
                // past the lake's south edge opens it into the outline.
                bool holes = false;
                foreach (var part in left)
                {
                    if (part.Count < 3 || Clipper.IsPositive(part)) continue;
                    double x = 0, top = double.MinValue;
                    foreach (var v in part) { x += v.x; top = math.max(top, v.y); }
                    x /= part.Count;
                    cut.Add(new PathD { new PointD(x - 0.025, lake.Min.y - 1), new PointD(x + 0.025, lake.Min.y - 1), new PointD(x + 0.025, top), new PointD(x - 0.025, top) });
                    holes = true;
                }
                if (holes) left = Clipper.Difference(subject, Clipper.Union(cut, FillRule.NonZero), FillRule.NonZero);
                bodies.Lakes.Remove(lake);
                foreach (var part in left)
                {
                    if (part.Count < 3 || !Clipper.IsPositive(part)) continue;   // Clipper's outer rings are positive (holes were slit open above)
                    var ring = new List<float2>(part.Count);
                    foreach (var v in part) ring.Add(new float2((float)v.x, (float)v.y));
                    if (math.abs(Geometry2D.SignedArea2(ring)) < MinLakeArea) continue;
                    var piece = new WaterBodies.Lake { Ring = ring, Level = lake.Level, Flowing = lake.Flowing, Wide = true, Min = new float2(float.MaxValue), Max = new float2(float.MinValue) };
                    foreach (var v in ring) { piece.Min = math.min(piece.Min, v); piece.Max = math.max(piece.Max, v); }
                    bodies.Lakes.Add(piece);
                }
            }
        }

        /// <summary>How far along the road, each way from a road sample under a wide lake's level, the cut out of the lake reaches (m).</summary>
        const float RoadCutAlong = 6f;
        static PointD P(float2 v) => new PointD(v.x, v.y);

        static bool InTube(IRoadQuery roads, Utm33 p, float half)
        {
            if (roads.TunnelSegmentCount == 0) return false;
            roadTubes.Clear();
            roads.TunnelSegmentsNear(p, half + 5, roadTubes);
            var q = new double2(p.E, p.N);
            foreach (var t in roadTubes)
            {
                double2 ab = t.B - t.A; double l2 = math.lengthsq(ab);
                double u = l2 > 1e-9 ? math.saturate(math.dot(q - t.A, ab) / l2) : 0;
                if (math.distance(q, t.A + u * ab) <= t.Half + 1) return true;
            }
            return false;
        }

        /// <summary>The same lake levels (count and level, or sloped surface): a rebuild after new roads changed nothing for the lakes.</summary>
        public static bool SameLakes(WaterBodies a, WaterBodies b)
        {
            if (a.Lakes.Count != b.Lakes.Count) return false;
            for (int i = 0; i < a.Lakes.Count; i++)
            {
                WaterBodies.Lake x = a.Lakes[i], y = b.Lakes[i];
                if (math.abs(x.Level - y.Level) > 1e-3f) return false;
                if ((x.Surface == null) != (y.Surface == null)) return false;
                if (x.Surface != null) for (int k = 0; k < x.Surface.Length; k++) if (math.abs(x.Surface[k] - y.Surface[k]) > 1e-3f) return false;
            }
            return true;
        }

        /// <summary>The runs of a resampled centre line outside every flowing area of the tile (all flowing areas are cut per tile, <see cref="IsWide"/>).</summary>
        static List<List<float2>> OutsideFlowing(List<float2> pts, List<WaterBodies.Lake> lakes)
        {
            var o = new List<List<float2>>();
            List<float2> cur = null;
            foreach (var p in pts)
            {
                bool wet = false;
                foreach (var lake in lakes) if (lake.Flowing && lake.Contains(p)) { wet = true; break; }
                if (wet) { cur = null; continue; }
                if (cur == null) { cur = new List<float2>(); o.Add(cur); }
                cur.Add(p);
            }
            o.RemoveAll(r => r.Count < 2);
            return o;
        }

        /// <summary>
        /// The runs of a centre line outside every lake, each with its first point inside (the ribbon ends under the lake's water). OSM draws a
        /// stream on through the lakes it feeds; on the ice those lines lay as grey bands across the lake (2026-12-23).
        /// </summary>
        public static List<List<float2>> OutsideLakes(List<float2> pts, List<WaterBodies.Lake> lakes)
        {
            var o = new List<List<float2>>();
            List<float2> cur = null;
            bool wasIn = false;
            for (int i = 0; i < pts.Count; i++)
            {
                bool inside = false;
                foreach (var lake in lakes)
                    if (math.all(pts[i] >= lake.Min) && math.all(pts[i] <= lake.Max) && lake.Contains(pts[i])) { inside = true; break; }
                if (!inside)
                {
                    if (cur == null) { cur = new List<float2>(); o.Add(cur); if (wasIn) cur.Add(pts[i - 1]); }
                    cur.Add(pts[i]);
                }
                else if (cur != null) { cur.Add(pts[i]); cur = null; }
                wasIn = inside;
            }
            o.RemoveAll(r => r.Count < 2);
            return o;
        }

        /// <summary>
        /// A river area that runs downhill, cut to the tile square: its surface on world-aligned <see cref="SlopeStep"/> nodes, each the
        /// 20th percentile of the ground on 3 × 3 points 12 m apart around it plus <see cref="LakeLift"/> (the DTM shows the water, the low
        /// percentile keeps it under the banks). Each node is kept in <c>levels</c> (by area and world node): the neighbour tile meets it
        /// at the same height, and a rebuild after <see cref="LowerBeds"/> has lowered the bed keeps it.
        /// </summary>
        static void AddSloped(WaterBodies bodies, Area area, List<float2> ring, float size, Utm33 origin, Func<Utm33, float> ground, IDictionary<long, float> levels)
        {
            var path = new PathD(ring.Count);
            foreach (var p in ring) path.Add(new PointD(p.x, p.y));
            var hs = new float[9];
            foreach (var part in Clipper.RectClip(new RectD(0, 0, size, size), path))
            {
                var piece = new List<float2>(part.Count);
                foreach (var q in part) piece.Add(new float2((float)q.x, (float)q.y));
                if (piece.Count < 3 || math.abs(Geometry2D.SignedArea2(piece)) < MinLakeArea) continue;
                var lake = new WaterBodies.Lake { Ring = piece, Min = new float2(float.MaxValue), Max = new float2(float.MinValue), Flowing = true };
                foreach (var q in piece) { lake.Min = math.min(lake.Min, q); lake.Max = math.max(lake.Max, q); }
                int2 n0 = (int2)math.floor(lake.Min / SlopeStep), n1 = (int2)math.ceil(lake.Max / SlopeStep);
                lake.SurfLo = (float2)n0 * SlopeStep; lake.SurfW = n1.x - n0.x + 1; lake.SurfH = n1.y - n0.y + 1;
                lake.Surface = new float[lake.SurfW * lake.SurfH];
                long wx0 = (long)math.round(origin.E / SlopeStep), wy0 = (long)math.round(origin.N / SlopeStep);
                float lowest = float.MaxValue;
                for (int j = 0; j < lake.SurfH; j++)
                    for (int i = 0; i < lake.SurfW; i++)
                    {
                        var q = lake.SurfLo + new float2(i, j) * SlopeStep;
                        long key = area.Id * 1000003L ^ (wx0 + n0.x + i) * 73856093L ^ (wy0 + n0.y + j) * 19349663L ^ 0x51ED27L;
                        if (levels == null || area.Id == 0 || !levels.TryGetValue(key, out float h))
                        {
                            for (int k = 0; k < 9; k++) hs[k] = ground(origin + (double2)(q + new float2(k % 3 - 1, k / 3 - 1) * 12f));
                            Array.Sort(hs);
                            h = hs[1] + LakeLift;
                            if (levels != null && area.Id != 0) levels[key] = h;
                        }
                        lake.Surface[j * lake.SurfW + i] = h;
                        lowest = math.min(lowest, h);
                    }
                lake.Level = lowest;
                bodies.Lakes.Add(lake);
            }
        }

        /// <summary>A lake ring's key in <c>levels</c>: its OSM id with its first point (a relation's outer rings are areas of their own); 0: no id.</summary>
        static long LevelKey(Area area)
        {
            if (area.Id == 0) return 0;
            var p = area.Rings[0][0];
            return area.Id * 1000003L ^ (long)math.floor(p.E) * 7919L ^ (long)math.floor(p.N);
        }

        static bool Flowing(Area area) => area.Water == "river" || area.Water == "stream" || area.Water == "canal" || area.Water == "rapids" || area.Water == "stream_pool";

        /// <summary>The ground on a 6 × 6 grid inside the outline spans more than <see cref="SlopedSpreadM"/> (10th to 90th percentile).</summary>
        static bool RunsDownhill(List<float2> ring, Utm33 origin, Func<Utm33, float> ground)
        {
            float2 lo = new float2(float.MaxValue), hi = new float2(float.MinValue);
            foreach (var p in ring) { lo = math.min(lo, p); hi = math.max(hi, p); }
            var hs = new List<float>(LakeGrid * LakeGrid);
            for (int j = 0; j < LakeGrid; j++)
                for (int i = 0; i < LakeGrid; i++)
                {
                    var q = new float2(lo.x + ((i + 0.5f) / LakeGrid) * (hi.x - lo.x), lo.y + ((j + 0.5f) / LakeGrid) * (hi.y - lo.y));
                    if (Geometry2D.PointInRing(q, ring)) hs.Add(ground(origin + (double2)q));
                }
            if (hs.Count < 2) return false;
            hs.Sort();
            return hs[(int)(hs.Count * 0.9f)] - hs[(int)(hs.Count * 0.1f)] > SlopedSpreadM;
        }

        /// <summary>Wider or taller than a tile, or with a baked level: clipped into each tile instead of built whole by the centroid's tile.</summary>
        static bool IsWide(Area area, List<float2> ring, float size)
        {
            if (!float.IsNaN(area.Level) || Flowing(area)) return true;   // flowing: cut per tile, so each tile knows its river areas (OutsideFlowing)
            float2 lo = new float2(float.MaxValue), hi = new float2(float.MinValue);
            foreach (var p in ring) { lo = math.min(lo, p); hi = math.max(hi, p); }
            return math.cmax(hi - lo) > size;
        }

        /// <summary>The parts of a wide lake inside the tile (exactly its square: the neighbours' parts meet them without overlapping), at the lake's one level.</summary>
        static void AddClipped(WaterBodies bodies, Area area, List<float2> ring, float size, Utm33 origin, Func<Utm33, float> ground, IDictionary<long, float> levels)
        {
            var path = new PathD(ring.Count);
            foreach (var p in ring) path.Add(new PointD(p.x, p.y));
            var parts = Clipper.RectClip(new RectD(0, 0, size, size), path);
            if (parts.Count == 0) return;
            var pieces = new List<WaterBodies.Lake>(parts.Count);
            foreach (var part in parts)
            {
                var piece = new List<float2>(part.Count);
                foreach (var q in part) piece.Add(new float2((float)q.x, (float)q.y));
                if (piece.Count < 3 || math.abs(Geometry2D.SignedArea2(piece)) < MinLakeArea) continue;
                var lake = new WaterBodies.Lake { Ring = piece, Min = new float2(float.MaxValue), Max = new float2(float.MinValue), Flowing = Flowing(area), Wide = true };
                foreach (var q in piece) { lake.Min = math.min(lake.Min, q); lake.Max = math.max(lake.Max, q); }
                pieces.Add(lake);
            }
            if (pieces.Count == 0) return;
            float level;
            if (!float.IsNaN(area.Level)) level = area.Level + LakeLift;
            else if (levels == null || LevelKey(area) == 0 || !levels.TryGetValue(LevelKey(area), out level))
            {
                level = TileLakeLevel(ring, pieces, size, origin, ground);
                if (levels != null && LevelKey(area) != 0) levels[LevelKey(area)] = level;
            }
            foreach (var lake in pieces) { lake.Level = level; bodies.Lakes.Add(lake); }
        }

        /// <summary><see cref="LakeLevel"/> from the tile's own part of a wide lake: its outline points in the tile and a 6 × 6 grid over each piece.</summary>
        static float TileLakeLevel(List<float2> ring, List<WaterBodies.Lake> pieces, float size, Utm33 origin, Func<Utm33, float> ground)
        {
            var hs = new List<float>();
            foreach (var p in ring) if (p.x >= 0 && p.y >= 0 && p.x <= size && p.y <= size) hs.Add(ground(origin + (double2)p));
            foreach (var lake in pieces)
                for (int j = 0; j < LakeGrid; j++)
                    for (int i = 0; i < LakeGrid; i++)
                    {
                        var q = new float2(lake.Min.x + ((i + 0.5f) / LakeGrid) * (lake.Max.x - lake.Min.x), lake.Min.y + ((j + 0.5f) / LakeGrid) * (lake.Max.y - lake.Min.y));
                        if (Geometry2D.PointInRing(q, lake.Ring)) hs.Add(ground(origin + (double2)q));
                    }
            if (hs.Count == 0) hs.Add(ground(origin + (double2)pieces[0].Ring[0]));
            hs.Sort();
            return hs[(int)math.floor(hs.Count * 0.2f)] + LakeLift;
        }

        static float2 Local(Utm33 p, Utm33 o) => new float2((float)(p.E - o.E), (float)(p.N - o.N));

        /// <summary>water.js lakeLevel: 20th percentile of the ground on the outline and a 6 × 6 grid inside it, plus LAKE_LIFT.</summary>
        static float LakeLevel(WaterBodies.Lake lake, Utm33 origin, Func<Utm33, float> ground)
        {
            var hs = new List<float>(lake.Ring.Count + LakeGrid * LakeGrid);
            foreach (var p in lake.Ring) hs.Add(ground(origin + (double2)p));
            for (int j = 0; j < LakeGrid; j++)
                for (int i = 0; i < LakeGrid; i++)
                {
                    var q = new float2(lake.Min.x + ((i + 0.5f) / LakeGrid) * (lake.Max.x - lake.Min.x), lake.Min.y + ((j + 0.5f) / LakeGrid) * (lake.Max.y - lake.Min.y));
                    if (Geometry2D.PointInRing(q, lake.Ring)) hs.Add(ground(origin + (double2)q));
                }
            hs.Sort();
            return hs[(int)math.floor(hs.Count * 0.2f)] + LakeLift;
        }

        /// <summary>Pieces of a polyline inside a box (Liang–Barsky per segment, consecutive pieces joined).</summary>
        public static List<List<float2>> ClipPolyline(List<float2> pts, float2 lo, float2 hi)
        {
            var pieces = new List<List<float2>>();
            List<float2> cur = null;
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                float2 a = pts[i], b = pts[i + 1], d = b - a;
                float t0 = 0, t1 = 1;
                bool ok = true;
                for (int k = 0; k < 4 && ok; k++)
                {
                    float p = k == 0 ? -d.x : k == 1 ? d.x : k == 2 ? -d.y : d.y;
                    float q = k == 0 ? a.x - lo.x : k == 1 ? hi.x - a.x : k == 2 ? a.y - lo.y : hi.y - a.y;
                    if (math.abs(p) < 1e-9f) { if (q < 0) ok = false; continue; }
                    float t = q / p;
                    if (p < 0) { if (t > t1) ok = false; else if (t > t0) t0 = t; }
                    else { if (t < t0) ok = false; else if (t < t1) t1 = t; }
                }
                if (!ok) { cur = null; continue; }
                float2 ca = a + d * t0, cb = a + d * t1;
                if (cur == null || t0 > 0) { cur = new List<float2> { ca }; pieces.Add(cur); }
                cur.Add(cb);
                if (t1 < 1) cur = null;
            }
            return pieces;
        }

        /// <summary>The same river pieces (count, stations, ends and caps): a rebuild after new roads changed nothing (TileWorld.RoadsDrawnWithin).</summary>
        public static bool SameRivers(WaterBodies a, WaterBodies b)
        {
            if (a.Rivers.Count != b.Rivers.Count) return false;
            for (int i = 0; i < a.Rivers.Count; i++)
            {
                List<float2> p = a.Rivers[i].Points, q = b.Rivers[i].Points;
                if (p.Count != q.Count || math.any(p[0] != q[0]) || math.any(p[p.Count - 1] != q[q.Count - 1])) return false;
                float[] ca = a.Rivers[i].Cap, cb = b.Rivers[i].Cap;
                if ((ca == null) != (cb == null)) return false;
                if (ca != null) for (int k = 0; k < ca.Length; k++) if (math.abs(ca[k] - cb[k]) > 1e-3f) return false;
            }
            return true;
        }

        /// <summary>How far past a road's flat band (carriageway and shoulders) and the river's own half width an implied culvert
        /// keeps the river off the road (<see cref="CutUnderRoads"/>).</summary>
        public const float CulvertMargin = 1f;

        /// <summary>
        /// The pieces of a river (tile-local, from <paramref name="origin"/>) that are not under a road on the ground: where an
        /// untagged waterway crosses a road that is not a bridge, the road wins and the water goes through an implied culvert.
        /// A point is under the road while the nearest ground road's centre line is within its flat band
        /// (<see cref="RoadConstants.FlatHalf"/>) + the river's half width + <see cref="CulvertMargin"/>, unless a bridge deck is as
        /// near (a river under a short bridge shows, the approach road's end beside it). Walked in 1 m steps, near roads only; the
        /// cut runs from bank to bank of the band, so the ribbon (and the car's wading, which reads the same pieces) stops on both sides.
        /// No road near: the piece itself.
        /// </summary>
        public static List<List<float2>> CutUnderRoads(List<float2> pts, float half, Utm33 origin, IRoadQuery roads)
        {
            var whole = new List<List<float2>> { pts };
            if (roads == null || pts.Count < 2) return whole;
            float limit = RoadConstants.FlatHalf(RoadConstants.MaxHalf) + half + CulvertMargin;
            const float Block = 8f;   // one AnyNear per this many metres (with the block's length added to the limit)
            var cuts = new List<float2>();   // [from, to] in metres along pts
            float s = 0f, blockEnd = -1f, cutFrom = -1f;
            bool near = false;
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                float2 a = pts[i], b = pts[i + 1];
                float len = math.distance(a, b);
                int n = math.max(1, (int)math.ceil(len));
                for (int k = 0; k <= n; k++)
                {
                    if (k == n && i + 2 < pts.Count) break;   // the next segment's first step
                    float t = (float)k / n, at = s + len * t;
                    var u = origin + (double2)math.lerp(a, b, t);
                    if (at > blockEnd) { near = roads.AnyNear(u, limit + Block); blockEnd = at + Block; }
                    bool under = near && UnderRoad(u, half, limit, roads);
                    if (under && cutFrom < 0) cutFrom = at;
                    else if (!under && cutFrom >= 0) { cuts.Add(new float2(cutFrom, at)); cutFrom = -1f; }
                }
                s += len;
            }
            if (cutFrom >= 0) cuts.Add(new float2(cutFrom, s + 1f));
            if (cuts.Count == 0) return whole;
            var pieces = new List<List<float2>>();
            float from = 0f;
            foreach (var c in cuts)
            {
                if (c.x - from >= 0.5f) pieces.Add(SubPolyline(pts, from, c.x));
                from = c.y;
            }
            if (s - from >= 0.5f) pieces.Add(SubPolyline(pts, from, s));
            return pieces;
        }

        static bool UnderRoad(Utm33 u, float half, float limit, IRoadQuery roads)
        {
            if (!roads.Nearest(u, limit, RoadLayer.Ground, out var g)) return false;
            float reach = RoadConstants.FlatHalf(g.Half) + half + CulvertMargin;
            if (g.Distance > reach) return false;
            return !(roads.BridgeSegmentCount > 0 && roads.Nearest(u, reach, RoadLayer.Deck, out var d) && d.Distance <= g.Distance);
        }

        /// <summary>The part of a polyline between two distances along it.</summary>
        static List<float2> SubPolyline(List<float2> pts, float from, float to)
        {
            var o = new List<float2>();
            float s = 0f;
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                float2 a = pts[i], b = pts[i + 1];
                float len = math.distance(a, b), e = s + len;
                if (e >= from && s < to && len > 1e-6f)
                {
                    if (o.Count == 0) o.Add(math.lerp(a, b, math.saturate((from - s) / len)));
                    if (e <= to) o.Add(b);
                    else { o.Add(math.lerp(a, b, math.saturate((to - s) / len))); break; }
                }
                s = e;
            }
            return o;
        }

        public static List<float2> Resample(List<float2> pts, float step)
        {
            var o = new List<float2> { pts[0] };
            for (int i = 1; i < pts.Count; i++)
            {
                float2 a = pts[i - 1], b = pts[i];
                int n = math.max(1, (int)math.ceil(math.distance(a, b) / step));
                for (int k = 1; k <= n; k++) o.Add(math.lerp(a, b, (float)k / n));
            }
            return o;
        }

        /// <summary>How far below the drawn lake surface <see cref="LowerBeds"/> puts the ground inside a lake outline.</summary>
        public const float BedDepth = 0.5f;

        static readonly Comparison<(int row, float x)> byRow = (p, q) => p.row != q.row ? p.row.CompareTo(q.row) : p.x.CompareTo(q.x);

        /// <summary>
        /// Lowers a height grid (row-major from <paramref name="origin"/>, <paramref name="n"/> × <paramref name="n"/> samples
        /// <paramref name="cellM"/> apart) to <see cref="BedDepth"/> below the surface of every lake of <paramref name="near"/>
        /// whose outline holds the sample, so no coarse ground (20 m cells, 1 m steps) shows above the water inside the outline
        /// (the lake-bed strip along Jonsvatnet's shore, 2026-12-09). Samples already lower stay; outside the outlines nothing
        /// changes. Give it the 3 × 3 tiles' bodies (a lake built by a neighbour reaches into this grid). Returns the samples lowered.
        /// </summary>
        public static int LowerBeds(IReadOnlyList<WaterBodies> near, NativeArray<float> heights, int n, float cellM, Utm33 origin, float depth = BedDepth)
        {
            int changed = 0;
            var xs = new List<(int row, float x)>(64);
            foreach (var bodies in near)
            {
                if (bodies == null) continue;
                var off = new float2((float)(bodies.Origin.E - origin.E), (float)(bodies.Origin.N - origin.N));   // bodies' local → grid local
                foreach (var lake in bodies.Lakes)
                {
                    float2 lo = lake.Min + off, hi = lake.Max + off;
                    int c0 = math.max(0, (int)math.ceil(lo.x / cellM)), c1 = math.min(n - 1, (int)math.floor(hi.x / cellM));
                    int r0 = math.max(0, (int)math.ceil(lo.y / cellM)), r1 = math.min(n - 1, (int)math.floor(hi.y / cellM));
                    if (c0 > c1 || r0 > r1) continue;
                    float bed = lake.Level - depth;   // a sloped river's bed follows its surface (LevelAt) below
                    var ring = lake.Ring;
                    // Scanlines (a piece of Mjøsa has thousands of points): the outline's crossings of each grid row, filled
                    // between pairs: the even-odd rule of Geometry2D.PointInRing. Each edge looks only at the rows it passes: every row at every
                    // edge was most of a 70–180 ms frame by a long shore (2027-01-01).
                    xs.Clear();
                    for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
                    {
                        float2 a = ring[i], b = ring[j];
                        int from = math.max(r0, (int)math.floor((math.min(a.y, b.y) + off.y) / cellM)), to = math.min(r1, (int)math.ceil((math.max(a.y, b.y) + off.y) / cellM));
                        for (int r = from; r <= to; r++)
                        {
                            float y = r * cellM - off.y;
                            if ((a.y > y) != (b.y > y)) xs.Add((r, (b.x - a.x) * (y - a.y) / (b.y - a.y) + a.x + off.x));
                        }
                    }
                    xs.Sort(byRow);
                    for (int k = 0; k + 1 < xs.Count; k += 2)   // a closed outline crosses a row an even number of times
                    {
                        int r = xs[k].row;
                        float y = r * cellM - off.y;
                        int ca = math.max(c0, (int)math.floor(xs[k].x / cellM) + 1), cb = math.min(c1, (int)math.ceil(xs[k + 1].x / cellM) - 1);
                        for (int c = ca; c <= cb; c++)
                        {
                            int idx = r * n + c;
                            float b = lake.Surface == null ? bed : lake.LevelAt(new float2(c * cellM, y + off.y) - off) - depth;
                            if (heights[idx] <= b) continue;
                            heights[idx] = b;
                            changed++;
                        }
                    }
                }
            }
            return changed;
        }

        /// <summary>Inside one of the bodies' lake outlines or river ribbons (no sea, no depth).</summary>
        /// <summary><see cref="InLakeOrRiver(WaterBodies, Utm33)"/> in any of several tiles' bodies (a lake built by a neighbour reaches into this tile).</summary>
        public static bool InLakeOrRiver(IReadOnlyList<WaterBodies> near, Utm33 p)
        {
            foreach (var bodies in near) if (InLakeOrRiver(bodies, p)) return true;
            return false;
        }

        public static bool InLakeOrRiver(WaterBodies bodies, Utm33 p)
        {
            if (bodies == null) return false;
            var q = Local(p, bodies.Origin);
            foreach (var lake in bodies.Lakes)
                if (q.x >= lake.Min.x && q.x <= lake.Max.x && q.y >= lake.Min.y && q.y <= lake.Max.y && Geometry2D.PointInRing(q, lake.Ring)) return true;
            foreach (var river in bodies.Rivers)
                if (river.InBox(q) && Geometry2D.PolylineDist2(q, river.Points) <= river.Half * river.Half) return true;
            return false;
        }

        /// <summary>water.js waterAt: the sea (ground ≈ 0 counts as deep), the fjord shore, lakes by outline, rivers by ribbon.</summary>
        public static WaterSample WaterAt(WaterBodies bodies, Utm33 p, float ground)
        {
            float depth = ground < 0.1f ? SeaDepth : math.max(0f, SeaLevel - ground);
            float surface = depth > 0 ? SeaLevel : ground;
            Probe(bodies, p, ground, ref depth, ref surface);
            return new WaterSample(depth, surface);
        }

        /// <summary><see cref="WaterAt(WaterBodies, Utm33, float)"/> over several tiles' bodies, the deepest water counting (a lake built by a neighbour reaches into this tile).</summary>
        public static WaterSample WaterAt(IReadOnlyList<WaterBodies> near, Utm33 p, float ground)
        {
            float depth = ground < 0.1f ? SeaDepth : math.max(0f, SeaLevel - ground);
            float surface = depth > 0 ? SeaLevel : ground;
            foreach (var bodies in near) Probe(bodies, p, ground, ref depth, ref surface);
            return new WaterSample(depth, surface);
        }

        /// <summary>A lake that can carry ice (Core/LakeIce): not flowing water, and above <see cref="MinIceLevel"/> (no brackish lagoons). The sea, fjords and rivers never freeze.</summary>
        public static bool CanFreeze(WaterBodies.Lake lake) => !lake.Flowing && lake.Level > MinIceLevel;

        /// <summary>
        /// The frozen lake of <paramref name="near"/> under a point, if any: one that <see cref="CanFreeze"/> with its level at or above
        /// <paramref name="minFrozenHeight"/> (LakeIce.MinFrozenHeight; +∞ in summer, when nothing is looked up). Its ice top is
        /// level − <see cref="IceDrop"/>.
        /// </summary>
        public static bool FrozenLakeAt(IReadOnlyList<WaterBodies> near, Utm33 p, float minFrozenHeight, out float level)
        {
            level = 0f;
            if (float.IsPositiveInfinity(minFrozenHeight)) return false;
            foreach (var bodies in near)
            {
                if (bodies == null) continue;
                var q = Local(p, bodies.Origin);
                foreach (var lake in bodies.Lakes)
                    if (lake.Level >= minFrozenHeight && CanFreeze(lake) && lake.Contains(q)) { level = lake.Level; return true; }
            }
            return false;
        }

        static void Probe(WaterBodies bodies, Utm33 p, float ground, ref float depth, ref float surface)
        {
            if (bodies != null)
            {
                var q = Local(p, bodies.Origin);
                foreach (var lake in bodies.Lakes)
                {
                    if (q.x < lake.Min.x || q.x > lake.Max.x || q.y < lake.Min.y || q.y > lake.Max.y) continue;
                    if (!Geometry2D.PointInRing(q, lake.Ring)) continue;
                    float level = lake.LevelAt(q);
                    if (level - ground > depth) { depth = level - ground; surface = level; }
                }
                foreach (var river in bodies.Rivers)
                    if (river.InBox(q) && Geometry2D.PolylineDist2(q, river.Points) <= river.Half * river.Half && river.Depth > depth) { depth = river.Depth; surface = ground + river.Depth; }
            }
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct Vertex { public float3 Pos; public float3 Normal; public float2 UV; }

        /// <summary>A lake's size (m, the side of a square as large; the waves' room to grow and the whitecaps, Rally/Water): a piece of a wide lake counts as 3 km.</summary>
        public static float SizeM(WaterBodies.Lake lake)
        {
            if (lake.Wide) return 3000f;
            double a = 0;
            for (int i = 0, j = lake.Ring.Count - 1; i < lake.Ring.Count; j = i++) a += (double)lake.Ring[j].x * lake.Ring[i].y - (double)lake.Ring[i].x * lake.Ring[j].y;
            return (float)math.sqrt(math.abs(a) / 2);
        }

        /// <summary>One mesh for a tile's lakes (ear-clipped, flat at their level; UV.x = 1 where the lake <see cref="CanFreeze"/>, for the
        /// shader's ice; UV.y = <see cref="SizeM"/>, for its waves) and one for its rivers (5-row ribbons, UV u across, v along for flow).</summary>
        public static void BuildMeshes(WaterBodies bodies, Func<Utm33, float> ground, out Mesh lakes, out Mesh rivers)
        {
            lakes = null; rivers = null;
            var verts = new ChunkList<Vertex>(); var idx = new ChunkList<int>();   // in blocks: lists that double cost the web heap a step (9.6 MB in one frame in Oslo, 2026-12-28)
            var tris = new List<int>();
            foreach (var lake in bodies.Lakes)
            {
                if (lake.Surface != null) { SlopedMesh(bodies, lake, verts, idx, tris, steep: false); continue; }
                tris.Clear();
                Geometry2D.EarClip(lake.Ring, tris);
                int b = verts.Count;
                var flag = new float2(CanFreeze(lake) ? 1f : 0f, SizeM(lake));   // the lake shader ripples in world space: UV only carries the flag and the size
                foreach (var p in lake.Ring) verts.Add(new Vertex { Pos = new float3(p.x, lake.Level, p.y), Normal = new float3(0, 1, 0), UV = flag });
                for (int t = 0; t < tris.Count; t += 3) { idx.Add(b + tris[t]); idx.Add(b + tris[t + 2]); idx.Add(b + tris[t + 1]); }   // flip: Unity's y-up left-handed winding
            }
            if (idx.Count > 0) lakes = ToMesh(verts, idx, "Lakes");
            verts.Free(); idx.Free();
            foreach (var lake in bodies.Lakes) if (lake.Surface != null) SlopedMesh(bodies, lake, verts, idx, tris, steep: true);
            foreach (var river in bodies.Rivers)
            {
                Stations(river, bodies.Origin, ground);
                int b = verts.Count, count = station.Count;
                float s = 0;
                for (int i = 0; i < count; i++)
                {
                    float2 at = station[i].xy, prev = station[math.max(0, i - 1)].xy, next = station[math.min(count - 1, i + 1)].xy;
                    float2 t = next - prev; float tl = math.length(t); t = tl > 1e-6f ? t / tl : new float2(0, 1);
                    float2 n = new float2(-t.y, t.x);
                    if (i > 0) s += math.distance(at, prev);
                    float cap = station[i].w, y = math.min(station[i].z + SurfaceLift, cap);   // under a road beside it (KeepUnderRoads)
                    // skirt L, bank L, centre, bank R, skirt R: the skirts hang down so the ribbon never shows daylight on a slope.
                    for (int r = 0; r < 5; r++)
                    {
                        float off = r == 0 ? -(river.Half + SkirtOut) : r == 1 ? -river.Half : r == 2 ? 0 : r == 3 ? river.Half : river.Half + SkirtOut;
                        float drop = r == 0 || r == 4 ? SkirtDrop : 0;
                        var p = at + n * off;
                        // Rally/Water lays it on the drawn ground again (Normal: from the middle to this vertex, and the highest it may stand).
                        verts.Add(new Vertex { Pos = new float3(p.x, y - drop, p.y), Normal = new float3(n.x * off, cap, n.y * off), UV = new float2(r / 4f, s / (2 * river.Half)) });
                    }
                    if (i < count - 1)
                        for (int r = 0; r < 4; r++)
                        {
                            int a = b + i * 5 + r, c = a + 5;
                            idx.Add(a); idx.Add(a + 1); idx.Add(c); idx.Add(a + 1); idx.Add(c + 1); idx.Add(c);
                        }
                }
            }
            if (idx.Count > 0)
            {
                rivers = ToMesh(verts, idx, "Rivers");
                var b = rivers.bounds; b.Expand(new Vector3(0, 120, 0)); rivers.bounds = b;   // the drawn ground may lie tens of metres off the heights used here
            }
            verts.Free(); idx.Free();
        }

        /// <summary>The pieces of a ribbon's line outside the named waterfalls' beds (two points at least each).</summary>
        static List<List<float2>> OutsideFalls(List<float2> pts, List<(float2 a, float2 b, float half)> falls)
        {
            var o = new List<List<float2>>();
            if (falls.Count == 0) { o.Add(pts); return o; }
            var run = new List<float2>();
            foreach (var p in pts)
            {
                if (!WaterBodies.InFall(falls, p)) { run.Add(p); continue; }
                if (run.Count > 1) o.Add(run);
                run = new List<float2>();
            }
            if (run.Count > 1) o.Add(run);
            return o;
        }

        static readonly List<float4> station = new List<float4>(256);
        /// <summary>A ribbon's stations (x, y, ground, cap) into <see cref="station"/>: its points, and one half way between two where it falls more than 0.3 (rock steps between them).</summary>
        static void Stations(WaterBodies.River river, Utm33 origin, Func<Utm33, float> ground)
        {
            station.Clear();
            for (int i = 0; i < river.Points.Count; i++)
            {
                var p = river.Points[i];
                float h = ground(origin + (double2)p), free = river.Half >= 2.5f ? RiverCap : NoCap, cap = river.Cap != null ? math.min(river.Cap[i], free) : free;
                if (i > 0)
                {
                    var l = station[station.Count - 1];
                    if (math.abs(h - l.z) > 0.3f * math.distance(p, l.xy)) { var m = (p + l.xy) / 2; station.Add(new float4(m, ground(origin + (double2)m), math.min(cap, l.w))); }
                }
                station.Add(new float4(p, h, cap));
            }
        }
        const float NoCap = 1e5f;
        /// <summary>The same for a river (half width from 2.5 m): Rally/Water draws it further off than a stream.</summary>
        const float RiverCap = 2e5f;

        /// <summary>A sloped river area's mesh: its outline cut into <see cref="SlopeStep"/> cells (rows first), each piece ear-clipped, every vertex at <see cref="WaterBodies.Lake.LevelAt"/>.</summary>
        static void SlopedMesh(WaterBodies bodies, WaterBodies.Lake lake, ChunkList<Vertex> verts, ChunkList<int> idx, List<int> tris, bool steep)
        {
            var path = new PathD(lake.Ring.Count);
            foreach (var p in lake.Ring) path.Add(new PointD(p.x, p.y));
            var piece = new List<float2>();
            float step = steep ? SlopeStep / 4 : SlopeStep;   // steep: every 4 m, laid on the drawn ground by the shader
            int per = steep ? 4 : 1;
            var falling = steep ? FallingWater(bodies, lake, path) : null;
            if (steep && falling == null) return;
            for (int j = 0; j < (lake.SurfH - 1) * per; j++)
            {
                double y0 = lake.SurfLo.y + j * step;
                PathsD row = null;
                for (int i = 0; i < (lake.SurfW - 1) * per; i++)
                {
                    if (steep ? !falling[j / per * (lake.SurfW - 1) + i / per] : SteepCell(lake, i, j)) continue;
                    // A named fall's bed (World/Nature) with more than 3 m of drop in it: no flat square of river over the falling water (Vøringsfossen's ledge). The pool at its foot stays.
                    if (!steep && bodies.Falls.Count > 0 && Drop(lake, i, j) > 3f && WaterBodies.InFall(bodies.Falls, lake.SurfLo + new float2(i + 0.5f, j + 0.5f) * SlopeStep, SlopeStep * 0.6f)) continue;
                    if (row == null) row = Clipper.RectClip(new RectD(lake.SurfLo.x, y0, lake.SurfLo.x + (lake.SurfW - 1) * SlopeStep, y0 + step), path);
                    if (row.Count == 0) break;
                    double x0 = lake.SurfLo.x + i * step;
                    foreach (var cell in Clipper.RectClip(new RectD(x0, y0, x0 + step, y0 + step), row))
                    {
                        piece.Clear();
                        foreach (var q in cell) piece.Add(new float2((float)q.x, (float)q.y));
                        if (piece.Count < 3) continue;
                        tris.Clear();
                        Geometry2D.EarClip(piece, tris);
                        int b = verts.Count;
                        foreach (var p in piece)
                        {
                            float y = lake.LevelAt(p);
                            verts.Add(steep ? new Vertex { Pos = new float3(p.x, y, p.y), Normal = new float3(0, RiverCap, 0), UV = new float2(AreaUv, -y / 3f) }
                                : new Vertex { Pos = new float3(p.x, y, p.y), Normal = new float3(0, 1, 0), UV = float2.zero });
                        }
                        for (int t = 0; t < tris.Count; t += 3) { idx.Add(b + tris[t]); idx.Add(b + tris[t + 2]); idx.Add(b + tris[t + 1]); }
                    }
                }
            }
        }

        /// <summary>UV.x of a river area's steep water in the rivers' mesh (Rally/Water: white water with no banks of its own).</summary>
        const float AreaUv = 2.5f;

        /// <summary>
        /// A <see cref="SlopeStep"/> cell of a sloped river falling more than 24°: no surface but falling water (Låtefossen's river area lay over its falls as
        /// green plates, metres over the rock, 2026-12-25). Drawn with the streams, on the ground and white.
        /// </summary>
        static bool SteepCell(WaterBodies.Lake lake, int i, int j) => Drop(lake, i, j) > 0.45f * SlopeStep;
        static float Drop(WaterBodies.Lake lake, int i, int j)
        {
            int k = j * lake.SurfW + i;
            float a = lake.Surface[k], b = lake.Surface[k + 1], c = lake.Surface[k + lake.SurfW], d = lake.Surface[k + lake.SurfW + 1];
            return math.max(math.max(a, b), math.max(c, d)) - math.min(math.min(a, b), math.min(c, d));
        }

        /// <summary>
        /// The <see cref="SteepCell"/>s of a sloped river that are falling water (row-major, SurfW − 1 a row; null: none). The map's outline also laps up the rock beside the river, and is
        /// wider than a named fall (Vøringsfossen: pale triangles on the gorge's wall, 2026-12-26). So: water comes from above, from the river's calm cells, a ribbon that ends here or
        /// the next tile, down through steep cells; a steep cell nothing runs into is the bank. And a named fall (World/Nature) draws the steep cells joined to its bed, to <see cref="NatureSites.SameFallM"/>.
        /// </summary>
        static bool[] FallingWater(WaterBodies bodies, WaterBodies.Lake lake, PathD path)
        {
            int w = lake.SurfW - 1, h = lake.SurfH - 1;
            bool any = false;
            for (int j = 0; j < h && !any; j++) for (int i = 0; i < w && !any; i++) any = SteepCell(lake, i, j);
            if (!any) return null;
            var steep = new bool[w * h]; var falling = new bool[w * h];
            var todo = new Queue<int2>();
            float2 Mid(int i, int j) => lake.SurfLo + new float2(i + 0.5f, j + 0.5f) * SlopeStep;
            float Mean(int i, int j) { int k = j * lake.SurfW + i; return (lake.Surface[k] + lake.Surface[k + 1] + lake.Surface[k + lake.SurfW] + lake.Surface[k + lake.SurfW + 1]) / 4; }
            for (int j = 0; j < h; j++)
            {
                double y0 = lake.SurfLo.y + j * SlopeStep;
                var row = Clipper.RectClip(new RectD(lake.SurfLo.x, y0, lake.SurfLo.x + w * SlopeStep, y0 + SlopeStep), path);
                if (row.Count == 0) continue;
                for (int i = 0; i < w; i++)
                {
                    double x0 = lake.SurfLo.x + i * SlopeStep;
                    if (Clipper.RectClip(new RectD(x0, y0, x0 + SlopeStep, y0 + SlopeStep), row).Count == 0) continue;
                    if (!SteepCell(lake, i, j)) { todo.Enqueue(new int2(i, j)); continue; }
                    steep[j * w + i] = true;
                    bool fed = x0 <= 0 || y0 <= 0 || x0 + SlopeStep >= TileScheduler.CoarseSize || y0 + SlopeStep >= TileScheduler.CoarseSize;
                    for (int k = 0; k < bodies.Rivers.Count && !fed; k++)
                        foreach (var p in bodies.Rivers[k].Points) if (math.cmax(math.abs(p - Mid(i, j))) <= SlopeStep * 1.5f) { fed = true; break; }
                    if (fed) { falling[j * w + i] = true; todo.Enqueue(new int2(i, j)); }
                }
            }
            Spread(falling, (from, to) => Mean(to.x, to.y) <= Mean(from.x, from.y) + 1f);
            if (bodies.Falls.Count == 0) return falling;
            var named = new bool[w * h];
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                    if (steep[j * w + i] && WaterBodies.InFall(bodies.Falls, Mid(i, j), SlopeStep * 0.6f)) { named[j * w + i] = true; todo.Enqueue(new int2(i, j)); }
            Spread(named, (from, to) => WaterBodies.InFall(bodies.Falls, Mid(to.x, to.y), NatureSites.SameFallM));
            for (int k = 0; k < named.Length; k++) falling[k] &= !named[k];
            return falling;

            void Spread(bool[] into, Func<int2, int2, bool> runs)
            {
                while (todo.Count > 0)
                {
                    var c = todo.Dequeue();
                    for (int j = math.max(0, c.y - 1); j <= math.min(h - 1, c.y + 1); j++)
                        for (int i = math.max(0, c.x - 1); i <= math.min(w - 1, c.x + 1); i++)
                            if (steep[j * w + i] && !into[j * w + i] && runs(c, new int2(i, j))) { into[j * w + i] = true; todo.Enqueue(new int2(i, j)); }
                }
            }
        }

        static Mesh ToMesh(ChunkList<Vertex> verts, ChunkList<int> idx, string name)
        {
            var data = Mesh.AllocateWritableMeshData(1);
            var md = data[0];
            md.SetVertexBufferParams(verts.Count,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2));
            var vb = md.GetVertexData<Vertex>();
            for (int i = 0; i < verts.Count; i++) vb[i] = verts[i];
            md.SetIndexBufferParams(idx.Count, IndexFormat.UInt32);
            var ib = md.GetIndexData<uint>();
            for (int i = 0; i < idx.Count; i++) ib[i] = (uint)idx[i];
            md.subMeshCount = 1;
            md.SetSubMesh(0, new SubMeshDescriptor(0, idx.Count), MeshUpdateFlags.DontRecalculateBounds);
            var mesh = new Mesh { name = name };
            Mesh.ApplyAndDisposeWritableMeshData(data, mesh);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>A square sea plane mesh (keep it under the camera: TileWorld moves it with the car).</summary>
        public static Mesh SeaPlane(float size)
        {
            var mesh = new Mesh { name = "Sea" };
            float h = size / 2;
            mesh.SetVertices(new List<Vector3> { new Vector3(-h, 0, -h), new Vector3(h, 0, -h), new Vector3(h, 0, h), new Vector3(-h, 0, h) });
            mesh.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(size / 20, 0), new Vector2(size / 20, size / 20), new Vector2(0, size / 20) });
            mesh.SetNormals(new List<Vector3> { Vector3.up, Vector3.up, Vector3.up, Vector3.up });
            mesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
            return mesh;
        }

        /// <summary>
        /// GameObjects for a tile's water under <paramref name="parent"/> (placed at the tile origin): renderers only. Until 2027-01-01 also a trigger
        /// box for every second point of a river, up to 65 ms in one frame, for no more than the first ring when the car drove in: <see cref="WaterAt"/> tells that.
        /// </summary>
        public static GameObject CreateTileObject(Mesh lakes, Mesh rivers, Material lakeMaterial, Material riverMaterial, Transform parent, float3 worldOrigin)
        {
            var root = new GameObject("Water") { layer = RallyLayers.Water };
            root.transform.SetParent(parent, false);
            root.transform.position = worldOrigin;
            if (lakes != null)
            {
                var go = new GameObject("Lakes") { layer = RallyLayers.Water };
                go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = lakes;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = lakeMaterial; mr.shadowCastingMode = ShadowCastingMode.Off;
            }
            if (rivers != null)
            {
                var go = new GameObject("Rivers") { layer = RallyLayers.Water };
                go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = rivers;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = riverMaterial; mr.shadowCastingMode = ShadowCastingMode.Off;
            }
            return root;
        }
    }

    /// <summary>
    /// The car's wake: a small half-float texture (every device can blend those) over a window around the car (256 texels over 128 m) that the
    /// water shader adds foam from. <see cref="Add"/> queues a splat; <see cref="Update"/> decays the texture,
    /// stamps the splats and re-uploads it (128 KB). The window follows the car in whole texels. Once the foam has
    /// decayed below <see cref="Quiet"/> the texture is cleared and left alone until the next splat: shifting, decaying and
    /// uploading an empty window every frame was ~2.8 ms a frame in the editor drives (2026-11-30), the car almost never in water.
    /// </summary>
    public sealed class WaterWake : IDisposable
    {
        public const int Res = 256;
        public const float SizeM = 128f;
        public readonly Texture2D Texture;
        NativeArray<float> cells = new NativeArray<float>(Res * Res, Allocator.Persistent);
        readonly List<(float2 xz, float strength)> splats = new List<(float2, float)>(32);
        float2 origin;
        /// <summary>The texture may hold foam (false: all zero, nothing to shift, decay or upload).</summary>
        bool live = true;
        /// <summary>Foam weaker than this is cleared (Water.shader adds at most the wake's value to the foam: far below one 8-bit step).</summary>
        public const float Quiet = 1e-4f;
        /// <summary>True while the wake holds foam (tests).</summary>
        public bool Live => live;
        static readonly int TexId = Shader.PropertyToID("_WakeTex"), WindowId = Shader.PropertyToID("_WakeWindow");

        public WaterWake()
        {
            Texture = new Texture2D(Res, Res, TextureFormat.RHalf, false, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "Wake" };
            Shader.SetGlobalTexture(TexId, Texture);
        }

        /// <summary>A disturbance at a world XZ (wheels in water, a splash); strength 0..1.</summary>
        public void Add(float2 xz, float strength) { if (splats.Count < 32) splats.Add((xz, strength)); }

        public void Update(float2 carXZ, float dt)
        {
            const float texel = SizeM / Res;
            float2 want = math.floor((carXZ - SizeM / 2) / texel) * texel;
            if (!live && splats.Count == 0)
            {
                // Nothing on the water: an empty window stays empty wherever it is; only the shader's window moves.
                if (math.any(want != origin)) { origin = want; Shader.SetGlobalVector(WindowId, new Vector4(origin.x, origin.y, SizeM, 0)); }
                return;
            }
            if (math.any(want != origin))
            {
                // Shift the window in whole texels so existing foam stays where it is on the water.
                int2 shift = (int2)math.round((want - origin) / texel);
                var copy = new NativeArray<float>(cells, Allocator.Temp);
                for (int y = 0; y < Res; y++)
                    for (int x = 0; x < Res; x++)
                    {
                        int sx = x + shift.x, sy = y + shift.y;
                        cells[y * Res + x] = sx >= 0 && sy >= 0 && sx < Res && sy < Res ? copy[sy * Res + sx] : 0;
                    }
                copy.Dispose();
                origin = want;
            }
            float decay = math.exp(-dt * 0.9f), peak = 0f;
            for (int i = 0; i < cells.Length; i++) { float v = cells[i] * decay; cells[i] = v; peak = math.max(peak, v); }
            foreach (var (xz, strength) in splats)
            {
                int2 c = (int2)((xz - origin) / texel);
                for (int dy = -3; dy <= 3; dy++)
                    for (int dx = -3; dx <= 3; dx++)
                    {
                        int x = c.x + dx, y = c.y + dy;
                        if (x < 0 || y < 0 || x >= Res || y >= Res) continue;
                        float w = strength * math.saturate(1 - math.sqrt(dx * dx + dy * dy) / 3.5f);
                        cells[y * Res + x] = math.min(1f, cells[y * Res + x] + w);
                        peak = math.max(peak, cells[y * Res + x]);
                    }
            }
            splats.Clear();
            live = peak >= Quiet;
            if (!live) for (int i = 0; i < cells.Length; i++) cells[i] = 0f;   // uploaded once more as all zero, then left alone
            var upload = Texture.GetPixelData<half>(0);
            for (int i = 0; i < cells.Length; i++) upload[i] = (half)cells[i];
            Texture.Apply(false, false);
            Shader.SetGlobalVector(WindowId, new Vector4(origin.x, origin.y, SizeM, 0));
        }

        public void Dispose() { cells.Dispose(); RallyObjects.Destroy(Texture); }
    }
}

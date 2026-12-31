using System;
using System.IO;
using System.Text;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewPits</c> (owner rule 2026-12-15, "no holes in the ground"; editor only, measuring): every loaded coarse tile on a 4 m
    /// lattice, the drawn ground (<see cref="TileWorld.CarvedHeightAt"/>) against the natural DTM (<see cref="TileWorld.BaseHeightAt"/>) and
    /// whatever is drawn over it. A pit: more than <see cref="PitDepth"/> under the natural ground and under any water surface there, not
    /// in a tunnel, under a deck, nor in a road's cutting (within its flat band + CutRun × the depth: counted apart). Of those, a hole has the
    /// drawn ground 24 m away over 3 m higher in at least 6 of 8 directions (a basin or a trench; a cutting or a pad on a slope is open
    /// downhill). Writes DIR/pits.txt (holes, pits, worst, the deepest clusters).
    /// </summary>
    public static partial class PreviewShots
    {
        static bool pitSurvey;
        const float PitDepth = 3f, PitStep = 4f;
        /// <summary>A road graded more than this under the natural ground at its centre line (outside tunnels) is listed as a trench.</summary>
        const float DeepRoad = 6f;

        /// <summary>Drawn water higher than this under the road surface counts as water over the road (owner 2026-12-16, Fv258).</summary>
        const float WetTol = 0.1f;
        static int wetRoads; static float wetWorst; static string wetLL = "-";
        static readonly System.Collections.Generic.List<string> wetList = new System.Collections.Generic.List<string>();
        static readonly System.Collections.Generic.List<WaterBodies> wetNear = new System.Collections.Generic.List<WaterBodies>(9);

        /// <summary>The drawn lakes and rivers at a point (not the car's wading depth): a lake at its level, a river ribbon on the natural ground + SurfaceLift.</summary>
        static void DrawnWater(Utm33 p, System.Action<float> level)
        {
            wetNear.Clear();
            for (int dj = -1; dj <= 1; dj++)
                for (int di = -1; di <= 1; di++)
                {
                    var b = world.WaterBodiesAt(p + new double2(di * TileScheduler.CoarseSize, dj * TileScheduler.CoarseSize));
                    if (b != null && !wetNear.Contains(b)) wetNear.Add(b);
                }
            foreach (var bodies in wetNear)
            {
                var q = new float2((float)(p.E - bodies.Origin.E), (float)(p.N - bodies.Origin.N));
                foreach (var lake in bodies.Lakes) if (lake.Contains(q)) level(lake.LevelAt(q));
                foreach (var river in bodies.Rivers)
                    if (river.InBox(q) && Geometry2D.PolylineDist2(q, river.Points) <= river.Half * river.Half) level(river.TopAt(q, world.BaseHeightAt(p)));
            }
        }

        /// <summary>
        /// Water drawn inside a road tube (owner 2026-12-24, Oslo: "some are flooded w water"): the sea plane, a lake or a river standing between the tube's
        /// floor and its crown. Metres of centre line per way and water; <paramref name="cleared"/> asks whether the game leaves the water out there.
        /// </summary>
        static string WetTubes(System.Collections.Generic.List<Rally.Roads.NetPiece> tubes, System.Func<Utm33, float, bool> cleared, StringBuilder sb)
        {
            double sea = 0, fresh = 0, left = 0;
            foreach (var pc in tubes)
            {
                if (pc.Tunnel != Rally.Roads.TunnelKind.Tube) continue;
                float crown = RoadConstants.TunnelCrown(pc.Spec.Half, pc.Spec.Tube);
                double wsea = 0, wfresh = 0; float lo = float.PositiveInfinity; double2 at = pc.Points[0];
                for (int i = 0; i + 1 < pc.Points.Count; i++)
                {
                    double seg = math.distance(pc.Points[i], pc.Points[i + 1]);
                    int k = math.max(1, (int)math.ceil(seg));
                    for (int j = 0; j < k; j++)
                    {
                        double u = (j + 0.5) / k; var q = math.lerp(pc.Points[i], pc.Points[i + 1], u);
                        float floor = (float)math.lerp(pc.Heights[i], pc.Heights[i + 1], u) + RoadConstants.RoadLift;
                        lo = math.min(lo, floor);
                        var p = new Utm33(q.x, q.y);
                        // The tube is drawn as wide as the road is there, not as the piece's widest.
                        float roof = world.Roads.Nearest(p, 16, RoadLayer.Tunnel, out var hit) && hit.Id == pc.Way ? RoadConstants.TunnelCrown(hit.Half, hit.Tube) : crown;
                        bool In(float y) => y > floor && y < floor + roof;
                        void Count(float y, bool salt)
                        {
                            if (!In(y)) return;
                            if (salt) wsea += seg / k; else wfresh += seg / k;
                            if (wsea + wfresh <= seg / k + 1e-6) at = q;
                            if (cleared(p, y)) return;
                            left += seg / k;
                            sb.Append(FormattableString.Invariant($"  not cleared {LL(q)} way {pc.Way} water {y:0.00} floor {floor:0.00} crown {roof:0.0}\n"));
                        }
                        Count(Water.SeaLevel, true);
                        float top = float.NaN;
                        DrawnWater(p, y => { if (In(y)) top = y; });
                        if (!float.IsNaN(top)) Count(top, false);
                    }
                }
                sea += wsea; fresh += wfresh;
                if (wsea + wfresh > 0)
                    sb.Append(FormattableString.Invariant($"{pc.Way} \"{(pc.Raw?.Tags != null && pc.Raw.Tags.TryGetValue("name", out var nm) ? nm : "-")}\" sea {wsea:0} fresh {wfresh:0} lowest {lo:0.0} first {LL(at)}\n"));
            }
            return FormattableString.Invariant($"water in tubes: sea {sea:0} m, lakes and rivers {fresh:0} m, not cleared {left:0} m");
        }

        /// <summary>
        /// On a road's carriageway or shoulder (ground layer): the lakes and rivers of the 3 × 3 coarse tiles around it (Water.WaterAt
        /// against the road surface, no sea) — counted where their surface stands over the road surface less <see cref="WetTol"/>.
        /// </summary>
        static void WetRoad(Utm33 p)
        {
            var roads = world.Roads;
            if (roads == null || !roads.Nearest(p, 12, RoadLayer.Ground, out var g) || g.Distance > g.Half + RoadConstants.ShoulderOf(g.Half)) return;
            if (world.TunnelAt(FloatingOrigin.ToWorldXZ(p), out _)) return;
            float road = g.RoadY + RoadConstants.RoadLift;
            float top = float.NegativeInfinity;
            DrawnWater(p, y => top = math.max(top, y));
            if (float.IsNegativeInfinity(top)) return;
            var w = new WaterSample(1f, top);
            float over = w.SurfaceY - road;
            if (over <= -WetTol) return;
            wetRoads++;
            var ll = Proj.ToLatLon(p);
            string at = FormattableString.Invariant($"{ll.Lat:0.000000},{ll.Lon:0.000000}");
            if (over > wetWorst) { wetWorst = over; wetLL = at; }
            if (wetList.Count < 400) wetList.Add(FormattableString.Invariant($"wet road way {g.Id} at {at}: water {w.SurfaceY:0.00} road {road:0.00}"));
        }

        static double pitSince, pitStill; static int pitUnfinished;
        /// <summary>
        /// The ground is finished: every loaded coarse tile has its roads, water and houses in and none waits for its carve, for 20 s on end; 600 s at most, and what is
        /// unfinished then stands in the result. The audit used to run 25 s after the first trees: two runs of one place counted other ground (Eiganes 2026-12-28, 41 overlays still queued).
        /// </summary>
        static bool PitSettled(double now)
        {
            if (pitSince == 0) { pitSince = now; pitStill = now; }
            pitUnfinished = world.GetStats().Pending + world.RecarvePending;
            foreach (var t in world.Tiles.Values)
                if (t.Key.Kind == TileKind.Coarse && (!t.HasHeights || !world.FeaturesIn(t.Key.Origin + new double2(t.Key.SizeM / 2, t.Key.SizeM / 2)))) pitUnfinished++;
            if (pitUnfinished > 0) pitStill = now;
            if (now - pitStill < 20 && now - pitSince < 600) return false;
            Debug.Log(FormattableString.Invariant($"PreviewShots pits: ground finished after {now - pitSince:0} s, unfinished {pitUnfinished}"));
            return true;
        }

        static void PitAudit()
        {
            var roads = world.Roads;
            wetRoads = 0; wetWorst = -WetTol; wetLL = "-"; wetList.Clear();
            int samples = 0, pits = 0, cuts = 0, beds = 0, holes = 0; float worst = 0; string worstLL = "-";
            var sb = new StringBuilder();
            var hist = new int[4];
            var deep = new System.Collections.Generic.Dictionary<long, (int n, float worst, string at)>();   // 3-5, 5-10, 10-50, > 50 m
            var clusters = new System.Collections.Generic.Dictionary<long, (int n, float worst, string at)>();
            foreach (var kv in world.Tiles)
            {
                var key = kv.Key; var t = kv.Value;
                if (key.Kind != TileKind.Coarse || !t.HasHeights) continue;
                int n = (int)(key.SizeM / PitStep);
                for (int j = 0; j < n; j++)
                    for (int i = 0; i < n; i++)
                    {
                        var p = key.Origin + new double2((i + 0.5) * PitStep, (j + 0.5) * PitStep);
                        samples++;
                        WetRoad(p);
                        float drawn = world.CarvedHeightAt(p), natural = world.BaseHeightAt(p);
                        if (float.IsNaN(drawn) || float.IsNaN(natural) || drawn >= natural - PitDepth) continue;
                        var xz = FloatingOrigin.ToWorldXZ(p);
                        if (world.TunnelAt(xz, out _)) continue;
                        var w = world.WaterAt(xz);
                        if (w.Depth > 0 && drawn >= w.SurfaceY - PitDepth) continue;   // covered by water no deeper than that
                        // A road's cutting: the slope from its flat band up to the natural ground (CutRun per metre of depth) is drawn ground, not a hole.
                        float cutReach = RoadConstants.FlatHalf(8f) + (natural - drawn) * RoadConstants.CutRun + 2f;
                        if (roads != null && roads.Nearest(p, cutReach + 8f, RoadLayer.Ground, out var g) && g.Distance <= RoadConstants.FlatHalf(g.Half) + (natural - drawn) * RoadConstants.CutRun + 2f)
                        {
                            cuts++;
                            // The road itself graded deep under the natural ground at its centre line: a trench, listed per way.
                            float sunk = world.BaseHeightAt(new Utm33(g.Point.x, g.Point.y)) - g.RoadY;
                            if (sunk > DeepRoad && !world.TunnelAt(FloatingOrigin.ToWorldXZ(new Utm33(g.Point.x, g.Point.y)), out _))   // a tube is under the ground
                            {
                                deep.TryGetValue(g.Id, out var dr);
                                var gl = Proj.ToLatLon(new Utm33(g.Point.x, g.Point.y));
                                if (sunk > dr.worst) deep[g.Id] = (dr.n + 1, sunk, FormattableString.Invariant($"{gl.Lat:0.000000},{gl.Lon:0.000000}"));
                                else deep[g.Id] = (dr.n + 1, dr.worst, dr.at);
                            }
                            continue;
                        }
                        // Nor a railway's or a path's (they are no roads of the graph).
                        if (roads is IJunctionSurfaces js && js.NearestJunctionKerb(p, (natural - drawn) * RoadConstants.CutRun + 12f, out double kd, out _, out float kf) && kd <= kf + (natural - drawn) * RoadConstants.CutRun + 2f) { cuts++; beds++; continue; }
                        if (roads != null && roads.Nearest(p, 40, RoadLayer.Deck, out var d) && d.Distance <= RoadConstants.DeckHalf(d.Half) + 2f) continue;
                        pits++;
                        float depth = natural - drawn;
                        // A hole (a basin or a trench, not a cutting or a pad on a slope): the drawn ground 24 m away is over 3 m higher
                        // in at least 6 of 8 directions.
                        int higher = 0;
                        for (int k = 0; k < 8; k++)
                        {
                            float an = k * math.PI / 4;
                            if (world.CarvedHeightAt(p + new double2(math.cos(an) * 24, math.sin(an) * 24)) > drawn + PitDepth) higher++;
                        }
                        if (higher >= 6) holes++;
                        var ll = Proj.ToLatLon(p);
                        if (depth > worst) { worst = depth; worstLL = FormattableString.Invariant($"{ll.Lat:0.000000},{ll.Lon:0.000000}"); }
                        hist[depth < 5 ? 0 : depth < 10 ? 1 : depth < 50 ? 2 : 3]++;
                        if (higher < 6) continue;   // the clusters list the holes
                        long ck = (long)math.floor(p.E / 256) * 100000L + (long)math.floor(p.N / 256);
                        clusters.TryGetValue(ck, out var cl);
                        string here = FormattableString.Invariant($"{ll.Lat:0.000000},{ll.Lon:0.000000} drawn {drawn:0.0} natural {natural:0.0}");
                        clusters[ck] = (cl.n + 1, math.max(cl.worst, depth), depth >= cl.worst ? here : cl.at);
                        if (pits <= 100) sb.Append(FormattableString.Invariant($"pit {ll.Lat:0.000000},{ll.Lon:0.000000} drawn {drawn:0.0} natural {natural:0.0} water {(w.Depth > 0 ? w.SurfaceY : float.NaN):0.0}\n"));
                    }
            }
            string wetHead = FormattableString.Invariant($"# water over roads: {wetRoads} road samples with drawn water over the road surface - {WetTol} m (fords not told apart), worst {wetWorst:0.00} m at {wetLL}\n");
            for (int k = 0; k < math.min(40, wetList.Count); k++) wetHead += wetList[k] + "\n";
            Debug.Log("PreviewShots water over roads: " + wetHead.Split('\n')[0]);
            string head = FormattableString.Invariant($"# pit audit: samples {samples}, unfinished {pitUnfinished}, holes {holes}, pits {pits} (road cuttings {cuts}, of them {beds} of railways, paths and junctions, not counted), worst {worst:0.0} m at {worstLL}; depth 3-5 m {hist[0]}, 5-10 m {hist[1]}, 10-50 m {hist[2]}, > 50 m {hist[3]}; {clusters.Count} hole clusters of 256 m\n");
            head += FormattableString.Invariant($"# roads graded over {DeepRoad:0} m under the natural ground (trenches): {deep.Count}\n");
            var dl = new System.Collections.Generic.List<(long id, (int n, float worst, string at) v)>();
            foreach (var kv in deep) dl.Add((kv.Key, kv.Value));
            dl.Sort((x, y) => y.v.worst.CompareTo(x.v.worst));
            for (int k = 0; k < math.min(40, dl.Count); k++) head += FormattableString.Invariant($"trench way {dl[k].id}: {dl[k].v.worst:0.0} m under the ground at {dl[k].v.at} ({dl[k].v.n} samples)\n");
            var top = new System.Collections.Generic.List<(int n, float worst, string at)>(clusters.Values);
            top.Sort((a, b) => b.worst.CompareTo(a.worst));
            for (int k = 0; k < math.min(60, top.Count); k++) head += FormattableString.Invariant($"cluster {top[k].n} samples, worst {top[k].worst:0.0} m at {top[k].at}\n");
            Debug.Log("PreviewShots pits: " + head.Trim());
            File.WriteAllText(Path.Combine(outDir, "pits.txt"), head + wetHead + sb);
        }
    }
}

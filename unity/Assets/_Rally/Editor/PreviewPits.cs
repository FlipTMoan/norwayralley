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

        static void PitAudit()
        {
            var roads = world.Roads;
            int samples = 0, pits = 0, cuts = 0, holes = 0; float worst = 0; string worstLL = "-";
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
            string head = FormattableString.Invariant($"# pit audit: samples {samples}, holes {holes}, pits {pits} (road cuttings {cuts} not counted), worst {worst:0.0} m at {worstLL}; depth 3-5 m {hist[0]}, 5-10 m {hist[1]}, 10-50 m {hist[2]}, > 50 m {hist[3]}; {clusters.Count} hole clusters of 256 m\n");
            head += FormattableString.Invariant($"# roads graded over {DeepRoad:0} m under the natural ground (trenches): {deep.Count}\n");
            var dl = new System.Collections.Generic.List<(long id, (int n, float worst, string at) v)>();
            foreach (var kv in deep) dl.Add((kv.Key, kv.Value));
            dl.Sort((x, y) => y.v.worst.CompareTo(x.v.worst));
            for (int k = 0; k < math.min(40, dl.Count); k++) head += FormattableString.Invariant($"trench way {dl[k].id}: {dl[k].v.worst:0.0} m under the ground at {dl[k].v.at} ({dl[k].v.n} samples)\n");
            var top = new System.Collections.Generic.List<(int n, float worst, string at)>(clusters.Values);
            top.Sort((a, b) => b.worst.CompareTo(a.worst));
            for (int k = 0; k < math.min(60, top.Count); k++) head += FormattableString.Invariant($"cluster {top[k].n} samples, worst {top[k].worst:0.0} m at {top[k].at}\n");
            Debug.Log("PreviewShots pits: " + head.Trim());
            File.WriteAllText(Path.Combine(outDir, "pits.txt"), head + sb);
        }
    }
}

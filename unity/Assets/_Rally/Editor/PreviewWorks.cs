using System.Collections.Generic;
using System.IO;
using System.Text;
using Rally.Core;
using Rally.Presentation;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewWorks</c> (2026-12-25, with <c>&amp;works=400</c> in the query): waits for the roadworks site, surveys it and shoots it. The survey, DIR/works.txt:
    /// <c>in_free_lane</c> = solids (Props, Buildings, Trees) and boards or cones a 2.1 m wide car meets on its line past the works, both ways (0),
    /// <c>posts_on_road</c> = its sign posts and light poles on any road's flat band (0). The shots: a driver's view on the approach, at the
    /// light, beside the works and coming the other way, and close views of the machines.
    /// </summary>
    public static partial class PreviewShots
    {
        static bool worksShots;
        static double worksWait;

        static void WorksTick(double now)
        {
            if (worksWait == 0) worksWait = now;
            RoadworksSite s = null;
            foreach (var x in game.RoadworksSites) { s = x; break; }
            if (s == null && now - worksWait < 70 || !ContinuityReady(now)) return;
            if (s == null)   // none here: where there could be one, for the next run's start
            {
                var sb = new StringBuilder("works: no site\n"); WorksPlaces(sb);
                File.WriteAllText(Path.Combine(outDir, "works.txt"), sb.ToString()); Debug.Log("PreviewShots roadworks: " + sb.ToString().TrimEnd());
                Finish(0); return;
            }
            Plan();   // the camera, the target, then WorksPlan
            step = 2;
        }

        static void WorksPlan(CameraRig rig)
        {
            RoadworksSite s = null;
            foreach (var x in game.RoadworksSites) { s = x; break; }
            if (rig != null) rig.enabled = false;
            void Pose(string name, float at, float lat, float up, float to, float toLat, float toUp)
                => shots.Enqueue((name, () => { float2 a = FloatingOrigin.ToWorldXZ(U(s.At(at, lat))), b = FloatingOrigin.ToWorldXZ(U(s.At(to, toLat))); Look(a, up, b, toUp); }));
            float h = s.Half * 0.5f, l = s.Length;
            Pose("00_warm", -60, h, 1.25f, 20, 0, 1f); Pose("00_warm2", -60, h, 1.25f, 20, 0, 1f);
            Pose("01_approach_sign", -228, h, 1.25f, -150, h, 1.6f);
            Pose("02_approach_limit", -150, h, 1.25f, -60, h, 1.3f);
            Pose("03_approach_80m", -105, h, 1.25f, 0, h * 0.5f, 1.2f);
            Pose("04_at_the_light", s.LineA - 3f, h, 1.25f, 10, h * 0.3f, 1.3f);
            Pose("05_taper", -14, s.Line(-14, h), 1.25f, 15, 0, 1.1f);
            Pose("06_beside_truck", 6, s.FreeMid, 1.25f, 30, 0, 1.1f);
            Pose("07_beside_digger", 20, s.FreeMid, 1.25f, 42, 0.5f, 0.9f);
            Pose("08_far_end", l - 12, s.FreeMid, 1.25f, l + 25, 0, 1.1f);
            Pose("09_other_way_warn", l + 228, -h, 1.25f, l + 150, -h, 1.6f);
            Pose("10_other_way_80m", l + 130, -h, 1.25f, l + 20, -h * 0.5f, 1.2f);
            Pose("11_other_way_light", s.LineB + 3f, -h, 1.25f, l - 10, 0, 1.2f);
            Pose("12_other_way_beside", l + 8, s.FreeMid, 1.25f, l - 25, 0.5f, 1f);
            Pose("13_overview", -45, -9f, 11f, 30, 1f, 0f);
            Pose("14_overview_back", l + 45, -9f, 11f, l - 30, 1f, 0f);
            Pose("15_digger", 25, -5f, 2.2f, 30, s.FreeEdge + 1.6f, 1.4f);
            Pose("16_truck", 4, -5.5f, 2.4f, 14, s.FreeEdge + 1.5f, 1.3f);
            Pose("17_panel", -9, 0.2f, 1.5f, 4, s.FreeEdge + 1.6f, 1.5f);
            Pose("18_light_close", -LightClose, s.VergeLat - 2f, 1.5f, -RoadworksSite.LightBefore, s.VergeLat, 1.8f);
            Pose("19_patch", s.PatchFrom - 2f, s.FreeMid, 1.7f, s.PatchFrom + 9f, s.PatchIn + 0.8f, 0f);
            Pose("20_side", l * 0.5f, -26f, 9f, l * 0.5f, 1.5f, 0.5f);
            WorksAudit(s);
        }
        const float LightClose = 31f;
        static Utm33 U(double2 p) => new Utm33(p.x, p.y);

        static void WorksAudit(RoadworksSite s)
        {
            var sb = new StringBuilder();
            var hits = new HashSet<string>();
            int samples = 0, loose = 0;
            Physics.SyncTransforms();
            var things = s.Loose();
            foreach (int way in new[] { 1, -1 })
                for (float x = s.LineA - 5f; x <= s.LineB + 5f; x += 0.5f)
                {
                    samples++;
                    var p = s.At(x, s.Line(x, way * s.Half * 0.5f)); var t = s.Tangent(x);
                    var w = FloatingOrigin.ToWorldXZ(U(p));
                    var c = new Vector3(w.x, world.HeightAtLevel(w, s.RoadY(x)) + 0.95f, w.y);
                    foreach (var h in Physics.OverlapBox(c, new Vector3(1.05f, 0.7f, 0.25f), Quaternion.LookRotation(new Vector3((float)t.x, 0, (float)t.y)), RallyLayers.SolidMask)) hits.Add($"{h.name} at {x:0} m");
                    foreach (var k in things) if (math.abs(k.S - x) < 0.3f && math.abs(k.Lat - s.Line(x, way * s.Half * 0.5f)) < 1.05f + 0.17f) loose++;
                }
            int posts = 0, onRoad = 0;
            var roads = world.Roads;
            void Post(Utm33 u, string what) { posts++; if (roads.Nearest(u, 20, out var hit) && hit.Distance < hit.Flat) { onRoad++; sb.AppendLine($"  {what} {hit.Distance:0.0} m from a road's middle, flat {hit.Flat:0.0}"); } }
            foreach (var kv in RoadworksSigns.Posts(s, roads)) foreach (var post in kv.Value) Post(post.Position, "post " + post.Plates[0].Design.Key);
            Post(s.LightA.Poles[0].Position, "light A"); Post(s.LightB.Poles[0].Position, "light B");
            float rise = 0f; for (float x = -60; x < s.Length + 60; x += 10) rise = math.max(rise, math.abs(s.RoadY(x + 10) - s.RoadY(x)) / 10f);
            sb.Insert(0, $"works: length {s.Length:0} m, road {s.Half * 2:0.0} m, free lane {RoadworksSite.FreeWidth:0.0} m, {s.PostedKmh} to {s.Kmh} km/h, steepest {rise * 100:0.0} %, cycle {s.Timing.Cycle:0.0} s, clearing {s.Timing.AllRed:0.0} s; samples {samples} in_free_lane {hits.Count + loose} posts {posts} posts_on_road {onRoad}\n");
            foreach (var h in hits) sb.AppendLine("  in the free lane: " + h);
            WorksPlaces(sb);
            File.WriteAllText(Path.Combine(outDir, "works.txt"), sb.ToString());
            Debug.Log("PreviewShots roadworks: " + sb.ToString().TrimEnd());
        }

        /// <summary>How many of the loaded map tiles have a place for a site at all, on which class of road, and the road that is fit for one: with one tile
        /// in nine chosen a week in summer this gives how often a driver meets one.</summary>
        static void WorksPlaces(StringBuilder sb)
        {
            if (!(world.Roads is RoadGraph g)) return;
            int tiles = 0, found = 0; var classes = new int[6]; double ms = 0, worst = 0, eligible = 0, main = 0;
            var refused = new SortedDictionary<string, int>(); var spots = new StringBuilder(); var unfit = new SortedDictionary<string, double>();
            foreach (var key in new List<TileKey>(world.Tiles.Keys))
            {
                if (key.Kind != TileKind.Coarse || !g.HasTile(key)) continue;
                tiles++;
                var b = key.Bounds;
                foreach (long node in g.LinkNodes) foreach (var l in g.LinksFrom(node))
                {
                    if (l.From > l.To || l.RoadClass > 3) continue;
                    for (int i = 0; i + 1 < l.Points.Count; i++) if (b.Contains(new Utm33(l.Points[i].x, l.Points[i].y))) { double d = math.distance(l.Points[i], l.Points[i + 1]); main += d; if (RoadworksPlanner.RoadFits(l)) eligible += d; else { string w = l.Oneway != 0 ? "one-way" : l.Tunnel ? "tunnel" : l.Access != RoadAccess.Public ? l.Access.ToString() : !l.Paved ? "gravel" : l.Lanes > 2 ? "lanes" : l.Kmh > 90 || l.Kmh > 0 && l.Kmh < 50 ? "limit" : l.Half < RoadworksPlanner.MinHalf ? "narrow" : "wide"; unfit.TryGetValue(w, out double um); unfit[w] = um + d; } }
                }
                var plan = new RoadworksPlanner(g);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var site = plan.Plan(key, 1384);
                ms += watch.Elapsed.TotalMilliseconds; worst = math.max(worst, watch.Elapsed.TotalMilliseconds);
                foreach (var kv in plan.Refused) { refused.TryGetValue(kv.Key, out int n); refused[kv.Key] = n + kv.Value; }
                if (site == null) continue;
                found++;
                var from = Proj.ToLatLon(U(site.At(site.LineA - 200f, site.Half * 0.5f))); var mid = Proj.ToLatLon(U(site.Mid));
                spots.AppendLine(System.FormattableString.Invariant($"  place {mid.Lat:0.00000},{mid.Lon:0.00000} start {from.Lat:0.00000},{from.Lon:0.00000} length {site.Length:0} road {site.Half * 2:0.0} m, {site.PostedKmh} km/h"));
                var near = g.NearestLink(new Utm33(site.Mid.x, site.Mid.y), 5, out _, true); if (near != null) classes[math.min(5, (int)near.RoadClass)]++;
            }
            sb.Append($"places: tiles {tiles}, with a place {found} (trunk {classes[0]}, primary {classes[1]}, secondary {classes[2]}, tertiary {classes[3]}); roads down to tertiary {main / 1000:0.0} km, fit for a site {eligible / 1000:0.0} km; planning {ms / math.max(1, tiles):0.0} ms a tile, worst {worst:0.0}; refused:");
            foreach (var kv in refused) sb.Append($" {kv.Key} {kv.Value}");
            sb.Append("; not fit:"); foreach (var kv in unfit) sb.Append($" {kv.Key} {kv.Value / 1000:0.0} km");
            sb.AppendLine().Append(spots);
        }
    }
}

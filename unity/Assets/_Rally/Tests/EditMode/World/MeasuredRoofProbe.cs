using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Tests.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// Explicit (not in the normal runs): the 2026-12-17 DOM test bundle (~/rally-bake/work/dom-test/data, bake_building_heights.py)
    /// read through <see cref="BundleSource"/> as the game reads it, every measured building of the two test boxes written to
    /// Logs/dom_probe.csv with the height and roof the game draws today (OSM height, levels or the style's guess) and with the
    /// measurement (tasks/plan_20261217_building_heights.md §3).
    /// </summary>
    [Explicit]
    public class MeasuredRoofProbe : NoSyncContext
    {
        static readonly (string name, Bounds25833 box)[] Areas =
        {
            ("oslo", new Bounds25833(260500, 6647500, 263500, 6650500)),
            ("lill", new Bounds25833(254300, 6782600, 257300, 6785600)),
        };

        static bool Tagged(Dictionary<string, string> tags, out float eaves, out string src)
        {
            eaves = 0; src = "guess";
            float Lead(string s) { int e = 0; while (e < s.Length && (char.IsDigit(s[e]) || s[e] == '.')) e++; return e > 0 && float.TryParse(s.Substring(0, e), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0; }
            if (tags.TryGetValue("height", out var h) && Lead(h) > 1.5f) { eaves = math.min(Lead(h) * 0.8f, 40f); src = "height"; return true; }
            if (tags.TryGetValue("building:levels", out var l) && Lead(l) > 0) { eaves = math.min(Lead(l) * 2.9f, 40f); src = "levels"; return true; }
            return false;
        }

        [Test]
        public void WriteTheProbe()
        {
            string dir = System.Environment.GetEnvironmentVariable("RALLY_DOM_TEST") ?? Path.Combine(System.Environment.GetEnvironmentVariable("HOME") ?? "", "rally-bake/work/dom-test/data");
            if (!Directory.Exists(dir)) Assert.Ignore("no DOM test bundle at " + dir);
            var bundle = BundleSource.InDirectory(dir);
            var sb = new StringBuilder("area,id,building,levels,height,cur_src,cur_eaves,cur_shape,cur_pitch,cur_rows,m_eaves,m_ridge,m_shape,m_angle,m_pitch,m_conf,new_eaves,new_shape,new_pitch,new_rows,length,width\n");
            int measured = 0, all = 0;
            foreach (var (name, box) in Areas)
            {
                var (elements, counts) = bundle.OverpassFeatures(LatLonBounds.Of(box)).Sync();
                Assert.IsNotNull(elements, name);
                StringAssert.Contains("osmh", counts);
                Debug.Log($"probe {name}: {counts}");
                foreach (var b in OverpassSource.Parse(elements).Features.Buildings)
                {
                    all++;
                    var m = MeasuredRoof.Of(b.Tags);
                    if (!m.Heights || b.Polygon.Count < 4) continue;
                    var ring = new List<float2>();
                    var o = b.Polygon[0];
                    foreach (var p in b.Polygon) ring.Add(new float2((float)(p.E - o.E), (float)(p.N - o.N)));
                    if (math.all(ring[0] == ring[ring.Count - 1])) ring.RemoveAt(ring.Count - 1);
                    if (Geometry2D.SignedArea2(ring) < 0) ring.Reverse();
                    var c = Geometry2D.Centroid(ring);
                    int longest = 0; float ll = 0;
                    for (int i = 0; i < ring.Count; i++) { float d = math.distance(ring[i], ring[(i + 1) % ring.Count]); if (d > ll) { ll = d; longest = i; } }
                    float2 u = math.normalize(ring[(longest + 1) % ring.Count] - ring[longest]), v = new float2(-u.y, u.x);
                    float u0 = float.MaxValue, u1 = float.MinValue, v0 = float.MaxValue, v1 = float.MinValue;
                    foreach (var p in ring) { u0 = math.min(u0, math.dot(p - c, u)); u1 = math.max(u1, math.dot(p - c, u)); v0 = math.min(v0, math.dot(p - c, v)); v1 = math.max(v1, math.dot(p - c, v)); }
                    float length = math.min(u1 - u0, 90f), width = math.min(v1 - v0, 60f);
                    if (length < 2f || width < 1.5f) continue;
                    float area = math.abs(Geometry2D.SignedArea2(ring)) * 0.5f;
                    float levels = b.Tags.TryGetValue("building:levels", out var lv) && float.TryParse(lv, NumberStyles.Float, CultureInfo.InvariantCulture, out var lvf) ? lvf : 0;
                    var region = HouseStyles.RegionAt(Proj.ToLatLon(o));
                    var style = HouseStyles.For(b.Id, b.Tags, HouseStyles.KindFor(b.Tags, Buildings.FamilyFor(b.Tags, length, width), area, levels), region, length, area);
                    float cur = Tagged(b.Tags, out var te, out var src) ? te : HouseStyles.EavesFor(style);
                    var after = style;
                    MeasuredRoof.Restyle(ref after, m, width / 2);
                    float lip = style.Shape == RoofShape.Flat ? 0.3f : 0f, lipN = after.Shape == RoofShape.Flat ? 0.3f : 0f;
                    measured++;
                    sb.Append(string.Join(",", name, b.Id, b.Tags.TryGetValue("building", out var bt) ? bt : "", levels, b.Tags.TryGetValue("height", out var ht) ? ht.Replace(",", ".") : "",
                        src, cur.ToString("0.00", CultureInfo.InvariantCulture), style.Shape, style.PitchDeg, Facades.Rows(cur + lip, 2.7f),
                        m.Eaves.ToString("0.00", CultureInfo.InvariantCulture), m.Ridge.ToString("0.00", CultureInfo.InvariantCulture), m.Shape, m.AngleDeg, m.Pitch, m.Conf,
                        m.Eaves.ToString("0.00", CultureInfo.InvariantCulture), after.Shape, after.PitchDeg, Facades.Rows(m.Eaves + lipN, Facades.StoreyM(m.Eaves + lipN)),
                        length.ToString("0.0", CultureInfo.InvariantCulture), width.ToString("0.0", CultureInfo.InvariantCulture))).Append('\n');
                }
            }
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/dom_probe.csv", sb.ToString());
            Debug.Log($"probe: {measured} measured of {all} buildings → Logs/dom_probe.csv");
            Assert.Greater(measured, 100);
        }
    }
}

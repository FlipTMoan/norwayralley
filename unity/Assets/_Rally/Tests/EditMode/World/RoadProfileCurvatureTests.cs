using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.Tests.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// The long-section measure of plan_20261212_embankment (Phase 0, check-road-surface-norms "no kink"): the vertical-curve radius
    /// and the grade change per 10 m (Core/ProfileCurvature) on known curves, the N100 floor table, and on a real graded network
    /// (the Vallavik fixture, Fixtures/Portals: Granvin, Rv 13, fitted on the bundle's 20 m DTM as in the game).
    /// </summary>
    public class RoadProfileCurvatureTests
    {
        /// <summary>A parabola h = ±s² / (2R) (a vertical curve of radius R) sampled every <paramref name="step"/> m.</summary>
        static (double[] s, double[] h) Curve(double radius, double step, int n, bool crest)
        {
            var s = new double[n]; var h = new double[n];
            for (int i = 0; i < n; i++) { s[i] = i * step; double x = s[i] - 0.5 * (n - 1) * step; h[i] = (crest ? -1 : 1) * x * x / (2 * radius) + 100; }
            return (s, h);
        }

        [Test]
        public void RadiusOfAParabola_IsItsRadius_SignedCrestOrSag()
        {
            var (s, h) = Curve(1000, 5, 41, crest: true);
            Assert.AreEqual(-1000, ProfileCurvature.Radius(s[19], h[19], s[20], h[20], s[21], h[21]), 1e-6, "crest: negative");
            (s, h) = Curve(400, 5, 41, crest: false);
            Assert.AreEqual(400, ProfileCurvature.Radius(s[9], h[9], s[10], h[10], s[11], h[11]), 1e-6, "sag: positive");
            // Uneven spacing (the graded samples are ~5 m but not exactly): still the radius.
            double R = 800, a = 3, b = 6;
            Assert.AreEqual(R, ProfileCurvature.Radius(-a, a * a / (2 * R), 0, 0, b, b * b / (2 * R)), 1e-6, "uneven spacing");
            Assert.IsTrue(double.IsPositiveInfinity(ProfileCurvature.Radius(0, 10, 5, 10.4, 10, 10.8)), "a straight grade: no curve");
        }

        [Test]
        public void GradeChangePer10m_OfAParabola_Is10OverR()
        {
            var (s, h) = Curve(500, 5, 41, crest: true);
            double mid = s[20];
            Assert.AreEqual(-10.0 / 500, ProfileCurvature.GradeChange(s, h, mid), 1e-9, "a crest of 500 m: 2 % less grade per 10 m");
            Assert.IsTrue(double.IsNaN(ProfileCurvature.GradeChange(s, h, s[1])), "too near the end");
        }

        [Test]
        public void N100Floor_GrowsWithDesignSpeed_CrestOverSag()
        {
            double lastCrest = 0, lastSag = 0;
            foreach (int kmh in new[] { 30, 50, 60, 70, 80, 90, 100, 110 })
            {
                ProfileCurvature.N100Floor(kmh, out double crest, out double sag);
                Assert.GreaterOrEqual(crest, lastCrest, $"crest floor at {kmh}");
                Assert.GreaterOrEqual(sag, lastSag, $"sag floor at {kmh}");
                Assert.Greater(crest, sag, $"a crest needs more radius than a sag (sight) at {kmh}");
                lastCrest = crest; lastSag = sag;
            }
            Assert.AreEqual(80, ProfileCurvature.DesignKmh("primary", 0));
            Assert.AreEqual(60, ProfileCurvature.DesignKmh("primary", 60), "maxspeed wins");
        }

        [Test]
        public void Radii_CountsUnderTheFloor()
        {
            var (s, h) = Curve(300, 5, 21, crest: true);   // 300 m crest: under every floor from 50 km/h
            var r = ProfileCurvature.Radii(s, h, 60, out int crests, out int sags);
            Assert.AreEqual(19, crests, "every inner sample of a 300 m crest is under the 900 m floor at 60 km/h");
            Assert.AreEqual(0, sags);
            Assert.IsTrue(double.IsPositiveInfinity(r[0]) && double.IsPositiveInfinity(r[20]), "ends: no radius");
        }

        // ---- a real graded network ----------------------------------------------------------------------------------------------

        static string Dir => Path.Combine(Application.dataPath, "_Rally/Tests/EditMode/World/Fixtures/Portals");
        static readonly Utm33 Portal = new Utm33(47256.01, 6739269.07);

        sealed class NoDem : IDemSource
        {
            public System.Threading.Tasks.Task<HeightGrid> Fetch(Bounds25833 b, float cellM, CancellationToken ct, ProgressCallback progress = null)
                => throw new InvalidOperationException("the fixture's terrain cells answer every tile: " + b);
        }

        [SetUp] public void NoFrame() => WorkBudget.Reset();

        /// <summary>
        /// The Vallavik network's ground pieces (no tube, no deck): the measure runs over every sample, and no crest is sharper than a
        /// car at the design speed stays on the ground over (R = v² / g: the 2026-12-10 portal kink was 46 % grade change, R ≈ 11 m).
        /// The counts under the N100 floor are printed (a flag, not a failure: the fit is a wavelength, not a radius).
        /// </summary>
        [Test]
        public void VallavikNetwork_NoCrestTheCarLeavesTheGroundOn()
        {
            var data = new RoadGraphData();
            foreach (var o in (List<object>)Json.Parse(File.ReadAllText(Path.Combine(Dir, "vallavik_ways.json"))))
            {
                var d = (Dictionary<string, object>)o;
                var w = new RoadWay { Id = d.Long("id") };
                foreach (var kv in d.Obj("tags")) w.Tags[kv.Key] = (string)kv.Value;
                foreach (var p in d.Arr("nodes")) { var xy = (List<object>)p; w.Nodes.Add(new Utm33((double)xy[0], (double)xy[1])); }
                data.Ways.Add(w);
            }
            var dem = new BundleDem(BundleSource.InDirectory(Path.Combine(Dir, "data")), new NoDem());
            var key = TileKey.At(TileKind.Coarse, Portal);
            var grids = new Dictionary<TileKey, HeightGrid>();
            var want = new List<TileKey> { key };
            foreach (var r in RoadGraph.RegionsFor(key)) want.AddRange(RoadGraph.GroundTilesFor(r, data));
            try
            {
                foreach (var k in want) if (!grids.ContainsKey(k)) grids[k] = dem.Fetch(k.Bounds, k.CellM, CancellationToken.None).Sync();
                float Ground(Utm33 p) => grids.TryGetValue(TileKey.At(TileKind.Coarse, p), out var g) ? g.Sample(p) : 0f;
                var roads = new RoadGraph();
                roads.SetTile(key, data, Ground);
                var net = roads.NetworkOf(RegionKey.Of(new double2(Portal.E, Portal.N)));
                Assert.IsNotNull(net, "the portal's region network");
                int samples = 0, crests = 0, sags = 0;
                double worstRatio = double.PositiveInfinity; string worst = "";
                var sb = new StringBuilder();
                foreach (var pc in net.Pieces)
                {
                    if (pc.Tunnel != TunnelKind.None || pc.Points.Count < 3) continue;
                    int n = pc.Points.Count;
                    var st = new double[n];
                    for (int i = 1; i < n; i++) st[i] = st[i - 1] + math.distance(pc.Points[i], pc.Points[i - 1]);
                    int kmh = ProfileCurvature.DesignKmh(pc.Raw.Kind, pc.Raw.Maxspeed);
                    var r = ProfileCurvature.Radii(st, pc.Heights, kmh, out int c, out int sg);
                    crests += c; sags += sg; samples += n;
                    double v = kmh / 3.6, launch = v * v / 9.81;
                    for (int i = 1; i + 1 < n; i++)
                    {
                        if (pc.Bridge[i] || r[i] >= 0) continue;
                        double ratio = -r[i] / launch;
                        if (ratio < worstRatio) { worstRatio = ratio; worst = FormattableString.Invariant($"way {pc.Way} {pc.Raw.Kind} \"{pc.Raw.Tag("name")}\" {kmh} km/h sample {i}/{n}: crest R {-r[i]:0} m, launch radius {launch:0} m"); }
                    }
                }
                Debug.Log(FormattableString.Invariant($"Vallavik profile: {samples} samples on {net.Pieces.Count} pieces, {crests} crest / {sags} sag samples under the N100 floor; sharpest crest vs launch radius {worstRatio:0.00}× ({worst})"));
                Assert.Greater(samples, 100, "the fixture's network was graded");
                Assert.GreaterOrEqual(worstRatio, 1.0, "a crest the car takes off on at the design speed: " + worst);
            }
            finally { foreach (var g in grids.Values) g?.Dispose(); }
        }
    }
}

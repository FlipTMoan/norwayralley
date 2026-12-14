using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// Bumps in the middle of roads (owner 2026-12-14: "it is important that roads are plane across and continuous in the speed/length
    /// direction. Currently there are bumps in the middle of roads in the speed direction"; tasks/plan_20261214_road_bumps.md). The car's
    /// ground along a wheel track is the road's own surface, continuous along the road, wherever the road's drawing is split into runs.
    /// </summary>
    public class RoadBumpTests
    {
        static readonly TileKey Key = new TileKey(TileKind.Coarse, 0, 0);
        const double E0 = 1000;

        static RoadSurfaceLine WidthLine(float width, double n0, double n1)
            => new RoadSurfaceLine { Width = width, WidthType = 838, BothWays = true, Points = { new Utm33(E0, n0), new Utm33(E0, n1) } };

        /// <summary>
        /// Lillehammer, Messenlivegen (2026-12-14 survey: a 52 cm bump in the right wheel track mid-road): NVDB's width changes along a road,
        /// and the road is drawn in runs split there. Past the wider run's end, its end point (clamped) won the nearest-road ranking over the
        /// narrower run's own carriageway at the outer wheel track (the flat-band head start of the wider road), so the car's ground stood at
        /// that end's height for about 3 m and then dropped by the grade times that. Along both wheel tracks and the centre line of a 9 %
        /// hill with a width change, the car's ground follows the road: no step, no plateau.
        /// </summary>
        [Test]
        public void WidthChangeOnAHill_WheelTracksFollowTheRoad_NoPlateauNoStep()
        {
            WorkBudget.Reset();
            var w = new RoadWay { Id = 1 };
            w.Tags["highway"] = "secondary"; w.Tags["surface"] = "asphalt";
            for (double n = 100; n <= 900 + 1e-6; n += 20) w.Nodes.Add(new Utm33(E0, n));
            var data = new RoadGraphData(); data.Ways.Add(w);
            var surfaces = new List<RoadSurfaceLine> { WidthLine(9.0f, 50, 500), WidthLine(6.5f, 500, 950) };
            var g = new RoadGraph();
            g.SetTile(Key, data, p => (float)(100 + 0.09 * p.N), surfaces);
            Assert.IsTrue(g.Nearest(new Utm33(E0, 300), 5, out var wide), "the road");
            Assert.IsTrue(g.Nearest(new Utm33(E0, 700), 5, out var narrow), "the road");
            Assert.Greater(wide.Half - narrow.Half, 0.5f, "a width change along the road");
            // The way runs north: its right is +E. Centre, the right lane's two wheel tracks, and the left lane's.
            foreach (double u in new[] { 0.0, narrow.Half * 0.5 - 0.78, narrow.Half * 0.5 + 0.78, -(narrow.Half * 0.5 + 0.78) })
            {
                var y = new List<float>();
                for (double n = 470; n <= 530; n += 0.5)
                {
                    Assert.IsTrue(g.Nearest(new Utm33(E0 + u, n), 10, RoadLayer.Ground, out var h), $"the road at u {u:0.00} n {n}");
                    Assert.AreEqual(1, h.Id);
                    y.Add(h.RoadY);
                }
                for (int i = 1; i + 1 < y.Count; i++)
                {
                    float d2 = y[i + 1] - 2 * y[i] + y[i - 1];
                    Assert.Less(math.abs(d2), 0.005f, $"u {u:0.00}: a kink or step at n {470 + i * 0.5:0.0}: {y[i - 1]:0.000} {y[i]:0.000} {y[i + 1]:0.000}");
                }
            }
        }
    
        /// <summary>The drawn mesh's height at (e, n) (any triangle covering the point, the one nearest <paramref name="near"/>); NaN when none.</summary>
        static float DrawnY(Vector3[] v, int[] tri, Utm33 origin, double e, double n, float near)
        {
            float x = (float)(e - origin.E), z = (float)(n - origin.N), best = float.NaN;
            for (int t = 0; t + 2 < tri.Length; t += 3)
            {
                Vector3 a = v[tri[t]], b = v[tri[t + 1]], c = v[tri[t + 2]];
                float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                if (math.abs(d) < 1e-9f) continue;
                float l1 = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / d, l2 = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / d, l3 = 1 - l1 - l2;
                if (l1 < -1e-5f || l2 < -1e-5f || l3 < -1e-5f) continue;
                float y = l1 * a.y + l2 * b.y + l3 * c.y;
                if (float.IsNaN(best) || math.abs(y - near) < math.abs(best - near)) best = y;
            }
            return best;
        }

        /// <summary>
        /// A banked bend's run-off twists the carriageway about its centre line, and the ribbon's quads (one per 5 m sample, two triangles
        /// across the whole carriageway) could not follow: the middle of the road was drawn up to 2.3 cm off the car's ground, up and down from
        /// one quad to the next (the 2026-12-14 survey: most of the drawn road's bumps mid-road). Along the centre line and both wheel tracks
        /// of the run-off into an 80 km/h bend of R 100 m, the drawn road is the car's ground within 6 mm.
        /// </summary>
        const double BendE = 1000, BendN = 300;

        /// <summary>North 500 m on flat ground into a right-hand quarter circle of R 100 m, a secondary road at 80 km/h (banked, BankingTests).</summary>
        static RoadGraph Bend(out TileKey key, out List<RoadPolyline> lines)
        {
            WorkBudget.Reset();
            const double r = 100;
            var main = new RoadWay { Id = 1 }; main.Tags["highway"] = "secondary"; main.Tags["maxspeed"] = "80";
            for (double n = BendN; n < BendN + 500; n += 10) main.Nodes.Add(new Utm33(BendE, n));
            for (int k = 0; k <= 16; k++) { double a = math.PI - k * (math.PI / 2) / 16; main.Nodes.Add(new Utm33(BendE + r + r * math.cos(a), BendN + 500 + r * math.sin(a))); }
            var data = new RoadGraphData(); data.Ways.Add(TestWidths.Legacy(main));
            key = TileKey.At(TileKind.Coarse, new Utm33(BendE, 700));
            var g = new RoadGraph();
            lines = g.SetTile(key, data, p => 100f);
            return g;
        }

        /// <summary>The car's ground on the ribbon (TileWorld.HeightAt on the own road's carriageway) at (e, n).</summary>
        static float CarY(RoadGraph g, double e, double n)
        {
            Assert.IsTrue(g.Nearest(new Utm33(e, n), 10, RoadLayer.Ground, out var h), $"the road at {e:0.0} {n:0.0}");
            return h.RoadY + RoadConstants.RoadLift + RoadConstants.BankHeight(h.Bank, (float)h.Distance * h.Side, RoadConstants.FlatHalf(h.Half)) + RoadConstants.SurfaceLift((float)h.Distance, h.Half);
        }

        /// <summary>
        /// The run-off into a banked bend rotated the cross section at a constant rate that started and stopped at a corner: a wheel 2.65 m
        /// off the centre line felt each corner as a 0.66 % kink in its grade (1.7 cm over 5 m), the commonest bump of the 2026-12-14 survey
        /// on rural roads (Hedmarken: 221 of 437 places). The corners are rounded: along both wheel tracks of the right lane into an 80 km/h
        /// bend of R 100 m on flat ground, no second difference over 5 m reaches 9 mm (1.7 cm before).
        /// </summary>
        [Test]
        public void BankRunOff_WheelTracksHaveNoKink()
        {
            var g = Bend(out _, out _);
            Assert.IsTrue(g.Nearest(new Utm33(BendE, BendN + 300), 5, out var c));
            float worst = 0; double at = 0;
            foreach (double u in new[] { c.Half * 0.5 - 0.78, c.Half * 0.5 + 0.78, -(c.Half * 0.5 + 0.78) })
            {
                var y = new List<float>();
                for (double n = BendN + 380; n <= BendN + 500; n += 0.5) y.Add(CarY(g, BendE + u, n));
                for (int i = 5; i + 5 < y.Count; i++) { float d2 = math.abs(y[i + 5] - 2 * y[i] + y[i - 5]); if (d2 > worst) { worst = d2; at = BendN + 380 + i * 0.5; } }
            }
            Assert.Less(worst, 0.009f, $"a kink in a wheel track's grade at n {at:0.0}");
        }

        [Test]
        public void BankRunOff_DrawnCarriagewayFollowsTheCarsGround()
        {
            const double e0 = BendE, n0 = BendN;
            var g = Bend(out var key, out var lines);
            var mesh = RibbonMesh.Build(lines, key.Origin);
            try
            {
                var v = mesh.vertices; var tri = mesh.triangles;
                float worst = 0, worstBank = 0; double worstN = 0, worstU = 0;
                for (double n = n0 + 380; n <= n0 + 500; n += 0.5)
                {
                    Assert.IsTrue(g.Nearest(new Utm33(e0, n), 5, RoadLayer.Ground, out var c));
                    foreach (double u in new[] { 0.0, -(c.Half * 0.5 - 0.78), -(c.Half * 0.5 + 0.78) })
                    {
                        Assert.IsTrue(g.Nearest(new Utm33(e0 - u, n), 10, RoadLayer.Ground, out var h));   // the way runs north: left is −E
                        float car = h.RoadY + RoadConstants.RoadLift + RoadConstants.BankHeight(h.Bank, (float)h.Distance * h.Side, RoadConstants.FlatHalf(h.Half)) + RoadConstants.SurfaceLift((float)h.Distance, h.Half);
                        float drawn = DrawnY(v, tri, key.Origin, e0 - u, n, car);
                        Assert.IsFalse(float.IsNaN(drawn), $"drawn road at n {n} u {u}");
                        worstBank = math.max(worstBank, math.abs(h.Bank));
                        if (math.abs(drawn - car) > worst) { worst = math.abs(drawn - car); worstN = n; worstU = u; }
                    }
                }
                Assert.Greater(worstBank, 0.03f, "fixture: the run-off into a banked bend");
                Assert.Less(worst, 0.006f, $"drawn vs the car's ground: worst at n {worstN} u {worstU:0.00}");
            }
            finally { Object.DestroyImmediate(mesh); }
        }
    }
}

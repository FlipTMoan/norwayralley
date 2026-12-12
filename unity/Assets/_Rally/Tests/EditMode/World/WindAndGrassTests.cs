using NUnit.Framework;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>Phase 3 of tasks/trees_verge_realism_20261210.md: the gust field and the grass field near the car.</summary>
    public class WindAndGrassTests
    {
        [Test]
        public void WindStrengthGrowsWithSpeedAndPointsDownwind()
        {
            Assert.Less(WindField.Strength(1f), WindField.Strength(6f));
            Assert.Less(WindField.Strength(6f), WindField.Strength(12f));
            Assert.AreEqual(WindField.Strength(12f), WindField.Strength(20f), 1e-5f, "full at a strong breeze");
            Assert.Greater(WindField.Strength(0f), 0f, "never dead still");
            var fromSouth = WindField.Toward(180f);
            Assert.AreEqual(0f, fromSouth.x, 1e-5f); Assert.AreEqual(1f, fromSouth.y, 1e-5f);   // a southerly blows north
            var fromWest = WindField.Toward(270f);
            Assert.AreEqual(1f, fromWest.x, 1e-5f);
            Assert.Greater(WindField.Amplitude(1f, 1f), WindField.Amplitude(1f, 0f), "gusts sway more");
        }

        [Test]
        public void GustsAreFixedInTheLandAndDriftDownwind()
        {
            var to = WindField.Toward(225f);
            const float speed = 6f;
            float lo = 1, hi = 0;
            for (int i = 0; i < 200; i++)
            {
                var q = new float2(1000 + i * 7.3f, 2000 + i * 3.1f);
                float g0 = WindField.Gust(q, 0f, to, speed);
                Assert.That(g0, Is.InRange(0f, 1f));
                lo = math.min(lo, g0); hi = math.max(hi, g0);
                // 10 s later the same gust is 60 m further downwind.
                Assert.AreEqual(g0, WindField.Gust(q + to * speed * 10f, 10f, to, speed), 1e-3f);
            }
            Assert.Greater(hi - lo, 0.3f, "gusts and lulls, not one even push");
        }

        static VergeSite Strip(float edge) => new VergeSite { Edge = edge, Cls = LandcoverSplat.Open, Height = 100f, Slope = 0.05f, Region = VergeRegion.SouthLowland, Day = 170, Northing = 6650000 };

        [Test]
        public void TheGrassFieldIsGrassOnlyAndFadesOutNearTheCar()
        {
            int grass = 0;
            for (int x = 0; x < 600; x++)
            {
                var g = new int2(x, 5 * x + 2);
                var q = new float2(x * 0.8f, x * 1.9f) % 8192f;
                foreach (float edge in new[] { 0.8f, 4f })
                    if (VergeRules.FillGrass(Strip(edge), g, q, out var k, out _, out _))
                    {
                        var pal = VergeRules.Palettes[(int)VergeRegion.SouthLowland];
                        Assert.IsTrue(k == pal.Mown || k == pal.Tall || k == VergeKind.CottonGrass, $"fill is grass, got {k}");
                        grass++;
                    }
                Assert.IsFalse(VergeRules.FillGrass(Strip(0.1f), g, q, out _, out _, out _), "not on the shoulder");
                float rank = VergeRules.FillRank(g);
                Assert.That(rank, Is.InRange(0.75f, 0.834f), "whole near the car (keep = (1 − rank) × 6 ≥ 1), gone by ~76 m");
            }
            Assert.Greater(grass, 900, "a sward in both bands");
        }

        /// <summary>Scenery plan Phase E (2026-12-12): the sward has tussocks and mixed blade colours, and flowers stand in clusters with
        /// grass between them rather than evenly over a drift.</summary>
        [Test]
        public void TheSwardVariesAndFlowersStandInClusters()
        {
            float lo = 9, hi = 0;
            var tones = new System.Collections.Generic.HashSet<int>();
            for (int x = 0; x < 400; x++)
            {
                var q = new float2(x * 0.37f, x * 0.91f);
                float t = VergeRules.Tussock(q);
                lo = math.min(lo, t); hi = math.max(hi, t);
                var c = VergeRules.BladeTint(new int2(x, 3 * x), q);
                tones.Add(UnityEngine.Mathf.RoundToInt(c.r * 20) * 1000 + UnityEngine.Mathf.RoundToInt(c.b * 20));
            }
            Assert.Less(lo, 0.85f, "low hollows"); Assert.Greater(hi, 1.15f, "tall tussocks");
            Assert.Greater(tones.Count, 4, "yellow-green, blue-green and straw blades");

            // Flowers on a 0.8 m lattice along a long verge, inside the drifts (where every point flowered before 2026-12-12): grass
            // between clumps, and a flower's neighbour a flower more often than any drift point is.
            var site = Strip(4f);
            const int W = 1500, H = 4;
            var pal = VergeRules.Palettes[(int)VergeRegion.SouthLowland];
            var flower = new int[W, H];   // −1 not in a drift / bare, 0 grass, 1 flower
            int flowers = 0, points = 0;
            for (int x = 0; x < W; x++)
                for (int y = 0; y < H; y++)
                {
                    var q = new float2(x, y) * 0.8f;
                    flower[x, y] = -1;
                    if (VergeRules.Drift(q) <= 1f - pal.FlowerShare) continue;
                    if (!VergeRules.Herb(site, new int2(x, y + 100), q, out var k, out _, out _)) continue;
                    points++;
                    bool f = k != pal.Mown && k != pal.Tall && k != VergeKind.CottonGrass;
                    flower[x, y] = f ? 1 : 0;
                    if (f) flowers++;
                }
            int pairs = 0, both = 0;
            for (int x = 0; x + 1 < W; x++)
                for (int y = 0; y < H; y++)
                    if (flower[x, y] == 1 && flower[x + 1, y] >= 0) { pairs++; if (flower[x + 1, y] == 1) both++; }
            float p = flowers / (float)math.max(points, 1), pn = both / (float)math.max(pairs, 1);
            TestContext.WriteLine($"in drifts: flowers {flowers} of {points} ({p:P0}); next to a flower {pn:P0}");
            Assert.Greater(flowers, 20, "flowers in the tall band in June");
            Assert.Less(p, 0.8f, "grass between the clumps");
            Assert.Greater(pn, 1.25f * p, "clustered, not evenly spread");
        }
    }
}

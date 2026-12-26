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
            Assert.Less(WindField.Strength(2f), WindField.Strength(6f));
            Assert.Less(WindField.Strength(6f), WindField.Strength(12f));
            Assert.AreEqual(WindField.Strength(12f), WindField.Strength(20f), 1e-5f, "full at a strong breeze");
            var fromSouth = WindField.Toward(180f);
            Assert.AreEqual(0f, fromSouth.x, 1e-5f); Assert.AreEqual(1f, fromSouth.y, 1e-5f);   // a southerly blows north
            var fromWest = WindField.Toward(270f);
            Assert.AreEqual(1f, fromWest.x, 1e-5f);
            Assert.Greater(WindField.Local(5f, 1f), WindField.Local(5f, 0f), "gusts blow harder");
        }

        /// <summary>Owner 2026-12-23: "When no wind lakes are shiny blank, and trees still" — nothing at all moves in a calm, and leaves before branches before trunks.</summary>
        [Test]
        public void NothingMovesInACalmAndLeavesMoveFirst()
        {
            for (float gust = 0f; gust <= 1f; gust += 0.1f)
            {
                float u = WindField.Local(0.5f, gust);   // the calm choice (0.2 m/s) and a calm night, in the strongest gust
                Assert.AreEqual(0f, WindField.Leaf(u)); Assert.AreEqual(0f, WindField.Bend(u)); Assert.AreEqual(0f, WindField.Grass(u));
            }
            Assert.AreEqual(0f, WindField.Strength(0.9f));
            float light = WindField.Local(3f, 0.5f);
            Assert.Greater(WindField.Leaf(light), 0.25f, "leaves flutter in a light breeze");
            Assert.Less(WindField.Bend(light), 0.12f, "and the tree itself stands");
            Assert.Greater(WindField.Bend(WindField.Local(12f, 0.5f)), 1.4f, "whole trees sway in a strong breeze");
            Assert.LessOrEqual(WindField.Bend(30f), 2.6f, "never further than the old strongest gust");
        }

        [Test]
        public void GustsAreFixedInTheLandAndDriftDownwind()
        {
            var to = WindField.Toward(225f);
            const float speed = 6f;
            var later = float2.zero;
            for (int i = 0; i < 600; i++) later = WindField.Drift(later, to, speed, 1f / 60f);   // 10 s of frames
            float lo = 1, hi = 0;
            for (int i = 0; i < 200; i++)
            {
                var q = new float2(1000 + i * 7.3f, 2000 + i * 3.1f);
                float g0 = WindField.Gust(q, float2.zero);
                Assert.That(g0, Is.InRange(0f, 1f));
                lo = math.min(lo, g0); hi = math.max(hi, g0);
                // 10 s later the same gust is 48 m further downwind.
                Assert.AreEqual(g0, WindField.Gust(q + to * speed * WindField.DriftShare * 10f, later), 2e-3f);
            }
            Assert.Greater(hi - lo, 0.3f, "gusts and lulls, not one even push");
        }

        /// <summary>The field's drift is added up: a change of the wind after an hour moves it by a frame's metres, not by the hour's.</summary>
        [Test]
        public void AChangeOfWindDoesNotMakeTheFieldJump()
        {
            var d = new float2(8000f, 100f);
            var a = WindField.Drift(d, new float2(1, 0), 3f, 1f / 60f);
            var b = WindField.Drift(d, new float2(1, 0), 9f, 1f / 60f);
            Assert.Less(math.distance(a, b), 0.2f);
            Assert.That(WindField.Drift(new float2(8191.9f, 0f), new float2(1, 0), 12f, 1f).x, Is.InRange(0f, 20f), "wrapped to the noise's period");
        }

        [Test]
        public void TheRippleTileHasUnitSlopesAndNoSeam()
        {
            const int n = WaterRipples.Size;
            var px = WaterRipples.Build(n);
            double m = 0, v = 0, edge = 0, inner = 0;
            foreach (var p in px) { double x = (p.r / 255.0 - 0.5) * 6; m += x; v += x * x; }
            m /= px.Length; v = v / px.Length - m * m;
            Assert.AreEqual(0.0, m, 0.03, "the far mips are flat water: the roughness there is sigma's"); Assert.AreEqual(1.0, v, 0.08);
            for (int y = 0; y < n; y++)
            {
                edge += math.abs(px[y * n + n - 1].b - px[y * n].b);
                inner += math.abs(px[y * n + 64].b - px[y * n + 63].b);
            }
            Assert.Less(edge, inner * 1.5 + n, "the last column runs on into the first");
        }

        [Test]
        public void ALakesSizeForItsWaves()
        {
            var pond = new WaterBodies.Lake { Ring = new System.Collections.Generic.List<float2> { new float2(0, 0), new float2(100, 0), new float2(100, 100), new float2(0, 100) } };
            Assert.AreEqual(100f, Water.SizeM(pond), 0.01f);
            pond.Wide = true;
            Assert.AreEqual(3000f, Water.SizeM(pond), "a tile's piece of a wide lake is not a pond");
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

            // Few of all the plants of the tall band flower (2026-12-26; about half of them did).
            int all = 0, inFlower = 0;
            for (int x = 0; x < 4000; x++)
                for (int y = 0; y < 6; y++)
                {
                    if (!VergeRules.Herb(site, new int2(x, y + 100), new float2(x, y * 40) * 0.8f, out var k, out _, out _)) continue;
                    all++;
                    if (VergeRules.FloweringWindow(k).first > 0) inFlower++;
                }
            TestContext.WriteLine($"tall band: {inFlower} of {all} plants flower ({inFlower / (float)all:P1})");
            Assert.That(inFlower / (float)all, Is.InRange(0.03f, 0.13f), "a few per cent, in patches");
        }
    }
}

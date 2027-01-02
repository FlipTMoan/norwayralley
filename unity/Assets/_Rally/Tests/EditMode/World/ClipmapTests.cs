using NUnit.Framework;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>
    /// Each clipmap ring's hole is exactly where the finer level is drawn. Ring origins snap to twice their cell, so the
    /// finer level sits 0 or 1 cell off the ring's centre on each axis; the hole used to be centred regardless, leaving a
    /// strip of nothing on one side and a strip drawn twice (z-fighting) on the other, up to 128 m wide in the far rings.
    /// </summary>
    public class ClipmapTests
    {
        /// <summary>A hillside higher in the outer ring than in the finer one inside it left a slit of sky: the ring hangs a curtain down round its hole too (Ekeberg, 2026-12-27).</summary>
        [Test]
        public void ARingHasACurtainRoundItsHoleToo()
        {
            var ring = Clipmap.BuildGrid(64, 32, "ring", 1, 0); var centre = Clipmap.BuildGrid(64, 0, "centre");
            try
            {
                Assert.AreEqual(65 * 65 + 4 * 65, centre.vertexCount, "the centre has only its outer edge");
                Assert.AreEqual(65 * 65 + 4 * 65 + 4 * 33, ring.vertexCount);
                Assert.AreEqual((64 * 64 - 32 * 32) * 6 + 4 * (64 + 32) * 12, (int)ring.GetIndexCount(0));
            }
            finally { UnityEngine.Object.DestroyImmediate(ring); UnityEngine.Object.DestroyImmediate(centre); }
        }

        [Test]
        public void EachRingsHoleIsWhereTheFinerLevelIs()
        {
            var rng = new Random(7);
            for (int k = 0; k < 2000; k++)
            {
                var cam = rng.NextFloat2(-2100f, 2100f);
                for (int level = 1; level < 7; level++)
                {
                    float cell = 2f * (1 << level);
                    var shift = Clipmap.HoleShift(cam, cell);
                    Assert.IsTrue(math.all(shift >= 0) && math.all(shift <= 1), $"cam {cam} level {level}: shift {shift}");
                    // The hole spans origin + (shift ± Cells/4) cells; the finer level spans its origin ± Cells/2 of its half cells.
                    var holeCentre = Clipmap.LevelOrigin(cam, cell) + (float2)shift * cell;
                    Assert.AreEqual(Clipmap.LevelOrigin(cam, cell * 0.5f), holeCentre, $"cam {cam} level {level}");
                }
            }
        }

        /// <summary>A rough mountainside: 45° up to the east with gullies and steps of all sizes.</summary>
        static float Rough(float2 p) => p.x + 14f * math.sin(p.y / 23f) + 6f * math.sin(p.x / 9f + p.y / 13f) + 2f * math.sin(p.x / 3.1f) * math.cos(p.y / 2.7f);

        [Test]
        public void TheDrawnGroundDoesNotJumpWhenTheRingsMoveOn()
        {
            float Worst(bool morph, float step)
            {
                float worst = 0;
                for (int i = 0; i < 24; i++)
                    for (float s = 50; s < 900; s *= 1.09f)
                    {
                        var p = new float2(math.sin(i * 0.26f), math.cos(i * 0.26f)) * s;
                        float last = float.NaN;
                        for (int k = 0; k <= 20 / step; k++)   // the same 20 m of camera way for every step length
                        {
                            float h = Clipmap.DrawnAt(p, new float2(0.13f, 0.07f) + new float2(0.4f, 0.9f) * k * step, Rough, morph: morph);
                            if (k > 0) worst = math.max(worst, math.abs(h - last));
                            last = h;
                        }
                    }
                return worst;
            }
            float without = Worst(false, 0.25f), with = Worst(true, 0.25f), fine = Worst(true, 0.025f), jump = Worst(false, 0.025f);
            string line = $"a camera step of 0.25 m moves the drawn ground by up to {without:0.0} m without the morph, {with:0.00} m with it";
            Assert.Greater(without, 4f, line);
            Assert.Less(with, 0.7f, line);
            // Going over, not jumping: a step a tenth as long moves it a tenth as far; without the morph a jump stays a jump.
            Assert.Less(fine, 0.12f * math.max(with, 0.3f) + 0.01f, "0.025 m steps");
            Assert.Greater(jump, 2f, "without the morph");
        }

        [Test]
        public void ARingIsTheNextRingsSurfaceBeforeItEnds()
        {
            var rng = new Random(11);
            for (int k = 0; k < 500; k++)
            {
                var cam = rng.NextFloat2(-900f, 900f);
                for (float cell = 2f; cell < 128f; cell *= 2f)
                {
                    var o = Clipmap.LevelOrigin(cam, cell);
                    foreach (var edge in new[] { new float2(32, rng.NextInt(-32, 33)), new float2(-32, rng.NextInt(-32, 33)), new float2(rng.NextInt(-32, 33), 32), new float2(rng.NextInt(-32, 33), -32) })
                        Assert.AreEqual(1f, Clipmap.Morph(o + edge * cell, cam, cell), $"cell {cell} cam {cam} edge {edge}");
                    // … and the ring outside has not begun to go over to its own next one where this one ends.
                    Assert.AreEqual(0f, Clipmap.Morph(o + new float2(32, 0) * cell, cam, 2f * cell), $"cell {2 * cell}");
                }
            }
        }

        [Test]
        public void NothingNearTheCarGoesOver()
        {
            // The car is at most 26 m from the chase camera (6.5 m, zoomed out four times): its ground is the 2 m ring as it always was.
            Assert.AreEqual(0f, Clipmap.Morph(new float2(47f, -47f), float2.zero, 2f));
            var rng = new Random(5);
            for (int k = 0; k < 400; k++)
            {
                var cam = rng.NextFloat2(-300f, 300f); var p = cam + rng.NextFloat2(-47f, 47f);
                Assert.AreEqual(Clipmap.DrawnHeight(p, 2f, Rough, null, dilate: false), Clipmap.DrawnAt(p, cam, Rough), 1e-5f);
            }
        }

        [Test]
        public void TheFarMountainsClipmapLeavesTheNearRingsAlone()
        {
            // The streams once lay on the far terrain's 256 m triangles: the last clipmap drawn said which rings there are.
            var material = new UnityEngine.Material(UnityEngine.Shader.Find("Rally/TerrainClipmap"));
            var near = new Clipmap(material); var far = new Clipmap(material, 3, 160, 256f);
            near.ShareView(new float3(5, 0, 7));
            near.Render(new float3(5, 0, 7)); far.Render(new float3(5, 0, 7));
            Assert.AreEqual(new UnityEngine.Vector4(5, 7, 2, 7), UnityEngine.Shader.GetGlobalVector("_ClipView"));
            near.Dispose(); far.Dispose(); UnityEngine.Object.DestroyImmediate(material);
        }

        [Test]
        public void PhonesGetMatchingEdgesOnly_TheAddressWins()
        {
            var was = Clipmap.Asked;
            Clipmap.Asked = Clipmap.AskedBy("?drive=60,10");
            Assert.AreEqual(Clipmap.MorphMode.Off, Clipmap.RingsFor(near: true)); Assert.AreEqual(Clipmap.MorphMode.Full, Clipmap.RingsFor(near: false)); Assert.AreEqual(Clipmap.MorphMode.Off, Clipmap.RingsFor(false, (int)Rally.Core.QualityFeature.WaterMirror + 1), "a slow PC");
            Clipmap.Asked = Clipmap.AskedBy("?morph=full"); Assert.AreEqual(Clipmap.MorphMode.Full, Clipmap.RingsFor(near: true));
            Clipmap.Asked = Clipmap.AskedBy("?morph=0"); Assert.AreEqual(Clipmap.MorphMode.Off, Clipmap.RingsFor(near: false));
            Clipmap.Asked = was;
        }

        /// <summary>&amp;farbands=0 takes only the far rings' look-ups away (to compare the frame time); on unless a link says so.</summary>
        [Test]
        public void TheFarRingsLookUpsCanBeSwitchedOff()
        {
            Assert.IsTrue(Clipmap.FarBands); float H(float2 p) => p.x < 8 ? 100 : p.x > 10 ? 106 : 100 + 3 * (p.x - 8); float M(float2 p) => p.x > -16 && p.x < 34 ? 1 : 0.5f; var on = new float2(2.5f, 5);
            float near = Clipmap.DrawnHeight(on, 8f, H, M), far = Clipmap.DrawnHeight(on, 16f, H, M);
            try { Clipmap.FarBands = false; Assert.AreEqual(near, Clipmap.DrawnHeight(on, 8f, H, M), "8 m triangles and smaller: nothing to do with it"); Assert.Greater(Clipmap.DrawnHeight(on, 16f, H, M), far + 0.3f, "the slope from the higher road lies over the lower one again"); }
            finally { Clipmap.FarBands = true; }
        }

        /// <summary>Seen from far off no ground lies across a lower road beside a higher one (59.60940, 10.18053: 5 m; 1 January 2027), and a single road on a hill keeps its own ground.</summary>
        [Test]
        public void FarOffAHigherRoadsGroundKeepsOffTheLowerOneBesideIt([Values(16f, 32f)] float cell, [Values(0f, 3f, 7f, 11f)] float at)
        {
            // Two roads along z, the lower one at x = at, 100 m; the higher one 18 m beside it, 106 m; the bands wide and side by side, as the coarse squares have them.
            float H(float2 p) { float d = p.x - at; return d < 8 ? 100 : d > 10 ? 106 : 100 + 3 * (d - 8); } float M(float2 p) { float d = p.x - at; return d > -16 && d < 34 ? 1 : 0.5f; }
            if (cell < 20) for (float z = 0; z < 40; z += 3) for (float u = -2.5f; u <= 2.5f; u += 2.5f) Assert.Less(Clipmap.DrawnHeight(new float2(at + u, z), cell, H, M), 100.6f, "over the lower road");
            float Hill(float2 p) => 100 + 0.1f * p.y; float Road(float2 p) => math.abs(p.x - at) < 9 ? 1 : 0.5f;
            for (float i = -1; i <= 1; i++) { var v = new float2(i * cell, 2 * cell); if (Road(v) > 0.9f) Assert.AreEqual(Hill(v), Clipmap.DrawnHeight(v + 0.001f, cell, Hill, Road), 0.05f, "a climb of 10 % is the road's own"); }
        }
    }
}

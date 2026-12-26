using NUnit.Framework;
using Rally.Traffic;
using UnityEngine;

namespace Rally.Tests.Traffic
{
    /// <summary>The traffic roster and its procedural bodies (tasks/plan_20261212_traffic.md P0): sizes from the sheet, triangle budgets, outward
    /// closed faces, wheels in open arches, a lens for every lamp, generic plates.</summary>
    public class VehicleMeshTests
    {
        [Test]
        public void SheetRowsAreConsistentAndSharesSumToOne()
        {
            foreach (var group in new[] { VehicleSheet.Cars, VehicleSheet.Vans })
            {
                float sum = 0;
                foreach (var t in group)
                {
                    sum += t.Share;
                    Assert.Greater(t.RearOverhang, 0.4f, t.Id);
                    Assert.Greater(t.FrontOverhang, 0.5f, t.Id);
                    Assert.Less(t.BonnetHeight, t.Height - 0.3f, t.Id);
                    Assert.Less(t.BonnetLength + t.ScreenRun + t.RoofLength, t.Length - 0.1f, t.Id + ": the cabin fits the body");
                    Assert.Greater(t.Mass, 1000f, t.Id);
                }
                Assert.AreEqual(1f, sum, 1e-4f);
            }
            float cs = 0; foreach (var c in VehicleSheet.Colours) cs += c.share;
            Assert.AreEqual(1f, cs, 1e-4f);
            Assert.AreEqual(10, VehicleSheet.All.Length, "C1–C8 and V1–V2 in this phase");
            Assert.AreSame(VehicleSheet.Cars[0], VehicleSheet.Pick(VehicleSheet.Cars, 0f));
            Assert.AreSame(VehicleSheet.Cars[7], VehicleSheet.Pick(VehicleSheet.Cars, 0.9999f));
        }

        /// <summary>Ten paints in their shares (owner 2026-12-26), the same car always the same one, and no pattern along a row of cars.</summary>
        [Test]
        public void TheTenPaintsComeInTheirSharesAndWithoutAPattern()
        {
            var cs = VehicleSheet.Colours; var car = VehicleSheet.Cars[0];
            Assert.AreEqual(10, cs.Length);
            const int N = 40000;
            var n = new int[cs.Length]; int same = 0, was = -1;
            var tones = new System.Collections.Generic.HashSet<float>();
            for (ulong seed = 1; seed <= N; seed++)
            {
                int k = VehicleSheet.ColourOf(VehicleSheet.Draw(seed, 2));
                n[k]++; if (k == was) same++; was = k;
                var p = VehicleSheet.Paint(car, seed);
                Assert.AreEqual(p, VehicleSheet.Paint(car, seed));
                if (k == 0) { tones.Add(p.x); Assert.Less(p.x, 0.03f, "black stays black"); }
                if (k == 1) Assert.Greater(p.x, 0.6f, "white stays white");
            }
            float byChance = 0;
            for (int i = 0; i < cs.Length; i++) { Assert.AreEqual(cs[i].share, n[i] / (float)N, 0.01f, "paint " + i); byChance += cs[i].share * cs[i].share; }
            Assert.AreEqual(byChance, same / (float)N, 0.01f, "two neighbours alike as often as chance has it");
            Assert.Greater(tones.Count, 1000, "two black cars are not the same black");
            // Streets of 30 cars whose seeds follow each other, as a row's do: never a run of five, and at least five paints.
            for (ulong street = 0; street < 200; street++)
            {
                int run = 0, longest = 0, last = -1, kinds = 0;
                for (ulong i = 0; i < 30; i++)
                {
                    int k = VehicleSheet.ColourOf(VehicleSheet.Draw(street * 1000 + i, 2));
                    run = k == last ? run + 1 : 1; last = k; longest = System.Math.Max(longest, run); kinds |= 1 << k;
                }
                Assert.Less(longest, 6, "street " + street); Assert.GreaterOrEqual(Unity.Mathematics.math.countbits(kinds), 5, "street " + street);
            }
            int white = 0;
            for (ulong seed = 1; seed <= 4000; seed++) if (VehicleSheet.Paint(VehicleSheet.Vans[1], seed).x > 0.6f) white++;
            Assert.AreEqual(0.75f + 0.25f * 0.19f, white / 4000f, 0.03f, "vans mostly white");
        }

        static VehicleMesh.Builder Level(VehicleType t, int level) => level == 3 ? VehicleMesh.BuildFar(t) : VehicleMesh.Build(t, level);

        [Test]
        public void EveryLevelIsTheSheetsSizeAndWithinItsTriangles()
        {
            int[] limit = { 1500, 350, 160, 40 };
            foreach (var t in VehicleSheet.All)
            {
                int was = int.MaxValue;
                for (int level = 0; level < 4; level++)
                {
                    var b = Level(t, level); string id = $"{t.Id} level {level}";
                    int n = b.T.Length / 3;
                    Assert.LessOrEqual(n, limit[level], id); Assert.Less(n, was, id + " is coarser than the one before"); was = n;
                    Vector3 lo = b.V[0], hi = lo; float bodyX = 0;
                    foreach (var v in b.V)
                    {
                        lo = Vector3.Min(lo, v); hi = Vector3.Max(hi, v);
                        if (v.y < t.BonnetHeight * 0.95f) bodyX = Mathf.Max(bodyX, Mathf.Abs(v.x));   // below the mirrors
                    }
                    // The collision box of the sim is the sheet's size: what is drawn fills it and does not stand out of it.
                    Assert.AreEqual(t.Length, hi.z - lo.z, 0.03f, id + " length");
                    Assert.AreEqual(0f, (hi.z + lo.z) * 0.5f, 0.02f, id + " origin under the middle");
                    Assert.AreEqual(t.Width, bodyX * 2f, 0.05f, id + " width");
                    Assert.AreEqual(t.Height, hi.y, 0.05f, id + " height"); Assert.LessOrEqual(hi.y, t.Height + 0.005f, id);
                    Assert.LessOrEqual(hi.x - lo.x, t.Width + 0.32f, id + " width with the mirrors");
                    Assert.Greater(lo.y, t.Clearance, id + " clear of the ground");
                }
            }
            Assert.LessOrEqual(VehicleMesh.BuildWheel(true).T.Length / 3, 300, "wheel");
            Assert.LessOrEqual(VehicleMesh.BuildWheel(false).T.Length / 3, 64, "a phone's wheel: no more than the wheel before 2026-12-22");
        }

        [Test]
        public void ThePhonePathDrawsNoMoreTrianglesThanBefore()
        {
            // Before 2026-12-22 (measured): a body of 320–364 within 30 m, 124–152 to 300 m, and four wheels of 64 with either.
            int wheels = 4 * VehicleMesh.BuildWheel(false).T.Length / 3;
            foreach (var t in VehicleSheet.All)
            {
                Assert.LessOrEqual(VehicleMesh.Build(t, TrafficView.Level(10f, 30f, 300f, false)).T.Length / 3 + wheels, 320 + 256, t.Id + " near");
                Assert.LessOrEqual(VehicleMesh.Build(t, TrafficView.Level(100f, 30f, 300f, false)).T.Length / 3 + wheels, 124 + 256, t.Id + " farther");
            }
        }

        [Test]
        public void NoFaceIsInsideOutAndNormalsAreSound()
        {
            foreach (var t in VehicleSheet.All)
                for (int level = 0; level < 4; level++)
                {
                    var b = Level(t, level); string id = $"{t.Id} level {level}";
                    int side = 0, sideOut = 0, smooth = 0;
                    for (int i = 0; i < b.T.Length; i += 3)
                    {
                        Vector3 p = b.V[b.T[i]], q = b.V[b.T[i + 1]], r = b.V[b.T[i + 2]], c = Vector3.Cross(q - p, r - p);
                        for (int k = 0; k < 3; k++)
                        {
                            var n = b.N[b.T[i + k]];
                            Assert.AreEqual(1f, n.magnitude, 1e-3f, id + " normal");
                            Assert.Greater(Vector3.Dot(c, n), 0f, $"{id} triangle {i / 3} wound against its normal (cull back would show its inside)");
                        }
                        if (Vector3.Angle(b.N[b.T[i]], b.N[b.T[i + 1]]) > 1f) smooth++;
                        var col = b.Vc[b.T[i]];
                        if (col.a == 0 || Mathf.Abs(c.normalized.x) < 0.7f || Mathf.Abs(p.x) > t.Width * 0.5f + 0.005f) continue;   // painted sides, not wells and mirrors
                        side++; if ((p.x + q.x + r.x) * c.x > 0) sideOut++;
                    }
                    Assert.Greater(side, 3, id); Assert.AreEqual(side, sideOut, id + ": side faces face out");
                    if (level < 3) Assert.Greater(smooth, 30, id + " is shaded round");
                }
        }

        /// <summary>Rays from outside at the body: each meets a front face before it meets the inside of one (no hole to look in through).</summary>
        [Test]
        public void TheNearBodyIsClosedFromEverySide()
        {
            foreach (var t in VehicleSheet.All)
            {
                var b = VehicleMesh.Build(t, 0);
                var rng = new Unity.Mathematics.Random(17);
                int seen = 0, open = 0; string where = "";
                for (int ray = 0; ray < 400; ray++)
                {
                    var target = new Vector3(rng.NextFloat(-0.42f, 0.42f) * t.Width, rng.NextFloat(t.Clearance + 0.12f, t.BonnetHeight - 0.1f), rng.NextFloat(-0.47f, 0.47f) * t.Length);
                    float a = rng.NextFloat(0f, 2f * Mathf.PI), up = rng.NextFloat(0.05f, 0.9f);
                    var from = target + new Vector3(Mathf.Cos(a) * Mathf.Cos(up), Mathf.Sin(up), Mathf.Sin(a) * Mathf.Cos(up)) * 12f; var dir = (target - from).normalized;
                    float best = float.PositiveInfinity; bool front = false;
                    for (int i = 0; i < b.T.Length; i += 3)
                    {
                        Vector3 p = b.V[b.T[i]], e1 = b.V[b.T[i + 1]] - p, e2 = b.V[b.T[i + 2]] - p, h = Vector3.Cross(dir, e2); float det = Vector3.Dot(e1, h);
                        if (Mathf.Abs(det) < 1e-9f) continue;
                        var s = from - p; float u = Vector3.Dot(s, h) / det; if (u < 0 || u > 1) continue;
                        var q = Vector3.Cross(s, e1); float v = Vector3.Dot(dir, q) / det; if (v < 0 || u + v > 1) continue;
                        float d = Vector3.Dot(e2, q) / det;
                        if (d > 0 && d < best) { best = d; front = Vector3.Dot(Vector3.Cross(e1, e2), dir) < 0; }
                    }
                    if (float.IsPositiveInfinity(best)) continue;
                    seen++;
                    if (!front) { open++; where += (from + dir * best).ToString("F2") + " "; }
                }
                Assert.Greater(seen, 350, t.Id);
                Assert.LessOrEqual(open, 2, $"{t.Id}: the inside shows at {where}");
            }
        }

        [Test]
        public void WheelsStandOnTheGroundInTheirArches()
        {
            var centres = new Vector3[4];
            foreach (var t in VehicleSheet.All)
            {
                VehicleMesh.Wheels(t, centres, out var scale);
                var b = VehicleMesh.Build(t, 0); var s = new VehicleShape(t);
                Assert.Greater(s.ArchR, t.WheelRadius + 0.03f, t.Id + " air round the tyre"); Assert.Less(s.ArchR, t.WheelRadius + 0.10f, t.Id);
                foreach (var w in centres)
                {
                    Assert.AreEqual(t.WheelRadius, w.y, 1e-4f, t.Id + " wheels stand on the ground");
                    float face = Mathf.Abs(w.x) + scale.x * 0.5f;
                    Assert.LessOrEqual(face, t.Width * 0.5f, t.Id + " wheels within the body's width");
                    Assert.Greater(face, t.Width * 0.5f - 0.06f, t.Id + " wheels not sunk in the body");
                    // No painted face of the side crosses the tyre's circle: the arch is open.
                    for (int i = 0; i < b.T.Length; i += 3)
                    {
                        if (b.Vc[b.T[i]].a == 0) continue;
                        var m = (b.V[b.T[i]] + b.V[b.T[i + 1]] + b.V[b.T[i + 2]]) / 3f;
                        if (m.x * w.x < 0 || Mathf.Abs(m.x) < t.Width * 0.3f) continue;
                        Assert.Greater(new Vector2(m.y - w.y, m.z - w.z).magnitude, t.WheelRadius, $"{t.Id}: the side covers the wheel at {m}");
                    }
                }
            }
        }

        /// <summary>The lamps are where the skin has a lens on a face of that channel: enough of each on both sides, at every level.</summary>
        [Test]
        public void EveryLampHasItsLens()
        {
            const int n = 256, K = 40;
            foreach (var t in VehicleSheet.All)
            {
                var px = VehicleSkin.Pixels(t, n);
                for (int level = 0; level < 3; level++)
                {
                    var b = VehicleMesh.Build(t, level); string id = $"{t.Id} level {level}";
                    var area = new System.Collections.Generic.Dictionary<string, float>();
                    for (int i = 0; i < b.T.Length; i += 3)
                    {
                        int i0 = b.T[i], i1 = b.T[i + 1], i2 = b.T[i + 2]; float ch = b.Vu[i0].x;
                        if (ch == LampChannel.None || b.Vu[i0].y < 0.5f) continue;
                        float size = Vector3.Cross(b.V[i1] - b.V[i0], b.V[i2] - b.V[i0]).magnitude * 0.5f / (K * K);
                        for (int u = 0; u < K; u++) for (int v = 0; v < K; v++)
                        {
                            float x = (u + 0.5f) / K, y = (v + 0.5f) / K; if (x + y > 1) { x = 1 - x; y = 1 - y; }
                            var at = b.Vu[i0] * (1 - x - y) + b.Vu[i1] * x + b.Vu[i2] * y; var pos = b.V[i0] * (1 - x - y) + b.V[i1] * x + b.V[i2] * y;
                            var c = px[(int)(at.w * n) * n + (int)(at.z * n)];
                            if (c.a < 128) continue;
                            string key = (c.b < 128 ? "turn" : ch == LampChannel.Head ? "head" : ch == LampChannel.Tail ? "bar" : "brake") + (ch == LampChannel.Head ? " front" : " rear") + (pos.x < 0 ? " left" : " right");
                            area.TryGetValue(key, out float s); area[key] = s + size;
                        }
                    }
                    foreach (string side in new[] { " left", " right" })
                        foreach (var (lamp, least) in new[] { ("head front", 0.002f), ("turn front", 0.001f), ("brake rear", 0.004f), ("turn rear", 0.001f) })
                        {
                            area.TryGetValue(lamp + side, out float s);
                            Assert.Greater(s, least, $"{id}: {lamp}{side}, m² of lens");
                        }
                }
                var far = VehicleMesh.BuildFar(t); int head = 0, tail = 0;
                foreach (var u in far.Vu) { if (u.x == LampChannel.Head) head++; if (u.x == LampChannel.Brake) tail++; }
                Assert.AreEqual(8, head, t.Id + " far head lamps"); Assert.AreEqual(8, tail, t.Id + " far tail lamps");
            }
        }

        [Test]
        public void TheSkinIsPaintedInStepsAndHasGlassPaintAndPlate()
        {
            foreach (var t in VehicleSheet.All)
            {
                var px = VehicleSkin.Pixels(t, 256); int glass = 0, paint = 0;
                foreach (var c in px) { if (c.r < 10 && c.b > 200 && c.a < 10) glass++; if (c.r > 250) paint++; }
                Assert.Greater(glass, px.Length / 50, t.Id + " windows"); Assert.Greater(paint, px.Length / 4, t.Id + " paint");
                var steps = 0; foreach (var _ in VehicleSkin.Steps(t, new Color32[256 * 256], 256)) steps++;
                Assert.GreaterOrEqual(steps, 3, "one part per frame");
            }
        }

        [Test]
        public void PlatesAreGenericNeverRealRegistrations()
        {
            for (uint s = 0; s < 2000; s += 7)
            {
                foreach (bool el in new[] { false, true })
                {
                    var p = VehicleSheet.Plate(el, s);
                    StringAssert.IsMatch(@"^[A-Z]{2} 0\d{4}$", p);
                    Assert.AreEqual(el, p[0] == 'E', p + (el ? ": E-series on an EV" : ": no E-series on a fuel car"));
                }
            }
        }

        [Test]
        public void LodZeroRangeFollowsThePhoneBudgetAndTheLadder()
        {
            Assert.AreEqual(60f, Rally.Gameplay.GameController.TrafficLod0M(false, 0));
            Assert.AreEqual(30f, Rally.Gameplay.GameController.TrafficLod0M(true, 0), "phone budget");
            Assert.AreEqual(30f, Rally.Gameplay.GameController.TrafficLod0M(false, (int)Rally.Core.QualityFeature.FullTraffic + 1), "full traffic off");
            Assert.IsTrue(Rally.Gameplay.GameController.TrafficDetailed(false, 0));
            Assert.IsFalse(Rally.Gameplay.GameController.TrafficDetailed(true, 0), "phone budget");
            Assert.IsFalse(Rally.Gameplay.GameController.TrafficDetailed(false, (int)Rally.Core.QualityFeature.FullTraffic + 1), "full traffic off");
            // Near, Body, Far on a desktop; a phone starts one step coarser, and both end with Far.
            Assert.AreEqual(0, TrafficView.Level(59f, 60f, 300f, true)); Assert.AreEqual(1, TrafficView.Level(61f, 60f, 300f, true)); Assert.AreEqual(3, TrafficView.Level(301f, 60f, 300f, true));
            Assert.AreEqual(1, TrafficView.Level(29f, 30f, 300f, false)); Assert.AreEqual(2, TrafficView.Level(31f, 30f, 300f, false)); Assert.AreEqual(3, TrafficView.Level(301f, 30f, 300f, false));
        }
    }
}

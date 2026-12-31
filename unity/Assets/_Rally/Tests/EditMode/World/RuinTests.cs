using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests
{
    /// <summary>Ruins, fortresses and rest stops of 2026-12-31 (tasks/plan_20261231_ruins_and_toilets.md).</summary>
    public class RuinTests
    {
        static LandmarkSpec Get(string slug) => System.Array.Find(LandmarkTable.All, s => s.Slug == slug);

        static float ToLine(float2 p, params float[] v)
        {
            float best = float.MaxValue;
            for (int i = 0; i + 3 < v.Length; i += 2) { float2 a = new float2(v[i], v[i + 1]), d = new float2(v[i + 2], v[i + 3]) - a; best = math.min(best, math.distance(p, a + d * math.saturate(math.dot(p - a, d) / math.lengthsq(d)))); }
            return best;
        }

        /// <summary>The tracks beside Margaretakirken (OSM w122069437, w100786866 is further off), as metres from the record's anchor.</summary>
        [Test]
        public void TheChurchRuinStandsClearOfTheTrack()
        {
            foreach (var r in Get("margaretakirken").Ruins)
                for (int k = 0; k <= 8; k++) Assert.Greater(ToLine(math.lerp(r.A, r.B, k / 8f), 14f, -38.2f, 13.3f, -35.9f, 12.6f, -32.8f, 12.7f, -30.1f, 15f, -9.2f, 15.6f, -2.6f, 15.4f, 0.6f, 14.1f, 4.2f, 12.2f, 7f, 10.4f, 9.8f, 1.3f, 17.6f), 2f, "beside the track");
        }

        /// <summary>The lay-by at Ureddplassen (OSM w57937127) and Fv17 stay free: 2.75 m of carriageway to each side of the lay-by and 1 m of shoulder.</summary>
        [Test]
        public void UreddplassenStandsClearOfItsLayBy()
        {
            var s = Get("ureddplassen"); var o = (float2)(new double2(440230, 7426512) - s.Anchor);
            float Road(float2 p) => ToLine(p - o, 14.7f, -18.6f, 12.1f, -9.2f, 7.2f, -6.4f, -25.4f, 2.3f, -33.5f, 2.5f, -41.8f, -2.7f);
            foreach (var v in s.Paving) foreach (var l in new[] { v.Left, v.Right }) for (int i = 0; i + 1 < l.Length; i++) for (int k = 0; k <= 10; k++) Assert.Greater(Road(math.lerp(l[i], l[i + 1], k / 10f)), 3.75f, "the terrace");
            foreach (var p in s.Parts) foreach (var q in p.Ring) Assert.Greater(Road(q), 3.75f, "a bench, step or the memorial");
            foreach (var w in s.Sweeps)
            {
                float az = math.radians(w.Az); var d = new float2(math.sin(az), math.cos(az)); var side = new float2(d.y, -d.x) * w.Width / 2;
                for (int i = 0; i < w.Section.Length; i += 2) foreach (int e in new[] { -1, 1 }) Assert.Greater(Road(w.At + d * w.Section[i] + side * e), 3.75f, "the roof");
            }
        }

        /// <summary>A rampart without measured heights is level with the ground it holds, and never lower than its Hold over the ground outside.</summary>
        [Test]
        public void ARampartWithoutHeightsHoldsTheGround()
        {
            // A square plateau 10 m over the land round it, its slope between 26 and 30 m from the middle; the wall runs along the slope's top.
            float Ground(Utm33 p) => 100 + 10 * math.saturate((30 - (float)math.max(math.abs(p.E - 5000), math.abs(p.N - 5000))) / 4);
            var line = new[] { new float2(-28, -28), new float2(28, -28), new float2(28, 28), new float2(-28, 28), new float2(-28, -28) };
            var w = Buildings.HoldsGround(new[] { new LandmarkWall { Line = line, Hold = 4, Top = 1.8f }, new LandmarkWall { Line = line } }, new double2(5000, 5000), Ground);
            Assert.IsNull(w[1].Crown, "a wall without Hold is left alone");
            for (int i = 0; i < line.Length; i++) { Assert.Less(w[0].Foot[i], 105f, "the foot is outside"); Assert.GreaterOrEqual(w[0].Crown[i], w[0].Foot[i] + 4 - 0.01f); Assert.AreEqual(110.8f, w[0].Crown[i], 0.3f, "level with the ground inside"); }
        }

        /// <summary>The older forts' ramparts (2026-12-31): a measured foot and crown at each point, the crown higher; only one far outwork of Fredriksten and Munkholmen are without.</summary>
        [Test]
        public void TheOldFortsRampartsHaveMeasuredHeights()
        {
            foreach (var (slug, without) in new[] { ("fredriksten", 1), ("vardohus", 0), ("munkholmen-festning", 1) })
            {
                var s = Get(slug); int missing = 0; Assert.IsTrue(s.Asl, slug);
                foreach (var w in s.Walls)
                {
                    if (w.Crown == null) { missing++; Assert.Greater(w.Hold, 0f, slug); continue; }
                    Assert.AreEqual(w.Line.Length, w.Foot.Length, slug); Assert.AreEqual(w.Line.Length, w.Crown.Length, slug);
                    for (int i = 0; i < w.Line.Length; i++) Assert.That(w.Crown[i] - w.Foot[i], Is.InRange(0.59f, 14f), $"{slug} point {i}");
                }
                Assert.AreEqual(without, missing, slug);
            }
        }

        /// <summary>The outside of a wall is on its right: Kongsvinger's star runs anticlockwise.</summary>
        [Test]
        public void KongsvingersWallsLookOutwards()
        {
            foreach (var w in Get("kongsvinger").Walls)
            {
                float area = 0; for (int i = 0; i < w.Line.Length; i++) { var a = w.Line[i]; var b = w.Line[(i + 1) % w.Line.Length]; area += a.x * b.y - b.x * a.y; }
                Assert.Greater(area, 0f);
            }
        }

        [Test]
        public void SteinvikholmReplacesItsOutlinesAndKongsvingersHousesKeepTheirColours()
        {
            var s = Get("steinvikholm"); Assert.AreEqual(7, s.Hide.Length); Assert.AreEqual(7, s.Parts.Length);
            foreach (var p in s.Parts) Assert.IsTrue(p.Solid);
            var h = default(HouseStyle);
            Assert.IsTrue(Landmarks.Restyle('w', 547663196, ref h)); Assert.AreEqual(HouseStyles.White, h.Wall, "the old barracks are white");
            var arsenal = Landmarks.For('w', 547663195); Assert.IsNotNull(arsenal); Assert.AreEqual(LandmarkRoof.Hipped, arsenal.Parts[0].Roof, "the arsenal's roof is hipped");
        }

        /// <summary>The architects' toilets are their real size: their plans fill OSM's outline, their tops are the measured heights.</summary>
        [Test]
        public void TheRestStopsKeepTheirSize()
        {
            foreach (var (slug, top) in new[] { ("gulldassen", 5.5f), ("flotane", 3.35f), ("akkarvikodden", 4.5f), ("strombu", 5.2f) })
            {
                var s = Get(slug); float high = 0;
                foreach (var b in s.Bodies)
                    foreach (var p in b.P)
                    {
                        high = math.max(high, p.y); if (slug == "strombu") continue;   // its turf slope lies outside the drum
                        float d = float.MaxValue; for (int i = 0; i < s.Footprint.Length; i++) { var q = s.Footprint[(i + 1) % s.Footprint.Length]; d = math.min(d, ToLine(p.xz, s.Footprint[i].x, s.Footprint[i].y, q.x, q.y)); }
                        Assert.IsTrue(d < 0.8f || math.length(p.xz) < 3f, $"{slug}: a corner {d:0.0} m from the outline");
                    }
                Assert.AreEqual(top, high, 0.01f, slug);
                foreach (var b in s.Bodies) Assert.AreEqual(b.F.Length, b.Rgb.Length, slug + ": a colour for each face");
            }
        }

        /// <summary>No tree grows in a ruin: its open ground holds all of its walls.</summary>
        [Test]
        public void NoTreeGrowsInARuin()
        {
            foreach (var slug in new[] { "margaretakirken", "steinvikholm", "tautra", "lysekloster" })
            {
                var s = Get(slug); var c = s.Clearing[0];
                foreach (var r in s.Ruins) foreach (var q in new[] { r.A, r.B }) Assert.Less(math.distance(q, c.xy), c.z, slug);
                foreach (var p in s.Parts) foreach (var q in p.Ring) Assert.Less(math.distance(q, c.xy), c.z + 0.5f, slug);
                var lines = new System.Collections.Generic.List<PathMask.Line>(); Landmarks.AddClearings(s.Anchor - 100, 200, lines);
                Assert.AreEqual(1, lines.Count, slug); Assert.AreEqual(100 + c.x, lines[0].Points[0].x, 0.01f); Assert.AreEqual(2 * c.z, lines[0].Width);
            }
        }

        [Test]
        public void VergePlantsKnowTheRuinsWalls()
        {
            var s = Get("tautra"); var boxes = new System.Collections.Generic.List<FootprintBox>(); var a = s.Anchor;
            Landmarks.WallsIn(new Bounds25833(a.x - 60, a.y - 60, a.x + 60, a.y + 60), boxes); Assert.AreEqual(s.Ruins.Length, boxes.Count);
            var r = s.Ruins[0]; var b = boxes[0]; var ax = new float2(math.sin(b.Yaw), math.cos(b.Yaw));
            foreach (var q in new[] { r.A, r.B }) Assert.AreEqual(b.HalfLength, math.abs(math.dot((float2)(a + (double2)q - b.Centre), ax)), 0.01f, "the box is as long as the wall");
            Assert.AreEqual(b.HalfWidth, math.abs(math.dot((float2)(a + (double2)r.A - b.Centre), new float2(ax.y, -ax.x))), 0.01f, "and as thick");
        }

        /// <summary>
        /// Every wall and tower of these places stands in the ground as it is drawn, near and far, on every device (the coordinator, 2026-12-31: Steinvikholm's tower hung in the air from the car park). The
        /// ground is drawn in cells of 2 m near by and up to 64 m far away, which cut across hollows and slopes: here the drawn ground is made of such cells over a rough hillside.
        /// </summary>
        [Test]
        public void EveryFootIsUnderTheDrawnGround([Values("margaretakirken", "steinvikholm", "kongsvinger", "kongsvinger-arsenal", "tautra", "lysekloster", "ureddplassen", "gulldassen", "hellaga", "akkarvikodden", "strombu", "fredriksten", "vardohus", "munkholmen-festning")] string slug)
        {
            var s = Get(slug); Assert.IsTrue(s.Deep, slug);
            const float Cut = 1.5f;   // a path or a road beside the wall cuts into the slope: it took the last of Steinvikholm's foot
            float Ground(float2 p) => 9 + 0.1f * p.x - 0.05f * p.y + 4 * math.sin(p.x / 19) * math.cos(p.y / 14);   // hollows as round the real castle: up to 1 in 3
            if (s.Walls.Length > 0) s = s.With(Buildings.HoldsGround(s.Walls, 0, u => Ground(new float2((float)u.E, (float)u.N))));
            var piece = Buildings.LandmarkMeshes(s, 0, Ground, s.Footprint);
            try
            {
                for (int lod = 0; lod < 3; lod++)
                {
                    var m = piece.Lods[lod]; var v = m.vertices; var nn = m.normals; var tris = m.triangles; var feet = new System.Collections.Generic.Dictionary<int2, float>();
                    for (int i = 0; i < v.Length; i++)
                    {
                        if (math.abs(nn[i].y) > 0.5f) continue;
                        float2 q = new float2(v[i].x, v[i].z); var key = (int2)math.round(q * 10); if (v[i].y > Ground(q) + 0.3f || feet.ContainsKey(key)) continue;
                        // How deep the wall goes that runs through this point: a door, a window or a gate's arch is drawn on one.
                        float foot = v[i].y;
                        for (int k = 0; k < tris.Length; k++)
                        {
                            UnityEngine.Vector3 a = v[tris[k]], b = v[tris[k % 3 == 2 ? k - 2 : k + 1]]; float2 e = new float2(b.x - a.x, b.z - a.z), r = q - new float2(a.x, a.z);
                            float t = math.lengthsq(e) < 1e-6f ? 0 : math.saturate(math.dot(r, e) / math.lengthsq(e)); if (math.distancesq(r, e * t) < 0.6f * 0.6f) foot = math.min(foot, math.lerp(a.y, b.y, t));
                        }
                        feet.Add(key, foot);
                        foreach (float cell in lod == 0 ? new[] { 2f, 4f, 8f } : lod == 1 ? new[] { 4f, 8f, 16f } : new[] { 8f, 16f, 32f, 64f })
                        {
                            float2 c = math.floor(q / cell) * cell, u = (q - c) / cell; float g0 = Ground(c), g1 = Ground(c + new float2(cell, 0)), g2 = Ground(c + new float2(0, cell)), g3 = Ground(c + cell);
                            float drawn = u.x > u.y ? g0 + (g1 - g0) * u.x + (g3 - g1) * u.y : g0 + (g2 - g0) * u.y + (g3 - g2) * u.x;
                            Assert.Less(foot, drawn - Cut, $"{slug}, detail {lod}, cells of {cell} m, at {q.x:0.0},{q.y:0.0}");
                        }
                    }
                    Assert.Greater(feet.Count, 2, slug + ": nothing stands on the ground");
                }
            }
            finally { foreach (var m in piece.Lods) if (m != null) UnityEngine.Object.DestroyImmediate(m); }
        }

        /// <summary>Solid ruins: each is a box from below the ground to its highest stone, every face looking out.</summary>
        [Test]
        public void RuinedWallsStopTheCar()
        {
            var s = Get("margaretakirken"); Assert.IsTrue(Buildings.PartsFaces(s, 0, _ => 150f, out var pos, out var tris)); Assert.AreEqual(s.Ruins.Length * 24, tris.Count);
            for (int k = 0; k < tris.Count; k += 3)
            {
                float3 a = pos[tris[k]], b = pos[tris[k + 1]], c = pos[tris[k + 2]], mid = 0; int part = tris[k] / 16;
                for (int i = part * 16; i < part * 16 + 16; i++) mid += (float3)pos[i] / 16;
                Assert.Greater(math.dot(math.cross(b - a, c - a), a - mid), 0f, "wall " + part);
            }
            foreach (var p in pos) { Assert.GreaterOrEqual(p.y, 147.9f); Assert.LessOrEqual(p.y, 154.4f); }
        }
    }
}

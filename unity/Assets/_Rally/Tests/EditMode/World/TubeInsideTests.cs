using System;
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
    /// The inside of a road tube (owner 2026-12-24: "make sure the inside is smooth an tubelike and no other graphics elements intersect the walls and space
    /// inside"): round shading, no step along it, closed where tubes part, one wall between two tubes side by side, and nothing of one tube in the other.
    /// </summary>
    public class TubeInsideTests
    {
        const float Half = 3f;

        static RoadPolyline Line(long id, Func<double, double3> at, double length, float half = Half, TubeShape tube = default)
        {
            var l = new List<RoadSample>();
            for (double s = 0; s <= length + 1e-6; s += 5) { var p = at(s); l.Add(new RoadSample { P = p.xz, RoadY = (float)p.y, S = (float)s, Tunnel = true, Depth = 300 }); }
            return new RoadPolyline { Id = id, Kind = "trunk", Paved = true, Lanes = new LaneSpec(half, 1, tube), Samples = l, Length = (float)length, WayLength = (float)length };
        }

        /// <summary>The nearest face along a ray, infinity for none; <paramref name="front"/>: only faces that look at it, as they are drawn.</summary>
        static float Hit(Mesh mesh, float3 o, float3 dir, out float3 normal, bool front = false)
        {
            if (mesh != lastMesh) { lastMesh = mesh; lastV = mesh.vertices; lastT = mesh.triangles; }
            var v = lastV; var t = lastT; float best = float.PositiveInfinity; normal = default;
            for (int i = 0; i < t.Length; i += 3)
            {
                float3 a = v[t[i]], e1 = (float3)v[t[i + 1]] - a, e2 = (float3)v[t[i + 2]] - a, h = math.cross(dir, e2), q = math.cross(o - a, e1);
                float det = math.dot(e1, h); if (front ? det < 1e-9f : math.abs(det) < 1e-9f) continue;
                float u = math.dot(o - a, h) / det, w = math.dot(dir, q) / det, d = math.dot(e2, q) / det;
                if (u >= -1e-5f && w >= -1e-5f && u + w <= 1 + 1e-5f && d > 0 && d < best) { best = d; normal = math.normalize(math.cross(e1, e2)); }
            }
            return best;
        }

        static Mesh lastMesh; static Vector3[] lastV; static int[] lastT;

        /// <summary>Does a ray leave the tubes' common room before it meets a face that is drawn: a hole, a slit.</summary>
        static bool Leaves(Mesh draw, TunnelMesh.TubeRooms rooms, float3 o, float3 dir, float road)
        {
            float d = math.min(60f, Hit(draw, o, dir, out _, true)); var all = new TunnelMesh.TubeRooms.Self { Line = -1, Before = -1, After = -1 };
            for (float s = 0.5f; s < d; s += 0.1f) { var p = o + dir * s; if (p.y > road - 0.2f && rooms.Depth(p, all) < -0.1f) return true; }
            return false;
        }

        static void With(List<RoadPolyline> lines, Action<Mesh, Mesh> check)
        {
            TubeWalls.Set(lines);
            Mesh draw = null, solid = null;
            try { draw = TunnelMesh.Build(lines, new Utm33(0, 0), _ => 200, out solid); check(draw, solid); }
            finally { foreach (var m in new[] { draw, solid }) if (m != null) UnityEngine.Object.DestroyImmediate(m); }
        }

        [Test]
        public void TheArchIsShadedRound_NeighbouringFacesShareTheirNormals()
        {
            double3 Bend(double s) => new double3(500 + 120 * math.cos(s / 120), 0, 500 + 120 * math.sin(s / 120));
            With(new List<RoadPolyline> { Line(1, Bend, 60) }, (draw, shut) =>
            {
                var v = draw.vertices; var n = draw.normals; var colours = new List<Color32>(); draw.GetColors(colours);
                var at = new Dictionary<int3, float3>(); int shared = 0;
                for (int i = 0; i < v.Length; i++)
                {
                    // Inside faces only: they look at the middle of the tube.
                    double a = math.atan2(v[i].z - 500, v[i].x - 500);
                    if (colours[i].a == 255 || v[i].y < 1f || a * 120 < 1 || a * 120 > 59) continue;   // no lamps, not the closed ends
                    var mid = (float3)Bend(a * 120) + new float3(0, 3, 0);
                    if (math.dot((float3)n[i], mid - (float3)v[i]) <= 0) continue;
                    var key = (int3)math.round((float3)v[i] * 5);   // the pieces overlap by 4 cm
                    if (!at.TryGetValue(key, out var had)) { at[key] = n[i]; continue; }
                    shared++;
                    Assert.Greater(math.dot(had, (float3)n[i]), math.cos(math.radians(3)), $"a facet's edge at {v[i]}");
                }
                Assert.Greater(shared, 200);
            });
        }

        /// <summary>Two tubes that leave one node and part slowly, as a ramp does.</summary>
        static List<RoadPolyline> Split(float rise = 0f) => new List<RoadPolyline>
        {
            Line(1, s => new double3(500, 0, 300 + s), 100),
            Line(2, s => new double3(500, 0, 400 + s), 150),
            Line(3, s => new double3(500 + s * s / 900, rise * s, 400 + s), 150),
        };

        [Test]
        public void WhereTubesPart_OneOpenRoom_ThenOneWallBetweenThem_NothingOverALane_NoHole()
        {
            var lines = Split();
            With(lines, (draw, solid) =>
            {
                var rooms = TunnelMesh.Rooms(lines, default);
                foreach (int li in new[] { 1, 2 })
                {
                    var s = lines[li].Samples;
                    for (int i = 0; i + 1 < s.Count; i++)
                    {
                        float3 a = new float3((float)s[i].P.x, s[i].RoadY, (float)s[i].P.y), b = new float3((float)s[i + 1].P.x, s[i + 1].RoadY, (float)s[i + 1].P.y), t = math.normalize(b - a), n = new float3(-t.z, 0, t.x);
                        for (float across = -Half; across <= Half; across += 1.5f)
                        {
                            foreach (var (mesh, name) in new[] { (draw, "drawn"), (solid, "solid") })
                                foreach (float up in new[] { 0.5f, 1.5f, 3f })
                                    Assert.Greater(Hit(mesh, a + n * across + new float3(0, up, 0), t, out _), math.distance(a, b) * 0.98f, $"a {name} face across lane {across} of tube {li + 1} at {s[i].S} m, {up} m up");
                        }
                        for (int k = 0; k < 24; k++)
                        {
                            float w = math.PI * 2 * k / 24;
                            Assert.IsFalse(Leaves(draw, rooms, a + (b - a) * 0.4f + new float3(0, 2f, 0), n * math.cos(w) + new float3(0, math.sin(w), 0), a.y), $"a hole in tube {li + 1} at {s[i].S} m, direction {k * 15}");
                        }
                    }
                }
                // One wall between them from the nose on, as thick as TubeWalls says: 9 m apart at 90 m.
                float gap = 90f * 90f / 900f - 2 * Half;
                float left = Hit(draw, new float3(500, 1.5f, 490.3f), new float3(1, 0, 0), out _);
                Assert.AreEqual(Half + gap / 2 - TubeWalls.HalfWall, left, 0.1f, "the main tube's wall on the ramp's side stands half way");
            });
        }

        /// <summary>Every direction from the middle of each lane, metre by metre round the node, meets a face that looks at it: Vestbanen's joints, tubes of other
        /// widths and shapes meeting at an angle.</summary>
        [Test]
        public void RoundASplit_TubesOfOtherWidthsAndShapes_NoSlit([Values(4.0, 8.0, 15.8, 30.0)] double degrees, [Values(false, true)] bool box, [Values(3f, 5f)] float main)
        {
            math.sincos(math.radians(degrees), out double sn, out double cs);
            var lines = new List<RoadPolyline>
            {
                Line(1, s => new double3(600 - s, 0, 500), 100, 1.75f, new TubeShape(main, 0f)),
                Line(2, s => new double3(500 - s, 0, 500 + 0.05 * s), 60, 2f),
                Line(3, s => new double3(500 - s * cs, 0.008 * s, 500 + s * sn), 5, 2f, new TubeShape(3.25f, box ? 4.9f : 0f)),
                Line(3, s => new double3(500 - (s + 5) * cs, 0.008 * (s + 5), 500 + (s + 5) * sn), 55, 2f, new TubeShape(3.5f, box ? 4.9f : 0f)),
            };
            With(lines, (draw, shut) =>
            {
                var rooms = TunnelMesh.Rooms(lines, default); var sb = new System.Text.StringBuilder(); int holes = 0;
                foreach (var line in lines)
                    foreach (var q in line.Samples)
                    {
                        if (math.distance(q.P, new double2(500, 500)) > 26) continue;
                        for (int k = 0; k < 90; k++)
                            foreach (float up in new[] { 0f, 0.35f, 0.9f, 2.5f, -0.25f })
                            {
                                float w = math.PI * 2 * k / 90; var dir = math.normalize(new float3(math.cos(w), up, math.sin(w)));
                                var o = new float3((float)q.P.x + 0.05f, q.RoadY + 1.5f, (float)q.P.y + 0.03f);
                                if (Leaves(draw, rooms, o, dir, q.RoadY) && holes++ < 8) sb.Append($"line {line.Id} at {o} towards {dir}\n");
                            }
                    }
                Assert.AreEqual(0, holes, sb.ToString());
            });
        }

        [Test]
        public void ARampThatClimbsBesideTheMainTube_HasItsOwnWall_NoLedgeInTheOther()
        {
            var lines = Split(0.02f);
            With(lines, (draw, shut) =>
            {
                // 110 m on the ramp lies 2.2 m higher, 13 m to the side: across the main tube at every height there is its own wall.
                foreach (float up in new[] { 0.5f, 1.5f, 2.5f, 3.5f })
                    Assert.AreEqual(RoadConstants.TunnelHalf(Half), Hit(draw, new float3(500, up, 510.3f), new float3(1, 0, 0), out _), 0.1f, $"{up} m up");
            });
        }

        [Test]
        public void ARunThatGoesOnNarrower_OpensOutToTheWiderOne_NothingAcross()
        {
            var lines = new List<RoadPolyline> { Line(1, s => new double3(500, 0, 300 + s), 50, 4.5f), Line(1, s => new double3(500, 0, 350 + s), 50, 3f) };
            With(lines, (draw, shut) =>
            {
                var along = new float3(0, 0, 1);
                Assert.Greater(Hit(draw, new float3(500, 1.5f, 330), along, out _), 60f, "open down the middle");
                foreach (var from in new[] { new float3(500 + RoadConstants.TunnelHalf(3f) + 0.3f, 1.5f, 330), new float3(500, RoadConstants.TunnelCrown(3f) + 0.2f, 330) })
                    Assert.That(Hit(draw, from, along, out _), Is.InRange(20.2f, 25f), "the wall and the roof come in over the narrower one's first piece: no face across, no hole");
            });
        }

        /// <summary>Two runs of one tube whose pieces at the joint are not equally long meet in one line on the outside of the bend (Bjørvikatunnelen: a 10 cm slit to the sea).</summary>
        [Test]
        public void ABendAtARunsEnd_PiecesOfOtherLengths_NoSlit()
        {
            math.sincos(math.radians(12), out double sn, out double cs);
            var after = Line(2, s => new double3(500 + s * sn, 0, 500 + s * cs), 40);
            after.Samples.Insert(1, new RoadSample { P = new double2(500 + 0.8 * sn, 500 + 0.8 * cs), RoadY = 0, S = 0.8f, Tunnel = true, Depth = 300 });
            var lines = new List<RoadPolyline> { Line(1, s => new double3(500, 0, 460 + s), 40), after };
            With(lines, (draw, shut) =>
            {
                var rooms = TunnelMesh.Rooms(lines, default); int holes = 0;
                foreach (float z in new[] { 488f, 492f, 496f, 499f })
                    for (int k = 0; k < 720; k++)
                        foreach (float up in new[] { 0f, 0.4f, 1f })
                        {
                            float w = math.PI * 2 * k / 720;
                            if (Leaves(draw, rooms, new float3(500.02f, 1.5f, z), math.normalize(new float3(math.cos(w), up, math.sin(w))), 0)) holes++;
                        }
                Assert.AreEqual(0, holes);
            });
        }

        /// <summary>The wall between two tubes begins clear of the wider road that tapers off at the joint, not of the narrower one's own lane (Festningstunnelen).</summary>
        [Test]
        public void AWallBetweenTwoTubes_DoesNotStandInTheWiderRoadThatTapersOff()
        {
            // The other tube 8.5 m to the side: room for a wall between two 3 m roads, none between a 6 m road and a 3 m one.
            var lines = new List<RoadPolyline>
            {
                Line(1, s => new double3(500, 0, 400 + s), 50, 6f), Line(1, s => new double3(500, 0, 450 + s), 50, 3f), Line(2, s => new double3(508.5, 0, 400 + s), 100, 3f),
            };
            TubeWalls.Set(lines);
            var walls = lines[1].Walls; Assert.IsNotNull(walls);
            float2 far = walls[6];
            Assert.IsTrue(math.any(math.abs(far - (4.25f - TubeWalls.HalfWall)) < 0.05f), $"further on the wall stands half way: {far}");
            Assert.IsFalse(math.any(math.abs(walls[0] - (4.25f - TubeWalls.HalfWall)) < 0.05f), $"none yet where the 6 m road ends: {walls[0]}");
        }

        /// <summary>Where the floors part before there is a metre between the lanes the wall begins there: no ledge of one floor over the other road's edge (Vålerenga, 59.90133, 10.78442).</summary>
        [Test]
        public void WhereTheFloorsPart_TheWallBeginsAtOnce([Values(false, true)] bool part)
        {
            // Two 3 m roads 6.8 m apart: 0.8 m between the lanes. From 50 m on the one climbs away.
            var lines = new List<RoadPolyline> { Line(1, s => new double3(500, 0, 400 + s), 100), Line(2, s => new double3(506.8, part ? math.max(0, s - 50) * 0.08 : 0, 400 + s), 100) };
            TubeWalls.Set(lines);
            for (int li = 0; li < 2; li++)
            {
                float2 before = lines[li].Walls[5], there = lines[li].Walls[10];   // 25 m and 50 m
                Assert.IsTrue(math.any(before < 0f), "one room while the floor is one");
                Assert.AreEqual(part, math.all(there >= 0f), $"line {li + 1} at the last level sample: {there}");
            }
        }

        // ---- The floors where tubes part (Tunnels.ShareFloors) -------------------------------------------------------------------

        static RoadWay Way(long id, string kind, string tunnel, params double[] xy)
        {
            var w = new RoadWay { Id = id }; w.Tags["highway"] = kind; if (tunnel != null) { w.Tags["tunnel"] = tunnel; w.Tags["oneway"] = "yes"; }
            for (int i = 0; i < xy.Length; i += 2) w.Nodes.Add(new Utm33(xy[i], xy[i + 1]));
            return w;
        }

        [Test]
        public void ARampLeavesItsMainTubesFloorOnlyWhereThereIsAWallBetweenThem()
        {
            // The main tube 0 m to 600 m on level ground at 60 m under a mountain; the ramp leaves at 300 m and comes up at 80 m.
            var ways = new List<RoadWay>
            {
                Way(1, "trunk", "yes", 500, 0, 500, 300), Way(2, "trunk", "yes", 500, 300, 500, 900),
                Way(3, "trunk_link", "yes", 500, 300, 501, 330, 504, 360, 512, 400, 540, 480, 600, 560),
                Way(4, "trunk", null, 500, -100, 500, 0), Way(5, "trunk", null, 500, 900, 500, 1000), Way(6, "trunk_link", null, 600, 560, 640, 600),
            };
            float Ground(Utm33 p) => p.E > 590 ? 80f : p.N < 20 || p.N > 880 ? 60f : 200f;
            bool Open(long k) { for (int i = 3; i < 6; i++) foreach (var q in ways[i].Nodes) if (RoadGraph.NodeKey(q) == k) return true; return false; }
            (double main, double ramp, double plain) At(double s)
            {
                var pr = Tunnels.NetworkProfiles(ways, Open, Ground, -500, new HashSet<long>());
                bool was = Tunnels.LevelSplits; Tunnels.LevelSplits = false; var old = Tunnels.NetworkProfiles(ways, Open, Ground, -500, new HashSet<long>()); Tunnels.LevelSplits = was;
                double H((double[] st, double[] h, double[] depth) p) { int i = 0; while (i + 2 < p.st.Length && p.st[i + 1] < s) i++; return math.lerp(p.h[i], p.h[i + 1], math.saturate((s - p.st[i]) / (p.st[i + 1] - p.st[i]))); }
                return (H(pr[2]), H(pr[3]), H(old[3]));
            }
            var near = At(60);   // the ramp 4 m to the side: the lanes still touch
            Assert.Greater(math.abs(near.plain - near.main), 0.5, "the fixture climbs from the node on without the rule");
            Assert.AreEqual(near.main, near.ramp, 0.25, "one floor while the lanes touch");
            var far = At(290); Assert.AreEqual(far.plain, far.ramp, 0.3, "its own floor again further on");
        }

        [Test]
        public void AFloorMovedAtASplit_IsPassedOnBehindTheNextJoint_NoCliff()
        {
            // Vålerenga 2026-12-24 (OSM 195878109, 247947661): the ramp beside the main tube goes down with it, and on to its portal in a second, longer way.
            var ways = new List<RoadWay>
            {
                Way(1, "trunk", "yes", 500, 0, 500, 300), Way(2, "trunk", "yes", 500, 300, 500, 900),
                Way(3, "tertiary", "yes", 500, 300, 501, 330, 504, 360, 507, 390), Way(4, "tertiary", "yes", 507, 390, 530, 440, 560, 480, 600, 530),
                Way(5, "trunk", null, 500, -100, 500, 0), Way(6, "trunk", null, 500, 900, 500, 1000), Way(7, "tertiary", null, 600, 530, 640, 560),
            };
            bool Open(long k) { for (int i = 4; i < 7; i++) foreach (var q in ways[i].Nodes) if (RoadGraph.NodeKey(q) == k) return true; return false; }
            var pr = Tunnels.NetworkProfiles(ways, Open, p => p.E > 590 ? 72f : p.N < 20 ? 80f : p.N > 880 ? 20f : 200f, -500, new HashSet<long>());
            foreach (var (id, p) in pr)
                for (int i = 1; i < p.st.Length; i++)
                    if (p.st[i] - p.st[i - 1] > 1) Assert.Less(math.abs(p.h[i] - p.h[i - 1]) / (p.st[i] - p.st[i - 1]), 0.18, $"way {id} at {p.st[i]:0} m: {p.h[i - 1]:0.0} to {p.h[i]:0.0}");
            Assert.AreEqual(pr[3].h[pr[3].h.Length - 1], pr[4].h[0], 1e-6, "the ramp's two ways meet");
        }

        [Test]
        public void ARampThatCrossesTheMainTubeUnderground_KeepsARoofAndARoadBetweenThem()
        {
            // Vestbanen: the main tube 60 m to 60 m level, the ramp over it from a portal at 58 m, no shared node.
            var ways = new List<RoadWay>
            {
                Way(1, "trunk", "yes", 500, 0, 500, 900), Way(2, "trunk_link", "yes", 300, 380, 420, 420, 580, 470, 700, 480),
                Way(3, "trunk", null, 500, -100, 500, 0), Way(4, "trunk", null, 500, 900, 500, 1000), Way(5, "trunk_link", null, 700, 480, 740, 480), Way(6, "trunk_link", null, 260, 380, 300, 380),
            };
            ways[0].Tags["layer"] = "-2"; ways[1].Tags["layer"] = "-1";
            bool Open(long k) { for (int i = 2; i < 6; i++) foreach (var q in ways[i].Nodes) if (RoadGraph.NodeKey(q) == k) return true; return false; }
            var pr = Tunnels.NetworkProfiles(ways, Open, p => p.N < 20 || p.N > 880 ? 60f : p.E < 310 || p.E > 690 ? 58f : 63f, -500, new HashSet<long>());
            double At((double[] st, double[] h, double[] depth) p, double s) { int i = 0; while (i + 2 < p.st.Length && p.st[i + 1] < s) i++; return math.lerp(p.h[i], p.h[i + 1], math.saturate((s - p.st[i]) / (p.st[i + 1] - p.st[i]))); }
            double main = At(pr[1], 445), ramp = At(pr[2], math.distance(new double2(300, 380), new double2(420, 420)) + math.distance(new double2(420, 420), new double2(500, 445)));
            Assert.Greater(ramp - main, RoadConstants.TunnelCrown(3.5f) + Tunnels.UnderpassRoof, "the ramp's road lies over the main tube's roof");
            Assert.AreEqual(60, pr[1].h[0], 0.01, "its portals stay");
            for (int i = 1; i < pr[1].st.Length; i++) Assert.Less(math.abs(pr[1].h[i] - pr[1].h[i - 1]) / (pr[1].st[i] - pr[1].st[i - 1]), 0.09, $"the grade at {pr[1].st[i]}");
        }

        [Test]
        public void WhereTheLowerTubesPortalIsNear_TheUpperOneRises()
        {
            // Vålerenga (59.90167, 10.78250): the lower tube crosses 50 m from its portal and gets 4 m deeper at most.
            var ways = new List<RoadWay>
            {
                Way(1, "tertiary", "yes", 500, 0, 500, 400), Way(2, "trunk_link", "yes", 200, 50, 800, 50),
                Way(3, "tertiary", null, 500, -100, 500, 0), Way(4, "tertiary", null, 500, 400, 500, 500), Way(5, "trunk_link", null, 100, 50, 200, 50), Way(6, "trunk_link", null, 800, 50, 900, 50),
            };
            ways[0].Tags["layer"] = "-2"; ways[1].Tags["layer"] = "-1";
            bool Open(long k) { for (int i = 2; i < 6; i++) foreach (var q in ways[i].Nodes) if (RoadGraph.NodeKey(q) == k) return true; return false; }
            var pr = Tunnels.NetworkProfiles(ways, Open, p => math.abs(p.N - 200) > 195 && math.abs(p.E - 500) < 30 && math.abs(p.N - 50) > 40 || p.E < 215 || p.E > 785 ? 40f : 90f, -500, new HashSet<long>());
            double At((double[] st, double[] h, double[] depth) p, double s) { int i = 0; while (i + 2 < p.st.Length && p.st[i + 1] < s) i++; return math.lerp(p.h[i], p.h[i + 1], math.saturate((s - p.st[i]) / (p.st[i + 1] - p.st[i]))); }
            Assert.Greater(At(pr[2], 300) - At(pr[1], 50), RoadConstants.TunnelCrown(3.5f) + Tunnels.UnderpassRoof, "a roof and a road between them");
            Assert.Greater(At(pr[2], 300), 41, "the upper one took its share");
            Assert.Greater(At(pr[1], 50), 40 - 50 * 0.08 - 0.3, "the lower one no steeper than 8 % from its portal");
        }

        // ---- The walls of a tube without a registered width (RoadGraph.OpenOut) ---------------------------------------------------

        /// <summary>Where a ramp leaves the main road there is asphalt between the two all the way to the wall that begins there (Vålerenga: a sand-coloured patch of bare floor).</summary>
        [Test]
        public void BetweenTwoRoadsThatPart_AsphaltUntilTheWallBegins([Values(0.1, 0.2, 0.35)] double apart)
        {
            var lines = new List<RoadPolyline>
            {
                Line(1, s => new double3(500, 0, 350 + s), 50, 4f), Line(2, s => new double3(500, 0, 400 + s), 100, 4f), Line(3, s => new double3(500 + apart * s, 0, 400 + s), 100, 2f),
            };
            With(lines, (draw, shut) =>
            {
                var road = RibbonMesh.Build(lines, new Utm33(0, 0)); var down = new float3(0, -1, 0); int bare = 0, seen = 0; var sb = new System.Text.StringBuilder();
                try
                {
                    for (float z = 402; z < 480; z += 1.3f)
                        for (float x = 500; x <= 500 + (float)apart * (z - 400); x += 0.07f)
                        {
                            var o = new float3(x, 1.5f, z); float floor = Hit(draw, o, down, out _, true);
                            if (float.IsInfinity(floor) || floor < 1.2f) continue;   // in the wall
                            seen++; if (Hit(road, o, down, out _) > floor && bare++ < 5) sb.Append($"x {x} z {z}\n");
                        }
                }
                finally { UnityEngine.Object.DestroyImmediate(road); }
                Assert.Greater(seen, 300); Assert.AreEqual(0, bare, sb.ToString());
            });
        }

        [Test]
        public void TheRoadReachesTheWalls_NoRaggedShoulder_NoSkirt()
        {
            var line = Line(1, s => new double3(500, 0, 300 + s), 100);
            var mesh = RibbonMesh.Build(new List<RoadPolyline> { line }, new Utm33(0, 0));
            try
            {
                float W = RoadConstants.TunnelHalf(Half), low = float.MaxValue; int at = 0;
                foreach (var v in mesh.vertices)
                {
                    Assert.AreEqual(RoadConstants.RoadLift + RoadConstants.SurfaceLift(0, Half), v.y, 0.001f, "flat from wall to wall: no edge where a wider road goes on");
                    float lat = math.abs(v.x - 500); low = math.min(low, v.y);
                    Assert.Less(lat, W + 0.35f, "no further than behind the wall (60 cm thick)");
                    if (lat > W) at++;
                }
                Assert.Greater(at, 40, "the shoulder ends at the wall, just behind its face");
                Assert.Greater(low, 0f, "nothing hangs under it");
            }
            finally { UnityEngine.Object.DestroyImmediate(mesh); }
        }
    }
}

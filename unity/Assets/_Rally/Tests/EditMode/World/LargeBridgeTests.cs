using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>The large bridges (Roads/BridgeTable, BridgeShapes): the table, the road's curve on them, and that nothing of a structure is in the car's space.</summary>
    public class LargeBridgeTests
    {
        const float Half = 5.6f;   // an ordinary two-lane deck's half width

        static BridgeSpec Named(string name) { foreach (var b in BridgeTable.All) if (b.Name == name) return b; throw new Exception("no " + name); }

        static DeckAt Survey(BridgeSpec b, float half) => (float s, out float2 p, out float2 dir, out float top, out float h) =>
        { p = b.At(s, out dir); top = RoadConstants.DeckTop(b.RoadY(s)); h = half; };

        [Test]
        public void Table_HoldsTheNamedBridges_WithSensibleMeasures()
        {
            foreach (var n in new[] { "Hardangerbrua", "Askøybrua", "Osterøybrua", "Lysefjordbrua", "Hålogalandsbrua", "Rombaksbrua", "Dalsfjordbrua", "Gjemnessundbrua", "Skarnsundbrua",
                "Helgelandsbrua", "Tromsøbrua", "Sandnessundbrua", "Saltstraumbrua", "Stolmabrua", "Raftsundet bru", "Norddalsfjord", "Storseisundbrua", "Svinesundsbrua", "Gamle Bybro", "Varoddbrua" }) Named(n);
            foreach (var b in BridgeTable.All)
            {
                float max = 0; for (float s = 0; s + 5 < b.Length; s += 5) max = math.max(max, math.abs(b.RoadY(s + 5) - b.RoadY(s)) / 5);
                Assert.Less(max, 0.12f, b.Name + ": grade");
                for (int i = 0; i < b.Supports.Length; i++) { Assert.GreaterOrEqual(b.Supports[i], 0, b.Name); Assert.LessOrEqual(b.Supports[i], b.Length, b.Name); if (i > 0) Assert.Greater(b.Supports[i], b.Supports[i - 1], b.Name); }
                if (b.Kind <= BridgeKind.CableStayed) for (int i = 0; i < b.Supports.Length; i++) Assert.Greater(b.Tops[i], b.RoadY(b.Supports[i]) + 6, b.Name + ": tower over the road");
            }
        }

        [Test]
        public void Storseisundbrua_RisesAndBends()
        {
            var b = Named("Storseisundbrua"); float top = 0; for (float s = 0; s < b.Length; s += 2) top = math.max(top, b.RoadY(s));
            Assert.That(top, Is.InRange(26f, 31f)); Assert.Less(b.RoadY(0), top - 5); Assert.Less(b.RoadY(b.Length), top - 5);
            b.At(0, out var d0); b.At(b.Length, out var d1);
            Assert.Greater(math.degrees(math.acos(math.clamp(math.dot(d0, d1), -1, 1))), 10, "a bend sideways");
        }

        [Test]
        public void Crown_TakesTheSurvey_KeepsPinnedEnds_AndIsSmooth()
        {
            foreach (var b in BridgeTable.All)
            {
                int n = math.max(3, (int)(b.Length / 5)); var pts = new List<double2>(); var st = new double[n + 1]; var h = new double[n + 1];
                for (int i = 0; i <= n; i++) { float s = b.Length * i / n; var p = b.At(s, out var d); pts.Add(b.Origin + (double2)(p + new float2(-d.y, d.x) * (b.Sep / 2 + 1))); st[i] = s; }
                double e0 = b.RoadY(0) - 2, e1 = b.RoadY(b.Length) + 1.5; for (int i = 0; i <= n; i++) h[i] = math.lerp(e0, e1, (double)i / n);
                if (BridgeTable.Of(pts) != b) { Assert.AreEqual(b.Kind, BridgeTable.Of(pts)?.Kind ?? b.Kind, b.Name); continue; }   // two bridges side by side: the other one's line
                var graded = (double[])h.Clone(); BridgeTable.Crown(pts, st, h);
                if ((b.Form & 256) != 0) { CollectionAssert.AreEqual(graded, h, b.Name + ": no survey, as graded"); continue; }
                Assert.AreEqual((b.Form & 512) != 0 ? e0 : b.RoadY(0), h[0], 0.02, b.Name + ": the survey at the west end, or as graded where the road cannot come up to it"); Assert.AreEqual((b.Form & 1024) != 0 ? e1 : b.RoadY(b.Length), h[n], 0.02, b.Name + ": the same at the east end");
                Assert.AreEqual((b.Form & 512) != 0, double.IsNaN(BridgeTable.EndY(b.Origin + (double2)b.Axis[0])) , b.Name + ": and the road is told");
                for (int i = 0; i <= n; i++) h[i] = graded[i];
                BridgeTable.Crown(pts, st, h, true, true);
                Assert.AreEqual(e0, h[0], 1e-6, b.Name + ": a pinned end"); Assert.AreEqual(e1, h[n], 1e-6, b.Name + ": a pinned end");
                Assert.AreEqual(b.RoadY((float)st[n / 2]), h[n / 2], b.Length > 180 ? 0.02 : 1.5, b.Name + ": the survey in the middle");
                for (int i = 1; i < n; i++)
                {
                    double g0 = (h[i] - h[i - 1]) / (st[i] - st[i - 1]), g1 = (h[i + 1] - h[i]) / (st[i + 1] - st[i]);
                    if (b.Length > 100) Assert.Less(math.abs(g1 - g0), 0.03, b.Name + ": kink at " + st[i]);
                }
            }
        }

        /// <summary>A bridge mapped as two ways, each graded alone (two regions): one height at the joint.</summary>
        [Test]
        public void Crown_MeetsAtAJoint()
        {
            var b = Named("Hardangerbrua"); double Part(float s0, float s1, bool last)
            {
                int n = 60; var pts = new List<double2>(); var st = new double[n + 1]; var h = new double[n + 1];
                for (int i = 0; i <= n; i++) { float s = math.lerp(s0, s1, (float)i / n); pts.Add(b.Origin + (double2)b.At(s, out _)); st[i] = s - s0; }
                BridgeTable.Crown(pts, st, h); return last ? h[n] : h[0];
            }
            Assert.AreEqual(Part(0, 222, true), Part(222, b.Length, false), 1e-3); Assert.AreEqual(b.RoadY(222), Part(0, 222, true), 1e-3);
        }

        /// <summary>A chain of decks that goes on past the bridge at both ends (Svinesund): the survey on the bridge, the rest as graded, no step.</summary>
        [Test]
        public void Crown_InALongerDeck()
        {
            var b = Named("Svinesundsbrua"); var pts = new List<double2>(); int n = 140; var st = new double[n + 1]; var h = new double[n + 1];
            for (int i = 0; i <= n; i++) { float s = -200 + i * 5f; var p = b.At(s, out var d); pts.Add(b.Origin + (double2)(p + new float2(-d.y, d.x) * (b.Sep / 2))); st[i] = i * 5; h[i] = 53; }
            Assert.AreSame(b, BridgeTable.Of(pts, out int i0, out int i1)); BridgeTable.Crown(pts, st, h);
            Assert.AreEqual(53, h[0], 1e-9); Assert.AreEqual(53, h[n], 1e-9); Assert.AreEqual(b.RoadY(b.Length / 2), h[(i0 + i1) / 2], 0.3);
            Assert.AreEqual(b.RoadY(b.Length), h[i1], 0.4, "the viaduct beyond comes up to the bridge");
            for (int i = 1; i <= n; i++) Assert.Less(math.abs(h[i] - h[i - 1]), 0.5, "at " + st[i]);
        }

        /// <summary>The road up to a bridge: ground 8 m under the deck's end 10 m behind it (a washed-out embankment) pulls the road down no faster than 6 %, in the piece on either side of a region border.</summary>
        [Test]
        public void TheRoadUpToABridge_ComesUpToItsEnd()
        {
            var b = Named("Storseisundbrua"); b.At(0, out var dir); var end = b.Origin + (double2)b.At(0, out _); float y = b.RoadY(0);
            RoadWay Way(long id, float from, float to) { var w = new RoadWay { Id = id }; w.Tags["highway"] = "secondary"; foreach (float d in new[] { from, to }) { var p = end - (double2)(dir * d); w.Nodes.Add(new Utm33(p.x, p.y)); } return w; }
            NetPiece Piece(RoadWay w, float s0, float s1, float len) { int n = (int)((s1 - s0) / 5) + 1; var pc = new NetPiece { Way = w.Id, Raw = w, S = new float[n], Points = new List<double2>(new double2[n]), RawLength = len }; for (int i = 0; i < n; i++) pc.S[i] = s0 + i * 5; return pc; }
            var near = Way(1, 0, 100); var on = Way(2, 100, 400); var aside = Way(3, 300, 420);
            var pieces = new List<NetPiece> { Piece(near, 0, 50, 100), Piece(near, 50, 100, 100), Piece(on, 0, 300, 300), Piece(aside, 0, 120, 120) };
            var target = new List<double[]>(); var fixedH = new List<double[]>(); foreach (var p in pieces) { var g = new double[p.S.Length]; var x = new double[g.Length]; for (int i = 0; i < g.Length; i++) { g[i] = y - 8; x[i] = double.NaN; } target.Add(g); fixedH.Add(x); }
            pieces[1].Bridge = new bool[pieces[1].S.Length]; pieces[1].Bridge[4] = true; fixedH[1][4] = y - 16;   // a causeway spanned like a bridge, from the sea bed
            fixedH[1][6] = y - 16;   // fixed by something else (a tunnel mouth)
            var found = RoadNetwork.BridgeApproaches(pieces, target, fixedH);
            Assert.AreEqual(y - 4.2, fixedH[1][4], 1e-3, "a span on the way up"); Assert.AreEqual(y - 16, fixedH[1][6], 1e-9);
            Assert.AreEqual(y, target[0][0], 1e-3); Assert.AreEqual(y - 3, target[0][10], 1e-3); Assert.AreEqual(target[0][10], target[1][0], 1e-6, "both sides of the border"); Assert.AreEqual(y - 6, target[2][0], 1e-3);
            Assert.AreEqual(y - 8, target[2][8], 1e-3, "the ground, once it is within the slope"); Assert.AreEqual(y - 8, target[3][0], 1e-3); Assert.IsFalse(found.ContainsKey(3));
        }

        [Test]
        public void ADeckThatForksBeforeTheEnd_HasBothEndsAtTheSurvey()
        {
            var b = Named("Brevik"); var end = b.Origin + (double2)b.At(b.Length, out var d); var split = b.Origin + (double2)b.At(b.Length - 32, out _); var side = end + (double2)new float2(-d.y, d.x) * 5;
            RoadWay Way(long id, double2 p, double2 q, bool deck) { var w = new RoadWay { Id = id }; w.Tags["highway"] = "trunk"; if (deck) w.Tags["bridge"] = "yes"; w.Nodes.Add(new Utm33(p.x, p.y)); w.Nodes.Add(new Utm33(q.x, q.y)); return w; }
            var on = side + (double2)d * 60;
            var reach = RoadNetwork.ReachOf(new[] { Way(1, split, end, true), Way(2, split, side, true), Way(3, side, on, false) });
            var at = reach[RoadGraph.NodeKey(new Utm33(side.x, side.y))]; Assert.IsTrue(at.Exists(x => x.d == 0 && math.abs(x.y - b.RoadY(b.Length)) < 1e-3), "the fork's other end");
            Assert.IsTrue(reach[RoadGraph.NodeKey(new Utm33(on.x, on.y))].Exists(x => math.abs(x.d - 60) < 0.1));
        }

        [Test]
        public void HeadroomLiftsADeckWhereTheRoadPasses_NotToItsLowerEnd()
        {
            int n = 120; var s = new double[n]; var h = new double[n]; for (int i = 0; i < n; i++) { s[i] = i * 5; h[i] = 126 - 0.02 * s[i]; }
            var was = (double[])h.Clone(); double at = 126 - 0.02 * 9, road = at + 0.4 - RoadConstants.OverpassClearance - RoadConstants.DeckThickness;
            Bridges.KeepHeadroom(s, h, new List<(double, double, double)> { (9, road, 13) });
            Assert.AreEqual(at + 0.4, h[2], 1e-6, "its headroom"); for (int i = 0; i < n; i++) { Assert.GreaterOrEqual(h[i], was[i] - 1e-9); if (s[i] > 100) Assert.AreEqual(was[i], h[i], 1e-9, "Fetsund bru: as graded 100 m on"); }
            for (int i = 1; i < n; i++) Assert.Less(math.abs(h[i] - h[i - 1]) / 5, 0.08);
            for (int i = 0; i < n; i++) h[i] = 9.2 - 0.0025 * s[i]; was = (double[])h.Clone();   // Drammensbrua: 1.5 m lower at the far end, level as before
            Bridges.KeepHeadroom(s, h, new List<(double, double, double)> { (82, was[16] + 0.1 - RoadConstants.OverpassClearance - RoadConstants.DeckThickness, 13) });
            Assert.AreEqual(was[16], h[n - 1], 0.02);
        }

        [Test]
        public void ADeckLiftedForHeadroom_ComesDownToAFixedEnd_NotInItsLastMetres()
        {
            int n = 17; var s = new double[n]; var h = new double[n]; for (int i = 0; i < n; i++) { s[i] = i * 5; h[i] = 52.6 - 3.1 * i / (n - 1); }
            var graded = (double[])h.Clone(); var under = new List<(double, double, double)> { (43, 51.2 - RoadConstants.OverpassClearance - RoadConstants.DeckThickness, 8) };
            Bridges.KeepHeadroom(s, h, under); Bridges.EaseToPins(s, h, graded, under, double.NaN, 49.5);
            Assert.AreEqual(49.5, h[n - 1], 1e-9); for (int i = 1; i < n; i++) Assert.Less(math.abs(h[i] - h[i - 1]) / 5, 0.07, $"at {s[i]}"); Assert.GreaterOrEqual(h[8], 51.2 - 0.02, "its headroom");
        }

        [Test]
        public void OrdinaryBridge_IsLeftAlone()
        {
            var b = Named("Tromsøbrua"); b.At(b.Length / 2, out var d); var mid = b.Origin + (double2)b.At(b.Length / 2, out _);
            var across = new List<double2>(); var away = new List<double2>();
            for (int i = -10; i <= 10; i++) { across.Add(mid + (double2)(new float2(-d.y, d.x) * (i * 5f))); away.Add(mid + new double2(500 + i * 5, 900)); }
            Assert.IsNull(BridgeTable.Of(across), "a road crossing under it"); Assert.IsNull(BridgeTable.Of(away));
        }

        /// <summary>No tower, beam, cable, hanger or bar inside the carriageway's room (the slab's rails in, 0.2 to 4.9 m over the road), on any bridge.</summary>
        [Test]
        public void ARoadTaggedAsABridgeByMistake_IsARoad_AndNoDeckStandsInTheSky()
        {
            Dictionary<string, string> T(string c) => new Dictionary<string, string> { ["highway"] = c, ["bridge"] = "yes" };
            List<Utm33> Line(double length) => new List<Utm33> { new Utm33(0, 0), new Utm33(length / 2, 0), new Utm33(length, 0) };
            Assert.IsFalse(OverpassSource.CanBeBridge(T("unclassified"), Line(4937)), "Tranlivegen, Dokka"); Assert.IsTrue(OverpassSource.CanBeBridge(T("unclassified"), Line(419)), "Nerlandsøybrua, the old one");
            Assert.IsTrue(OverpassSource.CanBeBridge(T("motorway"), Line(1900)), "Drammensbrua"); Assert.IsFalse(OverpassSource.CanBeBridge(T("primary"), Line(2100)));
            foreach (var b in BridgeTable.All)
            {
                int n = math.max(3, (int)(b.Length / 5)); var st = new double[n + 1]; var h = new double[n + 1]; for (int i = 0; i <= n; i++) { st[i] = b.Length * i / n; h[i] = b.RoadY((float)st[i]); }
                Assert.IsFalse(Bridges.Impossible(st, h, out double off), $"{b.Name}: {off:0} m off the line between its ends");
            }
            var five = new double[] { 0, 50, 100, 150, 200 }; var dry = new bool[5];
            Assert.IsTrue(Bridges.OverLand(five, new double[] { 10, 74, 70, 40, 12 }, dry), "Altervikvegen"); Assert.IsFalse(Bridges.OverLand(five, new double[] { 10, 2, 3, 4, 12 }, dry), "over a valley");
            Assert.IsFalse(Bridges.OverLand(five, new double[] { 10, 74, 70, 40, 12 }, new[] { false, true, false, false, false }), "it crosses water"); Assert.IsFalse(Bridges.OverLand(five, new double[] { 10, 13, 12, 12, 10 }, dry), "a hump in the terrain model");
            var s = new double[] { 0, 50, 100, 150 };
            Assert.IsTrue(Bridges.Impossible(s, new double[] { 10, 74, 74, 12 }, out _)); Assert.IsTrue(Bridges.Impossible(s, new[] { 10, double.NaN, 12, 12 }, out _)); Assert.IsFalse(Bridges.Impossible(s, new double[] { 10, 30, 30, 12 }, out _));
        }

        /// <summary>A road across the bridge under it, half width 3.5 m.</summary>
        sealed class Under : IRoadQuery
        {
            public double2 P0, Dir; public float Y;
            public bool Nearest(Utm33 p, double limit, out RoadHit hit)
            {
                var q = new double2(p.E, p.N) - P0; double along = math.dot(q, Dir), d = math.length(q - Dir * along);
                hit = new RoadHit { Distance = d, Point = P0 + Dir * along, Tangent = Dir, Half = 3.5f, RoadY = Y }; return d <= limit;
            }
            public bool Nearest(Utm33 p, double limit, RoadLayer layer, out RoadHit hit) { hit = default; return layer == RoadLayer.Ground && Nearest(p, limit, out hit); }
            public bool AnyNear(Utm33 p, double limit) => Nearest(p, limit, out _);
            public int Version => 0; public double CellSize => 64; public void PointsNear(Utm33 p, double radius, List<Utm33> output) { }
            public int BridgeSegmentCount => 0;
            public int TunnelSegmentCount => 0;
            public void TunnelSegmentsNear(Utm33 p, double radius, List<TunnelPiece> output) { }
            public void CollectCarveSegments(Bounds25833 b, Utm33 origin, List<CarveSegment> output) { }
        }

        [Test]
        public void ARoadUnderTheBridge_HasItsRoom_AtAPierAndCloseUnderTheDeck()
        {
            foreach (string name in new[] { "Gjemnessundbrua", "Helgelandsbrua", "Tromsøbrua", "Bømlabrua" })
            {
                var b = Named(name); if (b.Piers.Length == 0) continue;
                foreach (float below in new[] { 6f, 7f, 14f })   // the road's height under the deck's (nearer, the slab itself is too low: Bridges.KeepHeadroom)
                {
                    float s = b.Piers[b.Piers.Length / 2]; var at = b.At(s, out var d);
                    var road = new Under { P0 = b.Origin + (double2)at, Dir = new double2(-d.y, d.x), Y = b.RoadY(s) - below }; float ground = road.Y;
                    var parts = BridgeShapes.Build(b, Survey(b, Half), _ => ground, true, road);
                    bool In(float3 p) => road.Nearest(new Utm33(b.Origin.x + p.x, b.Origin.y + p.z), 12, out var h) && h.Distance < h.Flat - 0.05 && p.y > h.RoadY + 0.4f && p.y < h.RoadY + 4.9f;
                    foreach (var (c, h, dir) in parts.Feet)
                        for (int i = -4; i <= 4; i++) for (int j = -4; j <= 4; j++) for (float y = c.y - h.y; y <= c.y + h.y; y += 0.5f)
                            Assert.IsFalse(In(new float3(c.x + dir.x * h.x * i / 4 - dir.y * h.z * j / 4, y, c.z + dir.y * h.x * i / 4 + dir.x * h.z * j / 4)), $"{name}, {below} m under: a leg on the road");
                    int n = 0; float3 a = default, e = default;
                    foreach (var c in parts.Solid.Corners())
                    {
                        if (n % 3 == 0) a = c; else if (n % 3 == 1) e = c;
                        else for (int i = 0; i <= 20; i++) for (int j = 0; i + j <= 20; j++) Assert.IsFalse(In(a + (e - a) * (i / 20f) + (c - a) * (j / 20f)), $"{name}, {below} m under: a face over the road");
                        n++;
                    }
                }
            }
        }

        [Test]
        public void NothingInTheCarsSpace()
        {
            var bad = new List<string>();
            foreach (var b in BridgeTable.All)
                foreach (float half in new[] { math.max(4f, b.Half - 1), 7f })
                {
                    if (b.Sep > 0 && half < 7) continue;
                    var parts = BridgeShapes.Build(b, Survey(b, half), null, true);
                    bool In(float3 p)
                    {
                        float s = b.Station(b.Origin + new double2(p.x, p.z), out float off); if (s < 0 || s > b.Length) return false;
                        float y = p.y - RoadConstants.DeckTop(b.RoadY(s));
                        if (b.Sep > 0) off = math.abs(off - b.Sep / 2) + (half - 5.2f);
                        return off < half - 0.15f && y > 0.2f && y < 4.9f;
                    }
                    bool hit = false;
                    foreach (var list in new[] { parts.Main, parts.Web }) foreach (var r in list) { int n = (int)math.ceil(math.distance(r.A, r.B)); for (int i = 0; i <= n && !hit; i++) hit = In(math.lerp(r.A, r.B, (float)i / math.max(1, n))); }
                    if (hit) { bad.Add(b.Name + " bar"); hit = false; }
                    foreach (var (c, h, dir) in parts.Feet)
                        for (int i = -4; i <= 4 && !hit; i++) for (int j = -4; j <= 4 && !hit; j++) for (int k = -6; k <= 6 && !hit; k++)
                        { var q = c.xz + dir * (h.x * i / 4) + new float2(-dir.y, dir.x) * (h.z * j / 4); hit = In(new float3(q.x, c.y + h.y * k / 6, q.y)); }
                    if (hit) bad.Add(b.Name + " leg");
                    foreach (var t in parts.Solid.Corners()) if (In(t)) { bad.Add(b.Name + " solid"); break; }
                }
            Assert.IsEmpty(bad, string.Join(", ", bad));
        }

        /// <summary>The faces look outward (their light depends on it): at the girder's edges, under it, and round the legs.</summary>
        [Test]
        public void Faces_LookOutward()
        {
            foreach (var name in new[] { "Storseisundbrua", "Skodjebrua", "Hardangerbrua" })
            {
                var b = Named(name); var c = new List<float3>(BridgeShapes.Build(b, Survey(b, Half), null, true).Solid.Corners()); int inward = 0, seen = 0;
                for (int i = 0; i + 2 < c.Count; i += 3)
                {
                    var n = math.normalizesafe(math.cross(c[i + 1] - c[i], c[i + 2] - c[i])); var m = (c[i] + c[i + 1] + c[i + 2]) / 3;
                    float s = b.Station(b.Origin + new double2(m.x, m.z), out _); if (s < 1 || s > b.Length - 1) continue;
                    var p = b.At(s, out var d); float off = math.dot(m.xz - p, new float2(-d.y, d.x)), side = math.dot(n.xz, new float2(-d.y, d.x)), y = m.y - RoadConstants.DeckTop(b.RoadY(s));
                    if (y > -0.4f || y < -8 || math.abs(off) < 2.2f) continue;
                    if (math.abs(side) > 0.9f && y > -1) { seen++; if (side * off < 0) inward++; }
                }
                Assert.Greater(seen, 10, name); Assert.AreEqual(0, inward, name);
            }
        }

        [Test]
        public void FarShape_IsLight_AndAsTallAsTheNearOne()
        {
            foreach (var b in BridgeTable.All)
            {
                var far = BridgeShapes.Build(b, Survey(b, Half), null, false); var near = BridgeShapes.Build(b, Survey(b, Half), null, true);
                int tf = far.Solid.Vertices / 3 + 2 * (far.Main.Count + far.Web.Count), tn = near.Solid.Vertices / 3 + 2 * (near.Main.Count + near.Web.Count);
                Assert.Less(tf, 1300, b.Name + ": far"); Assert.Less(tn, 7000, b.Name + ": near");
                float Top(BridgeParts p) { float y = -99; foreach (var c in p.Solid.Corners()) y = math.max(y, c.y); foreach (var m in p.Main) y = math.max(y, math.max(m.A.y, m.B.y)); return y; }
                Assert.AreEqual(Top(near), Top(far), 0.6f, b.Name);
            }
        }
    }
}

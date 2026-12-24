using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Actors;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// What NVDB registers of a road tunnel (67 Tunnelløp) on the OSM tube ways (Geo/TubeTags; owner 2026-12-23: "Does veivesenet have tunnel
    /// info? Is this used in getting things right?", "For tunnels do 1 2 and 3"): the name and length shown on entering, the inside's width and shape, and
    /// where the tube begins.
    /// </summary>
    public class TubeDataTests
    {
        const double RoadE = 1100, RidgeN = 1000;

        /// <summary>A 100 m high east–west ridge on a plain at 50 m (TunnelTests).</summary>
        static float Ridge(Utm33 p) { double x = (p.N - RidgeN) / 120; return (float)(50 + 100 * math.exp(-x * x)); }

        static RoadWay Way(long id, double n0, double n1, string tunnel = null, string highway = "secondary", double e = RoadE)
        {
            var w = new RoadWay { Id = id };
            w.Tags["highway"] = highway;
            if (tunnel != null) { w.Tags["tunnel"] = tunnel; w.Tags["layer"] = "-1"; }
            for (double n = n0; n < n1 - 1e-6; n += 10) w.Nodes.Add(new Utm33(e, n));
            w.Nodes.Add(new Utm33(e, n1));
            return w;
        }

        static NvdbTubeRun Run(long id, string name, float length, double n0, double n1, double e = RoadE, long tunnel = 9)
            => new NvdbTubeRun { Id = id, Tunnel = tunnel, Name = name, Length = length, Points = new List<double3> { new double3(e, n0, 50), new double3(e, n1, 50) } };

        /// <summary>One coarse tile over <paramref name="ground"/> with the answer's roads on it, as GameController builds it (CPU path).</summary>
        static (TileWorld world, RoadGraph graph, List<RoadPolyline> lines, TileKey key) Build(RoadGraphData data, Func<Utm33, float> ground, List<RoadSurfaceLine> surfaces = null, Features features = null)
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            var world = new TileWorld(null, null); var graph = new RoadGraph(); world.Roads = graph;
            var focus = new Utm33(RoadE, RidgeN);
            world.Scheduler.Update(focus, double2.zero, null);
            var key = TileKey.At(TileKind.Coarse, focus);
            const int N = TileScheduler.Samples;
            var dtm = new NativeArray<float>(N * N, Allocator.Temp);
            for (int row = 0; row < N; row++) for (int col = 0; col < N; col++) dtm[row * N + col] = ground(new Utm33(key.Origin.E + col * key.CellM, key.Origin.N + row * key.CellM));
            world.OnTileData(key, dtm, null, features, 60.0);
            dtm.Dispose();
            var lines = graph.SetTile(key, data, ground, surfaces);
            world.RecarveWithin(key.Bounds);
            return (world, graph, lines, key);
        }

        [TestCase("Lærdalstunnelen hovedløp", "Lærdalstunnelen")]
        [TestCase("Hundvågtunnelen pårampe mot Stavanger", "Hundvågtunnelen")]
        [TestCase("Hundvågtunnelen på rampe mot Røldal", "Hundvågtunnelen")]
        [TestCase("Eikåstunnelen løp mot Ålesund/Knarvik", "Eikåstunnelen")]
        [TestCase("Bragernestunnelen (Rundkjøring - Brakerøya)", "Bragernestunnelen")]
        [TestCase("Skjoldnestunnelen_løp_mot_nord", "Skjoldnestunnelen")]
        [TestCase("E6 Hofstadtunnelen sørgående", "Hofstadtunnelen")]
        [TestCase("Vesttunnelen Inforama-arm mot E18 Drammen", "Vesttunnelen")]
        [TestCase("Kvenflogtunnelen/Goarnnabàvtetunælla (Lulesamisk)", "Kvenflogtunnelen")]
        [TestCase("Opera Svartdal løp til Ekebergtunnelen", "Opera Svartdal")]
        [TestCase("Baneheia, Påkjøring fra Eg mot Oslo", "Baneheia")]
        [TestCase("Blåkollen tunnel rampe fra Oslo", "Blåkollen tunnel")]
        [TestCase("Breimsfjelltunnelen 2 hovedløp", "Breimsfjelltunnelen 2")]
        [TestCase("Kveldsfesteskredotunnelen Velure overbygg", "Kveldsfesteskredotunnelen")]
        [TestCase("Bjørnerød viltlokk nordgående", "Bjørnerød viltlokk")]
        [TestCase("Storeng - Njirran", "Storeng - Njirran")]
        [TestCase("Vallavik", "Vallavik")]
        [TestCase("Å", "Å")]
        [TestCase("Rampe mot Skjelsvik", null)]
        [TestCase("E39 Vestgående", null)]
        [TestCase("  ", null)]
        [TestCase(null, null)]
        public void ATubesRegisteredName_GivesTheTunnelsOwn(string registered, string own) => Assert.AreEqual(own, TubeTags.CleanName(registered));

        [Test]
        public void TheSignShowsNameAndLength_KilometresFromOneUp()
        {
            Assert.AreEqual("LÆRDALSTUNNELEN 24.5 KM", TubeTags.Sign("Lærdalstunnelen|24509"));
            Assert.AreEqual("FRETHEIMTUNNELEN 650 M", TubeTags.Sign("Fretheimtunnelen|648"));
            Assert.AreEqual("X 1.0 KM", TubeTags.Sign("X|996"), "never 1000 M");
            Assert.IsNull(TubeTags.Sign(null));
        }

        [Test]
        public void ALengthThatCannotBe_IsTakenFromTheLine()
        {
            var line = new List<List<double3>> { new List<double3> { new double3(0, 0, 0), new double3(2846, 0, 0) } };
            Assert.AreEqual(2846f, TubeTags.LengthOf(2.9, line), 0.1f, "Fåbergtunnelen: 2.9 (km)");
            Assert.AreEqual(2846f, TubeTags.LengthOf(0, line), 0.1f, "none registered");
            Assert.AreEqual(2700f, TubeTags.LengthOf(2700, line), 0.1f);
        }

        [Test]
        public void OnlyTheTubeAlongTheRunIsNamed_TheRampWithTheWholeTunnelsLength_AnUnderpassIsNot()
        {
            var d = new RoadGraphData();
            var main = Way(1, 700, 1300, "yes"); var ramp = Way(2, 900, 1050, "yes", "motorway_link", RoadE + 30); var under = Way(3, 0, 60, "yes");
            main.Tags["name"] = "Ringvegen";
            var open = Way(4, 1300, 1500); var other = Way(5, 700, 1300, "yes", e: RoadE + 12);
            d.Ways.AddRange(new[] { main, ramp, under, open, other });
            d.TubeRuns.Add(Run(1, "Storetunnelen hovedløp", 610, 695, 1305));
            d.TubeRuns.Add(Run(2, "Storetunnelen avrampe mot Vik", 160, 895, 1055, RoadE + 30));
            d.TubeRuns.Add(Run(3, "Lilleundergangen", 60, 0, 60, tunnel: 10));
            TubeTags.Apply(d);
            Assert.AreEqual("Storetunnelen|610", main.Tag(TubeTags.NameTag));
            Assert.AreEqual("Storetunnelen|610", ramp.Tag(TubeTags.NameTag), "the ramp tells the tunnel's length");
            foreach (var r in d.TubeRuns) r.Name = r.Name.Replace("tunnelen", "");
            ramp.Tags["name"] = "Ringvegtunnelen / Storetunnelen";
            TubeTags.Apply(d);
            Assert.AreEqual("Store|610", main.Tag(TubeTags.NameTag), "the road's own name is not the tunnel's");
            Assert.AreEqual("Storetunnelen|610", ramp.Tag(TubeTags.NameTag), "NVDB has only the place, the map the tunnel's name");
            Assert.IsNull(under.Tag(TubeTags.NameTag), "60 m: an underpass");
            Assert.IsNull(open.Tag(TubeTags.NameTag), "no tunnel");
            Assert.IsNull(other.Tag(TubeTags.NameTag), "a tube 12 m beside it is another one");
        }

        [Test]
        public void InTheTubeTheNameIsFound_NotOnTheMountainOverIt_NorOnTheRoadOutside()
        {
            var d = new RoadGraphData();
            d.Ways.AddRange(new[] { Way(1, 400, 760), Way(2, 760, 1240, "yes"), Way(3, 1240, 1600) });
            d.TubeRuns.Add(Run(1, "Rygghogtunnelen hovedløp", 480, 760, 1240));
            TubeTags.Apply(d);
            var (world, graph, _, _) = Build(RoadStubs.Prune(d, new Bounds25833(0, 0, 6000, 6000)), Ridge);
            try
            {
                string Named(double n, float y)
                {
                    world.ReferenceY = y;
                    bool inside = world.TunnelWayAt(new float2((float)RoadE, (float)n), out long way);
                    world.ReferenceY = float.NaN;
                    return inside ? TubeTags.Sign(graph.TagOf(way, TubeTags.NameTag)) : null;
                }
                Assert.AreEqual("RYGGHOGTUNNELEN 480 M", Named(1000, 52));
                Assert.IsNull(Named(1000, 150), "on the ridge over it");
                Assert.IsNull(Named(700, 51), "on the road before it");
            }
            finally { world.Dispose(); }
        }

        [Test]
        public void ATunnelIsNamedOncePerEntry_AndTheNextOneAtOnce()
        {
            var e = new EntryNames(4, sharp: 1);
            e.Step(0f, "A 1.2 KM", "OSLO", null, null);
            Assert.AreEqual("A 1.2 KM", e.Next(0f), "the tunnel before the town");
            Assert.AreEqual("OSLO", e.Next(EntryNames.ShowSeconds));
            e.Step(20f, "A 1.2 KM", "OSLO", null, null);
            Assert.IsNull(e.Next(20f), "still inside");
            e.Step(20f, null, "OSLO", null, null);
            e.Step(20f, "A 1.2 KM", "OSLO", null, null);
            Assert.IsNull(e.Next(30f), "a gap in the roof is no new entry");
            e.Step(20f, "B 300 M", "OSLO", null, null);
            Assert.AreEqual("B 300 M", e.Next(40f), "straight into another tunnel: at once, no 100 m to settle");
        }

        // ---- Size and shape ---------------------------------------------------------------------------------------------------

        static TubeShape Shape(RoadWay w, ref float paved) => TubeTags.ShapeOf(w.Tags, ref paved);

        [Test]
        public void TheRegisteredProfileIsTheTubesWidth_AndTheRoadGivesWay()
        {
            float paved = 7f;
            var t = TubeShape.Round(ref paved, 8.5f, 0f);
            Assert.AreEqual(4.25f, t.Half, 1e-4f); Assert.AreEqual(7f, paved); Assert.IsFalse(t.Box);
            paved = 9f;
            t = TubeShape.Round(ref paved, 8.5f, 0f);
            Assert.AreEqual(4.25f, t.Half, 1e-4f); Assert.AreEqual(7.7f, paved, 1e-4f, "drawn as wide as the tube lets it");
            Assert.AreEqual(3.2f, paved / 2 - RoadConstants.EdgeInset(paved / 2), 0.05f, "a T8,5's lanes are 3.2 m, a metre from the wall (N500)");
            paved = 12f;
            t = TubeShape.Round(ref paved, 8.5f, 0f);
            Assert.AreEqual(12f, paved); Assert.AreEqual(6.6f, t.Half, 1e-4f, "the profile is the smallest cross-section: a third lane has a wider tube");
            paved = 5f;
            Assert.AreEqual(new TubeShape(0f, 4.9f), TubeShape.Round(ref paved, 15.5f, 4.9f), "a ramp in the hall round its main tube: by its road");
            Assert.AreEqual(RoadConstants.TunnelHalf(3.5f), RoadConstants.TunnelHalf(3.5f, default), "not registered: by the road, as before");
            Assert.AreEqual(4.2f + 0.45f * 4.25f, RoadConstants.TunnelCrown(3.5f, new TubeShape(4.25f, 0)), 1e-3f);
            Assert.AreEqual(4.9f, RoadConstants.TunnelRoofAt(4f, 3.5f, new TubeShape(4.25f, 4.9f)), 1e-3f, "a box's roof is flat to the wall");
        }

        [Test]
        public void ARunsShape_ProfileNumber_Rectangle_AndLid()
        {
            static (float, float) S(string profile, string type = "Berg", float w = 0, float h = 0) => TubeTags.ShapeOf(new NvdbTubeRun { Profile = profile, Type = type, BoxWidth = w, BoxHeight = h });
            Assert.AreEqual((8.5f, 0f), S("T8,5"));
            Assert.AreEqual((14f, 0f), S("T14", w: 9.5f), "3897 is a rectangle's width only");
            Assert.AreEqual((0f, 0f), S(null));
            Assert.AreEqual((10f, 5f), S("Rektangulært tverrsnitt", w: 10f, h: 5f));
            Assert.AreEqual((0f, TubeTags.BoxRoof), S("Rektangulært tverrsnitt", h: 3.3f), "no width registered, a height no lorry gets under");
            Assert.AreEqual((9.5f, TubeTags.BoxRoof), S("T9,5", "Lokk"));
            Assert.AreEqual((0f, TubeTags.BoxRoof), S(null, "Senketunnel"));
        }

        [Test]
        public void TubesNobodyRegistered_ShortOnesAreBoxes_LongOnesAsBefore_AndTwoHalvesOfOneTubeKeepTheirOwnWidth()
        {
            var d = new RoadGraphData();
            var under = Way(1, 0, 30, "yes"); var a = Way(2, 100, 140, "yes"); var b = Way(3, 140, 180, "yes"); var gallery = Way(6, 300, 330, "avalanche_protector");
            var east = Way(4, 700, 1000, "yes", e: RoadE - 2); var west = Way(5, 700, 1000, "yes", e: RoadE + 2);
            west.Nodes.Reverse(); east.Tags["oneway"] = west.Tags["oneway"] = "yes";
            d.Ways.AddRange(new[] { under, a, b, gallery, east, west });
            var run = Run(1, "Todeltunnelen", 300, 700, 1000); run.Profile = "T8"; run.Type = "Berg";
            d.TubeRuns.Add(run);
            TubeTags.Apply(d);
            Assert.AreEqual("0;4.9", under.Tag(TubeTags.ShapeTag), "an underpass");
            Assert.IsNull(a.Tag(TubeTags.ShapeTag), "80 m in two ways"); Assert.IsNull(b.Tag(TubeTags.ShapeTag));
            Assert.IsNull(gallery.Tag(TubeTags.ShapeTag));
            Assert.IsNull(east.Tag(TubeTags.ShapeTag), "each half beside the tube's centre"); Assert.IsNull(west.Tag(TubeTags.ShapeTag));
            Assert.AreEqual("Todeltunnelen|300", east.Tag(TubeTags.NameTag));
        }

        /// <summary>The ridge's tube with profile <paramref name="profile"/> round a road tagged <paramref name="width"/> m, the same road outside.</summary>
        static (TileWorld world, RoadGraph graph, List<RoadPolyline> lines, TileKey key) RidgeTube(string profile, string type, string width)
        {
            var d = new RoadGraphData();
            d.Ways.AddRange(new[] { Way(1, 400, 760), Way(2, 760, 1240, "yes"), Way(3, 1240, 1600) });
            foreach (var w in d.Ways) w.Tags["width"] = width;
            var run = Run(1, "Rygghogtunnelen", 480, 760, 1240); run.Profile = profile; run.Type = type;
            d.TubeRuns.Add(run);
            TubeTags.Apply(d);
            return Build(d, Ridge);
        }

        /// <summary>Owner 2026-12-24 (Vålerenga, 59.90122, 10.78373): a car in a tunnel was stopped dead by the footprint of a house on the hill over it, and its camera
        /// pulled into the car. On the ground the house still pushes.</summary>
        [Test]
        public void AHouseOnTheHill_DoesNotStopTheCarInTheTunnelUnderIt()
        {
            var house = new Building { Id = 7 }; house.Tags["building"] = "house";
            foreach (var (e, n) in new[] { (-6.0, -5.0), (6.0, -5.0), (6.0, 5.0), (-6.0, 5.0) }) house.Polygon.Add(new Utm33(RoadE + e, RidgeN + n));
            var d = new RoadGraphData(); d.Ways.AddRange(new[] { Way(1, 400, 760), Way(2, 760, 1240, "yes"), Way(3, 1240, 1600) });
            var (world, _, _, _) = Build(d, Ridge, null, new Features { Buildings = new List<Building> { house } });
            try
            {
                var at = new float2((float)RoadE, (float)RidgeN); var car = new Vector3(at.x, 0, at.y); Assert.IsTrue(world.TunnelAt(at, out var tube));
                world.ReferenceY = Ridge(new Utm33(RoadE, RidgeN)) + 0.5f;
                Assert.IsTrue(world.FootprintPush(at, 0f, 2f, 0.9f, 0.5f, out _), "a car on the hill, in the house");
                world.ReferenceY = float.NaN;
                Assert.IsTrue(world.FootprintPush(at, 0f, 2f, 0.9f, 0.5f, out _), "no level known (a car being placed): the house counts");
                // On a street over the tunnel, 12 m north of the house's middle: the camera behind the car stays out of the house (its wall is 5 m from the middle).
                float street = Ridge(new Utm33(RoadE, RidgeN + 12)); world.ReferenceY = street;
                var kept = world.ClearView(new Vector3(at.x, street + 1.2f, at.y + 12), new Vector3(at.x, street + 2f, at.y + 2));
                Assert.Greater(kept.z, at.y + 4.9f, "the camera of a car on the street over the tunnel is not in the house");
                world.ReferenceY = tube.Floor + 0.2f; car.y = tube.Floor;
                Assert.IsFalse(world.FootprintPush(at, 0f, 2f, 0.9f, 0.5f, out var push), $"in the tunnel under it: pushed {push}");
                Vector3 eye = car + new Vector3(0, 3f, -7f);
                Assert.AreEqual(eye, world.ClearView(car + Vector3.up * 1.2f, eye), "the camera stays behind the car");
            }
            finally { world.Dispose(); }
        }

        [TestCase("T8,5", "Berg", "10", 5.6f, Description = "a road more than a metre wider than the profile: the tube follows it")]
        [TestCase("T8,5", "Berg", "9", 4.25f)]
        [TestCase("T5", "Berg", "5.5", 2.5f)]
        [TestCase("T9,5", "Lokk", "7", 4.75f)]
        public void WallsStandWhereTheCarHitsThem_NoneOnTheRoad_TheRoadNeverWiderThanTheTube(string profile, string type, string width, float wall)
        {
            var (world, graph, lines, key) = RidgeTube(profile, type, width);
            Mesh draw = null, solid = null, ribbon = null;
            try
            {
                draw = TunnelMesh.Build(lines, key.Origin, p => world.BaseHeightAt(p), out solid);
                ribbon = RibbonMesh.Build(lines, key.Origin);
                Assert.IsTrue(world.TunnelAt(new float2((float)RoadE, 1000), out var spot));
                Assert.AreEqual(wall, spot.Half, 1e-3f);
                Assert.IsTrue(graph.Nearest(new Utm33(RoadE, 1000), 3, RoadLayer.Tunnel, out var mid));
                Assert.LessOrEqual(mid.Half + TubeShape.Edge, wall + 1e-3f, "room between the carriageway and the wall");
                double p0 = double.MaxValue, p1 = 0;   // the drawn portals (RoadNetwork.PortalAt may move them in)
                foreach (var l in lines) foreach (var q in l.Samples) if (q.Portal) { p0 = math.min(p0, q.P.y); p1 = math.max(p1, q.P.y); }
                float x0 = (float)(RoadE - key.Origin.E), n0 = (float)(p0 - key.Origin.N), n1 = (float)(p1 - key.Origin.N);
                // Drawn and solid walls: nothing nearer the centre line than the wall face, up to a car's roof, in the tube and by its mouths.
                float drawn = float.MaxValue, hard = float.MaxValue;
                foreach (var v in draw.vertices)
                    if (v.y > spot.Floor + 0.3f && v.y < spot.Floor + 3f) drawn = math.min(drawn, math.abs(v.x - x0));
                foreach (var v in solid.vertices) hard = math.min(hard, math.abs(v.x - x0));
                Assert.AreEqual(wall, hard, 0.01f, "the car hits the wall that is drawn");
                foreach (var v in draw.vertices) if (math.abs(math.abs(v.x - x0) - wall) < 0.01f) { drawn = math.min(drawn, wall); break; }
                Assert.AreEqual(wall, drawn, 0.01f);
                // The ribbon: inside the tube it ends behind the wall's face, and outside never over the portal's collar and frame.
                float inTube = 0, byPortal = 0, open = 0;
                foreach (var v in ribbon.vertices)
                {
                    float lat = math.abs(v.x - x0);
                    if (v.z > n0 + 0.5f && v.z < n1 - 0.5f) inTube = math.max(inTube, lat);
                    else if (v.z > n0 - TunnelMesh.CollarLength && v.z < n0 || v.z > n1 && v.z < n1 + TunnelMesh.CollarLength) byPortal = math.max(byPortal, lat);
                    else if (v.z < n0 - 60) open = math.max(open, lat);
                }
                // (owner 2026-12-24: asphalt all the way to the walls) It ends hidden in the rock behind the face, never as high as the car, and never short of the wall.
                Assert.LessOrEqual(inTube, wall + 5f * RoadGraph.WallFlare + 0.06f); Assert.LessOrEqual(byPortal, wall + 5f * RoadGraph.WallFlare + 0.06f);
                Assert.GreaterOrEqual(inTube, wall - 0.001f, "asphalt to the wall");
                foreach (var v in ribbon.vertices)
                    if (v.z > n0 + 0.5f && v.z < n1 - 0.5f && math.abs(v.x - x0) > wall) Assert.Less(v.y, spot.Floor + 0.3f, "nothing of the road stands up behind the wall");
                Assert.Greater(open, float.Parse(width, System.Globalization.CultureInfo.InvariantCulture) / 2 + 0.7f, "the road outside keeps its width and shoulder");
                // A car (0.95 m to a side) along the carriageway's edges, 30 m out to 30 m in: on the road's own surface, no step, no wall.
                foreach (int side in new[] { -1, 1 })
                {
                    float last = float.NaN;
                    for (float n = (float)p0 - 30.2f; n <= p0 + 30; n += 0.5f)
                    {
                        Assert.IsTrue(graph.Nearest(new Utm33(RoadE, n), 3, out var road));
                        float lat = road.Half - 0.95f;
                        Assert.Less(lat + 0.95f, wall + (n > p0 - TunnelMesh.CollarLength ? 0f : 99f), $"the wall at N {n}");
                        world.ReferenceY = road.RoadY + 0.5f;
                        var xz = new float2((float)RoadE + side * lat, n);
                        float y = world.HeightAt(xz);
                        Assert.IsTrue(world.CarMayDrive(xz), $"N {n}");
                        world.ReferenceY = float.NaN;
                        if (!float.IsNaN(last)) Assert.AreEqual(last, y, 0.08f, $"no step at N {n}");
                        last = y;
                    }
                }
            }
            finally { world.Dispose(); foreach (var m in new[] { draw, solid, ribbon }) if (m != null) UnityEngine.Object.DestroyImmediate(m); }
        }

        [Test]
        public void WhereTheRoadIsWiderThanTheProfile_TheWallsOpenAndCloseGently()
        {
            // A 40 m lay-by (NVDB 838: 12 m) in a T8,5 whose road is 7 m.
            var d = new RoadGraphData();
            d.Ways.AddRange(new[] { Way(1, 400, 760), Way(2, 760, 1240, "yes"), Way(3, 1240, 1600) });
            var run = Run(1, "Rygghogtunnelen", 480, 760, 1240); run.Profile = "T8,5"; run.Type = "Berg";
            d.TubeRuns.Add(run);
            TubeTags.Apply(d);
            RoadSurfaceLine Wide(double n0, double n1, float w) => new RoadSurfaceLine { Width = w, WidthType = 838, BothWays = true, Points = new List<Utm33> { new Utm33(RoadE, n0), new Utm33(RoadE, n1) } };
            var (world, _, lines, _) = Build(d, Ridge, new List<RoadSurfaceLine> { Wide(400, 980, 7), Wide(980, 1020, 12), Wide(1020, 1600, 7) });
            world.Dispose();
            var half = new SortedDictionary<double, LaneSpec>();
            foreach (var l in lines) if (l.Id == 2) foreach (var q in l.Samples) if (q.Tunnel && (!half.TryGetValue(q.P.y, out var had) || l.Lanes.Tube.Half > had.Tube.Half)) half[q.P.y] = l.Lanes;
            float widest = 0, last = 0;
            foreach (var kv in half)
            {
                widest = math.max(widest, kv.Value.Tube.Half);
                Assert.LessOrEqual(kv.Value.Half + TubeShape.Edge, kv.Value.Tube.Half + 0.01f, $"room beside the road at N {kv.Key}");
                if (last > 0) Assert.LessOrEqual(math.abs(kv.Value.Tube.Half - last), 0.51f, $"no wall's end in the lane at N {kv.Key}");
                last = kv.Value.Tube.Half;
            }
            Assert.Greater(widest, 5f, "the lay-by has room");
            Assert.AreEqual(4.25f, last, 1e-3f, "a T8,5 again at the end");
        }

        [Test]
        public void ALidIsABox_FlatRoof_ToTheWalls()
        {
            var (world, _, lines, key) = RidgeTube("Rektangulært tverrsnitt", "Lokk", "7");
            Mesh draw = null, solid = null;
            try
            {
                Assert.IsTrue(world.TunnelAt(new float2((float)RoadE + 3, 1000), out var spot));
                Assert.AreEqual(TubeTags.BoxRoof, spot.Roof - (spot.Crown - TubeTags.BoxRoof), 1e-3f, "as high at the wall as in the middle");
                draw = TunnelMesh.Build(lines, key.Origin, p => world.BaseHeightAt(p), out solid);
                float x0 = (float)(RoadE - key.Origin.E), z0 = (float)(1000 - key.Origin.N), inside = float.MaxValue;
                foreach (var v in draw.vertices)
                    if (math.abs(v.z - z0) < 40 && math.abs(v.x - x0) < spot.Half - 0.1f && v.y > spot.Floor + 1) inside = math.min(inside, v.y - (spot.Crown - TubeTags.BoxRoof));
                Assert.Greater(inside, TubeTags.BoxRoof - 0.2f, "nothing hangs under the flat roof but the lamps");
            }
            finally { world.Dispose(); foreach (var m in new[] { draw, solid }) if (m != null) UnityEngine.Object.DestroyImmediate(m); }
        }

        [Test]
        public void ALidsMouthsStayAtItsEnds_ThoughItsRoofIsLow()
        {
            // 11 m of ground over the road: two box heights, but not two of an arch (Skjæringen Mariero, Stavanger: 43 and 53 m of a 130 m lid lay open).
            static float Rise(Utm33 p) => 50 + 11 * math.saturate((float)(p.N - 760) / 40f) * math.saturate((float)(1240 - p.N) / 40f);
            var d = new RoadGraphData();
            d.Ways.AddRange(new[] { Way(1, 400, 760), Way(2, 760, 1240, "yes"), Way(3, 1240, 1600) });
            var run = Run(1, "Rygghoglokket", 480, 760, 1240); run.Profile = "Rektangulært tverrsnitt"; run.Type = "Lokk";
            d.TubeRuns.Add(run);
            TubeTags.Apply(d);
            var (world, _, lines, _) = Build(d, Rise);
            world.Dispose();
            double p0 = double.MaxValue, p1 = 0;
            foreach (var l in lines) foreach (var q in l.Samples) if (q.Portal) { p0 = math.min(p0, q.P.y); p1 = math.max(p1, q.P.y); }
            Assert.AreEqual(760, p0, 0.1); Assert.AreEqual(1240, p1, 0.1);
        }

        [Test]
        public void AnUnderpassUnderARoad_IsAFlatBoxUnderItsSurface()
        {
            // A 20 m underpass through a 7 m high embankment that carries a road over it (Nygård, E18, in small).
            static float Bank(Utm33 p) => 50 + 7 * math.saturate((float)(14 - math.abs(p.N - RidgeN)) / 7f);
            var d = new RoadGraphData();
            d.Ways.AddRange(new[] { Way(1, 700, 990, highway: "service"), Way(2, 990, 1010, "yes", "service"), Way(3, 1010, 1300, highway: "service") });
            var over = new RoadWay { Id = 4 }; over.Tags["highway"] = "trunk";
            for (int e = 800; e <= 1400; e += 10) over.Nodes.Add(new Utm33(e, RidgeN));
            d.Ways.Add(over);
            TubeTags.Apply(d);
            var (world, graph, lines, key) = Build(d, Bank);
            Mesh draw = null, solid = null;
            try
            {
                Assert.IsTrue(graph.Nearest(new Utm33(RoadE, RidgeN), 5, RoadLayer.Tunnel, out var tube));
                Assert.IsTrue(tube.Tube.Box);
                Assert.IsTrue(graph.Nearest(new Utm33(RoadE + 20, RidgeN), 5, RoadLayer.Ground, out var road) && road.Id == 4);
                Assert.IsTrue(graph.Nearest(new Utm33(RoadE, RidgeN), 5, RoadLayer.Ground, out var above) && above.Id == 4);
                Assert.GreaterOrEqual(above.RoadY - tube.RoadY, TubeTags.BoxRoof + Tunnels.UnderpassRoof - 0.05f, "the slab and the road's surface over the box");
                draw = TunnelMesh.Build(lines, key.Origin, p => world.BaseHeightAt(p), out solid);
                // Over the road's own band nothing of the box, drawn or solid, comes through its surface.
                float z0 = (float)(RidgeN - key.Origin.N), band = RoadConstants.FlatHalf(above.Half);
                foreach (var m in new[] { draw, solid })
                    foreach (var v in m.vertices)
                        if (math.abs(v.z - z0) <= band) Assert.Less(v.y, above.RoadY, "under the road it carries");
            }
            finally { world.Dispose(); foreach (var m in new[] { draw, solid }) if (m != null) UnityEngine.Object.DestroyImmediate(m); }
        }

        /// <summary>A run of a flat-roofed tube through the points (x, height, z), deep in the mountain, its walls <paramref name="half"/> m out.</summary>
        static RoadPolyline BoxRun(long id, float half, params double3[] at)
        {
            var l = new List<RoadSample>(); double s = 0;
            for (int i = 0; i < at.Length; i++) { if (i > 0) s += math.distance(at[i].xz, at[i - 1].xz); l.Add(new RoadSample { P = at[i].xz, RoadY = (float)at[i].y, S = (float)s, Tunnel = true, Depth = 300 }); }
            return new RoadPolyline { Id = id, Kind = "secondary", Paved = true, Lanes = new LaneSpec(half - 0.4f, 1, new TubeShape(half, TubeTags.BoxRoof)), Samples = l, Length = (float)s };
        }

        /// <summary>How far a ray goes to a tube's drawn inside, infinity through a hole.</summary>
        static float Hit(Mesh mesh, float3 o, float3 dir)
        {
            var v = mesh.vertices; var t = mesh.triangles; float best = float.PositiveInfinity;
            for (int i = 0; i < t.Length; i += 3)
            {
                float3 a = v[t[i]], e1 = (float3)v[t[i + 1]] - a, e2 = (float3)v[t[i + 2]] - a, h = math.cross(dir, e2), q = math.cross(o - a, e1);
                float det = math.dot(e1, h); if (math.abs(det) < 1e-9f) continue;
                float u = math.dot(o - a, h) / det, w = math.dot(dir, q) / det, d = math.dot(e2, q) / det;
                if (u >= 0 && w >= 0 && u + w <= 1 && d > 0) best = math.min(best, d);
            }
            return best;
        }

        [Test]
        public void WhereATubesWidthSteps_InABend_NoCrackOpensBetweenTheRuns()
        {
            // Bjørvika 2026-12-23: a run each 5 m, each run's end square to its own last metres; on the outside of the bend the sky showed between them.
            static double3 On(double deg) => new double3(500 - 60 * math.cos(math.radians(deg)), 0, 500 + 60 * math.sin(math.radians(deg)));
            var lines = new List<RoadPolyline> { BoxRun(1, 4f, On(0), On(5), On(10)), BoxRun(1, 4.25f, On(10), On(15)), BoxRun(1, 4.5f, On(15), On(20), On(25)) };
            Mesh draw = null, solid = null;
            try
            {
                draw = TunnelMesh.Build(lines, new Utm33(0, 0), _ => 200, out solid);
                foreach (double deg in new[] { 10.0, 15.0 })
                    for (int mm = -100; mm <= 100; mm += 10)
                    {
                        double3 c = On(deg + math.degrees(mm / 1000.0 / 60)), outward = math.normalize(On(deg) - new double3(500, 0, 500));
                        var o = (float3)c + new float3(0, 2.5f, 0);
                        foreach (int side in new[] { -1, 1 })
                        {
                            Assert.Less(Hit(draw, o, (float3)outward * side), 5f, $"a wall {mm} mm from the joint at {deg} degrees, side {side}");
                            Assert.Less(Hit(draw, o, math.normalize((float3)outward * side + new float3(0, 0.6f, 0))), 6f, $"a roof {mm} mm from the joint at {deg} degrees, side {side}");
                        }
                    }
            }
            finally { foreach (var m in new[] { draw, solid }) if (m != null) UnityEngine.Object.DestroyImmediate(m); }
        }

        [TestCase(6f, Description = "the lower roof (4.9 m) is under the upper floor, not in the upper room")]
        [TestCase(4.5f, Description = "the lower roof would stand in the upper lane: it goes down under it")]
        public void ARoofUnderTheNextTubesRoad_IsThere_AndNotOnThatRoad(float higher)
        {
            RoadPolyline Straight(long id, double x, double y) => BoxRun(id, 5f, new double3(x, y, 400), new double3(x, y, 450), new double3(x, y, 500));
            var lines = new List<RoadPolyline> { Straight(1, 500, 0), Straight(2, 505, higher) };
            Mesh draw = null, solid = null;
            try
            {
                draw = TunnelMesh.Build(lines, new Utm33(0, 0), _ => 200, out solid);
                float up = higher + RoadConstants.RoadLift;
                for (float x = 495.5f; x <= 504.5f; x += 1f)
                {
                    float roof = 1 + Hit(draw, new float3(x, 1, 430.3f), new float3(0, 1, 0));
                    Assert.That(roof, Is.InRange(math.min(TubeTags.BoxRoof, up) - 0.2f, TubeTags.BoxRoof + 0.01f), $"the lower tube's roof at x {x}");
                    if (x > 500) Assert.Less(roof, up, $"under the upper road at x {x}");
                }
                for (float x = 501f; x <= 509f; x += 1f)
                    Assert.AreEqual(1, Hit(draw, new float3(x, up + 1, 430.3f), new float3(0, -1, 0)), 0.1f, $"nothing on the upper road at x {x}");
                foreach (var v in solid.vertices) if (v.x > 500.7f && v.x < 509.3f && v.y > up) Assert.Fail($"a wall on the upper road at {v}");
            }
            finally { foreach (var m in new[] { draw, solid }) if (m != null) UnityEngine.Object.DestroyImmediate(m); }
        }

        // ---- The mouth in the right place ---------------------------------------------------------------------------------------

        static NvdbTubeRun Surveyed(double n0, double n1, double portal0, float built = 0)
        {
            var r = Run(1, "Rygghogtunnelen", (float)(n1 - n0), n0, n1);
            r.Portals.Add((new List<double3> { new double3(RoadE, portal0, 50) }, built));
            r.Portals.Add((new List<double3> { new double3(RoadE, n1, 50) }, 0));
            return r;
        }

        [Test]
        public void TheSurveyedMouth_OnlyWhereTheTubesLineAndItsPortalAgree()
        {
            var w = Way(2, 760, 1240, "yes");
            Assert.AreEqual(25, TubeTags.MouthIn(w, Surveyed(785, 1240, 785), false), 1e-6);
            Assert.AreEqual(0, TubeTags.MouthIn(w, Surveyed(785, 1240, 785), true), 1e-6, "the other end stands where OSM has it");
            Assert.AreEqual(-1, TubeTags.MouthIn(w, Surveyed(760, 1240, 820), false), "a portal point 60 m in on a tube that starts at OSM's end is no mouth");
            Assert.AreEqual(0, TubeTags.MouthIn(w, Surveyed(785, 1240, 785, built: 25), false), "25 m of built portal: it begins where OSM has it");
            Assert.AreEqual(-1, TubeTags.MouthIn(w, Run(1, "x", 480, 760, 1240), false), "no portal registered");
            Assert.AreEqual(-1, TubeTags.MouthOf(w.Tags, false)); w.Tags[TubeTags.MouthTag] = "-1;25";
            Assert.AreEqual(-1, TubeTags.MouthOf(w.Tags, false)); Assert.AreEqual(25, TubeTags.MouthOf(w.Tags, true));
        }

        /// <summary>N of the drawn portal at the tube's south end.</summary>
        static double SouthPortal(Func<Utm33, float> ground, NvdbTubeRun run)
        {
            var d = new RoadGraphData();
            d.Ways.AddRange(new[] { Way(1, 400, 760), Way(2, 760, 1240, "yes"), Way(3, 1240, 1600) });
            if (run != null) d.TubeRuns.Add(run);
            TubeTags.Apply(d);
            var (world, _, lines, _) = Build(d, ground);
            world.Dispose();
            double at = double.MaxValue;
            foreach (var l in lines) foreach (var q in l.Samples) if (q.Portal) at = math.min(at, q.P.y);
            return at;
        }

        [Test]
        public void ThePortalGoesInToTheSurveyedMouth_NotUnderAMountain()
        {
            // A lid under a rise the ground rule never finds (at most 9 m over the road, under two tube heights).
            static float Low(Utm33 p) => 50 + 9 * math.saturate((float)(p.N - 775) / 40f) * math.saturate((float)(1225 - p.N) / 40f);
            Assert.AreEqual(760, SouthPortal(Low, null), 0.1, "OSM's end");
            Assert.AreEqual(785, SouthPortal(Low, Surveyed(785, 1240, 785)), 0.1);
            // The same survey under a cliff: 40 m of rock from the OSM end on would be dug out.
            static float Cliff(Utm33 p) => p.N <= 765 ? 50 : p.N >= 1235 ? 50 : 90;
            Assert.LessOrEqual(SouthPortal(Cliff, Surveyed(785, 1240, 785)), 771, "at the cliff");
        }

        [Test]
        public void ThePortalComesOutTowardsTheSurveyedMouth_WhileTheGroundCoversTheCrown()
        {
            static float Slope(Utm33 p) => 50 + 0.3f * math.clamp((float)(p.N - 760), 0f, 200f) * math.saturate((float)(1240 - p.N) / 60f);
            double byGround = SouthPortal(Slope, null), surveyed = SouthPortal(Slope, Surveyed(760, 1240, 760));
            Assert.Greater(byGround - 760, 25, "two tube heights of ground stand well inside");
            Assert.Less(surveyed, byGround - 5, "out towards the surveyed mouth");
            Assert.Greater(surveyed, 765, "but not into the open: the ground covers the crown first some way in");
            try { RoadNetwork.OutToSurvey = false; Assert.AreEqual(byGround, SouthPortal(Slope, Surveyed(760, 1240, 760)), 0.1); }
            finally { RoadNetwork.OutToSurvey = true; }
        }
    }
}

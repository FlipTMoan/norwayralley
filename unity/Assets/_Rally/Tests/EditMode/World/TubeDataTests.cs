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

namespace Rally.Tests.World
{
    /// <summary>
    /// What NVDB registers of a road tunnel (67 Tunnelløp) on the OSM tube ways (Geo/TubeTags; owner 2026-12-23: "Does veivesenet have tunnel
    /// info? Is this used in getting things right?", "For tunnels do 1 2 and 3"): the name and length shown on entering.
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
        static (TileWorld world, RoadGraph graph, List<RoadPolyline> lines, TileKey key) Build(RoadGraphData data, Func<Utm33, float> ground, List<RoadSurfaceLine> surfaces = null)
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            var world = new TileWorld(null, null); var graph = new RoadGraph(); world.Roads = graph;
            var focus = new Utm33(RoadE, RidgeN);
            world.Scheduler.Update(focus, double2.zero, null);
            var key = TileKey.At(TileKind.Coarse, focus);
            const int N = TileScheduler.Samples;
            var dtm = new NativeArray<float>(N * N, Allocator.Temp);
            for (int row = 0; row < N; row++) for (int col = 0; col < N; col++) dtm[row * N + col] = ground(new Utm33(key.Origin.E + col * key.CellM, key.Origin.N + row * key.CellM));
            world.OnTileData(key, dtm, null, null, 60.0);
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

    }
}

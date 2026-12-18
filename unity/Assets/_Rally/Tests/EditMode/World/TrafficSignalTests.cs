using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using Rally.Core;
using Rally.Gameplay;
using Rally.Geo;
using Rally.Roads;
using Rally.Tests.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Rally.Tests.World
{
    /// <summary>
    /// Traffic signals: NVDB parsing (trimmed live fixtures: Drammen's Engene x Erik Børresens alle junction and a tunnel
    /// plant), the cache, placement and conflict groups, plants made up without points, one controller per real junction
    /// (Trondheim, Førde: NVDB's pieces joined, heads of one approach in step), the simulated cycle, the red-light
    /// rule (grace, creeping, cooldown, red flash), the mesh's lamps, the layer and the penalty.
    /// </summary>
    public class TrafficSignalTests : NoSyncContext
    {
        static string Fixture(string name) => File.ReadAllText(Path.Combine(Application.dataPath, "_Rally/Tests/EditMode/World/Fixtures", name));

        static List<Dictionary<string, object>> Objects(string json)
        {
            var list = new List<Dictionary<string, object>>();
            foreach (var o in Json.ParseObject(json).Arr("objekter")) list.Add((Dictionary<string, object>)o);
            return list;
        }

        static SignalSet Drammen() => NvdbSource.BuildSignals(Objects(Fixture("nvdb_89_drammen.json")), Objects(Fixture("nvdb_90_drammen.json")), Objects(Fixture("nvdb_91_drammen.json")));

        // ---- parsing ----------------------------------------------------------------------------------------------

        [Test]
        public void FixturesResolvePlantsPointsAndHeads()
        {
            var set = Drammen();
            Assert.AreEqual(2, set.Plants.Count);
            Assert.AreEqual(12, set.Points.Count);
            var engene = set.Plants.Find(p => p.Id == 672460416);
            Assert.AreEqual("Vegkryss", engene.Use);
            StringAssert.Contains("Engene", engene.Name);
            Assert.AreEqual(10, engene.PointIds.Count);
            var mine = set.Points.FindAll(p => p.PlantId == 672460416);
            Assert.AreEqual(10, mine.Count, "every point knows its plant");
            int main = 0, ped = 0;
            foreach (var p in mine) foreach (var h in p.Heads) { if (h.Kind == SignalHeadKind.Main) { main++; Assert.That(h.Lamps, Is.InRange(2, 3), "Antall lamper as registered (one main head says 2)"); } else if (h.Kind == SignalHeadKind.Pedestrian) ped++; }
            Assert.AreEqual((12, 7), (main, ped), "the heads joined their points through their parent relation");
            var pole = set.Points.Find(p => p.Id == 672460308);
            Assert.AreEqual(230934.31, pole.Position.E, 1e-6);
            Assert.AreEqual("Egen stolpe", pole.Mount);
            var tunnel = set.Plants.Find(p => p.Id == 1021220487);
            Assert.AreEqual("Tunnel", tunnel.Use);
            Assert.AreEqual(2, set.Points.FindAll(p => p.PlantId == tunnel.Id && p.Heads.Count == 0).Count, "the tunnel's points are registered without heads");
        }

        [Test]
        public void HeadTypesAndPlantKinds()
        {
            Assert.AreEqual(SignalHeadKind.Main, NvdbSource.HeadKind("Hovedsignal, 3 lys (1080)"));
            Assert.AreEqual(SignalHeadKind.ArrowLeft, NvdbSource.HeadKind("Pilsignal, 3 lys, venstre (1082.1)"));
            Assert.AreEqual(SignalHeadKind.ArrowLeft, NvdbSource.HeadKind("Pilsignal, 1 lys, grønn venstre (1082.1)"));
            Assert.AreEqual(SignalHeadKind.ArrowRight, NvdbSource.HeadKind("Pilsignal, 3 lys, høyre (1082.3)"));
            Assert.AreEqual(SignalHeadKind.ArrowStraight, NvdbSource.HeadKind("Pilsignal, 2 lys, gul/grønn, rett fram(1082.2)"));
            Assert.AreEqual(SignalHeadKind.Pedestrian, NvdbSource.HeadKind("Fotgjengersignal (1086)"));
            Assert.AreEqual(SignalHeadKind.RedFlash, NvdbSource.HeadKind("Rødt stoppblinksignal (1094)"));
            Assert.AreEqual(SignalHeadKind.AmberFlash, NvdbSource.HeadKind("Gult blinksignal (1098)"));
            Assert.AreEqual(SignalHeadKind.Lane, NvdbSource.HeadKind("Kjørefeltsignal (1090)"));
            Assert.AreEqual(SignalHeadKind.Main, NvdbSource.HeadKind("Utgår_Pilsignal, 3 lys"));
            Assert.AreEqual(SignalHeadKind.Other, NvdbSource.HeadKind("Signal for kollektivtrafikk (1088)"));
            Assert.AreEqual(SignalHeadKind.Main, NvdbSource.HeadKind(null));
            Assert.AreEqual(2, NvdbSource.ParseSignalHead(Json.ParseObject("{\"id\":1,\"egenskaper\":[{\"id\":1147,\"verdi\":\"Rødt stoppblinksignal (1094)\"}]}")).Lamps, "the kind's lamps when Antall lamper is absent");

            Assert.AreEqual(PlantKind.Dark, SignalPlacement.Classify("Tunnel", new[] { SignalHeadKind.Main }));
            Assert.AreEqual(PlantKind.Dark, SignalPlacement.Classify(null, new[] { SignalHeadKind.RedFlash }));
            Assert.AreEqual(PlantKind.Cycle, SignalPlacement.Classify("Vegkryss", new[] { SignalHeadKind.Main, SignalHeadKind.Lane }));
            Assert.AreEqual(PlantKind.Cycle, SignalPlacement.Classify("Gangfelt", new SignalHeadKind[0]), "registered without heads: a cycling crossing");
            Assert.AreEqual(PlantKind.AmberFlash, SignalPlacement.Classify("Gult blinksignal", new[] { SignalHeadKind.AmberFlash }));
            Assert.IsNull(SignalPlacement.Classify("Kjørefeltsignal", new[] { SignalHeadKind.Lane }), "lane signals only: nothing drawn");
        }

        [Test]
        public void SignalPagesComeFromTheGeoCache()
        {
            var b = new Bounds25833(0, 0, 10, 10);   // in the sea off Africa: only the cache can answer
            var cache = new GeoCache(new MemoryBackend());
            int loads = 0;
            void Seed(int type, string file)
            {
                var text = Fixture(file);
                cache.Fetch(NvdbSource.FirstPageUrl(type, b, NvdbSource.SignalInclude), () => { loads++; return Task.FromResult(Encoding.UTF8.GetBytes(text)); }, "nvdb", true).Sync();
            }
            Seed(NvdbSource.TypeSignalPlant, "nvdb_89_drammen.json");
            Seed(NvdbSource.TypeSignalPoint, "nvdb_90_drammen.json");
            Seed(NvdbSource.TypeSignalHead, "nvdb_91_drammen.json");
            var set = new NvdbSource(cache).FetchSignals(b, default).Sync();
            Assert.AreEqual(2, set.Plants.Count);
            Assert.AreEqual(12, set.Points.Count);
            Assert.AreEqual(3, loads);
        }

        // ---- placement --------------------------------------------------------------------------------------------

        static readonly TileKey Key = new TileKey(TileKind.Coarse, 125, 3311);
        static readonly Bounds25833 Tile = Key.Bounds;
        static readonly double2 C = new double2(257000, 6781000);

        /// <summary>An east–west tertiary along N = 6 781 000 crossed by a north–south residential road at E = 257 000.</summary>
        static RoadGraph Crossing()
        {
            var g = new RoadGraph();
            var data = new RoadGraphData();
            var w = new RoadWay { Id = 7 };
            w.Tags["highway"] = "tertiary";
            for (double e = 256000; e <= 258000; e += 50) w.Nodes.Add(new Utm33(e, 6781000));
            data.Ways.Add(w);
            var c = new RoadWay { Id = 8 };
            c.Tags["highway"] = "residential";
            for (double n = 6780800; n <= 6781200; n += 50) c.Nodes.Add(new Utm33(257000, n));
            data.Ways.Add(c);
            g.SetTile(Key, data, _ => 100f);
            return g;
        }

        static SignalPoint Point(long id, long plant, double e, double n, params SignalHeadKind[] heads)
        {
            var p = new SignalPoint { Id = id, PlantId = plant, Position = new Utm33(e, n), Mount = "Egen stolpe" };
            foreach (var k in heads) p.Heads.Add(new SignalHead { Id = id * 10 + p.Heads.Count, Kind = k, Lamps = NvdbSource.DefaultLamps(k) });
            return p;
        }

        /// <summary>A four-way junction as NVDB registers one: a pole before each approach, on the right of its traffic.</summary>
        static SignalSet Junction()
        {
            var set = new SignalSet();
            set.Plants.Add(new SignalPlant { Id = 100, Use = "Vegkryss", PointIds = { 1, 2, 3, 4 } });
            set.Points.Add(Point(1, 100, 256988, 6780992, SignalHeadKind.Main, SignalHeadKind.Pedestrian));   // from the west, eastbound
            set.Points.Add(Point(2, 100, 257012, 6781008, SignalHeadKind.Main));                              // from the east, westbound
            set.Points.Add(Point(3, 100, 257006, 6780986, SignalHeadKind.Main, SignalHeadKind.ArrowLeft));    // from the south, northbound
            set.Points.Add(Point(4, 100, 256994, 6781014, SignalHeadKind.Main));                              // from the north, southbound
            return set;
        }

        [Test]
        public void JunctionPolesFaceTheirApproachAndConflictingApproachesGetOppositeGroups()
        {
            var roads = Crossing();
            var plants = SignalPlacement.Place(Junction(), roads, Tile, null, out var st);
            Assert.AreEqual(1, plants.Count);
            var p = plants[0];
            Assert.AreEqual(PlantKind.Cycle, p.Kind);
            Assert.AreEqual(4, p.Poles.Count); Assert.AreEqual(4, st.Poles); Assert.AreEqual(0, st.Synthesized);
            Assert.AreEqual(C.x, p.Centre.x, 1e-6); Assert.AreEqual(C.y, p.Centre.y, 1e-6);
            Assert.AreEqual(256988, p.Poles[0].Position.E, 1e-9, "a pole off the road stays where NVDB has it");
            var expected = new[] { new double2(1, 0), new double2(-1, 0), new double2(0, 1), new double2(0, -1) };
            for (int i = 0; i < 4; i++)
            {
                Assert.AreEqual(expected[i].x, p.Lines[i].Dir.x, 1e-6, $"line {i} direction"); Assert.AreEqual(expected[i].y, p.Lines[i].Dir.y, 1e-6);
                Assert.AreEqual(i < 2 ? 0 : 1, p.Lines[i].Group, "east–west is one group, north–south the other");
                foreach (var h in p.Poles[i].Heads)
                {
                    if (h.Kind == SignalHeadKind.Pedestrian) continue;
                    Assert.AreEqual(-expected[i].x, h.Facing.x, 1e-6, "the head faces the approaching traffic"); Assert.AreEqual(-expected[i].y, h.Facing.y, 1e-6);
                    Assert.AreEqual(p.Lines[i].Group, h.Group);
                }
            }
            Assert.AreEqual(256988, p.Lines[0].Point.x, 1e-6, "the stop line crosses the road beside the pole");
            Assert.AreEqual(6781000, p.Lines[0].Point.y, 1e-6);
            var ped = p.Poles[0].Heads.Find(h => h.Kind == SignalHeadKind.Pedestrian);
            Assert.AreEqual(1, ped.Facing.y, 1e-6, "the pedestrian head faces across the road it stands by");
            Assert.AreEqual(1, ped.Group, "crossing the east–west road: it walks with the north–south group");
        }

        [Test]
        public void PolesOffTheRoadOrphansTunnelsLaneSignalsAndOtherTiles()
        {
            var roads = Crossing();
            var set = Junction();
            set.Points.Add(Point(20, 0, 256950, 6781000, SignalHeadKind.Main));            // no plant, on the centre line
            set.Points.Add(Point(21, 0, 256970, 6781009, SignalHeadKind.Main));            // no plant, 21 m from it: the same plant
            set.Points.Add(Point(30, 300, 257600, 6780992, SignalHeadKind.RedFlash));      // a tunnel's (inTunnel below)
            set.Points.Add(Point(31, 301, 256600, 6781060, SignalHeadKind.Main));          // 60 m from any road
            set.Points.Add(Point(32, 302, 256700, 6780990, SignalHeadKind.Lane));          // lane signals only
            set.Points.Add(Point(33, 303, 250000, 6780990, SignalHeadKind.Main));          // another tile's
            var plants = SignalPlacement.Place(set, roads, Tile, u => u.E > 257500, out var st);
            Assert.AreEqual(2, plants.Count, "the junction and the orphans' plant");
            var orphan = plants.Find(q => q.Id == -20);
            Assert.IsNotNull(orphan, "points without a plant within 40 m make one plant, named after the first");
            Assert.AreEqual(2, orphan.Poles.Count);
            var seated = orphan.Poles[0];
            Assert.IsTrue(roads.Nearest(seated.Position, 30, out var hit));
            Assert.AreEqual(RoadConstants.FlatHalf(hit.Half) + SignalPlacement.Clear, hit.Distance, 1e-3, "moved off the carriageway, just beyond its shoulder");
            Assert.AreEqual(256950, seated.Position.E, 1e-6, "keeping its place along the road");
            Assert.AreEqual(1, st.InTunnel); Assert.AreEqual(1, st.NoRoad); Assert.AreEqual(1, st.LaneOnly);
            foreach (var plant in plants)
                foreach (var pole in plant.Poles)
                {
                    Assert.IsTrue(roads.Nearest(pole.Position, 30, out var h));
                    Assert.GreaterOrEqual(h.Distance, RoadConstants.FlatHalf(h.Half) + 0.5, "no pole on a carriageway or its shoulder");
                }
        }

        [Test]
        public void PlantWithoutPointsGetsAPoleOnTheRightOfEveryArm()
        {
            var roads = Crossing();
            var set = new SignalSet();
            set.Plants.Add(new SignalPlant { Id = 500, Use = "Vegkryss", Geometry = { new Utm33(C.x, C.y) } });
            var plants = SignalPlacement.Place(set, roads, Tile, null, out var st);
            Assert.AreEqual(1, plants.Count);
            var p = plants[0];
            Assert.AreEqual(4, p.Poles.Count, "four arms");
            Assert.AreEqual(4, st.Synthesized);
            int g0 = 0;
            for (int i = 0; i < 4; i++)
            {
                var line = p.Lines[i];
                var pole = P(p.Poles[i].Position);
                Assert.Greater(math.dot(C - line.Point, line.Dir), 0, "the traffic it stops drives towards the centre");
                Assert.Greater(math.dot(pole - line.Point, new double2(line.Dir.y, -line.Dir.x)), 0, "the pole on the right of that traffic");
                Assert.AreEqual(SignalPlacement.JunctionStop, math.distance(line.Point, C), 1e-3);
                Assert.IsTrue(p.Poles[i].Synthesized);
                if (line.Group == 0) g0++;
            }
            Assert.AreEqual(2, g0, "two arms per group");
            // A plant whose only use is lane signals, and a dark one without points: nothing is made up.
            set = new SignalSet();
            set.Plants.Add(new SignalPlant { Id = 501, Use = "Tunnel", Geometry = { new Utm33(C.x, C.y) } });
            Assert.AreEqual(0, SignalPlacement.Place(set, roads, Tile, null, out _).Count);
        }

        /// <summary>
        /// Owner 2026-12-16, Smestad X160 (Oslo, 59.93556 10.69126): NVDB put the plant's 5 points and 8 heads at one coordinate,
        /// drawn as 8 heads side by side. A stack with more vehicle heads than a pole carries is a placeholder: the plant gets one
        /// pole per arm, one main head each. A real pole's repeated head is drawn once; a real pair across the road stays.
        /// </summary>
        [Test]
        public void HeadsStackedAtOnePlaceholderSpot_OnePolePerArm_NoRepeatedHeads()
        {
            var roads = Crossing();
            var set = new SignalSet();
            set.Plants.Add(new SignalPlant { Id = 600, Geometry = { new Utm33(C.x + 3, C.y + 3) }, PointIds = { 1, 2, 3, 4, 5 } });
            set.Points.Add(Point(1, 600, C.x + 3, C.y + 3, SignalHeadKind.Main, SignalHeadKind.Main, SignalHeadKind.Main, SignalHeadKind.Main));
            for (long id = 2; id <= 5; id++) set.Points.Add(Point(id, 600, C.x + 3, C.y + 3, SignalHeadKind.Main));
            var plants = SignalPlacement.Place(set, roads, Tile, null, out var st);
            Assert.AreEqual(1, plants.Count);
            Assert.AreEqual(5, st.Stacked, "the five points at one spot are a placeholder");
            Assert.AreEqual(4, plants[0].Poles.Count, "one pole per arm");
            foreach (var pole in plants[0].Poles)
            {
                Assert.IsTrue(pole.Synthesized);
                Assert.AreEqual(1, pole.Heads.Count, "one head per pole, not 8 side by side");
            }
            // A real pole registered twice (its main head on two points), and its partner across the road: one head each, both drawn.
            set = new SignalSet();
            set.Plants.Add(new SignalPlant { Id = 601, Use = "Gangfelt", PointIds = { 11, 12, 13 } });
            set.Points.Add(Point(11, 601, C.x + 300, C.y + 8, SignalHeadKind.Main, SignalHeadKind.Pedestrian));
            set.Points.Add(Point(12, 601, C.x + 300.3, C.y + 8, SignalHeadKind.Main));
            set.Points.Add(Point(13, 601, C.x + 300, C.y - 8, SignalHeadKind.Main, SignalHeadKind.Pedestrian));
            plants = SignalPlacement.Place(set, roads, Tile, null, out st);
            Assert.AreEqual(0, st.Stacked);
            Assert.AreEqual(2, plants[0].Poles.Count, "both sides of the road");
            foreach (var pole in plants[0].Poles)
                Assert.AreEqual(1, pole.Heads.FindAll(h => h.Kind == SignalHeadKind.Main).Count, "a repeated main head is drawn once");
            Assert.AreEqual(2, plants[0].Lines.Count, "one stop line per approach");
        }

        /// <summary>
        /// Owner 2026-12-16, "traffic lights along each incoming street": every incoming street gets one vehicle pole on its right at
        /// the stop line, facing it; a registered pole there stays, a second one beside it goes, one across on the wrong side moves to
        /// the approach still without one, NVDB's far-side pole across the junction stays (owner 2026-12-17), a pedestrian-only pole
        /// stays; an exit-only one-way arm gets none, and no far-side pole is made up.
        /// </summary>
        [Test]
        public void EveryIncomingStreetHasOnePoleOnItsRight_ExitOnlyArmsNone()
        {
            var roads = Crossing();
            var set = new SignalSet();
            set.Plants.Add(new SignalPlant { Id = 700, Use = "Vegkryss", PointIds = { 1, 2, 3, 4 } });
            // traffic from the east drives west: its right is the north side, its stop line ~12 m east of the centre
            set.Points.Add(Point(1, 700, C.x + 13, C.y + 7, SignalHeadKind.Main));
            set.Points.Add(Point(2, 700, C.x + 16, C.y + 7, SignalHeadKind.Main));          // a second vehicle pole on that approach
            set.Points.Add(Point(3, 700, C.x - 24, C.y + 6, SignalHeadKind.Main));          // across the junction on the right of the eastern approach: its far-side signal
            set.Points.Add(Point(4, 700, C.x - 5, C.y - 20, SignalHeadKind.Pedestrian));    // pedestrian-only, by the south arm (the four points average to the centre)
            var plants = SignalPlacement.Place(set, roads, Tile, null, out var st);
            Assert.AreEqual(1, plants.Count);
            var p = plants[0];
            var apps = SignalPlacement.Approaches(p.Centre, roads);
            Assert.AreEqual(4, apps.Count, "four incoming streets");
            foreach (var a in apps)
            {
                var on = p.Poles.FindAll(q => q.Heads.Exists(h => h.Kind == SignalHeadKind.Main && math.dot(h.Facing, -a.Dir) > 0.99) && SignalPlacement.OnRight(a, P(q.Position)));
                Assert.AreEqual(1, on.Count, "one vehicle pole on the right of each approach");
                Assert.Greater(math.dot(on[0].Heads.Find(h => h.Kind == SignalHeadKind.Main).Facing, -a.Dir), 0.99, "facing the approach");
            }
            Assert.IsTrue(p.Poles.Exists(q => q.Id == 1), "the registered pole on the approach stays");
            Assert.IsFalse(p.Poles.Exists(q => math.distance(P(q.Position), C + new double2(16, 7)) < 1), "the second pole beside it does not stay there");
            var farPole = p.Poles.Find(q => q.Id == 3);
            Assert.IsNotNull(farPole, "NVDB's far-side signal stays (owner 2026-12-17)");
            Assert.AreEqual(-24, P(farPole.Position).x - C.x, 0.5, "where NVDB has it");
            Assert.Greater(farPole.Heads.Find(h => h.Kind == SignalHeadKind.Main).Facing.x, 0.99, "facing the traffic from the east, across the junction");
            Assert.AreEqual(1, st.Far);
            Assert.IsTrue(p.Poles.Exists(q => q.Id == 4), "the pedestrian pole stays");
            Assert.AreEqual(4, p.Lines.Count, "one stop line per approach");
            Assert.AreEqual(6, p.Poles.Count, "four near-side vehicle poles, one far-side and the pedestrian one");

            // The north-south street one-way northbound: its north arm is exit only.
            var g = new RoadGraph();
            var data = new RoadGraphData();
            var w = new RoadWay { Id = 7 }; w.Tags["highway"] = "tertiary";
            for (double e = 256000; e <= 258000; e += 50) w.Nodes.Add(new Utm33(e, 6781000));
            data.Ways.Add(w);
            var c = new RoadWay { Id = 8 }; c.Tags["highway"] = "residential"; c.Tags["oneway"] = "yes";
            for (double n = 6780800; n <= 6781200; n += 50) c.Nodes.Add(new Utm33(257000, n));
            data.Ways.Add(c);
            g.SetTile(Key, data, _ => 100f);
            set = new SignalSet();
            set.Plants.Add(new SignalPlant { Id = 701, Use = "Vegkryss", Geometry = { new Utm33(C.x, C.y) } });
            plants = SignalPlacement.Place(set, g, Tile, null, out _);
            Assert.AreEqual(3, SignalPlacement.Approaches(C, g).Count, "the exit-only arm is no approach");
            Assert.AreEqual(3, plants[0].Poles.Count, "no pole for the exit-only arm");
            Assert.IsFalse(plants[0].Poles.Exists(q => q.Position.N > C.y + 5 && math.abs(q.Position.E - C.x) < 10), "nothing on the north arm");
        }

        /// <summary>
        /// Owner rule "no duplicate objects" (2026-12-18): two vehicle poles 4 m apart on the same side of a road, facing the same
        /// traffic, are one pole carrying both poles' heads; the pole across the road (the other traffic) stays.
        /// </summary>
        [Test]
        public void TwoPolesFacingTheSameTrafficWithinEightMetres_AreOne()
        {
            var roads = Crossing();
            var set = new SignalSet();
            set.Plants.Add(new SignalPlant { Id = 800, Use = "Gangfelt", PointIds = { 1, 2, 3 } });
            set.Points.Add(Point(1, 800, C.x + 300, C.y + 8, SignalHeadKind.Main));
            set.Points.Add(Point(2, 800, C.x + 304, C.y + 8, SignalHeadKind.Main, SignalHeadKind.Pedestrian));
            set.Points.Add(Point(3, 800, C.x + 302, C.y - 8, SignalHeadKind.Main));
            var plants = SignalPlacement.Place(set, roads, Tile, null, out var st);
            var poles = new List<SignalPole>();
            foreach (var p in plants) poles.AddRange(p.Poles);
            Assert.AreEqual(2, poles.Count, "one pole each side of the road");
            var north = poles.Find(q => q.Position.N > C.y);
            Assert.AreEqual(1, north.Heads.FindAll(h => h.Kind == SignalHeadKind.Main).Count, "one main head facing that traffic");
            Assert.IsTrue(north.Heads.Exists(h => h.Kind == SignalHeadKind.Pedestrian), "the dropped pole's pedestrian head moved onto the kept one");
            Assert.GreaterOrEqual(st.Merged, 1);
        }

        [Test]
        public void DrammenFixturePlacesOnePlantWithTwoGroups()
        {
            // Roads through the Engene junction's centre roughly as OSM has them (Engene E–W, Erik Børresens alle N–S).
            var set = Drammen();
            double2 c = double2.zero; int n = 0;
            foreach (var p in set.Points) if (p.PlantId == 672460416) { c += new double2(p.Position.E, p.Position.N); n++; }
            c /= n;
            var key = TileKey.At(TileKind.Coarse, new Utm33(c.x, c.y));
            var g = new RoadGraph();
            var data = new RoadGraphData();
            var w = new RoadWay { Id = 1 }; w.Tags["highway"] = "secondary";
            for (double e = c.x - 300; e <= c.x + 300; e += 25) w.Nodes.Add(new Utm33(e, c.y));
            var s = new RoadWay { Id = 2 }; s.Tags["highway"] = "residential";
            for (double nn = c.y - 300; nn <= c.y + 300; nn += 25) s.Nodes.Add(new Utm33(c.x, nn));
            data.Ways.Add(w); data.Ways.Add(s);
            g.SetTile(key, data, _ => 10f);
            var plants = SignalPlacement.Place(set, g, key.Bounds, null, out var st);
            var engene = plants.Find(p => p.Id == 672460416);
            Assert.IsNotNull(engene);
            // Poles by approach (owner 2026-12-16): the made-up crossing here is not Engene's real geometry, so its 10 registered poles
            // are sorted onto the four incoming streets: one vehicle pole each, pedestrian poles by the stop lines, the rest dropped.
            Assert.That(engene.Poles.Count, Is.InRange(4, 12));
            foreach (var a in SignalPlacement.Approaches(engene.Centre, g))
                Assert.AreEqual(1, engene.Poles.FindAll(q => q.Heads.Exists(h => h.Kind == SignalHeadKind.Main && math.dot(h.Facing, -a.Dir) > 0.99) && SignalPlacement.OnRight(a, P(q.Position))).Count, "one near-side vehicle pole on each approach (a far-side one of another approach may stand there too, facing its own)");
            bool[] groups = new bool[2];
            foreach (var l in engene.Lines) groups[l.Group] = true;
            Assert.IsTrue(groups[0] && groups[1], "both conflict groups have stop lines");
        }

        static double2 P(Utm33 u) => new double2(u.E, u.N);

        // ---- real junctions: one controller each -----------------------------------------------------------------

        /// <summary>
        /// A fixture place: NVDB's signal pages (raw 2026-12-07 download, trimmed to the properties the game reads) and the OSM
        /// roads the game asks for (Geofabrik 2026-12-07), in a box around it. "trondheim": Olav Tryggvasons gate from Munkegata
        /// to Kjøpmannsgata, six junctions in 500 m whose plants NVDB keeps apart from their poles (plants without points, the
        /// poles without a plant, or both halves), across a coarse tile edge (E 270 336). "forde": the Hafstadvegen junction in
        /// Førde, 23 plants of one head each.
        /// </summary>
        static (SignalSet set, RoadGraph roads, Bounds25833 all) RealPlace(string name)
        {
            var set = NvdbSource.BuildSignals(Objects(Fixture($"nvdb_89_{name}.json")), Objects(Fixture($"nvdb_90_{name}.json")), Objects(Fixture($"nvdb_91_{name}.json")));
            var data = new RoadGraphData();
            double2 lo = new double2(double.MaxValue), hi = new double2(double.MinValue);
            foreach (var w in Json.ParseObject(Fixture($"osm_roads_{name}.json")).Arr("ways"))
            {
                var o = (Dictionary<string, object>)w;
                var way = new RoadWay { Id = o.Long("id") };
                foreach (var kv in o.Obj("tags")) way.Tags[kv.Key] = (string)kv.Value;
                foreach (var p in o.Arr("utm"))
                {
                    var l = (List<object>)p;
                    var u = new Utm33((double)l[0], (double)l[1]);
                    way.Nodes.Add(u);
                    lo = math.min(lo, P(u)); hi = math.max(hi, P(u));
                }
                data.Ways.Add(way);
            }
            var roads = new RoadGraph();
            roads.SetTile(TileKey.At(TileKind.Coarse, new Utm33((lo.x + hi.x) / 2, (lo.y + hi.y) / 2)), data, _ => 10f);
            return (set, roads, new Bounds25833(lo.x, lo.y, hi.x, hi.y));
        }

        static bool Drives(SignalHeadKind k) => k == SignalHeadKind.Main || k == SignalHeadKind.Bicycle || k >= SignalHeadKind.ArrowLeft && k <= SignalHeadKind.ArrowRight;

        [TestCase("trondheim")]
        [TestCase("forde")]
        public void RealJunctionsRunAsOneControllerAndHeadsOfOneApproachAgree(string name)
        {
            var (set, roads, all) = RealPlace(name);
            var plants = SignalPlacement.Place(set, roads, all, null, out var st);
            Assert.LessOrEqual(st.Synthesized, 3, "every junction has its NVDB poles; at most three incoming streets (of 7 junctions) without one get a made-up pole (owner 2026-12-16; NVDB's far-side poles stay where they are, 2026-12-17)");
            if (name == "trondheim")
            {
                Assert.AreEqual(7, plants.Count, "one controller per junction (13 before: plants and their poles apart, poles made up beside real ones)");
                var kjopmann = plants.Find(p => p.Id == 763688822);
                Assert.AreEqual(7, kjopmann.Poles.Count, "Olav Tryggvasons gate x Kjøpmannsgata: a plant without points takes the 8 poles without a plant; by approach (owner 2026-12-16) one vehicle pole per incoming street, the pedestrian poles by the stop lines, and NVDB's far-side pole (owner 2026-12-17): 7");
                Assert.IsTrue(plants.Find(p => p.Id == 763688824).Poles.Exists(q => q.Id == 137548526), "x Søndre gate: likewise");
                Assert.AreEqual(7, plants.Find(p => p.Id == 763688753).Poles.Count, "x Nordre gate: its 4 registered poles and 4 without a plant; by approach (owner 2026-12-16) one near-side pole per incoming street, plus NVDB's far-side poles (owner 2026-12-17): 7");
            }
            else
            {
                Assert.AreEqual(1, plants.Count, "23 NVDB plants of one head each: one junction");
                Assert.AreEqual(1008897128, plants[0].Id, "named after the lowest plant id");
                Assert.AreEqual(8, plants[0].Poles.Count, "20 NVDB points at 8 spots (the heads of one pole registered as points 0-1 cm apart): one pole per spot (owner 2026-12-14, SignalPlacement.SamePole); by approach (owner 2026-12-16) with NVDB's far-side poles kept (owner 2026-12-17): 8");
            }
            var heads = new List<(TrafficPlant plant, SignalPole pole, PlacedHead head)>();
            foreach (var p in plants) foreach (var pole in p.Poles) foreach (var h in pole.Heads) if (Drives(h.Kind)) heads.Add((p, pole, h));
            int same = 0, crossing = 0;
            for (int i = 0; i < heads.Count; i++)
                for (int j = i + 1; j < heads.Count; j++)
                {
                    var a = heads[i]; var b = heads[j];
                    if (math.distance(P(a.pole.Position), P(b.pole.Position)) > 35) continue;
                    double dot = math.dot(math.normalize(a.head.Facing), math.normalize(b.head.Facing));
                    if (dot > 0.94) same++;
                    else if (math.abs(dot) < 0.34 && a.plant == b.plant) crossing++;
                    else continue;
                    for (double t = 0; t < 2 * SignalCycle.Cycle; t += 0.25)
                    {
                        var sa = SignalCycle.HeadState(a.plant, a.head, t); var sb = SignalCycle.HeadState(b.plant, b.head, t);
                        if (dot > 0.94) Assert.AreEqual(sa, sb, $"poles {a.pole.Id} and {b.pole.Id} face the same approach at {t} s");
                        else Assert.IsFalse(sa == SignalState.Green && sb == SignalState.Green, $"poles {a.pole.Id} and {b.pole.Id} face crossing approaches: both green at {t} s");
                    }
                }
            Assert.Greater(same, 4); Assert.Greater(crossing, 4);   // enough pairs checked (fewer since one pole per spot, 2026-12-14, one head per kind and facing and one vehicle pole per approach, 2026-12-16)
            foreach (var p in plants)
            {
                foreach (var pole in p.Poles)
                {
                    var main = pole.Heads.Find(h => h.Kind == SignalHeadKind.Main);
                    var walk = pole.Heads.Find(h => h.Kind == SignalHeadKind.Pedestrian);
                    if (main != null && walk != null) Assert.AreNotEqual(main.Group, walk.Group, $"pole {pole.Id}: pedestrians cross the road its main head stops");
                }
                // The red-light rule judges a line by the heads its driver sees: every head facing a line's traffic shares its group.
                foreach (var line in p.Lines)
                    foreach (var pole in p.Poles)
                        foreach (var h in pole.Heads)
                            if (Drives(h.Kind) && math.dot(-math.normalize(h.Facing), line.Dir) > 0.94 && math.distance(P(pole.Position), line.Point) < 15)
                                Assert.AreEqual(line.Group, h.Group, $"plant {p.Id} pole {pole.Id}");
            }
        }

        [Test]
        public void ControllersAreTheSameFromEveryTilesFetch()
        {
            var (set, roads, all) = RealPlace("trondheim");
            var full = SignalPlacement.Place(set, roads, all, null, out _);
            var again = SignalPlacement.Place(set, roads, all, null, out _);
            var seen = new HashSet<long>();
            var keys = new HashSet<TileKey>();
            foreach (var p in full) keys.Add(TileKey.At(TileKind.Coarse, new Utm33(p.Centre.x, p.Centre.y)));
            Assert.AreEqual(2, keys.Count, "the street crosses a tile edge");
            foreach (var key in keys)
            {
                // What the game asks NVDB for this tile (GameController.SignalQueryBounds: 60 m beyond it).
                var b = key.Bounds;
                var q = new Bounds25833(b.MinE - 60, b.MinN - 60, b.MaxE + 60, b.MaxN + 60);
                var sub = new SignalSet();
                foreach (var pt in set.Points) if (q.Contains(pt.Position)) sub.Points.Add(pt);
                foreach (var pl in set.Plants) if (pl.Geometry.Exists(g => q.Contains(g)) || sub.Points.Exists(pt => pt.PlantId == pl.Id)) sub.Plants.Add(pl);
                foreach (var p in SignalPlacement.Place(sub, roads, b, null, out _))
                {
                    var f = full.Find(x => x.Id == p.Id);
                    Assert.IsNotNull(f, $"controller {p.Id} of {key} is a junction of the whole street's placement");
                    Assert.IsTrue(seen.Add(p.Id), $"controller {p.Id} in one tile only");
                    Assert.AreEqual(f.Offset, p.Offset);
                    Assert.AreEqual(f.Poles.Count, p.Poles.Count);
                    for (int i = 0; i < f.Poles.Count; i++)
                    {
                        Assert.AreEqual(f.Poles[i].Id, p.Poles[i].Id);
                        for (int k = 0; k < f.Poles[i].Heads.Count; k++) Assert.AreEqual(f.Poles[i].Heads[k].Group, p.Poles[i].Heads[k].Group);
                    }
                }
            }
            Assert.AreEqual(full.Count, seen.Count, "every controller in its tile");
            for (int i = 0; i < full.Count; i++) Assert.AreEqual((full[i].Id, full[i].Offset, full[i].Poles.Count), (again[i].Id, again[i].Offset, again[i].Poles.Count), "deterministic");
        }

        [Test]
        public void GroupsSplitABentRoadFromTheRoadCrossingIt()
        {
            double2 Dir(double deg) => new double2(math.cos(math.radians(deg)), math.sin(math.radians(deg)));
            // A road bending 50° through the junction (approaches heading 25° and 155°) crossed by one at 90°/100°:
            // 45° bins from the first approach put the bent road's two approaches in different groups.
            var dirs = new[] { Dir(25), Dir(155), Dir(90), Dir(280) };
            var doubled = new List<double>();
            foreach (var d in dirs) doubled.Add(SignalPlacement.Doubled(d));
            var axes = SignalPlacement.GroupAxes(doubled);
            Assert.AreEqual(2, axes.Length);
            int G(double2 d) => SignalPlacement.NearestAxis(axes, SignalPlacement.Doubled(d));
            Assert.AreEqual(0, G(dirs[0]), "the first approach's group is 0");
            Assert.AreEqual(G(dirs[0]), G(dirs[1]), "both approaches of the bent road");
            Assert.AreEqual(G(dirs[2]), G(dirs[3]), "both of the crossing road");
            Assert.AreNotEqual(G(dirs[0]), G(dirs[2]));
            Assert.AreEqual(G(Dir(25)), G(Dir(205)), "a direction and its opposite are one axis");
            Assert.AreEqual(1, SignalPlacement.GroupAxes(new List<double> { SignalPlacement.Doubled(Dir(0)), SignalPlacement.Doubled(Dir(170)) }).Length, "one road: one group");
        }

        // ---- the cycle ------------------------------------------------------------------------------------------

        [Test]
        public void CycleIsDeterministicNorwegianAndNeverGreenForBothGroups()
        {
            Assert.AreEqual(SignalCycle.Offset(672460416), SignalCycle.Offset(672460416));
            Assert.AreNotEqual(SignalCycle.Offset(672460416), SignalCycle.Offset(672460417));
            for (long id = 1; id < 200; id++) { float o = SignalCycle.Offset(id); Assert.GreaterOrEqual(o, 0f); Assert.Less(o, SignalCycle.Cycle); }
            Assert.Greater(SignalCycle.AllRed, 1f, "an all-red pause between the groups");
            // Group 0 from offset 0: red+amber, green, amber, red, in Norway's order and lengths.
            Assert.AreEqual(SignalState.RedAmber, SignalCycle.Vehicle(0, 0, 0.5));
            Assert.AreEqual(SignalState.Green, SignalCycle.Vehicle(0, 0, SignalCycle.RedAmber + 0.1));
            Assert.AreEqual(SignalState.Green, SignalCycle.Vehicle(0, 0, SignalCycle.RedAmber + SignalCycle.Green - 0.1));
            Assert.AreEqual(SignalState.Amber, SignalCycle.Vehicle(0, 0, SignalCycle.RedAmber + SignalCycle.Green + 0.1));
            Assert.AreEqual(SignalState.Red, SignalCycle.Vehicle(0, 0, SignalCycle.RedAmber + SignalCycle.Green + SignalCycle.Amber + 0.1));
            Assert.AreEqual(SignalState.Red, SignalCycle.Vehicle(0, 0, SignalCycle.Cycle - 0.1));
            Assert.AreEqual(SignalState.RedAmber, SignalCycle.Vehicle(0, 0, SignalCycle.Cycle + 0.1), "and round again");
            float off = SignalCycle.Offset(42);
            for (double t = -100; t < 300; t += 0.05)
            {
                var a = SignalCycle.Vehicle(off, 0, t); var b = SignalCycle.Vehicle(off, 1, t);
                Assert.IsTrue(a == SignalState.Red || b == SignalState.Red, $"at {t:0.00} s one group is red ({a}, {b})");
                if (SignalCycle.Pedestrian(off, 1, t) == SignalState.Green) Assert.AreEqual(SignalState.Red, a, "pedestrians crossing group 0's road walk while it is red");
                Assert.AreEqual(a, SignalCycle.Vehicle(off, 0, t + 3 * SignalCycle.Cycle), "periodic");
            }
        }

        [Test]
        public void HeadStatesForDarkFlashAndCyclePlants()
        {
            var cycle = new TrafficPlant { Id = 1, Kind = PlantKind.Cycle, Offset = 0 };
            var main = new PlacedHead { Kind = SignalHeadKind.Main, Group = 0 };
            Assert.AreEqual(SignalState.Green, SignalCycle.HeadState(cycle, main, 5));
            var dark = new TrafficPlant { Id = 2, Kind = PlantKind.Dark };
            var flash = new PlacedHead { Kind = SignalHeadKind.RedFlash };
            Assert.AreEqual(SignalState.Dark, SignalCycle.HeadState(dark, flash, 5), "a tunnel's red flash is off normally");
            dark.Flashing = true;
            Assert.AreEqual(SignalState.FlashOn, SignalCycle.HeadState(dark, flash, 5.2));
            Assert.AreEqual(SignalState.FlashOff, SignalCycle.HeadState(dark, flash, 5.7));
            var amber = new PlacedHead { Kind = SignalHeadKind.AmberFlash };
            Assert.AreEqual(SignalState.FlashOn, SignalCycle.HeadState(new TrafficPlant { Kind = PlantKind.AmberFlash }, amber, 0.2), "amber warning lights always flash");
            var r0 = new LampRef { Head = flash, Colour = LampColour.Red, Index = 0 }; var r1 = new LampRef { Head = flash, Colour = LampColour.Red, Index = 1 };
            Assert.IsTrue(SignalMesh.Lit(r0, SignalState.FlashOn) && !SignalMesh.Lit(r1, SignalState.FlashOn), "a two-lamp red flash alternates");
            Assert.IsTrue(!SignalMesh.Lit(r0, SignalState.FlashOff) && SignalMesh.Lit(r1, SignalState.FlashOff));
            Assert.AreEqual(SignalState.FlashOn, SignalCycle.HeadState(dark, main, 5.2), "a tunnel plant's 3-light head flashes too");
            Assert.IsTrue(SignalMesh.Lit(new LampRef { Head = main, Colour = LampColour.Red, Index = 0 }, SignalState.FlashOn), "its red");
            Assert.IsFalse(SignalMesh.Lit(new LampRef { Head = main, Colour = LampColour.Green, Index = 2 }, SignalState.FlashOn), "not its green");
            Assert.IsTrue(SignalMesh.Lit(new LampRef { Colour = LampColour.Amber }, SignalState.RedAmber) && SignalMesh.Lit(r0, SignalState.RedAmber));
            Assert.IsFalse(SignalMesh.Lit(new LampRef { Colour = LampColour.Green }, SignalState.Amber));
        }

        // ---- the red-light rule ---------------------------------------------------------------------------------

        static TrafficPlant LinePlant(PlantKind kind = PlantKind.Cycle)
        {
            var p = new TrafficPlant { Id = 7, Kind = kind, Offset = 0, Centre = new double2(10, 0) };
            p.Lines.Add(new StopLine { Point = double2.zero, Dir = new double2(1, 0), Half = 4, Group = 0 });
            return p;
        }

        /// <summary>Group 0 with offset 0: red from 22.5 s (after the amber) to 50 s.</summary>
        const double RedFrom = SignalCycle.RedAmber + SignalCycle.Green + SignalCycle.Amber;

        [Test]
        public void RunningARedCountsGreenAmberGraceCreepingAndBackwardsDoNot()
        {
            var from = new double2(-0.5, 1); var to = new double2(0.5, 1);
            var list = new List<TrafficPlant> { LinePlant() };
            Assert.IsNotNull(new RedLightWatch().Check(list, from, to, 12f, RedFrom + 5), "red: a violation");
            Assert.IsNotNull(new RedLightWatch().Check(list, from, to, 12f, 0.5), "red+amber is still stop in Norway");
            Assert.IsNull(new RedLightWatch().Check(list, from, to, 12f, 10), "green");
            Assert.IsNull(new RedLightWatch().Check(list, from, to, 12f, RedFrom - 1), "amber");
            Assert.IsNull(new RedLightWatch().Check(list, from, to, 12f, RedFrom + 0.3), "within the 0.5 s grace after the amber");
            Assert.IsNotNull(new RedLightWatch().Check(list, from, to, 12f, RedFrom + 0.6), "just after the grace");
            Assert.IsNull(new RedLightWatch().Check(list, from, to, 0.8f, RedFrom + 5), "creeping over the line under 1 m/s");
            Assert.IsNull(new RedLightWatch().Check(list, to, from, 12f, RedFrom + 5), "the other way (the opposite approach has its own line)");
            Assert.IsNull(new RedLightWatch().Check(list, new double2(-0.5, 5), new double2(0.5, 5), 12f, RedFrom + 5), "beside the road");
            Assert.IsNull(new RedLightWatch().Check(list, new double2(-40, 1), new double2(0.5, 1), 12f, RedFrom + 5), "a jump (reset), not a drive");
            var watch = new RedLightWatch();
            Assert.IsNotNull(watch.Check(list, from, to, 12f, RedFrom + 1));
            Assert.IsNull(watch.Check(list, from, to, 12f, RedFrom + 3), "one penalty per plant within the cooldown (the repeater head's line)");
            Assert.IsNotNull(watch.Check(list, from, to, 12f, RedFrom + 1 + RedLightWatch.Cooldown + 0.1));
            var dark = new List<TrafficPlant> { LinePlant(PlantKind.Dark) };
            Assert.IsNull(new RedLightWatch().Check(dark, from, to, 12f, 10), "a dark tunnel signal");
            dark[0].Flashing = true;
            Assert.IsNotNull(new RedLightWatch().Check(dark, from, to, 12f, 10), "its red flash on: stop");
        }

        [Test]
        public void PenaltyIsTenSecondsAndCounted()
        {
            var flow = new GameFlow();
            flow.WorldReady(); flow.StartEngine(); flow.Update(5f);
            Assert.AreEqual(Phase.Racing, flow.Phase);
            flow.OnRedLight(); flow.OnRedLight();
            Assert.AreEqual(20f, flow.PenaltyTime);
            Assert.AreEqual(2, flow.RedLights);
            Assert.AreEqual(10f, GameFlow.RedLightPenaltySeconds);
            flow.Restart();
            Assert.AreEqual(0, flow.RedLights);
            flow.OnRedLight();
            Assert.AreEqual(0f, flow.PenaltyTime, "not during the countdown");
        }

        // ---- mesh + layer ---------------------------------------------------------------------------------------

        [Test]
        public void MeshHasALampPerLightFacingTheTrafficAndTheLayerLightsThemByPhase()
        {
            var roads = Crossing();
            var plants = SignalPlacement.Place(Junction(), roads, Tile, null, out _);
            var lamps = new List<LampRef>();
            var (body, glass) = SignalMesh.Build(plants, Key.Origin, _ => 100f, lamps);
            try
            {
                Assert.AreEqual(4 * 3 + 2 + 3, lamps.Count, "four 3-light main heads, a pedestrian head, a left arrow");
                var v = glass.vertices; var n = glass.normals; var t = glass.triangles;
                for (int i = 0; i < t.Length; i += 3)
                {
                    var cr = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                    Assert.Greater(Vector3.Dot(cr, n[t[i]]), 0f, "lamp triangles wind towards their normal (Unity front face)");
                }
                var west = lamps.Find(l => l.Head == plants[0].Poles[0].Heads[0]);
                Assert.AreEqual(-1f, n[west.Start].x, 1e-4, "the westernmost pole's main head looks west, at the eastbound traffic");
                float minY = float.MaxValue; foreach (var p in body.vertices) minY = math.min(minY, p.y);
                Assert.AreEqual(100f - SignMesh.PostSink, minY, 1e-3, "the poles are sunk into the ground");
            }
            finally { Object.DestroyImmediate(body); Object.DestroyImmediate(glass); }

            var root = new GameObject("signals test");
            var layer = new SignalLayer(root.transform, null, _ => 100f);
            try
            {
                double now = 0;
                layer.Clock = () => now;
                layer.SetTile(Key, plants);
                float off = plants[0].Offset;
                now = 5 - off;    // group 0 green, group 1 red
                layer.BuildAll(new Utm33(C.x, C.y));
                Assert.AreEqual(1, layer.BuiltTiles);
                Assert.AreEqual(6, layer.LitLamps, "west and east green; south, its left arrow and north red; the pedestrian head red");
                now = 0.5 - off;  // group 0 red+amber, group 1 red
                layer.BuildAll(new Utm33(C.x, C.y));
                Assert.AreEqual(2 * 2 + 2 + 1 + 1, layer.LitLamps, "red+amber west and east, red south and north, the arrow red, the pedestrians red");
            }
            finally { layer.Dispose(); Object.DestroyImmediate(root); }
        }

        [Test]
        public void FakeSourcesSignalTheFakeRoad()
        {
            var osm = new FakeSources.Osm();
            var g = new RoadGraph();
            g.SetTile(Key, osm.FetchRoads(Key.Bounds, default).Sync(), _ => 100f);
            var set = new FakeSources.Signals { Road = osm }.FetchSignals(Tile, default).Sync();
            var plants = SignalPlacement.Place(set, g, Tile, null, out _);
            Assert.AreEqual(1, plants.Count);
            Assert.AreEqual(2, plants[0].Poles.Count);
            Assert.AreEqual(2, plants[0].Lines.Count);
            Assert.AreEqual(plants[0].Lines[0].Group, plants[0].Lines[1].Group, "both directions of one road: one group");
        }
    }
}

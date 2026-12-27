using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Rally.Core;
using Rally.Gameplay;
using Rally.Geo;
using UnityEngine;

namespace Rally.Tests.Gameplay
{
    /// <summary>The National Tourist Routes and the sights of CHOOSE ROUTE, as committed (owner 2026-12-24): bake/make_tourist_routes.py, sights.json.</summary>
    public class TouristStagesTests
    {
        static string Template(string file) => File.ReadAllText(Path.Combine(Application.dataPath, "WebGLTemplates/Rally", file));

        static double Km(IReadOnlyList<LatLon> line)
        {
            double m = 0;
            for (int i = 1; i < line.Count; i++) m += OsrmRouter.Haversine(line[i - 1], line[i]);
            return m / 1000;
        }

        [Test]
        public void EveryStageOfTheListHasItsRowAndItsLineBothWays()
        {
            var routes = (List<object>)Json.Parse(Template("tourist/routes.json"));
            Assert.AreEqual(18, routes.Count);
            int stages = 0;
            foreach (Dictionary<string, object> r in routes)
            {
                int n = 0;
                foreach (Dictionary<string, object> s in r.Arr("stages"))
                {
                    string id = r.Str("id") + "-" + ++n, text = Template("tourist/" + id + ".txt");
                    var row = TouristStages.Get(id);
                    Assert.IsNotNull(row, id);
                    StringAssert.StartsWith(r.Str("name"), row.Name);
                    Assert.AreEqual((double)s.Arr("a")[0], row.A.Lat, 1e-6, id); Assert.AreEqual((double)s.Arr("b")[1], row.B.Lon, 1e-6, id);
                    foreach (bool back in new[] { false, true })
                    {
                        // The link rounds the ends to 5 decimals: the line found for them starts and ends there, whichever way.
                        var link = ShareLinks.Parse(ShareLinks.Osrm(row.A, row.B, "driving", back)).Value;
                        Assert.AreSame(row, TouristStages.Between(link.A, link.B, out bool reversed), id);
                        Assert.AreEqual(back, reversed, id);
                        var line = TouristStages.Line(text, reversed);
                        Assert.Less(OsrmRouter.Haversine(link.A, line[0]), 60, id + " starts at its start"); Assert.Less(OsrmRouter.Haversine(link.B, line[line.Count - 1]), 60, id + " ends at its end");
                        Assert.AreEqual(s.Num("km"), Km(line), 0.02 * s.Num("km") + 1, id);
                    }
                    stages++;
                }
            }
            Assert.AreEqual(TouristStages.All.Count, stages);
        }

        [Test]
        public void ARouteIsNotFoundForOtherEndsAndABrokenFileIsNoLine()
        {
            var s = TouristStages.All[0];
            Assert.IsNull(TouristStages.Between(s.A, new LatLon(s.B.Lat + 0.001, s.B.Lon), out _));
            Assert.IsNull(TouristStages.Get("1-1"));
            Assert.IsNull(TouristStages.Line("<!DOCTYPE html>\n<html>\n", false), "a 404 page");
            Assert.IsNull(TouristStages.Line("", false));
        }

        [Test]
        public void TheSightsStartOneToThreeKilometresBeforeAndOutOfSight()
        {
            var ids = new HashSet<string>();
            var sights = (List<object>)Json.Parse(Template("sights.json"));
            Assert.AreEqual(51, sights.Count, "the 50 of 2026-12-24 and Espa Bolleland");
            foreach (Dictionary<string, object> s in sights)
            {
                string id = s.Str("id");
                Assert.IsTrue(ids.Add(id), id);
                Assert.IsNotEmpty(s.Str("name")); Assert.IsNotEmpty(s.Str("region")); Assert.IsNotEmpty(s.Str("text"));
                Assert.IsInstanceOf<bool>(s.Get("look"), id);
                Assert.That(s.Num("km"), Is.InRange(0.9, 3.1), id);
                var start = s.Arr("start"); var see = s.Arr("see");
                double d = OsrmRouter.Haversine(new LatLon((double)start[0], (double)start[1]), new LatLon((double)see[0], (double)see[1]));
                Assert.Greater(d, s.Num("r") + 100, id + ": no stamp at the start");
                Assert.That((double)start[2], Is.InRange(0, 360), id);
            }
        }

        [Test]
        public void ASightGetsOneStampWithDateAndCarAndKeepsIt()
        {
            const string sights = "[{\"id\":\"a\",\"name\":\"Bryggen\",\"see\":[60.397,5.323],\"r\":200},{\"id\":\"b\",\"name\":\"Nordkapp\",\"see\":[71.169,25.78],\"r\":500}]";
            var s = new SightStamps(sights, null);
            Assert.IsNull(s.Pass(new LatLon(60.42, 5.32), "2026-12-24", "Volvo 240"), "2.5 km away");
            Assert.AreEqual("Bryggen", s.Pass(new LatLon(60.398, 5.323), "2026-12-24", "Volvo 240"));
            Assert.IsNull(s.Pass(new LatLon(60.398, 5.323), "2026-12-25", "Porsche"), "once");
            var again = new SightStamps(sights, s.Stored());
            Assert.AreEqual(1, again.Count);
            StringAssert.Contains("\"d\":\"2026-12-24\"", again.Stored()); StringAssert.Contains("Volvo 240", again.Stored());
            Assert.AreEqual(0, new SightStamps(sights, "no json").Count);
        }
    }
}

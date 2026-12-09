using NUnit.Framework;
using Rally.Core;
using Rally.Geo;

namespace Rally.Tests.Geo
{
    /// <summary>NVDB 777 Turistveg → the start screen's NATIONAL TOURIST ROUTES (owner 2026-12-08).</summary>
    public class TouristRouteTests
    {
        static System.Collections.Generic.Dictionary<string, object> Route(string name, string status, string wkt) => Json.ParseObject(
            "{\"id\":245582535,\"geometri\":{\"wkt\":\"" + wkt + "\"},\"egenskaper\":[{\"id\":8129,\"verdi\":\"" + name + "\"},{\"id\":8128,\"verdi\":\"" + status + "\"}]}");

        [Test]
        public void ARouteWithAFerryRunsBetweenItsFarthestEnds()
        {
            // Two parts with a ferry gap between them: the stage runs from the first part's start to the second part's end.
            var r = NvdbSource.ParseTouristRoute(Route("Ryfylke", "Nasjonal turistveg",
                "MULTILINESTRING Z ((10000 6600000 5, 13000 6604000 9), (15000 6606000 2, 20000 6618000 30))"));
            Assert.AreEqual("Ryfylke", r.Name);
            Assert.AreEqual(5 + 13, r.LengthKm, 0.01, "3-4-5 km and 5-12-13 km, the gap not counted");
            var a = Proj.ToUtm(r.A); var b = Proj.ToUtm(r.B);
            Assert.AreEqual(10000, System.Math.Min(a.E, b.E), 1.0);
            Assert.AreEqual(20000, System.Math.Max(a.E, b.E), 1.0);
        }

        [Test]
        public void TheRouteLineForTheMapIsThinnedAndKeepsItsEnds()
        {
            // A 3 km straight with a point every 10 m and a second 500 m part: the map line keeps both parts, both ends and
            // about one point per 150 m.
            var sb = new System.Text.StringBuilder("MULTILINESTRING Z ((");
            for (int i = 0; i <= 300; i++) sb.Append(i > 0 ? ", " : "").Append(100000 + i * 10).Append(" 6800000 0");
            sb.Append("), (104000 6800000 0, 104500 6800000 0))");
            var r = NvdbSource.ParseTouristRoute(Route("Test", "Nasjonal turistveg", sb.ToString()));
            Assert.AreEqual(2, r.Line.Count);
            Assert.AreEqual(21, r.Line[0].Count, "0, 150, ..., 3000 m");
            Assert.AreEqual(2, r.Line[1].Count);
            Assert.AreEqual(100000, Proj.ToUtm(r.Line[0][0]).E, 0.5);
            Assert.AreEqual(103000, Proj.ToUtm(r.Line[0][20]).E, 0.5);
            Assert.AreEqual(104500, Proj.ToUtm(r.Line[1][1]).E, 0.5);
        }

        [Test]
        public void FutureRoutesAndBrokenGeometryAreLeftOut()
        {
            Assert.IsNull(NvdbSource.ParseTouristRoute(Route("Ny veg", "Framtidig turistveg", "LINESTRING Z (0 6600000 0, 1000 6600000 0)")));
            Assert.IsNull(NvdbSource.ParseTouristRoute(Route("Tom", "Nasjonal turistveg", "LINESTRING Z (0 6600000 0)")));
            Assert.AreEqual(2, NvdbSource.WktParts("MULTILINESTRING ((0 0, 1 1), (2 2, 3 3, 4 4))").Count);
            Assert.AreEqual(3, NvdbSource.WktParts("LINESTRING Z (0 0 1, 1 1 2, 2 2 3)")[0].Count);
        }
    }
}

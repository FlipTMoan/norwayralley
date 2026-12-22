using NUnit.Framework;
using Rally.Gameplay;
using Rally.Core;

namespace Rally.Tests.Edit
{
    /// <summary>The start screen's route button (owner 2026-12-22): it says what is chosen, an unnamed spot the closest village.</summary>
    public class RouteButtonTests
    {
        [Test]
        public void TheButtonSaysWhatIsChosen()
        {
            Assert.AreEqual("CHOOSE ROUTE", StartChoice.ButtonText(StartChoice.Where.Here, null, "Oslo", null), "nothing chosen");
            Assert.AreEqual("SOGNEFJELLET", StartChoice.ButtonText(StartChoice.Where.Route, "Sognefjellet", "Lom", "Gaupne"), "a named route");
            Assert.AreEqual("MOELV → BRUMUNDDAL", StartChoice.ButtonText(StartChoice.Where.Route, null, "Moelv", "Brumunddal"), "an unnamed route: the places at its ends");
            Assert.AreEqual("MOELV", StartChoice.ButtonText(StartChoice.Where.Route, "", "Moelv", "Moelv"), "a round trip");
            Assert.AreEqual("BEITOSTØLEN", StartChoice.ButtonText(StartChoice.Where.Spot, null, "Beitostølen", null), "an unnamed spot");
        }

        [Test]
        public void TheNearestPlaceComesFromTheMapsPlaces()
        {
            Assert.AreEqual("Lillehammer", PlaceNames.Nearest(new LatLon(61.1168, 10.4650)));
            Assert.AreEqual("Geiranger", PlaceNames.Nearest(new LatLon(62.13, 7.15)), "outside the village: still the closest");
            Assert.AreEqual("Beitostølen", PlaceNames.Nearest(new LatLon(61.26, 8.91)));
            Assert.AreEqual("Grünerløkka", PlaceNames.Nearest(new LatLon(59.9235, 10.7585)), "a city district in a city");
        }

        [Test]
        public void DistanceIsMeasuredInMetresNotDegrees()
        {
            // At 70 N a degree of longitude is a third of a degree of latitude: B is the closer one.
            var places = PlaceNames.Parse("# comment\nA\t70.10\t25.0\nB\t70.0\t25.2\n");
            Assert.AreEqual(2, places.Count);
            Assert.AreEqual("B", PlaceNames.Nearest(places, new LatLon(70.0, 25.0)));
            Assert.IsNull(PlaceNames.Nearest(PlaceNames.Parse(""), new LatLon(60, 10)));
        }
    }
}

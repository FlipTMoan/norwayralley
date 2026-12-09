using NUnit.Framework;
using Rally.Geo;

namespace Rally.Tests.Geo
{
    /// <summary>The log's GITHUB / SOURCES split of downloads (owner 2026-12-09).</summary>
    public class HttpOriginTests
    {
        const string Page = "https://fliptmoan.github.io/norwayralley/unity/?drive=59.9,10.7";

        [Test]
        public void TheBundleNextToTheBuildIsGithubTheServicesAreSources()
        {
            Assert.AreEqual("github", Http.Origin("https://fliptmoan.github.io/norwayralley/data/nvdb/34_827.gtnd?v=abc", Page));
            Assert.AreEqual("github", Http.Origin("../data/manifest.json", Page), "relative: the page's own server");
            Assert.AreEqual("source", Http.Origin("https://nvdbapiles.atlas.vegvesen.no/vegobjekter/api/v4/vegobjekter/96?kartutsnitt=1,2,3,4", Page));
            Assert.AreEqual("source", Http.Origin("https://api.met.no/weatherapi/locationforecast/2.0/complete?lat=61.12&lon=10.47", Page));
            Assert.AreEqual("source", Http.Origin("https://overpass-api.de/api/interpreter", null), "no page (editor): everything is a source");
        }

        [Test]
        public void TheLogShowsHostAndPathWithoutTheQuery()
        {
            Assert.AreEqual("api.met.no/weatherapi/locationforecast/2.0/complete", Http.Short("https://api.met.no/weatherapi/locationforecast/2.0/complete?lat=61.12&lon=10.47"));
            Assert.AreEqual("../data/manifest.json", Http.Short("../data/manifest.json?v=1"));
            Assert.LessOrEqual(Http.Short("https://example.org/" + new string('a', 200)).Length, 81);
        }
    }
}

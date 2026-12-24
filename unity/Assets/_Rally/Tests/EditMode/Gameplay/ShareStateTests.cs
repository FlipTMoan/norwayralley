using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Gameplay;
using Rally.Vehicle;

namespace Rally.Tests.Edit.Gameplay
{
    /// <summary>The share link's state params (ShareLinks.State; unity/README.md "Links"): format, parse, the address bar, old links.</summary>
    public class ShareStateTests
    {
        static readonly LatLon Start = new LatLon(61.2077, 6.5332), Finish = new LatLon(61.4134, 6.737);
        static ShareLinks.Link Osrm => ShareLinks.Parse(ShareLinks.Osrm(Start, Finish, "driving")).Value;

        static ShareLinks.State RoundTrip(in ShareLinks.State s, out string query)
        {
            query = ShareLinks.Compose(Osrm, s);
            var ignored = new List<string>();
            var back = ShareLinks.ParseState(query, ignored);
            CollectionAssert.IsEmpty(ignored, query);
            var link = ShareLinks.Parse(query).Value;   // the stage still reads the same with the state after it
            Assert.AreEqual(ShareLinks.Kind.Osrm, link.Kind, query);
            Assert.AreEqual(Start.Lat, link.A.Lat, 1e-9); Assert.AreEqual(Finish.Lon, link.B.Lon, 1e-9);
            return back;
        }

        [Test]
        public void EveryParamRoundTrips()
        {
            var noon = TimeChoice.Parse("2026-12-24T15:00").Value;
            var s = new ShareLinks.State
            {
                At = new ShareLinks.Spot(new LatLon(61.30001, 6.61234), 271), Car = "volvo240", Tyres = Tyres.Studded, Time = noon,
                Weather = WeatherMode.Overcast, Camera = 3, Manual = true, Sliding = 2, Quality = QualityChoice.Low, Muted = true,
            };
            var back = RoundTrip(s, out var q);
            Assert.AreEqual("?route=osrm:61.2077,6.5332;61.4134,6.737;driving&at=61.30001,6.61234,271&car=volvo240&tyres=studded&t=2026-12-24T15:00&w=overcast&cam=seat&gear=manual&slide=2&quality=low&sound=off", q);
            Assert.AreEqual(61.30001, back.At.Value.Pos.Lat, 1e-9); Assert.AreEqual(6.61234, back.At.Value.Pos.Lon, 1e-9); Assert.AreEqual(271, back.At.Value.Heading.Value, 1e-9);
            Assert.AreEqual("volvo240", back.Car); Assert.AreEqual(Tyres.Studded, back.Tyres);
            Assert.AreEqual(TimeMode.Chosen, back.Time.Value.Mode); Assert.AreEqual(noon.ChosenUtc, back.Time.Value.ChosenUtc);
            Assert.AreEqual(WeatherMode.Overcast, back.Weather); Assert.AreEqual(3, back.Camera); Assert.AreEqual(true, back.Manual);
            Assert.AreEqual(2, back.Sliding); Assert.AreEqual(QualityChoice.Low, back.Quality); Assert.AreEqual(true, back.Muted);
        }

        [Test]
        public void EachValueOfEachParamRoundTrips()
        {
            foreach (var c in Garage.All) Assert.AreEqual(c.Id, RoundTrip(new ShareLinks.State { Car = c.Id }, out _).Car);
            foreach (Tyres t in Enum.GetValues(typeof(Tyres))) Assert.AreEqual(t, RoundTrip(new ShareLinks.State { Tyres = t }, out _).Tyres);
            foreach (WeatherMode w in Enum.GetValues(typeof(WeatherMode))) Assert.AreEqual(w, RoundTrip(new ShareLinks.State { Weather = w }, out _).Weather);
            foreach (WindMode w in new[] { WindMode.Calm, WindMode.Breeze, WindMode.Strong }) Assert.AreEqual(w, RoundTrip(new ShareLinks.State { Wind = w }, out _).Wind);
            Assert.IsNull(RoundTrip(new ShareLinks.State { Weather = WeatherMode.Clear, Wind = WindMode.Auto }, out var plain).Wind);
            StringAssert.DoesNotContain("wind=", plain, "AUTO is not written");
            foreach (bool on in new[] { true, false }) Assert.AreEqual(on, RoundTrip(new ShareLinks.State { Aurora = on }, out _).Aurora);
            StringAssert.DoesNotContain("aurora=", plain);
            foreach (TimeMode m in new[] { TimeMode.Dawn, TimeMode.Noon, TimeMode.Midday, TimeMode.Dusk, TimeMode.Night })
                Assert.AreEqual(m, RoundTrip(new ShareLinks.State { Time = new TimeChoice(m) }, out _).Time.Value.Mode);
            foreach (int cam in new[] { 1, 3 }) Assert.AreEqual(cam, RoundTrip(new ShareLinks.State { Camera = cam }, out _).Camera);
            foreach (bool m in new[] { false, true }) Assert.AreEqual(m, RoundTrip(new ShareLinks.State { Manual = m }, out _).Manual);
            for (int i = 0; i < GripMode.SlideLevels.Length; i++) Assert.AreEqual(i, RoundTrip(new ShareLinks.State { Sliding = i }, out _).Sliding);
            foreach (QualityChoice ql in Enum.GetValues(typeof(QualityChoice))) Assert.AreEqual(ql, RoundTrip(new ShareLinks.State { Quality = ql }, out _).Quality);
            foreach (bool m in new[] { false, true }) Assert.AreEqual(m, RoundTrip(new ShareLinks.State { Muted = m }, out _).Muted);
            var noHeading = RoundTrip(new ShareLinks.State { At = new ShareLinks.Spot(new LatLon(59.9, 10.7), null) }, out var q);
            StringAssert.Contains("&at=59.9,10.7", q); Assert.IsNull(noHeading.At.Value.Heading, "no heading: along the road");
        }

        [Test]
        public void DefaultsOfUnsavedSettingsAreLeftOutAndNumbersRounded()
        {
            var q = ShareLinks.Compose(Osrm, new ShareLinks.State { Time = TimeChoice.Now, Camera = 2, At = new ShareLinks.Spot(new LatLon(61.123456789, 6.987654321), 359.7) });
            Assert.AreEqual("?route=osrm:61.2077,6.5332;61.4134,6.737;driving&at=61.12346,6.98765,0", q, "NOW and CHASE add nothing; 5 decimals; 359.7° is 0");
            Assert.AreEqual("?drive=59.9,10.7", ShareLinks.Compose(ShareLinks.Parse("?drive=59.9,10.7").Value, default));
            Assert.AreEqual("?seed=beef;59.9,10.7&car=porsche", ShareLinks.Compose(ShareLinks.Parse("?seed=beef;59.9,10.7").Value, new ShareLinks.State { Car = "porsche" }));
        }

        [Test]
        public void ValuesNotUnderstoodAreIgnoredAndNamed()
        {
            var ignored = new List<string>();
            var s = ShareLinks.ParseState("?drive=59.9,10.7&at=95,6,0&car=lada&tyres=slicks&t=yesterday&w=sunnyish&cam=drone&gear=cvt&slide=7&quality=ultra&sound=loud&bench&log=debug", ignored);
            Assert.IsNull(s.At); Assert.IsNull(s.Car); Assert.IsNull(s.Tyres); Assert.IsNull(s.Time); Assert.IsNull(s.Weather);
            Assert.IsNull(s.Camera); Assert.IsNull(s.Manual); Assert.IsNull(s.Sliding); Assert.IsNull(s.Quality); Assert.IsNull(s.Muted);
            CollectionAssert.AreEqual(new[] { "at=95,6,0", "car=lada", "tyres=slicks", "t=yesterday", "w=sunnyish", "cam=drone", "gear=cvt", "slide=7", "quality=ultra", "sound=loud" }, ignored,
                "debug flags and the stage keys are not state");
            Assert.IsNull(ShareLinks.ParseSpot("59.9,10.7,north")); Assert.IsNull(ShareLinks.ParseSpot("59.9")); Assert.IsNull(ShareLinks.ParseSpot("1,2,3,4"));
            Assert.AreEqual(90, ShareLinks.ParseSpot("59.9,10.7,-270").Value.Heading.Value, 1e-9, "any turn, kept as 0-360");
            Assert.AreEqual("volvo240", ShareLinks.ParseState("?car=VOLVO240").Car, "ids are not case sensitive");
            Assert.AreEqual(WeatherMode.Fog, ShareLinks.ParseState("?w=fog&w=clear").Weather, "the first of a repeated key counts");
        }

        [Test]
        public void OldLinksStillRead()
        {
            // Links made before the state params (JS game, Unity before 2026-12-11) keep their stage and their t / w / tyres.
            var q = "?route=osrm:61.4134,6.737;61.2077,6.5332;cycling&tyres=studded&t=dusk&w=fog";
            var link = ShareLinks.Parse(q).Value;
            Assert.AreEqual(ShareLinks.Kind.Osrm, link.Kind); Assert.AreEqual("cycling", link.Profile); Assert.AreEqual(61.4134, link.A.Lat, 1e-9);
            var s = ShareLinks.ParseState(q);
            Assert.AreEqual(Tyres.Studded, s.Tyres); Assert.AreEqual(TimeMode.Dusk, s.Time.Value.Mode); Assert.AreEqual(WeatherMode.Fog, s.Weather);
            Assert.AreEqual(s.Tyres, WinterRoads.FromQuery(q)); Assert.AreEqual(s.Weather, WeatherChoice.FromQuery(q)); Assert.AreEqual(s.Time.Value.Mode, TimeChoice.FromQuery(q).Value.Mode);
            Assert.IsNull(ShareLinks.ParseState("?drive=59.025,6.05").Car);
            Assert.AreEqual(ShareLinks.Kind.Osrm, ShareLinks.Parse("?route=osrm:59,6;59.1,6.1;driving&at=59.05,6.05,90").Value.Kind, "at= is not drive=: JS clients still load the route");
        }

        [Test]
        public void AVisitWithoutAStageOrAPositionStartsWhereThePlayerIs_AndItsAddressBarNeverShowsCoordinates()
        {
            // Owner 2026-12-14 (tasks/plan_20261214_start_here.md): settings and debug flags do not count as a chosen start.
            foreach (var q in new[] { "", "?", "?car=volvo240&t=dusk", "?bench&log=debug", "?quality=low&learner=1" }) Assert.IsTrue(ShareLinks.StartsHere(q), q);
            foreach (var q in new[] { "?drive=59.9,10.7", "?seed=beef;59.9,10.7", "?route=osrm:1,2;3,4;driving", "?at=59.9,10.7,90", "?car=porsche&at=59.9,10.7" })
                Assert.IsFalse(ShareLinks.StartsHere(q), q);
            var here = ShareLinks.Parse("?drive=61.11531,10.46623").Value;
            var s = new ShareLinks.State { Car = "porsche", Tyres = Tyres.Winter, Manual = false, Sliding = 1 };
            Assert.AreEqual("?car=porsche&tyres=winter&gear=auto&slide=1", ShareLinks.Compose(here, s, false), "the settings only: no drive=, no at=");
            Assert.AreEqual("", ShareLinks.Compose(here, default, false));
            Assert.AreEqual("?car=porsche&tyres=winter&gear=auto&slide=1&bench", ShareLinks.Address("?drive=59.9,10.7&bench", ShareLinks.Compose(here, s, false)),
                "an old stage in the bar goes too");
            Assert.AreEqual("?drive=61.11531,10.46623&car=porsche&tyres=winter&gear=auto&slide=1", ShareLinks.Compose(here, s), "a link with a stage keeps it");
        }

        [Test]
        public void TheAddressBarReplacesTheGamesKeysAndKeepsTheRest()
        {
            string current = "?route=osrm:1,2;3,4;driving&gl=webgl2&t=dusk&log=debug&at=1,2,3&quality=low&bench&car=mv6";
            Assert.AreEqual("?drive=59.9,10.7&car=porsche&gl=webgl2&log=debug&quality=low&bench", ShareLinks.Address(current, "?drive=59.9,10.7&car=porsche"));
            Assert.AreEqual("?drive=1,2", ShareLinks.Address("", "?drive=1,2"));
            Assert.AreEqual("?route=osrm:1,2;3,4;driving&gl=webgl2&log=debug&at=1,2,3&quality=low&bench&car=mv6", ShareLinks.Without(current, "t"));
            Assert.AreEqual("?drive=1,2&bench", ShareLinks.Without("?drive=1,2&quality=low&bench", "quality"));
            Assert.AreEqual("", ShareLinks.Without("?sound=off", "sound"));
        }

        [Test]
        public void HeadingsAreTrueNorthAndRoundTripThroughTheGridYaw()
        {
            // Bergen lies ~10° west of UTM 33's central meridian: true north is ~8° off grid north there.
            var bergen = new LatLon(60.39, 5.32);
            Assert.Greater(Math.Abs(ShareLinks.GridYaw(bergen, 0) * 180 / Math.PI), 5.0, "meridian convergence is applied");
            foreach (var p in new[] { bergen, new LatLon(69.65, 18.96), new LatLon(59.91, 10.75) })
                foreach (double h in new[] { 0.0, 45, 90, 181, 270, 359 })
                {
                    double back = ShareLinks.TrueHeading(Proj.ToUtm(p), ShareLinks.GridYaw(p, h));
                    Assert.AreEqual(0, Math.Abs(((back - h) % 360 + 540) % 360 - 180), 0.05, $"{p} heading {h}");
                }
        }
    
        [Test]
        public void ANumberThatIsNoneIsNoPlace()
        {
            foreach (var bad in new[] { "NaN,NaN", "NaN,6", "59,NaN", "Infinity,6", "59,-Infinity", "91,6", "59,181", "1e400,6" })
            {
                Assert.IsNull(ShareLinks.ParsePair(bad), bad); Assert.IsNull(ShareLinks.Parse("?drive=" + bad), bad); Assert.IsNull(ShareLinks.ParseSpot(bad), bad);
                Assert.IsNull(ShareLinks.Parse("?route=osrm:59.1,6.1;" + bad + ";driving"), bad); Assert.IsNull(ShareLinks.Parse("?seed=1f;" + bad), bad);
            }
            Assert.IsNull(ShareLinks.ParseSpot("59,6,NaN"));
            // "NaN" is a number to one runtime and none to another: off or the default, never NaN.
            foreach (float d in new[] { Fireworks.DensityByQuery("?fireworks=NaN"), GameController.BirdDensity("?birds=NaN"), GameController.WhaleDensity("?whales=NaN") }) Assert.IsTrue(d == 0f || d == 1f, d.ToString());
            Assert.AreEqual(2f, Precipitation.FromQuery("?precip=rain,Infinity").Value.mmH);
        }

        [Test]
        public void RoomCode_RidesOnTheShareLink_AndReadsBack()
        {
            var link = ShareLinks.Parse(ShareLinks.Drive(new LatLon(61.115, 10.466))).Value;
            var q = ShareLinks.Compose(link, new ShareLinks.State { Room = "KQ7P" });
            StringAssert.Contains("&room=KQ7P", q);
            Assert.AreEqual("KQ7P", ShareLinks.ParseState(q).Room);
            Assert.AreEqual("KQ7P", ShareLinks.ParseState("?drive=61.1,10.4&room=kq7p").Room, "lower case is normalised");
            var ignored = new System.Collections.Generic.List<string>();
            Assert.IsNull(ShareLinks.ParseState("?room=x!", ignored).Room);
            Assert.AreEqual(1, ignored.Count, "a code too short is said, not used");
            Assert.IsNull(ShareLinks.Compose(link, new ShareLinks.State()).Contains("room=") ? "room" : null, "no room: no key");
        }
}
}

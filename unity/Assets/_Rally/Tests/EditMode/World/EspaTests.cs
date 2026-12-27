using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Gameplay;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>Espa Bolleland (owner 2026-12-27, World/Shops/EspaBolleland): one station, St1, dressed as itself, clear of the roads there; and the bun for who stops.</summary>
    public class EspaTests
    {
        /// <summary>The station's point; the map's outlines and roads round it (© OpenStreetMap contributors, ODbL, extract of 2026-12-08) are metres from it.</summary>
        static readonly Utm33 Point = new Utm33(294804.0, 6719865.5);
        static readonly TileKey Key = TileKey.At(TileKind.Coarse, Point);
        const float Level = 169f;

        static List<Utm33> Pts(params double[] xy) { var l = new List<Utm33>(); for (int i = 0; i < xy.Length; i += 2) l.Add(Point + new double2(xy[i], xy[i + 1])); return l; }
        static Building House(long id, string kind, params double[] xy) => new Building { Id = id, Polygon = Pts(xy), Tags = new Dictionary<string, string> { { "building", kind } } };
        static RoadWay Way(long id, string kind, string oneway, params double[] xy)
        {
            var w = new RoadWay { Id = id }; w.Tags["highway"] = kind; if (oneway != null) w.Tags["oneway"] = oneway;
            w.Nodes.AddRange(Pts(xy));
            return w;
        }

        sealed class World : IShopWorld
        {
            public Features Features = new Features();
            public BuildingSet Set = new BuildingSet();
            public readonly List<FootprintBox> Boxes = new List<FootprintBox>();
            readonly RoadGraph roads = new RoadGraph();
            public World()
            {
                Features.Buildings.Add(House(EspaBolleland.Shop, "retail", -10.0, -12.8, 0.6, -16.1, -0.2, -18.7, 7.3, -21.4, 8.4, -18.3, 7.7, -18.3, 14.1, 2.3, 8.5, 4.0, 10.4, 10.1, -1.7, 13.9, -4.1, 6.5, -5.5, 1.6, -7.9, -6.3));
                Features.Buildings.Add(House(EspaBolleland.Roof, "roof", -4.1, 6.5, -16.0, 9.8, -22.5, -11.7, -15.3, -13.9, -12.6, -4.6, -7.9, -6.3));
                Features.Shops.Add(new ShopPlace { Id = EspaBolleland.Station, Kind = ShopKind.Fuel, Pos = Point, Name = "St1 Espa", Brand = "St1", Hours = "24/7", Diesel = true, Petrol95 = true });
                Set.Landmarks.Add(new StaveChurchPiece { Id = EspaBolleland.Shop, Top = Level + EspaBolleland.StripTo });
                Set.Landmarks.Add(new StaveChurchPiece { Id = EspaBolleland.Roof, Top = Level + Buildings.CanopyClearance + Buildings.CanopySlab });
                // As Buildings adds them: the box along the shop's long side, and the roof's own.
                Boxes.Add(new FootprintBox { Centre = EspaBolleland.Anchor, Yaw = math.atan2(-0.297f, -0.955f), HalfLength = 14.6f, HalfWidth = 9.5f, Height = 4.2f });
                var d = new RoadGraphData();
                d.Ways.AddRange(new[]
                {
                Way(29342085, "service", "yes", -26.8, -13.7, -31.2, -26.4, -27.6, -31.5, -11.8, -36.0, -8.8, -33.9, -6.0, -23.8, -7.6, -20.6, -26.8, -13.7),
                Way(32851089, "unclassified", null, 30.5, -7.6, 33.8, -18.9, 38.6, -31.7, 42.0, -45.7, 44.7, -60.1, 46.5, -74.5, 48.1, -88.9, 48.4, -102.8, 50.0, -131.4, 52.8, -159.7),
                Way(236293444, "motorway_link", "yes", -111.7, -178.0, -86.3, -113.4, -35.5, 9.6, -26.7, 30.1, -18.5, 51.0, -16.3, 57.6, -16.1, 65.2, -17.5, 72.4, -19.3, 81.9, -20.6, 91.3, -19.8, 97.6, -19.3, 102.4),
                Way(271583305, "unclassified", null, 16.6, 37.0, 14.4, 46.0, 14.1, 55.0, 15.7, 63.4, 19.8, 78.8, 21.6, 86.7, 21.5, 96.1),
                Way(310358687, "motorway", "yes", -100.6, -128.7, -76.7, -57.7, -35.0, 65.4),
                Way(842302321, "service", null, -26.8, -13.7, -19.1, 9.6, -3.4, 26.1, 11.8, 34.1, 16.6, 37.0),
                Way(912906491, "unclassified", null, 30.5, -7.6, 16.6, 37.0),
                Way(912906493, "service", null, 30.5, -7.6, 26.0, -28.3, 20.4, -41.8, 15.6, -52.7, 15.9, -71.9),
                Way(1085850799, "unclassified", null, 84.1, 34.5, 77.4, 28.6, 64.9, 17.3, 50.8, 6.0, 41.2, -1.0, 30.5, -7.6),
                });
                roads.SetTile(Key, d, _ => Level);
            }
            public Features FeaturesAt(Utm33 p) => Features;
            public BuildingSet BuildingsAt(Utm33 p) => Set;
            public float Ground(Utm33 p) => Level;
            public IRoadQuery Roads => roads;
            public void Houses(Bounds25833 b, List<FootprintBox> output) => output.AddRange(Boxes);
        }

        static (World w, ShopMesh m, ShopStats st, Dictionary<string, SignDesign> faces) Built()
        {
            var w = new World(); var m = new ShopMesh(); var st = new ShopStats(); var faces = new Dictionary<string, SignDesign>();
            SignAtlas.Face Face(SignDesign d) { faces[SignAtlas.KeyOf(d)] = d; return new SignAtlas.Face { Design = d, Page = 0 }; }
            ShopLayer.Build(Key, w.Features, w.Set, w, w.Boxes, Face, m, st, 400, Point, new DateTime(2026, 12, 27, 2, 0, 0));
            return (w, m, st, faces);
        }

        [Test]
        public void OneStationSt1DressedAsEspaAndClearOfTheRoads()
        {
            var (w, m, st, faces) = Built();
            Assert.AreEqual(1, st.Stations); Assert.AreEqual(1, st.MappedCanopies); Assert.AreEqual(1, st.MappedBands);
            Assert.AreEqual(0, st.GeneratedCanopies + st.Kiosks + st.Forecourts, "the map's roof and shop, never a second one");
            Assert.AreEqual(0, st.CountOnRoads(w.Roads), "nothing solid on a road or its shoulder");
            Assert.AreEqual(0, st.Closed, "open all night");
            Assert.AreEqual(1, st.Pylons);
            var pumps = st.Solids.FindAll(s => s.Size.x == ShopRules.PumpSize.x);
            Assert.AreEqual(4, pumps.Count);
            foreach (var p in pumps) Assert.Greater(p.Size.y, 1.8f, "a pump stands as tall as a man, it does not lie down (until 2026-12-27 at every station)");
            Assert.AreEqual(1, st.Placed.FindAll(p => EspaBolleland.DistanceToShop(p.p) > 20f).Count, "the price pylon out by the E6");
            Assert.AreEqual("St1", ShopBrands.Of("St1", "St1 Espa").Key);
            foreach (var want in new[] { "espa:edge", "espa:st1", "espa:24t", "espa:fascia", "espa:board", "espa:window", "espa:poster", "espa:sill:ESPA BOLLER", "espa:sill:VELKOMMEN TIL" })
                Assert.IsTrue(new List<string>(faces.Keys).Exists(k => k.StartsWith(want + "@")), want);
            Assert.IsFalse(new List<string>(faces.Keys).Exists(k => k.StartsWith("fuel:band")), "not the chain's ordinary edge as well");
            foreach (var s in st.Solids) Assert.Less(math.abs(s.Pos.y - s.Size.y / 2 - Level), 0.2f, "stands on the ground");
        }

        [Test]
        public void TheSignsAreOnTheirWallsAndFaceOut()
        {
            var (_, m, _, _) = Built();
            var o = (float2)(EspaBolleland.Anchor - new double2(Key.Origin.E, Key.Origin.N));
            int front = 0, north = 0;
            for (int i = 0; i < m.V.Count; i++)
            {
                if (m.C[i].a < 0.5f || m.V[i].y > Level + 4f) continue;   // lettered faces below the roof's edge
                var at = new float2(m.V[i].x, m.V[i].z) - o; var n = (float3)m.N[i];
                float d = SignCanvas.PolygonDistance(EspaBolleland.Outline, at);
                if (d > 2f) continue;                                     // the price pylon, the pumps' roof
                Assert.Greater(d, 0.02f, "no sign in the wall");
                Assert.Greater(SignCanvas.PolygonDistance(EspaBolleland.Outline, at + n.xz * 0.2f), d + 0.1f, "faces away from the shop");
                if (n.x < -0.9f) front++; else if (n.z > 0.9f) north++; else Assert.Fail("a sign on another wall");
            }
            Assert.AreEqual(4, north, "the board alone on the north wall");
            Assert.Greater(front, 30);
        }

        [Test]
        public void ThePlaceIsSmall()
        {
            var (_, m, _, faces) = Built();
            // A vertex: position, normal, colour, uv. The limit for the place is 0.3 MB with its people.
            int bytes = m.Vertices * (12 + 12 + 16 + 8);
            foreach (var t in m.Tris.Values) bytes += t.Count * 2;
            Assert.Less(bytes, 100_000);
            double px = 0;
            foreach (var d in faces.Values) px += (d.WidthMm * SignAtlas.PxPerMm + 2 * SignAtlas.Gutter) * (d.HeightMm * SignAtlas.PxPerMm + 2 * SignAtlas.Gutter);
            Assert.Less(px / ((double)SignAtlas.PageSize * SignAtlas.PageSize), 0.1, "of one sign page");
            TestContext.WriteLine($"espa: {m.Vertices} vertices, {bytes} bytes, {px:0} px of signs");
        }

        [Test]
        public void ThePlaceIsFoundOnlyWhereTheHousesDrewTheShop()
        {
            var w = new World(); w.Set.Landmarks.Clear();
            var st = new ShopStats(); var m = new ShopMesh();
            ShopLayer.Build(Key, w.Features, w.Set, w, w.Boxes, _ => null, m, st, 400, Point);
            Assert.AreEqual(1, st.Stations); Assert.AreEqual(0, st.MappedBands, "no signs in the air");
        }

        [Test]
        public void WhoStopsByTheShopGetsOneBunAVisit()
        {
            var b = new BunStop("2");
            Assert.AreEqual(2, b.Count, "kept from before");
            Assert.AreEqual(0, new BunStop("nonsense").Count); Assert.AreEqual(0, new BunStop(null).Count);
            for (int i = 0; i < 40; i++) Assert.IsFalse(b.Step(0.25f, 5f, 8f), "driving by");
            for (int i = 0; i < 40; i++) Assert.IsFalse(b.Step(0.25f, EspaBolleland.BunNearM + 1f, 0f), "stopped too far away");
            int bought = 0;
            for (int i = 0; i < 7; i++) if (b.Step(0.25f, 5f, 0f)) bought++;
            Assert.AreEqual(0, bought, "not before 2 s");
            for (int i = 0; i < 200; i++) if (b.Step(0.25f, 5f, 0f)) bought++;
            Assert.AreEqual(1, bought); Assert.AreEqual(3, b.Count); Assert.AreEqual("ESPA BOLLER: BUN NO. 3", b.Says);
            b.Step(0.25f, 5f, 3f);
            for (int i = 0; i < 20; i++) Assert.IsFalse(b.Step(0.25f, 5f, 0f), "moved up a little: the same visit");
            b.Step(0.25f, BunStop.AwayM + 1f, 20f);
            for (int i = 0; i < 9; i++) if (b.Step(0.25f, 5f, 0f)) bought++;
            Assert.AreEqual(2, bought, "back again");
        }

        [Test]
        public void ThePumpsAreNearEnoughForABunAndTheRoadsAreNot()
        {
            Assert.Less(EspaBolleland.DistanceToShop(Point), 0f, "the map's point lies in the shop");
            float Near(double x, double y) => EspaBolleland.DistanceToGrounds(Point + new double2(x, y));
            Assert.Less(Near(-14, -2), 0f, "at the pumps");
            Assert.Less(Near(-19.1, 9.6), EspaBolleland.BunNearM, "in the lane outside the pumps"); Assert.Less(Near(-26.8, -13.7), EspaBolleland.BunNearM);
            Assert.Less(Near(6, 20), EspaBolleland.BunNearM, "parked under the board");
            foreach (var (x, y) in new[] { (30.5, -7.6), (16.6, 37.0), (24.0, 13.0), (33.8, -18.9) }) Assert.Greater(Near(x, y), EspaBolleland.BunNearM + 1f, "on Falletvegen");
            foreach (var (x, y) in new[] { (-35.5, 9.6), (-45.0, -13.0), (-26.7, 30.1) }) Assert.Greater(Near(x, y), EspaBolleland.BunNearM + 1f, "on the slip road, 5 m below");
            var seller = EspaBolleland.AtFront(EspaBolleland.StandAt, 0.55f);
            Assert.That(EspaBolleland.DistanceToShop(seller), Is.InRange(0.5f, 0.6f), "behind her stand, before the wall");
        }
    }
}

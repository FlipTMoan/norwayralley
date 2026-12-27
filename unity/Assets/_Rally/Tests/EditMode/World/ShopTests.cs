using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>Petrol stations and shop signs from OSM (tasks/plan_20261221_shops_fuel.md): tag reading, the building match, the placement
    /// rules (nothing on a road, nothing in a house, nothing twice), the sign budget, and one tile's build on a fake world.</summary>
    public class ShopTests
    {
        static readonly TileKey Key = new TileKey(TileKind.Coarse, 50, 3300);
        static Utm33 At(double e, double n) => Key.Origin + new double2(e, n);

        /// <summary>One straight road (half 3 m) along N = origin + <see cref="RoadN"/>, flat ground at 100 m.</summary>
        sealed class World : IShopWorld, IRoadQuery
        {
            public const double RoadN = 1000;
            public const float Half = 3f;
            public readonly List<FootprintBox> Boxes = new List<FootprintBox>();
            public Features Features = new Features();
            public BuildingSet Set = new BuildingSet();
            public Features FeaturesAt(Utm33 p) => Features;
            public BuildingSet BuildingsAt(Utm33 p) => Set;
            public float Ground(Utm33 p) => 100f;
            public IRoadQuery Roads => this;
            public void Houses(Bounds25833 b, List<FootprintBox> output) => output.AddRange(Boxes);
            public int Version => 0;
            public bool Nearest(Utm33 p, double limit, out RoadHit hit)
            {
                double n0 = Key.Origin.N + RoadN, d = math.abs(p.N - n0);
                hit = new RoadHit { Distance = d, Point = new double2(p.E, n0), Tangent = new double2(1, 0), Half = Half };
                return d <= limit;
            }
            public bool Nearest(Utm33 p, double limit, RoadLayer layer, out RoadHit hit) => Nearest(p, limit, out hit);
            public bool AnyNear(Utm33 p, double limit) => Nearest(p, limit, out _);
            public int BridgeSegmentCount => 0;
            public int TunnelSegmentCount => 0;
            public void TunnelSegmentsNear(Utm33 p, double radius, List<TunnelPiece> output) { }
            public void CollectCarveSegments(Bounds25833 b, Utm33 origin, List<CarveSegment> output) { }
            public void PointsNear(Utm33 p, double radius, List<Utm33> output) { }
            public double CellSize => 48;
        }

        static ShopPlace Fuel(Utm33 p, long id = 1, string name = "Bensin Nord") => new ShopPlace { Id = id, Kind = ShopKind.Fuel, Pos = p, Name = name };

        static Building Square(long id, Utm33 sw, double size, Dictionary<string, string> tags = null)
        {
            var b = new Building { Id = id, Tags = tags ?? new Dictionary<string, string> { { "building", "retail" } } };
            b.Polygon.Add(sw); b.Polygon.Add(sw + new double2(size, 0)); b.Polygon.Add(sw + new double2(size, size)); b.Polygon.Add(sw + new double2(0, size));
            return b;
        }

        [Test]
        public void TagsAreReadIntoPlaces()
        {
            var shop = ShopParse.Make(5, new Dictionary<string, string> { { "rally:kind", "shop" }, { "shop", "bakery" }, { "name", "Bakeriet" }, { "opening_hours", "Mo-Fr 07:00-17:00" } }, new List<Utm33> { At(1, 1) });
            Assert.AreEqual(ShopKind.Shop, shop.Kind);
            Assert.AreEqual("bakery", shop.Type);
            Assert.AreEqual("Bakeriet", shop.SignText);
            Assert.AreEqual("Mo-Fr 07:00-17:00", shop.Hours);
            var brandOnly = ShopParse.Make(6, new Dictionary<string, string> { { "rally:kind", "fuel" }, { "brand", "Kjede" }, { "fuel:diesel", "yes" } }, new List<Utm33> { At(1, 1) });
            Assert.AreEqual("Kjede", brandOnly.SignText, "no name: the brand as plain text");
            Assert.IsTrue(brandOnly.Diesel);
            var area = ShopParse.Make(7, new Dictionary<string, string> { { "rally:kind", "fuel" }, { "rally:building", "yes" } }, new List<Utm33> { At(0, 0), At(10, 0), At(10, 10), At(0, 10) });
            Assert.IsNotNull(area.Outline);
            Assert.IsTrue(area.OutlineIsBuilding);
            Assert.AreEqual(5, area.Pos.E - Key.Origin.E, 1e-6, "an outline's point is its middle");
            Assert.IsNull(area.SignText, "no name, no brand: no sign");
            Assert.IsNull(ShopParse.Make(8, new Dictionary<string, string> { { "rally:kind", "cafe" } }, new List<Utm33> { At(1, 1) }));
            Assert.IsNull(ShopParse.Make(9, new Dictionary<string, string> { { "rally:kind", "shop" } }, new List<Utm33>()));
        }

        [Test]
        public void ShopsTagTheBuildingTheyAreIn()
        {
            var f = new Features();
            var inside = Square(1, At(100, 100), 20);
            var other = Square(2, At(200, 100), 20);
            f.Buildings.Add(inside); f.Buildings.Add(other);
            for (int k = 0; k < 5; k++) f.Shops.Add(new ShopPlace { Id = 10 + k, Kind = ShopKind.Shop, Pos = At(105 + k, 110), Name = "Butikk " + (k % 4) });
            f.Shops.Add(new ShopPlace { Id = 20, Kind = ShopKind.Shop, Pos = At(150, 110), Name = "Ute" });        // in no building
            f.Shops.Add(new ShopPlace { Id = 21, Kind = ShopKind.Shop, Pos = At(205, 110) });                     // no name: no sign
            ShopParse.TagBuildings(f);
            var names = inside.Tags[ShopParse.ShopTag].Split('\n');
            Assert.AreEqual(ShopParse.MaxPerBuilding, names.Length, "at most three names a building");
            Assert.AreEqual(names.Length, new HashSet<string>(names).Count, "each name once");
            Assert.IsFalse(other.Tags.ContainsKey(ShopParse.ShopTag));
            ShopParse.TagBuildings(f);
            Assert.AreEqual(ShopParse.MaxPerBuilding, inside.Tags[ShopParse.ShopTag].Split('\n').Length, "tagging twice changes nothing");
        }

        [Test]
        public void AStationsShopGetsTheStationsNameWhenItHasNone()
        {
            Dictionary<string, string> Tags(string building, string type = null)
            {
                var t = new Dictionary<string, string> { { "building", building } };
                if (type != null) t[BundleSource.TypeTag] = type + " G 0 0";
                return t;
            }
            var f = new Features();
            var roof = Square(1, At(100, 100), 20, Tags("roof"));                 // the pumps' roof: the point lies under it
            var shop = Square(2, At(125, 100), 15, Tags("retail", "323"));        // the register: a petrol station
            var house = Square(3, At(100, 125), 10, Tags("house", "111"));
            var named = Square(4, At(300, 100), 15, Tags("retail"));              // the point in a building with a mapped shop
            var alone = Square(5, At(500, 100), 15, Tags("retail"));              // a shop near a station: nobody says it is the station's
            f.Buildings.AddRange(new[] { roof, shop, house, named, alone });
            var st1 = Fuel(At(110, 110), 10, "St1 Nord"); st1.Brand = "St1"; st1.Hours = "24/7";
            f.Shops.Add(st1);
            f.Shops.Add(Fuel(At(305, 105), 11, "Stasjonen"));
            f.Shops.Add(new ShopPlace { Id = 12, Kind = ShopKind.Shop, Pos = At(310, 110), Name = "Kiosken" });
            f.Shops.Add(Fuel(At(490, 105), 13, "Automat"));
            f.Shops.Add(new ShopPlace { Id = 14, Kind = ShopKind.Charging, Pos = At(505, 105), Name = "Lader" });
            Assert.AreEqual(2, ShopParse.TagBuildings(f));
            Assert.AreEqual("St1 Nord", shop.Tags[ShopParse.ShopTag]); Assert.AreEqual("St1", shop.Tags[ShopParse.BrandTag]); Assert.AreEqual("24/7", shop.Tags[ShopParse.HoursTag]);
            Assert.AreEqual("Kiosken", named.Tags[ShopParse.ShopTag], "a shop with a name keeps it");
            foreach (var b in new[] { roof, house, alone }) Assert.IsFalse(b.Tags.ContainsKey(ShopParse.ShopTag), "building " + b.Id);
        }

        [Test]
        public void AMappedShopIsAShopfrontOverTheRegister()
        {
            var tags = new Dictionary<string, string> { { "building", "house" }, { ShopParse.ShopTag, "Kiosken" } };
            Assert.AreEqual(FacadeUse.ShopFront, Facade.For(HouseKind.Detached, HouseEra.Pre1950, tags, 4.5f, 1));
            Assert.AreEqual(FacadeUse.Plain, Facade.For(HouseKind.Barn, HouseEra.Pre1950, tags, 4.5f, 1), "not on a barn");
            Assert.AreEqual(FacadeUse.Plain, Facade.For(HouseKind.Detached, HouseEra.Pre1950, tags, 3f, 1), "not under a shop storey's height");
            Assert.AreEqual(FacadeUse.Plain, Facade.For(HouseKind.Detached, HouseEra.Pre1950, new Dictionary<string, string> { { "building", "house" } }, 4.5f, 1));
        }

        [Test]
        public void OneStationPerSpotAndTheOutlineFirst()
        {
            var pt = Fuel(At(100, 100), 1);
            var area = Fuel(At(110, 100), 2); area.Outline = new List<Utm33> { At(100, 90), At(120, 90), At(120, 110), At(100, 110) };
            var far = Fuel(At(300, 100), 3);
            var keep = ShopRules.Stations(new List<ShopPlace> { pt, area, far, new ShopPlace { Id = 4, Kind = ShopKind.Shop, Pos = At(100, 100) } });
            Assert.AreEqual(2, keep.Count);
            Assert.AreSame(area, keep[0]);
            Assert.AreSame(far, keep[1]);
        }

        [Test]
        public void AGeneratedCanopyStandsBesideTheRoadAndOutOfHouses()
        {
            var w = new World();
            var s = Fuel(At(500, World.RoadN + 20));
            Assert.IsTrue(ShopRules.GeneratedCanopy(s, w, w.Boxes, out var c));
            float edge = World.Half + RoadConstants.ShoulderOf(World.Half);
            Assert.Greater(c.Centre.N - (Key.Origin.N + World.RoadN), edge + c.HalfDepth, "on the station's side, beyond the shoulder");
            foreach (var p in ShopRules.Footprint(c, 0)) Assert.IsTrue(SightRules.ClearOfRoads(w, p, 0), "no corner on the road");
            // a house where it would stand: it slides along the road
            var mid = new double2(c.Centre.E, c.Centre.N);
            w.Boxes.Add(new FootprintBox { Centre = mid, Yaw = 0, HalfLength = 6, HalfWidth = 6, Height = 6 });
            Assert.IsTrue(ShopRules.GeneratedCanopy(s, w, w.Boxes, out var c2));
            Assert.Greater(math.abs(c2.Centre.E - c.Centre.E), 10, "slid along the road");
            foreach (var p in ShopRules.Footprint(c2, 0)) Assert.IsTrue(SightRules.ClearOfHouses(w.Boxes, p, 0));
            // no road near: none
            Assert.IsFalse(ShopRules.GeneratedCanopy(Fuel(At(500, World.RoadN + 500)), w, w.Boxes, out _));
        }

        [Test]
        public void AStationIsBuiltWithNothingOnTheRoad()
        {
            var w = new World();
            w.Features.Shops.Add(Fuel(At(500, World.RoadN + 20), 1));
            w.Features.Shops.Add(Fuel(At(520, World.RoadN + 10), 2));                       // the same station again
            w.Features.Shops.Add(Fuel(At(900, World.RoadN), 3, "På vegen"));                // mapped on the road's line
            w.Features.Shops.Add(new ShopPlace { Id = 4, Kind = ShopKind.Charging, Pos = At(700, World.RoadN + 1) });   // on the road: left out
            w.Features.Shops.Add(new ShopPlace { Id = 5, Kind = ShopKind.Charging, Pos = At(700, World.RoadN + 30) });
            var m = new ShopMesh(); var st = new ShopStats();
            ShopLayer.Build(Key, w.Features, w.Set, w, w.Boxes, null, m, st, 400, Key.Origin);
            Assert.AreEqual(2, st.Stations);
            Assert.AreEqual(1, st.Duplicates);
            Assert.AreEqual(2, st.GeneratedCanopies);
            Assert.AreEqual(2, st.Pylons);
            Assert.GreaterOrEqual(st.Islands, 2);
            Assert.AreEqual(1, st.Chargers);
            Assert.AreEqual(0, st.CountOnRoads(w), "no solid on a road or its shoulder");
            Assert.AreEqual(0, st.CanopiesInHouses);
            Assert.AreEqual(2, st.Forecourts, "a paved forecourt under every generated canopy");
            Assert.AreEqual(2, st.Kiosks, "a kiosk behind it where no house stands near");
            Assert.Greater(m.Vertices, 0);
        }

        [Test]
        public void OpeningHoursAreRead()
        {
            var mon = new System.DateTime(2026, 12, 21, 10, 0, 0);   // a Monday
            Assert.AreEqual(true, OpeningHours.Open("24/7", mon));
            Assert.AreEqual(true, OpeningHours.Open("Mo-Fr 07:00-23:00; Sa,Su 09:00-21:00", mon));
            Assert.AreEqual(false, OpeningHours.Open("Mo-Fr 07:00-09:00; Sa 10:00-16:00", mon));
            Assert.AreEqual(false, OpeningHours.Open("Mo-Sa 08:00-20:00; Mo off", mon), "a later rule replaces the day");
            Assert.AreEqual(true, OpeningHours.Open("Mo-Fr 08:00-20:00, Sa 10:00-18:00", mon), "rules split by a comma");
            Assert.AreEqual(true, OpeningHours.Open("Su 20:00-02:00", mon.AddHours(-9)), "past midnight from Sunday");
            Assert.AreEqual(false, OpeningHours.Open("Mo-Su 06:00-24:00", mon.AddHours(-9)));
            Assert.IsNull(OpeningHours.Open(null, mon));
            Assert.IsNull(OpeningHours.Open("by appointment", mon));
        }

        [Test]
        public void AChainIsKnownByItsBrandOrItsOwnName()
        {
            string Key(string brand, string name) => ShopBrands.Of(brand, name)?.Key;
            Assert.AreEqual("Rema 1000", Key("Rema 1000", "Rema 1000 Bogstadveien"));
            Assert.AreEqual("Circle K", Key(null, "Circle K Bjerke"), "a name only the chain has");
            Assert.AreEqual("Obs Bygg", Key(null, "Obs Bygg Alnabru"), "the longest name first");
            Assert.AreEqual("Volkswagen", Key("Volkswagen;Skoda", "Møller Bil"), "the first of several brands");
            Assert.AreEqual("Extra", Key("Extra", "Coop Extra Vestby"));
            Assert.IsNull(Key(null, "Extra leker"), "an everyday word is no chain without its OSM brand");
            Assert.IsNull(Key(null, "Power Yoga"));
            Assert.IsNull(Key(null, "Esson Frisør"), "whole words only");
            Assert.IsNull(Key(null, "Agnar Hagen"), "a local shop: the neutral plate");
            Assert.IsNull(Key(null, null));
        }

        [Test]
        public void EveryChainsNameCanBeReadOnItsPlate()
        {
            float Lum(UnityEngine.Color c) { var l = c.linear; return 0.2126f * l.r + 0.7152f * l.g + 0.0722f * l.b; }
            Assert.Greater(ShopBrands.All.Count, 100);
            foreach (var b in ShopBrands.All)
            {
                float p = Lum(b.Plate), t = Lum(b.Letters);
                Assert.Greater((math.max(p, t) + 0.05f) / (math.min(p, t) + 0.05f), 2.4f, b.Key);
            }
        }

        [Test]
        public void ThePylonShowsFuelTypesNotPrices()
        {
            var s = Fuel(At(0, 0), 1);
            s.Diesel = true; s.Hvo = true;
            var rows = ShopRules.FuelTypes(s, true);
            CollectionAssert.AreEqual(new[] { "DIESEL", "HVO100", "EL" }, rows);
            CollectionAssert.AreEqual(new[] { "95", "DIESEL" }, ShopRules.FuelTypes(Fuel(At(0, 0), 2), false), "95 and diesel when none is mapped");
            foreach (var r in rows) StringAssert.DoesNotContain(",", r);
        }

        [Test]
        public void AMappedCanopyIsUsedNotASecondOne()
        {
            var w = new World();
            var roof = Square(77, At(500, World.RoadN + 15), 12, new Dictionary<string, string> { { "building", "roof" } });
            w.Features.Buildings.Add(roof);
            w.Features.Shops.Add(Fuel(At(505, World.RoadN + 30)));
            var st = new ShopStats();
            ShopLayer.Build(Key, w.Features, w.Set, w, w.Boxes, null, new ShopMesh(), st, 400, Key.Origin);
            Assert.AreEqual(1, st.MappedCanopies);
            Assert.AreEqual(0, st.GeneratedCanopies);
            Assert.AreEqual(0, st.CountOnRoads(w));
            Assert.AreEqual(0, st.MappedBands, "no roof drawn, no edge in the air");
        }

        [Test]
        public void AMappedCanopyHasItsChainsEdgeAndOtherRoofsHaveNone()
        {
            var tags = new Dictionary<string, string> { { "building", "roof" } };
            var w = new World();
            w.Features.Buildings.Add(Square(77, At(500, World.RoadN + 15), 12, tags));
            w.Features.Buildings.Add(Square(78, At(700, World.RoadN + 15), 12, tags));   // a roof with no station: a warehouse's, a bus shelter's
            foreach (var id in new long[] { 77, 78 }) w.Set.Landmarks.Add(new StaveChurchPiece { Id = id, Top = 105.1f });
            var s = Fuel(At(505, World.RoadN + 30)); s.Brand = "Circle K";
            w.Features.Shops.Add(s);
            var under = Fuel(At(550, World.RoadN + 30), 2); under.Brand = "Esso";   // another station by the same roof: one edge
            w.Features.Shops.Add(under);
            var bands = new List<string>();
            SignAtlas.Face Face(SignDesign d) { if (d.Key.StartsWith("fuel:band")) bands.Add(d.Key); return new SignAtlas.Face { Design = d, Page = 0 }; }
            var m = new ShopMesh(); var st = new ShopStats();
            ShopLayer.Build(Key, w.Features, w.Set, w, w.Boxes, Face, m, st, 400, Key.Origin);
            Assert.AreEqual(1, st.MappedBands);
            CollectionAssert.AreEqual(new[] { "fuel:band|Circle K" }, bands, "one face for all its sides");
            int faces = 0;
            for (int i = 0; i < m.V.Count; i += 4)
            {
                if (m.C[i].a < 0.5f || m.V[i].z < 1015 - 0.1f || m.V[i].z > 1027.1f) continue;
                var mid = (m.V[i] + m.V[i + 2]) / 2;
                if (math.abs(mid.y - (105.1f - Buildings.CanopySlab + ShopRules.CanopySlab / 2)) > 1e-3f) continue;
                faces++;
                var outward = new UnityEngine.Vector3(mid.x - 506, 0, mid.z - 1021);
                Assert.Greater(UnityEngine.Vector3.Dot(outward, m.N[i]), 5.9f, "faces out, on the roof's side");
            }
            Assert.AreEqual(4, faces);

            Building Roof(double e, string amenity = null)
            {
                var r = Square(9, At(e, 1000), 10, new Dictionary<string, string>(tags));
                if (amenity != null) r.Tags["amenity"] = amenity;
                return r;
            }
            var at = Fuel(At(500, 1005));
            Assert.IsTrue(ShopRules.OwnRoof(at, Roof(495))); Assert.IsTrue(ShopRules.OwnRoof(at, Roof(520, "fuel")));
            Assert.IsFalse(ShopRules.OwnRoof(at, Roof(535)), "35 m away: perhaps the neighbour's");
            Assert.IsFalse(ShopRules.OwnRoof(at, Roof(495, "shelter"))); Assert.IsFalse(ShopRules.OwnRoof(at, Roof(495, "car_wash")));
            at.Outline = new List<Utm33> { At(480, 980), At(560, 980), At(560, 1030), At(480, 1030) };
            Assert.IsTrue(ShopRules.OwnRoof(at, Roof(535)), "in its forecourt");
        }

        [Test]
        public void IslandsStepAsideFromAForecourtRoad()
        {
            var w = new World();
            // a mapped canopy with the road through its middle: the islands stand either side of it, never on it
            var c = new ShopRules.Canopy { Centre = At(500, World.RoadN), Axis = new double2(1, 0), HalfLength = 10, HalfDepth = 8, Mapped = true };
            var isl = ShopRules.Islands(c, w, w.Boxes, out var axis);
            Assert.AreEqual(2, isl.Count);
            Assert.AreEqual(1, axis.x, 1e-9, "along the canopy");
            foreach (var p in isl) Assert.IsTrue(SightRules.ClearOfRoads(w, p, ShopRules.SolidClear + ShopRules.IslandWidth / 2));
            Assert.Greater(math.abs(isl[0].N - isl[1].N), 3.4, "apart");
            // a canopy too shallow for the road beside it: none
            c.HalfDepth = 3;
            c.HalfLength = 3;
            Assert.AreEqual(0, ShopRules.Islands(c, w, w.Boxes, out _).Count);
        }

        [Test]
        public void SignsScaleWithTheBudget()
        {
            Assert.AreEqual(ShopRules.MaxSignsPerTile, ShopRules.SignBudget(1f));
            Assert.AreEqual(94, ShopRules.SignBudget(0.5f), "phones / NEAR: under 40 %");
            Assert.AreEqual(40, ShopRules.SignBudget(0.2f), "never under 40");
            var w = new World();
            for (int k = 0; k < 5; k++)
                w.Set.ShopSigns.Add(new ShopFrontSign { A = new float3(100 + 20 * k, 103, 1020), B = new float3(112 + 20 * k, 103, 1020), Out = new float2(0, -1), Names = "Butikk " + k, Id = k });
            var st = new ShopStats();
            ShopLayer.Build(Key, w.Features, w.Set, w, w.Boxes, null, new ShopMesh(), st, 3, Key.Origin);
            Assert.AreEqual(3, st.Signs);
            Assert.AreEqual(2, st.SignsOverBudget);
            Assert.LessOrEqual(ShopRules.SignLength("Et svært langt butikknavn med mange ord", 12f), 12f * ShopRules.SignWallShare, "never longer than the wall allows");
        }

        [Test]
        public void ANameTooLongForItsWallGivesWayToItsChain()
        {
            Assert.AreEqual("Esso", ShopRules.SignText("Esso Express Tigerplassen", "Esso", 3.4f));
            Assert.AreEqual("Esso Express Tigerplassen", ShopRules.SignText("Esso Express Tigerplassen", "Esso", 12f), "room for it");
            Assert.AreEqual("Farsund & Naustheller AS, bensin og diesel", ShopRules.SignText("Farsund & Naustheller AS, bensin og diesel", "", 8.1f), "no chain: its own name, squeezed");
            Assert.AreEqual("Volkswagen", ShopRules.SignText("Møller Bil Alnabru, avdeling verksted", "Volkswagen;Skoda", 4f));
            foreach (float wall in new[] { 3f, 5f, 8f, 30f }) Assert.LessOrEqual(ShopRules.SignLength("Circle K Automat Rossfjordstraumen", wall), wall * ShopRules.SignWallShare, "never longer than its wall");
        }

        [Test]
        public void TheSignGoesOnTheWallFacingTheRoad()
        {
            var w = new World();
            // a 10 × 10 m house 20 m north of the road: its south wall (edge 0 of a counter-clockwise ring from the south-west corner) faces it
            var ring = new List<float2> { new float2(100, 1020), new float2(110, 1020), new float2(110, 1030), new float2(100, 1030) };
            Assert.AreEqual(0, Buildings.ShopSignWall(ring, Key.Origin, w));
            ring = new List<float2> { new float2(100, 1020), new float2(102, 1020), new float2(102, 1022), new float2(100, 1022) };
            Assert.AreEqual(-1, Buildings.ShopSignWall(ring, Key.Origin, w), "no wall long enough");
        }
    }
}

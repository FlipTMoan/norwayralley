using System.Collections.Generic;
using NUnit.Framework;
using Rally.World;

namespace Rally.Tests.World
{
    /// <summary>
    /// Official building types from Matrikkelen – Bygningspunkt (tasks/plan_20261219_buildings.md D3): the bundle's tag parses, the
    /// codes pick the kind, the floor band and the old era, and a building without the tag is styled exactly as before.
    /// </summary>
    public class BuildingTypeTests
    {
        static Dictionary<string, string> Tags(string building, string bt = null)
        {
            var t = new Dictionary<string, string> { { "building", building } };
            if (bt != null) t[BuildingType.Tag] = bt;
            return t;
        }

        [Test]
        public void TheTagParsesAndBadOnesAreIgnored()
        {
            var t = BuildingType.Of(Tags("yes", "143 G 5 3"));
            Assert.IsTrue(t.Known);
            Assert.AreEqual(143, t.Code); Assert.AreEqual('G', t.Group); Assert.AreEqual(5, t.Units); Assert.IsTrue(t.Old);
            Assert.AreEqual('\0', BuildingType.Of(Tags("yes", "111 - 0 0")).Group);
            foreach (var bad in new[] { "", "143", "143 G 5", "99 X 0 0", "143 GG 0 0", "143 X 9 0", "143 X 0 7", "abc X 0 0" })
                Assert.IsFalse(BuildingType.Of(Tags("yes", bad)).Known, bad);
            Assert.IsFalse(BuildingType.Of(Tags("yes")).Known);
        }

        [Test]
        public void CodesPickTheKind()
        {
            HouseKind? K(int code, byte units = 0) => new BuildingType(code, 'X', units, 0).Kind;
            Assert.AreEqual(HouseKind.Detached, K(111));
            Assert.AreEqual(HouseKind.Farmhouse, K(113));
            Assert.AreEqual(HouseKind.Terraced, K(131));
            Assert.AreEqual(HouseKind.SmallApartments, K(142));
            Assert.AreEqual(HouseKind.LargeApartments, K(146));
            Assert.AreEqual(HouseKind.LargeApartments, K(152, 5));
            Assert.AreEqual(HouseKind.Cabin, K(161));
            Assert.AreEqual(HouseKind.Shed, K(181));
            Assert.AreEqual(HouseKind.Shed, K(183), "naust");
            Assert.AreEqual(HouseKind.Barn, K(241));
            Assert.AreEqual(HouseKind.Commercial, K(321));
            Assert.AreEqual(HouseKind.Church, K(671));
            // OSM building=yes over 260 m² used to become a barn; the register says shop.
            Assert.AreEqual(HouseKind.Commercial, HouseStyles.KindFor(Tags("yes", "321 G 1 0"), "barn", 400, 0));
            Assert.AreEqual(HouseKind.Barn, HouseStyles.KindFor(Tags("yes"), "barn", 400, 0), "no tag: as before");
            Assert.AreEqual(HouseKind.Church, HouseStyles.KindFor(Tags("church", "319 Y 0 0"), "church", 400, 0), "a church family stays a church");
        }

        [Test]
        public void TheFloorBandSetsTheStoreysAndOldBuildingsAreOld()
        {
            for (long id = 1; id < 300; id++)
            {
                var s = HouseStyles.For(id, Tags("apartments", "145 X 4 0"), HouseKind.SmallApartments, HouseRegion.Ostlandet, 30, 600);
                Assert.That(s.Storeys2, Is.EqualTo(6).Or.EqualTo(8), "3-4 floors");
                var high = HouseStyles.For(id, Tags("apartments", "143 X 5 0"), HouseKind.LargeApartments, HouseRegion.Ostlandet, 40, 900);
                Assert.That(high.Storeys2, Is.InRange(10, 16).And.Matches<byte>(v => v % 2 == 0), "5+ floors, whole floors");
                Assert.AreEqual(HouseEra.Pre1950, HouseStyles.For(id, Tags("house", "111 X 0 1"), HouseKind.Detached, HouseRegion.Vestlandet, 10, 90).Era, "SEFRAK");
                var tagged = Tags("apartments", "145 X 4 0"); tagged["building:levels"] = "7";
                Assert.AreEqual(14, HouseStyles.For(id, tagged, HouseKind.SmallApartments, HouseRegion.Ostlandet, 30, 600).Storeys2, "OSM levels win");
            }
        }

        [Test]
        public void ShopFronts()
        {
            Assert.IsTrue(new BuildingType(321, 'G', 1, 0).ShopFront);
            Assert.IsTrue(new BuildingType(145, 'G', 4, 0).ShopFront, "flats over a shop");
            Assert.IsTrue(new BuildingType(311, 'I', 2, 0).ShopFront, "an office block with a café");
            Assert.IsFalse(new BuildingType(145, 'X', 4, 0).ShopFront);
            Assert.IsFalse(new BuildingType(111, 'G', 0, 0).ShopFront, "a house with a home business");
        }

        [Test]
        public void FacadesFollowTheUse()
        {
            FacadeUse F(HouseKind k, HouseEra e, Dictionary<string, string> t, float eaves = 12, long id = 7) => Facade.For(k, e, t, eaves, id);
            Assert.AreEqual(FacadeUse.ShopFront, F(HouseKind.SmallApartments, HouseEra.Pre1950, Tags("apartments", "142 G 3 0")), "flats over a shop");
            Assert.AreEqual(FacadeUse.ShopFront, F(HouseKind.Commercial, HouseEra.From1980, Tags("retail")), "OSM retail, no register");
            Assert.AreEqual(FacadeUse.Plain, F(HouseKind.Commercial, HouseEra.From1980, Tags("retail"), 3.0f), "too low for a fascia");
            Assert.AreEqual(FacadeUse.Office, F(HouseKind.Commercial, HouseEra.From2000, Tags("yes", "311 M 2 0")));
            Assert.AreEqual(FacadeUse.Plain, F(HouseKind.Commercial, HouseEra.Pre1950, Tags("office")), "an old office keeps its windows");
            Assert.AreEqual(FacadeUse.Plain, F(HouseKind.Detached, HouseEra.From2000, Tags("retail")), "homes stay plain");
            Assert.AreEqual(FacadeUse.Plain, F(HouseKind.LargeApartments, HouseEra.Pre1950, Tags("apartments")), "pre-war blocks: no balconies");
            int withBalconies = 0;
            for (long id = 1; id <= 1000; id++) if (F(HouseKind.LargeApartments, HouseEra.From1950, Tags("apartments"), 20, id) == FacadeUse.Balconies) withBalconies++;
            Assert.That(withBalconies, Is.InRange(700, 800), "about 3 in 4 post-war blocks");
            Facade.Rule = false;
            try { Assert.AreEqual(FacadeUse.Plain, F(HouseKind.Commercial, HouseEra.From1980, Tags("retail"))); }
            finally { Facade.Rule = true; }
        }
    }
}

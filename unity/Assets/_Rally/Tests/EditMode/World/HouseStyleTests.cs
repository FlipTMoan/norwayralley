using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.World;

namespace Rally.Tests.World
{
    /// <summary>
    /// Norwegian houses phase 1 (plan_20261202_norwegian_houses): every house's style is a pure function of its OSM id, the
    /// picks follow the survey tables, the correlations hold, and a tile's styles pack into a small cache entry.
    /// </summary>
    public class HouseStyleTests
    {
        static HouseStyle Detached(long id, string startDate = null, HouseRegion region = HouseRegion.Ostlandet)
        {
            var tags = new Dictionary<string, string> { { "building", "house" } };
            if (startDate != null) tags["start_date"] = startDate;
            return HouseStyles.For(id, tags, HouseKind.Detached, region, 11f, 110f);
        }

        [Test]
        public void TheSameIdAlwaysGivesTheSameStyle()
        {
            for (long id = 1; id < 200; id++)
                Assert.AreEqual(Detached(id * 7919), Detached(id * 7919));
            var walls = new HashSet<byte>();
            for (long id = 1; id < 200; id++) walls.Add(Detached(id).Wall);
            Assert.Greater(walls.Count, 5, "neighbouring ids still get different colours");
        }

        [Test]
        public void WallSharesFollowTheTables()
        {
            foreach (var era in new[] { "1930", "1965", "1990", "2010" })
                foreach (var region in new[] { HouseRegion.Ostlandet, HouseRegion.Sorlandet })
                {
                    var hs = Detached(1, era, region);
                    var w = HouseStyles.WallWeights(HouseKind.Detached, hs.Era, region);
                    int total = 0; foreach (var x in w) total += x;
                    var count = new int[w.Length];
                    const int n = 10000;
                    for (long id = 1; id <= n; id++)
                    {
                        var s = Detached(id * 2654435761L, era, region);
                        if (s.Wall != HouseStyles.BrickRed) count[s.Wall]++;
                    }
                    for (int i = 0; i < w.Length; i++)
                        Assert.AreEqual((double)w[i] / total, (double)count[i] / n, 0.02, $"{era} {region} wall {i}");
                }
        }

        // Owner 2026-12-24: "Up in the mountains it is common to have grass on roofs. Also paint is mostly browns", "Farms and sætrer have red colors w main house white".
        static (float turf, float brown, float red, float white) Shares(HouseKind kind, string type, float ground, float treeLine = 1100f)
        {
            int n = 4000, turf = 0, brown = 0, red = 0, white = 0;
            var tags = new Dictionary<string, string> { { "building", "yes" } }; if (type != null) tags[BuildingType.Tag] = type;
            for (int i = 0; i < n; i++)
            {
                long id = 1000003L * (i + 1); var s = HouseStyles.For(id, tags, kind, HouseRegion.Ostlandet, 10f, 80f); var again = s;
                HouseStyles.Rural(ref s, id, tags, ground, treeLine); HouseStyles.Rural(ref again, id, tags, ground, treeLine); Assert.AreEqual(s, again, "the same house every time");
                if (s.Roof == HouseStyles.Turf) turf++; if (s.Wall == HouseStyles.Brown || s.Wall == HouseStyles.WarmBrown || s.Wall == HouseStyles.Wood || s.Wall == HouseStyles.Black) brown++; if (s.Wall == HouseStyles.Red) red++; if (s.Wall == HouseStyles.White) white++;
                Assert.IsFalse(s.Roof == HouseStyles.Turf && (s.Shape == RoofShape.Flat || s.PitchDeg > 40), "no turf on a flat or steep roof");
            }
            return ((float)turf / n, (float)brown / n, (float)red / n, (float)white / n);
        }

        [Test]
        public void TurfRoofsAndBrownsInTheMountains_RedFarmsWithAWhiteMainHouse()
        {
            var cabin = Shares(HouseKind.Cabin, "161 - 1 0", 1000f); Assert.That(cabin.turf, Is.InRange(0.65f, 0.9f), "mountain cabins"); Assert.Greater(cabin.brown, 0.75f);
            var home = Shares(HouseKind.Detached, "111 - 1 0", 1000f); Assert.That(home.turf, Is.InRange(0.15f, 0.4f)); Assert.Greater(home.brown, 0.25f);
            var town = Shares(HouseKind.Detached, "111 - 1 0", 150f); Assert.AreEqual(0f, town.turf, "none in the lowland"); Assert.Less(town.brown, 0.15f, "as before");
            Assert.AreEqual(0f, Shares(HouseKind.Detached, "111 - 1 0", 90f, 500f).turf, "nor in Tromsø, near the tree line as it is");
            foreach (float ground in new[] { 150f, 900f })
            {
                var farm = Shares(HouseKind.Farmhouse, "113 - 1 0", ground); Assert.That(farm.white, Is.InRange(0.74f, 0.9f), "the main house");
                var barn = Shares(HouseKind.Barn, "241 - 0 0", ground); Assert.Greater(barn.red, 0.85f, "the barns"); Assert.Greater(barn.red + barn.brown + barn.white, 0.95f);
            }
            var seter = Shares(HouseKind.Cabin, "171 - 0 0", 900f); Assert.That(seter.white, Is.InRange(0.42f, 0.58f)); Assert.Greater(seter.red, 0.25f); Assert.Greater(seter.turf, 0.5f);
            var rorbu = Shares(HouseKind.Cabin, "171 - 0 0", 4f); var before = Shares(HouseKind.Cabin, null, 4f); Assert.AreEqual(before.white, rorbu.white, 0.02f, "a rorbu is no seter");
        }

        [Test]
        public void EraFollowsTheStockWhenUntagged()
        {
            var count = new int[4];
            const int n = 10000;
            for (long id = 1; id <= n; id++) count[(int)Detached(id).Era]++;
            for (int i = 0; i < 4; i++) Assert.AreEqual(HouseStyles.HouseEraWeights[i] / 100.0, (double)count[i] / n, 0.02, $"era {i}");
        }

        [Test]
        public void CorrelationsHold()
        {
            int coloured = 0, colouredWhiteTrim = 0;
            for (long id = 1; id <= 5000; id++)
            {
                var s = Detached(id, "1965");
                if (s.Wall == HouseStyles.Red || s.Wall == HouseStyles.Ochre) { coloured++; if (s.Trim == HouseStyles.TrimWhite) colouredWhiteTrim++; }
                if (s.Roof == HouseStyles.Slate) Assert.GreaterOrEqual(s.PitchDeg, 22, "slate needs a steep roof");
                Assert.LessOrEqual(HouseStyles.EavesFor(s), 8f, "PBL: eaves at most 8 m on a house");
                if (s.Cladding == Cladding.Brick) Assert.AreEqual(HouseStyles.BrickRed, s.Wall);
            }
            Assert.Greater((double)colouredWhiteTrim / coloured, 0.85, "red and yellow houses have white trim");
            int whiteFrames = 0, darkFramesNew = 0;
            for (long id = 1; id <= 1000; id++)
            {
                var block = HouseStyles.For(id, null, HouseKind.LargeApartments, HouseRegion.Ostlandet, 40f, 900f);
                if (block.Shape == RoofShape.Flat) Assert.AreEqual(HouseStyles.Membrane, block.Roof, "flat roofs are membrane");
                if (Detached(id, "1930").Frame == 0) whiteFrames++;
                if (Detached(id, "2015").Frame == 1) darkFramesNew++;
            }
            Assert.Greater(whiteFrames, 950, "pre-1950 window frames are white");
            Assert.Greater(darkFramesNew, 550, "most 2000+ frames are dark");
        }

        [Test]
        public void FlatRoofsOnlyOnModernBlocksOfficesAndShops()
        {
            // Owner 2026-12-03: "most roofs should not be horizontal in Norway, only modern buildings and offices".
            foreach (HouseKind kind in System.Enum.GetValues(typeof(HouseKind)))
                for (long id = 1; id <= 2000; id++)
                {
                    var s = HouseStyles.For(id, null, kind, HouseRegion.Ostlandet, 12f, 120f);
                    if (s.Shape != RoofShape.Flat) continue;
                    bool modernBlock = (kind == HouseKind.SmallApartments || kind == HouseKind.LargeApartments || kind == HouseKind.Commercial) && s.Era >= HouseEra.From1950;
                    bool newTerrace = kind == HouseKind.Terraced && s.Era == HouseEra.From2000;
                    Assert.IsTrue(modernBlock || newTerrace || kind == HouseKind.Shed, $"{kind} {s.Era} id {id} is flat");
                }
            int flatHouses = 0;
            for (long id = 1; id <= 2000; id++) if (Detached(id).Shape == RoofShape.Flat) flatHouses++;
            Assert.AreEqual(0, flatHouses, "detached houses are pitched");
        }

        [Test]
        public void TaggedLevelsBeatThePick()
        {
            var tags = new Dictionary<string, string> { { "building", "apartments" }, { "building:levels", "5" } };
            Assert.AreEqual(10, HouseStyles.For(42, tags, HouseKind.LargeApartments, HouseRegion.Ostlandet, 30f, 600f).Storeys2);
        }

        [Test]
        public void RegionsFromPosition()
        {
            Assert.AreEqual(HouseRegion.Ostlandet, HouseStyles.RegionAt(new LatLon(59.91, 10.75)), "Oslo");
            Assert.AreEqual(HouseRegion.Ostlandet, HouseStyles.RegionAt(new LatLon(61.11, 10.47)), "Lillehammer");
            Assert.AreEqual(HouseRegion.Vestlandet, HouseStyles.RegionAt(new LatLon(60.39, 5.32)), "Bergen");
            Assert.AreEqual(HouseRegion.Vestlandet, HouseStyles.RegionAt(new LatLon(58.97, 5.73)), "Stavanger");
            Assert.AreEqual(HouseRegion.Vestlandet, HouseStyles.RegionAt(new LatLon(62.74, 7.16)), "Molde");
            Assert.AreEqual(HouseRegion.Sorlandet, HouseStyles.RegionAt(new LatLon(58.15, 8.00)), "Kristiansand");
            Assert.AreEqual(HouseRegion.Sorlandet, HouseStyles.RegionAt(new LatLon(58.46, 8.77)), "Arendal");
            Assert.AreEqual(HouseRegion.Trondelag, HouseStyles.RegionAt(new LatLon(63.43, 10.40)), "Trondheim");
            Assert.AreEqual(HouseRegion.NordNorge, HouseStyles.RegionAt(new LatLon(69.65, 18.96)), "Tromsø");
            Assert.AreEqual(HouseRegion.NordNorge, HouseStyles.RegionAt(new LatLon(68.83, 16.37)), "Kasfjord");
        }

        /// <summary>A town tile's worth of houses: mostly detached, some blocks and sheds, eaves from the DOM on some.</summary>
        static List<HouseStyle> FixtureTile()
        {
            var list = new List<HouseStyle>();
            for (int i = 0; i < 220; i++)
            {
                long id = 30000000L + i * 37L;
                var kind = i % 10 == 0 ? HouseKind.SmallApartments : i % 7 == 0 ? HouseKind.Shed : HouseKind.Detached;
                var s = HouseStyles.For(id, null, kind, HouseRegion.Ostlandet, 11f + i % 5, 110f);
                if (i % 3 == 0) { s.EavesCm = (ushort)(540 + i % 4 * 20); s.RidgeCm = (ushort)(820 + i % 5 * 30); s.RidgeDir = (byte)(i * 13); }
                list.Add(s);
            }
            return list;
        }

        [Test]
        public void ATilesStylesRoundTripInAFewBytesEach()
        {
            var tile = FixtureTile();
            var bytes = HouseStyleCodec.Encode(tile);
            var back = HouseStyleCodec.Decode(bytes);
            Assert.IsNotNull(back);
            CollectionAssert.AreEqual(tile, back);
            float perHouse = (float)bytes.Length / tile.Count;
            UnityEngine.Debug.Log($"[houses] {tile.Count} styles: {HouseStyleCodec.EncodeRaw(tile).Length} B raw, {bytes.Length} B stored, {perHouse:F2} B/house");
            Assert.LessOrEqual(perHouse, 7f, "a style record is ~19 B raw; stored ~6 B (measured 6.2 on this fixture, 2026-12-03)");
        }

        [Test]
        public void AStaleOrDamagedEntryIsIgnored()
        {
            var bytes = HouseStyleCodec.Encode(FixtureTile());
            Assert.IsNull(HouseStyleCodec.Decode(bytes, HouseStyles.Generator + 1), "another generator's styles are stale");
            var cut = new byte[bytes.Length / 2]; System.Array.Copy(bytes, cut, cut.Length);
            Assert.IsNull(HouseStyleCodec.Decode(cut), "a cut entry");
            Assert.IsNull(HouseStyleCodec.Decode(new byte[] { 9, 1, 0, 0, 0 }), "another format version");
        }

        [Test]
        public void GoldenStyles()
        {
            // Pins the tables and the pick: when this changes on purpose, bump HouseStyles.Generator and update the hash.
            var raw = HouseStyleCodec.EncodeRaw(FixtureTile());
            Assert.AreEqual(GoldenCrc, Crc32.Of(raw).ToString("x8"), "the styles changed: bump HouseStyles.Generator and update GoldenCrc");
        }
        const string GoldenCrc = "7c2a6c68";
    }
}

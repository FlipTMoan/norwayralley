using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using NUnit.Framework;
using Rally.Actors;
using Rally.Geo;

namespace Rally.Tests.Edit.Actors
{
    /// <summary>
    /// The official wildlife areas from the bundle (bake/bake_wildlife.py → data/wildlife/areas.gtwa, WildlifeMap) and the fallback
    /// to the hand-drawn polygons without them (2026-12-11).
    /// </summary>
    public class WildlifeDataTests
    {
        static readonly DateTime January = new DateTime(2026, 1, 15, 12, 0, 0), July = new DateTime(2026, 7, 15, 12, 0, 0);

        [SetUp, TearDown] public void NoData() => WildlifeAreas.Data = null;

        // ---- a small file written here ------------------------------------------------------------------------------

        static void UVar(List<byte> b, ulong v) { while (v >= 0x80) { b.Add((byte)(v | 0x80)); v >>= 7; } b.Add((byte)v); }
        static void ZVar(List<byte> b, long v) => UVar(b, (ulong)((v << 1) ^ (v >> 63)));

        /// <summary>A GTWA file: layers of pieces, each piece (tag, rings of (lat, lon) degrees).</summary>
        static byte[] Gtwa(params (string name, (byte tag, double[][] rings)[] pieces)[] layers)
        {
            var b = new List<byte>();
            var header = Encoding.UTF8.GetBytes("{\"version\":1}");
            UVar(b, (ulong)header.Length); b.AddRange(header);
            UVar(b, (ulong)layers.Length);
            foreach (var (name, pieces) in layers)
            {
                UVar(b, (ulong)name.Length); b.AddRange(Encoding.ASCII.GetBytes(name));
                UVar(b, (ulong)pieces.Length);
                foreach (var (tag, rings) in pieces)
                {
                    b.Add(tag); UVar(b, (ulong)rings.Length);
                    long plat = 0, plon = 0;
                    foreach (var r in rings)
                    {
                        UVar(b, (ulong)(r.Length / 2));
                        for (int k = 0; k < r.Length; k += 2)
                        {
                            long la = (long)Math.Round(r[k] * 1e4), lo = (long)Math.Round(r[k + 1] * 1e4);
                            ZVar(b, la - plat); ZVar(b, lo - plon); plat = la; plon = lo;
                        }
                    }
                }
            }
            using var ms = new MemoryStream();
            ms.Write(Encoding.ASCII.GetBytes("GTWA"), 0, 4); ms.WriteByte(1); ms.WriteByte(0);
            using (var z = new DeflateStream(ms, CompressionLevel.Optimal, true)) z.Write(b.ToArray(), 0, b.Count);
            return ms.ToArray();
        }

        static double[] Box(double lat0, double lon0, double lat1, double lon1) => new[] { lat0, lon0, lat0, lon1, lat1, lon1, lat1, lon0 };

        static byte[] Sample() => Gtwa(
            ("herding", new[] { ((byte)'Y', new[] { Box(69.0, 24.0, 69.5, 25.0), Box(69.2, 24.4, 69.3, 24.6) }),   // with a hole
                                ((byte)'X', new[] { Box(68.0, 18.0, 69.0, 20.0) }) }),
            ("winter", new[] { ((byte)0, new[] { Box(69.0, 24.0, 69.5, 25.0) }) }),
            ("summer", new[] { ((byte)0, new[] { Box(68.0, 18.0, 69.0, 20.0) }) }));

        [Test]
        public void ReadsLayersPiecesTagsAndHoles()
        {
            var map = WildlifeMap.Parse(Sample());
            Assert.IsTrue(map.Has("herding")); Assert.IsFalse(map.Has("wolf"));
            Assert.AreEqual(2, map.PieceCount("herding"));
            Assert.IsTrue(map.Contains("herding", 69.1, 24.2, out byte tag)); Assert.AreEqual((byte)'Y', tag);
            Assert.IsTrue(map.Contains("herding", 68.5, 19.0, out tag)); Assert.AreEqual((byte)'X', tag);
            Assert.IsFalse(map.Contains("herding", 69.25, 24.5), "in the hole");
            Assert.IsFalse(map.Contains("herding", 60.0, 10.0), "far away");
            Assert.IsFalse(map.Contains("wolf", 69.1, 24.2), "no such layer");
            StringAssert.Contains("version", map.Header);
        }

        [Test]
        public void RejectsWrongMagicVersionTruncationAndOversizedFiles()
        {
            var good = Sample();
            var magic = (byte[])good.Clone(); magic[0] = (byte)'X';
            Assert.Throws<InvalidDataException>(() => WildlifeMap.Parse(magic));
            var version = (byte[])good.Clone(); version[4] = 2;
            Assert.Throws<InvalidDataException>(() => WildlifeMap.Parse(version));
            var cut = new byte[good.Length / 2]; Array.Copy(good, cut, cut.Length);
            Assert.That(() => WildlifeMap.Parse(cut), Throws.InstanceOf<Exception>(), "truncated");
            var huge = new byte[WildlifeMap.MaxBytes + 1]; Array.Copy(good, huge, good.Length);
            Assert.Throws<InvalidDataException>(() => WildlifeMap.Parse(huge), "over the size limit");
        }

        [Test]
        public void DataSteersHerdingFinnmarkAndTheSeasonalPastures()
        {
            WildlifeAreas.Data = WildlifeMap.Parse(Sample());
            Assert.AreEqual("bundle", WildlifeAreas.Source);
            Assert.IsTrue(WildlifeAreas.InFinnmark(69.1, 24.2), "tag Y is Vest-Finnmark");
            Assert.IsFalse(WildlifeAreas.InFinnmark(68.5, 19.0), "tag X is Troms");
            Assert.IsTrue(WildlifeAreas.InReindeerHerding(68.5, 19.0));
            Assert.IsFalse(WildlifeAreas.InReindeerHerding(59.91, 10.75), "Oslo");
            Assert.IsTrue(WildlifeAreas.HasPastures);
            var finnmark = new WildSite(69.1, 24.2, 300f);
            Assert.AreEqual(1f, WildlifeRules.HerdSeason(finnmark, 1), "in its winter pasture in January");
            Assert.AreEqual(WildlifeRules.OffPastureShare, WildlifeRules.HerdSeason(finnmark, 7), "not its summer pasture");
            Assert.AreEqual(WildlifeRules.ReindeerFinnmarkPer100Km, WildlifeRules.Per100Km(ActorKind.Reindeer, finnmark, new WildTime(January, 20.0)), 1e-3f);
            Assert.AreEqual(WildlifeRules.ReindeerFinnmarkPer100Km * WildlifeRules.OffPastureShare, WildlifeRules.Per100Km(ActorKind.Reindeer, finnmark, new WildTime(July, 20.0)), 1e-3f);
            Assert.IsFalse(WildlifeAreas.InWolfZone(60.88, 11.56), "a file without a wolf layer has no wolf zone");
        }

        [Test]
        public void WithoutDataTheHandDrawnAreasAnswer()
        {
            Assert.AreEqual("built-in", WildlifeAreas.Source);
            Assert.IsFalse(WildlifeAreas.HasPastures);
            Assert.IsTrue(WildlifeAreas.InFinnmark(69.47, 25.51), "Karasjok");
            Assert.IsTrue(WildlifeAreas.InWildReindeer(60.51, 7.87), "Haugastøl");
            Assert.IsTrue(WildlifeAreas.InWolfZone(60.88, 11.56), "Elverum");
            Assert.AreEqual(1f, WildlifeAreas.BearShare(61.31, 12.26), "Trysil");
            var karasjok = new WildSite(69.47, 25.51, 130f);
            Assert.AreEqual(WildlifeRules.ReindeerSeason(7), WildlifeRules.HerdSeason(karasjok, 7), "the month factor");
        }

        // ---- the baked file (skipped where it is not on this machine) -----------------------------------------------

        /// <summary>RALLY_WILDLIFE (a file), else data/wildlife/areas.gtwa under the bundle folder the editor uses (BundleSource).</summary>
        static string BakedFile()
        {
            string f = Environment.GetEnvironmentVariable("RALLY_WILDLIFE");
            if (!string.IsNullOrEmpty(f)) return f;
            string dir = BundleSource.DataOverride ?? Environment.GetEnvironmentVariable(BundleSource.EnvVar);
            if (string.IsNullOrEmpty(dir) || dir.StartsWith("http", StringComparison.Ordinal) || dir == "off")
                dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "rally-bake", "data");
            return Path.Combine(dir, "wildlife", "areas.gtwa");
        }

        [Test]
        public void TheBakedFileIsSmallAndPutsTheAnimalsWhereTheyLive()
        {
            string path = BakedFile();
            if (!File.Exists(path)) Assert.Ignore($"no baked wildlife file at {path} (bake/bake_wildlife.py)");
            var bytes = File.ReadAllBytes(path);
            Assert.Less(bytes.Length, 2 << 20, "under 2 MB");
            var map = WildlifeMap.Parse(bytes);
            foreach (var layer in new[] { "herding", "spring", "summer", "autumn", "autumnwinter", "winter", "wild", "bear", "bearroam", "wolf" })
                Assert.Greater(map.PieceCount(layer), 0, layer);
            WildlifeAreas.Data = map;
            Assert.IsTrue(WildlifeAreas.InReindeerHerding(69.47, 25.51), "Karasjok: herding");
            Assert.IsTrue(WildlifeAreas.InFinnmark(69.47, 25.51), "Karasjok: Finnmark");
            // (the villages themselves are holes in the pastures, and Røros town lies 9 km outside the Sámi herding area)
            Assert.IsTrue(WildlifeAreas.InSeasonPasture(69.50, 25.40, 1), "north of Karasjok: winter pasture");
            Assert.IsFalse(WildlifeAreas.InSeasonPasture(69.50, 25.40, 7), "north of Karasjok: no summer pasture");
            Assert.IsTrue(WildlifeAreas.InReindeerHerding(62.20, 11.85), "Femunden");
            Assert.IsFalse(WildlifeAreas.InFinnmark(62.20, 11.85), "Femunden is not Finnmark");
            foreach (var (lat, lon, name) in new[] { (59.91, 10.75, "Oslo"), (60.39, 5.32, "Bergen"), (58.15, 8.0, "Kristiansand"), (58.97, 5.73, "Stavanger") })
                Assert.IsFalse(WildlifeAreas.InReindeerHerding(lat, lon), name);
            Assert.IsTrue(WildlifeAreas.InWildReindeer(60.52, 7.80), "Rv7 west of Haugastøl, Hardangervidda");
            Assert.IsTrue(WildlifeAreas.InWildReindeer(60.40, 7.40), "Dyranut, Hardangervidda");
            Assert.IsFalse(WildlifeAreas.InWildReindeer(61.115, 10.466), "Lillehammer");
            Assert.IsTrue(WildlifeAreas.InWolfZone(60.88, 11.56), "Elverum: wolf zone");
            Assert.IsFalse(WildlifeAreas.InWolfZone(61.115, 10.466), "Lillehammer");
            Assert.IsFalse(WildlifeAreas.InWolfZone(69.47, 25.51), "Karasjok");
            Assert.AreEqual(1f, WildlifeAreas.BearShare(61.31, 12.26), "Trysil: bear area");
            Assert.AreEqual(0f, WildlifeAreas.BearShare(60.39, 5.32), "Bergen");
            Assert.AreEqual(0f, WildlifeAreas.BearShare(59.91, 10.75), "Oslo");
            var karasjok = new WildSite(69.50, 25.40, 300f);
            Assert.AreEqual(WildlifeRules.ReindeerFinnmarkPer100Km, WildlifeRules.Per100Km(ActorKind.Reindeer, karasjok, new WildTime(January, 20.0)), 1e-3f, "inland Finnmark in winter");
            Assert.AreEqual(WildlifeRules.ReindeerFinnmarkPer100Km * WildlifeRules.OffPastureShare,
                            WildlifeRules.Per100Km(ActorKind.Reindeer, karasjok, new WildTime(July, 20.0)), 1e-3f, "and in summer, off its pasture");
        }
    }
}

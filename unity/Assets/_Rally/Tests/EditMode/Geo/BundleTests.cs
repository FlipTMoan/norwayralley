using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using UnityEngine;

namespace Rally.Tests.Geo
{
    /// <summary>
    /// The map-data bundle reader (Rally.Geo.GtndCell, BundleSource) against fixtures written by the bakers' own code
    /// (Fixtures/Bundle/make_fixtures.py: bake/gtnd.py, bake_nvdb.convert): the decoder gives what gtnd.decode_layer gives, and the
    /// answers it rebuilds parse through the existing NVDB and Overpass parsers into what the original answers parse into.
    /// </summary>
    public class BundleTests : NoSyncContext
    {
        static string Dir => Path.Combine(Application.dataPath, "_Rally/Tests/EditMode/Geo/Fixtures/Bundle");
        static string Data => Path.Combine(Dir, "data");
        static Dictionary<string, object> Fixture(string name) => Json.ParseObject(File.ReadAllText(Path.Combine(Dir, name)));
        static List<Dictionary<string, object>> Objects(Dictionary<string, object> answer, string key = "objekter")
            => answer.Arr(key).Cast<Dictionary<string, object>>().ToList();
        static List<Dictionary<string, object>> WorldFixture(string name)
            => Objects(Json.ParseObject(File.ReadAllText(Path.Combine(Application.dataPath, "_Rally/Tests/EditMode/World/Fixtures", name))));
        static BundleSource Bundle() => BundleSource.InDirectory(Data);

        static Bounds25833 Around(Utm33 p, double r = 1) => new Bounds25833(p.E - r, p.N - r, p.E + r, p.N + r);

        // ---- decoder --------------------------------------------------------------------------------------------------

        [Test]
        public void DecoderMatchesGtndPy()
        {
            var expected = Fixture("decoded.json");
            int layers = 0, objects = 0, globalCodes = 0, rings = 0, rels = 0, extras = 0;
            foreach (var cellKv in expected)
            {
                var cell = new GtndCell(File.ReadAllBytes(Path.Combine(Data, cellKv.Key + ".gtnd")));
                foreach (var layerKv in (Dictionary<string, object>)cellKv.Value)
                {
                    var want = (Dictionary<string, object>)layerKv.Value;
                    var header = want.Obj("header");
                    var dictName = cell.GdictOf(layerKv.Key);
                    Assert.AreEqual(header.Str("gdict"), dictName);
                    var dict = Json.ParseObject(File.ReadAllText(Path.Combine(Data, "dict", dictName + ".json")));
                    var l = cell.Decode(layerKv.Key, dict);
                    Assert.AreEqual(Json.Stringify(header), Json.Stringify(l.Header), layerKv.Key);
                    var objs = want.Arr("objects");
                    Assert.AreEqual(objs.Count, l.Count);
                    for (int k = 0; k < l.Count; k++)
                    {
                        var o = (Dictionary<string, object>)objs[k];
                        string at = $"{cellKv.Key} {layerKv.Key} #{k}";
                        Assert.AreEqual((long)o.Num("id"), l.Ids[k], at);
                        Assert.AreEqual((int)o.Num("gtype"), l.GTypes[k], at);
                        var parts = o.Arr("parts");
                        Assert.AreEqual(parts.Count, l.PartCount(k), at);
                        for (int p = 0; p < parts.Count; p++)
                        {
                            var part = (List<object>)parts[p];
                            int pi = l.PartStart[k] + p;
                            Assert.AreEqual((int)(double)part[0], l.Roles[pi], at);
                            var pts = (List<object>)part[1];
                            Assert.AreEqual(pts.Count, l.PointStart[pi + 1] - l.PointStart[pi], at);
                            for (int i = 0; i < pts.Count; i++)
                            {
                                var xyz = (List<object>)pts[i];
                                int at2 = l.PointStart[pi] + i;
                                // The same arithmetic in doubles as decode_layer (origin + sum × q): bit for bit, not just within the quantum.
                                Assert.AreEqual((double)xyz[0], l.X[at2], 0.0, at);
                                Assert.AreEqual((double)xyz[1], l.Y[at2], 0.0, at);
                                if (xyz.Count > 2) Assert.AreEqual((double)xyz[2], l.Z[at2], 0.0, at); else Assert.IsTrue(l.Z == null || double.IsNaN(l.Z[at2]), at + ": no height (format 2's no-height flag)");
                            }
                            if (GtndLayer.Roled(l.GTypes[k]))
                            {
                                Assert.AreEqual(l.X[l.PointStart[pi]], l.X[l.PointStart[pi + 1] - 1], "ring closed again");
                                Assert.AreEqual(l.Y[l.PointStart[pi]], l.Y[l.PointStart[pi + 1] - 1], "ring closed again");
                                rings++;
                            }
                        }
                        var attrs = o.Obj("attrs");
                        var got = new Dictionary<string, object>();
                        for (int c = 0; c < l.Props.Length; c++)
                        {
                            var v = l.Attrs[c][k];
                            if (v == null) continue;
                            got[l.Props[c]] = v;
                            if (dict.Arr(l.Props[c])?.Any(g => Json.Stringify(g) == Json.Stringify(v)) == true) globalCodes++;
                        }
                        Assert.AreEqual(Json.Stringify(attrs.OrderBy(a => a.Key, StringComparer.Ordinal).ToDictionary(a => a.Key, a => a.Value)),
                            Json.Stringify(got.OrderBy(a => a.Key, StringComparer.Ordinal).ToDictionary(a => a.Key, a => a.Value)), at);
                        var wantRels = o.Arr("rels");
                        var gotRels = l.Rels[k] == null ? new List<object>() : l.Rels[k].Select(r => (object)new List<object> { (double)r.side, (double)r.type, r.ids.Select(i => (object)(double)i).ToList() }).ToList();
                        Assert.AreEqual(Json.Stringify(wantRels), Json.Stringify(gotRels), at);
                        rels += gotRels.Count;
                        var extra = o.Get("extra");
                        Assert.AreEqual(extra == null ? "null" : Json.Stringify(extra), l.Extra[k] == null ? "null" : Json.Stringify(Json.Parse(l.Extra[k])), at);
                        if (extra != null) extras++;
                        objects++;
                    }
                    layers++;
                }
            }
            Assert.Greater(layers, 15);
            Assert.Greater(objects, 40);
            Assert.Greater(globalCodes, 10, "values from the global dictionaries");
            Assert.Greater(rings, 5);
            Assert.Greater(rels, 20, "NVDB relations (signals, cameras)");
            Assert.Greater(extras, 0, "speed cameras keep their lokasjon");
        }

        [Test]
        public void DecoderRejectsAnotherFormat()
        {
            var bytes = File.ReadAllBytes(Path.Combine(Data, "osm/31_829.gtnd"));
            bytes[4] = (byte)(GtndCell.Version + 1);
            Assert.Throws<InvalidDataException>(() => new GtndCell(bytes));
            Assert.Throws<InvalidDataException>(() => new GtndCell(Encoding.ASCII.GetBytes("PK\u0003\u0004 not a cell")));
        }

        // ---- NVDB answers ---------------------------------------------------------------------------------------------

        [Test]
        public void SignPlatesFromTheBundleParseLikeTheNvdbOriginals()
        {
            var bundle = Bundle();
            var originals = Objects(Fixture("signs_original.json"));
            Assert.GreaterOrEqual(originals.Count, 7);
            foreach (var orig in originals)
            {
                var want = NvdbSource.ParseSignPlate(orig);
                Assert.IsNotNull(want);
                var baked = bundle.NvdbObjects(NvdbSource.TypeSignPlate, Around(want.Position)).Sync();
                Assert.IsNotNull(baked, $"sign {want.Id}: its cell is in the bundle");
                var obj = baked.Single(o => o.Long("id") == want.Id);
                var got = NvdbSource.ParseSignPlate(obj);
                Assert.AreEqual(want.Id, got.Id);
                Assert.AreEqual(want.Number, got.Number);
                Assert.AreEqual(want.Code, got.Code);
                Assert.AreEqual(want.Size, got.Size);
                Assert.AreEqual(want.Label, got.Label);
                Assert.AreEqual(want.Text, got.Text);
                Assert.AreEqual(want.Facing, got.Facing);
                Assert.AreEqual(want.Order, got.Order);
                Assert.AreEqual(want.Side, got.Side, $"sign {want.Id} side");
                Assert.AreEqual(want.Position.E, got.Position.E, 0.25);
                Assert.AreEqual(want.Position.N, got.Position.N, 0.25);
                // GTND stores a missing height as the previous object's (gtnd.py): a 2D NVDB point (24 % of the plates, sampled 2026-12-08)
                // comes back with some height. Nothing reads a plate's height (signs stand on the ground), so only real ones are compared.
                if (!double.IsNaN(want.Height)) Assert.AreEqual(want.Height, got.Height, 0.05);
            }
        }

        [Test]
        public void SpeedCamerasKeepTheirWholeLocation()
        {
            var bundle = Bundle();
            int n = 0;
            foreach (var orig in WorldFixture("nvdb_162_atk.json"))
            {
                var want = NvdbSpeedCameras.ParsePoint(orig);
                if (want == null) continue;
                var baked = bundle.NvdbObjects(NvdbSpeedCameras.TypePoint, Around(want.Position)).Sync();
                var got = NvdbSpeedCameras.ParsePoint(baked.Single(o => o.Long("id") == want.Id));
                Assert.AreEqual(want.Name, got.Name);
                Assert.AreEqual(want.Control, got.Control);
                Assert.AreEqual(want.InTunnel, got.InTunnel);
                Assert.AreEqual(want.SequenceId, got.SequenceId);
                Assert.AreEqual(want.RelPos, got.RelPos);
                Assert.AreEqual(want.AgainstSequence, got.AgainstSequence);
                Assert.AreEqual(want.SectionId, got.SectionId);
                Assert.AreEqual(want.Position.E, got.Position.E, 0.25);
                Assert.AreEqual(want.RoadPoint.E, got.RoadPoint.E, 1e-9, "the road point comes from extra.lokasjon as NVDB gave it");
                Assert.AreEqual(want.RoadPoint.N, got.RoadPoint.N, 1e-9);
                n++;
            }
            Assert.Greater(n, 2);
        }

        [Test]
        public void SignalRelationsSurviveBothWays()
        {
            // The Drammen fixtures lie in cell 28_809: ask the whole cell.
            var b = new Bounds25833(28 * 8192 + 1, 809 * 8192 + 1, 29 * 8192 - 1, 810 * 8192 - 1);
            var want = NvdbSource.BuildSignals(WorldFixture("nvdb_89_drammen.json"), WorldFixture("nvdb_90_drammen.json"), WorldFixture("nvdb_91_drammen.json"));
            var bundle = Bundle();
            var got = NvdbSource.BuildSignals(bundle.NvdbObjects(89, b).Sync(), bundle.NvdbObjects(90, b).Sync(), bundle.NvdbObjects(91, b).Sync());
            Assert.AreEqual(want.Plants.Count, got.Plants.Count);
            Assert.AreEqual(want.Points.Count, got.Points.Count);
            foreach (var wp in want.Points)
            {
                var gp = got.Points.Single(p => p.Id == wp.Id);
                Assert.AreEqual(wp.PlantId, gp.PlantId, $"point {wp.Id} plant");
                Assert.AreEqual(wp.Mount, gp.Mount);
                CollectionAssert.AreEquivalent(wp.Heads.Select(h => (h.Id, h.Kind, h.Lamps)).ToList(), gp.Heads.Select(h => (h.Id, h.Kind, h.Lamps)).ToList());
            }
            foreach (var wp in want.Plants)
            {
                var gp = got.Plants.Single(p => p.Id == wp.Id);
                Assert.AreEqual(wp.Name, gp.Name);
                Assert.AreEqual(wp.Use, gp.Use);
                CollectionAssert.AreEqual(wp.PointIds, gp.PointIds);
                Assert.AreEqual(wp.Geometry.Count, gp.Geometry.Count);
            }
            Assert.Greater(got.Points.Sum(p => p.Heads.Count), 5);
        }

        [Test]
        public void ObjectsAreFilteredByBoundsAndListedOnceAcrossCells()
        {
            // Speed limit 900001 crosses the cell border E = 262144 (stored in 31_829 and 32_829), 900002 lies east of it.
            var bundle = Bundle();
            var both = bundle.NvdbObjects(105, new Bounds25833(261000, 6792000, 264000, 6794000)).Sync();
            CollectionAssert.AreEqual(new long[] { 900001, 900002 }, both.Select(o => o.Long("id")).ToArray(), "each id once, by id");
            var west = bundle.NvdbObjects(105, new Bounds25833(261000, 6792000, 262100, 6794000)).Sync();
            CollectionAssert.AreEqual(new long[] { 900001 }, west.Select(o => o.Long("id")).ToArray());
            var east = bundle.NvdbObjects(105, new Bounds25833(262350, 6792000, 264000, 6794000)).Sync();
            CollectionAssert.AreEqual(new long[] { 900002 }, east.Select(o => o.Long("id")).ToArray());
            var wantLimits = Objects(Fixture("limits_original.json"));
            for (int i = 0; i < 2; i++)
            {
                var want = NvdbSource.ParseSpeedLimit(wantLimits[i]);
                var got = NvdbSource.ParseSpeedLimit(both[i]);
                Assert.AreEqual(want.Kmh, got.Kmh);
                Assert.AreEqual(want.Points.Count, got.Points.Count);
                AssertLine(want.Points, got.Points);
            }
            var lokasjon = both[0].Obj("lokasjon").Arr("vegsystemreferanser")[0] as Dictionary<string, object>;
            Assert.AreEqual("K", lokasjon.Obj("strekning").Str("trafikantgruppe"), "\"_tg\" back in lokasjon");
            Assert.AreEqual("Nei", lokasjon.Obj("strekning").Str("adskilte_løp"));
        }

        [Test]
        public void TheLiveServiceIsAskedWhereTheBundleHasNothing()
        {
            var bundle = Bundle();
            Assert.IsNull(bundle.NvdbObjects(105, new Bounds25833(262000, 6792000, 270400, 6794000)).Sync(), "cell 33_829 is absent from the manifest");
            Assert.IsNull(bundle.NvdbObjects(NvdbSource.TypeLightPoint, new Bounds25833(261000, 6792000, 262000, 6793000)).Sync(), "87 is not baked");
            var none = bundle.NvdbObjects(105, new Bounds25833(245800, 6811700, 245900, 6811800)).Sync();
            Assert.IsNotNull(none, "cell 30_831 is in the bundle without speed limits: there are none");
            Assert.AreEqual(0, none.Count);
            var off = BundleSource.InDirectory(Path.Combine(Dir, "no-such-dir"));
            Assert.IsNull(off.NvdbObjects(96, new Bounds25833(261000, 6792000, 262000, 6793000)).Sync());
            Assert.IsNull(off.OverpassRoads(LatLonBounds.Of(new Bounds25833(261000, 6792000, 262000, 6793000))).Sync().elements);
        }

        [Test]
        public void NvdbSourceTakesTheBundleFirstAndNvdbElsewhere()
        {
            var cache = new GeoCache(new MemoryBackend());
            var source = new NvdbSource(cache) { Bundle = Bundle() };
            var sign = NvdbSource.ParseSignPlate(Objects(Fixture("signs_original.json"))[0]);
            var set = source.FetchSigns(Around(sign.Position, 5), default).Sync();
            Assert.AreEqual(1, set.Plates.Count(p => p.Id == sign.Id));
            Assert.AreEqual((0, 0, 0), cache.CountsOf("nvdb"), "neither the cache of live answers nor NVDB was asked");

            // Bounds in the sea off Africa (cell 0_0 is not in the bundle): the cached live page answers, as without a bundle.
            var b = new Bounds25833(0, 0, 10, 10);
            string plates = "{\"objekter\":[{\"id\":9,\"egenskaper\":[{\"id\":5530,\"verdi\":\"362.70 - Fartsgrense 70 km/t\"}],\"geometri\":{\"wkt\":\"POINT Z (5 5 1)\"}}],\"metadata\":{\"returnert\":1}}";
            cache.Fetch(NvdbSource.FirstPageUrl(NvdbSource.TypeSignPlate, b), () => Task.FromResult(Encoding.UTF8.GetBytes(plates)), "nvdb", true).Sync();
            cache.Fetch(NvdbSource.FirstPageUrl(NvdbSource.TypeSpeedLimit, b), () => Task.FromResult(Encoding.UTF8.GetBytes("{\"objekter\":[]}")), "nvdb", true).Sync();
            var live = source.FetchSigns(b, default).Sync();
            Assert.AreEqual(1, live.Plates.Count);
            Assert.AreEqual(9, live.Plates[0].Id);
        }

        // ---- Overpass answers -----------------------------------------------------------------------------------------

        static readonly Bounds25833 Lillehammer = new Bounds25833(261000, 6792500, 263000, 6793600);

        [Test]
        public void FeaturesFromTheBundleParseLikeTheOverpassOriginal()
        {
            var (elements, counts) = Bundle().OverpassFeatures(LatLonBounds.Of(Lillehammer)).Sync();
            Assert.IsNotNull(elements);
            Assert.AreEqual("osmb 2 osml 2 osmw 2 osmp 1", counts, "the power line crossing both cells listed once");
            var want = OverpassSource.Parse(Fixture("overpass_original.json").Arr("elements")).Features;
            var got = OverpassSource.Parse(elements).Features;
            Assert.AreEqual(want.Buildings.Count, got.Buildings.Count);
            foreach (var wb in want.Buildings)
            {
                var gb = got.Buildings.Single(x => x.Id == wb.Id);
                Assert.AreEqual(wb.Tags.Count, gb.Tags.Count);
                foreach (var t in wb.Tags) Assert.AreEqual(t.Value, gb.Tags[t.Key]);
                AssertLine(wb.Polygon, gb.Polygon);
            }
            Assert.AreEqual(want.Areas.Count, got.Areas.Count);
            foreach (var wa in want.Areas)
            {
                var ga = got.Areas.Single(x => x.Kind == wa.Kind && x.Name == wa.Name);
                Assert.AreEqual(wa.Leaf, ga.Leaf);
                AssertLine(wa.Rings[0], ga.Rings[0]);
            }
            Assert.AreEqual(1, got.Waterways.Count);
            Assert.AreEqual(want.Waterways[0].Name, got.Waterways[0].Name);
            AssertLine(want.Waterways[0].Points, got.Waterways[0].Points);
            Assert.AreEqual(1, got.PowerLines.Count);
            AssertLine(want.PowerLines[0].Points, got.PowerLines[0].Points);
            var lake = elements.Cast<Dictionary<string, object>>().Single(e => e.Str("type") == "relation");
            CollectionAssert.AreEqual(new[] { "outer", "inner" }, lake.Arr("members").Select(m => ((Dictionary<string, object>)m).Str("role")).ToArray());
        }

        [Test]
        public void ALakeCutIntoPiecesComesBackWithEveryPieceOfTheBox()
        {
            // data_lake (make_fixtures.py lake_bundle): a 5 x 3 km lake over four cells cut by bake_osm.huge_pieces, the piece of cell
            // 32_829 cut again through its island. Each piece has its own id, so a box over the cell corner gets all five.
            var bundle = BundleSource.InDirectory(Path.Combine(Dir, "data_lake"));
            var box = new Bounds25833(261120, 6790144, 263168, 6792192);   // one coarse tile around the corner of the four cells
            var (elements, counts) = bundle.OverpassFeatures(LatLonBounds.Of(box)).Sync();
            Assert.AreEqual("osmb 0 osml 0 osmw 5 osmp 0", counts);
            var areas = OverpassSource.Parse(elements).Features.Areas;
            Assert.AreEqual(5, areas.Count);
            Assert.AreEqual(5, areas.Select(a => a.Id).Distinct().Count(), "a negative id per piece");
            Assert.IsTrue(areas.All(a => a.IsWater && a.Id < 0 && a.Level == 200f && a.Name == "Teststorvatnet"));
            double area = 0;
            foreach (var a in areas)
            {
                var ring = a.Rings[0];
                double s2 = 0;
                for (int k = 0; k < ring.Count; k++) { var p = ring[k]; var q = ring[(k + 1) % ring.Count]; s2 += p.E * q.N - q.E * p.N; }
                area += Math.Abs(s2) / 2;
            }
            Assert.AreEqual(5000.0 * 3000 - 400 * 400, area, 15000, "the pieces add up to the lake without its island (0.1 % for the 4e-6° grid)");

            // The tile (127, 3315), south-west of the cells' corner, does not hold the lake's centroid: its water is there, at the baked level.
            var key = new TileKey(TileKind.Coarse, 127, 3315);
            var bodies = Water.Build(OverpassSource.Parse(elements).Features, key, _ => 190f);
            Assert.Greater(bodies.Lakes.Count, 0);
            var inside = new Utm33(261000, 6790500);
            Assert.AreEqual(200f + Water.LakeLift, Water.WaterAt(bodies, inside, 190f).SurfaceY, 1e-3f);
        }

        [Test]
        public void RoadsFromTheBundleParseLikeTheOverpassOriginalAndAreListedOnce()
        {
            var cache = new GeoCache(new MemoryBackend());
            var source = new OverpassSource(cache) { Bundle = Bundle() };
            var got = source.FetchRoads(Lillehammer, default).Sync();
            var want = OverpassSource.Parse(Fixture("roads_original.json").Arr("elements")).Roads;
            CollectionAssert.AreEqual(new long[] { 3001, 3002 }, got.Ways.Select(w => w.Id).ToArray(), "3002 crosses the border once; 3003 lies outside the box");
            foreach (var g in got.Ways)
            {
                var w = want.Ways.Single(x => x.Id == g.Id);
                Assert.AreEqual(w.Kind, g.Kind);
                Assert.AreEqual(w.Name, g.Name);
                Assert.AreEqual(w.Maxspeed, g.Maxspeed);
                AssertLine(w.Nodes, g.Nodes);
            }
            Assert.IsNotNull(source.FetchRoadsJson(LatLonBounds.Of(Lillehammer), default).Sync());
            Assert.AreEqual((0, 0, 0), cache.CountsOf("osmroads"), "Overpass was not asked");
            var features = source.FetchFeatures(Lillehammer, default).Sync();
            Assert.AreEqual(2, features.Buildings.Count);
            Assert.AreEqual((0, 0, 0), cache.CountsOf("osm"));
        }

        [Test]
        public void BundleRoadsParseStraightFromTheLayersAsFromTheirElements()
        {
            // A hand-made road layer (roadx kinds): a street with a number tag, a footway, a tram line, a car park way, an underground
            // car park, an open "car park" way and a square mapped as a multipolygon with a hole. ParseRoads (no element dictionaries,
            // tasks/road_types_20261211.md) must give exactly what Parse gives for the same objects as OsmElement dictionaries.
            var parts = new List<(byte role, double[] lonLat)>();
            var objs = new List<(long id, byte gtype, int parts, object[] attrs)>();
            void Add(long id, byte gtype, object[] attrs, params (byte role, double[] lonLat)[] ps) { objs.Add((id, gtype, ps.Length, attrs)); parts.AddRange(ps); }
            (byte, double[]) Ring(byte role, double lon, double lat, double d) => (role, new[] { lon, lat, lon + d, lat, lon + d, lat + d, lon, lat + d, lon, lat });
            Add(11, GtndLayer.LineString, new object[] { "residential", null, null, null, 30.0, null }, (0, new[] { 10.700, 59.910, 10.701, 59.911, 10.702, 59.911 }));
            Add(12, GtndLayer.LineString, new object[] { "footway", null, null, null, null, null }, (0, new[] { 10.703, 59.910, 10.704, 59.912 }));
            Add(13, GtndLayer.LineString, new object[] { null, "tram", null, null, null, null }, (0, new[] { 10.705, 59.910, 10.706, 59.913 }));
            Add(14, GtndLayer.Polygon, new object[] { null, null, "parking", null, null, null }, Ring(0, 10.707, 59.910, 0.001));
            Add(15, GtndLayer.Polygon, new object[] { null, null, "parking", "underground", null, null }, Ring(0, 10.709, 59.910, 0.001));
            Add(16, GtndLayer.LineString, new object[] { null, null, "parking", null, null, null }, (0, new[] { 10.711, 59.910, 10.712, 59.910, 10.712, 59.911, 10.713, 59.911 }));
            Add(17, GtndLayer.Relation, new object[] { "pedestrian", null, null, null, null, "yes" }, Ring(0, 10.720, 59.910, 0.004), Ring(1, 10.721, 59.911, 0.001));
            var l = new GtndLayer
            {
                Name = "roadx", Crs = "4326", Count = objs.Count, Ids = objs.Select(o => o.id).ToArray(), GTypes = objs.Select(o => o.gtype).ToArray(),
                Props = new[] { "highway", "railway", "amenity", "parking", "maxspeed", "area" },
                PartStart = new int[objs.Count + 1], Roles = parts.Select(x => x.role).ToArray(), PointStart = new int[parts.Count + 1],
                X = parts.SelectMany(x => x.lonLat.Where((_, i) => i % 2 == 0)).ToArray(), Y = parts.SelectMany(x => x.lonLat.Where((_, i) => i % 2 == 1)).ToArray(),
            };
            for (int k = 0; k < objs.Count; k++) l.PartStart[k + 1] = l.PartStart[k] + objs[k].parts;
            for (int p = 0; p < parts.Count; p++) l.PointStart[p + 1] = l.PointStart[p] + parts[p].lonLat.Length / 2;
            l.Attrs = Enumerable.Range(0, l.Props.Length).Select(c => (GtndLayer.Column)objs.Select(o => o.attrs[c]).ToArray()).ToArray();
            var objects = Enumerable.Range(0, objs.Count).Select(k => (l, k)).ToList();

            var got = OverpassSource.ParseRoads(objects);
            var want = OverpassSource.Parse(objects.Select(o => (object)BundleSource.OsmElement(o.l, o.k, true)).ToList()).Roads;
            CollectionAssert.AreEqual(new long[] { 11 }, got.Ways.Select(w => w.Id).ToArray());
            CollectionAssert.AreEqual(new long[] { 12 }, got.Paths.Select(w => w.Id).ToArray());
            CollectionAssert.AreEqual(new long[] { 13 }, got.Rails.Select(w => w.Id).ToArray());
            CollectionAssert.AreEqual(new long[] { 14, -17 * 64 }, got.Areas.Select(a => a.Id).ToArray(), "the underground and the open car park are not drawn");
            Assert.AreEqual("30", got.Ways[0].Tags["maxspeed"], "a number tag comes back as its JSON text");
            Assert.AreEqual(1, got.Areas[1].Holes.Count);
            void Same(List<RoadWay> w, List<RoadWay> g)
            {
                Assert.AreEqual(w.Count, g.Count);
                for (int i = 0; i < w.Count; i++)
                {
                    Assert.AreEqual(w[i].Id, g[i].Id);
                    CollectionAssert.AreEqual(w[i].Tags, g[i].Tags);
                    CollectionAssert.AreEqual(w[i].Nodes, g[i].Nodes);
                }
            }
            Same(want.Ways, got.Ways); Same(want.Paths, got.Paths); Same(want.Rails, got.Rails);
            Assert.AreEqual(want.Areas.Count, got.Areas.Count);
            for (int i = 0; i < want.Areas.Count; i++)
            {
                Assert.AreEqual(want.Areas[i].Id, got.Areas[i].Id);
                Assert.AreEqual(want.Areas[i].Kind, got.Areas[i].Kind);
                CollectionAssert.AreEqual(want.Areas[i].Tags, got.Areas[i].Tags);
                CollectionAssert.AreEqual(want.Areas[i].Outer, got.Areas[i].Outer);
                Assert.AreEqual(want.Areas[i].Holes.Count, got.Areas[i].Holes.Count);
                for (int h = 0; h < want.Areas[i].Holes.Count; h++) CollectionAssert.AreEqual(want.Areas[i].Holes[h], got.Areas[i].Holes[h]);
            }
        }

        [Test]
        public void OverpassAnswersKeepOnlyWhatMeetsTheBox()
        {
            var (elements, _) = Bundle().OverpassFeatures(LatLonBounds.Of(Around(new Utm33(262600, 6793300), 20))).Sync();
            var ids = elements.Cast<Dictionary<string, object>>().Select(e => e.Long("id")).ToList();
            CollectionAssert.Contains(ids, 1002L);
            CollectionAssert.DoesNotContain(ids, 1001L);
            CollectionAssert.DoesNotContain(ids, 1004L);
        }

        // ---- binary tables and manifest (2026-12-17) -------------------------------------------------------------------

        /// <summary>data_bin/ (make_fixtures.py --tables-only: bake_global.write_tables, gtnd.encode_manifest over data/).</summary>
        static string DataBin => Path.Combine(Dir, "data_bin");

        [Test]
        public void BinaryTablesHoldTheJsonDictionaries()
        {
            int dicts = 0, values = 0;
            foreach (var file in Directory.GetFiles(Path.Combine(DataBin, "dict"), "*.gtsd"))
            {
                var table = new GtsdTable(File.ReadAllBytes(file));
                foreach (var name in table.Names)
                {
                    dicts++;
                    var json = Json.ParseObject(File.ReadAllText(Path.Combine(Data, "dict", name + ".json")));
                    var bin = table.Dict(name);
                    foreach (var kv in json)
                    {
                        var want = (List<object>)kv.Value;
                        var got = bin(kv.Key);
                        Assert.AreEqual(want.Count, got.Count, $"{name}.{kv.Key}");
                        for (int i = want.Count - 1; i >= 0; i--, values++)   // backwards: values decode in any order
                            Assert.AreEqual(Json.Stringify(want[i]), Json.Stringify(got[i]), $"{name}.{kv.Key}[{i}]");
                        Assert.AreSame(got[0], got[0], "decoded once and kept");
                    }
                    Assert.IsNull(bin("no such key"));
                }
            }
            Assert.AreEqual(11, dicts, "every fixture dictionary in a table");
            Assert.Greater(values, 0);
            var bytes = File.ReadAllBytes(Path.Combine(DataBin, "dict", "nvdb.gtsd"));
            bytes[4] = (byte)(GtsdTable.Version + 1);
            Assert.Throws<InvalidDataException>(() => new GtsdTable(bytes));
        }

        [Test]
        public void BinaryManifestAndTablesAnswerLikeTheJson()
        {
            // The cells of data/ with only data_bin/'s manifest.bin and tables: no manifest.json, no dict/*.json to fall back on.
            string dir = Path.Combine(Path.GetTempPath(), "rally-bundle-bin-" + Guid.NewGuid().ToString("N"));
            try
            {
                foreach (var g in new[] { "nvdb", "osm", "roads" })
                {
                    Directory.CreateDirectory(Path.Combine(dir, g));
                    foreach (var f in Directory.GetFiles(Path.Combine(Data, g), "*.gtnd")) File.Copy(f, Path.Combine(dir, g, Path.GetFileName(f)));
                }
                Directory.CreateDirectory(Path.Combine(dir, "dict"));
                foreach (var f in Directory.GetFiles(Path.Combine(DataBin, "dict"), "*.gtsd")) File.Copy(f, Path.Combine(dir, "dict", Path.GetFileName(f)));
                File.Copy(Path.Combine(DataBin, "manifest.bin"), Path.Combine(dir, "manifest.bin"));
                var json = Bundle();
                var bin = BundleSource.InDirectory(dir);
                var manifest = Json.ParseObject(File.ReadAllText(Path.Combine(Data, "manifest.json")));
                int answers = 0;
                foreach (var layer in manifest.Obj("groups").Obj("nvdb").Arr("layers"))
                {
                    int type = int.Parse(((string)layer).Substring(4));
                    foreach (var cell in manifest.Obj("groups").Obj("nvdb").Arr("cells"))
                    {
                        var ij = ((string)cell).Split('_');
                        double e = 8192.0 * int.Parse(ij[0]), n = 8192.0 * int.Parse(ij[1]);
                        var box = new Bounds25833(e + 1, n + 1, e + 8191, n + 8191);
                        var want = json.NvdbObjects(type, box).Sync();
                        var got = bin.NvdbObjects(type, box).Sync();
                        Assert.IsNotNull(got, $"{layer} {cell}");
                        Assert.AreEqual(Json.Stringify(want), Json.Stringify(got), $"{layer} {cell}");
                        answers += got.Count;
                    }
                }
                Assert.Greater(answers, 20);
                var (wf, wc) = json.OverpassFeatures(LatLonBounds.Of(Lillehammer)).Sync();
                var (gf, gc) = bin.OverpassFeatures(LatLonBounds.Of(Lillehammer)).Sync();
                Assert.AreEqual(wc, gc);
                Assert.AreEqual(Json.Stringify(wf), Json.Stringify(gf));
                var (wr, _) = json.OverpassRoads(LatLonBounds.Of(Lillehammer)).Sync();
                var (gr, _) = bin.OverpassRoads(LatLonBounds.Of(Lillehammer)).Sync();
                Assert.AreEqual(Json.Stringify(wr), Json.Stringify(gr));
                Assert.Greater(gr.Count, 0);
                Assert.IsNull(bin.NvdbObjects(105, new Bounds25833(262000, 6792000, 270400, 6794000)).Sync(), "a cell outside the bitsets is not covered");
            }
            finally { Directory.Delete(dir, true); }
        }

        static void AssertLine(List<Utm33> want, List<Utm33> got)
        {
            Assert.AreEqual(want.Count, got.Count);
            // 4e-6° quantum (rounding ≤ 2e-6°: ≤ 0.22 m north, ≤ 0.1 m east at 61° N); NVDB's 0.5 m quantum rounds by ≤ 0.25 m per axis (≤ 0.36 m).
            for (int i = 0; i < want.Count; i++) Assert.Less(Math.Sqrt(Math.Pow(want[i].E - got[i].E, 2) + Math.Pow(want[i].N - got[i].N, 2)), 0.3, $"point {i}");
        }
    }
}

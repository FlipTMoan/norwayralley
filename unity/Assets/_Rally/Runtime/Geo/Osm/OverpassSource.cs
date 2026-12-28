using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Rally.Core;

namespace Rally.Geo
{
    /// <summary>
    /// buildings.js <c>fetchOsmChunk</c> + <c>parseElements</c>, as two cached Overpass answers: the roads of a box
    /// (<see cref="IRoadSource"/>, the light roads-only query, asked per road region) and a tile's buildings, land cover, water
    /// and power lines (<see cref="IFeatureSource"/>, the heavy one). Geometry is converted to EPSG:25833 on parse. A box that
    /// got no answer (every mirror down) returns null and is not cached, so the next ask tries the network again.
    /// </summary>
    public sealed class OverpassSource : IRoadSource, IFeatureSource
    {
        /// <summary>
        /// A safety cap on the footprints parsed per tile. It was 440 (buildings.js MAX_PER_CHUNK × 2), which kept the first houses by OSM
        /// id: a town tile holds 1 300–4 100 (Bergen Fana 4 077 in its box), so most were never drawn (plan_20261209_houses_trees H1).
        /// </summary>
        public const int MaxBuildings = 6000;

        readonly CachedSource<string> cache, roadsCache;
        readonly IGeoCache store;
        public readonly OverpassMirrors Mirrors;

        public OverpassSource(IGeoCache cache, OverpassMirrors mirrors = null)
        {
            Mirrors = mirrors ?? new OverpassMirrors();
            store = cache;
            this.cache = CachedSource<string>.Text(cache, "osm", Mirrors.Breaker);
            roadsCache = CachedSource<string>.Text(cache, "osmroads", Mirrors.Breaker);
            if (cache is GeoCache g) Contains = g.Contains;
        }

        /// <summary>The map-data bundle, asked before the cache of live answers and Overpass (null: Overpass only).</summary>
        public BundleSource Bundle;

        /// <summary>The bundle's elements for the box (logged with a count per layer), or null: ask the cache / Overpass.</summary>
        async Task<List<object>> Baked(LatLonBounds b, bool roads)
        {
            if (Bundle == null) return null;
            var (elements, counts) = roads ? await Bundle.OverpassRoads(b) : await Bundle.OverpassFeatures(b);
            if (elements != null) RallyLog.Info($"bundle: {(roads ? "roads" : "features")} {counts} for {BundleSource.Where(b.ToUtmEnvelope())}");
            return elements;
        }

        /// <summary>Is a key stored (no network)? Set for a cache view that is not the GeoCache itself (a route download's).</summary>
        public Func<string, Task<bool>> Contains;

        /// <summary>Is the tile's version 2 answer (roads and features in one) in the cache? Read without touching the network.</summary>
        public async Task<bool> HasOldTile(Bounds25833 tile)
            => Contains != null && await Contains(OverpassQuery.OldCacheKey(LatLonBounds.Of(tile)));

        readonly Dictionary<string, (Task<OsmChunk> chunk, int uses)> oldChunks = new Dictionary<string, (Task<OsmChunk>, int)>();

        /// <summary>
        /// The tile's version 2 answer, parsed once for its roads and its features (each takes it once), or null when it is not
        /// cached. A cache that holds an area under the old key gives it without a single Overpass request (2026-11-22 owner:
        /// "when all scenes are cached, only load the missing pieces").
        /// </summary>
        public async Task<OsmChunk> OldTile(Bounds25833 tile)
        {
            var key = OverpassQuery.OldCacheKey(LatLonBounds.Of(tile));
            if (!oldChunks.TryGetValue(key, out var e))
            {
                if (Contains == null || !await Contains(key)) return null;
                if (!oldChunks.TryGetValue(key, out e))
                {
                    e = (ParseOld(key), 0);
                    if (oldChunks.Count > 32) oldChunks.Clear();   // never consumed (tiles dropped): forget them
                }
            }
            if (++e.uses >= 2) oldChunks.Remove(key); else oldChunks[key] = e;
            return await e.chunk;
        }

        async Task<OsmChunk> ParseOld(string key)
        {
            var bytes = await store.Fetch(key, () => Task.FromResult<byte[]>(null), "osm", isText: true);
            if (bytes == null) return null;
            await ParseBudget.Take(bytes.Length);
            long t0 = FrameProbe.Start();
            var chunk = Parse(Json.Parse(System.Text.Encoding.UTF8.GetString(bytes)) as List<object>);
            FrameProbe.Stop("osm.parse", t0);
            return chunk;
        }

        /// <summary>
        /// The <c>elements</c> array of the tile's feature answer as JSON text (what the JS client caches), or null. A tile cached
        /// only under <see cref="OverpassQuery.PreviousCacheKey"/> is served from there without asking Overpass.
        /// </summary>
        public async Task<string> FetchElementsJson(LatLonBounds b, CancellationToken ct)
        {
            var baked = await Baked(b, false);
            if (baked != null) return Json.Stringify(baked);
            var key = OverpassQuery.CacheKey(b);
            if (Contains != null && !await Contains(key))
            {
                var previous = OverpassQuery.PreviousCacheKey(b);
                if (await Contains(previous))
                {
                    var bytes = await store.Fetch(previous, () => Task.FromResult<byte[]>(null), "osm", isText: true);
                    if (bytes != null) return System.Text.Encoding.UTF8.GetString(bytes);
                }
            }
            return await cache.Get(key, async () =>
            {
                var text = await Mirrors.Query(OverpassQuery.Build(b), ct, OverpassMirrors.Priority.Features);
                if (text == null) return null;
                var elements = Json.ParseObject(text).Arr("elements");
                return Json.Stringify(elements ?? new List<object>());
            });
        }

        /// <summary>
        /// The road answer of a box as cached JSON text (the <c>elements</c>, each with only <see cref="OverpassQuery.RoadTags"/>
        /// and its geometry), or null. Asked before any feature query (<see cref="OverpassMirrors.Priority.Roads"/>).
        /// </summary>
        public async Task<string> FetchRoadsJson(LatLonBounds b, CancellationToken ct)
        {
            var baked = await Baked(b, true);
            if (baked != null) return Json.Stringify(baked);
            return await LiveRoadsJson(b, ct);
        }

        Task<string> LiveRoadsJson(LatLonBounds b, CancellationToken ct)
            => roadsCache.Get(OverpassQuery.RoadsCacheKey(b), async () =>
            {
                var text = await Mirrors.Query(OverpassQuery.BuildRoads(b), ct, OverpassMirrors.Priority.Roads);
                if (text == null) return null;
                return Json.Stringify(Slim(Json.ParseObject(text).Arr("elements")));
            });

        /// <summary>Only what the game reads of a road answer: type, id, the kept tags, the geometry (a relation: its members; no bounds, no other tags).</summary>
        static List<object> Slim(List<object> elements)
        {
            var list = new List<object>(elements?.Count ?? 0);
            if (elements == null) return list;
            foreach (var o in elements)
            {
                if (!(o is Dictionary<string, object> el)) continue;
                var tags = el.Obj("tags");
                var kept = new Dictionary<string, object>();
                if (tags != null) foreach (var k in OverpassQuery.RoadTags) if (tags.TryGetValue(k, out var v)) kept[k] = v;
                var slim = new Dictionary<string, object> { { "type", el.Str("type") }, { "id", el.Get("id") }, { "tags", kept }, { "geometry", el.Arr("geometry") } };
                if (el.Arr("members") is List<object> members) slim["members"] = members;   // car parks and squares mapped as multipolygons
                list.Add(slim);
            }
            return list;
        }

        /// <summary>The roads of the box (a road region); null when no mirror answered (the caller asks again).</summary>
        public async Task<RoadGraphData> FetchRoads(Bounds25833 bounds, CancellationToken ct)
        {
            var b = LatLonBounds.Of(bounds);
            if (Bundle != null)
            {
                var (objects, counts) = await Bundle.RoadObjects(b);
                if (objects != null)
                {
                    RallyLog.Info($"bundle: roads {counts} for {BundleSource.Where(b.ToUtmEnvelope())}");
                    long tb = FrameProbe.Start();
                    var fromBundle = ParseRoads(objects);
                    FrameProbe.Stop("osm.parse.roads", tb);
                    await AddTubeRuns(fromBundle, bounds);
                    return fromBundle;
                }
            }
            var json = await LiveRoadsJson(b, ct);
            if (json == null) return null;
            long t0 = FrameProbe.Start();
            var roads = Parse(Json.Parse(json) as List<object>).Roads;
            FrameProbe.Stop("osm.parse.roads", t0);
            TubeTags.Apply(roads);   // no NVDB lines live: the underpasses' boxes
            return roads;
        }

        /// <summary>NVDB 67 Tunnelløp (with heights) and 69 Tunnelportal of the bundle meeting the bounds into <paramref name="roads"/>; a bundle without them adds nothing.</summary>
        async Task AddTubeRuns(RoadGraphData roads, Bounds25833 bounds)
        {
            var runs = await Bundle.NvdbObjects(67, bounds);
            if (runs != null)
                foreach (var o in runs)
                {
                    string type = null, name = null, profile = null; double length = 0, width = 0, height = 0;
                    if (o.Arr("egenskaper") is List<object> props)
                        foreach (var e in props)
                            if (e is Dictionary<string, object> d && d.Get("id") is double id)
                            {
                                if (id == 1130) type = d.Get("verdi") as string;
                                else if (id == 1081) name = d.Get("verdi") as string;
                                else if (id == 1977) profile = d.Get("verdi") as string;
                                else if (d.Get("verdi") is double m) { if (id == 1317) length = m; else if (id == 3897) width = m; else if (id == 10883) height = m; }
                            }
                    long tunnel = 0;
                    foreach (var id in NvdbSource.Related(o, "foreldre", 581)) { tunnel = id; break; }
                    var lines = WktLines(o.Obj("geometri")?.Str("wkt"));
                    float m1317 = TubeTags.LengthOf(length, lines);
                    foreach (var line in lines)
                        if (line.Count >= 2) roads.TubeRuns.Add(new NvdbTubeRun { Id = (long)(double)o.Get("id"), Type = type, Points = line, Name = name, Length = m1317, Tunnel = tunnel, Profile = profile, BoxWidth = (float)width, BoxHeight = (float)height });
                }
            var portals = await Bundle.NvdbObjects(69, bounds);
            if (portals != null)
                foreach (var o in portals)
                    foreach (var line in WktLines(o.Obj("geometri")?.Str("wkt")))
                    {
                        if (line.Count == 0) continue;
                        double built = double.NaN;
                        if (o.Arr("egenskaper") is List<object> props)
                            foreach (var e in props) if (e is Dictionary<string, object> d && d.Get("id") is double id && id == 3097 && d.Get("verdi") is double m) built = m;
                        foreach (var id in NvdbSource.Related(o, "foreldre", 67))
                            foreach (var r in roads.TubeRuns) if (r.Id == id) r.Portals.Add((line, double.IsNaN(built) ? 0f : (float)built));
                        roads.TubePortals.Add(new Utm33(line[0].x, line[0].y));
                        // The middle of the line across the mouth, at its mean height (NVDB −999999: unknown, NaN).
                        double sx = 0, sy = 0, sz = 0; int nz = 0;
                        foreach (var q in line) { sx += q.x; sy += q.y; if (!double.IsNaN(q.z) && q.z > -1000 && q.z < 3000) { sz += q.z; nz++; } }
                        roads.TubePortalMids.Add(new Unity.Mathematics.double3(sx / line.Count, sy / line.Count, nz > 0 ? sz / nz : double.NaN));
                    }
            long t1 = FrameProbe.Start(); TubeTags.Apply(roads); FrameProbe.Stop("tubes.tags", t1);
        }

        /// <summary>The coordinate lists of a POINT / LINESTRING / MULTILINESTRING WKT (with or without Z; no height: NaN).</summary>
        public static List<List<Unity.Mathematics.double3>> WktLines(string wkt)
        {
            var result = new List<List<Unity.Mathematics.double3>>();
            if (string.IsNullOrEmpty(wkt)) return result;
            int i = wkt.IndexOf('(');
            if (i < 0) return result;
            foreach (var part in wkt.Substring(i).Split(new[] { '(', ')' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (part.Trim().Length == 0 || part.Trim() == ",") continue;
                var pts = new List<Unity.Mathematics.double3>();
                foreach (var tup in part.Split(','))
                {
                    var v = tup.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (v.Length < 2) continue;
                    double x = double.Parse(v[0], System.Globalization.CultureInfo.InvariantCulture), y = double.Parse(v[1], System.Globalization.CultureInfo.InvariantCulture);
                    double z = v.Length > 2 ? double.Parse(v[2], System.Globalization.CultureInfo.InvariantCulture) : double.NaN;
                    pts.Add(new Unity.Mathematics.double3(x, y, z));
                }
                if (pts.Count > 0) result.Add(pts);
            }
            return result;
        }

        /// <summary>
        /// What <see cref="Parse"/> makes of the bundle's road elements (<see cref="BundleSource.OsmElement"/>, slim), read straight
        /// from the decoded layers. The element dictionaries (a dictionary and two boxed numbers per point, ~0.25 kB) were all built
        /// and dropped in the frame a road region landed, and the wasm heap keeps such a peak for good: with the <c>roadx</c> layer
        /// (paths, car parks, squares, rails) a central Oslo region made ~0.3 GB more heap (tasks/road_types_20261211.md).
        /// </summary>
        public static RoadGraphData ParseRoads(List<(GtndLayer layer, int k)> objects)
        {
            var roads = new RoadGraphData();
            foreach (var (l, k) in objects)
            {
                var tags = new Dictionary<string, string>();
                for (int c = 0; c < l.Props.Length; c++) { var v = l.Attrs[c][k]; if (v != null) tags[l.Props[c]] = v is string s ? s : Json.Stringify(v); }
                int p0 = l.PartStart[k], p1 = l.PartStart[k + 1];
                bool way = l.GTypes[k] != GtndLayer.Relation;
                var part = Classify(way, tags, p1 > p0 ? l.PointStart[p0 + 1] - l.PointStart[p0] : 0);
                if (part == RoadPart.None || part == RoadPart.Skip) continue;   // nothing else of a road answer reaches the roads
                if (part != RoadPart.Area) AddLine(roads, part, l.Ids[k], tags, Points(l, p0));
                else if (way) { if (p1 > p0 && l.PointStart[p0 + 1] - l.PointStart[p0] >= 4) AddArea(roads, l.Ids[k], tags, Points(l, p0)); }
                else
                {
                    var outer = new List<List<Utm33>>(); var inner = new List<List<Utm33>>();
                    for (int p = p0; p < p1; p++)
                        if (l.PointStart[p + 1] - l.PointStart[p] >= 2) (l.Roles[p] == 0 ? outer : inner).Add(Points(l, p));
                    AddArea(roads, l.Ids[k], tags, outer, inner);
                }
            }
            return roads;
        }

        static List<Utm33> Points(GtndLayer l, int part)
        {
            var pts = new List<Utm33>(l.PointStart[part + 1] - l.PointStart[part]);
            for (int i = l.PointStart[part]; i < l.PointStart[part + 1]; i++)
            {
                double lat = l.Y[i], lon = l.X[i];
                if (double.IsNaN(lat) || double.IsNaN(lon)) continue;
                pts.Add(Proj.ToUtm(new LatLon(lat, lon)));
            }
            return pts;
        }

        /// <summary>The tile's buildings, land cover, water and power lines; null when no mirror answered.</summary>
        public async Task<Features> FetchFeatures(Bounds25833 bounds, CancellationToken ct)
        {
            var f = await FetchFeaturesOnly(bounds, ct);
            if (f != null && Bundle != null)
            {
                // The OSM sights (Geo/Osm/Sights.cs) come from the bundle's poi group only (Overpass is not asked for them); none without it.
                var objects = await Bundle.SightObjects(LatLonBounds.Of(bounds));
                if (objects != null) f.Sights = SightParse.From(objects);
                // Petrol stations, chargers and shops (World/Shops) likewise from the bundle's shop group only; the shops tag their buildings.
                var shops = await Bundle.ShopObjects(LatLonBounds.Of(bounds));
                if (shops != null) { f.Shops = ShopParse.From(shops); ShopParse.TagBuildings(f); }
            }
            return f;
        }

        async Task<Features> FetchFeaturesOnly(Bounds25833 bounds, CancellationToken ct)
        {
            if (Bundle != null)
            {
                var b = LatLonBounds.Of(bounds);
                var answer = await Bundle.FeatureObjects(b);
                if (answer.Objects != null)
                {
                    RallyLog.Info($"bundle: features {answer.Counts} for {BundleSource.Where(b.ToUtmEnvelope())}");
                    return await ParseFeatures(answer);
                }
            }
            var old = await OldTile(bounds);
            if (old != null) return old.Features;
            var json = await FetchElementsJson(LatLonBounds.Of(bounds), ct);
            if (json == null) return null;
            long t0 = FrameProbe.Start();
            var features = Parse(Json.Parse(json) as List<object>).Features;
            FrameProbe.Stop("osm.parse", t0);
            return features;
        }

        /// <summary>buildings.js <c>parseElements</c>.</summary>
        public static OsmChunk Parse(List<object> elements)
        {
            var chunk = new OsmChunk();
            if (elements == null) return chunk;
            foreach (var o in elements)
            {
                if (!(o is Dictionary<string, object> el)) continue;
                var tags = Tags(el.Obj("tags"));
                if (tags != null) Add(chunk, new Shape(el), tags);
            }
            return chunk;
        }

        /// <summary>
        /// What <see cref="Parse"/> makes of the bundle's feature objects (<see cref="BundleSource.OverpassFeatures"/>), read straight from the decoded
        /// layers, as <see cref="ParseRoads"/> reads the roads: the element dictionaries were one per house corner, 50 000 and more for a town tile, all
        /// alive at once and for several tiles together, and the web heap keeps such a peak (2026-12-27, tasks/plan_20261227_phone_memory.md).
        /// Houses with the same tags share one dictionary: replace it, never write in it.
        /// </summary>
        public static async Task<Features> ParseFeatures(BundleSource.FeatureAnswer answer)
        {
            var chunk = new OsmChunk();
            var same = new Dictionary<string, Dictionary<string, string>>();
            var key = new System.Text.StringBuilder();
            long t0 = FrameProbe.Start();
            for (int i = 0; i < answer.Objects.Count; i++)
            {
                if (i % 64 == 63)
                {
                    FrameProbe.Stop("osm.parse", t0);
                    await WorkBudget.SliceBytes();
                    if (i % 512 == 511) await WorkBudget.Slice();
                    t0 = FrameProbe.Start();
                }
                var (l, k) = answer.Objects[i];
                int building = System.Array.IndexOf(l.Props, "building"), n = 0;
                bool house = building >= 0 && l.Attrs[building][k] != null;
                string measured = null, type = null; Dictionary<string, string> tags = null;
                if (house)
                {
                    long id = l.GTypes[k] == GtndLayer.Relation ? -l.Ids[k] : l.Ids[k];
                    answer.Measured?.TryGetValue(id, out measured); answer.Types?.TryGetValue(id, out type);
                    key.Clear().Append(l.Name).Append('\n').Append(measured).Append('\n').Append(type);
                }
                for (int c = 0; c < l.Props.Length; c++)
                {
                    var v = l.Attrs[c][k];
                    if (v == null) continue;
                    n++; if (house) key.Append('\n').Append(l.Props[c]).Append(' ').Append(v is string s ? s : Json.Stringify(v));
                }
                string known = house ? key.ToString() : null;
                if (known == null || !same.TryGetValue(known, out tags))
                {
                    tags = new Dictionary<string, string>(n + (measured != null ? 1 : 0) + (type != null ? 1 : 0));
                    for (int c = 0; c < l.Props.Length; c++) { var v = l.Attrs[c][k]; if (v != null) tags[l.Props[c]] = v is string s ? s : Json.Stringify(v); }
                    if (measured != null) tags[BundleSource.MeasuredTag] = measured;
                    if (type != null) tags[BundleSource.TypeTag] = type;
                    if (known != null) same[known] = tags;
                }
                Add(chunk, new Shape(l, k), tags);
            }
            FrameProbe.Stop("osm.parse", t0);
            return chunk.Features;
        }

        /// <summary>An element's geometry, from an Overpass answer's dictionaries or straight from a decoded layer of the bundle.</summary>
        readonly struct Shape
        {
            readonly Dictionary<string, object> el; readonly GtndLayer l; readonly int k;
            public readonly bool Way, Relation; public readonly long Id;
            /// <summary>The points of a way's line; 0 without one.</summary>
            public readonly int Count;
            public Shape(Dictionary<string, object> el)
            {
                this.el = el; l = null; k = 0;
                string type = el.Str("type"); Way = type == "way"; Relation = type == "relation";
                Id = el.Long("id"); Count = el.Arr("geometry")?.Count ?? 0;
            }
            public Shape(GtndLayer l, int k)
            {
                el = null; this.l = l; this.k = k;
                Relation = l.GTypes[k] == GtndLayer.Relation; Way = !Relation; Id = l.Ids[k];
                int p = l.PartStart[k]; Count = Way && l.PartStart[k + 1] > p ? l.PointStart[p + 1] - l.PointStart[p] : 0;
            }
            public List<Utm33> Line() => l != null ? Points(l, l.PartStart[k]) : Points(el.Arr("geometry"));
            /// <summary>A relation's member ways of two points or more, by role.</summary>
            public void Members(List<List<Utm33>> outer, List<List<Utm33>> inner)
            {
                if (l != null)
                {
                    for (int p = l.PartStart[k]; p < l.PartStart[k + 1]; p++)
                        if (l.PointStart[p + 1] - l.PointStart[p] >= 2) (l.Roles[p] == 0 ? outer : inner)?.Add(Points(l, p));
                    return;
                }
                if (!(el.Arr("members") is List<object> members)) return;
                foreach (var mo in members)
                    if (mo is Dictionary<string, object> m && m.Str("type") == "way" && m.Arr("geometry") is List<object> g && g.Count >= 2) (m.Str("role") == "inner" ? inner : outer)?.Add(Points(g));
            }
        }

        /// <summary>One element into the chunk.</summary>
        static void Add(OsmChunk chunk, in Shape el, Dictionary<string, string> tags)
        {
            {
                // Roads, and the road answer's paved areas (car parks, pedestrian squares), paths and railway lines
                // (tasks/road_types_20261211.md); ParseRoads sorts the bundle's road elements the same way.
                var part = Classify(el.Way, tags, el.Count);
                if (part != RoadPart.None)
                {
                    if (part == RoadPart.Area) AddArea(chunk.Roads, el, tags);
                    else if (part != RoadPart.Skip) AddLine(chunk.Roads, part, el.Id, tags, el.Line());
                    return;
                }
                if (tags.ContainsKey("building"))
                {
                    // Past the cap only further footprints are skipped. A `break` here dropped everything the answer listed after
                    // the 440th house (sorted by id): in town tiles whole roads, rivers and fields went missing (2026-11-22).
                    if (chunk.Features.Buildings.Count >= MaxBuildings) return;
                    var rings = RingsOf(el);
                    if (rings.Count == 0) return;
                    // The outer ring with the most vertices is the footprint; holes and courtyards do not change where the walls go.
                    var polygon = rings[0];
                    foreach (var r in rings) if (r.Count > polygon.Count) polygon = r;
                    chunk.Features.Buildings.Add(new Building { Id = el.Id, Polygon = polygon, Tags = tags });
                    return;
                }
                if (tags.ContainsKey("waterway") && el.Way && el.Count >= 2)
                {
                    chunk.Features.Waterways.Add(new Waterway
                    {
                        Kind = tags["waterway"], Name = Tag(tags, "name"),
                        Width = float.TryParse(Tag(tags, "width"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var w) ? w : 0,
                        Culvert = Waterway.IsUnderground(Tag(tags, "tunnel"), Tag(tags, "location")),
                        Points = el.Line(),
                    });
                    return;
                }
                if (tags.ContainsKey("power") && el.Way && el.Count >= 2)
                {
                    chunk.Features.PowerLines.Add(new PowerLine { Id = el.Id, Kind = tags["power"], Points = el.Line() });
                    return;
                }
                if (Tag(tags, "barrier") == "fence" && el.Way && el.Count >= 2)
                {
                    chunk.Features.Fences.Add(new Fence { Id = el.Id, Points = el.Line() });   // bundle layer osmp (World/Scenery)
                    return;
                }
                if (AddSport(chunk.Features, el, tags)) return;   // bundle layer osms (World/Sports, 2026-12-17)
                string kind = Tag(tags, "landuse") ?? Tag(tags, "natural") ?? (Tag(tags, "amenity") == "grave_yard" ? "cemetery" : null);   // a churchyard is a cemetery (World/Scenery/Cemeteries)
                if (kind == null) return;
                // One area per outer ring: every reader takes Rings[0] as the outline, so a multipolygon lake in two parts
                // (or a lake whose outline is split over many ways, Kasfjordvatnet r17085159) is drawn whole.
                // rally:level: the bundle's lake surface for water wider than a coarse tile (bake_osm.py lake_levels).
                float level = float.TryParse(Tag(tags, "rally:level"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var lv) ? lv : float.NaN;
                foreach (var ring in RingsOf(el))
                    chunk.Features.Areas.Add(new Area
                    {
                        Kind = kind, Leaf = Tag(tags, "leaf_type"), Water = Tag(tags, "water"), Wetland = Tag(tags, "wetland"), Name = Tag(tags, "name"),
                        Id = el.Id, Level = level, Sloped = Tag(tags, "rally:sloped") == "yes",
                        Rings = new List<List<Utm33>> { ring },
                    });
            }
        }

        static string Tag(Dictionary<string, string> tags, string key) => tags.TryGetValue(key, out var v) ? v : null;

        /// <summary>The leisure values of an outdoor sports area (bake_osm.py SPORT_LEISURE) and the ice sports kept without one (ICE_SPORTS).</summary>
        public static readonly string[] SportLeisure = { "pitch", "track", "stadium", "ice_rink" }, IceSports = { "skating", "ice_skating", "ice_hockey", "bandy", "speed_skating" };

        /// <summary>
        /// An element of bundle layer osms: a sports area (<see cref="SportArea"/>: outer ring and holes; a closed track line with <c>area=no</c>)
        /// or a floodlight mast (a one-point way). False for anything else. Kept apart from <see cref="Features.Areas"/>: no land cover reads them.
        /// </summary>
        static bool AddSport(Features f, in Shape el, Dictionary<string, string> tags)
        {
            if (Tag(tags, "tower:type") == "lighting" || Tag(tags, "light_source") == "floodlight" || Tag(tags, "man_made") == "floodlight")
            {
                if (!el.Way || el.Count != 1) return false;
                float.TryParse(Tag(tags, "height"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var mh);
                f.Floodlights.Add(new Floodlight { Id = el.Id, Pos = el.Line()[0], Height = mh });
                return true;
            }
            string leisure = Tag(tags, "leisure"), sport = Tag(tags, "sport");
            bool ice = false;
            if (leisure == null && sport != null) foreach (var s in sport.Split(';')) if (System.Array.IndexOf(IceSports, s.Trim()) >= 0) ice = true;
            if (System.Array.IndexOf(SportLeisure, leisure) < 0 && !ice) return false;
            if (tags.ContainsKey("building") || tags.ContainsKey("landuse") || tags.ContainsKey("natural")) return false;
            var a = new SportArea
            {
                Id = el.Id, Leisure = leisure, Sport = sport, Surface = Tag(tags, "surface"), Name = Tag(tags, "name"), Lit = Tag(tags, "lit") == "yes",
                Line = Tag(tags, "area") == "no", Relation = el.Relation,
                Width = float.TryParse(Tag(tags, "width"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var w) ? w : 0f,
                Lanes = int.TryParse(Tag(tags, "lanes"), out var n) ? n : 0,
            };
            if (a.Line)
            {
                if (!el.Way || el.Count < 5) return false;
                a.Outer = el.Line();
            }
            else if (el.Way)
            {
                if (el.Count < 4) return false;
                a.Outer = el.Line();
            }
            else
            {
                var outer = new List<List<Utm33>>();
                var inner = new List<List<Utm33>>();
                el.Members(outer, inner);
                List<Utm33> best = null;
                foreach (var r in JoinRings(outer)) if (r.Count >= 4 && (best == null || r.Count > best.Count)) best = r;
                if (best == null) return false;
                a.Outer = best;
                foreach (var r in JoinRings(inner)) if (r.Count >= 4) a.Holes.Add(r);
            }
            f.Sports.Add(a);
            return true;
        }

        /// <summary>A car park (<c>amenity=parking</c>) or a highway mapped as an area (<c>area=yes</c>: a pedestrian square), not a building.</summary>
        public static bool IsPavedArea(Dictionary<string, string> tags)
            => !tags.ContainsKey("building") && (Tag(tags, "amenity") == "parking" || tags.ContainsKey("highway") && Tag(tags, "area") == "yes");

        /// <summary>A paved area drawn on the ground: not under or on top of a building (<c>parking=underground|multi-storey|rooftop</c>,
        /// <c>location=underground</c>, a negative <c>layer</c>), and of a kind the game draws (car parks, pedestrian squares).</summary>
        public static bool PavedAreaKept(Dictionary<string, string> tags)
        {
            var p = Tag(tags, "parking");
            if (p == "underground" || p == "multi-storey" || p == "rooftop" || p == "carports" || p == "garage_boxes") return false;
            if (Tag(tags, "location") == "underground" || Tag(tags, "location") == "rooftop") return false;
            if (int.TryParse(Tag(tags, "layer"), out var layer) && layer != 0) return false;
            return Tag(tags, "amenity") == "parking" || Tag(tags, "highway") == "pedestrian";
        }

        enum RoadPart { None, Skip, Area, Rail, Path, Way }

        /// <summary>What a road answer's element is: a kept paved area, a railway line, a path, a road; Skip: of those kinds but not
        /// drawn (an underground car park, a way without two points); None: none of them (a feature answer's building, land cover …).</summary>
        static RoadPart Classify(bool way, Dictionary<string, string> tags, int points)
        {
            if (IsPavedArea(tags)) return PavedAreaKept(tags) ? RoadPart.Area : RoadPart.Skip;
            if (tags.ContainsKey("railway") && !tags.ContainsKey("highway")) return way && points >= 2 ? RoadPart.Rail : RoadPart.Skip;
            if (way && System.Array.IndexOf(OverpassQuery.PathClasses, Tag(tags, "highway")) >= 0) return points >= 2 ? RoadPart.Path : RoadPart.Skip;
            return tags.ContainsKey("highway") && way && points >= 2 ? RoadPart.Way : RoadPart.None;
        }

        /// <summary>
        /// The longest road bridge there is (m), and the longest on a small road (Nerlandsøybrua, 419 m): a longer way with a bridge tag is a road tagged by
        /// mistake (seen from the Dokka delta 2026-12-25: farm roads of 2 to 14 km up the hillside with bridge=yes on the whole way; the deck is lifted
        /// until it clears the land under it, so it stood 60 to 140 m over the valley).
        /// </summary>
        public const double LongestBridge = 2000, LongestSmallBridge = 550;

        /// <summary>Whether a way's bridge tag can be true for its length and class.</summary>
        public static bool CanBeBridge(Dictionary<string, string> tags, List<Utm33> nodes)
        {
            double length = 0; for (int i = 1; i < nodes.Count; i++) length += System.Math.Sqrt((nodes[i].E - nodes[i - 1].E) * (nodes[i].E - nodes[i - 1].E) + (nodes[i].N - nodes[i - 1].N) * (nodes[i].N - nodes[i - 1].N));
            string c = Tag(tags, "highway");
            return length <= (c == "unclassified" || c == "residential" || c == "service" || c == "track" || c == "living_street" || c == "road" ? LongestSmallBridge : LongestBridge);
        }

        static void AddLine(RoadGraphData roads, RoadPart part, long id, Dictionary<string, string> tags, List<Utm33> nodes)
        {
            if (part == RoadPart.Way && tags.ContainsKey("bridge") && !CanBeBridge(tags, nodes)) tags.Remove("bridge");
            (part == RoadPart.Rail ? roads.Rails : part == RoadPart.Path ? roads.Paths : roads.Ways).Add(new RoadWay { Id = id, Tags = tags, Nodes = nodes });
        }

        static void AddArea(RoadGraphData roads, in Shape el, Dictionary<string, string> tags)
        {
            if (el.Way)
            {
                if (el.Count >= 4) AddArea(roads, el.Id, tags, el.Line());
                return;
            }
            if (!el.Relation) return;
            var outer = new List<List<Utm33>>(); var inner = new List<List<Utm33>>();
            el.Members(outer, inner);
            AddArea(roads, el.Id, tags, outer, inner);
        }

        static string AreaKind(Dictionary<string, string> tags) => Tag(tags, "amenity") == "parking" ? "parking" : Tag(tags, "highway");

        /// <summary>A paved area mapped as a closed way (at least 4 points).</summary>
        static void AddArea(RoadGraphData roads, long id, Dictionary<string, string> tags, List<Utm33> ring)
        {
            if (!Same(ring[0], ring[ring.Count - 1])) return;   // an open way: not an area
            roads.Areas.Add(new RoadArea { Id = id, Kind = AreaKind(tags), Tags = tags, Outer = ring });
        }

        /// <summary>A paved area mapped as a multipolygon: its outer and inner member ways (at least 2 points each).</summary>
        static void AddArea(RoadGraphData roads, long id, Dictionary<string, string> tags, List<List<Utm33>> outer, List<List<Utm33>> inner)
        {
            string kind = AreaKind(tags);
            var holes = new List<List<Utm33>>();
            foreach (var r in JoinRings(inner)) if (r.Count >= 4 && Same(r[0], r[r.Count - 1])) holes.Add(r);
            int k = 0;
            foreach (var r in JoinRings(outer))
            {
                if (r.Count < 4 || !Same(r[0], r[r.Count - 1])) continue;
                // One area per outer ring (its own id: the relation's times 64 plus the ring, negative), with the holes inside it.
                var a = new RoadArea { Id = -(id * 64 + k++), Kind = kind, Tags = tags, Outer = r };
                foreach (var h in holes) if (InRing(h[0], r)) a.Holes.Add(h);
                roads.Areas.Add(a);
            }
        }

        static Dictionary<string, string> Tags(Dictionary<string, object> raw)
        {
            if (raw == null) return null;
            var tags = new Dictionary<string, string>(raw.Count);
            foreach (var kv in raw) tags[kv.Key] = kv.Value is string s ? s : Json.Stringify(kv.Value);
            return tags;
        }

        static List<Utm33> Points(List<object> geometry)
        {
            var pts = new List<Utm33>(geometry.Count);
            foreach (var g in geometry)
            {
                if (!(g is Dictionary<string, object> p)) continue;
                double lat = p.Num("lat"), lon = p.Num("lon");
                if (double.IsNaN(lat) || double.IsNaN(lon)) continue;
                pts.Add(Proj.ToUtm(new LatLon(lat, lon)));
            }
            return pts;
        }

        /// <summary>
        /// buildings.js <c>ringsOf</c>: a way's geometry, or the outer rings of a multipolygon relation. The outer members are
        /// joined end to end into rings first: a big lake's outline is often split over many open ways (Kasfjordvatnet, 14),
        /// each of which alone is a sliver, not the lake. A chain that does not close (a member missing) is kept as it is.
        /// </summary>
        static List<List<Utm33>> RingsOf(in Shape el)
        {
            var rings = new List<List<Utm33>>(1);
            if (el.Way) { if (el.Count >= 3) rings.Add(el.Line()); }
            else if (el.Relation)
            {
                var parts = new List<List<Utm33>>();
                el.Members(parts, null);
                foreach (var r in JoinRings(parts)) if (r.Count >= 3) rings.Add(r);
            }
            return rings;
        }

        /// <summary>Open ways joined where their ends meet (either way round) until each chain closes or nothing more fits.</summary>
        static List<List<Utm33>> JoinRings(List<List<Utm33>> parts)
        {
            var rings = new List<List<Utm33>>();
            var left = new List<List<Utm33>>(parts);
            while (left.Count > 0)
            {
                var ring = new List<Utm33>(left[0]);
                left.RemoveAt(0);
                while (!Same(ring[0], ring[ring.Count - 1]))
                {
                    var end = ring[ring.Count - 1];
                    int k = left.FindIndex(w => Same(w[0], end) || Same(w[w.Count - 1], end));
                    if (k < 0) break;
                    var next = left[k];
                    left.RemoveAt(k);
                    if (!Same(next[0], end)) { next = new List<Utm33>(next); next.Reverse(); }
                    for (int i = 1; i < next.Count; i++) ring.Add(next[i]);
                }
                rings.Add(ring);
            }
            return rings;
        }

        static bool Same(Utm33 a, Utm33 b) => a.E == b.E && a.N == b.N;

        /// <summary>Even-odd point in ring.</summary>
        static bool InRing(Utm33 p, List<Utm33> ring)
        {
            bool inside = false;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
                if ((ring[i].N > p.N) != (ring[j].N > p.N) && p.E < (ring[j].E - ring[i].E) * (p.N - ring[i].N) / (ring[j].N - ring[i].N) + ring[i].E) inside = !inside;
            return inside;
        }
    }

    /// <summary>Everything one Overpass answer yields for a chunk.</summary>
    public sealed class OsmChunk
    {
        public RoadGraphData Roads = new RoadGraphData();
        public Features Features = new Features();
    }
}

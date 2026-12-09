using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Rally.Core;

namespace Rally.Geo
{
    /// <summary>
    /// The map-data bundle (bake/README.md, tasks/plan_20261208_bundled_data.md): Norway's NVDB objects and OSM ways baked once into
    /// 8 km GTND cells and served next to the game, asked before NVDB and Overpass so slow public servers stop mattering (Overpass
    /// took 36 s for one node on 2026-12-06). It rebuilds what the live service would have answered for the asked bounds (every
    /// object whose bounding box meets them, each id once), so the parsers stay as they are. A null answer means "ask the live
    /// service": the bundle is off (no manifest), the layer is not baked, a cell of the bounds is absent from the manifest (outside
    /// Norway, or nothing there), or a cell failed to load. Cells come through the GeoCache (kind "bundle", keyed by URL and the
    /// manifest's build stamp), so a second visit reads them from IndexedDB; in the editor they are read from a directory
    /// (<see cref="EnvVar"/>, default <c>~/rally-bake/data</c>) without caching. The last <see cref="MaxCells"/> cells stay decoded.
    /// </summary>
    public sealed class BundleSource
    {
        public const int CellSize = 8192, Format = GtndCell.Version;   // the manifest names the cells' format
        public const int TimeoutMs = 20000, ManifestTimeoutMs = 10000;
        /// <summary>Decoded cells kept: a tile's neighbourhood (a road region is 6 km, a cell 8 km) touches at most 4–9.</summary>
        public const int MaxCells = 24;
        /// <summary>
        /// Decoded terrain cells kept (<see cref="DemCell"/>, 0.6 MB each): the coarse ring (up to 7 km around the car) and the road
        /// ground's 5 × 5 tiles touch 3 × 3 cells, and a tile near a cell edge reads its neighbour for the slope.
        /// </summary>
        public const int MaxDemCells = 12;
        /// <summary>The manifest group of the coarse terrain (bake/bake_terrain.py, data/dem/&lt;i&gt;_&lt;j&gt;.gtdm).</summary>
        public const string DemGroup = "dem";
        /// <summary>Bounds wider than this many cells go to the live service (nothing in the game asks for such a box).</summary>
        public const int MaxCellsPerAsk = 36;
        /// <summary>
        /// Metres added around a lat/lon box's UTM envelope when picking cells: a parallel is a curve in EPSG:25833, so the envelope
        /// of the four corners misses a sliver of up to ~2 m along a 6 km edge at 70° N.
        /// </summary>
        public const double LatLonMarginM = 20;
        /// <summary>Editor / desktop: a data directory, an http(s) base URL, or "off". Overrides the default <c>~/rally-bake/data</c>.</summary>
        public const string EnvVar = "RALLY_DATA";
        /// <summary>Like <see cref="EnvVar"/>, set from code (tests, tools); wins over it.</summary>
        public static string DataOverride;

        public static readonly string[] FeatureLayers = { "osmb", "osml", "osmw", "osmp" };
        public static readonly string[] RoadLayers = { "roads" };

        sealed class Manifest
        {
            public string Built;
            /// <summary>Content hash per folder (manifest "stamps", bake_global.py): a file's cached copy is keyed with its folder's
            /// stamp, so a re-bake of one part is fetched again and the rest stays cached. Empty for an older manifest (Built then).</summary>
            public readonly Dictionary<string, string> Stamps = new Dictionary<string, string>();
            /// <summary>global/global.gtnd is there (bake_global.py: tourist routes 777, ferry connections 770, place names 343).</summary>
            public bool Global;
            /// <summary>The terrain group lists every covered cell with land (bake_terrain.py over the whole covered list,
            /// manifest "dem": {"complete": true}): a covered cell without a terrain file is open sea, map data or not.</summary>
            public bool DemComplete;
            public readonly Dictionary<string, (HashSet<string> layers, HashSet<string> cells)> Groups = new Dictionary<string, (HashSet<string>, HashSet<string>)>();
            /// <summary>Cells in any group: covered by the bundle. A group without such a cell has nothing there (a mountain cell with
            /// lakes but no roads) and answers empty for it, instead of sending the whole ask to the live service.</summary>
            public readonly HashSet<string> Covered = new HashSet<string>();
        }

        /// <summary>What every view of one bundle shares: the manifest, the dictionaries and the decoded cells.</summary>
        sealed class State
        {
            public string Url, Dir;
            public Task<Manifest> ManifestTask;
            public readonly HashSet<string> Failed = new HashSet<string>();
            public readonly Dictionary<string, Task<Dictionary<string, object>>> Dicts = new Dictionary<string, Task<Dictionary<string, object>>>();
            public readonly Dictionary<string, Task<GtndCell>> Cells = new Dictionary<string, Task<GtndCell>>();
            public readonly LinkedList<string> Order = new LinkedList<string>();
            public readonly Dictionary<string, Task<GtdmCell>> DemCells = new Dictionary<string, Task<GtdmCell>>();
            public readonly LinkedList<string> DemOrder = new LinkedList<string>();
        }

        readonly State state;
        readonly IGeoCache cache;
        readonly bool pin;
        readonly HashSet<string> pinned = new HashSet<string>();

        BundleSource(State state, IGeoCache cache, bool pin) { this.state = state; this.cache = cache; this.pin = pin; }

        /// <summary>A bundle served at <paramref name="baseUrl"/> (ending in "/"), cells through <paramref name="cache"/> (may be null).</summary>
        public static BundleSource AtUrl(string baseUrl, IGeoCache cache) => new BundleSource(new State { Url = baseUrl }, cache, false);

        /// <summary>A bundle in a local directory (editor, tests, tools): read straight from disk, not cached.</summary>
        public static BundleSource InDirectory(string dir) => new BundleSource(new State { Dir = dir }, null, false);

        /// <summary>
        /// The same bundle seen through another cache (a saved route's pinning view): its cells are stored and pinned there, also those
        /// already decoded here (Rally.Gameplay.PinningCache counts and pins on every fetch).
        /// </summary>
        public BundleSource Over(IGeoCache view) => new BundleSource(state, view, true);

        /// <summary>
        /// The game's bundle: in the web build <c>../data/</c> next to the Unity build (served at /norwayralley/unity/, the bundle at
        /// /norwayralley/data/); elsewhere <see cref="DataOverride"/>, <see cref="EnvVar"/> or <c>~/rally-bake/data</c> when it exists.
        /// Null (with one log line) when there is none: everything then asks the live services as before.
        /// </summary>
        public static BundleSource ForGame(IGeoCache cache)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            string page = UnityEngine.Application.absoluteURL;
            if (string.IsNullOrEmpty(page) || !Uri.TryCreate(page, UriKind.Absolute, out var pageUri))
            {
                RallyLog.Info("bundle: off (no page URL); NVDB and Overpass are asked live");
                return null;
            }
            return AtUrl(new Uri(pageUri, "../data/").ToString(), cache);
#else
            string where = DataOverride ?? Environment.GetEnvironmentVariable(EnvVar);
            if (string.IsNullOrEmpty(where)) where = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "rally-bake", "data");
            if (where == "off") { RallyLog.Info($"bundle: off ({EnvVar}=off); NVDB and Overpass are asked live"); return null; }
            if (where.StartsWith("http://", StringComparison.Ordinal) || where.StartsWith("https://", StringComparison.Ordinal))
                return AtUrl(where.EndsWith("/") ? where : where + "/", cache);
            if (!Directory.Exists(where)) { RallyLog.Info($"bundle: off (no directory {where}; {EnvVar} names another); NVDB and Overpass are asked live"); return null; }
            return InDirectory(where);
#endif
        }

        // ---- loading ----------------------------------------------------------------------------------------------------------

        Task<Manifest> GetManifest() => state.ManifestTask ??= LoadManifest();

        async Task<Manifest> LoadManifest()
        {
            string where = state.Dir ?? state.Url;
            try
            {
                byte[] bytes = state.Dir != null ? File.ReadAllBytes(Path.Combine(state.Dir, "manifest.json"))
                    : await Http.GetBytes(state.Url + "manifest.json", ManifestTimeoutMs, CancellationToken.None);
                var m = ParseManifest(Encoding.UTF8.GetString(bytes));
                var sb = new StringBuilder();
                foreach (var g in m.Groups) sb.Append(sb.Length > 0 ? ", " : "").Append(g.Key).Append(' ').Append(g.Value.cells.Count).Append(" cells (").Append(string.Join(" ", g.Value.layers)).Append(')');
                RallyLog.Info($"bundle: {where} built {m.Built}: {sb}");
                return m;
            }
            catch (Exception e)
            {
                RallyLog.Info($"bundle: off (manifest at {where}: {e.Message}); NVDB and Overpass are asked live");
                return null;
            }
        }

        static Manifest ParseManifest(string text)
        {
            var o = Json.ParseObject(text);
            if ((int)o.Num("format", -1) != Format) throw new InvalidDataException($"format {o.Get("format")}, expected {Format}");
            if ((int)o.Num("cell", -1) != CellSize) throw new InvalidDataException($"cell {o.Get("cell")}, expected {CellSize}");
            var m = new Manifest { Built = o.Get("built")?.ToString() ?? "", Global = o.Get("global") is bool g0 && g0 };
            if (o.Obj("stamps") is Dictionary<string, object> st) foreach (var kv in st) if (kv.Value is string sv) m.Stamps[kv.Key] = sv;
            foreach (var c in o.Arr("covered") ?? new List<object>()) if (c is string cs) m.Covered.Add(cs);   // land and sea within 12 km of Norway (bake_global.py)
            var groups = o.Obj("groups");
            if (groups != null)
                foreach (var kv in groups)
                {
                    if (!(kv.Value is Dictionary<string, object> g)) continue;
                    var layers = new HashSet<string>();
                    var cells = new HashSet<string>();
                    foreach (var l in g.Arr("layers") ?? new List<object>()) if (l is string s) layers.Add(s);
                    foreach (var c in g.Arr("cells") ?? new List<object>()) if (c is string s) cells.Add(s);
                    m.Groups[kv.Key] = (layers, cells);
                    if (kv.Key == DemGroup && g.Get("complete") is bool done && done) m.DemComplete = true;
                    m.Covered.UnionWith(cells);
                }
            return m;
        }

        /// <summary>A file of the bundle: from disk, or over HTTP through the cache (keyed with the build stamp: a re-bake is fetched anew).</summary>
        Task<byte[]> Load(string path, string built, bool isText)
        {
            if (state.Dir != null)
            {
                try { return Task.FromResult(File.ReadAllBytes(Path.Combine(state.Dir, path))); }
                catch (Exception e) { return Task.FromException<byte[]>(e); }
            }
            var mt = state.ManifestTask;   // always loaded before any file is asked for
            int slash = path.IndexOf('/');
            if (mt != null && mt.IsCompleted && !mt.IsFaulted && mt.Result != null && slash > 0
                && mt.Result.Stamps.TryGetValue(path.Substring(0, slash), out var stamp)) built = stamp;
            string url = state.Url + path + "?v=" + Uri.EscapeDataString(built);
            Func<Task<byte[]>> get = () => Http.GetBytes(url, TimeoutMs, CancellationToken.None);
            return cache != null ? cache.Fetch(url, get, "bundle", isText) : get();
        }

        Task<Dictionary<string, object>> Dict(string name, string built)
        {
            if (!state.Dicts.TryGetValue(name, out var t)) state.Dicts[name] = t = LoadDict(name, built);
            return t;
        }

        async Task<Dictionary<string, object>> LoadDict(string name, string built)
        {
            var bytes = await Load("dict/" + name + ".json", built, true);
            return Json.ParseObject(Encoding.UTF8.GetString(bytes));
        }

        Task<GtndCell> Cell(string path, string built) => Cached(state.Cells, state.Order, MaxCells, path, built, b => new GtndCell(b));

        /// <summary>A decoded cell of <paramref name="cells"/>, loaded once and kept while among the last <paramref name="max"/> asked for.</summary>
        Task<T> Cached<T>(Dictionary<string, Task<T>> cells, LinkedList<string> order, int max, string path, string built, Func<byte[], T> parse)
        {
            if (cells.TryGetValue(path, out var t))
            {
                order.Remove(path);
                order.AddFirst(path);
                if (pin && cache != null && state.Url != null && pinned.Add(path)) _ = PinQuietly(path, built);
                return t;
            }
            if (pin) pinned.Add(path);   // loaded through this view: stored and pinned there
            cells[path] = t = LoadCell(path, built, parse);
            order.AddFirst(path);
            while (order.Count > max)
            {
                cells.Remove(order.Last.Value);   // a load still in flight keeps going for whoever awaits it
                order.RemoveLast();
            }
            return t;
        }

        async Task PinQuietly(string path, string built)
        {
            try { await Load(path, built, false); } catch { /* pinning is best effort */ }
        }

        async Task<T> LoadCell<T>(string path, string built, Func<byte[], T> parse)
        {
            var bytes = await Load(path, built, false);
            await ParseBudget.Take(bytes.Length * 4L);   // inflated and decoded in a frame with room for it (~4× the packed size)
            return parse(bytes);
        }

        /// <summary>
        /// The decoded layer of every cell under the box, or null when the bundle cannot answer the whole box: off, the layer not
        /// baked, a cell absent from the manifest or a cell / dictionary that failed (logged once per cell while it is kept).
        /// A present cell without the layer has none of its objects (it is left out of the list).
        /// </summary>
        async Task<List<GtndLayer>> Layers(string group, string[] layerNames, string crs, double minE, double minN, double maxE, double maxN)
        {
            var m = await GetManifest();
            if (m == null || !m.Groups.TryGetValue(group, out var g)) return null;
            foreach (var l in layerNames) if (!g.layers.Contains(l)) return null;
            long i0 = (long)Math.Floor(minE / CellSize), i1 = (long)Math.Floor(maxE / CellSize);
            long j0 = (long)Math.Floor(minN / CellSize), j1 = (long)Math.Floor(maxN / CellSize);
            if ((i1 - i0 + 1) * (j1 - j0 + 1) > MaxCellsPerAsk) return null;
            var keys = new List<string>();
            for (long i = i0; i <= i1; i++)
                for (long j = j0; j <= j1; j++)
                {
                    string key = CellKey(i, j);
                    if (!m.Covered.Contains(key)) return null;
                    if (g.cells.Contains(key)) keys.Add(group + "/" + key + ".gtnd");
                }
            var tasks = new List<Task<GtndCell>>(keys.Count);
            foreach (var k in keys) tasks.Add(Cell(k, m.Built));
            var result = new List<GtndLayer>();
            for (int c = 0; c < keys.Count; c++)
            {
                try
                {
                    var cell = await tasks[c];
                    foreach (var name in layerNames)
                    {
                        if (!cell.Has(name)) continue;
                        var dictName = cell.GdictOf(name);
                        var dict = dictName != null ? await Dict(dictName, m.Built) : null;
                        var layer = cell.Decode(name, dict);
                        if (layer.Crs != crs) throw new InvalidDataException($"layer {name} in EPSG:{layer.Crs}, expected {crs}");
                        result.Add(layer);
                    }
                }
                catch (Exception e)
                {
                    if (state.Failed.Add(keys[c])) RallyLog.Info($"bundle: {keys[c]} unusable ({e.Message}); asking the live service there");
                    return null;
                }
            }
            return result;
        }

        /// <summary>
        /// The coarse terrain of cell (i, j) (<see cref="DemGroup"/>): its heights; <see cref="GtdmCell.Sea"/> for a covered cell
        /// without a terrain file and without map data (open sea: bake_terrain.py writes no file for a cell that is 0 everywhere);
        /// null when the bundle cannot answer: off, no terrain baked, the cell outside the bundle (abroad), a cell with map data
        /// but no terrain file, or its file failed (logged once while it is kept). Null means "ask Kartverket".
        /// A cell with roads, OSM features or NVDB objects is land, so a missing terrain file there means "not baked (yet)", not sea:
        /// on 2026-12-08 a manifest with 4 terrain cells (a partial bake) turned every other covered cell into sea at 0 m, and the
        /// world under the 1 m tiles rendered as a white sheet under the water and fog. Where such a cell really is all sea, the
        /// WCS answers nodata, 0, as well.
        /// </summary>
        public async Task<GtdmCell> DemCell(long i, long j)
        {
            var m = await GetManifest();
            if (m == null || !m.Groups.TryGetValue(DemGroup, out var g)) return null;
            string key = CellKey(i, j);
            if (!g.cells.Contains(key))
            {
                if (!m.Covered.Contains(key)) return null;
                if (m.DemComplete) return GtdmCell.Sea;
                foreach (var other in m.Groups)
                    if (other.Key != DemGroup && other.Value.cells.Contains(key)) return null;
                return GtdmCell.Sea;
            }
            string path = DemGroup + "/" + key + ".gtdm";
            try { return await Cached(state.DemCells, state.DemOrder, MaxDemCells, path, m.Built, b => new GtdmCell(b)); }
            catch (Exception e)
            {
                if (state.Failed.Add(path)) RallyLog.Info($"bundle: {path} unusable ({e.Message}); asking Kartverket there");
                state.DemCells.Remove(path); state.DemOrder.Remove(path);   // asked again next time (a dropped connection)
                return null;
            }
        }

        public static string CellKey(long i, long j) => i.ToString(CultureInfo.InvariantCulture) + "_" + j.ToString(CultureInfo.InvariantCulture);

        // ---- answers ----------------------------------------------------------------------------------------------------------

        /// <summary>
        /// NVDB <c>vegobjekter/&lt;type&gt;?kartutsnitt=…</c>: the objects of the type whose bounding box meets the bounds, each once,
        /// by id, as Json.ParseObject gives the live answer's <c>objekter</c> (bake/README.md); null: ask NVDB.
        /// </summary>
        public async Task<List<Dictionary<string, object>>> NvdbObjects(int type, Bounds25833 b)
        {
            var layers = await Layers("nvdb", new[] { "nvdb" + type.ToString(CultureInfo.InvariantCulture) }, "25833", b.MinE, b.MinN, b.MaxE, b.MaxN);
            if (layers == null) return null;
            var found = new SortedDictionary<long, (GtndLayer layer, int k)>();
            foreach (var l in layers)
                for (int k = 0; k < l.Count; k++)
                    if (l.Meets(k, b.MinE, b.MinN, b.MaxE, b.MaxN) && !found.ContainsKey(l.Ids[k])) found[l.Ids[k]] = (l, k);
            var list = new List<Dictionary<string, object>>(found.Count);
            foreach (var f in found.Values) list.Add(NvdbObject(f.layer, f.k));
            return list;
        }

        /// <summary>
        /// Every object of an NVDB layer of the bundle's Norway-wide file (global/global.gtnd: tourist routes 777, ferry connections
        /// 770, place names 343) as the API gives it; null when the bundle, the file or the layer is not there.
        /// </summary>
        public async Task<List<Dictionary<string, object>>> GlobalNvdbObjects(int type)
        {
            var m = await GetManifest();
            if (m == null || !m.Global) return null;
            string name = "nvdb" + type.ToString(CultureInfo.InvariantCulture);
            try
            {
                var cell = await Cell("global/global.gtnd", m.Built);
                if (!cell.Has(name)) return null;
                var dictName = cell.GdictOf(name);
                var layer = cell.Decode(name, dictName != null ? await Dict(dictName, m.Built) : null);
                var list = new List<Dictionary<string, object>>(layer.Count);
                for (int k = 0; k < layer.Count; k++) list.Add(NvdbObject(layer, k));
                return list;
            }
            catch (Exception e) { RallyLog.Info($"bundle: {name} of the global file unavailable ({e.Message})"); return null; }
        }

        /// <summary>The Overpass <c>elements</c> of <see cref="OverpassQuery.Build"/> for the box (layers osmb, osml, osmw, osmp), with a count per layer; null elements: ask Overpass.</summary>
        public Task<(List<object> elements, string counts)> OverpassFeatures(LatLonBounds b) => Overpass("osm", FeatureLayers, b, false);

        /// <summary>The <see cref="OverpassQuery.BuildRoads"/> elements for the box as OverpassSource caches them (type, id, tags, geometry); null: ask Overpass.</summary>
        public Task<(List<object> elements, string counts)> OverpassRoads(LatLonBounds b) => Overpass("roads", RoadLayers, b, true);

        async Task<(List<object>, string)> Overpass(string group, string[] layerNames, LatLonBounds b, bool slim)
        {
            var env = b.ToUtmEnvelope();
            var layers = await Layers(group, layerNames, "4326", env.MinE - LatLonMarginM, env.MinN - LatLonMarginM, env.MaxE + LatLonMarginM, env.MaxN + LatLonMarginM);
            if (layers == null) return (null, null);
            // Overpass lists ways before relations, each by id (OverpassSource.MaxBuildings keeps the first 6 000 houses of that order).
            var found = new SortedDictionary<(bool relation, long id), (GtndLayer layer, int k)>();
            var counts = new Dictionary<string, int>();
            foreach (var l in layers)
                for (int k = 0; k < l.Count; k++)
                {
                    if (!l.Meets(k, b.MinLon, b.MinLat, b.MaxLon, b.MaxLat)) continue;
                    var key = (l.GTypes[k] == GtndLayer.Relation, l.Ids[k]);
                    if (found.ContainsKey(key)) continue;
                    found[key] = (l, k);
                    counts[l.Name] = counts.TryGetValue(l.Name, out var n) ? n + 1 : 1;
                }
            var list = new List<object>(found.Count);
            foreach (var f in found.Values) list.Add(OsmElement(f.layer, f.k, slim));
            var sb = new StringBuilder();
            foreach (var name in layerNames) sb.Append(sb.Length > 0 ? " " : "").Append(name).Append(' ').Append(counts.TryGetValue(name, out var c) ? c : 0);
            return (list, sb.ToString());
        }

        /// <summary>One NVDB object as the API gives it: id, geometri.wkt, egenskaper, lokasjon (extra.lokasjon, else from "_side" / "_dir" / "_tg" / "_al"), relasjoner.</summary>
        public static Dictionary<string, object> NvdbObject(GtndLayer l, int k)
        {
            var o = new Dictionary<string, object>
            {
                { "id", (double)l.Ids[k] },
                { "geometri", new Dictionary<string, object> { { "wkt", WktOf(l, k) } } },
            };
            var props = new List<object>();
            string side = null, dir = null, group = null, split = null;
            for (int c = 0; c < l.Props.Length; c++)
            {
                var v = l.Attrs[c][k];
                if (v == null) continue;
                string key = l.Props[c];
                switch (key)
                {
                    case "_side": side = v as string; continue;
                    case "_dir": dir = v as string; continue;
                    case "_tg": group = v as string; continue;
                    case "_al": split = v as string; continue;
                }
                if (key.StartsWith("_", StringComparison.Ordinal) || !double.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)) continue;
                props.Add(new Dictionary<string, object> { { "id", id }, { "verdi", v } });
            }
            o["egenskaper"] = props;
            var extra = l.Extra[k] != null ? Json.Parse(l.Extra[k]) as Dictionary<string, object> : null;
            var lokasjon = extra?.Obj("lokasjon");
            if (lokasjon == null && (side != null || dir != null || group != null || split != null))
            {
                lokasjon = new Dictionary<string, object>();
                if (side != null || dir != null)
                {
                    var st = new Dictionary<string, object>();
                    if (side != null) st["sideposisjon"] = side;
                    if (dir != null) st["retning"] = dir;
                    lokasjon["stedfestinger"] = new List<object> { st };
                }
                if (group != null || split != null)
                {
                    var strekning = new Dictionary<string, object>();
                    if (group != null) strekning["trafikantgruppe"] = group;
                    if (split != null) strekning["adskilte_løp"] = split;
                    lokasjon["vegsystemreferanser"] = new List<object> { new Dictionary<string, object> { { "strekning", strekning } } };
                }
            }
            if (lokasjon != null) o["lokasjon"] = lokasjon;
            var rels = l.Rels[k];
            if (rels != null)
            {
                var r = new Dictionary<string, object>();
                foreach (var (s, type, ids) in rels)
                {
                    string name = s == 0 ? "foreldre" : "barn";
                    if (!(r.Get(name) is List<object> list)) r[name] = list = new List<object>();
                    var objs = new List<object>(ids.Length);
                    foreach (var id in ids) objs.Add((double)id);
                    list.Add(new Dictionary<string, object> { { "type", new Dictionary<string, object> { { "id", (double)type } } }, { "vegobjekter", objs } });
                }
                o["relasjoner"] = r;
            }
            return o;
        }

        /// <summary>The object's WKT as NVDB writes it (srid 5973: POINT Z, LINESTRING Z, MULTILINESTRING Z, POLYGON Z, MULTIPOLYGON Z).</summary>
        public static string WktOf(GtndLayer l, int k)
        {
            var sb = new StringBuilder();
            int p0 = l.PartStart[k], p1 = l.PartStart[k + 1];
            bool hasZ = l.Z != null && p1 > p0 && l.PointStart[p0 + 1] > l.PointStart[p0] && !double.IsNaN(l.Z[l.PointStart[p0]]);
            string z = hasZ ? " Z" : "";
            switch (l.GTypes[k])
            {
                case GtndLayer.Point:
                    sb.Append("POINT").Append(z).Append(" (");
                    if (p1 > p0 && l.PointStart[p0 + 1] > l.PointStart[p0]) Coord(sb, l, l.PointStart[p0]);
                    return sb.Append(')').ToString();
                case GtndLayer.LineString:
                    sb.Append("LINESTRING").Append(z).Append(' ');
                    if (p1 > p0) Part(sb, l, p0); else sb.Append("()");
                    return sb.ToString();
                case GtndLayer.MultiLineString:
                case GtndLayer.Polygon:
                    sb.Append(l.GTypes[k] == GtndLayer.Polygon ? "POLYGON" : "MULTILINESTRING").Append(z).Append(" (");
                    for (int p = p0; p < p1; p++) { if (p > p0) sb.Append(", "); Part(sb, l, p); }
                    return sb.Append(')').ToString();
                default:   // MULTIPOLYGON (and a relation): a polygon starts at each outer ring
                    sb.Append("MULTIPOLYGON").Append(z).Append(" (");
                    for (int p = p0; p < p1; p++)
                    {
                        bool starts = p == p0 || l.Roles[p] == 0;
                        if (starts) sb.Append(p > p0 ? "), (" : "(");
                        else sb.Append(", ");
                        Part(sb, l, p);
                    }
                    if (p1 > p0) sb.Append(')');
                    return sb.Append(')').ToString();
            }
        }

        static void Part(StringBuilder sb, GtndLayer l, int p)
        {
            sb.Append('(');
            for (int i = l.PointStart[p]; i < l.PointStart[p + 1]; i++) { if (i > l.PointStart[p]) sb.Append(", "); Coord(sb, l, i); }
            sb.Append(')');
        }

        static void Coord(StringBuilder sb, GtndLayer l, int i)
        {
            sb.Append(l.X[i].ToString("R", CultureInfo.InvariantCulture)).Append(' ').Append(l.Y[i].ToString("R", CultureInfo.InvariantCulture));
            if (l.Z != null && !double.IsNaN(l.Z[i])) sb.Append(' ').Append(l.Z[i].ToString("R", CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// One Overpass element (<c>out geom</c>): a way with bounds, geometry and tags, or a relation with its member ways (role outer /
        /// inner, ref 0). <paramref name="slim"/>: the road cache's shape, type, id, tags and geometry only.
        /// </summary>
        public static Dictionary<string, object> OsmElement(GtndLayer l, int k, bool slim)
        {
            var tags = new Dictionary<string, object>();
            for (int c = 0; c < l.Props.Length; c++) { var v = l.Attrs[c][k]; if (v != null) tags[l.Props[c]] = v; }
            int p0 = l.PartStart[k], p1 = l.PartStart[k + 1];
            bool relation = l.GTypes[k] == GtndLayer.Relation;
            var el = new Dictionary<string, object> { { "type", relation ? "relation" : "way" }, { "id", (double)l.Ids[k] } };
            if (slim)
            {
                el["tags"] = tags;
                el["geometry"] = p1 > p0 ? Geometry(l, p0) : new List<object>();
                return el;
            }
            el["bounds"] = new Dictionary<string, object> { { "minlat", l.MinY[k] }, { "minlon", l.MinX[k] }, { "maxlat", l.MaxY[k] }, { "maxlon", l.MaxX[k] } };
            if (relation)
            {
                var members = new List<object>(p1 - p0);
                for (int p = p0; p < p1; p++)
                    members.Add(new Dictionary<string, object> { { "type", "way" }, { "ref", 0.0 }, { "role", l.Roles[p] == 0 ? "outer" : "inner" }, { "geometry", Geometry(l, p) } });
                el["tags"] = tags;
                el["members"] = members;
            }
            else
            {
                el["geometry"] = p1 > p0 ? Geometry(l, p0) : new List<object>();
                el["tags"] = tags;
            }
            return el;
        }

        static List<object> Geometry(GtndLayer l, int p)
        {
            var g = new List<object>(l.PointStart[p + 1] - l.PointStart[p]);
            for (int i = l.PointStart[p]; i < l.PointStart[p + 1]; i++) g.Add(new Dictionary<string, object> { { "lat", l.Y[i] }, { "lon", l.X[i] } });
            return g;
        }

        // ---- logging ----------------------------------------------------------------------------------------------------------

        /// <summary>The NVDB types one fetch (a tile's signs, lights …) got from the bundle, logged as one line.</summary>
        public sealed class Tally
        {
            readonly List<string> parts = new List<string>();
            public void Add(int type, int count) { lock (parts) parts.Add($"{type}×{count}"); }
            public void Log(string what, Bounds25833 b)
            {
                lock (parts)
                    if (parts.Count > 0) RallyLog.Info($"bundle: {what} {string.Join(" ", parts)} for {Where(b)}");
            }
        }

        /// <summary>A box in the log: its south-west corner and size in EPSG:25833 metres.</summary>
        public static string Where(Bounds25833 b)
            => FormattableString.Invariant($"{b.MinE:0},{b.MinN:0} +{b.Width:0} m");
    }
}

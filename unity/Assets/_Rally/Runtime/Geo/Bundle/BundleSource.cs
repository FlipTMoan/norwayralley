using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Rally.Core;
using GDict = System.Func<string, System.Collections.Generic.IReadOnlyList<object>>;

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
    public sealed partial class BundleSource
    {
        public const int CellSize = 8192, Format = GtndCell.Version;   // the manifest names the cells' format
        public const int TimeoutMs = 20000, ManifestTimeoutMs = 10000;
        /// <summary>Decoded cells kept: a tile's neighbourhood (a road region is 6 km, a cell 8 km) touches at most 4–9.</summary>
        public const int MaxCells = 24;
        /// <summary>Decoded cells kept: <see cref="MaxCells"/>, fewer under the phone memory budget (GameController.PhoneBudget.cs).</summary>
        public static int CellsKept = MaxCells;
        /// <summary>
        /// Decoded terrain cells kept (<see cref="DemCell"/>, 0.6 MB each): the coarse ring (up to 7 km around the car) and the road
        /// ground's 5 × 5 tiles touch 3 × 3 cells, and a tile near a cell edge reads its neighbour for the slope.
        /// </summary>
        public const int MaxDemCells = 12;
        /// <summary>The manifest group of the coarse terrain (bake/bake_terrain.py, data/dem/&lt;i&gt;_&lt;j&gt;.gtdm).</summary>
        public const string DemGroup = "dem";
        /// <summary>
        /// The manifest group of the far terrain (bake/bake_terrain.py --far, data/far/&lt;I&gt;_&lt;J&gt;.gtdm): 64 km tiles of 401² heights
        /// 163.84 m apart, I = ⌊i / 8⌋ of the cells (<see cref="FarHeights"/>). Its keys are tiles, not cells.
        /// </summary>
        public const string FarGroup = "far";
        /// <summary>The glaciers on the far tiles' grid (bake/bake_farice.py, data/farice/&lt;I&gt;_&lt;J&gt;.gtdm, <see cref="FarIce"/>); keys are tiles.</summary>
        public const string FarIceGroup = "farice";
        /// <summary>The lakes on the far tiles' grid (bake/bake_farwater.py, data/farwater/&lt;I&gt;_&lt;J&gt;.gtdm); keys are tiles.</summary>
        public const string FarWaterGroup = "farwater";
        /// <summary>
        /// The manifest group of the fine ground (bake/bake_fine.py, data/fine/&lt;I&gt;_&lt;J&gt;.gtfn, <see cref="Geo.FineBlock"/>): Kartverket's 1 m
        /// model near the roads, coarser away from them, in blocks of 2048 m; keys are blocks. Only where it was baked (towns, airports, tourist routes).
        /// </summary>
        public const string FineGroup = "fine";
        /// <summary>Fine blocks kept, packed (~50 KB each): the 1 m tiles near the car touch at most 2 × 2, a route's a few more.</summary>
        public const int MaxFineBlocks = 8;
        /// <summary>
        /// The manifest group of the forest (bake/bake_cover.py, data/cover/&lt;i&gt;_&lt;j&gt;.gtcv, <see cref="CoverCell"/>): NIBIO's SR16 species and
        /// crown cover. "complete": every land cell was baked, a covered cell without a file has no forest.
        /// </summary>
        public const string CoverGroup = "cover";
        /// <summary>Forest cells kept, packed (~10 KB each).</summary>
        public const int MaxCoverCells = 9;
        /// <summary>Read <see cref="FarWaterGroup"/> into <see cref="FarIce"/> (negative = water): off until the data bundle holds it.</summary>
        public static bool FarWaterOn = false;
        /// <summary>
        /// The official wildlife areas (bake/bake_wildlife.py, data/wildlife/areas.gtwa, <see cref="WildlifeAreas"/>): one Norway-wide
        /// file, its key "areas" is not a cell.
        /// </summary>
        public const string WildlifeGroup = "wildlife";
        public const int FarCellsPerTile = 8, FarSamples = 401;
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
        /// <summary>
        /// Feature layers read only where the manifest lists them, like <see cref="RoadExtraLayers"/>: <c>osms</c> (sports areas, World/Sports,
        /// 2026-12-17). A bundle baked before it has no <c>osms</c>, and asking for it would send every feature request to Overpass.
        /// </summary>
        public static readonly string[] FeatureExtraLayers = { "osms" };
        public static readonly string[] RoadLayers = { "roads" };
        /// <summary>
        /// Road layers read only where the manifest lists them: <c>roadx</c> (2026-12-11, tasks/road_types_20261211.md) holds the pedestrian
        /// streets, busways, tram lines and car parks, kept out of <c>roads</c> so a published older build never sees them. A bundle baked
        /// before it has no <c>roadx</c>, and asking for a layer the manifest lacks would send every road request to Overpass.
        /// </summary>
        public static readonly string[] RoadExtraLayers = { "roadx" };
        /// <summary>
        /// The OSM sights (bake/bake_poi.py, 2026-12-14, tasks/plan_20261214_osm_features.md): group <c>poi</c>, layer <c>osmf</c>, cells of
        /// their own so the osm cells and their cached copies stay as they are. A bundle without the group answers null (no sights).
        /// </summary>
        public const string PoiGroup = "poi";
        /// <summary>
        /// Tree canopy measured from Kartverket's surface model (bake/bake_canopy.py, 2026-12-17 test): group <c>canopy</c>, one
        /// <c>.gtch</c> per 8 km cell, 512 × 512 cells of 16 m (cover %, height in 0.25 m; 255 = not measured). Off, or a bundle without
        /// the group: the forest as before (SR16 and OSM only).
        /// </summary>
        public static bool MeasuredCanopy = true;
        public const string CanopyGroup = "canopy";
        /// <summary>
        /// Building heights and roofs measured from Kartverket's surface model (bake/bake_building_heights.py, 2026-12-17 test,
        /// tasks/plan_20261217_building_heights.md): layer <c>osmh</c> of the osm cells, read only where the manifest lists it, put on each
        /// building's tags as <see cref="MeasuredTag"/> (World/MeasuredRoof reads it). Off, or a bundle without the layer: the houses as before.
        /// </summary>
        public static bool MeasuredBuildings = true;
        public const string MeasuredLayer = "osmh", MeasuredTag = "rally:dom";
        /// <summary>
        /// Official building types (Kartverket Matrikkelen – Bygningspunkt, bake/bake_building_types.py, tasks/plan_20261219_buildings.md):
        /// layer <c>osmt</c> of the osm cells, read only where the manifest lists it, put on each building's tags as <see cref="TypeTag"/>
        /// "t g u f" (World/BuildingType reads it). A bundle without the layer: the houses as before.
        /// </summary>
        public const string TypeLayer = "osmt", TypeTag = "rally:bt";
        public static readonly string[] PoiLayers = { "osmf" };
        /// <summary>
        /// Petrol stations, EV chargers and shops (bake/bake_shops.py, 2026-12-21, tasks/plan_20261221_shops_fuel.md): group <c>shop</c>, layer
        /// <c>shop</c>, cells of their own as <see cref="PoiGroup"/>. A bundle without the group answers null (no stations, no shop signs).
        /// </summary>
        public const string ShopGroup = "shop";
        public static readonly string[] ShopLayers = { "shop" };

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
            /// <summary>The same for the forest (<see cref="CoverGroup"/>): a covered cell without a file has none.</summary>
            public bool CoverComplete;
            public readonly Dictionary<string, (HashSet<string> layers, HashSet<string> cells)> Groups = new Dictionary<string, (HashSet<string>, HashSet<string>)>();
            /// <summary>Cells in any group: covered by the bundle. A group without such a cell has nothing there (a mountain cell with
            /// lakes but no roads) and answers empty for it, instead of sending the whole ask to the live service.</summary>
            public readonly HashSet<string> Covered = new HashSet<string>();
            /// <summary>Dictionary name → its binary table (manifest "dicts", dict/&lt;table&gt;.gtsd, 2026-12-17); empty: dict/&lt;name&gt;.json each.</summary>
            public readonly Dictionary<string, string> DictTables = new Dictionary<string, string>();
            /// <summary>Read from manifest.bin (for the log line).</summary>
            public bool Binary;
        }

        /// <summary>What every view of one bundle shares: the manifest, the dictionaries and the decoded cells.</summary>
        sealed class State
        {
            public string Url, Dir;
            /// <summary>The files on their way, asked for again when the connection fails them.</summary>
            public readonly FileAsks Asks = new FileAsks();
            public Task<Manifest> ManifestTask;
            /// <summary>The manifest failed for the connection's sake: the next who needs it asks again.</summary>
            public bool ManifestLost;
            public readonly HashSet<string> Failed = new HashSet<string>();
            public readonly Dictionary<string, Task<GDict>> Dicts = new Dictionary<string, Task<GDict>>();
            public readonly Dictionary<string, Task<GtsdTable>> Tables = new Dictionary<string, Task<GtsdTable>>();
            public readonly Dictionary<string, Task<GtndCell>> Cells = new Dictionary<string, Task<GtndCell>>();
            public readonly LinkedList<string> Order = new LinkedList<string>();
            public readonly Dictionary<string, Task<GtdmCell>> DemCells = new Dictionary<string, Task<GtdmCell>>();
            public readonly LinkedList<string> DemOrder = new LinkedList<string>();
            public readonly Dictionary<string, Task<FineBlock>> FineBlocks = new Dictionary<string, Task<FineBlock>>();
            public readonly LinkedList<string> FineOrder = new LinkedList<string>();
            public readonly Dictionary<string, Task<CoverCell>> CoverCells = new Dictionary<string, Task<CoverCell>>();
            public readonly LinkedList<string> CoverOrder = new LinkedList<string>();
            public readonly Dictionary<string, Task<byte[]>> CanopyCells = new Dictionary<string, Task<byte[]>>();
            public readonly LinkedList<string> CanopyOrder = new LinkedList<string>();
        }

        /// <summary>The files on their way (the debug text, the HUD, RETRY).</summary>
        public FileAsks Asks => state.Asks;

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

        Task<Manifest> GetManifest()
        {
            if (state.ManifestLost) { state.ManifestLost = false; state.ManifestTask = null; }
            return state.ManifestTask ??= LoadManifest();
        }

        /// <summary>The manifest is asked for again this long (s); then the start goes on without the bundle until somebody asks again.</summary>
        const double ManifestGiveUp = 10;

        async Task<Manifest> LoadManifest()
        {
            string where = state.Dir ?? state.Url;
            try
            {
                var m = await LoadManifestBin(where);
                if (m == null)
                {
                    byte[] bytes = state.Dir != null ? File.ReadAllBytes(Path.Combine(state.Dir, "manifest.json"))
                        : await state.Asks.Load("manifest.json", state.Url + "manifest.json", ManifestTimeoutMs, ManifestGiveUp);
                    m = ParseManifest(Json.ParseObject(Encoding.UTF8.GetString(bytes)));
                }
                var sb = new StringBuilder();
                foreach (var g in m.Groups) sb.Append(sb.Length > 0 ? ", " : "").Append(g.Key).Append(' ').Append(g.Value.cells.Count).Append(" cells (").Append(string.Join(" ", g.Value.layers)).Append(')');
                RallyLog.Info($"bundle: {where} built {m.Built}{(m.Binary ? " (manifest.bin, " + m.DictTables.Count + " dictionaries in tables)" : "")}: {sb}");
                return m;
            }
            catch (Exception e)
            {
                state.ManifestLost = FileAsks.Again(e);
                RallyLog.Warn($"bundle: off (manifest at {where}: {e.Message}); NVDB and Overpass are asked live{(state.ManifestLost ? " until it answers" : "")}");
                return null;
            }
        }

        /// <summary>
        /// manifest.bin (<see cref="ManifestBin"/>, 2026-12-17): the manifest without its 280 KB of JSON. Null when the bundle has none
        /// (baked before it: one 404, then manifest.json) or it does not decode (logged).
        /// </summary>
        async Task<Manifest> LoadManifestBin(string where)
        {
            byte[] bytes;
            try
            {
                if (state.Dir != null)
                {
                    string p = Path.Combine(state.Dir, "manifest.bin");
                    if (!File.Exists(p)) return null;
                    bytes = File.ReadAllBytes(p);
                }
                else bytes = await state.Asks.Load("manifest.bin", state.Url + "manifest.bin", ManifestTimeoutMs, ManifestGiveUp);
            }
            catch (Exception e) { RallyLog.Info($"bundle: no manifest.bin at {where} ({e.Message}); reading manifest.json"); return null; }
            try { var m = ParseManifest(ManifestBin.Decode(bytes)); m.Binary = true; return m; }
            catch (Exception e) { RallyLog.Info($"bundle: manifest.bin at {where} unusable ({e.Message}); reading manifest.json"); return null; }
        }

        static Manifest ParseManifest(Dictionary<string, object> o)
        {
            if ((int)o.Num("format", -1) != Format) throw new InvalidDataException($"format {o.Get("format")}, expected {Format}");
            if ((int)o.Num("cell", -1) != CellSize) throw new InvalidDataException($"cell {o.Get("cell")}, expected {CellSize}");
            var m = new Manifest { Built = o.Get("built")?.ToString() ?? "", Global = o.Get("global") is bool g0 && g0 };
            if (o.Obj("stamps") is Dictionary<string, object> st) foreach (var kv in st) if (kv.Value is string sv) m.Stamps[kv.Key] = sv;
            foreach (var c in o.Arr("covered") ?? new List<object>()) if (c is string cs) m.Covered.Add(cs);   // land and sea within 12 km of Norway (bake_global.py)
            if (o.Obj("dicts") is Dictionary<string, object> dt && (int)dt.Num("version", -1) == GtsdTable.Version && dt.Obj("tables") is Dictionary<string, object> tables)
                foreach (var t in tables)
                    foreach (var n in t.Value as List<object> ?? new List<object>()) if (n is string ns) m.DictTables[ns] = t.Key;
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
                    if (kv.Key == CoverGroup && g.Get("complete") is bool all && all) m.CoverComplete = true;
                    if (kv.Key != FarGroup && kv.Key != FarIceGroup && kv.Key != FarWaterGroup && kv.Key != FineGroup && kv.Key != WildlifeGroup) m.Covered.UnionWith(cells);   // far keys name 64 km tiles, fine keys 2 km blocks, wildlife a file: not cells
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
            Func<Task<byte[]>> get = () => state.Asks.Load(path, url, TimeoutMs);
            return cache != null ? cache.Fetch(url, get, "bundle", isText) : get();
        }

        /// <summary>
        /// The version sweep's rule for this bundle (Geo/Cache/CacheVersions): true for a cached copy of one of its files whose
        /// <c>?v=</c> is not the loaded manifest's stamp for that folder (its build time for a folder without a stamp), so a
        /// re-bake of one folder removes only that folder's old copies. Null when there is no manifest (bundle off, served from a
        /// directory, or a format this build cannot read): then nothing is judged stale.
        /// </summary>
        public async Task<Func<string, bool>> StaleRule()
        {
            if (state.Url == null) return null;
            var m = await GetManifest();
            if (m == null) return null;
            string url = state.Url;
            return key => IsStale(key, url, m.Stamps, m.Built);
        }

        /// <summary>Is <paramref name="key"/> a copy of a file under <paramref name="baseUrl"/> from another build of its folder?</summary>
        public static bool IsStale(string key, string baseUrl, IReadOnlyDictionary<string, string> stamps, string built)
        {
            if (key == null || !key.StartsWith(baseUrl, StringComparison.Ordinal)) return false;   // another bundle, or not a bundle file
            int q = key.IndexOf("?v=", baseUrl.Length, StringComparison.Ordinal);
            if (q < 0) return false;                                                              // not written by Load: leave it
            string path = key.Substring(baseUrl.Length, q - baseUrl.Length);
            int slash = path.IndexOf('/');
            string folder = slash > 0 ? path.Substring(0, slash) : "";
            string v = Uri.UnescapeDataString(key.Substring(q + 3));
            string current = folder.Length > 0 && stamps.TryGetValue(folder, out var st) ? st : built;
            return v != current;
        }

        Task<GDict> Dict(string name, string built)
        {
            if (!state.Dicts.TryGetValue(name, out var t)) state.Dicts[name] = t = LoadDict(name, built);
            else return t;
            _ = NotKeptIfFailed(state.Dicts, null, name, t);
            return t;
        }

        /// <summary>A failed answer is not kept: whoever asks next asks the server again, not the failure.</summary>
        static async Task NotKeptIfFailed<T>(Dictionary<string, Task<T>> kept, LinkedList<string> order, string path, Task<T> t)
        {
            try { await t; }
            catch { if (kept.TryGetValue(path, out var now) && now == t) { kept.Remove(path); order?.Remove(path); } }
        }

        /// <summary>A global dictionary: from its group's binary table when the manifest lists one (one request for all of them), else dict/&lt;name&gt;.json.</summary>
        async Task<GDict> LoadDict(string name, string built)
        {
            var m = state.ManifestTask != null ? await state.ManifestTask : null;
            if (m != null && m.DictTables.TryGetValue(name, out var table))
            {
                if (!state.Tables.TryGetValue(table, out var tt)) { state.Tables[table] = tt = LoadTable(table, built); _ = NotKeptIfFailed(state.Tables, null, table, tt); }
                return (await tt).Dict(name) ?? throw new InvalidDataException($"dictionary {name} not in dict/{table}.gtsd");
            }
            var bytes = await Load("dict/" + name + ".json", built, true);
            long t0 = FrameProbe.Start(); var d = Json.ParseObject(Encoding.UTF8.GetString(bytes)); FrameProbe.Stop("bundle.open", t0);
            return key => d.Arr(key);
        }

        async Task<GtsdTable> LoadTable(string table, string built)
        {
            var bytes = await Load("dict/" + table + ".gtsd", built, false);
            await ParseBudget.Take(bytes.Length * 4L);
            long t0 = FrameProbe.Start(); var table1 = new GtsdTable(bytes); FrameProbe.Stop("bundle.open", t0);
            return table1;
        }

        Task<GtndCell> Cell(string path, string built) => Cached(state.Cells, state.Order, CellsKept, path, built, b => new GtndCell(b));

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
            _ = NotKeptIfFailed(cells, order, path, t);
            return t;
        }

        async Task PinQuietly(string path, string built)
        {
            try { await Load(path, built, false); } catch { /* pinning is best effort */ }
        }

        async Task<T> LoadCell<T>(string path, string built, Func<byte[], T> parse)
        {
            var bytes = await Load(path, built, false);
            if (!Unpacker.On || (typeof(T) != typeof(GtdmCell) && typeof(T) != typeof(FineBlock))) await ParseBudget.Take(bytes.Length * 4L);   // inflated and decoded in a frame with room for it (~4× the packed size)
            long t0 = FrameProbe.Start(); var cell = parse(bytes); FrameProbe.Stop("bundle.open", t0);
            return cell;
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
                    // Every layer's dictionary asked at once, before any is awaited: asked one after the other (the second only once
                    // the first layer was decoded), the roads' second dictionary (roadx) queued behind the NVDB and feature loads of
                    // the whole start area, and every road region landed 6–9 s late, after the tiles' forest and NVDB data, which were
                    // then applied before the roads and again with them (tasks/road_types_20261211.md, 2026-12-11).
                    var ready = new Task[layerNames.Length];
                    for (int n = 0; n < layerNames.Length; n++) ready[n] = cell.Prepare(layerNames[n]);
                    foreach (var t in ready) await t;
                    var dicts = new Task<GDict>[layerNames.Length];
                    for (int n = 0; n < layerNames.Length; n++)
                        if (cell.Has(layerNames[n]) && cell.GdictOf(layerNames[n]) is string dn) dicts[n] = Dict(dn, m.Built);
                    for (int n = 0; n < layerNames.Length; n++)
                    {
                        var name = layerNames[n];
                        if (!cell.Has(name)) continue;
                        var dict = dicts[n] != null ? await dicts[n] : null;
                        await WorkBudget.SliceBytes();
                        long t0 = FrameProbe.Start();
                        var layer = cell.Decode(name, dict);
                        FrameProbe.Stop("bundle.decode", t0);
                        if (layer.Crs != crs) throw new InvalidDataException($"layer {name} in EPSG:{layer.Crs}, expected {crs}");
                        result.Add(layer);
                    }
                }
                catch (Exception e)
                {
                    if (state.Failed.Add(keys[c])) RallyLog.Warn($"bundle: {keys[c]} unusable ({e.Message}); asking the live service there");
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
            try { return await Cached(state.DemCells, state.DemOrder, MaxDemCells, path, m.Built, b => Unpacker.On ? new GtdmCell(b) : new GtdmCell(b).Decode()); }
            catch (Exception e)
            {
                if (state.Failed.Add(path)) RallyLog.Warn($"bundle: {path} unusable ({e.Message}); asking Kartverket there");
                state.DemCells.Remove(path); state.DemOrder.Remove(path);   // asked again next time (a dropped connection)
                return null;
            }
        }

        /// <summary>
        /// The block of the fine ground (<see cref="FineGroup"/>) that holds the 256 m tile <paramref name="b"/>, and the tile's place in it;
        /// null when the bundle has not baked that tile (or the ask is no such tile, or the file failed: logged once). Null means "ask Kartverket".
        /// </summary>
        public async Task<(FineBlock block, int col, int row)> FineTile(Bounds25833 b)
        {
            var m = await GetManifest();
            if (m == null || !m.Groups.TryGetValue(FineGroup, out var g)) return default;
            long i = (long)Math.Floor(b.MinE / FineBlock.TileM), j = (long)Math.Floor(b.MinN / FineBlock.TileM);
            if (b.MinE != i * FineBlock.TileM || b.MinN != j * FineBlock.TileM || b.Width != FineBlock.TileM) return default;
            long bi = (long)Math.Floor(b.MinE / FineBlock.BlockM), bj = (long)Math.Floor(b.MinN / FineBlock.BlockM);
            string key = CellKey(bi, bj), path = FineGroup + "/" + key + ".gtfn";
            if (!g.cells.Contains(key)) return default;
            try
            {
                var block = await Cached(state.FineBlocks, state.FineOrder, MaxFineBlocks, path, m.Built, x => new FineBlock(x));
                int col = (int)(i - bi * FineBlock.Side), row = (int)(j - bj * FineBlock.Side);
                return block.Has(col, row) ? (block, col, row) : default;
            }
            catch (Exception e)
            {
                if (state.Failed.Add(path)) RallyLog.Warn($"bundle: {path} unusable ({e.Message}); asking Kartverket there");
                state.FineBlocks.Remove(path); state.FineOrder.Remove(path);   // asked again next time (a dropped connection)
                return default;
            }
        }

        /// <summary>
        /// The forest (<see cref="CoverGroup"/>) of a coarse tile's bounds, 128² pixels of 16 m; null when the bundle cannot answer: off, no
        /// forest baked, a cell outside it (abroad), other bounds, or the file failed (logged once). Null means "ask NIBIO".
        /// </summary>
        public async Task<CoverRaster> Cover(Bounds25833 b)
        {
            const int tile = CoverCell.TileM;
            var m = await GetManifest();
            if (m == null || !m.Groups.TryGetValue(CoverGroup, out var g)) return null;
            if (b.Width != tile || b.Height != tile || b.MinE % tile != 0 || b.MinN % tile != 0) return null;
            long i = (long)Math.Floor(b.MinE / CellSize), j = (long)Math.Floor(b.MinN / CellSize);
            string key = CellKey(i, j), path = CoverGroup + "/" + key + ".gtcv";
            var raster = new CoverRaster(CoverCell.TilePixels, CoverCell.TilePixels, b);
            if (!g.cells.Contains(key)) return m.CoverComplete && m.Covered.Contains(key) ? raster : null;
            try
            {
                var cell = await Cached(state.CoverCells, state.CoverOrder, MaxCoverCells, path, m.Built, x => new CoverCell(x));
                await WorkBudget.Slice();
                long t0 = FrameProbe.Start();
                cell.Read((int)((b.MinE - i * CellSize) / tile), (int)((b.MinN - j * CellSize) / tile), raster);
                FrameProbe.Stop("sr16.decode", t0);
                return raster;
            }
            catch (Exception e)
            {
                if (state.Failed.Add(path)) RallyLog.Warn($"bundle: {path} unusable ({e.Message}); asking NIBIO there");
                state.CoverCells.Remove(path); state.CoverOrder.Remove(path);   // asked again next time (a dropped connection)
                return null;
            }
        }

        /// <summary>True once the manifest is loaded and lists far terrain (<see cref="FarGroup"/>); false without a bundle or far tiles.</summary>
        public async Task<bool> HasFar()
        {
            var m = await GetManifest();
            return m != null && m.Groups.ContainsKey(FarGroup);
        }

        /// <summary>
        /// The glacier cover of far tile (I, J) (<see cref="FarIceGroup"/>), 0..1 per sample on the <see cref="FarHeights"/> grid; null
        /// where the tile has no glacier, the bundle has no such group, or the file failed (logged once).
        /// </summary>
        public async Task<float[]> FarIce(long I, long J)
        {
            var ice = await FarCover(FarIceGroup, I, J);
            if (!FarWaterOn) return ice;
            var water = await FarCover(FarWaterGroup, I, J);
            return MergeFarCover(ice, water);
        }

        /// <summary>Glacier and lake cover in one channel (the far texture's G): the glacier share where there is one, else minus the water share.</summary>
        public static float[] MergeFarCover(float[] ice, float[] water)
        {
            if (water == null) return ice;
            var c = ice ?? new float[water.Length];
            for (int k = 0; k < c.Length && k < water.Length; k++) if (c[k] <= 0) c[k] = -water[k];
            return c;
        }

        /// <summary>A far-grid cover group's tile, 0..1 per sample; null where the tile is not listed or the file failed (logged once).</summary>
        async Task<float[]> FarCover(string group, long I, long J)
        {
            var m = await GetManifest();
            string key = CellKey(I, J), path = group + "/" + key + ".gtdm";
            if (m == null || !m.Groups.TryGetValue(group, out var g) || !g.cells.Contains(key)) return null;
            try
            {
                var bytes = await Load(path, m.Built, false);
                await ParseBudget.Take(bytes.Length * 4L);
                var cell = new GtdmCell(bytes);
                if (cell.N != FarSamples) throw new InvalidDataException($"far {group} tile n {cell.N}, expected {FarSamples}");
                var h = cell.Heights;
                for (int k = 0; k < h.Length; k++) h[k] = Math.Min(Math.Max(h[k] / 100f, 0f), 1f);   // percent
                return h;
            }
            catch (Exception e)
            {
                if (state.Failed.Add(path)) RallyLog.Warn($"bundle: {path} unusable ({e.Message}); no far {group} there");
                return null;
            }
        }

        /// <summary>
        /// The bytes of the wildlife areas file (<see cref="WildlifeGroup"/>); null when the bundle is off, its manifest lists no such
        /// group (a bundle baked before 2026-12-11) or the file failed (logged once).
        /// </summary>
        public async Task<byte[]> WildlifeAreas()
        {
            var m = await GetManifest();
            const string path = WildlifeGroup + "/areas.gtwa";
            if (m == null || !m.Groups.TryGetValue(WildlifeGroup, out var g) || !g.cells.Contains("areas")) return null;
            try { return await Load(path, m.Built, false); }
            catch (Exception e)
            {
                if (state.Failed.Add(path)) RallyLog.Warn($"bundle: {path} unusable ({e.Message}); the built-in wildlife areas instead");
                return null;
            }
        }

        /// <summary>
        /// The far terrain tile (I, J) (<see cref="FarGroup"/>): <see cref="FarSamples"/>² heights, row-major from the south-west, sample
        /// (r, c) at E = 65536 I + 163.84 c, N = 65536 J + 163.84 r (edges shared with the neighbours). NaN where the sample's 8 km
        /// cell is not covered by the bundle (abroad: the bake counts it as 0, which would draw a cliff down to the border); a tile
        /// without a file is sea (0) in its covered cells. Null when the bundle has no far terrain or the file failed (logged once).
        /// Not kept decoded here: the caller keeps what it needs (the GeoCache keeps the bytes).
        /// </summary>
        public async Task<float[]> FarHeights(long I, long J)
        {
            var m = await GetManifest();
            if (m == null || !m.Groups.TryGetValue(FarGroup, out var g)) return null;
            const int n = FarSamples, per = (n - 1) / FarCellsPerTile;   // 50 samples per cell
            string key = CellKey(I, J), path = FarGroup + "/" + key + ".gtdm";
            float[] h;
            if (g.cells.Contains(key))
            {
                try
                {
                    var bytes = await Load(path, m.Built, false);
                    await ParseBudget.Take(bytes.Length * 4L);
                    var cell = new GtdmCell(bytes);
                    if (cell.N != n) throw new InvalidDataException($"far tile n {cell.N}, expected {n}");
                    h = cell.Heights;
                }
                catch (Exception e)
                {
                    if (state.Failed.Add(path)) RallyLog.Warn($"bundle: {path} unusable ({e.Message}); no far terrain there");
                    return null;
                }
            }
            else h = new float[n * n];
            // Samples in cells outside the bundle: unknown, not sea. A shared edge sample counts as covered when either side is.
            for (int cj = 0; cj < FarCellsPerTile; cj++)
                for (int ci = 0; ci < FarCellsPerTile; ci++)
                {
                    if (m.Covered.Contains(CellKey(I * FarCellsPerTile + ci, J * FarCellsPerTile + cj))) continue;
                    for (int r = cj * per + 1; r < (cj + 1) * per; r++)
                        for (int c = ci * per + 1; c < (ci + 1) * per; c++) h[r * n + c] = float.NaN;
                }
            return h;
        }

        public static string CellKey(long i, long j) => i.ToString(CultureInfo.InvariantCulture) + "_" + j.ToString(CultureInfo.InvariantCulture);

        // ---- answers ----------------------------------------------------------------------------------------------------------

        /// <summary>
        /// NVDB <c>vegobjekter/&lt;type&gt;?kartutsnitt=…</c>: the objects of the type whose bounding box meets the bounds, each once,
        /// by id, as Json.ParseObject gives the live answer's <c>objekter</c> (bake/README.md); null: ask NVDB.
        /// </summary>
        public async Task<List<Dictionary<string, object>>> NvdbObjects(int type, Bounds25833 b)
        {
            var list = new List<Dictionary<string, object>>();
            return await NvdbEach(type, b, list.Add) >= 0 ? list : null;
        }

        /// <summary>
        /// The objects of <see cref="NvdbObjects"/> handed to <paramref name="use"/> one by one, so an object is garbage as soon as it is parsed
        /// (a town tile's answer as a whole was tens of MB, and the start asks for four tiles' at once); their count, −1: ask NVDB.
        /// </summary>
        public async Task<int> NvdbEach(int type, Bounds25833 b, Action<Dictionary<string, object>> use)
        {
            var layers = await Layers("nvdb", new[] { "nvdb" + type.ToString(CultureInfo.InvariantCulture) }, "25833", b.MinE, b.MinN, b.MaxE, b.MaxN);
            if (layers == null) return -1;
            long t0 = FrameProbe.Start();
            var found = new SortedDictionary<long, (GtndLayer layer, int k)>();
            foreach (var l in layers)
                for (int k = 0; k < l.Count; k++)
                    if (l.Meets(k, b.MinE, b.MinN, b.MaxE, b.MaxN) && !found.ContainsKey(l.Ids[k])) found[l.Ids[k]] = (l, k);
            FrameProbe.Stop("bundle.find", t0);
            int n = 0;
            t0 = FrameProbe.Start();
            foreach (var f in found.Values)
            {
                use(NvdbObject(f.layer, f.k));
                if (++n % 32 != 0) continue;
                FrameProbe.Stop("bundle.nvdb", t0);
                await WorkBudget.SliceBytes();
                t0 = FrameProbe.Start();
            }
            FrameProbe.Stop("bundle.nvdb", t0);
            return n;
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
                await cell.Prepare(name);
                var dictName = cell.GdictOf(name);
                var layer = cell.Decode(name, dictName != null ? await Dict(dictName, m.Built) : null);
                var list = new List<Dictionary<string, object>>(layer.Count);
                for (int k = 0; k < layer.Count; k++) list.Add(NvdbObject(layer, k));
                return list;
            }
            catch (Exception e) { RallyLog.Info($"bundle: {name} of the global file unavailable ({e.Message})"); return null; }
        }

        /// <summary>The Overpass <c>elements</c> of <see cref="OverpassQuery.Build"/> for the box (layers osmb, osml, osmw, osmp), with a count per layer; null elements: ask Overpass.</summary>
        public async Task<(List<object> elements, string counts)> OverpassFeatures(LatLonBounds b)
        {
            var m = await GetManifest();
            var names = new List<string>(FeatureLayers);
            if (m != null && m.Groups.TryGetValue("osm", out var g)) foreach (var x in FeatureExtraLayers) if (g.layers.Contains(x)) names.Add(x);
            var (objects, counts) = await Find("osm", names.ToArray(), b);
            var elements = objects != null ? new List<object>(objects.Count) : null;
            long t0 = FrameProbe.Start();
            for (int i = 0; elements != null && i < objects.Count; i++)
            {
                elements.Add(OsmElement(objects[i].layer, objects[i].k, false));
                if (i % 64 != 63) continue;
                FrameProbe.Stop("bundle.osm", t0);
                await WorkBudget.SliceBytes();
                t0 = FrameProbe.Start();
            }
            FrameProbe.Stop("bundle.osm", t0);
            if (elements != null && MeasuredBuildings) counts += await AddLayerTag(elements, b, MeasuredLayer, MeasuredKeys, MeasuredTag);
            if (elements != null) counts += await AddLayerTag(elements, b, TypeLayer, TypeKeys, TypeTag);
            return (elements, counts);
        }

        /// <summary>What <see cref="FeatureObjects"/> answers: the objects, and per building (way id, −id for a relation) what is measured of it and its type; null objects: ask Overpass.</summary>
        public struct FeatureAnswer { public List<(GtndLayer layer, int k)> Objects; public Dictionary<long, string> Measured, Types; public string Counts; }

        /// <summary>The objects of <see cref="OverpassFeatures"/> as (layer, index), without building their element dictionaries (OverpassSource.ParseFeatures reads them straight into the features).</summary>
        public async Task<FeatureAnswer> FeatureObjects(LatLonBounds b)
        {
            var a = new FeatureAnswer();
            var m = await GetManifest();
            var names = new List<string>(FeatureLayers);
            if (m != null && m.Groups.TryGetValue("osm", out var g)) foreach (var x in FeatureExtraLayers) if (g.layers.Contains(x)) names.Add(x);
            (a.Objects, a.Counts) = await Find("osm", names.ToArray(), b);
            if (a.Objects == null) return a;
            long t0 = FrameProbe.Start();
            var houses = new HashSet<long>();
            GtndLayer last = null; GtndLayer.Column building = null;
            foreach (var (l, k) in a.Objects)
            {
                if (l != last) { last = l; int c = Array.IndexOf(l.Props, "building"); building = c >= 0 ? l.Attrs[c] : null; }
                if (building?[k] != null) houses.Add(l.GTypes[k] == GtndLayer.Relation ? -l.Ids[k] : l.Ids[k]);
            }
            FrameProbe.Stop("bundle.tags", t0);
            if (MeasuredBuildings) { a.Measured = await LayerTags(b, MeasuredLayer, MeasuredKeys, houses); if (a.Measured != null) a.Counts += " " + MeasuredLayer + " " + a.Measured.Count; }
            a.Types = await LayerTags(b, TypeLayer, TypeKeys, houses); if (a.Types != null) a.Counts += " " + TypeLayer + " " + a.Types.Count;
            return a;
        }

        static readonly string[] MeasuredKeys = { "e", "r", "s", "a", "p", "c" }, TypeKeys = { "t", "g", "u", "f" };

        /// <summary>
        /// A per-building layer of the osm cells (<see cref="MeasuredLayer"/>: "e r s a p c", eaves and ridge in 0.25 m, shape, angle
        /// in 2°, pitch, confidence; <see cref="TypeLayer"/>: "t g u f") on every building element it has (way id, −id for a relation),
        /// as the tag <paramref name="tag"/>: the <paramref name="keys"/>' values joined by spaces (an empty text value as "-");
        /// " layer N" for the log, "" without the layer.
        /// </summary>
        async Task<string> AddLayerTag(List<object> elements, LatLonBounds b, string layer, string[] keys, string tag)
        {
            var by = await LayerTags(b, layer, keys, null);
            if (by == null) return "";
            int n = 0;
            foreach (var o in elements)
            {
                if (!(o is Dictionary<string, object> el) || !(el.Get("tags") is Dictionary<string, object> tags) || !tags.ContainsKey("building")) continue;
                long id = (long)Convert.ToDouble(el["id"], CultureInfo.InvariantCulture);
                if (by.TryGetValue(el["type"] as string == "relation" ? -id : id, out var t)) { tags[tag] = t; n++; }
            }
            return " " + layer + " " + n;
        }

        /// <summary>The layer's values per building id (<see cref="AddLayerTag"/>), only of <paramref name="wanted"/> when given; equal texts are one string. Null: no such layer.</summary>
        async Task<Dictionary<long, string>> LayerTags(LatLonBounds b, string layer, string[] keys, HashSet<long> wanted)
        {
            var m = await GetManifest();
            if (m == null || !m.Groups.TryGetValue("osm", out var g) || !g.layers.Contains(layer)) return null;
            var env = b.ToUtmEnvelope();
            var layers = await Layers("osm", new[] { layer }, "4326", env.MinE - LatLonMarginM, env.MinN - LatLonMarginM, env.MaxE + LatLonMarginM, env.MaxN + LatLonMarginM);
            if (layers == null) return null;
            long t0 = FrameProbe.Start();
            var by = new Dictionary<long, string>();
            var one = new Dictionary<string, string>();
            var v = new string[keys.Length];
            foreach (var l in layers)
            {
                var cols = new GtndLayer.Column[keys.Length];
                for (int i = 0; i < keys.Length; i++) { int c = Array.IndexOf(l.Props, keys[i]); cols[i] = c >= 0 ? l.Attrs[c] : null; }
                for (int k = 0; k < l.Count; k++)
                {
                    bool ok = wanted == null || wanted.Contains(l.Ids[k]);
                    for (int i = 0; i < keys.Length && ok; i++)
                    {
                        var x = cols[i]?[k]; ok = x != null;
                        if (ok) v[i] = x is string str ? (str.Length == 0 ? "-" : str) : Convert.ToInt32(x, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
                    }
                    if (!ok) continue;
                    string t = string.Join(" ", v);
                    if (one.TryGetValue(t, out var same)) t = same; else one[t] = t;
                    by[l.Ids[k]] = t;
                }
            }
            FrameProbe.Stop("bundle.tags", t0);
            return by;
        }

        /// <summary>
        /// Fills <paramref name="r"/>'s <see cref="CoverRaster.Canopy"/> / <see cref="CoverRaster.CanopyHeight"/> from <see cref="CanopyGroup"/>
        /// at each of its cell centres; leaves them null (false) when the bundle has no such group or none of the raster's cells.
        /// </summary>
        public async Task<bool> CanopyInto(CoverRaster r)
        {
            if (!MeasuredCanopy || r == null || r.Width == 0) return false;
            var m = await GetManifest();
            if (m == null || !m.Groups.TryGetValue(CanopyGroup, out var g)) return false;
            byte[] cover = null, height = null;
            for (int y = 0; y < r.Height; y++)
                for (int x = 0; x < r.Width; x++)
                {
                    double e = r.Bounds.MinE + (x + 0.5) * r.CellE, n = r.Bounds.MinN + (y + 0.5) * r.CellN;
                    long i = (long)Math.Floor(e / CellSize), j = (long)Math.Floor(n / CellSize);
                    string key = CellKey(i, j);
                    if (!g.cells.Contains(key)) continue;
                    byte[] planes;
                    string path = CanopyGroup + "/" + key + ".gtch";
                    try { planes = await Cached(state.CanopyCells, state.CanopyOrder, 4, path, m.Built, DecodeCanopy); }
                    catch (Exception ex) { if (state.Failed.Add(path)) RallyLog.Warn($"bundle: {path} unusable ({ex.Message}); no measured canopy there"); continue; }
                    int side = (int)Math.Round(Math.Sqrt(planes.Length / 2));
                    int c = (int)Math.Floor((e - i * CellSize) / CellSize * side), rr = (int)Math.Floor((n - j * CellSize) / CellSize * side);
                    if (c < 0 || rr < 0 || c >= side || rr >= side) continue;
                    if (cover == null) { cover = new byte[r.Width * r.Height]; height = new byte[cover.Length]; for (int k = 0; k < cover.Length; k++) cover[k] = height[k] = 255; }
                    cover[y * r.Width + x] = planes[rr * side + c];
                    height[y * r.Width + x] = planes[side * side + rr * side + c];
                }
            r.Canopy = cover; r.CanopyHeight = height;
            return cover != null;
        }

        /// <summary>A <c>.gtch</c> file (bake_canopy.py): "GTCH", u16 version 1, u16 n, deflate-raw of the cover then the height plane → both planes.</summary>
        public static byte[] DecodeCanopy(byte[] b)
        {
            if (b.Length < 8 || b[0] != 'G' || b[1] != 'T' || b[2] != 'C' || b[3] != 'H') throw new InvalidDataException("not a GTCH file");
            int n = b[6] | b[7] << 8;
            var outp = new byte[2 * n * n];
            using (var ms = new MemoryStream(b, 8, b.Length - 8))
            using (var z = new System.IO.Compression.DeflateStream(ms, System.IO.Compression.CompressionMode.Decompress))
            {
                int got = 0, k;
                while (got < outp.Length && (k = z.Read(outp, got, outp.Length - got)) > 0) got += k;
                if (got != outp.Length) throw new InvalidDataException($"GTCH: {got} bytes, expected {outp.Length}");
            }
            return outp;
        }

        /// <summary>The <see cref="PoiGroup"/> objects meeting the box, each once; null when the bundle has no such group or cannot answer the box.</summary>
        public async Task<List<(GtndLayer layer, int k)>> SightObjects(LatLonBounds b)
        {
            var m = await GetManifest();
            if (m == null || !m.Groups.ContainsKey(PoiGroup)) return null;
            var (objects, _) = await Find(PoiGroup, PoiLayers, b);
            return objects;
        }

        /// <summary>The <see cref="ShopGroup"/> objects meeting the box, each once; null when the bundle has no such group or cannot answer the box.</summary>
        public async Task<List<(GtndLayer layer, int k)>> ShopObjects(LatLonBounds b)
        {
            var m = await GetManifest();
            if (m == null || !m.Groups.ContainsKey(ShopGroup)) return null;
            var (objects, _) = await Find(ShopGroup, ShopLayers, b);
            return objects;
        }

        /// <summary>The <see cref="OverpassQuery.BuildRoads"/> elements for the box as OverpassSource caches them (type, id, tags, geometry); null: ask Overpass.</summary>
        public async Task<(List<object> elements, string counts)> OverpassRoads(LatLonBounds b)
        {
            var (objects, counts) = await RoadObjects(b);
            return (Elements(objects, true), counts);
        }

        /// <summary>
        /// The objects of <see cref="OverpassRoads"/> as (layer, index), without building their element dictionaries
        /// (OverpassSource.ParseRoads reads them straight into the road data); null objects: ask Overpass.
        /// </summary>
        public async Task<(List<(GtndLayer layer, int k)> objects, string counts)> RoadObjects(LatLonBounds b)
        {
            var m = await GetManifest();
            var names = new List<string>(RoadLayers);
            if (m != null && m.Groups.TryGetValue("roads", out var g)) foreach (var x in RoadExtraLayers) if (g.layers.Contains(x)) names.Add(x);
            return await Find("roads", names.ToArray(), b);
        }

        static List<object> Elements(List<(GtndLayer layer, int k)> objects, bool slim)
        {
            if (objects == null) return null;
            var list = new List<object>(objects.Count);
            foreach (var (l, k) in objects) list.Add(OsmElement(l, k, slim));
            return list;
        }

        /// <summary>Every object of the layers that meets the box, each id once, in Overpass order, with a count per layer; null objects: ask Overpass.</summary>
        async Task<(List<(GtndLayer layer, int k)>, string)> Find(string group, string[] layerNames, LatLonBounds b)
        {
            var env = b.ToUtmEnvelope();
            var layers = await Layers(group, layerNames, "4326", env.MinE - LatLonMarginM, env.MinN - LatLonMarginM, env.MaxE + LatLonMarginM, env.MaxN + LatLonMarginM);
            if (layers == null) return (null, null);
            // Overpass lists ways before relations, each by id (OverpassSource.MaxBuildings keeps the first 6 000 houses of that order).
            long t0 = FrameProbe.Start();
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
            var list = new List<(GtndLayer layer, int k)>(found.Values);
            var sb = new StringBuilder();
            foreach (var name in layerNames) sb.Append(sb.Length > 0 ? " " : "").Append(name).Append(' ').Append(counts.TryGetValue(name, out var c) ? c : 0);
            FrameProbe.Stop("bundle.find", t0);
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
            if (extra?.Get(NvdbSpeedCameras.TravelKey) is List<object> travel) o[NvdbSpeedCameras.TravelKey] = travel;   // baked metering lookup (162)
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
                if (relation) el["members"] = Members(l, p0, p1);   // a car park or square mapped as a multipolygon (roadx)
                return el;
            }
            el["bounds"] = new Dictionary<string, object> { { "minlat", l.MinY[k] }, { "minlon", l.MinX[k] }, { "maxlat", l.MaxY[k] }, { "maxlon", l.MaxX[k] } };
            if (relation)
            {
                el["tags"] = tags;
                el["members"] = Members(l, p0, p1);
            }
            else
            {
                el["geometry"] = p1 > p0 ? Geometry(l, p0) : new List<object>();
                el["tags"] = tags;
            }
            return el;
        }

        static List<object> Members(GtndLayer l, int p0, int p1)
        {
            var members = new List<object>(p1 - p0);
            for (int p = p0; p < p1; p++)
                members.Add(new Dictionary<string, object> { { "type", "way" }, { "ref", 0.0 }, { "role", l.Roles[p] == 0 ? "outer" : "inner" }, { "geometry", Geometry(l, p) } });
            return members;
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

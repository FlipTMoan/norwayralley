using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Rally.Core;

namespace Rally.Geo
{
    /// <summary>
    /// signs.js <c>fetchRoadSigns</c>: Statens vegvesen's NVDB (API Les v4) for two object types in a
    /// kartutsnitt — 96 Skiltplate (every sign plate as a point with its sign number) and 105
    /// Fartsgrense (speed limits as polylines). Pages follow <c>metadata.neste.href</c> up to
    /// <see cref="MaxPages"/>. The <c>X-Client</c> header names the app, as NVDB asks. Unreachable
    /// NVDB yields null, never an error: the caller asks again after NVDB's pause (Rally.Gameplay.OverlayFetch). Licence: <see cref="Attribution"/>.
    /// Street lights (<see cref="FetchLights"/>) come from the same API: 87 Belysningspunkt, 181 Lysmast, 86 Belysningsstrekning.
    /// Traffic signals (<see cref="FetchSignals"/>, NvdbSignals.cs): 89 Signalanlegg, 90 Signalpunkt, 91 Signalhode.
    /// </summary>
    public sealed partial class NvdbSource : ISignSource, ILightSource
    {
        public const string Attribution = "Inneholder data under norsk lisens for offentlige data (NLOD) tilgjengeliggjort av Statens vegvesen.";
        public const string Base = "https://nvdbapiles.atlas.vegvesen.no/vegobjekter/api/v4/vegobjekter";
        public const int TypeSignPlate = 96, TypeSpeedLimit = 105;
        public const int PropSignNumber = 5530, PropFacing = 1894, PropText = 1910, PropKmh = 2021, PropSize = 1970, PropOrder = 5128;
        public const int TypeRoadSurface = 241, PropMassetype = 1216;   // roads.js: Vegdekke, Massetype
        /// <summary>
        /// Road widths (datakatalog, checked 2026-11-25): 838 Vegbredde, beregnet (computed from FKB; NVDB's recommended source) with
        /// Dekkebredde (mean paved width) and Kjørebanebredde (between the edge lines' centres); 583 Vegbredde, historisk (older surveys,
        /// "only where 838 has nothing") with Dekkebredde and Kjørebanebredde.
        /// </summary>
        public const int TypeWidthComputed = 838, PropWidthPaved838 = 9537, PropWidthCarriageway838 = 9800;
        public const int TypeWidthHistoric = 583, PropWidthPaved583 = 5555, PropWidthCarriageway583 = 5556;
        /// <summary>Rekkverk (guard rail), its type (Rekkverkstype); the bundle holds the central barriers only (Bruksområde Midtdeler).</summary>
        public const int TypeRail = 5, PropRailType = 1089;
        /// <summary>Belysningspunkt: Plassering, Avstand fra vegkant, Bruksområde (datakatalog, checked 2026-11-22).</summary>
        public const int TypeLightPoint = 87, PropLightPlacement = 1874, PropLightFromEdge = 1883, PropLightUse = 1272;
        /// <summary>Lysmast: Mastelengde synlig, Utligger, Utliggerarmens lengde.</summary>
        public const int TypeLightMast = 181, PropMastLength = 1338, PropMastArm = 3895, PropMastArmLength = 10020;
        /// <summary>Belysningsstrekning: Avstand innbyrdes, Bruksområde.</summary>
        public const int TypeLightStretch = 86, PropStretchSpacing = 1714, PropStretchUse = 1271;
        /// <summary>A mast without a parent relation belongs to the light point within this distance.</summary>
        public const double MastJoin = 0.5;
        public const int TimeoutMs = 20000;
        public const int MaxPages = 20;
        public static readonly IReadOnlyDictionary<string, string> Headers = new Dictionary<string, string>
        {
            { "X-Client", Http.AppName }, { "Accept", "application/json" },
        };

        readonly CachedSource<string> cache;
        public NvdbSource(IGeoCache cache) { this.cache = CachedSource<string>.Text(cache, "nvdb"); }

        /// <summary>The map-data bundle, asked before NVDB for every type it has baked (null: NVDB only).</summary>
        public BundleSource Bundle;

        /// <summary>kartutsnitt=minE,minN,maxE,maxN at one decimal, srid 5973 (25833 + height).</summary>
        public static string FirstPageUrl(int typeId, Bounds25833 b, string include = "geometri,egenskaper,lokasjon")
            => $"{Base}/{typeId}?kartutsnitt={Http.Fixed(b.MinE, 1)},{Http.Fixed(b.MinN, 1)},{Http.Fixed(b.MaxE, 1)},{Http.Fixed(b.MaxN, 1)}"
             + $"&srid=5973&inkluder={include}&antall=1000";

        /// <summary>The lights' include: their relations join a mast to its point.</summary>
        public const string LightInclude = "geometri,egenskaper,relasjoner";

        /// <summary>
        /// Every sign plate and speed limit in the bounds, each page through the GeoCache (kind "nvdb", like the road
        /// surfaces): a second visit reads them from disk / IndexedDB without asking NVDB.
        /// </summary>
        public async Task<SignSet> FetchSigns(Bounds25833 bounds, CancellationToken ct)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeoutMs);
            try
            {
                var tally = new BundleSource.Tally();
                var set = new SignSet();
                await Task.WhenAll(
                    FetchEach(TypeSignPlate, bounds, cts.Token, o => { var p = ParseSignPlate(o); if (p != null) set.Plates.Add(p); }, tally: tally),
                    FetchEach(TypeSpeedLimit, bounds, cts.Token, o => { var l = ParseSpeedLimit(o); if (l != null) set.SpeedLimits.Add(l); }, tally: tally));
                tally.Log("signs", bounds);
                return set;
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                RallyLog.Warn($"overlay: road signs unavailable: {e.Message}");
                return null;
            }
        }

        /// <summary>
        /// roads.js <c>fetchRoadSurfaces</c>: the registered road surfaces (241 Vegdekke) in the bounds; objects
        /// without a Massetype are skipped (the register is patchy on municipal roads). With them the registered widths
        /// (838 Vegbredde beregnet, 583 Vegbredde historisk: <see cref="RoadSurfaceLine.Width"/>), which the roads are drawn
        /// with (Rally.Roads.RoadGraph). Unreachable NVDB yields null (asked again later); meanwhile the roads keep their OSM
        /// surface and their OSM / norm width.
        /// </summary>
        public async Task<List<RoadSurfaceLine>> FetchSurfaces(Bounds25833 bounds, CancellationToken ct)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeoutMs);
            var lines = new List<RoadSurfaceLine>();
            try
            {
                var tally = new BundleSource.Tally();
                List<RoadSurfaceLine> surfaces = new List<RoadSurfaceLine>(), computed = new List<RoadSurfaceLine>(), historic = new List<RoadSurfaceLine>();
                var all = Task.WhenAll(
                    FetchEach(TypeRoadSurface, bounds, cts.Token, o => { var l = ParseRoadSurface(o); if (l != null) surfaces.Add(l); }, tally: tally),
                    FetchEach(TypeWidthComputed, bounds, cts.Token, o => { var l = ParseRoadWidth(o, TypeWidthComputed); if (l != null) computed.Add(l); }, tally: tally),
                    FetchEach(TypeWidthHistoric, bounds, cts.Token, o => { var l = ParseRoadWidth(o, TypeWidthHistoric); if (l != null) historic.Add(l); }, tally: tally));
                // Central barriers from the bundle only (never the live API: type 5 is every guard rail in Norway); a bundle without them: null.
                var rails = Bundle != null ? Bundle.NvdbObjects(TypeRail, bounds) : null;
                await all;
                lines.AddRange(surfaces); lines.AddRange(computed); lines.AddRange(historic);
                var railObjects = rails != null ? await rails : null;
                if (railObjects != null)
                {
                    lines.Add(new RoadSurfaceLine { Rail = RoadSurfaceLine.RailsKnown });
                    foreach (var o in railObjects) { var l = ParseMedianRail(o); if (l != null) lines.Add(l); }
                }
                tally.Log("surfaces", bounds);
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                RallyLog.Warn($"overlay: road surfaces unavailable: {e.Message}");
                return null;
            }
            return lines;
        }

        /// <summary>
        /// The street lights in the bounds: every 87 Belysningspunkt with its 181 Lysmast joined (by the mast's parent relation,
        /// else by position), and the 86 Belysningsstrekning lines. Through the GeoCache like the signs; unreachable NVDB
        /// yields null (asked again later), never an error.
        /// </summary>
        public async Task<LightSet> FetchLights(Bounds25833 bounds, CancellationToken ct)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeoutMs);
            try
            {
                var tally = new BundleSource.Tally();
                var set = new LightSet();
                var points = FetchEach(TypeLightPoint, bounds, cts.Token, o => { var p = ParseLightPoint(o); if (p != null) set.Points.Add(p); }, LightInclude, tally);
                var masts = FetchObjects(TypeLightMast, bounds, cts.Token, LightInclude, tally);
                var stretches = FetchEach(TypeLightStretch, bounds, cts.Token, o => { var l = ParseLightStretch(o); if (l != null) set.Stretches.Add(l); }, LightInclude, tally);
                await points;
                JoinMasts(set.Points, await masts);
                await stretches;
                tally.Log("lights", bounds);
                return set;
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                RallyLog.Warn($"overlay: street lights unavailable: {e.Message}");
                return null;
            }
        }

        async Task<List<Dictionary<string, object>>> FetchObjects(int typeId, Bounds25833 b, CancellationToken ct, string include = null, BundleSource.Tally tally = null)
        {
            var objects = new List<Dictionary<string, object>>();
            await FetchEach(typeId, b, ct, objects.Add, include, tally);
            return objects;
        }

        /// <summary>The objects handed to <paramref name="use"/> one by one, from the bundle (built and parsed a few at a time) or page by page from NVDB.</summary>
        async Task FetchEach(int typeId, Bounds25833 b, CancellationToken ct, Action<Dictionary<string, object>> use, string include = null, BundleSource.Tally tally = null)
        {
            if (Bundle != null)
            {
                int baked = await Bundle.NvdbEach(typeId, b, use);
                if (baked >= 0) { tally?.Add(typeId, baked); return; }
            }
            string url = include != null ? FirstPageUrl(typeId, b, include) : FirstPageUrl(typeId, b);
            for (int page = 0; page < MaxPages && url != null; page++)
            {
                var text = await cache.Get(url, () => Http.GetText(url, TimeoutMs, ct, Headers));
                var data = Json.ParseObject(text);
                var batch = data.Arr("objekter");
                if (batch == null || batch.Count == 0) break;
                foreach (var o in batch) if (o is Dictionary<string, object> d) use(d);
                url = data.Obj("metadata")?.Obj("neste")?.Str("href");
            }
        }

        /// <summary>signs.js <c>signNumberFromVerdi</c>: "362.50 - Fartsgrense 50 km/t" → "362.50"; "729" → "729".</summary>
        public static string SignNumber(string verdi)
        {
            if (verdi == null) return null;
            int i = 0;
            while (i < verdi.Length && char.IsWhiteSpace(verdi[i])) i++;
            int start = i;
            while (i < verdi.Length && char.IsDigit(verdi[i])) i++;
            if (i == start) return null;
            if (i < verdi.Length && verdi[i] == '.')
            {
                int j = i + 1;
                while (j < verdi.Length && char.IsDigit(verdi[j])) j++;
                if (j > i + 1) i = j;
            }
            return verdi.Substring(start, i - start);
        }

        /// <summary>The code token before the label: "906V - Hindermarkering" → "906V"; "713.H - Vanlig vegviser" → "713.H".</summary>
        public static string CodeOf(string verdi)
        {
            if (verdi == null) return null;
            var t = verdi.Trim();
            int i = 0;
            while (i < t.Length && !char.IsWhiteSpace(t[i])) i++;
            return i > 0 ? t.Substring(0, i) : null;
        }

        /// <summary>The label after the number: strips "362.50 - " / "729 ".</summary>
        public static string LabelOf(string verdi, string number)
        {
            if (verdi == null) return null;
            var rest = verdi.TrimStart();
            if (number != null && rest.StartsWith(number)) rest = rest.Substring(number.Length);
            rest = rest.TrimStart();
            if (rest.StartsWith("-", System.StringComparison.Ordinal) || rest.StartsWith("–", System.StringComparison.Ordinal)) rest = rest.Substring(1);
            rest = rest.Trim();
            return rest.Length > 0 ? rest : null;
        }

        /// <summary>NVDB 291 Viltfare: a stretch of road where wild animals often cross, and which (Art 2221: Elg, Hjort, Rein, Rådyr).</summary>
        public const int TypeWildlife = 291, PropWildlifeSpecies = 2221;

        /// <summary>A wildlife danger stretch: its species as NVDB names it and its line (UTM 33).</summary>
        public sealed class WildlifeStretch { public string Species; public List<Utm33> Points; }

        /// <summary>
        /// The wildlife danger stretches in the bounds (the bundle first, like every NVDB type). The game sends that species
        /// across the road there more often (Rally.Actors.SpawnRules): moose where NVDB says Elg (owner 2026-12-08).
        /// </summary>
        public async Task<List<WildlifeStretch>> FetchWildlife(Bounds25833 bounds, CancellationToken ct)
        {
            var list = new List<WildlifeStretch>();
            foreach (var o in await FetchObjects(TypeWildlife, bounds, ct, "geometri,egenskaper,lokasjon"))
            {
                var w = ParseWildlife(o);
                if (w != null) list.Add(w);
            }
            return list;
        }

        public static WildlifeStretch ParseWildlife(Dictionary<string, object> obj)
        {
            var g = Wkt.Parse(obj.Obj("geometri")?.Str("wkt"));
            if (g == null || g.Points.Count < 2) return null;
            return new WildlifeStretch { Species = Property(obj, PropWildlifeSpecies), Points = g.Points };
        }

        /// <summary>NVDB 777 Turistveg: the 18 National Tourist Routes (Navn 8129, Status 8128 "Nasjonal turistveg" / "Framtidig turistveg").</summary>
        public const int TypeTouristRoute = 777, PropTouristName = 8129, PropTouristStatus = 8128;

        /// <summary>A National Tourist Route: its name, its two ends (the part ends farthest apart: a route with ferries has several parts) and length.</summary>
        public sealed class TouristRoute
        {
            public long Id; public string Name; public LatLon A, B; public double LengthKm;
            /// <summary>The route's parts for the route screen's map, thinned to a point every <see cref="TouristLineStepM"/> (ends kept).</summary>
            public List<List<LatLon>> Line;
        }

        /// <summary>Spacing of <see cref="TouristRoute.Line"/>: all routes together stay a few hundred kB for the route screen.</summary>
        public const double TouristLineStepM = 150;

        /// <summary>
        /// The National Tourist Routes for the start screen's list (owner 2026-12-08: pick one from a dropdown / search): the bundle's
        /// Norway-wide file, else NVDB in one cached request (7.5 MB once). Sorted by name; future routes are left out.
        /// </summary>
        public async Task<List<TouristRoute>> FetchTouristRoutes(CancellationToken ct)
        {
            var objs = Bundle != null ? await Bundle.GlobalNvdbObjects(TypeTouristRoute) : null;
            if (objs == null)
            {
                string url = $"{Base}/{TypeTouristRoute}?srid=5973&inkluder=geometri,egenskaper&antall=100";
                var text = await cache.Get(url, () => Http.GetText(url, TimeoutMs * 3, ct, Headers));
                objs = new List<Dictionary<string, object>>();
                foreach (var o in Json.ParseObject(text).Arr("objekter") ?? new List<object>()) if (o is Dictionary<string, object> d) objs.Add(d);
            }
            var list = new List<TouristRoute>();
            foreach (var o in objs)
            {
                var r = ParseTouristRoute(o);
                if (r != null) list.Add(r);
            }
            list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));   // ordinal: Æ Ø Å after Z, as in Norwegian
            return list;
        }

        public static TouristRoute ParseTouristRoute(Dictionary<string, object> obj)
        {
            var status = Property(obj, PropTouristStatus);
            if (status != null && status.IndexOf("Framtidig", StringComparison.OrdinalIgnoreCase) >= 0) return null;
            var name = Property(obj, PropTouristName);
            var parts = WktParts(obj.Obj("geometri")?.Str("wkt"));
            if (string.IsNullOrEmpty(name) || parts.Count == 0) return null;
            double length = 0;
            var ends = new List<Utm33>();
            var line = new List<List<LatLon>>();
            foreach (var part in parts)
            {
                for (int i = 1; i < part.Count; i++) length += Dist(part[i - 1], part[i]);
                ends.Add(part[0]); ends.Add(part[part.Count - 1]);
                var thin = new List<LatLon> { Proj.ToLatLon(part[0]) };
                var last = part[0];
                for (int i = 1; i < part.Count; i++)
                    if (i == part.Count - 1 || Dist(last, part[i]) >= TouristLineStepM) { thin.Add(Proj.ToLatLon(part[i])); last = part[i]; }
                if (thin.Count >= 2) line.Add(thin);
            }
            Utm33 a = ends[0], b = ends[ends.Count - 1];
            double best = -1;
            for (int i = 0; i < ends.Count; i++)
                for (int j = i + 1; j < ends.Count; j++)
                {
                    double d = Dist(ends[i], ends[j]);
                    if (d > best) { best = d; a = ends[i]; b = ends[j]; }
                }
            return new TouristRoute { Id = obj.Long("id"), Name = name, A = Proj.ToLatLon(a), B = Proj.ToLatLon(b), LengthKm = length / 1000, Line = line };
        }

        static double Dist(Utm33 p, Utm33 q) { double dx = p.E - q.E, dy = p.N - q.N; return Math.Sqrt(dx * dx + dy * dy); }

        /// <summary>The parts of a (MULTI)LINESTRING (Z) as UTM point lists (Wkt.Parse reads single lines only).</summary>
        public static List<List<Utm33>> WktParts(string wkt)
        {
            var parts = new List<List<Utm33>>();
            if (string.IsNullOrEmpty(wkt)) return parts;
            int pos = 0, lastClose = -1;
            while (pos < wkt.Length)
            {
                int close = wkt.IndexOf(')', pos);
                if (close < 0) break;
                int open = wkt.LastIndexOf('(', close);   // the innermost "(" of this ")": a part's own list
                pos = close + 1;
                if (open <= lastClose) { lastClose = close; continue; }   // an outer ")" closing the list of parts
                lastClose = close;
                string body = wkt.Substring(open + 1, close - open - 1);
                var pts = new List<Utm33>();
                foreach (var tuple in body.Split(','))
                {
                    var v = tuple.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (v.Length >= 2 && double.TryParse(v[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var e)
                        && double.TryParse(v[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) pts.Add(new Utm33(e, n));
                }
                if (pts.Count > 1) parts.Add(pts);
            }
            return parts;
        }

        static string Property(Dictionary<string, object> obj, int id)
        {
            var props = obj.Arr("egenskaper");
            if (props == null) return null;
            foreach (var po in props)
                if (po is Dictionary<string, object> p && (long)p.Num("id", -1) == id)
                {
                    var v = p.Get("verdi");
                    return v == null ? null : v is string s ? s : Json.Stringify(v);
                }
            return null;
        }

        public static SignFacing Facing(string verdi)
        {
            var v = (verdi ?? "").ToLowerInvariant();
            if (v.StartsWith("tosidig", System.StringComparison.Ordinal)) return SignFacing.Both;
            if (v.StartsWith("parallelt mot", System.StringComparison.Ordinal)) return SignFacing.TowardRoad;
            if (v.StartsWith("parallelt fra", System.StringComparison.Ordinal)) return SignFacing.AwayFromRoad;
            if (v.Contains("trafikk mot")) return SignFacing.Against;
            if (v.Contains("trafikk i")) return SignFacing.With;
            return SignFacing.Unknown;
        }

        /// <summary>Sideposisjon "V" / "VT" (left, beside the road) → Left, "H" / "HT" → Right; middle and unknown → Unknown.</summary>
        public static RoadSide SideOf(string sidePos)
            => sidePos == "V" || sidePos == "VT" ? RoadSide.Left : sidePos == "H" || sidePos == "HT" ? RoadSide.Right : RoadSide.Unknown;

        public static SignPlate ParseSignPlate(Dictionary<string, object> obj)
        {
            var verdi = Property(obj, PropSignNumber);
            var number = SignNumber(verdi);
            var geometry = Wkt.Parse(obj.Obj("geometri")?.Str("wkt"));
            if (number == null || geometry == null || geometry.Type != "POINT") return null;
            var placements = obj.Obj("lokasjon")?.Arr("stedfestinger");
            var sidePos = placements != null && placements.Count > 0 ? (placements[0] as Dictionary<string, object>)?.Str("sideposisjon") : null;
            var size = (Property(obj, PropSize) ?? "").ToLowerInvariant();
            return new SignPlate
            {
                Id = obj.Long("id"),
                Number = number,
                Code = CodeOf(verdi),
                Size = size.StartsWith("liten", System.StringComparison.Ordinal) ? SignSize.Small : size.StartsWith("stor", System.StringComparison.Ordinal) ? SignSize.Large : SignSize.Medium,
                Label = LabelOf(verdi, number),
                Text = Property(obj, PropText),
                Facing = Facing(Property(obj, PropFacing)),
                Order = int.TryParse(Property(obj, PropOrder), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var order) ? order : 0,
                Side = SideOf(sidePos),
                Position = geometry.Points[0],
                Height = geometry.Heights[0],
            };
        }

        /// <summary>roads.js <c>surfaceKindFromMassetype</c>: NVDB Massetype text → Gravel, or Asphalt for every bound surface; null when absent.</summary>
        public static Surface? SurfaceFromMassetype(string verdi)
        {
            if (string.IsNullOrEmpty(verdi)) return null;
            var v = verdi.ToLowerInvariant();
            if (v == "grus" || v.StartsWith("enkel overflatebehandling grus", StringComparison.Ordinal) || v.StartsWith("dobbel overflatebehandling grus", StringComparison.Ordinal)) return Surface.Gravel;
            if (v.Contains("grus") && !v.Contains("asfalt") && !v.Contains("emulsjon") && !v.Contains("olje")) return Surface.Gravel;
            return Surface.Asphalt;
        }

        /// <summary>One Vegdekke object → its surface polyline, or null without a Massetype or a LINESTRING.</summary>
        public static RoadSurfaceLine ParseRoadSurface(Dictionary<string, object> obj)
        {
            var kind = SurfaceFromMassetype(Property(obj, PropMassetype));
            if (kind == null) return null;
            var geometry = Wkt.Parse(obj.Obj("geometri")?.Str("wkt"));
            if (geometry == null || geometry.Type != "LINESTRING" || geometry.Points.Count < 2) return null;
            return new RoadSurfaceLine { Kind = kind.Value, Points = geometry.Points };
        }

        /// <summary>
        /// One Vegbredde object (838 or 583) → its width polyline: Dekkebredde, else Kjørebanebredde + 0.5 m (the edge lines' outer
        /// 0.25 m strips); null without either, without a LINESTRING, or on a footway / cycle way (trafikantgruppe G).
        /// <see cref="RoadSurfaceLine.BothWays"/>: the object is placed on a road whose carriageways are not separate (adskilte løp "Nei"):
        /// its width is both directions' even where OSM draws them as two one-way ways.
        /// </summary>
        /// <summary>One central barrier (NVDB 5 Midtdeler) → its line: concrete when its Rekkverkstype says Betong, else steel; null without a LINESTRING.</summary>
        public static RoadSurfaceLine ParseMedianRail(Dictionary<string, object> obj)
        {
            var geometry = Wkt.Parse(obj.Obj("geometri")?.Str("wkt"));
            if (geometry == null || geometry.Type != "LINESTRING" || geometry.Points.Count < 2) return null;
            string kind = Property(obj, PropRailType);
            return new RoadSurfaceLine { Rail = kind != null && kind.StartsWith("Betong", System.StringComparison.Ordinal) ? RoadSurfaceLine.RailConcrete : RoadSurfaceLine.RailSteel, Points = geometry.Points };
        }

        public static RoadSurfaceLine ParseRoadWidth(Dictionary<string, object> obj, int type)
        {
            double paved = Number(Property(obj, type == TypeWidthComputed ? PropWidthPaved838 : PropWidthPaved583));
            if (double.IsNaN(paved) || paved <= 0)
            {
                double cw = Number(Property(obj, type == TypeWidthComputed ? PropWidthCarriageway838 : PropWidthCarriageway583));
                paved = double.IsNaN(cw) || cw <= 0 ? double.NaN : cw + 0.5;
            }
            if (double.IsNaN(paved) || paved < 2 || paved > 40) return null;
            bool bothWays = true;
            var refs = obj.Obj("lokasjon")?.Arr("vegsystemreferanser");
            if (refs != null && refs.Count > 0 && refs[0] is Dictionary<string, object> r0)
            {
                var st = r0.Obj("strekning");
                if (st?.Str("trafikantgruppe") == "G") return null;
                var split = st?.Str("adskilte_løp");
                bothWays = split == null || split == "Nei";
            }
            var geometry = Wkt.Parse(obj.Obj("geometri")?.Str("wkt"));
            if (geometry == null || geometry.Type != "LINESTRING" || geometry.Points.Count < 2) return null;
            return new RoadSurfaceLine { Width = (float)paved, WidthType = type, BothWays = bothWays, Points = geometry.Points };
        }

        public static SpeedLimitSegment ParseSpeedLimit(Dictionary<string, object> obj)
        {
            var kmhText = Property(obj, PropKmh);
            if (!double.TryParse(kmhText, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var kmh)) return null;
            var geometry = Wkt.Parse(obj.Obj("geometri")?.Str("wkt"));
            if (geometry == null || geometry.Points.Count < 2) return null;
            return new SpeedLimitSegment { Kmh = (int)kmh, Points = geometry.Points };
        }
    
        static double Number(string verdi)
            => double.TryParse(verdi, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : double.NaN;

        /// <summary>One Belysningspunkt → its point; null without a POINT. Plassering other than a mast (wall, rail, roof …) → not OnMast.</summary>
        public static LightPoint ParseLightPoint(Dictionary<string, object> obj)
        {
            var geometry = Wkt.Parse(obj.Obj("geometri")?.Str("wkt"));
            if (geometry == null || geometry.Type != "POINT") return null;
            var placement = Property(obj, PropLightPlacement);
            return new LightPoint
            {
                Id = obj.Long("id"),
                Position = geometry.Points[0],
                Height = geometry.Heights[0],
                OnMast = placement == null || placement == "Lysmast" || placement == "Mindre stolpe",
                FromEdge = Number(Property(obj, PropLightFromEdge)),
                Use = Property(obj, PropLightUse),
            };
        }

        /// <summary>
        /// Each Lysmast's height and arm onto its Belysningspunkt: the parent named in the mast's relasjoner.foreldre, else the
        /// point within <see cref="MastJoin"/> m (the mast and its point share coordinates in NVDB).
        /// </summary>
        public static void JoinMasts(List<LightPoint> points, List<Dictionary<string, object>> masts)
        {
            var byId = new Dictionary<long, LightPoint>(LongKeys.Comparer);
            foreach (var p in points) byId[p.Id] = p;
            foreach (var m in masts)
            {
                LightPoint point = null;
                var parents = m.Obj("relasjoner")?.Arr("foreldre");
                if (parents != null)
                    foreach (var r in parents)
                        if (r is Dictionary<string, object> rel && (long)(rel.Obj("type")?.Num("id", -1) ?? -1) == TypeLightPoint)
                            foreach (var id in rel.Arr("vegobjekter") ?? new List<object>())
                                if (id is double d && byId.TryGetValue((long)d, out var q)) point = q;
                if (point == null)
                {
                    var g = Wkt.Parse(m.Obj("geometri")?.Str("wkt"));
                    if (g == null) continue;
                    double best = MastJoin;
                    foreach (var p in points)
                    {
                        double dist = Math.Sqrt((p.Position.E - g.Points[0].E) * (p.Position.E - g.Points[0].E) + (p.Position.N - g.Points[0].N) * (p.Position.N - g.Points[0].N));
                        if (dist <= best) { best = dist; point = p; }
                    }
                }
                if (point == null) continue;
                point.MastLength = Number(Property(m, PropMastLength));
                point.Arm = Property(m, PropMastArm) == "Ja";
                point.ArmLength = Number(Property(m, PropMastArmLength));
            }
        }

        /// <summary>One Belysningsstrekning → its polyline and post spacing; null without a LINESTRING.</summary>
        public static LightStretch ParseLightStretch(Dictionary<string, object> obj)
        {
            var geometry = Wkt.Parse(obj.Obj("geometri")?.Str("wkt"));
            if (geometry == null || geometry.Type != "LINESTRING" || geometry.Points.Count < 2) return null;
            double spacing = Number(Property(obj, PropStretchSpacing));
            return new LightStretch { Id = obj.Long("id"), Points = geometry.Points, Spacing = double.IsNaN(spacing) ? 0 : spacing, Use = Property(obj, PropStretchUse) };
        }
    }
}
